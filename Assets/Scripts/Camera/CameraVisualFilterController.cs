using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Combat.Cameras
{
    public enum VisualFilterPreset
    {
        Custom = 0,
        PrologueColdDungeon = 1,
        WarmShopSanctuary = 2,
        DramaticBoss = 3,
        RawNeutral = 4
    }

    /// <summary>
    /// Единая панель настройки фильтров камеры и цветокора поверх URP VolumeProfile.
    /// Позволяет крутить ключевые параметры 2D-картинки в одном месте и переключаться между пресетами локаций.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Volume))]
    public class CameraVisualFilterController : MonoBehaviour
    {
        [Header("--- Active Preset ---")]
        [SerializeField] private VisualFilterPreset currentPreset = VisualFilterPreset.PrologueColdDungeon;

        [Header("--- Color & Contrast ---")]
        [Range(-2f, 2f)]
        [SerializeField] private float postExposure = 0.08f;
        [Range(-50f, 50f)]
        [SerializeField] private float contrast = 10f;
        [Range(-60f, 60f)]
        [SerializeField] private float saturation = 6f;
        [SerializeField] private Color colorFilter = Color.white;
        [Range(-40f, 40f)]
        [SerializeField] private float temperature = -6f;

        [Header("--- Split Toning (Shadows vs Lights) ---")]
        [SerializeField] private Color shadowsTint = new Color(0.38f, 0.48f, 0.72f, 1f);
        [SerializeField] private Color highlightsTint = new Color(0.62f, 0.57f, 0.48f, 1f);
        [Range(-100f, 100f)]
        [SerializeField] private float splitBalance = -15f;

        [Header("--- Bloom (Glow) ---")]
        [Range(0f, 3f)]
        [SerializeField] private float bloomIntensity = 0.42f;
        [Range(0.5f, 2f)]
        [SerializeField] private float bloomThreshold = 0.98f;
        [Range(0f, 1f)]
        [SerializeField] private float bloomScatter = 0.65f;

        [Header("--- Vignette & Atmosphere ---")]
        [Range(0f, 0.75f)]
        [SerializeField] private float vignetteIntensity = 0.24f;
        [Range(0.1f, 1f)]
        [SerializeField] private float vignetteSmoothness = 0.48f;
        [SerializeField] private Color vignetteColor = new Color(0.02f, 0.03f, 0.07f, 1f);

        [Header("--- Lens Texture ---")]
        [Range(0f, 0.5f)]
        [SerializeField] private float chromaticAberration = 0.04f;
        [Range(0f, 0.5f)]
        [SerializeField] private float filmGrainIntensity = 0.07f;
        [SerializeField] private TonemappingMode tonemappingMode = TonemappingMode.Neutral;

        private Volume _volume;
        private Coroutine _blendRoutine;

        public VisualFilterPreset CurrentPreset => currentPreset;

        private void OnEnable()
        {
            _volume = GetComponent<Volume>();
            ApplyToVolumeProfile();
        }

        private void OnValidate()
        {
            if (_volume == null) _volume = GetComponent<Volume>();
            ApplyToVolumeProfile();
        }

        public void ApplyPreset(VisualFilterPreset preset)
        {
            currentPreset = preset;
            switch (preset)
            {
                case VisualFilterPreset.PrologueColdDungeon:
                    postExposure = 0.08f;
                    contrast = 10f;
                    saturation = 6f;
                    colorFilter = Color.white;
                    temperature = -6f;
                    shadowsTint = new Color(0.38f, 0.48f, 0.72f, 1f);
                    highlightsTint = new Color(0.62f, 0.57f, 0.48f, 1f);
                    splitBalance = -15f;
                    bloomIntensity = 0.42f;
                    bloomThreshold = 0.98f;
                    bloomScatter = 0.65f;
                    vignetteIntensity = 0.24f;
                    vignetteSmoothness = 0.48f;
                    vignetteColor = new Color(0.02f, 0.03f, 0.07f, 1f);
                    chromaticAberration = 0.04f;
                    filmGrainIntensity = 0.07f;
                    tonemappingMode = TonemappingMode.Neutral;
                    break;

                case VisualFilterPreset.WarmShopSanctuary:
                    postExposure = 0.18f;
                    contrast = 6f;
                    saturation = 10f;
                    colorFilter = new Color(1.00f, 0.96f, 0.90f, 1f);
                    temperature = 14f;
                    shadowsTint = new Color(0.45f, 0.42f, 0.52f, 1f);
                    highlightsTint = new Color(0.68f, 0.58f, 0.42f, 1f);
                    splitBalance = 15f;
                    bloomIntensity = 0.48f;
                    bloomThreshold = 0.95f;
                    bloomScatter = 0.70f;
                    vignetteIntensity = 0.18f;
                    vignetteSmoothness = 0.55f;
                    vignetteColor = new Color(0.06f, 0.04f, 0.02f, 1f);
                    chromaticAberration = 0.0f;
                    filmGrainIntensity = 0.04f;
                    tonemappingMode = TonemappingMode.Neutral;
                    break;

                case VisualFilterPreset.DramaticBoss:
                    postExposure = 0.02f;
                    contrast = 20f;
                    saturation = 12f;
                    colorFilter = Color.white;
                    temperature = -10f;
                    shadowsTint = new Color(0.30f, 0.32f, 0.65f, 1f);
                    highlightsTint = new Color(0.70f, 0.44f, 0.52f, 1f);
                    splitBalance = -10f;
                    bloomIntensity = 0.58f;
                    bloomThreshold = 0.92f;
                    bloomScatter = 0.72f;
                    vignetteIntensity = 0.34f;
                    vignetteSmoothness = 0.42f;
                    vignetteColor = new Color(0.03f, 0.01f, 0.05f, 1f);
                    chromaticAberration = 0.08f;
                    filmGrainIntensity = 0.10f;
                    tonemappingMode = TonemappingMode.ACES;
                    break;

                case VisualFilterPreset.RawNeutral:
                    postExposure = 0f;
                    contrast = 0f;
                    saturation = 0f;
                    colorFilter = Color.white;
                    temperature = 0f;
                    shadowsTint = new Color(0.5f, 0.5f, 0.5f, 1f);
                    highlightsTint = new Color(0.5f, 0.5f, 0.5f, 1f);
                    splitBalance = 0f;
                    bloomIntensity = 0.35f;
                    bloomThreshold = 1.05f;
                    bloomScatter = 0.65f;
                    vignetteIntensity = 0f;
                    vignetteSmoothness = 0.4f;
                    vignetteColor = Color.black;
                    chromaticAberration = 0f;
                    filmGrainIntensity = 0f;
                    tonemappingMode = TonemappingMode.None;
                    break;
            }

            ApplyToVolumeProfile();
        }

        public void BlendExposureAndVignette(float targetExposure, float targetVignette, float duration)
        {
            if (!Application.isPlaying) return;
            if (_blendRoutine != null) StopCoroutine(_blendRoutine);
            _blendRoutine = StartCoroutine(BlendRoutine(targetExposure, targetVignette, duration));
        }

        private IEnumerator BlendRoutine(float targetExp, float targetVig, float duration)
        {
            float startExp = postExposure;
            float startVig = vignetteIntensity;
            float t = 0f;
            float dur = Mathf.Max(0.01f, duration);
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                postExposure = Mathf.Lerp(startExp, targetExp, k);
                vignetteIntensity = Mathf.Lerp(startVig, targetVig, k);
                ApplyToVolumeProfile();
                yield return null;
            }
            postExposure = targetExp;
            vignetteIntensity = targetVig;
            ApplyToVolumeProfile();
            _blendRoutine = null;
        }

        public void ApplyToVolumeProfile()
        {
            if (_volume == null) _volume = GetComponent<Volume>();
            if (_volume == null || _volume.sharedProfile == null) return;

            VolumeProfile profile = _volume.sharedProfile;
            if (profile.components != null)
            {
                profile.components.RemoveAll(c => c == null);
            }

            var tm = GetOrAdd<Tonemapping>(profile);
            tm.mode.Override(tonemappingMode);

            var wb = GetOrAdd<WhiteBalance>(profile);
            wb.temperature.Override(temperature);
            wb.tint.Override(0f);

            var ca = GetOrAdd<ColorAdjustments>(profile);
            ca.postExposure.Override(postExposure);
            ca.contrast.Override(contrast);
            ca.saturation.Override(saturation);
            ca.colorFilter.Override(colorFilter);

            var st = GetOrAdd<SplitToning>(profile);
            st.shadows.Override(shadowsTint);
            st.highlights.Override(highlightsTint);
            st.balance.Override(splitBalance);

            var bloom = GetOrAdd<Bloom>(profile);
            bloom.intensity.Override(bloomIntensity);
            bloom.threshold.Override(bloomThreshold);
            bloom.scatter.Override(bloomScatter);

            var vig = GetOrAdd<Vignette>(profile);
            vig.intensity.Override(vignetteIntensity);
            vig.smoothness.Override(vignetteSmoothness);
            vig.color.Override(vignetteColor);

            var chr = GetOrAdd<ChromaticAberration>(profile);
            chr.intensity.Override(chromaticAberration);

            var fg = GetOrAdd<FilmGrain>(profile);
            fg.type.Override(FilmGrainLookup.Thin1);
            fg.intensity.Override(filmGrainIntensity);
            fg.response.Override(0.8f);

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(profile);
            }
#endif
        }

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet<T>(out var comp) || comp == null)
            {
                comp = profile.Add<T>(true);
#if UNITY_EDITOR
                if (!Application.isPlaying && UnityEditor.AssetDatabase.Contains(profile) && !UnityEditor.AssetDatabase.Contains(comp))
                {
                    UnityEditor.AssetDatabase.AddObjectToAsset(comp, profile);
                }
#endif
            }
            comp.active = true;
            return comp;
        }
    }
}
