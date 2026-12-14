using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Combat.Cutscene
{
    /// <summary>
    /// Обратная связь при жёстком приземлении Иво на каменный пол (Кадр 15):
    /// ударный звук камня + звон в ушах и оглушение (AudioLowPassFilter),
    /// сильное, плавно спадающее размытие всего экрана, лёгкая хроматическая
    /// аберрация и жёлтая виньетка ранения строго по краям экрана.
    ///
    /// Публичная точка входа не изменилась: TriggerLandingImpactFeedback().
    /// Дополнительно: CutsceneLandingFeedback.TriggerGlobal() и
    /// контекстное меню "Preview Landing Impact" в инспекторе.
    /// </summary>
    [DisallowMultipleComponent]
    public class CutsceneLandingFeedback : MonoBehaviour
    {
        /// <summary>Последний активный экземпляр (для вызова из других систем без ссылки).</summary>
        public static CutsceneLandingFeedback Instance { get; private set; }

        [Header("--- Camera & Blur ---")]
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Camera blurCaptureCamera;
        [SerializeField] private RawImage blurOverlayImage;
        [SerializeField] private Material blurMaterialTemplate;
        [SerializeField] private Volume postProcessVolume;

        [Header("--- Yellow Wound Vignette ---")]
        [SerializeField] private Image woundVignetteImage;
        [SerializeField] private Material vignetteMaterialTemplate;
        [SerializeField] private Color outerYellowColor = new Color(0.68f, 0.50f, 0.03f, 1f);
        [SerializeField] private Color innerYellowColor = new Color(1.0f, 0.90f, 0.18f, 1f);

        [Header("--- Audio Feedback Slots ---")]
        [SerializeField] private AudioLowPassFilter audioLowPassFilter;
        [SerializeField] private AudioSource impactAudioSource;
        [SerializeField] private AudioClip stoneImpactClip;
        [SerializeField] private AudioSource tinnitusAudioSource;
        [SerializeField] private AudioClip earRingingClip;

        [Header("--- Recovery Durations (seconds) ---")]
        [SerializeField] private float blurPeak = 1.0f;
        [SerializeField] private float blurHoldDuration = 0.18f;
        [SerializeField] private float blurRecoveryDuration = 3.6f;
        [SerializeField] private float blurMaxRadius = 0.05f;
        [SerializeField] private float vignettePeakSeverity = 0.90f;
        [SerializeField] private float vignetteRecoveryDuration = 3.9f;
        [SerializeField] private float lowPassMinCutoffHz = 380f;
        [SerializeField] private float audioRecoveryDuration = 3.3f;
        [SerializeField] private float chromaticPeak = 0.60f;

        [Header("--- Audio Mix ---")]
        [SerializeField] private float impactVolume = 1.0f;
        [SerializeField] private float tinnitusPeakVolume = 0.60f;
        [SerializeField] private bool muffleOtherAudioSources = true;

        [Header("--- Optional Auto Trigger ---")]
        [SerializeField] private bool autoTriggerOnStart = false;
        [SerializeField] private float autoTriggerDelay = 0f;

        [Header("--- Fallback Resources ---")]
        [SerializeField] private string stoneSlamResourcePath = "CutsceneLanding/StoneSlam";
        [SerializeField] private string tinnitusResourcePath = "CutsceneLanding/Tinnitus";

        private static readonly int BlurAmountId = Shader.PropertyToID("_BlurAmount");
        private static readonly int MaxBlurRadiusId = Shader.PropertyToID("_MaxBlurRadius");
        private static readonly int AspectYId = Shader.PropertyToID("_AspectY");
        private static readonly int SeverityId = Shader.PropertyToID("_Severity");
        private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
        private static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");
        private static readonly int EdgeNoiseId = Shader.PropertyToID("_EdgeNoiseAmount");
        private static readonly int PulseId = Shader.PropertyToID("_Pulse");
        private static readonly int DarkColorId = Shader.PropertyToID("_DarkColor");
        private static readonly int BrightColorId = Shader.PropertyToID("_BrightColor");

        private Material _runtimeBlurMat;
        private Material _runtimeVignetteMat;
        private RenderTexture _blurRt;
        private ChromaticAberration _chromatic;
        private LensDistortion _lensDistortion;
        private Volume _runtimeVolume;
        private VolumeProfile _runtimeProfile;
        private AudioLowPassFilter _cameraLowPass;
        private bool _cameraLowPassCreated;
        private bool _impactSourceCreated;
        private readonly List<AudioLowPassFilter> _tempLowPassFilters = new List<AudioLowPassFilter>();
        private Coroutine _feedbackRoutine;
        private bool _blurFinished;

        private void Awake()
        {
            Instance = this;
            if (mainCamera == null) mainCamera = Camera.main;

            BuildBlurMaterial();
            BuildVignetteMaterial();
            ResolveAudio();
            BuildPostFx();
        }

        private void Start()
        {
            if (autoTriggerOnStart)
            {
                StartCoroutine(AutoTriggerRoutine());
            }
        }

        private void OnDisable()
        {
            if (_feedbackRoutine != null)
            {
                StopAllCoroutines();
                _feedbackRoutine = null;
            }
            RestoreState();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;

            if (_feedbackRoutine != null)
            {
                StopAllCoroutines();
                _feedbackRoutine = null;
            }
            RestoreState();

            if (_runtimeBlurMat != null) Destroy(_runtimeBlurMat);
            if (_runtimeVignetteMat != null) Destroy(_runtimeVignetteMat);
            ReleaseBlurRt();

            if (_runtimeVolume != null) Destroy(_runtimeVolume.gameObject);
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
            if (_cameraLowPassCreated && _cameraLowPass != null) Destroy(_cameraLowPass);
            if (_impactSourceCreated && impactAudioSource != null) Destroy(impactAudioSource);
        }

        /// <summary>Публичный триггер (сохранён для существующих вызовов).</summary>
        public void TriggerLandingImpactFeedback()
        {
            if (_feedbackRoutine != null)
            {
                StopCoroutine(_feedbackRoutine);
                RestoreState();
            }
            _feedbackRoutine = StartCoroutine(LandingFeedbackRoutine());
        }

        /// <summary>Вызов без прямой ссылки на компонент.</summary>
        public static void TriggerGlobal()
        {
            if (Instance != null) Instance.TriggerLandingImpactFeedback();
        }

        [ContextMenu("Preview Landing Impact")]
        private void PreviewLandingImpact()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[CutsceneLandingFeedback] Preview доступен только в режиме Play.");
                return;
            }
            TriggerLandingImpactFeedback();
        }

        private IEnumerator AutoTriggerRoutine()
        {
            if (autoTriggerDelay > 0f) yield return new WaitForSeconds(autoTriggerDelay);
            TriggerLandingImpactFeedback();
        }

        private IEnumerator LandingFeedbackRoutine()
        {
            float elapsed = 0f;
            _blurFinished = false;

            PlayImpact();
            StartTinnitus();
            if (muffleOtherAudioSources) BuildMuffleTargets();
            PrepareBlur();
            if (woundVignetteImage != null) woundVignetteImage.gameObject.SetActive(true);

            float duration = Mathf.Max(blurRecoveryDuration,
                             Mathf.Max(vignetteRecoveryDuration, audioRecoveryDuration));

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;

                SyncBlurCamera();
                UpdateBlur(elapsed);
                UpdateVignette(elapsed);
                UpdateAudio(elapsed);
                UpdatePostFx(elapsed);

                yield return null;
            }

            RestoreState();
            _feedbackRoutine = null;
        }

        // ------------------------------------------------------------------ blur

        private void UpdateBlur(float elapsed)
        {
            if (_blurFinished) return;

            float span = Mathf.Max(0.05f, blurRecoveryDuration - blurHoldDuration);
            float t = Mathf.Clamp01((elapsed - blurHoldDuration) / span);
            float value = blurPeak * (1f - Smooth01(t));

            if (_runtimeBlurMat != null) _runtimeBlurMat.SetFloat(BlurAmountId, value);

            if (t >= 1f)
            {
                _blurFinished = true;
                if (blurCaptureCamera != null) blurCaptureCamera.enabled = false;
                if (blurOverlayImage != null) blurOverlayImage.gameObject.SetActive(false);
            }
        }

        private void PrepareBlur()
        {
            if (blurCaptureCamera == null || mainCamera == null) return;

            EnsureBlurRt();

            blurCaptureCamera.orthographic = mainCamera.orthographic;
            blurCaptureCamera.orthographicSize = mainCamera.orthographicSize;
            blurCaptureCamera.fieldOfView = mainCamera.fieldOfView;
            blurCaptureCamera.nearClipPlane = mainCamera.nearClipPlane;
            blurCaptureCamera.farClipPlane = mainCamera.farClipPlane;
            blurCaptureCamera.clearFlags = mainCamera.clearFlags;
            blurCaptureCamera.backgroundColor = mainCamera.backgroundColor;
            blurCaptureCamera.cullingMask = mainCamera.cullingMask;
            blurCaptureCamera.depth = mainCamera.depth - 1f;
            blurCaptureCamera.targetTexture = _blurRt;
            blurCaptureCamera.enabled = true;
            SyncBlurCamera();

            if (blurOverlayImage != null && _blurRt != null)
            {
                blurOverlayImage.texture = _blurRt;
                blurOverlayImage.gameObject.SetActive(true);
            }
        }

        private void SyncBlurCamera()
        {
            if (blurCaptureCamera == null || mainCamera == null) return;

            Transform cam = blurCaptureCamera.transform;
            Transform src = mainCamera.transform;
            if (cam.parent == src)
            {
                cam.localPosition = Vector3.zero;
                cam.localRotation = Quaternion.identity;
            }
            else
            {
                cam.SetPositionAndRotation(src.position, src.rotation);
            }

            blurCaptureCamera.orthographic = mainCamera.orthographic;
            blurCaptureCamera.orthographicSize = mainCamera.orthographicSize;
        }

        private void EnsureBlurRt()
        {
            int w = Mathf.Max(320, Screen.width / 2);
            int h = Mathf.Max(180, Screen.height / 2);
            if (_blurRt != null && (_blurRt.width != w || _blurRt.height != h))
            {
                ReleaseBlurRt();
            }
            if (_blurRt == null)
            {
                _blurRt = new RenderTexture(w, h, 0, RenderTextureFormat.Default)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    antiAliasing = 1,
                    useMipMap = false
                };
                _blurRt.Create();
            }
            if (_runtimeBlurMat != null && _blurRt != null)
            {
                _runtimeBlurMat.SetFloat(AspectYId, (float)_blurRt.height / Mathf.Max(1, _blurRt.width));
            }
        }

        private void ReleaseBlurRt()
        {
            if (_blurRt == null) return;
            if (blurCaptureCamera != null && blurCaptureCamera.targetTexture == _blurRt)
            {
                blurCaptureCamera.targetTexture = null;
            }
            _blurRt.Release();
            Destroy(_blurRt);
            _blurRt = null;
        }

        // ------------------------------------------------------------- vignette

        private void UpdateVignette(float elapsed)
        {
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, vignetteRecoveryDuration));
            float severity = vignettePeakSeverity * (1f - Smooth01(t));
            severity *= Mathf.Clamp01(elapsed / 0.06f); // very fast attack, no pop

            if (_runtimeVignetteMat != null)
            {
                _runtimeVignetteMat.SetFloat(SeverityId, severity);
                _runtimeVignetteMat.SetFloat(InnerRadiusId, Mathf.Lerp(0.94f, 0.70f, severity));
                _runtimeVignetteMat.SetFloat(OuterRadiusId, Mathf.Lerp(1.32f, 1.06f, severity));
                _runtimeVignetteMat.SetFloat(EdgeNoiseId, Mathf.Lerp(0.07f, 0.15f, severity));
                _runtimeVignetteMat.SetFloat(PulseId, 0.30f * severity * (0.5f + 0.5f * Mathf.Sin(elapsed * 7f)));
            }

            if (woundVignetteImage != null)
            {
                Color c = woundVignetteImage.color;
                c.a = Mathf.Clamp01(severity * 0.95f);
                woundVignetteImage.color = c;
            }
        }

        // ---------------------------------------------------------------- audio

        private void PlayImpact()
        {
            if (impactAudioSource == null || stoneImpactClip == null) return;
            impactAudioSource.PlayOneShot(stoneImpactClip, impactVolume);
        }

        private void StartTinnitus()
        {
            if (tinnitusAudioSource == null || earRingingClip == null) return;
            tinnitusAudioSource.clip = earRingingClip;
            tinnitusAudioSource.loop = true;
            tinnitusAudioSource.volume = 0f;
            tinnitusAudioSource.Play();
        }

        private void UpdateAudio(float elapsed)
        {
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, audioRecoveryDuration));
            float ease = Smooth01(t);

            // Exponential sweep reads as a natural un-muffle.
            float cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(lowPassMinCutoffHz), Mathf.Log(22000f), ease));
            SetLowPassCutoff(cutoff);

            if (tinnitusAudioSource != null && tinnitusAudioSource.isPlaying)
            {
                float ramp = Mathf.Clamp01(elapsed / 0.08f);
                tinnitusAudioSource.volume = tinnitusPeakVolume * ramp * Mathf.Pow(1f - ease, 1.35f);
                if (t >= 1f) tinnitusAudioSource.Stop();
            }
        }

        private void SetLowPassCutoff(float hz)
        {
            if (_cameraLowPass != null) _cameraLowPass.cutoffFrequency = hz;
            for (int i = 0; i < _tempLowPassFilters.Count; i++)
            {
                if (_tempLowPassFilters[i] != null) _tempLowPassFilters[i].cutoffFrequency = hz;
            }
        }

        private void BuildMuffleTargets()
        {
            AudioSource[] sources = FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                if (src == null || src == tinnitusAudioSource || src == impactAudioSource) continue;
                if (tinnitusAudioSource != null && src.gameObject == tinnitusAudioSource.gameObject) continue;
                if (impactAudioSource != null && src.gameObject == impactAudioSource.gameObject) continue;
                if (mainCamera != null && src.gameObject == mainCamera.gameObject) continue; // camera filter already covers it
                if (src.GetComponent<AudioLowPassFilter>() != null) continue;

                AudioLowPassFilter filter = src.gameObject.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = lowPassMinCutoffHz;
                filter.lowpassResonanceQ = 1f;
                _tempLowPassFilters.Add(filter);
            }
        }

        private void RemoveTempMuffle()
        {
            for (int i = 0; i < _tempLowPassFilters.Count; i++)
            {
                if (_tempLowPassFilters[i] != null) Destroy(_tempLowPassFilters[i]);
            }
            _tempLowPassFilters.Clear();
        }

        // ------------------------------------------------------------- post fx

        private void UpdatePostFx(float elapsed)
        {
            if (_chromatic != null)
            {
                _chromatic.intensity.overrideState = true;
                _chromatic.intensity.value = chromaticPeak * (1f - Smooth01(Mathf.Clamp01(elapsed / 2.2f)));
            }
            if (_lensDistortion != null)
            {
                _lensDistortion.intensity.overrideState = true;
                _lensDistortion.intensity.value = -0.15f * (1f - Smooth01(Mathf.Clamp01(elapsed / 0.7f)));
            }
        }

        private void BuildPostFx()
        {
            if (postProcessVolume == null || postProcessVolume.sharedProfile == null) return;

            _runtimeProfile = Instantiate(postProcessVolume.sharedProfile);
            _runtimeProfile.name = postProcessVolume.sharedProfile.name + " (Landing FX Runtime)";

            var go = new GameObject("LandingFeedbackPostFX");
            go.layer = postProcessVolume.gameObject.layer;

            _runtimeVolume = go.AddComponent<Volume>();
            _runtimeVolume.isGlobal = true;
            _runtimeVolume.priority = postProcessVolume.priority + 1;
            _runtimeVolume.weight = 1f;
            _runtimeVolume.sharedProfile = _runtimeProfile;

            if (!_runtimeProfile.TryGet<ChromaticAberration>(out _chromatic))
            {
                _chromatic = _runtimeProfile.Add<ChromaticAberration>(true);
            }
            if (!_runtimeProfile.TryGet<LensDistortion>(out _lensDistortion))
            {
                _lensDistortion = _runtimeProfile.Add<LensDistortion>(true);
            }

            _chromatic.active = true;
            _lensDistortion.active = true;
            _chromatic.intensity.overrideState = true;
            _chromatic.intensity.value = 0f;
            _lensDistortion.intensity.overrideState = true;
            _lensDistortion.intensity.value = 0f;
        }

        // ------------------------------------------------------------- setup

        private void BuildBlurMaterial()
        {
            Material source = blurMaterialTemplate;
            if (source == null && blurOverlayImage != null && blurOverlayImage.material != null
                && blurOverlayImage.material.shader != null
                && blurOverlayImage.material.shader.name == "UI/StunBlur")
            {
                source = blurOverlayImage.material;
            }
            if (source != null) _runtimeBlurMat = new Material(source);
            else
            {
                Shader shader = Shader.Find("UI/StunBlur");
                if (shader != null) _runtimeBlurMat = new Material(shader);
            }

            if (_runtimeBlurMat == null || blurOverlayImage == null) return;

            _runtimeBlurMat.SetFloat(BlurAmountId, 0f);
            _runtimeBlurMat.SetFloat(MaxBlurRadiusId, blurMaxRadius);
            blurOverlayImage.material = _runtimeBlurMat;
            blurOverlayImage.raycastTarget = false;
            blurOverlayImage.gameObject.SetActive(false);
        }

        private void BuildVignetteMaterial()
        {
            Material source = vignetteMaterialTemplate;
            if (source == null && woundVignetteImage != null && woundVignetteImage.material != null
                && woundVignetteImage.material.shader != null
                && woundVignetteImage.material.shader.name == "UI/BloodVignette")
            {
                source = woundVignetteImage.material;
            }
            if (source != null) _runtimeVignetteMat = new Material(source);
            else
            {
                Shader shader = Shader.Find("UI/BloodVignette");
                if (shader != null) _runtimeVignetteMat = new Material(shader);
            }

            if (_runtimeVignetteMat == null || woundVignetteImage == null) return;

            _runtimeVignetteMat.SetFloat(SeverityId, 0f);
            _runtimeVignetteMat.SetColor(DarkColorId, outerYellowColor);
            _runtimeVignetteMat.SetColor(BrightColorId, innerYellowColor);
            woundVignetteImage.material = _runtimeVignetteMat;
            woundVignetteImage.raycastTarget = false;
            woundVignetteImage.gameObject.SetActive(false);
        }

        private void ResolveAudio()
        {
            if (impactAudioSource == null)
            {
                Transform host = mainCamera != null ? mainCamera.transform : transform;
                impactAudioSource = host.gameObject.AddComponent<AudioSource>();
                _impactSourceCreated = true;
            }
            impactAudioSource.playOnAwake = false;
            impactAudioSource.loop = false;
            impactAudioSource.spatialBlend = 0f;

            if (tinnitusAudioSource == null)
            {
                tinnitusAudioSource = gameObject.AddComponent<AudioSource>();
            }
            tinnitusAudioSource.playOnAwake = false;
            tinnitusAudioSource.loop = true;
            tinnitusAudioSource.spatialBlend = 0f;
            tinnitusAudioSource.volume = 0f;

            if (stoneImpactClip == null && !string.IsNullOrEmpty(stoneSlamResourcePath))
            {
                stoneImpactClip = Resources.Load<AudioClip>(stoneSlamResourcePath);
            }
            if (earRingingClip == null && !string.IsNullOrEmpty(tinnitusResourcePath))
            {
                earRingingClip = Resources.Load<AudioClip>(tinnitusResourcePath);
            }

            if (audioLowPassFilter == null && mainCamera != null)
            {
                audioLowPassFilter = mainCamera.GetComponent<AudioLowPassFilter>();
            }
            if (audioLowPassFilter == null && mainCamera != null)
            {
                audioLowPassFilter = mainCamera.gameObject.AddComponent<AudioLowPassFilter>();
                _cameraLowPassCreated = true;
            }
            _cameraLowPass = audioLowPassFilter;
            if (_cameraLowPass != null)
            {
                _cameraLowPass.cutoffFrequency = 22000f;
                _cameraLowPass.lowpassResonanceQ = 1f;
            }
        }

        private void RestoreState()
        {
            if (blurCaptureCamera != null) blurCaptureCamera.enabled = false;
            if (blurOverlayImage != null) blurOverlayImage.gameObject.SetActive(false);
            if (_runtimeBlurMat != null) _runtimeBlurMat.SetFloat(BlurAmountId, 0f);

            if (woundVignetteImage != null)
            {
                Color c = woundVignetteImage.color;
                c.a = 0f;
                woundVignetteImage.color = c;
                woundVignetteImage.gameObject.SetActive(false);
            }
            if (_runtimeVignetteMat != null) _runtimeVignetteMat.SetFloat(SeverityId, 0f);

            if (_chromatic != null) _chromatic.intensity.value = 0f;
            if (_lensDistortion != null) _lensDistortion.intensity.value = 0f;

            SetLowPassCutoff(22000f);
            RemoveTempMuffle();

            if (tinnitusAudioSource != null)
            {
                tinnitusAudioSource.Stop();
                tinnitusAudioSource.volume = 0f;
            }

            ReleaseBlurRt();
            _blurFinished = true;
        }

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
