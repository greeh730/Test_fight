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

        private void Awake()
        {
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
            if (_sequenceRoutine != null)
            {
                StopCoroutine(_sequenceRoutine);
            }
            _sequenceRoutine = StartCoroutine(RunVoidSequenceRoutine());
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
            if (leftSphere == null) yield break;

            if (voidIntro != null)
            {
                voidIntro.SetCursorLookWeight(0.30f);
            }

            leftSphere.SetTrailEmitting(true, Vector2.down);

            Vector3 spherePos = leftSphere.transform.position;
            float duration = Mathf.Max(0.5f, voidFallDuration);
            float accelTime = Mathf.Max(0.1f, fallAccelerationTime);
            float elapsed = 0f;
            bool shapesStarted = false;

            while (infiniteVoidFall || elapsed < duration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;

                if (!shapesStarted && elapsed >= shapesStartAfterFallDelay)
                {
                    shapesStarted = true;
                    if (fallShapesSpawner != null)
                    {
                        fallShapesSpawner.SetSpawningActive(true, spherePos.x);
                    }
                }

                float accelT = Mathf.Clamp01(elapsed / accelTime);
                // Плавный нарастающий разгон падения
                float speedFactor = accelT * accelT * (3f - 2f * accelT);
                float currentSpeed = fallMaxSpeed * speedFactor;

                spherePos.y -= currentSpeed * dt;
                leftSphere.transform.position = spherePos;

                if (fallWindFX != null)
                {
                    fallWindFX.SetIntensity(speedFactor);
                }

                if (voidIntro != null)
                {
                    float leadY = fallCameraLeadY * speedFactor;
                    float swayMag = fallShakeAmplitude * speedFactor;
                    float swayX = Mathf.Sin(elapsed * fallShakeFrequency) * swayMag;
                    float swayY = Mathf.Sin(elapsed * (fallShakeFrequency * 1.45f) + 0.8f) * (swayMag * 0.65f);

                    voidIntro.SetScriptedCameraPosition(new Vector3(spherePos.x + swayX, spherePos.y - leadY + swayY, 0f));
                }

                yield return null;
            }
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
                    PlayOptionalVoice(omegaVoiceSource, omegaSyllableClip, Random.Range(0.95f, 1.04f));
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
                    PlayOptionalVoice(robertVoiceSource, robertSyllableClip, Random.Range(0.96f, 1.12f));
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
    }
}
