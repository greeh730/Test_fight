using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет первой интерактивной фазой вступления (Омега в пустоте):
    /// спокойное дыхание и частицы Архе, реакция на «взгляд» игрока при наведении,
    /// осознанный отклик в момент ЛКМ и плавное приближение камеры.
    /// </summary>
    [DisallowMultipleComponent]
    public class IntroVoidCameraAndPoint : MonoBehaviour
    {
        [Header("--- References ---")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Transform whitePointTransform;
        [SerializeField] private Collider2D whitePointCollider;
        [SerializeField] private SpriteRenderer pointCoreRenderer;
        [SerializeField] private SpriteRenderer pointGlowRenderer;
        [SerializeField] private TrailRenderer omegaMotionTrail;
        [SerializeField] private OmegaArcheParticles omegaParticles;
        [SerializeField] private IntroCursorUI cursorUI;

        [Header("--- 1. Calm Breathing & Arche Aura ---")]
        [SerializeField] private float pointBaseScale = 0.34f;
        [SerializeField] private float breathCycleDuration = 4.0f;
        [SerializeField] private float breathScaleAmplitude = 0.016f;
        [SerializeField] private float glowBaseScale = 2.15f;
        [SerializeField] private float glowBaseAlpha = 0.24f;
        [SerializeField] private float glowBreathAlphaAmplitude = 0.08f;
        [SerializeField] private float baseCoreEmission = 3.2f;
        [SerializeField] private float baseCoronaIntensity = 0.55f;

        [Header("--- 2. Gaze Awareness (Реакция на взгляд и ЛКМ) ---")]
        [SerializeField] private float pointHoverScaleMultiplier = 1.16f;
        [SerializeField] private float hoverGlowAlpha = 0.42f;
        [SerializeField] private float hoverGlowScaleMultiplier = 1.22f;
        [Tooltip("Едва заметный сдвиг ядра/ореола в сторону взгляда игрока при наведении")]
        [SerializeField] private float gazeShiftDistance = 0.03f;
        [SerializeField] private float gatherDuration = 0.14f;
        [SerializeField] private float gatherCoreScaleMultiplier = 0.84f;
        [SerializeField] private float releaseFlareScaleMultiplier = 1.18f;
        [SerializeField] private float acknowledgeOutwardImpulse = 0.65f;

        [Header("--- Cursor Look-Around ---")]
        [SerializeField] private float cursorLookMaxOffset = 0.55f;
        [SerializeField] private float cutsceneCursorLookMaxOffset = 0.15f;
        [SerializeField] private bool allowCursorLookInCutscene = true;
        [SerializeField] private float cursorLookSmoothTime = 0.18f;

        [Header("--- Click & Zoom ---")]
        [SerializeField] private float startOrthoSize = 6.0f;
        [SerializeField] private float zoomedOrthoSize = 0.97f;
        [SerializeField] private float zoomDuration = 1.4f;
        [SerializeField] private float fallbackHoverWorldRadius = 0.55f;

        [Header("--- Events ---")]
        public UnityEvent onPointClicked;
        public UnityEvent onZoomCompleted;

        public event Action OnZoomFinished;

        public bool IsAwaitingClick => _awaitingClick;
        public float ZoomedOrthoSize => zoomedOrthoSize;

        private bool _awaitingClick = true;
        private bool _isZooming;
        private bool _isHoveringPoint;

        private Vector3 _baseCameraPos;
        private Vector3 _scriptedCameraPos;
        private Vector3 _basePointPos;
        private Vector2 _cameraOffsetVelocity;
        private Vector2 _currentCameraOffset;
        private Vector2 _latestPointerWorld;
        private float _cursorLookWeight = 1f;

        private float _breathPhase;
        private float _breathWeight = 1f;
        private float _hoverBlend;
        private float _clickScaleOverride = 1f;
        private float _clickGlowBonus;
        private float _speechScaleMultiplier = 1f;
        private float _speechEmissionBonus;
        private float _speechCoronaBonus;

        private MaterialPropertyBlock _sphereMpb;
        private static readonly int CoreEmissionId = Shader.PropertyToID("_CoreEmission");
        private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");

        private void Awake()
        {
            if (CutsceneTrigger2D.IsEditorPreview)
            {
                enabled = false;
                return;
            }

            if (mainCamera == null) mainCamera = Camera.main;

            if (mainCamera != null)
            {
                mainCamera.orthographic = true;
                mainCamera.orthographicSize = startOrthoSize;
                _baseCameraPos = new Vector3(0f, 0f, mainCamera.transform.position.z);
                _scriptedCameraPos = _baseCameraPos;
                mainCamera.transform.position = _scriptedCameraPos;
            }

            if (whitePointTransform != null)
            {
                _basePointPos = whitePointTransform.position;
                if (pointCoreRenderer == null)
                {
                    pointCoreRenderer = whitePointTransform.GetComponent<SpriteRenderer>();
                }
                if (omegaMotionTrail == null)
                {
                    omegaMotionTrail = whitePointTransform.GetComponent<TrailRenderer>();
                }
            }

            if (omegaMotionTrail != null)
            {
                omegaMotionTrail.emitting = false;
                omegaMotionTrail.Clear();
            }
        }

        private void Start()
        {
            if (cursorUI != null)
            {
                cursorUI.ShowCursor();
            }
        }

        private void Update()
        {
            UpdateOmegaBreathingAndGaze();
            UpdateCursorCameraLook();

            if (!_awaitingClick || _isZooming) return;

            UpdatePointHover();
            CheckLeftClick();
        }

        private void UpdateOmegaBreathingAndGaze()
        {
            if (whitePointTransform == null) return;

            float dt = Time.deltaTime;
            float smoothFactor = 1f - Mathf.Exp(-10f * dt);

            bool attentive = _awaitingClick && _isHoveringPoint;
            _hoverBlend = Mathf.Lerp(_hoverBlend, attentive ? 1f : 0f, smoothFactor);

            // При наведении дыхание мягко замирает, будто Омега прислушивается ко взгляду
            float targetBreathWeight = attentive ? 0.15f : 1f;
            _breathWeight = Mathf.Lerp(_breathWeight, targetBreathWeight, 1f - Mathf.Exp(-6f * dt));

            if (breathCycleDuration > 0.05f)
            {
                _breathPhase += (dt / breathCycleDuration) * _breathWeight;
                if (_breathPhase > 1f) _breathPhase -= 1f;
            }

            // Органичная асимметричная кривая дыхания (чуть спокойнее на выдохе)
            float wave = Mathf.Sin(_breathPhase * Mathf.PI * 2f);
            float breathValue = wave * 0.65f + Mathf.Sin(_breathPhase * Mathf.PI * 4f) * 0.12f;

            float hoverMult = Mathf.Lerp(1f, pointHoverScaleMultiplier, _hoverBlend);
            float coreScale = (pointBaseScale + breathValue * breathScaleAmplitude * _breathWeight) * hoverMult * _clickScaleOverride * _speechScaleMultiplier;
            whitePointTransform.localScale = new Vector3(coreScale, coreScale, 1f);

            // Тончайший сдвиг в сторону взгляда игрока при наведении (только пока ждём клик)
            if (_awaitingClick)
            {
                Vector2 gazeDir = (_latestPointerWorld - (Vector2)_basePointPos);
                if (gazeDir.sqrMagnitude > 0.0001f) gazeDir.Normalize();
                Vector3 targetPos = _basePointPos + (Vector3)(gazeDir * (gazeShiftDistance * _hoverBlend));
                whitePointTransform.position = Vector3.Lerp(whitePointTransform.position, targetPos, smoothFactor);
            }
            else
            {
                whitePointTransform.position = _basePointPos;
            }

            if (pointGlowRenderer != null)
            {
                float glowScale = glowBaseScale * Mathf.Lerp(1f, hoverGlowScaleMultiplier, _hoverBlend) + breathValue * 0.18f * _breathWeight;
                pointGlowRenderer.transform.localScale = new Vector3(glowScale, glowScale, 1f);

                float baseAlpha = Mathf.Lerp(glowBaseAlpha, hoverGlowAlpha, _hoverBlend);
                float alpha = Mathf.Clamp01(baseAlpha + breathValue * glowBreathAlphaAmplitude * _breathWeight + _clickGlowBonus);
                Color c = pointGlowRenderer.color;
                c.a = alpha;
                pointGlowRenderer.color = c;
            }

            if (pointCoreRenderer != null)
            {
                if (_sphereMpb == null) _sphereMpb = new MaterialPropertyBlock();
                pointCoreRenderer.GetPropertyBlock(_sphereMpb);
                float emission = baseCoreEmission + breathValue * 0.16f * _breathWeight + _hoverBlend * 0.55f + _clickGlowBonus * 2.5f + _speechEmissionBonus;
                float corona = baseCoronaIntensity + breathValue * 0.04f * _breathWeight + _hoverBlend * 0.20f + _clickGlowBonus * 0.9f + _speechCoronaBonus;
                _sphereMpb.SetFloat(CoreEmissionId, Mathf.Max(0.1f, emission));
                _sphereMpb.SetFloat(CoronaIntensityId, Mathf.Max(0f, corona));
                pointCoreRenderer.SetPropertyBlock(_sphereMpb);
            }
        }

        public Vector3 OmegaBasePosition => _basePointPos;

        public void SetOmegaBasePosition(Vector3 worldPos)
        {
            _basePointPos = worldPos;
            if (whitePointTransform != null)
            {
                whitePointTransform.position = worldPos;
            }
        }

        public void SetOmegaActive(bool active)
        {
            if (whitePointTransform != null)
            {
                whitePointTransform.gameObject.SetActive(active);
            }
        }

        public void SetScriptedCameraPosition(Vector3 worldPos)
        {
            _scriptedCameraPos = new Vector3(worldPos.x, worldPos.y, _baseCameraPos.z);
            ApplyCameraTransform();
        }

        public void SetCursorLookWeight(float weight01)
        {
            _cursorLookWeight = Mathf.Clamp01(weight01);
        }

        public void SetSpeechPulse(float scaleMultiplier, float emissionBonus, float coronaBonus)
        {
            _speechScaleMultiplier = Mathf.Max(0.1f, scaleMultiplier);
            _speechEmissionBonus = emissionBonus;
            _speechCoronaBonus = coronaBonus;
        }

        private Vector3 _prevOmegaPos;
        private Vector2 _smoothedOmegaRearDir = Vector2.down;
        private bool _hasPrevOmegaPos;

        private void LateUpdate()
        {
            if (whitePointTransform == null || omegaMotionTrail == null) return;
            Vector3 currentPos = whitePointTransform.position;
            if (!_hasPrevOmegaPos)
            {
                _prevOmegaPos = currentPos;
                _hasPrevOmegaPos = true;
            }

            if (omegaMotionTrail.transform != whitePointTransform)
            {
                Vector2 delta = (Vector2)(currentPos - _prevOmegaPos);
                if (delta.sqrMagnitude > 0.000001f)
                {
                    _smoothedOmegaRearDir = Vector2.Lerp(_smoothedOmegaRearDir, -delta.normalized, 1f - Mathf.Exp(-18f * Time.deltaTime));
                    if (_smoothedOmegaRearDir.sqrMagnitude > 0.0001f) _smoothedOmegaRearDir.Normalize();
                }

                float rearDist = 0.095f * (whitePointTransform.localScale.x / Mathf.Max(0.01f, pointBaseScale));
                omegaMotionTrail.transform.position = currentPos + (Vector3)(_smoothedOmegaRearDir * rearDist);
            }

            _prevOmegaPos = currentPos;
        }

        public void SetOmegaTrailEmitting(bool emitting, Vector2? initialMoveDirection = null)
        {
            if (omegaMotionTrail == null) return;
            if (initialMoveDirection.HasValue && initialMoveDirection.Value.sqrMagnitude > 0.0001f)
            {
                _smoothedOmegaRearDir = -initialMoveDirection.Value.normalized;
            }
            if (whitePointTransform != null)
            {
                _prevOmegaPos = whitePointTransform.position;
                _hasPrevOmegaPos = true;
                if (omegaMotionTrail.transform != whitePointTransform)
                {
                    omegaMotionTrail.transform.position = whitePointTransform.position + (Vector3)(_smoothedOmegaRearDir * 0.095f);
                }
            }
            if (emitting) omegaMotionTrail.Clear();
            omegaMotionTrail.emitting = emitting;
        }

        private void UpdateCursorCameraLook()
        {
            if (mainCamera == null) return;

            bool lookEnabled = _awaitingClick || allowCursorLookInCutscene;
            Vector2 screenPos = IntroCursorUI.GetPointerScreenPosition();

            Vector2 targetOffset = Vector2.zero;
            if (lookEnabled && _cursorLookWeight > 0.001f)
            {
                float normX = Screen.width > 0 ? Mathf.Clamp((screenPos.x / Screen.width) * 2f - 1f, -1f, 1f) : 0f;
                float normY = Screen.height > 0 ? Mathf.Clamp((screenPos.y / Screen.height) * 2f - 1f, -1f, 1f) : 0f;

                float zoomT = Mathf.InverseLerp(startOrthoSize, zoomedOrthoSize, mainCamera.orthographicSize);
                float maxOffset = Mathf.Lerp(cursorLookMaxOffset, cutsceneCursorLookMaxOffset, zoomT) * _cursorLookWeight;
                targetOffset = new Vector2(normX, normY) * maxOffset;
            }

            _currentCameraOffset = Vector2.SmoothDamp(_currentCameraOffset, targetOffset, ref _cameraOffsetVelocity, cursorLookSmoothTime);
            ApplyCameraTransform();
        }

        private void ApplyCameraTransform()
        {
            if (mainCamera == null) return;
            mainCamera.transform.position = new Vector3(
                _scriptedCameraPos.x + _currentCameraOffset.x,
                _scriptedCameraPos.y + _currentCameraOffset.y,
                _scriptedCameraPos.z);
        }

        private void UpdatePointHover()
        {
            if (mainCamera == null) return;

            Vector2 screenPos = IntroCursorUI.GetPointerScreenPosition();
            Vector3 worldPoint = mainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(_baseCameraPos.z)));
            _latestPointerWorld = new Vector2(worldPoint.x, worldPoint.y);

            bool hovering = false;
            if (whitePointCollider != null)
            {
                hovering = whitePointCollider.OverlapPoint(_latestPointerWorld);
            }
            else if (whitePointTransform != null)
            {
                hovering = Vector2.Distance(_latestPointerWorld, _basePointPos) <= fallbackHoverWorldRadius;
            }

            if (hovering != _isHoveringPoint)
            {
                _isHoveringPoint = hovering;
                if (cursorUI != null)
                {
                    cursorUI.SetHover(_isHoveringPoint);
                }
                if (omegaParticles != null)
                {
                    omegaParticles.SetAttentive(_isHoveringPoint);
                }
            }
        }

        private void CheckLeftClick()
        {
            if (!_isHoveringPoint) return;

            if (WasLeftMousePressedThisFrame())
            {
                TriggerZoom();
            }
        }

        private static bool WasLeftMousePressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        private void TriggerZoom()
        {
            _awaitingClick = false;
            _isZooming = true;
            _isHoveringPoint = false;

            if (cursorUI != null)
            {
                cursorUI.HideCursor();
            }

            if (omegaParticles != null)
            {
                omegaParticles.SetAttentive(false);
            }

            onPointClicked?.Invoke();
            GetComponent<IntroSoundscape>()?.Approach(zoomDuration);
            StartCoroutine(AcknowledgeAndZoomRoutine());
        }

        private IEnumerator AcknowledgeAndZoomRoutine()
        {
            // Фаза 1: короткий собранный «вдох» — Омега осознанно отвечает на взгляд игрока
            float gatherTime = Mathf.Max(0.02f, gatherDuration);
            float elapsed = 0f;
            while (elapsed < gatherTime)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / gatherTime);
                float eased = t * t;
                _clickScaleOverride = Mathf.Lerp(1f, gatherCoreScaleMultiplier, eased);
                _clickGlowBonus = Mathf.Lerp(0f, 0.25f, eased);
                yield return null;
            }

            // Фаза 2: раскрывающий импульс света + мягкий толчок частиц + плавный зум камеры
            if (omegaParticles != null && acknowledgeOutwardImpulse > 0f)
            {
                omegaParticles.PulseOutward(acknowledgeOutwardImpulse);
            }

            StartCoroutine(SettleClickPulseRoutine());

            if (mainCamera != null)
            {
                Vector3 startPos = _scriptedCameraPos;
                Vector3 targetPos = new Vector3(_basePointPos.x, _basePointPos.y, _baseCameraPos.z);
                float initialSize = mainCamera.orthographicSize;

                float zoomElapsed = 0f;
                float duration = Mathf.Max(0.05f, zoomDuration);

                while (zoomElapsed < duration)
                {
                    zoomElapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(zoomElapsed / duration);
                    float eased = t * t * (3f - 2f * t);

                    _scriptedCameraPos = Vector3.Lerp(startPos, targetPos, eased);
                    mainCamera.orthographicSize = Mathf.Lerp(initialSize, zoomedOrthoSize, eased);
                    ApplyCameraTransform();
                    yield return null;
                }

                _scriptedCameraPos = targetPos;
                mainCamera.orthographicSize = zoomedOrthoSize;
                ApplyCameraTransform();
            }

            _isZooming = false;
            onZoomCompleted?.Invoke();
            OnZoomFinished?.Invoke();
        }

        private IEnumerator SettleClickPulseRoutine()
        {
            float flareTime = 0.22f;
            float elapsed = 0f;
            while (elapsed < flareTime)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / flareTime);
                float eased = 1f - (1f - t) * (1f - t);
                _clickScaleOverride = Mathf.Lerp(gatherCoreScaleMultiplier, releaseFlareScaleMultiplier, eased);
                _clickGlowBonus = Mathf.Lerp(0.25f, 0.35f, eased);
                yield return null;
            }

            float settleTime = 0.65f;
            elapsed = 0f;
            while (elapsed < settleTime)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / settleTime);
                float eased = t * t * (3f - 2f * t);
                _clickScaleOverride = Mathf.Lerp(releaseFlareScaleMultiplier, 1f, eased);
                _clickGlowBonus = Mathf.Lerp(0.35f, 0f, eased);
                yield return null;
            }

            _clickScaleOverride = 1f;
            _clickGlowBonus = 0f;
        }

        /// <summary>
        /// Мгновенно завершает начальную фазу Омеги и зум при скипе катсцены к падению.
        /// </summary>
        public void ForceFinishForFallSkip()
        {
            StopAllCoroutines();
            _awaitingClick = false;
            _isZooming = false;
            _isHoveringPoint = false;
            _clickScaleOverride = 1f;
            _clickGlowBonus = 0f;
            _cameraOffsetVelocity = Vector2.zero;
            _currentCameraOffset = Vector2.zero;
            SetSpeechPulse(1f, 0f, 0f);
            SetOmegaTrailEmitting(false);
            SetOmegaActive(false);

            if (cursorUI != null)
            {
                cursorUI.HideCursor();
            }
            if (omegaParticles != null)
            {
                omegaParticles.SetAttentive(false);
            }
            if (mainCamera != null)
            {
                mainCamera.orthographicSize = zoomedOrthoSize;
            }
        }
    }
}
