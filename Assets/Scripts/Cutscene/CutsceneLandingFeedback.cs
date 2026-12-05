using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет обратной связью при жёстком приземлении Иво на каменный пол (Кадр 15):
    /// ударный звук + звон в ушах (AudioLowPassFilter), плавно спадающее размытие экрана,
    /// хроматическая аберрация и жёлтая виньетка ранения по краям экрана.
    /// </summary>
    [DisallowMultipleComponent]
    public class CutsceneLandingFeedback : MonoBehaviour
    {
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

        [Header("--- Recovery Durations ---")]
        [SerializeField] private float blurPeak = 1.0f;
        [SerializeField] private float blurRecoveryDuration = 3.4f;
        [SerializeField] private float vignettePeakSeverity = 0.88f;
        [SerializeField] private float vignetteRecoveryDuration = 3.8f;
        [SerializeField] private float lowPassMinCutoffHz = 420f;
        [SerializeField] private float audioRecoveryDuration = 3.2f;
        [SerializeField] private float chromaticPeak = 0.55f;

        private Material _runtimeBlurMat;
        private Material _runtimeVignetteMat;
        private RenderTexture _blurRt;
        private ChromaticAberration _chromatic;
        private LensDistortion _lensDistortion;
        private Coroutine _feedbackRoutine;

        private static readonly int BlurAmountId = Shader.PropertyToID("_BlurAmount");
        private static readonly int SeverityId = Shader.PropertyToID("_Severity");
        private static readonly int InnerRadiusId = Shader.PropertyToID("_InnerRadius");
        private static readonly int OuterRadiusId = Shader.PropertyToID("_OuterRadius");
        private static readonly int DarkColorId = Shader.PropertyToID("_DarkColor");
        private static readonly int BrightColorId = Shader.PropertyToID("_BrightColor");

        private void Awake()
        {
            if (mainCamera == null) mainCamera = Camera.main;

            if (blurMaterialTemplate != null && blurOverlayImage != null)
            {
                _runtimeBlurMat = new Material(blurMaterialTemplate);
                _runtimeBlurMat.SetFloat(BlurAmountId, 0f);
                blurOverlayImage.material = _runtimeBlurMat;
                blurOverlayImage.raycastTarget = false;
                blurOverlayImage.gameObject.SetActive(false);
            }

            if (blurCaptureCamera != null)
            {
                blurCaptureCamera.enabled = false;
            }

            if (vignetteMaterialTemplate != null && woundVignetteImage != null)
            {
                _runtimeVignetteMat = new Material(vignetteMaterialTemplate);
                _runtimeVignetteMat.SetFloat(SeverityId, 0f);
                _runtimeVignetteMat.SetColor(DarkColorId, outerYellowColor);
                _runtimeVignetteMat.SetColor(BrightColorId, innerYellowColor);
                woundVignetteImage.material = _runtimeVignetteMat;
                woundVignetteImage.raycastTarget = false;
                woundVignetteImage.gameObject.SetActive(false);
            }

            if (postProcessVolume != null && postProcessVolume.profile != null)
            {
                postProcessVolume.profile.TryGet(out _chromatic);
                postProcessVolume.profile.TryGet(out _lensDistortion);
            }

            if (audioLowPassFilter != null)
            {
                audioLowPassFilter.cutoffFrequency = 22000f;
            }
        }

        private void OnDestroy()
        {
            ReleaseBlurRt();
            if (_runtimeBlurMat != null) Destroy(_runtimeBlurMat);
            if (_runtimeVignetteMat != null) Destroy(_runtimeVignetteMat);
        }

        public void TriggerLandingImpactFeedback()
        {
            if (_feedbackRoutine != null)
            {
                StopCoroutine(_feedbackRoutine);
            }
            _feedbackRoutine = StartCoroutine(LandingFeedbackRoutine());
        }

        private IEnumerator LandingFeedbackRoutine()
        {
            if (impactAudioSource != null && stoneImpactClip != null)
            {
                impactAudioSource.PlayOneShot(stoneImpactClip);
            }

            if (tinnitusAudioSource != null && earRingingClip != null)
            {
                tinnitusAudioSource.clip = earRingingClip;
                tinnitusAudioSource.loop = true;
                tinnitusAudioSource.volume = 0.85f;
                tinnitusAudioSource.Play();
            }

            EnsureBlurRt();
            if (blurCaptureCamera != null && mainCamera != null)
            {
                blurCaptureCamera.orthographic = true;
                blurCaptureCamera.orthographicSize = mainCamera.orthographicSize;
                blurCaptureCamera.backgroundColor = mainCamera.backgroundColor;
                blurCaptureCamera.clearFlags = mainCamera.clearFlags;
                blurCaptureCamera.targetTexture = _blurRt;
                blurCaptureCamera.enabled = true;
            }

            if (blurOverlayImage != null && _blurRt != null)
            {
                blurOverlayImage.texture = _blurRt;
                blurOverlayImage.gameObject.SetActive(true);
            }

            if (woundVignetteImage != null)
            {
                woundVignetteImage.gameObject.SetActive(true);
            }

            float maxDuration = Mathf.Max(blurRecoveryDuration, Mathf.Max(vignetteRecoveryDuration, audioRecoveryDuration));
            float elapsed = 0f;

            while (elapsed < maxDuration)
            {
                elapsed += Time.deltaTime;

                // 1. Синхронизируем размер камеры размытия
                if (blurCaptureCamera != null && mainCamera != null && blurCaptureCamera.enabled)
                {
                    blurCaptureCamera.orthographicSize = mainCamera.orthographicSize;
                }

                // 2. Размытие (сначала держится, потом медленно спадает)
                float blurT = blurRecoveryDuration > 0.05f ? Mathf.Clamp01(elapsed / blurRecoveryDuration) : 1f;
                float blurVal = blurPeak * Mathf.Pow(1f - blurT, 1.45f);
                if (_runtimeBlurMat != null)
                {
                    _runtimeBlurMat.SetFloat(BlurAmountId, blurVal);
                }

                if (blurT >= 1f && blurCaptureCamera != null && blurCaptureCamera.enabled)
                {
                    blurCaptureCamera.enabled = false;
                    if (blurOverlayImage != null) blurOverlayImage.gameObject.SetActive(false);
                }

                // 3. Жёлтая виньетка ранения
                float vigT = vignetteRecoveryDuration > 0.05f ? Mathf.Clamp01(elapsed / vignetteRecoveryDuration) : 1f;
                float sev = vignettePeakSeverity * Mathf.Pow(1f - vigT, 1.35f);
                if (_runtimeVignetteMat != null)
                {
                    _runtimeVignetteMat.SetFloat(SeverityId, sev);
                    _runtimeVignetteMat.SetFloat(InnerRadiusId, Mathf.Lerp(0.92f, 0.52f, sev));
                    _runtimeVignetteMat.SetFloat(OuterRadiusId, Mathf.Lerp(1.30f, 1.02f, sev));
                }
                if (woundVignetteImage != null)
                {
                    Color c = woundVignetteImage.color;
                    c.a = Mathf.Clamp01(sev * 0.95f);
                    woundVignetteImage.color = c;
                }

                // 4. Хроматическая аберрация и искажение оглушения
                if (_chromatic != null)
                {
                    _chromatic.intensity.overrideState = true;
                    _chromatic.intensity.value = chromaticPeak * Mathf.Pow(1f - blurT, 1.8f);
                }
                if (_lensDistortion != null)
                {
                    _lensDistortion.intensity.overrideState = true;
                    _lensDistortion.intensity.value = -0.18f * Mathf.Pow(1f - Mathf.Clamp01(elapsed / 0.85f), 2f);
                }

                // 5. Оглушение звука и звон в ушах
                float audT = audioRecoveryDuration > 0.05f ? Mathf.Clamp01(elapsed / audioRecoveryDuration) : 1f;
                float audEase = audT * audT * (3f - 2f * audT);
                if (audioLowPassFilter != null)
                {
                    audioLowPassFilter.cutoffFrequency = Mathf.Lerp(lowPassMinCutoffHz, 22000f, audEase);
                }
                if (tinnitusAudioSource != null && tinnitusAudioSource.isPlaying)
                {
                    tinnitusAudioSource.volume = 0.85f * (1f - audEase);
                    if (audT >= 1f) tinnitusAudioSource.Stop();
                }

                yield return null;
            }

            if (blurCaptureCamera != null) blurCaptureCamera.enabled = false;
            if (blurOverlayImage != null) blurOverlayImage.gameObject.SetActive(false);
            if (woundVignetteImage != null) woundVignetteImage.gameObject.SetActive(false);
            if (_chromatic != null) _chromatic.intensity.value = 0f;
            if (_lensDistortion != null) _lensDistortion.intensity.value = 0f;
            if (audioLowPassFilter != null) audioLowPassFilter.cutoffFrequency = 22000f;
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
                _blurRt = new RenderTexture(w, h, 0, RenderTextureFormat.Default);
                _blurRt.filterMode = FilterMode.Bilinear;
                _blurRt.Create();
            }
        }

        private void ReleaseBlurRt()
        {
            if (_blurRt != null)
            {
                if (blurCaptureCamera != null && blurCaptureCamera.targetTexture == _blurRt)
                {
                    blurCaptureCamera.targetTexture = null;
                }
                _blurRt.Release();
                Destroy(_blurRt);
                _blurRt = null;
            }
        }
    }
}
