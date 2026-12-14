using System.Collections;
using UnityEngine;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет последовательностью событий в пустоте после приближения камеры к Омеге:
    /// сборка правой сферы из 10 частиц, её смена цвета до зелёного, диалог пульсациями и уход Роберта за кадр.
    /// </summary>
    [DisallowMultipleComponent]
    public class IntroCutsceneSequencer : MonoBehaviour
    {
        [Header("--- References ---")]
        [SerializeField] private IntroVoidCameraAndPoint voidIntro;
        [SerializeField] private OmegaArcheParticles omegaParticles;
        [SerializeField] private VoidSphereVisual rightSphere;
        [SerializeField] private VoidSphereVisual leftSphere;
        [SerializeField] private VoidSphereVisual alphaEclipseSphere;
        [SerializeField] private VoidGlitchAnomaly glitchAnomaly;
        [SerializeField] private VoidFallWindFX fallWindFX;
        [SerializeField] private VoidFallShapesSpawner fallShapesSpawner;

        [Header("--- Optional Dialogue Audio Slots ---")]
        [SerializeField] private AudioSource omegaVoiceSource;
        [SerializeField] private AudioClip omegaSyllableClip;
        [SerializeField] private AudioSource robertVoiceSource;
        [SerializeField] private AudioClip robertSyllableClip;

        [Header("--- Step 1: Creation of Right Yellow Sphere ---")]
        [Tooltip("Задержка после завершения приближения камеры перед созданием жёлтой сферы")]
        [SerializeField] private float afterZoomDelay = 3.0f;
        [SerializeField] private int motesToSpend = 10;
        [SerializeField] private Vector3 rightSpherePosition = new Vector3(0.78f, 0f, 0f);
        [SerializeField] private float convergeDuration = 1.35f;
        [Range(0.1f, 0.9f)]
        [SerializeField] private float sphereEmergeStartProgress = 0.55f;

        [Header("--- Step 2: Color-Shift Pulses to Green ---")]
        [Tooltip("Пауза после того, как сфера стала жёлтой, перед началом пульсации")]
        [SerializeField] private float preColorShiftDelay = 2.0f;
        [SerializeField] private float beatDuration = 0.34f;
        [SerializeField] private float beatPeakScaleMultiplier = 1.12f;
        [SerializeField] private float beatPeakEmissionMultiplier = 1.36f;
        [SerializeField] private float finalGreenLockScaleMultiplier = 1.16f;

        [Header("--- Step 3: Dialogue (Omega vs Robert) ---")]
        [Tooltip("Пауза после того, как Роберт стал зелёным, перед репликой Омеги")]
        [SerializeField] private float preDialogueDelay = 1.5f;
        [SerializeField] private float omegaReplyPause = 0.45f;
        [SerializeField] private float[] omegaPulseDurations = new float[] { 0.42f, 0.52f, 0.46f };
        [SerializeField] private float omegaSyllableGap = 0.14f;
        [SerializeField] private float omegaSpeakPeakScale = 1.12f;
        [SerializeField] private float omegaSpeakEmissionBonus = 1.35f;
        [SerializeField] private float omegaSpeakCoronaBonus = 0.36f;

        [SerializeField] private float[] robertPulseDurations = new float[] { 0.24f, 0.20f, 0.24f, 0.30f };
        [SerializeField] private float robertSyllableGap = 0.10f;
        [SerializeField] private float robertSpeakPeakScale = 1.14f;
        [SerializeField] private float robertSpeakEmissionMultiplier = 1.38f;

        [Header("--- Step 4: Robert Exit ---")]
        [SerializeField] private float postDialogueExitDelay = 0.50f;
        [SerializeField] private bool exitLeft = false;
        [SerializeField] private float robertExitTargetX = 3.25f;
        [SerializeField] private float robertExitArcY = 0.0f;
        [SerializeField] private float robertExitDuration = 2.45f;
        [SerializeField] private float robertTrailFadeWait = 0.85f;

        [Header("--- Step 5: Slow Creation of Left Yellow Sphere (Ivo) ---")]
        [SerializeField] private float preIvoCreationDelay = 1.0f;
        [SerializeField] private int ivoMotesToSpend = 5;
        [SerializeField] private Vector3 leftSpherePosition = new Vector3(-0.78f, 0f, 0f);
        [SerializeField] private float ivoConvergeDuration = 2.25f;

        [Header("--- Step 6: Camera Pan Left & Alpha Reveal ---")]
        [SerializeField] private float postIvoPause = 0.60f;
        [SerializeField] private Vector3 alphaPosition = new Vector3(-5.65f, 0f, 0f);
        [SerializeField] private float panLeftTargetX = -5.0f;
        [SerializeField] private float panLeftDuration = 2.40f;
        [SerializeField] private float alphaPreMaterializePause = 0.35f;
        [SerializeField] private float alphaMaterializeDuration = 1.35f;
        [SerializeField] private float alphaPreTremblePause = 0.55f;
        [SerializeField] private float alphaTrembleDuration = 1.65f;
        [SerializeField] private float alphaTrembleMaxOffset = 0.08f;
        [SerializeField] private float alphaExplosionShakeIntensity = 0.11f;
        [SerializeField] private float alphaExplosionShakeDuration = 0.35f;

        [Header("--- Step 7: Return, Focus Ivo & Omega Ascend ---")]
        [SerializeField] private float postAlphaObserveDelay = 1.45f;
        [SerializeField] private Vector3 returnPreviewCameraPos = new Vector3(-0.32f, 0f, 0f);
        [SerializeField] private float panReturnDuration = 1.75f;
        [SerializeField] private float preOmegaRecallDelay = 0.35f;
        [SerializeField] private float omegaParticleRecallDuration = 0.55f;
        [SerializeField] private float omegaExitTargetY = 2.65f;
        [SerializeField] private float omegaExitDuration = 1.65f;
        [SerializeField] private float omegaTrailFadeWait = 0.75f;
        [SerializeField] private float focusIvoDuration = 1.25f;

        [Header("--- Step 8: Ivo Void Fall ---")]
        [SerializeField] private float preFallPause = 0.65f;
        [SerializeField] private bool infiniteVoidFall = true;
        [SerializeField] private float voidFallDuration = 3.20f;
        [SerializeField] private float fallAccelerationTime = 1.45f;
        [SerializeField] private float fallMaxSpeed = 6.2f;
        [SerializeField] private float fallCameraLeadY = 0.14f;
        [SerializeField] private float fallShakeAmplitude = 0.0038f;
        [SerializeField] private float fallShakeFrequency = 2.1f;
        [SerializeField] private float shapesStartAfterFallDelay = 1.5f;

        [Header("--- Step 9: Drift Into The Pit & Sphere->Ivo Crossfade ---")]
        [Tooltip("Точка, с которой начинается сам полёт вниз (лунный свет у верха шахты)")]
        [SerializeField] private Transform fallDriftAnchor;
        [SerializeField] private Vector3 fallbackDriftAnchorPosition = new Vector3(-1.5f, -18.5f, 0f);
        [Tooltip("Плавный дрейф от точки появления Иво к началу падения")]
        [SerializeField] private float driftDuration = 1.60f;
        [Tooltip("Доля дрейфа, на которой начинается перекрёстное затухание сферы и проявление падающего Иво")]
        [Range(0f, 0.95f)]
        [SerializeField] private float crossfadeStartProgress = 0.20f;
        [SerializeField] private float crossfadeDuration = 1.05f;
        [SerializeField] private SpriteRenderer ivoFallingRenderer;
        [SerializeField] private Transform ivoFallingVisual;
        [Tooltip("Насколько расширить камеру на время падения (0 = не менять текущий зум)")]
        [SerializeField] private float fallCameraOrthoSize = 2.6f;

        [Header("--- Step 10: Ground Contact ---")]
        [SerializeField] private bool landOnGround = true;
        [SerializeField] private LayerMask groundMask = 1;
        [Tooltip("Полувысота тела Иво: контакт, когда центр тела на этом расстоянии от пола")]
        [SerializeField] private float landingBodyHalfHeight = 0.55f;
        [SerializeField] private float maxFallDistance = 200f;
        [Tooltip("Множитель скорости только для падения до пола (в сцене fallMaxSpeed остался от бесконечного падения)")]
        [SerializeField] private float groundFallSpeedMultiplier = 1.6f;
        [Tooltip("Страховка: принудительно завершить падение, если пол так и не найден")]
        [SerializeField] private float fallSafetyTimeout = 30f;
        [Tooltip("Резервная высота пола, если рейкаст ничего не нашёл (по умолчанию — авторская позиция игрока)")]
        [SerializeField] private float fallbackLandingY = -49.1f;

        [Header("--- Step 11: Player Grounded Pose & Recovery Handoff ---")]
        [SerializeField] private GameObject playerRoot;
        [SerializeField] private Combat.Player.PlayerController2D playerController;
        [Tooltip("Компонент восстановления (IntroIvoRecovery2D): вызывается рефлексией по PlayRecovery(PlayerController2D, Camera)")]
        [SerializeField] private MonoBehaviour recoveryComponent;
        [SerializeField] private Camera cutsceneCamera;
        [SerializeField] private Combat.Cameras.CameraFollow2D cameraFollow;
        [SerializeField] private CutsceneLandingFeedback landingFeedback;
        [SerializeField] private Vector3 playerLandingOffset = Vector3.zero;
        [SerializeField] private bool hidePlayerDuringFall = true;
        [SerializeField] private bool releaseVoidCameraOnHandoff = true;
        [SerializeField] private float ivoFadeOutDuration = 0.16f;
        [SerializeField] private float landingSettleDuration = 0.30f;
        [SerializeField] private float landingControlLockDuration = 0.75f;

        [Header("--- Yellow Sphere Palette ---")]
        [SerializeField] private Color yellowMoteColor = new Color(1.0f, 0.90f, 0.25f, 1f);
        [SerializeField] private Color yellowCoreColor = new Color(1.0f, 0.97f, 0.72f, 1f);
        [SerializeField] private Color yellowEdgeColor = new Color(1.0f, 0.80f, 0.08f, 1f);
        [SerializeField] private Color yellowCoronaColor = new Color(1.0f, 0.85f, 0.22f, 1f);

        [Header("--- Flash Colors Before Green ---")]
        [SerializeField] private Color[] shiftFlashColors = new Color[]
        {
            new Color(1.00f, 0.45f, 0.08f, 1f),
            new Color(0.95f, 0.18f, 0.38f, 1f),
            new Color(0.62f, 0.24f, 1.00f, 1f),
            new Color(0.18f, 0.65f, 1.00f, 1f),
            new Color(0.12f, 0.92f, 0.72f, 1f),
            new Color(0.45f, 0.95f, 0.22f, 1f),
        };

        [Header("--- Final Green Sphere Palette (Robert) ---")]
        [SerializeField] private Color greenCoreColor = new Color(0.48f, 0.96f, 0.42f, 1f);
        [SerializeField] private Color greenEdgeColor = new Color(0.09f, 0.44f, 0.11f, 1f);
        [SerializeField] private Color greenCoronaColor = new Color(0.18f, 0.78f, 0.22f, 1f);
        [SerializeField] private float greenCoreEmission = 1.85f;
        [SerializeField] private float greenEdgeBrightness = 0.78f;
        [SerializeField] private float greenCoronaIntensity = 0.50f;

        private Coroutine _sequenceRoutine;

        private bool _isSkipping;
        private bool _isFalling;
        private float _fallElapsed;
        private float _fallZoomStartSize;
        private Vector3 _landingPosition;
        private Vector3 _playerAuthoredPosition;
        private bool _hasPlayerAuthoredPosition;

        /// <summary>Падение завершено: игрок стоит на полу, камера и управление переданы восстановлению.</summary>
        public bool IsFallFinished { get; private set; }

        /// <summary>Игрок уже активирован в позе на полу.</summary>
        public bool PlayerGrounded { get; private set; }

        /// <summary>Идёт ли сейчас падение (дрейф + полёт).</summary>
        public bool IsFalling => _isFalling;

        /// <summary>Можно ли сейчас пропустить катсцену прямо к падению.</summary>
        public bool CanSkipCutscene => !_isSkipping && !_isFalling && !IsFallFinished;

        /// <summary>Ссылка на контроллер точки Омеги в пустоте.</summary>
        public IntroVoidCameraAndPoint VoidIntro => voidIntro;

        /// <summary>Точка контакта с полом (центр тела Иво в момент удара).</summary>
        public Vector3 LandingPosition => _landingPosition;

        /// <summary>Текущая мировая позиция падающего тела (сфера или визуал Иво).</summary>
        public Vector3 FallBodyPosition { get; private set; }

        /// <summary>Вызывается после передачи камеры/управления восстановлению (или сразу, если его нет).</summary>
        public event System.Action OnLandingComplete;

        /// <summary>Позволяет родителю подключить компонент восстановления в рантайме.</summary>
        public void SetRecoveryComponent(MonoBehaviour recovery)
        {
            recoveryComponent = recovery;
        }

        /// <summary>Позволяет родителю подключить игрока в рантайме (например, заспавненного позже).</summary>
        public void SetPlayerReferences(GameObject playerObjectRoot, Combat.Player.PlayerController2D controller)
        {
            playerRoot = playerObjectRoot;
            playerController = controller;
            if (controller != null)
            {
                _playerAuthoredPosition = controller.transform.position;
                _hasPlayerAuthoredPosition = true;
            }
        }

        [SerializeField, Range(0.25f, 1f)] private float pitBackgroundBrightness = 0.64f;

        private IntroSoundscape _sound;

        private void Awake()
        {
            if (CutsceneTrigger2D.IsEditorPreview)
            {
                enabled = false;
                return;
            }
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != "BrickPitGrid") continue;
                foreach (var tilemap in root.GetComponentsInChildren<UnityEngine.Tilemaps.Tilemap>(true))
                {
                    if (tilemap.name != "Tilemap_Background") continue;
                    Color tint = tilemap.color;
                    tilemap.color = new Color(tint.r * pitBackgroundBrightness,
                        tint.g * pitBackgroundBrightness, tint.b * pitBackgroundBrightness, tint.a);
                }
            }
            _sound = GetComponent<IntroSoundscape>();
            InitSphereState(rightSphere, rightSpherePosition);
            InitSphereState(leftSphere, leftSpherePosition);
            InitSphereState(alphaEclipseSphere, alphaPosition);
            if (glitchAnomaly != null)
            {
                glitchAnomaly.SetAnchorPosition(alphaPosition);
                glitchAnomaly.gameObject.SetActive(false);
            }
        }

        private static void InitSphereState(VoidSphereVisual sphere, Vector3 position)
        {
            if (sphere == null) return;
            sphere.transform.position = position;
            sphere.SetAppearProgress(0f);
            sphere.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (voidIntro != null)
            {
                voidIntro.OnZoomFinished += HandleZoomFinished;
            }
        }

        private void OnDisable()
        {
            if (voidIntro != null)
            {
                voidIntro.OnZoomFinished -= HandleZoomFinished;
            }
        }

        private void HandleZoomFinished()
        {
            if (_isSkipping || _isFalling || IsFallFinished) return;
            if (_sequenceRoutine != null)
            {
                StopCoroutine(_sequenceRoutine);
            }
            _sequenceRoutine = StartCoroutine(RunVoidSequenceRoutine());
        }

        /// <summary>
        /// Немедленно пропускает вступительную сцену в пустоте и переходит прямо к падению Иво.
        /// </summary>
        public bool SkipToFall()
        {
            if (!CanSkipCutscene) return false;
            _isSkipping = true;

            StopAllCoroutines();
            _sequenceRoutine = null;

            _sound?.StopCutsceneCuesForSkip();
            if (omegaParticles != null)
            {
                omegaParticles.ClearAllImmediatelyForSkip();
            }

            if (voidIntro != null)
            {
                voidIntro.ForceFinishForFallSkip();
            }

            if (rightSphere != null)
            {
                rightSphere.SetTrailEmitting(false);
                rightSphere.gameObject.SetActive(false);
            }
            if (alphaEclipseSphere != null)
            {
                alphaEclipseSphere.SetTrailEmitting(false);
                alphaEclipseSphere.gameObject.SetActive(false);
            }
            if (glitchAnomaly != null)
            {
                glitchAnomaly.gameObject.SetActive(false);
            }

            if (leftSphere != null)
            {
                leftSphere.transform.position = leftSpherePosition;
                leftSphere.SetPalette(yellowCoreColor, yellowEdgeColor, yellowCoronaColor);
                leftSphere.SetEmissionProfile(2.8f, 0.72f, 0.58f);
                leftSphere.SetScaleAndEmissionMultipliers(1f, 1f);
                leftSphere.SetAppearProgress(1f);
                leftSphere.SetTrailEmitting(false);
                leftSphere.gameObject.SetActive(true);
            }

            if (voidIntro != null)
            {
                voidIntro.SetScriptedCameraPosition(leftSpherePosition);
            }

            _fallZoomStartSize = 0f;
            _sequenceRoutine = StartCoroutine(FallInVoidRoutine());
            return true;
        }

        private IEnumerator RunVoidSequenceRoutine()
        {
            if (afterZoomDelay > 0f)
            {
                yield return new WaitForSeconds(afterZoomDelay);
            }

            yield return SpawnSphereFromMotesRoutine(rightSphere, rightSpherePosition, motesToSpend, convergeDuration);

            if (preColorShiftDelay > 0f)
            {
                yield return new WaitForSeconds(preColorShiftDelay);
            }

            yield return PulseAndShiftToGreenRoutine();

            if (preDialogueDelay > 0f)
            {
                yield return new WaitForSeconds(preDialogueDelay);
            }

            yield return PlayDialogueRoutine();

            if (postDialogueExitDelay > 0f)
            {
                yield return new WaitForSeconds(postDialogueExitDelay);
            }

            yield return FlyRobertOffscreenRoutine();

            if (preIvoCreationDelay > 0f)
            {
                yield return new WaitForSeconds(preIvoCreationDelay);
            }

            yield return SpawnSphereFromMotesRoutine(leftSphere, leftSpherePosition, ivoMotesToSpend, ivoConvergeDuration);

            if (postIvoPause > 0f)
            {
                yield return new WaitForSeconds(postIvoPause);
            }

            Vector3 panLeftPos = new Vector3(panLeftTargetX, 0f, 0f);
            yield return PanScriptedCameraRoutine(Vector3.zero, panLeftPos, panLeftDuration);

            if (alphaPreMaterializePause > 0f)
            {
                yield return new WaitForSeconds(alphaPreMaterializePause);
            }

            yield return MaterializeAndExplodeAlphaRoutine(panLeftPos);

            if (postAlphaObserveDelay > 0f)
            {
                yield return new WaitForSeconds(postAlphaObserveDelay);
            }

            yield return ReturnAndOmegaAscendRoutine(panLeftPos);

            if (preFallPause > 0f)
            {
                yield return new WaitForSeconds(preFallPause);
            }

            yield return FallInVoidRoutine();
        }

        private IEnumerator FallInVoidRoutine()
        {
            ResolveFallReferences();

            if (leftSphere == null && ivoFallingVisual == null) yield break;

            _isFalling = true;
            IsFallFinished = false;
            PlayerGrounded = false;
            _fallElapsed = 0f;
            _sound?.FallBegin();

            Vector3 startPos = CurrentFallBodyPosition();
            _landingPosition = startPos;

            if (voidIntro != null)
            {
                voidIntro.SetCursorLookWeight(0.30f);
            }

            if (hidePlayerDuringFall && playerRoot != null && playerRoot.activeSelf)
            {
                playerRoot.SetActive(false);
            }

            Vector3 anchorPos = ResolveDriftAnchorPosition(startPos);

            float maxDownSpeed = Mathf.Max(0.1f, fallMaxSpeed * groundFallSpeedMultiplier);
            float drop = Mathf.Max(0f, startPos.y - anchorPos.y);
            float approachTime = Mathf.Max(0.05f, driftDuration, 2f * drop / maxDownSpeed);
            float entrySpeed = 2f * drop / approachTime;
            _fallStepRemainder = 0f;
            yield return DriftIntoFallRoutine(startPos, anchorPos, approachTime, entrySpeed, maxDownSpeed);
            yield return FallToGroundRoutine(anchorPos, entrySpeed, maxDownSpeed);

            // 3. Контакт: фидбек удара, поза игрока на полу, передача камеры и управления восстановлению
            yield return LandAndHandoffRoutine();

            _isFalling = false;
            IsFallFinished = true;
        }

        private float _fallStepRemainder;

        private IEnumerator DriftIntoFallRoutine(Vector3 fromPos, Vector3 toPos, float duration, float entrySpeed, float maxDownSpeed)
        {
            if (leftSphere != null)
            {
                leftSphere.SetTrailEmitting(true, Vector2.down);
            }

            if (ivoFallingVisual != null)
            {
                ivoFallingVisual.gameObject.SetActive(true);
            }
            if (ivoFallingRenderer != null)
            {
                SetSpriteAlpha(ivoFallingRenderer, 0f);
            }

            ApplyFallCrossfade(0f);
            ApplyFallBodyPosition(fromPos);
            ApplyFallCameraZoom(0f);

            float crossLength = Mathf.Clamp(crossfadeDuration, 0.05f, duration);
            float crossStart = Mathf.Max(Mathf.Clamp01(crossfadeStartProgress) * duration, duration - crossLength);
            crossLength = Mathf.Max(0.001f, duration - crossStart);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                float frameTime = Time.deltaTime;
                float dt = Mathf.Min(frameTime, duration - elapsed);
                elapsed += dt;
                _fallElapsed += dt;

                float t = Mathf.Clamp01(elapsed / duration);
                float eased = t * t * (3f - 2f * t);

                Vector3 pos = Vector3.LerpUnclamped(fromPos, toPos, eased);
                pos.y = Mathf.LerpUnclamped(fromPos.y, toPos.y, t * t);
                ApplyFallBodyPosition(pos);

                float crossT = Mathf.Clamp01((elapsed - crossStart) / crossLength);
                ApplyFallCrossfade(crossT);
                ApplyFallCameraZoom(eased);

                // Дрейф — уже движение сквозь пустоту: камера мягко ведёт вниз
                float speedFactor = entrySpeed * t / maxDownSpeed;
                _sound?.FallMix(speedFactor, crossT);
                UpdateFallCamera(pos, speedFactor);

                if (fallWindFX != null)
                {
                    fallWindFX.SetIntensity(speedFactor);
                }

                if (elapsed >= duration)
                {
                    _fallStepRemainder = Mathf.Max(0f, frameTime - dt);
                    break;
                }
                yield return null;
            }

            ApplyFallBodyPosition(toPos);
            ApplyFallCrossfade(1f);
        }

        private IEnumerator FallToGroundRoutine(Vector3 startPos, float entrySpeed, float maxDownSpeed)
        {
            float legacyDuration = Mathf.Max(0.5f, voidFallDuration);
            float accelTime = Mathf.Max(0.1f, fallAccelerationTime);
            float safetyTimeout = Mathf.Max(2f, fallSafetyTimeout);
            float elapsed = 0f;
            bool shapesStarted = false;
            Vector3 pos = startPos;
            bool firstStep = true;

            while (true)
            {
                float dt = firstStep ? _fallStepRemainder : Time.deltaTime;
                firstStep = false;
                elapsed += dt;
                _fallElapsed += dt;

                if (!shapesStarted && elapsed >= shapesStartAfterFallDelay)
                {
                    shapesStarted = true;
                    if (fallShapesSpawner != null)
                    {
                        fallShapesSpawner.SetSpawningActive(true, pos.x);
                    }
                }

                float accelT = Mathf.Clamp01(elapsed / accelTime);
                // Плавный нарастающий разгон падения
                float currentSpeed = Mathf.Lerp(entrySpeed, maxDownSpeed, accelT * accelT * (3f - 2f * accelT));
                float speedFactor = currentSpeed / maxDownSpeed;

                _sound?.FallMix(speedFactor, 1f);
                bool groundFound;
                float landingY = ResolveLandingY(pos, out groundFound);

                Vector3 next = new Vector3(pos.x, pos.y - currentSpeed * dt, 0f);

                bool hitGround = landOnGround && next.y <= landingY;
                bool legacyEnd = !landOnGround && !infiniteVoidFall && elapsed >= legacyDuration;
                bool timedOut = elapsed >= safetyTimeout;

                if (hitGround || legacyEnd || timedOut)
                {
                    if (hitGround)
                    {
                        next.y = landingY;
                    }

                    _landingPosition = new Vector3(next.x, next.y, 0f);
                    ApplyFallBodyPosition(_landingPosition);
                    if (fallWindFX != null)
                    {
                        fallWindFX.SetIntensity(0f);
                    }
                    UpdateFallCamera(_landingPosition, 0f);
                    yield break;
                }

                pos = next;
                ApplyFallBodyPosition(pos);

                if (fallWindFX != null)
                {
                    fallWindFX.SetIntensity(speedFactor);
                }

                UpdateFallCamera(pos, speedFactor);

                yield return null;
            }
        }

        private IEnumerator LandAndHandoffRoutine()
        {
            Vector3 landPos = _landingPosition;
            _sound?.Impact();

            if (fallShapesSpawner != null)
            {
                fallShapesSpawner.SetSpawningActive(false, landPos.x);
                fallShapesSpawner.ClearAll();
            }
            if (fallWindFX != null)
            {
                fallWindFX.SetIntensity(0f);
            }

            // Ударный фидбек: звук, звон, размытие, жёлтая виньетка
            if (landingFeedback != null)
            {
                landingFeedback.TriggerLandingImpactFeedback();
            }

            // Камера фиксируется точно на точке контакта (без упреждения и тряски)
            if (voidIntro != null)
            {
                voidIntro.SetScriptedCameraPosition(landPos);
            }

            ActivatePlayerAtContact(landPos);

            // Start the prone pose before the first yield, so the default
            // standing sprite is never rendered on impact or during the settle.
            if (recoveryComponent is IntroIvoRecovery2D ivoRecovery)
                ivoRecovery.SetIncomingFallPose(ivoFallingRenderer);
            bool recoveryStarted = BeginLandingRecovery(ResolveCamera());
            if (recoveryStarted)
            {
                if (ivoFallingRenderer != null) SetSpriteAlpha(ivoFallingRenderer, 0f);
                if (ivoFallingVisual != null) ivoFallingVisual.gameObject.SetActive(false);
            }
            else
            {
                yield return FadeOutIvoVisualRoutine();
            }

            if (landingSettleDuration > 0f)
            {
                yield return new WaitForSeconds(landingSettleDuration);
            }

            HandOffCamera();
            if (!recoveryStarted) NotifyLandingComplete();
        }

        private IEnumerator FadeOutIvoVisualRoutine()
        {
            if (ivoFallingRenderer == null && ivoFallingVisual == null) yield break;

            float total = Mathf.Max(0.02f, ivoFadeOutDuration);
            float startAlpha = ivoFallingRenderer != null ? ivoFallingRenderer.color.a : 1f;
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                if (ivoFallingRenderer != null)
                {
                    SetSpriteAlpha(ivoFallingRenderer, Mathf.Lerp(startAlpha, 0f, Mathf.Clamp01(elapsed / total)));
                }
                yield return null;
            }

            if (ivoFallingRenderer != null)
            {
                SetSpriteAlpha(ivoFallingRenderer, 0f);
            }
            if (ivoFallingVisual != null)
            {
                ivoFallingVisual.gameObject.SetActive(false);
            }
        }

        private void ActivatePlayerAtContact(Vector3 contactPos)
        {
            if (playerController == null) return;

            GameObject root = playerRoot != null ? playerRoot : playerController.gameObject;
            if (!root.activeSelf)
            {
                root.SetActive(true);
            }
            if (!playerController.enabled)
            {
                playerController.enabled = true;
            }

            // Пол — под центром тела; игрок ставится на реальный пол, а не на авторскую высоту
            float groundY = contactPos.y - Mathf.Max(0f, landingBodyHalfHeight);
            Transform playerTransform = playerController.transform;

            // Позу выпрямляем ДО замера коллайдера: наклон раздувает мировой AABB и сбивает подошву
            playerTransform.rotation = Quaternion.identity;

            Collider2D collider = playerController.GetComponent<Collider2D>();
            float soleBelowRoot = ResolvePlayerSoleBelowRoot(playerTransform, collider);

            // Рут ставим по фактической подошве текущего коллайдера (+skin), а не по landingBodyHalfHeight
            Vector3 target = new Vector3(contactPos.x, groundY + soleBelowRoot + PlayerLandingSkin, playerTransform.position.z) + playerLandingOffset;

            playerTransform.position = target;

            Rigidbody2D rb = playerController.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = new Vector2(target.x, target.y);
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
            }

            // Синхронизируем физику с новой позой сразу, чтобы recovery-рейкасты этого кадра видели пол
            Physics2D.SyncTransforms();

            if (landingControlLockDuration > 0f)
            {
                // Игрок активен и стоит на полу, но управление ещё не отдано — его забирает восстановление
                playerController.ApplyRoot(landingControlLockDuration);
            }

            PlayerGrounded = true;
        }

        /// <summary>Малый зазор над полом, чтобы капсула не протыкала его после синхронизации физики.</summary>
        private const float PlayerLandingSkin = 0.02f;

        /// <summary>
        /// Насколько подошва текущего коллайдера ниже пивота рута в уже выпрямленной позе.
        /// Меряем по мировому AABB (offset + extents), а не по landingBodyHalfHeight: они расходятся,
        /// и рут, выставленный по половине высоты, топит игрока в полу.
        /// </summary>
        private float ResolvePlayerSoleBelowRoot(Transform playerTransform, Collider2D collider)
        {
            // Обновляем мировые трансформы, иначе bounds ещё от прошлой (наклонной) позы
            Physics2D.SyncTransforms();

            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
            {
                return Mathf.Max(0f, landingBodyHalfHeight);
            }

            float soleBelowRoot = playerTransform.position.y - collider.bounds.min.y;
            if (soleBelowRoot > 0.001f && soleBelowRoot < 10f) return soleBelowRoot;

            return Mathf.Max(0f, landingBodyHalfHeight);
        }

        private void HandOffCamera()
        {
            Camera camera = ResolveCamera();

            // Прекращаем скриптовое ведение камеры пустоты, чтобы не перетирать восстановление
            if (releaseVoidCameraOnHandoff && voidIntro != null)
            {
                voidIntro.enabled = false;
            }

            if (cameraFollow == null && camera != null)
            {
                cameraFollow = camera.GetComponent<Combat.Cameras.CameraFollow2D>();
            }

            if (cameraFollow != null && playerController != null)
            {
                cameraFollow.Target = playerController.transform;
                cameraFollow.enabled = true;
                cameraFollow.SnapToTarget();
            }

            var gameCursor = FindAnyObjectByType<Combat.UI.GameCursorTrail>(FindObjectsInactive.Include);
            if (gameCursor != null)
            {
                var rootCanvas = gameCursor.GetComponentInParent<Canvas>(true);
                if (rootCanvas != null) rootCanvas.gameObject.SetActive(true);
                var cursorUi = gameCursor.GetComponent<IntroCursorUI>();
                if (cursorUi != null) cursorUi.ShowCursor();
            }

        }

        private bool BeginLandingRecovery(Camera camera)
        {
            if (recoveryComponent == null || playerController == null) return false;
            IEnumerator recovery = TryInvokeRecovery(recoveryComponent, playerController, camera);
            if (recovery == null) return false;
            // Starting this coroutine directly runs its pose setup immediately.
            StartCoroutine(RunRecoveryAndNotifyRoutine(StartCoroutine(recovery)));
            return true;
        }

        private IEnumerator RunRecoveryAndNotifyRoutine(Coroutine recovery)
        {
            yield return recovery;
            NotifyLandingComplete();
        }

        private void NotifyLandingComplete()
        {
            System.Action handler = OnLandingComplete;
            if (handler != null)
            {
                handler();
            }
        }

        /// <summary>
        /// Ищет PlayRecovery(PlayerController2D, Camera) на компоненте восстановления рефлексией,
        /// чтобы сценарий не ломался, если сигнатура у отдельного компонента иная.
        /// </summary>
        private IEnumerator TryInvokeRecovery(MonoBehaviour target, Combat.Player.PlayerController2D player, Camera camera)
        {
            if (target == null) return null;

            System.Reflection.MethodInfo[] methods = target.GetType().GetMethods(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);

            for (int i = 0; i < methods.Length; i++)
            {
                System.Reflection.MethodInfo method = methods[i];
                if (!string.Equals(method.Name, "PlayRecovery", System.StringComparison.Ordinal)) continue;

                System.Reflection.ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 2) continue;
                if (player != null && !parameters[0].ParameterType.IsInstanceOfType(player)) continue;
                if (camera != null && !parameters[1].ParameterType.IsInstanceOfType(camera)) continue;

                object result;
                try
                {
                    result = method.Invoke(target, new object[] { player, camera });
                }
                catch (System.Exception exception)
                {
                    Debug.LogWarning("[IntroCutsceneSequencer] PlayRecovery invocation failed: " + exception.Message);
                    return null;
                }

                return result as IEnumerator;
            }

            return null;
        }

        private void ResolveFallReferences()
        {
            if (ivoFallingVisual == null)
            {
                ivoFallingVisual = FindSceneTransformByName("IvoFallingVisual");
            }
            if (ivoFallingRenderer == null && ivoFallingVisual != null)
            {
                ivoFallingRenderer = ivoFallingVisual.GetComponent<SpriteRenderer>();
            }
            if (fallDriftAnchor == null)
            {
                fallDriftAnchor = FindSceneTransformByName("PitTopMoonlight_Light2D");
            }
            if (landingFeedback == null)
            {
                landingFeedback = UnityEngine.Object.FindAnyObjectByType<CutsceneLandingFeedback>(FindObjectsInactive.Include);
            }
            if (playerController == null)
            {
                playerController = UnityEngine.Object.FindAnyObjectByType<Combat.Player.PlayerController2D>(FindObjectsInactive.Include);
            }
            if (playerRoot == null && playerController != null)
            {
                playerRoot = playerController.gameObject;
            }
            if (!_hasPlayerAuthoredPosition && playerController != null)
            {
                _playerAuthoredPosition = playerController.transform.position;
                _hasPlayerAuthoredPosition = true;
            }
            if (recoveryComponent == null)
            {
                recoveryComponent = FindSceneRecoveryComponent();
            }
            if (cutsceneCamera == null)
            {
                cutsceneCamera = ResolveCamera();
            }
            if (cameraFollow == null && cutsceneCamera != null)
            {
                cameraFollow = cutsceneCamera.GetComponent<Combat.Cameras.CameraFollow2D>();
            }
        }

        private static Transform FindSceneTransformByName(string objectName)
        {
            Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null && string.Equals(transforms[i].name, objectName, System.StringComparison.Ordinal))
                {
                    return transforms[i];
                }
            }
            return null;
        }

        private static MonoBehaviour FindSceneRecoveryComponent()
        {
            MonoBehaviour[] behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour != null && behaviour.GetType().Name == "IntroIvoRecovery2D")
                {
                    return behaviour;
                }
            }
            return null;
        }

        private Camera ResolveCamera()
        {
            if (cutsceneCamera != null) return cutsceneCamera;
            if (voidIntro != null)
            {
                Camera onController = voidIntro.GetComponent<Camera>();
                if (onController != null) return onController;
            }
            return Camera.main;
        }

        private Vector3 CurrentFallBodyPosition()
        {
            if (leftSphere != null) return leftSphere.transform.position;
            if (ivoFallingVisual != null) return ivoFallingVisual.position;
            return Vector3.zero;
        }

        private Vector3 ResolveDriftAnchorPosition(Vector3 startPos)
        {
            if (fallDriftAnchor != null)
            {
                Vector3 anchor = fallDriftAnchor.position;
                return new Vector3(anchor.x, anchor.y, startPos.z);
            }

            return new Vector3(fallbackDriftAnchorPosition.x, fallbackDriftAnchorPosition.y, startPos.z);
        }

        private void ApplyFallBodyPosition(Vector3 worldPos)
        {
            Vector3 pos = new Vector3(worldPos.x, worldPos.y, 0f);
            FallBodyPosition = pos;

            if (leftSphere != null && leftSphere.gameObject.activeSelf)
            {
                leftSphere.transform.position = new Vector3(pos.x, pos.y, leftSphere.transform.position.z);
            }
            if (ivoFallingVisual != null && ivoFallingVisual.gameObject.activeSelf)
            {
                ivoFallingVisual.position = new Vector3(pos.x, pos.y, ivoFallingVisual.position.z);
            }
        }

        /// <summary>
        /// Перекрёстное затухание: сфера теряет свечение и масштаб, падающий Иво проявляется.
        /// </summary>
        private void ApplyFallCrossfade(float progress01)
        {
            float t = Mathf.Clamp01(progress01);
            float eased = t * t * (3f - 2f * t);

            if (leftSphere != null)
            {
                leftSphere.SetScaleAndEmissionMultipliers(Mathf.Lerp(1f, 0.82f, eased), Mathf.Max(0f, 1f - eased));

                if (t >= 1f && leftSphere.gameObject.activeSelf)
                {
                    leftSphere.SetTrailEmitting(false);
                    leftSphere.SetAppearProgress(0f);
                    leftSphere.gameObject.SetActive(false);
                }
            }

            if (ivoFallingRenderer != null)
            {
                SetSpriteAlpha(ivoFallingRenderer, eased);
            }
        }

        private void UpdateFallCamera(Vector3 bodyPos, float speedFactor)
        {
            if (voidIntro == null) return;

            float leadY = fallCameraLeadY * speedFactor;
            float swayMag = fallShakeAmplitude * speedFactor;
            float swayX = Mathf.Sin(_fallElapsed * fallShakeFrequency) * swayMag;
            float swayY = Mathf.Sin(_fallElapsed * (fallShakeFrequency * 1.45f) + 0.8f) * (swayMag * 0.65f);

            voidIntro.SetScriptedCameraPosition(new Vector3(bodyPos.x + swayX, bodyPos.y - leadY + swayY, 0f));
        }

        /// <summary>
        /// Плавно расширяет камеру на время падения, чтобы в кадр влезла фигура Иво и шахта.
        /// </summary>
        private void ApplyFallCameraZoom(float progress01)
        {
            if (fallCameraOrthoSize <= 0f) return;

            Camera camera = cutsceneCamera != null ? cutsceneCamera : ResolveCamera();
            if (camera == null || !camera.orthographic) return;

            if (_fallZoomStartSize <= 0f)
            {
                _fallZoomStartSize = camera.orthographicSize;
            }

            camera.orthographicSize = Mathf.Lerp(_fallZoomStartSize, fallCameraOrthoSize, Mathf.Clamp01(progress01));
        }

        /// <summary>
        /// Высота центра тела в момент контакта: реальный пол из рейкаста либо корректный резерв.
        /// </summary>
        private float ResolveLandingY(Vector3 bodyPos, out bool foundGround)
        {
            foundGround = false;
            float halfHeight = Mathf.Max(0f, landingBodyHalfHeight);

            float groundY;
            if (landOnGround && TryFindGroundBelow(bodyPos, out groundY))
            {
                foundGround = true;
                return groundY + halfHeight;
            }

            return FallbackGroundY + halfHeight;
        }

        private bool TryFindGroundBelow(Vector3 bodyPos, out float groundY)
        {
            groundY = float.NegativeInfinity;

            int mask = groundMask.value != 0 ? groundMask.value : 1;
            float distance = Mathf.Max(1f, maxFallDistance);

            RaycastHit2D[] hits = Physics2D.RaycastAll(new Vector2(bodyPos.x, bodyPos.y), Vector2.down, distance, mask);
            float bestDistance = float.PositiveInfinity;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit2D hit = hits[i];
                if (hit.collider == null) continue;
                if (hit.collider.isTrigger) continue;
                // Только поверхности-пол, а не стены шахты
                if (hit.normal.y < 0.55f) continue;
                if (playerController != null && hit.collider.transform.IsChildOf(playerController.transform)) continue;

                if (hit.distance < bestDistance)
                {
                    bestDistance = hit.distance;
                    groundY = hit.point.y;
                }
            }

            return bestDistance < float.PositiveInfinity;
        }

        private float FallbackGroundY => _hasPlayerAuthoredPosition ? _playerAuthoredPosition.y : fallbackLandingY;

        private static void SetSpriteAlpha(SpriteRenderer renderer, float alpha)
        {
            if (renderer == null) return;
            Color color = renderer.color;
            color.a = Mathf.Clamp01(alpha);
            renderer.color = color;
        }

private IEnumerator ReturnAndOmegaAscendRoutine(Vector3 panLeftPos)
        {
            // 1. Возврат камеры к Омеге и Иво (после прохода мимо Альфы отключаем её, чтобы не мешала)
            yield return PanScriptedCameraRoutine(panLeftPos, returnPreviewCameraPos, panReturnDuration);
            if (glitchAnomaly != null)
            {
                glitchAnomaly.gameObject.SetActive(false);
            }

            if (preOmegaRecallDelay > 0f)
            {
                yield return new WaitForSeconds(preOmegaRecallDelay);
            }

            // 2. Омега собирает оставшиеся частицы обратно в себя
            bool recalled = false;
            if (omegaParticles != null)
            {
                omegaParticles.GatherAllIntoFollowTarget(omegaParticleRecallDuration, () => recalled = true);
            }
            else
            {
                recalled = true;
            }

            // Небольшая задержка, чтобы частицы начали втягиваться перед рывком вверх
            yield return new WaitForSeconds(Mathf.Min(0.28f, omegaParticleRecallDuration * 0.55f));

            // 3. Параллельно: Омега улетает наверх со шлейфом, а камера плавно фокусируется на Иво
            Coroutine omegaAscend = StartCoroutine(FlyOmegaUpwardRoutine());
            Coroutine focusIvo = StartCoroutine(PanScriptedCameraRoutine(returnPreviewCameraPos, leftSpherePosition, focusIvoDuration));

            while (!recalled)
            {
                yield return null;
            }

            yield return omegaAscend;
            yield return focusIvo;
        }

        private IEnumerator FlyOmegaUpwardRoutine()
        {
            if (voidIntro == null) yield break;

            Vector3 startPos = voidIntro.OmegaBasePosition;
            Vector3 endPos = new Vector3(startPos.x, Mathf.Abs(omegaExitTargetY), startPos.z);

            voidIntro.SetOmegaTrailEmitting(true, Vector2.up);

            float duration = Mathf.Max(0.2f, omegaExitDuration);
            _sound?.Depart(true, duration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Мягкий плавный разгон вверх за кадр
                float moveT = t * t * (1.5f - 0.5f * t);
                voidIntro.SetOmegaBasePosition(Vector3.Lerp(startPos, endPos, moveT));
                yield return null;
            }

            voidIntro.SetOmegaBasePosition(endPos);
            if (omegaTrailFadeWait > 0f)
            {
                yield return new WaitForSeconds(omegaTrailFadeWait);
            }
            voidIntro.SetOmegaTrailEmitting(false);
            voidIntro.SetOmegaActive(false);
        }

        private IEnumerator MaterializeAndExplodeAlphaRoutine(Vector3 cameraCenterPos)
        {
            if (alphaEclipseSphere != null)
            {
                _sound?.Emerge(.77f);
                alphaEclipseSphere.transform.position = alphaPosition;
                alphaEclipseSphere.SetPalette(Color.black, Color.white, new Color(0.92f, 0.95f, 1f, 1f));
                alphaEclipseSphere.SetEmissionProfile(0f, 1.65f, 0.72f);
                alphaEclipseSphere.SetDepthPower(0.28f);
                alphaEclipseSphere.SetAppearProgress(0f);
                alphaEclipseSphere.gameObject.SetActive(true);

                // 1. Материализация чёрного шара с белой окружностью из пространства
                float matDuration = Mathf.Max(0.1f, alphaMaterializeDuration);
                float elapsed = 0f;
                while (elapsed < matDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / matDuration);
                    float eased = t * t * (3f - 2f * t);
                    alphaEclipseSphere.SetAppearProgress(eased);
                    yield return null;
                }
                alphaEclipseSphere.SetAppearProgress(1f);

                if (alphaPreTremblePause > 0f)
                {
                    yield return new WaitForSeconds(alphaPreTremblePause);
                }

                // 2. Шар начинает пульсировать и всё сильнее трястись в разные стороны
                float trembleDuration = Mathf.Max(0.2f, alphaTrembleDuration);
                _sound?.Interference(trembleDuration + .16f);
                elapsed = 0f;
                float pulseSpeed = 16f;
                Color crimsonEdge = new Color(0.95f, 0.08f, 0.14f, 1f);

                while (elapsed < trembleDuration)
                {
                    elapsed += Time.deltaTime;
                    float progress = Mathf.Clamp01(elapsed / trembleDuration);
                    float intensity = progress * progress;

                    // Нарастающая тряска позиции в разные стороны
                    Vector2 shakeOffset = UnityEngine.Random.insideUnitCircle * (alphaTrembleMaxOffset * intensity);
                    alphaEclipseSphere.transform.position = alphaPosition + new Vector3(shakeOffset.x, shakeOffset.y, 0f);

                    // Пульсация размера и вспышки края (с нарастающим багровым оттенком к финалу)
                    float pulse = Mathf.Sin(elapsed * pulseSpeed * Mathf.Lerp(0.75f, 1.75f, progress));
                    float scaleMult = 1f + pulse * Mathf.Lerp(0.06f, 0.19f, intensity) + intensity * 0.12f;
                    float emissionMult = 1f + Mathf.Abs(pulse) * Mathf.Lerp(0.35f, 1.35f, intensity);
                    alphaEclipseSphere.SetScaleAndEmissionMultipliers(scaleMult, emissionMult);

                    float crimsonMix = progress > 0.45f
                        ? Mathf.Clamp01((progress - 0.45f) / 0.55f) * (0.4f + 0.6f * Mathf.Clamp01(pulse * 0.5f + 0.5f))
                        : 0f;
                    Color rim = Color.Lerp(Color.white, crimsonEdge, crimsonMix);
                    alphaEclipseSphere.SetPalette(Color.black, rim, Color.Lerp(new Color(0.92f, 0.95f, 1f, 1f), crimsonEdge, crimsonMix));

                    yield return null;
                }

                // Резкий рывок прямо перед взрывом
                alphaEclipseSphere.transform.position = alphaPosition;
                alphaEclipseSphere.SetPalette(Color.black, crimsonEdge, crimsonEdge);
                alphaEclipseSphere.SetScaleAndEmissionMultipliers(1.38f, 2.6f);
                yield return new WaitForSeconds(0.07f);
                alphaEclipseSphere.gameObject.SetActive(false);
            }

            // 3. Взрыв в чёрно-красную лагающую фигуру с шумом
            if (glitchAnomaly != null)
            {
                glitchAnomaly.SetAnchorPosition(alphaPosition);
                glitchAnomaly.gameObject.SetActive(true);
                glitchAnomaly.TriggerExplosionEruption(0.55f, 0.38f);
            }

            if (voidIntro != null && alphaExplosionShakeDuration > 0f)
            {
                yield return CameraMicroShakeRoutine(cameraCenterPos, alphaExplosionShakeIntensity, alphaExplosionShakeDuration);
            }
        }

        private IEnumerator CameraMicroShakeRoutine(Vector3 centerPos, float intensity, float duration)
        {
            float total = Mathf.Max(0.05f, duration);
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                float t = 1f - Mathf.Clamp01(elapsed / total);
                Vector2 offset = UnityEngine.Random.insideUnitCircle * (intensity * t * t);
                voidIntro.SetScriptedCameraPosition(centerPos + new Vector3(offset.x, offset.y, 0f));
                yield return null;
            }

            voidIntro.SetScriptedCameraPosition(centerPos);
        }

        private IEnumerator PanScriptedCameraRoutine(Vector3 fromPos, Vector3 toPos, float duration)
        {
            if (voidIntro == null) yield break;

            float total = Mathf.Max(0.05f, duration);
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / total);
                float eased = t * t * (3f - 2f * t);
                voidIntro.SetScriptedCameraPosition(Vector3.Lerp(fromPos, toPos, eased));
                yield return null;
            }

            voidIntro.SetScriptedCameraPosition(toPos);
        }

        private IEnumerator SpawnSphereFromMotesRoutine(VoidSphereVisual targetSphere, Vector3 targetPos, int motesCount, float duration)
        {
            if (targetSphere != null)
            {
                targetSphere.transform.position = targetPos;
                targetSphere.SetPalette(yellowCoreColor, yellowEdgeColor, yellowCoronaColor);
                targetSphere.SetEmissionProfile(2.8f, 0.72f, 0.58f);
                targetSphere.SetAppearProgress(0f);
                targetSphere.gameObject.SetActive(true);
            }

            bool emergencePlayed = false;
            bool converged = false;

            if (omegaParticles != null)
            {
                omegaParticles.ExtractAndConvergeMotes(
                    motesCount,
                    targetPos,
                    yellowMoteColor,
                    duration,
                    progress =>
                    {
                        if (targetSphere == null) return;
                        if (progress >= sphereEmergeStartProgress)
                        {
                            float span = Mathf.Max(0.05f, 1f - sphereEmergeStartProgress);
                            float appearT = Mathf.Clamp01((progress - sphereEmergeStartProgress) / span);
                            if (!emergencePlayed)
                            {
                                emergencePlayed = true;
                                _sound?.Emerge(targetSphere == leftSphere ? 1.11f : 1f);
                            }
                            targetSphere.SetAppearProgress(appearT);
                        }
                    },
                    () => converged = true);

                while (!converged)
                {
                    yield return null;
                }
            }

            if (targetSphere != null)
            {
                if (!emergencePlayed) _sound?.Emerge(targetSphere == leftSphere ? 1.11f : 1f);
                targetSphere.SetAppearProgress(1f);
            }
        }

        private IEnumerator PulseAndShiftToGreenRoutine()
        {
            if (rightSphere == null) yield break;

            Color prevCore = yellowCoreColor;
            Color prevEdge = yellowEdgeColor;
            Color prevCorona = yellowCoronaColor;

            int flashCount = shiftFlashColors != null ? shiftFlashColors.Length : 0;
            for (int i = 0; i < flashCount; i++)
            {
                Color baseHue = shiftFlashColors[i];
                Color nextCore = Color.Lerp(baseHue, Color.white, 0.55f);
                Color nextEdge = baseHue * 0.85f;
                nextEdge.a = 1f;
                Color nextCorona = Color.Lerp(baseHue, Color.white, 0.25f);

                float speedBoost = Mathf.Lerp(1.0f, 0.85f, flashCount > 1 ? (float)i / (flashCount - 1) : 0f);
                yield return PlaySmoothColorPulseRoutine(
                    rightSphere,
                    beatDuration * speedBoost,
                    beatPeakScaleMultiplier,
                    beatPeakEmissionMultiplier,
                    prevCore, prevEdge, prevCorona,
                    nextCore, nextEdge, nextCorona);

                prevCore = nextCore;
                prevEdge = nextEdge;
                prevCorona = nextCorona;
            }

            rightSphere.SetEmissionProfile(greenCoreEmission, greenEdgeBrightness, greenCoronaIntensity);
            yield return PlaySmoothColorPulseRoutine(
                rightSphere,
                beatDuration * 1.4f,
                finalGreenLockScaleMultiplier,
                beatPeakEmissionMultiplier * 1.05f,
                prevCore, prevEdge, prevCorona,
                greenCoreColor, greenEdgeColor, greenCoronaColor);

            rightSphere.SetScaleAndEmissionMultipliers(1f, 1f);
        }

        private IEnumerator PlaySmoothColorPulseRoutine(
            VoidSphereVisual sphere,
            float duration,
            float peakScale,
            float peakEmission,
            Color fromCore, Color fromEdge, Color fromCorona,
            Color toCore, Color toEdge, Color toCorona)
        {
            if (sphere == null) yield break;

            float total = Mathf.Max(0.08f, duration);
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / total);
                float colorT = t * t * (3f - 2f * t);
                float wave = Mathf.Sin(t * Mathf.PI);
                wave = wave * wave * (3f - 2f * wave);

                sphere.SetPalette(
                    Color.Lerp(fromCore, toCore, colorT),
                    Color.Lerp(fromEdge, toEdge, colorT),
                    Color.Lerp(fromCorona, toCorona, colorT));

                sphere.SetScaleAndEmissionMultipliers(
                    Mathf.Lerp(1f, peakScale, wave),
                    Mathf.Lerp(1f, peakEmission, wave));
                yield return null;
            }

            sphere.SetPalette(toCore, toEdge, toCorona);
            sphere.SetScaleAndEmissionMultipliers(1f, 1f);
        }

        private IEnumerator PlayDialogueRoutine()
        {
            // 1. Реплика Омеги — плавные, размеренные и спокойные волны
            if (voidIntro != null && omegaPulseDurations != null)
            {
                for (int i = 0; i < omegaPulseDurations.Length; i++)
                {
                    if (_sound != null) _sound.Voice(false, i, omegaPulseDurations[i]);
                    else PlayOptionalVoice(omegaVoiceSource, omegaSyllableClip, Random.Range(0.95f, 1.04f));
                    yield return PlayOmegaCalmPulseRoutine(omegaPulseDurations[i]);
                    if (i < omegaPulseDurations.Length - 1 && omegaSyllableGap > 0f)
                    {
                        yield return new WaitForSeconds(omegaSyllableGap);
                    }
                }
            }

            if (omegaReplyPause > 0f)
            {
                yield return new WaitForSeconds(omegaReplyPause);
            }

            // 2. Ответ Роберта — быстрые, резкие и нетерпеливые удары
            if (rightSphere != null && robertPulseDurations != null)
            {
                for (int i = 0; i < robertPulseDurations.Length; i++)
                {
                    if (_sound != null) _sound.Voice(true, i, robertPulseDurations[i]);
                    else PlayOptionalVoice(robertVoiceSource, robertSyllableClip, Random.Range(0.96f, 1.12f));
                    yield return PlaySharpPulseRoutine(rightSphere, robertPulseDurations[i], robertSpeakPeakScale, robertSpeakEmissionMultiplier);
                    if (i < robertPulseDurations.Length - 1 && robertSyllableGap > 0f)
                    {
                        yield return new WaitForSeconds(robertSyllableGap);
                    }
                }
            }
        }

        private IEnumerator PlayOmegaCalmPulseRoutine(float duration)
        {
            if (voidIntro == null) yield break;

            float total = Mathf.Max(0.08f, duration);
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / total);
                // Плавная колоколообразная синусоида без резких рывков
                float wave = Mathf.Sin(t * Mathf.PI);
                wave = wave * wave * (3f - 2f * wave);

                voidIntro.SetSpeechPulse(
                    Mathf.Lerp(1f, omegaSpeakPeakScale, wave),
                    omegaSpeakEmissionBonus * wave,
                    omegaSpeakCoronaBonus * wave);
                yield return null;
            }

            voidIntro.SetSpeechPulse(1f, 0f, 0f);
        }

        private IEnumerator PlaySharpPulseRoutine(VoidSphereVisual sphere, float duration, float peakScale, float peakEmission)
        {
            if (sphere == null) yield break;

            float total = Mathf.Max(0.06f, duration);
            float attackTime = total * 0.35f;
            float decayTime = total - attackTime;

            float elapsed = 0f;
            while (elapsed < attackTime)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / attackTime);
                float eased = t * t * (3f - 2f * t);
                sphere.SetScaleAndEmissionMultipliers(
                    Mathf.Lerp(1f, peakScale, eased),
                    Mathf.Lerp(1f, peakEmission, eased));
                yield return null;
            }

            elapsed = 0f;
            while (elapsed < decayTime)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / decayTime);
                float eased = t * t * (3f - 2f * t);
                sphere.SetScaleAndEmissionMultipliers(
                    Mathf.Lerp(peakScale, 1f, eased),
                    Mathf.Lerp(peakEmission, 1f, eased));
                yield return null;
            }

            sphere.SetScaleAndEmissionMultipliers(1f, 1f);
        }

        private IEnumerator FlyRobertOffscreenRoutine()
        {
            if (rightSphere == null) yield break;

            SpriteRenderer sr = rightSphere.GetComponent<SpriteRenderer>();
            if (sr != null) sr.sortingOrder = 10;

            Vector2 moveDir = exitLeft ? Vector2.left : Vector2.right;
            rightSphere.SetTrailEmitting(true, moveDir);

            Vector3 startPos = rightSphere.transform.position;
            float signedTargetX = exitLeft ? -Mathf.Abs(robertExitTargetX) : Mathf.Abs(robertExitTargetX);
            Vector3 endPos = new Vector3(signedTargetX, startPos.y, startPos.z);

            float duration = Mathf.Max(0.2f, robertExitDuration);
            _sound?.Depart(false, duration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                // Шёлковый плавный разгон (как живые обои)
                float moveT = t * t * (1.45f - 0.45f * t);

                Vector3 pos = Vector3.Lerp(startPos, endPos, moveT);
                if (Mathf.Abs(robertExitArcY) > 0.001f)
                {
                    pos.y += Mathf.Sin(t * Mathf.PI) * robertExitArcY;
                }
                rightSphere.transform.position = pos;
                yield return null;
            }

            rightSphere.transform.position = endPos;
            if (robertTrailFadeWait > 0f)
            {
                yield return new WaitForSeconds(robertTrailFadeWait);
            }
            rightSphere.SetTrailEmitting(false);
            rightSphere.gameObject.SetActive(false);
        }

        private static void PlayOptionalVoice(AudioSource source, AudioClip clip, float pitch)
        {
            if (source == null || clip == null) return;
            source.pitch = pitch;
            source.PlayOneShot(clip);
        }

#if UNITY_EDITOR
        internal void GetEditorFallPreview(out Vector3 anchorPos, out float groundY, out bool hasGround)
        {
            groundY = 0f;
            Vector3 startPos = leftSphere != null ? leftSphere.transform.position : Vector3.zero;
            anchorPos = ResolveDriftAnchorPosition(startPos);
            anchorPos.z = 0f;
            hasGround = landOnGround && TryFindGroundBelow(anchorPos, out groundY);
            if (!hasGround)
            {
                groundY = playerController != null ? playerController.transform.position.y : fallbackLandingY;
            }
        }

        private void OnDrawGizmos()
        {
            Vector3 startPos = leftSphere != null ? leftSphere.transform.position : new Vector3(-0.78f, 0f, 0f);
            startPos.z = 0f;
            GetEditorFallPreview(out Vector3 anchorPos, out float groundY, out bool hasGround);

            Camera cam = cutsceneCamera != null ? cutsceneCamera : Camera.main;
            float aspect = cam != null && cam.aspect > 0.1f ? cam.aspect : 16f / 9f;
            float ortho = fallCameraOrthoSize > 0f ? fallCameraOrthoSize : 2.6f;
            float halfW = ortho * aspect;

            // 1. Дрейф из пустоты к входу в локацию
            Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.7f);
            Gizmos.DrawLine(startPos, anchorPos);
            Gizmos.DrawWireSphere(startPos, 0.25f);

            // 2. Вход в локацию и ширина кадра камеры при падении
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.95f);
            Gizmos.DrawWireSphere(anchorPos, 0.3f);
            Gizmos.DrawLine(
                new Vector3(anchorPos.x - halfW, anchorPos.y, 0f),
                new Vector3(anchorPos.x + halfW, anchorPos.y, 0f));
            Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.4f);
            Gizmos.DrawWireCube(anchorPos, new Vector3(halfW * 2f, ortho * 2f, 0.01f));

            // 3. Вертикальная линия падения и точка приземления
            Vector3 landPoint = new Vector3(anchorPos.x, groundY, 0f);
            Gizmos.color = hasGround ? new Color(0.25f, 1f, 0.45f, 0.95f) : new Color(1f, 0.55f, 0.2f, 0.85f);
            Gizmos.DrawLine(anchorPos, landPoint);
            Gizmos.DrawLine(landPoint + Vector3.left * 1.1f, landPoint + Vector3.right * 1.1f);
            Gizmos.DrawWireSphere(landPoint, 0.28f);

            var labelStyle = new GUIStyle(UnityEditor.EditorStyles.boldLabel);
            labelStyle.normal.textColor = new Color(1f, 0.9f, 0.35f, 1f);
            UnityEditor.Handles.Label(startPos + Vector3.up * 0.45f,
                $"Старт падения из пустоты ({startPos.x:F2}, {startPos.y:F2})", labelStyle);
            UnityEditor.Handles.Label(anchorPos + Vector3.right * 0.45f,
                $"Вход в локацию ({anchorPos.x:F2}, {anchorPos.y:F2}) | ширина камеры ~{halfW * 2f:F1}", labelStyle);

            labelStyle.normal.textColor = hasGround ? new Color(0.35f, 1f, 0.55f, 1f) : new Color(1f, 0.65f, 0.3f, 1f);
            string landLabel = hasGround
                ? $"Приземление на пол ({landPoint.x:F2}, {landPoint.y:F2})"
                : $"Нет пола под X={landPoint.x:F2} (резерв Y={landPoint.y:F2})";
            UnityEditor.Handles.Label(landPoint + new Vector3(0.45f, 0.35f, 0f), landLabel, labelStyle);
        }
#endif
    }
}
