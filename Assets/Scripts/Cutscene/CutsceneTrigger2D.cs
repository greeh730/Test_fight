// Assets/Scripts/Cutscene/CutsceneTrigger2D.cs
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Combat.Cameras;
using Combat.Dialogue;
using Combat.Player;
using Fencing;
using Magic;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>
    /// Триггерная зона и исполнитель 2D кат-сцен:
    /// - Управляет камерой (панорама, зум, тряска, возврат к игроку)
    /// - Воспроизводит диалоги через DialogueManager (или встроенный fallback-UI, если менеджера нет)
    /// - Двигает и разворачивает персонажей (игрока или NPC), запускает анимации
    /// - Добавляет кинематографичные чёрные полосы и блокирует управление на время сцены.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class CutsceneTrigger2D : MonoBehaviour
    {
        [Header("--- Основные настройки кат-сцены ---")]
        public string cutsceneName = "Новая кат-сцена";
        public bool playOnce = true;
        public bool playOnStart = false;
        public bool lockPlayerControl = true;
        public bool showLetterboxBars = true;
        public bool allowSkipWithEscape = true;

        [Header("--- Шаги кат-сцены ---")]
        public List<CutsceneStep> steps = new List<CutsceneStep>();

        [Header("--- События ---")]
        public UnityEvent onCutsceneStarted = new UnityEvent();
        public UnityEvent onCutsceneFinished = new UnityEvent();

        private bool _hasPlayed;
        private bool _isPlaying;
        private Coroutine _playRoutine;
        private readonly List<Coroutine> _activeSubRoutines = new List<Coroutine>();

        // Сохранённое состояние игрока и камеры для гарантированного восстановления
        private PlayerController2D _playerController;
        private FencingPlayer _fencingPlayer;
        private PlayerFocusController _focusController;
        private PlayerMagicManager _magicManager;
        private Rigidbody2D _playerRb;

        private bool _savedPlayerCtrlEnabled;
        private bool _savedFencingEnabled;
        private bool _savedFocusEnabled;
        private bool _savedMagicEnabled;
        private bool _playerStateSaved;

        private Camera _mainCam;
        private CameraFollow2D _camFollow;
        private bool _savedCamFollowEnabled;
        private float _savedOrthoSize;
        private bool _cameraStateSaved;
        private bool _cameraTakenOver;

        // Fallback UI и letterbox
        private GameObject _runtimeOverlayGo;
        private RectTransform _topBarRect;
        private RectTransform _bottomBarRect;
        private GameObject _fallbackDialoguePanel;
        private Text _fallbackSpeakerText;
        private Text _fallbackBodyText;
        private GameObject _joJoOverlayRoot;
        private bool _fallbackAdvancePressed;
        private bool _fallbackWaitingInput;
        private bool _abortedBySkip;
        private float _savedCamRotZ;

        public bool IsPlaying => _isPlaying;
        public bool HasPlayed => _hasPlayed;

        private void Reset()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = true;
                col.size = new Vector2(4f, 5f);
            }
        }

        private void Awake()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null) col.isTrigger = true;
        }

        private void Start()
        {
            if (playOnStart && (!_hasPlayed || !playOnce))
            {
                PlayCutscene();
            }
        }

        private void OnDestroy()
        {
            if (_isPlaying)
            {
                CleanupRuntimeState();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_isPlaying) return;
            if (playOnce && _hasPlayed) return;
            if (!IsPlayerCollider(other)) return;

            PlayCutscene();
        }

        private void Update()
        {
            if (!_isPlaying) return;

            if (allowSkipWithEscape && WasEscapePressed())
            {
                StopCutscene();
                return;
            }

            if (_fallbackWaitingInput && WasAdvancePressed())
            {
                _fallbackAdvancePressed = true;
            }
        }

        [ContextMenu("Запустить кат-сцену")]
        public void PlayCutscene()
        {
            if (_isPlaying) return;
            if (!Application.isPlaying) return;

            _hasPlayed = true;
            _isPlaying = true;
            _playRoutine = StartCoroutine(RunCutsceneRoutine());
        }

        public void StopCutscene()
        {
            if (!_isPlaying) return;

            _abortedBySkip = true;
            if (_playRoutine != null)
            {
                StopCoroutine(_playRoutine);
                _playRoutine = null;
            }

            for (int i = 0; i < _activeSubRoutines.Count; i++)
            {
                if (_activeSubRoutines[i] != null) StopCoroutine(_activeSubRoutines[i]);
            }
            _activeSubRoutines.Clear();

            CleanupRuntimeState();
            _abortedBySkip = false;
            onCutsceneFinished?.Invoke();
        }

        private IEnumerator RunCutsceneRoutine()
        {
            CacheReferences();
            SaveAndLockState();

            if (showLetterboxBars)
            {
                EnsureOverlayCanvas();
                yield return AnimateLetterbox(true, 0.3f);
            }

            onCutsceneStarted?.Invoke();

            for (int i = 0; i < steps.Count; i++)
            {
                if (!_isPlaying) yield break;
                CutsceneStep step = steps[i];
                if (step == null) continue;

                if (step.waitForCompletion)
                {
                    yield return ExecuteStepRoutine(step);
                }
                else
                {
                    Coroutine sub = StartCoroutine(ExecuteStepRoutine(step));
                    _activeSubRoutines.Add(sub);
                }
            }

            if (showLetterboxBars && _runtimeOverlayGo != null)
            {
                yield return AnimateLetterbox(false, 0.25f);
            }

            CleanupRuntimeState();
            onCutsceneFinished?.Invoke();
            _playRoutine = null;
        }

        private IEnumerator ExecuteStepRoutine(CutsceneStep step)
        {
            switch (step.stepType)
            {
                case CutsceneStepType.Wait:
                    yield return new WaitForSeconds(Mathf.Max(0f, step.duration));
                    break;

                case CutsceneStepType.CameraMove:
                    yield return ExecuteCameraMove(step);
                    break;

                case CutsceneStepType.CameraReturnToPlayer:
                    yield return ExecuteCameraReturn(step);
                    break;

                case CutsceneStepType.CameraShake:
                    yield return ExecuteCameraShake(step.shakeIntensity, Mathf.Max(0.05f, step.duration));
                    break;

                case CutsceneStepType.Dialogue:
                    yield return ExecuteDialogue(step);
                    break;

                case CutsceneStepType.MoveActor:
                    yield return ExecuteMoveActor(step);
                    break;

                case CutsceneStepType.FaceDirection:
                    ExecuteFaceDirection(step);
                    break;

                case CutsceneStepType.PlayAnimation:
                    ExecutePlayAnimation(step);
                    break;

                case CutsceneStepType.SetObjectActive:
                    if (step.targetObject != null) step.targetObject.SetActive(step.setActive);
                    break;

                case CutsceneStepType.UnityEventAction:
                    step.onExecute?.Invoke();
                    break;

                case CutsceneStepType.CameraRotate:
                    yield return ExecuteCameraRotate(step);
                    break;

                case CutsceneStepType.SpawnPrefab:
                    ExecuteSpawnPrefab(step);
                    break;

                case CutsceneStepType.JoJoOverlay:
                    ExecuteJoJoOverlay(step);
                    break;
            }
        }

        private IEnumerator ExecuteCameraMove(CutsceneStep step)
        {
            if (_mainCam == null) yield break;

            if (_camFollow != null && _camFollow.enabled)
            {
                _camFollow.enabled = false;
            }
            _cameraTakenOver = true;

            Vector3 startPos = _mainCam.transform.position;
            Vector2 target2D = step.cameraTargetPoint != null
                ? (Vector2)step.cameraTargetPoint.position
                : step.cameraFallbackPos;
            Vector3 endPos = new Vector3(target2D.x, target2D.y, startPos.z);

            float startOrtho = _mainCam.orthographicSize;
            float endOrtho = step.changeOrthoSize ? Mathf.Max(1f, step.targetOrthoSize) : startOrtho;
            float dur = Mathf.Max(0f, step.duration);

            if (dur <= 0.001f)
            {
                _mainCam.transform.position = endPos;
                _mainCam.orthographicSize = endOrtho;
                yield break;
            }

            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float eased = step.easeCurve != null ? step.easeCurve.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u);
                _mainCam.transform.position = Vector3.LerpUnclamped(startPos, endPos, eased);
                _mainCam.orthographicSize = Mathf.LerpUnclamped(startOrtho, endOrtho, eased);
                yield return null;
            }

            _mainCam.transform.position = endPos;
            _mainCam.orthographicSize = endOrtho;
        }

        private IEnumerator ExecuteCameraReturn(CutsceneStep step)
        {
            if (_mainCam == null) yield break;

            Vector3 startPos = _mainCam.transform.position;
            Vector3 targetXY = _playerController != null ? _playerController.transform.position : startPos;
            if (_camFollow != null && _camFollow.Target != null)
            {
                targetXY = _camFollow.Target.position + (Vector3)_camFollow.Offset;
            }
            Vector3 endPos = new Vector3(targetXY.x, targetXY.y, startPos.z);

            float startOrtho = _mainCam.orthographicSize;
            float endOrtho = _cameraStateSaved ? _savedOrthoSize : startOrtho;
            float dur = Mathf.Max(0f, step.duration);

            if (dur > 0.001f)
            {
                float t = 0f;
                while (t < dur)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    float eased = step.easeCurve != null ? step.easeCurve.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u);
                    _mainCam.transform.position = Vector3.LerpUnclamped(startPos, endPos, eased);
                    _mainCam.orthographicSize = Mathf.LerpUnclamped(startOrtho, endOrtho, eased);
                    yield return null;
                }
            }

            _mainCam.transform.position = endPos;
            _mainCam.orthographicSize = endOrtho;

            if (_camFollow != null && _cameraStateSaved)
            {
                _camFollow.enabled = _savedCamFollowEnabled;
            }
            _cameraTakenOver = false;
        }

        private IEnumerator ExecuteCameraShake(float intensity, float duration)
        {
            if (_mainCam == null) yield break;

            Vector3 origin = _mainCam.transform.position;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float fade = 1f - Mathf.Clamp01(elapsed / duration);
                Vector2 offset = Random.insideUnitCircle * (intensity * fade);
                _mainCam.transform.position = new Vector3(origin.x + offset.x, origin.y + offset.y, origin.z);
                yield return null;
            }
            _mainCam.transform.position = origin;
        }

        private IEnumerator ExecuteDialogue(CutsceneStep step)
        {
            if (step.dialogueLines == null || step.dialogueLines.Count == 0) yield break;

            if (DialogueManager.Instance != null)
            {
                bool finished = false;
                DialogueManager.Instance.PlaySequence(step.dialogueLines, () => finished = true);
                while (!finished && _isPlaying)
                {
                    yield return null;
                }
                yield break;
            }

            // Встроенный fallback UI, если на сцене нет DialogueManager
            EnsureOverlayCanvas();
            EnsureFallbackDialogueUI();
            _fallbackDialoguePanel.SetActive(true);

            for (int i = 0; i < step.dialogueLines.Count; i++)
            {
                if (!_isPlaying) break;
                DialogueLine line = step.dialogueLines[i];
                if (line == null) continue;

                _fallbackSpeakerText.text = string.IsNullOrEmpty(line.speakerName) ? "..." : line.speakerName;
                _fallbackSpeakerText.color = line.speakerColor;
                _fallbackBodyText.text = line.text;

                _fallbackAdvancePressed = false;
                _fallbackWaitingInput = true;
                float autoTimer = line.autoAdvanceDelay > 0f ? line.autoAdvanceDelay : -1f;

                while (_isPlaying && !_fallbackAdvancePressed)
                {
                    if (autoTimer > 0f)
                    {
                        autoTimer -= Time.deltaTime;
                        if (autoTimer <= 0f) break;
                    }
                    yield return null;
                }

                _fallbackWaitingInput = false;
                yield return null;
            }

            if (_fallbackDialoguePanel != null) _fallbackDialoguePanel.SetActive(false);
        }

        private IEnumerator ExecuteMoveActor(CutsceneStep step)
        {
            Transform actorT = ResolveActorTransform(step.usePlayerAsActor, step.actor);
            if (actorT == null) yield break;

            Vector3 targetWorld = step.moveTargetPoint != null
                ? step.moveTargetPoint.position
                : new Vector3(step.moveFallbackPos.x, step.moveFallbackPos.y, actorT.position.z);

            float speed = Mathf.Max(0.1f, step.moveSpeed);
            Animator anim = actorT.GetComponentInChildren<Animator>();
            bool hasMoveParam = !string.IsNullOrEmpty(step.animatorMoveParam) && HasAnimatorParameter(anim, step.animatorMoveParam);

            if (step.autoFlipX && Mathf.Abs(targetWorld.x - actorT.position.x) > 0.05f)
            {
                ApplyFacing(actorT, targetWorld.x > actorT.position.x);
            }

            if (hasMoveParam) SetAnimatorMove(anim, step.animatorMoveParam, step.animatorMoveValue);

            var rb = actorT.GetComponent<Rigidbody2D>();
            var navAgent = actorT.GetComponent<UnityEngine.AI.NavMeshAgent>();
            bool hadNavAgent = navAgent != null && navAgent.enabled;
            if (hadNavAgent) navAgent.enabled = false;

            float initialDist = Vector2.Distance(actorT.position, targetWorld);
            float maxDuration = Mathf.Max(2.5f, (initialDist / speed) + 2.5f);
            float elapsed = 0f;

            while (_isPlaying && elapsed < maxDuration)
            {
                elapsed += Time.deltaTime;
                Vector3 pos = actorT.position;
                float dx = targetWorld.x - pos.x;
                float dy = targetWorld.y - pos.y;

                if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic && Mathf.Abs(dy) < 2.2f)
                {
                    // При шаге по земле двигаем только по X, сохраняя гравитацию и не вдавливая в пол
                    if (Mathf.Abs(dx) <= 0.14f) break;
                    float dirX = Mathf.Sign(dx);
                    rb.linearVelocity = new Vector2(dirX * speed, rb.linearVelocity.y);
                }
                else
                {
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist <= 0.08f) break;
                    Vector3 next = Vector3.MoveTowards(pos, new Vector3(targetWorld.x, targetWorld.y, pos.z), speed * Time.deltaTime);
                    actorT.position = next;
                }
                yield return null;
            }

            if (hadNavAgent && navAgent != null) navAgent.enabled = true;

            if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }
            if (hasMoveParam) SetAnimatorMove(anim, step.animatorMoveParam, 0f);
        }

        private void ExecuteFaceDirection(CutsceneStep step)
        {
            Transform actorT = ResolveActorTransform(step.usePlayerAsActor, step.actor);
            if (actorT == null) return;

            bool shouldFaceRight = step.faceRight;
            if (step.lookAtTarget != null)
            {
                shouldFaceRight = step.lookAtTarget.position.x >= actorT.position.x;
            }
            ApplyFacing(actorT, shouldFaceRight);
        }

        private IEnumerator ExecuteCameraRotate(CutsceneStep step)
        {
            if (_mainCam == null) yield break;

            if (_camFollow != null && _camFollow.enabled)
            {
                _camFollow.enabled = false;
            }
            _cameraTakenOver = true;

            float startZ = _mainCam.transform.eulerAngles.z;
            float endZ = step.targetRotationZ;
            Vector3 originPos = _mainCam.transform.position;
            float baseOrtho = _mainCam.orthographicSize;
            float dur = Mathf.Max(0.1f, step.duration);

            bool shouldFlipPlayer = step.flipPlayerWithCamera && _playerController != null && _playerRb != null;
            bool playerFlipped = false;
            float playerStartZ = shouldFlipPlayer ? _playerController.transform.eulerAngles.z : 0f;
            bool targetInverted = Mathf.Abs(Mathf.DeltaAngle(endZ, 180f)) < 45f;
            // The room's gravity can flip without turning the whole view upside down.
            // Keep camera-only rotations working when the step does not flip the player.
            float cameraEndZ = step.flipPlayerWithCamera ? startZ : endZ;

            float t = 0f;
            while (t < dur && _isPlaying)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float eased = step.easeCurve != null ? step.easeCurve.Evaluate(u) : Mathf.SmoothStep(0f, 1f, u);

                float currentZ = Mathf.LerpAngle(startZ, cameraEndZ, eased);
                _mainCam.transform.rotation = Quaternion.Euler(0f, 0f, currentZ);

                if (shouldFlipPlayer)
                {
                    float pu = Mathf.Clamp01((u - 0.25f) / 0.45f);
                    float pe = Mathf.SmoothStep(0f, 1f, pu);
                    _playerController.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(playerStartZ, endZ, pe));

                    if (!playerFlipped && u >= 0.35f)
                    {
                        playerFlipped = true;
                        _playerController.SetGravityInverted(targetInverted);
                        _playerRb.gravityScale = targetInverted
                            ? -Mathf.Abs(_playerController.BaseGravityScale)
                            : Mathf.Abs(_playerController.BaseGravityScale);
                    }
                }

                if (step.shakeIntensity > 0.001f)
                {
                    float rumble = Mathf.Sin(u * Mathf.PI) * step.shakeIntensity;
                    Vector2 off = Random.insideUnitCircle * rumble;
                    _mainCam.transform.position = new Vector3(originPos.x + off.x, originPos.y + off.y, originPos.z);
                }

                if (Mathf.Abs(step.zoomPulseAmount) > 0.001f)
                {
                    _mainCam.orthographicSize = Mathf.Max(1f, baseOrtho + Mathf.Sin(u * Mathf.PI) * step.zoomPulseAmount);
                }

                yield return null;
            }

            _mainCam.transform.rotation = Quaternion.Euler(0f, 0f, cameraEndZ);
            if (shouldFlipPlayer)
            {
                _playerController.SetGravityInverted(targetInverted);
            }
            _mainCam.transform.position = originPos;
            _mainCam.orthographicSize = baseOrtho;
        }

        private void ExecuteSpawnPrefab(CutsceneStep step)
        {
            if (step.prefabToSpawn == null) return;
            Vector3 pos = step.spawnPoint != null
                ? step.spawnPoint.position
                : new Vector3(step.spawnFallbackPos.x, step.spawnFallbackPos.y, 0f);
            GameObject spawned = Instantiate(step.prefabToSpawn, pos, Quaternion.identity);
            if (step.spawnDestroyAfter > 0f && spawned != null)
            {
                Destroy(spawned, step.spawnDestroyAfter);
            }
        }

        private void ExecuteJoJoOverlay(CutsceneStep step)
        {
            if (!step.showJoJoOverlay)
            {
                if (_joJoOverlayRoot != null) _joJoOverlayRoot.SetActive(false);
                return;
            }

            EnsureOverlayCanvas();
            if (_joJoOverlayRoot == null)
            {
                _joJoOverlayRoot = new GameObject("JoJoOverlay", typeof(RectTransform));
                _joJoOverlayRoot.transform.SetParent(_runtimeOverlayGo.transform, false);
                var rt = _joJoOverlayRoot.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                CreateJoJoLabel(_joJoOverlayRoot.transform, "JoJoLeft", font,
                    new Vector2(0.06f, 0.45f), new Vector2(0.32f, 0.72f), 12f);
                CreateJoJoLabel(_joJoOverlayRoot.transform, "JoJoRight", font,
                    new Vector2(0.68f, 0.48f), new Vector2(0.94f, 0.75f), -10f);
            }

            string text = string.IsNullOrEmpty(step.joJoText) ? "ゴ  ゴ  ゴ  ゴ" : step.joJoText;
            foreach (var txt in _joJoOverlayRoot.GetComponentsInChildren<Text>(true))
            {
                txt.text = text;
            }
            _joJoOverlayRoot.SetActive(true);
        }

        private static void CreateJoJoLabel(Transform parent, string labelName, Font font, Vector2 anchorMin, Vector2 anchorMax, float rotZ)
        {
            var go = new GameObject(labelName, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localRotation = Quaternion.Euler(0f, 0f, rotZ);

            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = 44;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = new Color(0.75f, 0.25f, 1f, 0.95f);
            t.raycastTarget = false;
        }

        private void ExecutePlayAnimation(CutsceneStep step)
        {
            Transform actorT = ResolveActorTransform(step.usePlayerAsActor, step.actor);
            if (actorT == null) return;

            Animator anim = actorT.GetComponentInChildren<Animator>();
            if (anim == null) return;

            if (!string.IsNullOrEmpty(step.animatorTrigger))
            {
                anim.SetTrigger(step.animatorTrigger);
            }
            if (!string.IsNullOrEmpty(step.animatorStateName))
            {
                anim.Play(step.animatorStateName, 0, 0f);
            }
        }

        private Transform ResolveActorTransform(bool usePlayer, Transform explicitActor)
        {
            if (usePlayer)
            {
                if (_playerController != null) return _playerController.transform;
                var p = FindFirstObjectByType<PlayerController2D>();
                return p != null ? p.transform : null;
            }
            return explicitActor;
        }

        private static void ApplyFacing(Transform actorT, bool faceRight)
        {
            Vector3 scale = actorT.localScale;
            float absX = Mathf.Abs(scale.x) > 0.001f ? Mathf.Abs(scale.x) : 1f;

            // Враги (EnemyAIController2D) в рантайме разворачиваются через SpriteRenderer.flipX.
            // Если кат-сцена отражает их отрицательным localScale, ИИ затем тоже выставит flipX —
            // спрайт зеркалится дважды и враг идёт/бьёт спиной к игроку. Поэтому для врагов
            // переворачиваем через flipX, а scale оставляем положительным.
            if (actorT.GetComponent<EnemyAIController2D>() != null)
            {
                var sr = actorT.GetComponent<SpriteRenderer>();
                if (sr != null) sr.flipX = !faceRight;
                scale.x = absX;
                actorT.localScale = scale;
                return;
            }

            scale.x = faceRight ? absX : -absX;
            actorT.localScale = scale;
        }

        private static bool HasAnimatorParameter(Animator anim, string paramName)
        {
            if (anim == null || string.IsNullOrEmpty(paramName)) return false;
            var parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name == paramName) return true;
            }
            return false;
        }

        private static void SetAnimatorMove(Animator anim, string paramName, float value)
        {
            if (anim == null) return;
            var parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].name != paramName) continue;
                if (parameters[i].type == AnimatorControllerParameterType.Float)
                {
                    anim.SetFloat(paramName, value);
                }
                else if (parameters[i].type == AnimatorControllerParameterType.Bool)
                {
                    anim.SetBool(paramName, value > 0.01f);
                }
                else if (parameters[i].type == AnimatorControllerParameterType.Int)
                {
                    anim.SetInteger(paramName, Mathf.RoundToInt(value));
                }
                return;
            }
        }

        private void CacheReferences()
        {
            if (_playerController == null) _playerController = FindFirstObjectByType<PlayerController2D>();
            if (_playerController != null)
            {
                _fencingPlayer = _playerController.GetComponent<FencingPlayer>();
                _focusController = _playerController.GetComponent<PlayerFocusController>();
                _magicManager = _playerController.GetComponent<PlayerMagicManager>();
                _playerRb = _playerController.GetComponent<Rigidbody2D>();
            }

            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam != null && _camFollow == null) _camFollow = _mainCam.GetComponent<CameraFollow2D>();
        }

        private void SaveAndLockState()
        {
            if (_mainCam != null && !_cameraStateSaved)
            {
                _savedOrthoSize = _mainCam.orthographicSize;
                _savedCamRotZ = _mainCam.transform.eulerAngles.z;
                _savedCamFollowEnabled = _camFollow != null && _camFollow.enabled;
                _cameraStateSaved = true;
            }

            if (lockPlayerControl && _playerController != null && !_playerStateSaved)
            {
                _savedPlayerCtrlEnabled = _playerController.enabled;
                _savedFencingEnabled = _fencingPlayer != null && _fencingPlayer.enabled;
                _savedFocusEnabled = _focusController != null && _focusController.enabled;
                _savedMagicEnabled = _magicManager != null && _magicManager.enabled;
                _playerStateSaved = true;

                _playerController.enabled = false;
                if (_fencingPlayer != null) _fencingPlayer.enabled = false;
                if (_focusController != null) _focusController.enabled = false;
                if (_magicManager != null) _magicManager.enabled = false;

                if (_playerRb != null)
                {
                    _playerRb.linearVelocity = new Vector2(0f, _playerRb.linearVelocity.y);
                }
            }
        }

        private void CleanupRuntimeState()
        {
            _isPlaying = false;
            _fallbackWaitingInput = false;

            if (_cameraTakenOver && _mainCam != null && _cameraStateSaved)
            {
                _mainCam.orthographicSize = _savedOrthoSize;
                if (_abortedBySkip)
                {
                    _mainCam.transform.rotation = Quaternion.Euler(0f, 0f, _savedCamRotZ);
                }
            }
            if (_camFollow != null && _cameraStateSaved)
            {
                _camFollow.enabled = _savedCamFollowEnabled;
            }
            _cameraTakenOver = false;
            _cameraStateSaved = false;

            if (_playerStateSaved)
            {
                if (_abortedBySkip && _playerController != null)
                {
                    _playerController.SetGravityInverted(false);
                }
                if (_playerController != null) _playerController.enabled = _savedPlayerCtrlEnabled;
                if (_fencingPlayer != null) _fencingPlayer.enabled = _savedFencingEnabled;
                if (_focusController != null) _focusController.enabled = _savedFocusEnabled;
                if (_magicManager != null) _magicManager.enabled = _savedMagicEnabled;
                _playerStateSaved = false;
            }

            if (_runtimeOverlayGo != null)
            {
                Destroy(_runtimeOverlayGo);
                _runtimeOverlayGo = null;
                _topBarRect = null;
                _bottomBarRect = null;
                _fallbackDialoguePanel = null;
                _joJoOverlayRoot = null;
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (_runtimeOverlayGo != null) return;

            _runtimeOverlayGo = new GameObject($"[CutsceneOverlay]_{name}");
            var canvas = _runtimeOverlayGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            _runtimeOverlayGo.AddComponent<CanvasScaler>();
            _runtimeOverlayGo.AddComponent<GraphicRaycaster>();

            _topBarRect = CreateLetterboxBar(_runtimeOverlayGo.transform, "TopBar", true);
            _bottomBarRect = CreateLetterboxBar(_runtimeOverlayGo.transform, "BottomBar", false);
        }

        private static RectTransform CreateLetterboxBar(Transform parent, string barName, bool top)
        {
            var go = new GameObject(barName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = Color.black;
            img.raycastTarget = false;

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = top ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
            rt.anchorMax = top ? new Vector2(1f, 1f) : new Vector2(1f, 0f);
            rt.pivot = top ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(0f, 0f);
            return rt;
        }

        private IEnumerator AnimateLetterbox(bool show, float duration)
        {
            if (_topBarRect == null || _bottomBarRect == null) yield break;

            float targetHeight = show ? 78f : 0f;
            float startHeight = _topBarRect.sizeDelta.y;
            float t = 0f;

            while (t < duration)
            {
                t += Time.deltaTime;
                float h = Mathf.Lerp(startHeight, targetHeight, Mathf.Clamp01(t / duration));
                _topBarRect.sizeDelta = new Vector2(0f, h);
                _bottomBarRect.sizeDelta = new Vector2(0f, h);
                yield return null;
            }

            _topBarRect.sizeDelta = new Vector2(0f, targetHeight);
            _bottomBarRect.sizeDelta = new Vector2(0f, targetHeight);
        }

        private void EnsureFallbackDialogueUI()
        {
            if (_fallbackDialoguePanel != null) return;

            _fallbackDialoguePanel = new GameObject("FallbackDialoguePanel", typeof(RectTransform), typeof(Image));
            _fallbackDialoguePanel.transform.SetParent(_runtimeOverlayGo.transform, false);
            var bg = _fallbackDialoguePanel.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.07f, 0.11f, 0.92f);

            var panelRt = _fallbackDialoguePanel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.15f, 0.12f);
            panelRt.anchorMax = new Vector2(0.85f, 0.30f);
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var speakerGo = new GameObject("Speaker", typeof(RectTransform), typeof(Text));
            speakerGo.transform.SetParent(_fallbackDialoguePanel.transform, false);
            var spRt = speakerGo.GetComponent<RectTransform>();
            spRt.anchorMin = new Vector2(0.03f, 0.68f);
            spRt.anchorMax = new Vector2(0.97f, 0.94f);
            spRt.offsetMin = Vector2.zero;
            spRt.offsetMax = Vector2.zero;
            _fallbackSpeakerText = speakerGo.GetComponent<Text>();
            _fallbackSpeakerText.font = font;
            _fallbackSpeakerText.fontSize = 22;
            _fallbackSpeakerText.fontStyle = FontStyle.Bold;

            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
            bodyGo.transform.SetParent(_fallbackDialoguePanel.transform, false);
            var bodyRt = bodyGo.GetComponent<RectTransform>();
            bodyRt.anchorMin = new Vector2(0.03f, 0.16f);
            bodyRt.anchorMax = new Vector2(0.97f, 0.66f);
            bodyRt.offsetMin = Vector2.zero;
            bodyRt.offsetMax = Vector2.zero;
            _fallbackBodyText = bodyGo.GetComponent<Text>();
            _fallbackBodyText.font = font;
            _fallbackBodyText.fontSize = 19;
            _fallbackBodyText.color = Color.white;

            var hintGo = new GameObject("Hint", typeof(RectTransform), typeof(Text));
            hintGo.transform.SetParent(_fallbackDialoguePanel.transform, false);
            var hintRt = hintGo.GetComponent<RectTransform>();
            hintRt.anchorMin = new Vector2(0.55f, 0.02f);
            hintRt.anchorMax = new Vector2(0.98f, 0.18f);
            hintRt.offsetMin = Vector2.zero;
            hintRt.offsetMax = Vector2.zero;
            var hintText = hintGo.GetComponent<Text>();
            hintText.font = font;
            hintText.fontSize = 13;
            hintText.alignment = TextAnchor.LowerRight;
            hintText.color = new Color(0.7f, 0.75f, 0.85f, 0.85f);
            hintText.text = "[Space / E / ЛКМ] — далее";
        }

        private static bool IsPlayerCollider(Collider2D col)
        {
            if (col == null) return false;
            return col.CompareTag("Player") || col.GetComponentInParent<PlayerController2D>() != null;
        }

        private static bool WasEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
#endif
            try { return Input.GetKeyDown(KeyCode.Escape); } catch { return false; }
        }

        private static bool WasAdvancePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) return true;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                return true;
#endif
            try
            {
                return Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return);
            }
            catch { return false; }
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box != null)
            {
                Gizmos.color = new Color(0.25f, 0.85f, 1f, 0.18f);
                Vector3 center = transform.TransformPoint(box.offset);
                Vector3 size = Vector3.Scale(box.size, transform.lossyScale);
                Gizmos.DrawCube(center, size);
                Gizmos.color = new Color(0.25f, 0.85f, 1f, 0.9f);
                Gizmos.DrawWireCube(center, size);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (steps == null) return;

            for (int i = 0; i < steps.Count; i++)
            {
                CutsceneStep s = steps[i];
                if (s == null) continue;

                if (s.stepType == CutsceneStepType.CameraMove)
                {
                    Vector3 camPos = s.cameraTargetPoint != null
                        ? s.cameraTargetPoint.position
                        : new Vector3(s.cameraFallbackPos.x, s.cameraFallbackPos.y, 0f);
                    float ortho = s.changeOrthoSize ? Mathf.Max(1f, s.targetOrthoSize) : 5.5f;
                    float h = ortho * 2f;
                    float w = h * (16f / 9f);

                    Gizmos.color = new Color(1f, 0.78f, 0.2f, 0.9f);
                    Gizmos.DrawWireCube(camPos, new Vector3(w, h, 0.1f));
                    Gizmos.DrawSphere(camPos, 0.22f);
                }
                else if (s.stepType == CutsceneStepType.MoveActor)
                {
                    Transform actorT = s.actor;
                    Vector3 to = s.moveTargetPoint != null
                        ? s.moveTargetPoint.position
                        : new Vector3(s.moveFallbackPos.x, s.moveFallbackPos.y, 0f);

                    Gizmos.color = new Color(0.35f, 1f, 0.45f, 0.9f);
                    if (actorT != null)
                    {
                        Gizmos.DrawLine(actorT.position, to);
                    }
                    Gizmos.DrawSphere(to, 0.2f);
                }
            }
        }
    }
}
