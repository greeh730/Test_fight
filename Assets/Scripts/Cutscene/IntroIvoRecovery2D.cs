using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Combat.Player;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>Grounded post-impact poses, compact movement hint and corridor exit for IntroCutscene.</summary>
    [DisallowMultipleComponent]
    public class IntroIvoRecovery2D : MonoBehaviour
    {
        [Header("--- Recovery Timing ---")]
        [Tooltip("Activate the player object if the sequencer has kept it inactive until the landing.")]
        [SerializeField] private bool ensurePlayerActive = true;
        [Tooltip("How long Ivo stays prone after the impact before trying to rise.")]
        [SerializeField] private float proneHoldDuration = 1.35f;
        [Tooltip("Length of the slow fallback get-up. Includes a head-holding beat.")]
        [SerializeField] private float getUpDuration = 3.2f;
        [Range(0.05f, 0.9f)]
        [SerializeField] private float headHoldStart01 = 0.34f;
        [Range(0.1f, 0.95f)]
        [SerializeField] private float headHoldEnd01 = 0.58f;
        [Tooltip("Short settle after control returns, so the sequencer's landing root lock can expire before the tutorial.")]
        [SerializeField] private float postGetUpSettleDuration = 0.80f;
        [SerializeField] private float promptFadeDuration = 0.30f;

        [Header("--- Injured / Limping Movement ---")]
        [Tooltip("Per-instance PlayerController2D.MoveSpeedMultiplier while injured. Acceleration and deceleration are untouched.")]
        [Range(0.05f, 1f)]
        [SerializeField] private float limpSpeedMultiplier = 0.46f;
        [Tooltip("Per-instance animation speed while limping. Restored when the corridor is reached.")]
        [Range(0.1f, 1.5f)]
        [SerializeField] private float limpAnimationSpeed = 0.78f;
        [Tooltip("Length of one uneven limp cycle. The multiplier pulses gently; no velocity is written directly.")]
        [SerializeField] private float limpCycleSeconds = 0.78f;
        [Range(0.3f, 1f)]
        [SerializeField] private float limpCycleSpeedFloor = 0.72f;
        [Tooltip("Keep the limp until Ivo reaches the corridor. If false, the limp ends when the WASD tutorial is dismissed.")]
        [SerializeField] private bool holdLimpUntilCorridor = true;
        [Tooltip("Safety timeout for the limp. 0 = wait indefinitely (normal gameplay).")]
        [SerializeField] private float limpTimeoutSeconds = 0f;

        [Header("--- World-Space WASD Tutorial ---")]
        [Tooltip("Number of real A/D key-down events required before the prompt disappears.")]
        [SerializeField] private int requiredPressEvents = 2;
        [SerializeField] private float promptAlternateSeconds = 0.62f;
        [Tooltip("Offset from the player's transform to the bottom of the prompt cluster.")]
        [SerializeField] private Vector3 promptWorldOffset = new Vector3(0f, 1.55f, -0.35f);

        [Header("--- Corridor Arrival ---")]
        [Tooltip("Optional explicit corridor marker. When assigned, its X is used.")]
        [SerializeField] private Transform corridorTarget = null;
        [SerializeField] private bool autoFindCorridor = true;
        [Tooltip("Falls back to this scene object when no corridorTarget is assigned.")]
        [SerializeField] private string corridorObjectName = "CorridorWarmLight_Light2D";
        [Tooltip("Stop this many metres before the corridor light/marker.")]
        [SerializeField] private float corridorReachOffset = 1.25f;
        [Tooltip("Used when no corridor object can be found at all.")]
        [SerializeField] private float fallbackCorridorDistance = 8.4f;
        [Tooltip("+1 = corridor is to the right, -1 = to the left.")]
        [SerializeField] private float corridorDirection = 1f;

        /// <summary>Raised after movement, animation speed and the tutorial are fully restored.</summary>
        public event Action OnRecoveryComplete;

        public bool IsRecoveryRunning { get; private set; }
        public bool HasReachedCorridor { get; private set; }
        public float CorridorX { get; private set; }
        public int RequiredPressEvents => Mathf.Max(1, requiredPressEvents);
        public int PressEventsSeen => _pressCount;

        // --- Cached player state (captured once per run) ---
        private PlayerController2D _player;
        private Rigidbody2D _rb;
        private SpriteRenderer _playerSprite;
        private Animator _animator;
        private PlayerAnimationController2D _animController;
        private Transform _face;
        private SpriteRenderer _faceSprite;

        private bool _prevControllerEnabled;
        private bool _prevAnimControllerEnabled;
        private bool _prevSpriteEnabled;
        private bool _prevFaceEnabled;
        private float _prevMoveMultiplier = 1f;
        private float _prevAnimSpeed = 1f;
        private float _prevAnimatorSpeed = 1f;
        private bool _prevFaceMouseCursor = true;
        private bool _prevPlayerActive = true;

        private bool _captured;
        private bool _restored;
        private int _runId;
        private Camera _cam;

        // --- Prone / get-up proxy ---
        private SpriteRenderer _poseProxy;
        private GameObject _poseProxyGo;
        private SpriteRenderer _riseProxy;
        private float _recoveryFloorY;
        private SpriteRenderer _incomingFallPose;
        private float _proneAngle;

        public void SetIncomingFallPose(SpriteRenderer pose) => _incomingFallPose = pose;

        // --- WASD prompt ---
        private GameObject _promptRoot;
        private Sprite _promptPixelSprite;
        private Font _promptFont;
        private bool _ownsPromptFont;
        private readonly List<PromptVisual> _promptVisuals = new List<PromptVisual>();
        private readonly List<PromptKey> _promptKeys = new List<PromptKey>();
        private bool _highlightA = true;
        private float _promptTime;
        private float _nextPromptAlternateTime;
        private int _pressCount;
        private int _lastPressDir;
        private bool _legacyInputUsable = true;
        private int _promptSortingLayerId;

        private const int PromptSortingOrder = 30000;

        private sealed class PromptVisual
        {
            public SpriteRenderer Renderer;
            public TextMesh Text;
            public Color BaseColor;
        }

        private sealed class PromptKey
        {
            public int Direction;          // -1 = A, +1 = D, 0 = W/S/label
            public PromptVisual Cap;
            public PromptVisual Label;
        }

        /// <summary>
        /// Entry point called by the intro sequencer after the impact feedback.
        /// Shows prone -> slow head-holding get-up -> injured limp + WASD tutorial,
        /// then holds the limp until the corridor and restores normal movement.
        /// </summary>
        public IEnumerator PlayRecovery(PlayerController2D player, Camera camera)
        {
            if (player == null)
            {
                Debug.LogWarning("[IntroIvoRecovery2D] PlayRecovery called without a PlayerController2D.", this);
                yield break;
            }

            // A second call cancels/restores the first run before starting over.
            CancelRecovery();

            _player = player;
            _prevPlayerActive = player.gameObject.activeSelf;
            if (ensurePlayerActive && !_prevPlayerActive)
            {
                // The intro keeps Ivo inactive until the landing. Awake/Start
                // must run before we cache the Animator, so activate first.
                player.gameObject.SetActive(true);
            }

            _cam = camera != null ? camera : Camera.main;
            _rb = player.GetComponent<Rigidbody2D>();
            _playerSprite = player.GetComponent<SpriteRenderer>();
            _animator = player.GetComponent<Animator>();
            _animController = player.GetComponent<PlayerAnimationController2D>();
            _face = player.transform.Find("Face");
            _faceSprite = _face != null ? _face.GetComponent<SpriteRenderer>() : null;

            CapturePlayerState();
            _runId++;
            int runId = _runId;
            IsRecoveryRunning = true;
            HasReachedCorridor = false;
            _pressCount = 0;
            _lastPressDir = 0;
            _highlightA = true;
            _promptTime = 0f;
            _nextPromptAlternateTime = 0f;
            _legacyInputUsable = true;

            CorridorX = ResolveCorridorX();

            try
            {
                // --- 1. Freeze gameplay and go prone. ---
                if (_playerSprite != null) _prevSpriteEnabled = _playerSprite.enabled;
                if (_faceSprite != null) _prevFaceEnabled = _faceSprite.enabled;

                _playerControllerEnabled(false);
                if (_animController != null) _animController.enabled = false;
                if (_rb != null)
                {
                    _rb.linearVelocity = Vector2.zero;
                    _rb.angularVelocity = 0f;
                }

                EnterPronePose();
                yield return WaitAndCheck(runId, proneHoldDuration);
                if (!IsCurrent(runId)) yield break;

                // --- 2. Slow get-up with head-holding beat. ---
                yield return GetUpRoutine(runId);
                if (!IsCurrent(runId)) yield break;

                // --- 3. Restore control, but injured and slow. ---
                RestoreVisualAfterProne();
                RestoreMovementWithLimp();

                if (postGetUpSettleDuration > 0f)
                {
                    yield return WaitAndCheck(runId, postGetUpSettleDuration);
                    if (!IsCurrent(runId)) yield break;
                }

                // --- 4. World-space WASD tutorial. ---
                yield return WasdTutorialRoutine(runId);
                if (!IsCurrent(runId)) yield break;

                // --- 5. Keep limping until the corridor. ---
                if (holdLimpUntilCorridor)
                {
                    yield return LimpUntilCorridorRoutine(runId);
                    if (!IsCurrent(runId)) yield break;
                }

                CompleteRecovery();
            }
            finally
            {
                // Runs on normal completion, cancellation and (in Unity) when
                // StopCoroutine disposes the iterator, so no player property is
                // ever left altered.
                if (_captured && !_restored) RestoreAbortedState();
                IsRecoveryRunning = false;
            }
        }

        /// <summary>Lets a trigger/sequencer force corridor arrival without a scene edit.</summary>
        public void NotifyCorridorReached()
        {
            HasReachedCorridor = true;
        }

        /// <summary>
        /// Cancels an in-flight recovery and restores the exact pre-cutscene
        /// player state. Safe to call when nothing is running.
        /// </summary>
        public void CancelRecovery()
        {
            _runId++;
            if (_captured && !_restored)
            {
                RestoreAbortedState();
            }
            CleanupPrompt();
            CleanupPoseProxy();
            IsRecoveryRunning = false;
        }

        private void OnDisable()
        {
            _runId++;
            if (_captured && !_restored)
            {
                RestoreAbortedState();
            }
            CleanupPrompt();
            CleanupPoseProxy();
            IsRecoveryRunning = false;
        }

        private void OnDestroy()
        {
            // No-op if OnDisable already ran; keeps editor/reload cleanup safe.
            if (_captured && !_restored)
            {
                RestoreAbortedState();
            }
            CleanupPrompt();
            CleanupPoseProxy();
        }

        private bool IsCurrent(int runId)
        {
            return runId == _runId && _player != null;
        }

        private IEnumerator WaitAndCheck(int runId, float seconds)
        {
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
            else yield return null;
        }

        // ------------------------------------------------------------------
        // State capture / restore
        // ------------------------------------------------------------------

        private void CapturePlayerState()
        {
            _prevControllerEnabled = _player != null && _player.enabled;
            _prevAnimControllerEnabled = _animController != null && _animController.enabled;
            _prevSpriteEnabled = _playerSprite != null && _playerSprite.enabled;
            _prevFaceEnabled = _faceSprite != null && _faceSprite.enabled;
            _prevMoveMultiplier = _player != null ? _player.MoveSpeedMultiplier : 1f;
            _prevAnimSpeed = _animController != null ? _animController.GlobalAnimationSpeed : 1f;
            _prevAnimatorSpeed = _animator != null ? _animator.speed : 1f;
            _prevFaceMouseCursor = _player != null && _player.FaceMouseCursor;

            _captured = true;
            _restored = false;
        }

        private void _playerControllerEnabled(bool value)
        {
            if (_player != null) _player.enabled = value;
        }

        private void RestoreMovementWithLimp()
        {
            if (_player == null) return;

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
                _rb.angularVelocity = 0f;
            }

            if (_animator != null)
            {
                _animator.speed = _prevAnimatorSpeed;
            }

            if (_animController != null)
            {
                _animController.enabled = true;
                _animController.GlobalAnimationSpeed = limpAnimationSpeed;
            }

            _player.enabled = true;
            _player.MoveSpeedMultiplier = limpSpeedMultiplier;
            _player.FaceMouseCursor = false;
        }

        private void CompleteRecovery()
        {
            RestoreNormalState(forceMovementEnabled: true);
            IsRecoveryRunning = false;
            OnRecoveryComplete?.Invoke();
        }

        private void RestoreAbortedState()
        {
            RestoreNormalState(forceMovementEnabled: false);
        }

        private void RestoreNormalState(bool forceMovementEnabled)
        {
            if (_restored) return;

            if (_player != null)
            {
                _player.MoveSpeedMultiplier = _prevMoveMultiplier;
                _player.FaceMouseCursor = _prevFaceMouseCursor;
                _player.enabled = forceMovementEnabled ? true : _prevControllerEnabled;
            }

            if (_animController != null)
            {
                _animController.GlobalAnimationSpeed = _prevAnimSpeed;
                _animController.enabled = forceMovementEnabled ? true : _prevAnimControllerEnabled;
            }

            if (_animator != null)
            {
                _animator.speed = _prevAnimatorSpeed;
            }

            if (_playerSprite != null) _playerSprite.enabled = _prevSpriteEnabled || forceMovementEnabled;
            if (_faceSprite != null) _faceSprite.enabled = _prevFaceEnabled;

            if (_player != null && !forceMovementEnabled && _player.gameObject.activeSelf != _prevPlayerActive)
            {
                _player.gameObject.SetActive(_prevPlayerActive);
            }
            else if (_player != null && forceMovementEnabled && !_player.gameObject.activeSelf)
            {
                _player.gameObject.SetActive(true);
            }

            CleanupPoseProxy();
            CleanupPrompt();

            _restored = true;
            _captured = false;
        }

        // ------------------------------------------------------------------
        // Prone / get-up visual fallback
        // ------------------------------------------------------------------

        private void EnterPronePose()
        {
            if (_playerSprite == null) return;
            var collider = _player.GetComponent<Collider2D>();
            _recoveryFloorY = collider != null ? collider.bounds.min.y : _playerSprite.bounds.min.y;
            var hits = Physics2D.RaycastAll(new Vector2(_player.transform.position.x, _recoveryFloorY + 0.25f), Vector2.down, 0.6f);
            foreach (var hit in hits)
            {
                if (hit.collider == null || hit.collider.isTrigger || hit.normal.y < 0.6f ||
                    hit.collider.transform.IsChildOf(_player.transform)) continue;
                _recoveryFloorY = hit.point.y;
                break;
            }
            if (_animator != null)
            {
                _animator.speed = 0f;
                if (HasClip("Damage"))
                {
                    _animator.Play("Damage", 0, 0.40f);
                    _animator.Update(0f);
                }
            }
            _playerSprite.enabled = false;
            if (_faceSprite != null) _faceSprite.enabled = false;
            _poseProxy = MakePoseSprite("IvoRecoveryProneProxy");
            _poseProxyGo = _poseProxy.gameObject;
            _riseProxy = MakePoseSprite("IvoRecoveryRiseProxy");
            _riseProxy.enabled = false;
            _proneAngle = _poseProxy.flipX ? -90f : 90f;
            if (_incomingFallPose != null && _incomingFallPose.sprite != null)
            {
                _poseProxy.sprite = _incomingFallPose.sprite;
                _poseProxy.flipX = _incomingFallPose.flipX;
                _proneAngle = Mathf.DeltaAngle(_player.transform.eulerAngles.z, _incomingFallPose.transform.eulerAngles.z);
            }
            _incomingFallPose = null;
            PlacePoseOnFloor(_poseProxy, _proneAngle, 1f, 1f);
        }

        private SpriteRenderer MakePoseSprite(string label)
        {
            var go = new GameObject(label);
            go.transform.SetParent(_player.transform, false);
            var pose = go.AddComponent<SpriteRenderer>();
            pose.sprite = _playerSprite.sprite;
            pose.flipX = _playerSprite.flipX;
            pose.sharedMaterial = _playerSprite.sharedMaterial;
            pose.sortingLayerID = _playerSprite.sortingLayerID;
            pose.sortingOrder = _playerSprite.sortingOrder;
            return pose;
        }

        private void PlacePoseOnFloor(SpriteRenderer pose, float angle, float height, float alpha)
        {
            if (pose == null || pose.sprite == null) return;
            Transform t = pose.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.Euler(0f, 0f, angle);
            t.localScale = new Vector3(1f, height, 1f);
            float bottom = float.PositiveInfinity;
            foreach (var v in pose.sprite.vertices)
                bottom = Mathf.Min(bottom, t.TransformPoint(new Vector3(pose.flipX ? -v.x : v.x, v.y)).y);
            if (!float.IsInfinity(bottom)) t.position += Vector3.up * (_recoveryFloorY + 0.015f - bottom);
            Color color = InjuryTint(_playerSprite.color);
            color.a *= alpha;
            pose.color = color;
        }

        private IEnumerator GetUpRoutine(int runId)
        {
            if (_riseProxy == null) yield break;
            float duration = Mathf.Max(0.3f, getUpDuration);
            float holdStart = Mathf.Clamp(headHoldStart01, 0.24f, 0.60f);
            float holdEnd = Mathf.Clamp(headHoldEnd01, holdStart + 0.05f, 0.85f);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                if (!IsCurrent(runId)) yield break;
                float p = elapsed / duration;
                // Step between planted poses rather than pivoting a standing sprite
                // or showing two different silhouettes at the same time.
                bool isProne = p < holdStart * 0.5f;
                if (_poseProxy != null) _poseProxy.enabled = isProne;
                _riseProxy.enabled = !isProne;
                if (isProne)
                {
                    if (_poseProxy != null)
                        PlacePoseOnFloor(_poseProxy, _proneAngle, 1f, 1f);
                }
                else
                {
                    float crouch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(holdStart * 0.5f, holdStart, p));
                    float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(holdEnd, 1f, p));
                    PlacePoseOnFloor(_riseProxy, 0f, Mathf.Lerp(0.48f + 0.17f * crouch, 1f, rise), 1f);
                }
                yield return null;
            }
        }

        private void RestoreVisualAfterProne()
        {
            CleanupPoseProxy();

            if (_playerSprite != null) _playerSprite.enabled = true;
            if (_faceSprite != null) _faceSprite.enabled = _prevFaceEnabled;

            if (_animator != null)
            {
                _animator.speed = _prevAnimatorSpeed;
                if (_animator.runtimeAnimatorController != null && HasClip("Idle"))
                {
                    _animator.Play("Idle", 0, 0f);
                }
            }
        }

        private void CleanupPoseProxy()
        {
            if (_riseProxy != null)
            {
                _riseProxy.enabled = false;
                Destroy(_riseProxy.gameObject);
                _riseProxy = null;
            }
            if (_poseProxyGo != null)
            {
                if (_poseProxy != null) _poseProxy.enabled = false;
                Destroy(_poseProxyGo);
                _poseProxyGo = null;
                _poseProxy = null;
            }
        }

        private static Color InjuryTint(Color source)
        {
            Color tint = new Color(1f, 0.92f, 0.78f, source.a);
            return new Color(source.r * tint.r, source.g * tint.g, source.b * tint.b, source.a);
        }

        private bool HasClip(string clipName)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return false;
            var clips = _animator.runtimeAnimatorController.animationClips;
            if (clips == null) return false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null && (clips[i].name == clipName || clips[i].name == "Evo_" + clipName))
                {
                    return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------
        // Limping
        // ------------------------------------------------------------------

        private IEnumerator LimpUntilCorridorRoutine(int runId)
        {
            float elapsed = 0f;
            float cycle = Mathf.Max(0.15f, limpCycleSeconds);

            while (!HasReachedCorridor)
            {
                if (!IsCurrent(runId)) yield break;
                if (_player == null) yield break;

                if (HasReachedCorridorByPosition(_player.transform.position.x))
                {
                    HasReachedCorridor = true;
                    break;
                }

                elapsed += Time.deltaTime;
                if (limpTimeoutSeconds > 0f && elapsed >= limpTimeoutSeconds)
                {
                    Debug.LogWarning("[IntroIvoRecovery2D] Limp timeout reached before the corridor; restoring normal movement.", this);
                    break;
                }

                // Uneven gait: pulse the per-instance multiplier only. The
                // controller still owns acceleration, deceleration, friction
                // and the Walk/Run animation selection.
                float phase = (Mathf.Sin((elapsed / cycle) * Mathf.PI * 2f) + 1f) * 0.5f;
                float floor = Mathf.Clamp01(limpCycleSpeedFloor);
                _player.MoveSpeedMultiplier = limpSpeedMultiplier * Mathf.Lerp(floor, 1f, phase);
                UpdateFacingFromInput();

                yield return null;
            }
        }

        private void UpdateFacingFromInput()
        {
            if (_player == null) return;
            float h = _player.HorizontalInput;
            if (Mathf.Abs(h) > 0.01f)
            {
                _player.SetFacing(Mathf.Sign(h));
            }
        }

        private bool HasReachedCorridorByPosition(float x)
        {
            if (Mathf.Abs(corridorDirection) < 0.001f) return x >= CorridorX;
            return corridorDirection > 0f ? x >= CorridorX : x <= CorridorX;
        }

        private float ResolveCorridorX()
        {
            if (corridorTarget != null)
            {
                return corridorTarget.position.x - Mathf.Sign(corridorDirection) * corridorReachOffset;
            }

            if (autoFindCorridor && !string.IsNullOrEmpty(corridorObjectName))
            {
                GameObject found = GameObject.Find(corridorObjectName);
                if (found == null)
                {
                    found = GameObject.Find("Corridor");
                }
                if (found != null)
                {
                    return found.transform.position.x - Mathf.Sign(corridorDirection) * corridorReachOffset;
                }
            }

            float startX = _player != null ? _player.transform.position.x : 0f;
            return startX + Mathf.Sign(corridorDirection) * Mathf.Max(0.1f, fallbackCorridorDistance);
        }

        // ------------------------------------------------------------------
        // World-space WASD tutorial
        // ------------------------------------------------------------------

        private IEnumerator WasdTutorialRoutine(int runId)
        {
            CreatePrompt();

            int required = RequiredPressEvents;
            while (_pressCount < required)
            {
                if (!IsCurrent(runId)) yield break;

                float dt = Time.deltaTime;
                _promptTime += dt;
                UpdatePrompt(dt);
                UpdateFacingFromInput();

                int dir;
                if (TryReadMovePress(out dir))
                {
                    HandlePromptPress(dir);
                }

                yield return null;
            }

            // Fade out only after real A/D key-down events were seen.
            float fade = Mathf.Max(0.01f, promptFadeDuration);
            float t = 0f;
            while (t < fade)
            {
                if (!IsCurrent(runId)) yield break;
                t += Time.deltaTime;
                UpdatePrompt(Time.deltaTime);
                SetPromptAlpha(1f - Mathf.Clamp01(t / fade));
                yield return null;
            }

            CleanupPrompt();
        }

        private void CreatePrompt()
        {
            CleanupPrompt();

            _promptRoot = new GameObject("IvoRecoveryWASDPrompt");
            _promptRoot.transform.SetParent(null, false);
            _promptSortingLayerId = _playerSprite != null ? _playerSprite.sortingLayerID : 0;
            _promptTime = 0f;
            _nextPromptAlternateTime = Mathf.Max(0.15f, promptAlternateSeconds);
            _highlightA = true;

            // Compact grid: each glyph stays inside its keycap.
            var backdrop = NewPromptSprite("Backdrop", _promptRoot.transform, Vector2.zero, new Vector2(2.03f, 1.40f));
            backdrop.color = new Color(0.015f, 0.02f, 0.03f, 0.58f);
            backdrop.sortingOrder = PromptSortingOrder - 2;
            _promptVisuals.Add(new PromptVisual
            {
                Renderer = backdrop,
                Text = null,
                BaseColor = backdrop.color
            });

            AddPromptKey("W", new Vector2(0f, 0.33f), 0);
            AddPromptKey("A", new Vector2(-0.60f, -0.31f), -1);
            AddPromptKey("S", new Vector2(0f, -0.31f), 0);
            AddPromptKey("D", new Vector2(0.60f, -0.31f), 1);

            SetPromptAlpha(1f);
            UpdatePrompt(0f);
            UpdatePromptWorldPosition();
        }

        private void AddPromptKey(string label, Vector2 localPosition, int direction)
        {
            var keyGo = new GameObject("Key_" + label);
            keyGo.transform.SetParent(_promptRoot.transform, false);
            keyGo.transform.localPosition = new Vector3(localPosition.x, localPosition.y, 0f);

            // Shadow/outline makes the key readable on any background.
            var shadow = NewPromptSprite("Shadow", keyGo.transform, new Vector2(0.018f, -0.018f), new Vector2(0.62f, 0.62f));
            shadow.color = new Color(0f, 0f, 0f, 0.78f);
            shadow.sortingOrder = PromptSortingOrder - 1;
            _promptVisuals.Add(new PromptVisual
            {
                Renderer = shadow,
                Text = null,
                BaseColor = shadow.color
            });

            var cap = NewPromptSprite("Cap", keyGo.transform, Vector2.zero, new Vector2(0.56f, 0.56f));
            cap.color = new Color(0.055f, 0.07f, 0.10f, 0.96f);
            cap.sortingOrder = PromptSortingOrder;

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(keyGo.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            textGo.AddComponent<MeshRenderer>();
            var text = textGo.AddComponent<TextMesh>();
            text.font = GetPromptFont();
            text.fontSize = 64;
            text.characterSize = 0.068f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(0.96f, 0.97f, 1f, 1f);
            text.text = label;

            var textRenderer = textGo.GetComponent<MeshRenderer>();
            if (textRenderer != null)
            {
                textRenderer.sharedMaterial = text.font != null ? text.font.material : textRenderer.sharedMaterial;
                textRenderer.sortingLayerID = _promptSortingLayerId;
                textRenderer.sortingOrder = PromptSortingOrder + 1;
            }

            var capVisual = new PromptVisual
            {
                Renderer = cap,
                Text = null,
                BaseColor = cap.color
            };
            var textVisual = new PromptVisual
            {
                Renderer = null,
                Text = text,
                BaseColor = text.color
            };

            var key = new PromptKey
            {
                Direction = direction,
                Cap = capVisual,
                Label = textVisual
            };
            _promptKeys.Add(key);
            _promptVisuals.Add(capVisual);
            _promptVisuals.Add(textVisual);
        }

        private SpriteRenderer NewPromptSprite(string name, Transform parent, Vector2 localPosition, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(localPosition.x, localPosition.y, 0f);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetPromptPixelSprite();
            sr.sortingLayerID = _promptSortingLayerId;
            sr.sortingOrder = PromptSortingOrder;
            return sr;
        }

        private Sprite GetPromptPixelSprite()
        {
            if (_promptPixelSprite == null)
            {
                _promptPixelSprite = Sprite.Create(
                    Texture2D.whiteTexture,
                    new Rect(0f, 0f, 1f, 1f),
                    new Vector2(0.5f, 0.5f),
                    1f);
                _promptPixelSprite.name = "IvoRecoveryPromptPixel";
            }
            return _promptPixelSprite;
        }

        private Font GetPromptFont()
        {
            if (_promptFont != null) return _promptFont;

            _promptFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_promptFont == null)
            {
                try
                {
                    _promptFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                catch
                {
                    _promptFont = null;
                }
            }

            if (_promptFont == null)
            {
                _promptFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Verdana" }, 64);
                _ownsPromptFont = _promptFont != null;
            }

            return _promptFont;
        }

        private void UpdatePrompt(float dt)
        {
            if (_promptRoot == null) return;

            float alternate = Mathf.Max(0.15f, promptAlternateSeconds);
            if (_pressCount == 0 && _promptTime >= _nextPromptAlternateTime)
            {
                _highlightA = !_highlightA;
                _nextPromptAlternateTime = _promptTime + alternate;
            }

            for (int i = 0; i < _promptKeys.Count; i++)
            {
                var key = _promptKeys[i];
                bool isAD = key.Direction != 0;
                bool highlighted = isAD && ((key.Direction < 0) == _highlightA);

                if (key.Cap != null && key.Cap.Renderer != null)
                {
                    Color capColor = highlighted
                        ? new Color(1f, 0.84f, 0.16f, 1f)
                        : key.Cap.BaseColor;
                    key.Cap.Renderer.color = capColor;
                    float scale = highlighted ? 1.08f : 1f;
                    key.Cap.Renderer.transform.localScale = new Vector3(0.56f * scale, 0.56f * scale, 1f);
                }

                if (key.Label != null && key.Label.Text != null)
                {
                    key.Label.Text.color = highlighted
                        ? new Color(0.07f, 0.055f, 0.01f, 1f)
                        : key.Label.BaseColor;
                }
            }

            UpdatePromptWorldPosition();
        }

        private void UpdatePromptWorldPosition()
        {
            if (_promptRoot == null || _player == null) return;

            Camera cam = _cam != null ? _cam : Camera.main;
            float ortho = cam != null && cam.orthographic ? cam.orthographicSize : 5f;
            float scale = Mathf.Clamp(ortho * 0.12f, 0.24f, 1.1f);
            _promptRoot.transform.localScale = new Vector3(scale, scale, 1f);

            Vector3 p = _player.transform.position;
            float rootY = p.y + promptWorldOffset.y + 0.75f * scale;

            if (cam != null && cam.orthographic)
            {
                float topLimit = cam.transform.position.y + ortho - 0.12f - 1.20f * scale;
                rootY = Mathf.Min(rootY, topLimit);
            }

            _promptRoot.transform.position = new Vector3(p.x, rootY, p.z + promptWorldOffset.z);
        }

        private void HandlePromptPress(int direction)
        {
            _pressCount++;
            _lastPressDir = direction;
            // Alternate the highlighted key so the player sees the other input.
            _highlightA = direction > 0;
            _nextPromptAlternateTime = _promptTime + Mathf.Max(0.15f, promptAlternateSeconds);
            UpdatePrompt(0f);
        }

        private bool TryReadMovePress(out int direction)
        {
            bool a = false;
            bool d = false;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                a = kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame;
                d = kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame;
            }
#endif

            // Legacy-only builds, or a project configured for "Both". The
            // probe disables itself after the first InvalidOperationException
            // so an Input-System-only project does not throw every frame.
            if (!a && !d && _legacyInputUsable)
            {
                try
                {
                    a = Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow);
                    d = Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow);
                }
                catch (Exception)
                {
                    _legacyInputUsable = false;
                }
            }

            if (a && d)
            {
                direction = _lastPressDir > 0 ? -1 : 1;
                return true;
            }
            if (a)
            {
                direction = -1;
                return true;
            }
            if (d)
            {
                direction = 1;
                return true;
            }

            direction = 0;
            return false;
        }

        private void SetPromptAlpha(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            for (int i = 0; i < _promptVisuals.Count; i++)
            {
                var visual = _promptVisuals[i];
                if (visual.Renderer != null)
                {
                    Color c = visual.Renderer.color;
                    c.a = visual.BaseColor.a * alpha;
                    visual.Renderer.color = c;
                }
                if (visual.Text != null)
                {
                    Color c = visual.Text.color;
                    c.a = visual.BaseColor.a * alpha;
                    visual.Text.color = c;
                }
            }
        }

        private void CleanupPrompt()
        {
            if (_promptRoot != null)
            {
                Destroy(_promptRoot);
                _promptRoot = null;
            }

            _promptVisuals.Clear();
            _promptKeys.Clear();

            if (_promptPixelSprite != null)
            {
                Destroy(_promptPixelSprite);
                _promptPixelSprite = null;
            }

            if (_promptFont != null && _ownsPromptFont)
            {
                Destroy(_promptFont);
                _promptFont = null;
                _ownsPromptFont = false;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            float baseX = 0f;
            float baseY = -49.1f;
            if (TryGetComponent<IntroCutsceneSequencer>(out var seq))
            {
                seq.GetEditorFallPreview(out Vector3 anchorPos, out float groundY, out _);
                baseX = anchorPos.x;
                baseY = groundY;
            }

            float dir = Mathf.Abs(corridorDirection) < 0.001f ? 1f : Mathf.Sign(corridorDirection);
            float lineX;
            if (corridorTarget != null)
            {
                lineX = corridorTarget.position.x - dir * corridorReachOffset;
            }
            else
            {
                GameObject found = autoFindCorridor && !string.IsNullOrEmpty(corridorObjectName)
                    ? GameObject.Find(corridorObjectName) ?? GameObject.Find("Corridor")
                    : null;
                lineX = found != null
                    ? found.transform.position.x - dir * corridorReachOffset
                    : baseX + dir * Mathf.Max(0.1f, fallbackCorridorDistance);
            }

            Vector3 bottom = new Vector3(lineX, baseY - 1.5f, 0f);
            Vector3 top = new Vector3(lineX, baseY + 5f, 0f);

            Gizmos.color = new Color(1f, 0.35f, 0.85f, 0.95f);
            Gizmos.DrawLine(bottom, top);
            Gizmos.DrawLine(new Vector3(baseX, baseY + 0.15f, 0f), new Vector3(lineX, baseY + 0.15f, 0f));

            var labelStyle = new GUIStyle(UnityEditor.EditorStyles.boldLabel);
            labelStyle.normal.textColor = new Color(1f, 0.5f, 0.9f, 1f);
            UnityEditor.Handles.Label(top + Vector3.up * 0.25f,
                $"Конец хромоты / переход (X = {lineX:F2})", labelStyle);
        }
#endif
    }
}
