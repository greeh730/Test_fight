using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Combat.Characters
{
    /// <summary>
    /// Управляет визуалом Драматурга (сгусток тёмной Архе без физического тела):
    /// непрерывное органическое парение и дыхание, перетекание слоёв шейдера,
    /// вращающиеся энергетические усики-шлейфы и пульсация 2D-света.
    /// Поддерживает переключение палитры от нейтральной к напряжённой.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class DramaturgEntityVisual : MonoBehaviour
    {
        [Serializable]
        public struct OrbitTendrilConfig
        {
            public Transform Anchor;
            public TrailRenderer Trail;
            public float RadiusX;
            public float RadiusY;
            public float AngularSpeed;
            public float PhaseOffset;
            public float TiltDegrees;
            public float VerticalWobble;
        }

        [Header("--- Visual Layers ---")]
        [SerializeField] private Transform visualPivot;
        [SerializeField] private SpriteRenderer coreRenderer;
        [SerializeField] private SpriteRenderer auraRenderer;
        [SerializeField] private Light2D archeLight;
        [SerializeField] private ParticleSystem sparksParticles;

        [Header("--- Floating & Breathing Motion ---")]
        [SerializeField] private float floatAmplitudeX = 0.08f;
        [SerializeField] private float floatAmplitudeY = 0.14f;
        [SerializeField] private float floatSpeed = 1.15f;
        [SerializeField] private float breathSpeed = 1.85f;
        [SerializeField] private float breathScaleAmplitude = 0.055f;
        [SerializeField] private float tiltAmplitudeDegrees = 5.5f;
        [SerializeField] private Vector3 coreBaseScale = new Vector3(2.35f, 2.55f, 1f);
        [SerializeField] private Vector3 auraBaseScale = new Vector3(3.15f, 3.35f, 1f);

        [Header("--- Dark Arche Energy & Palette ---")]
        [SerializeField, Range(0.2f, 3f)] private float energyFlowMultiplier = 1f;
        [SerializeField, Range(0f, 1f)] private float dramaticTension = 0f;
        [SerializeField] private Color neutralVoidCore = new Color(0.01f, 0.005f, 0.02f, 1f);
        [SerializeField] private Color neutralMidIndigo = new Color(0.13f, 0.04f, 0.28f, 1f);
        [SerializeField] private Color neutralRimViolet = new Color(0.50f, 0.16f, 0.88f, 1f);
        [SerializeField] private Color neutralThreadLilac = new Color(0.68f, 0.36f, 0.98f, 1f);

        [Space(4)]
        [SerializeField] private Color tenseMidColor = new Color(0.24f, 0.02f, 0.14f, 1f);
        [SerializeField] private Color tenseRimColor = new Color(0.92f, 0.10f, 0.28f, 1f);
        [SerializeField] private Color tenseThreadColor = new Color(1f, 0.42f, 0.56f, 1f);

        [Header("--- Light 2D Pulse ---")]
        [SerializeField] private float lightBaseIntensity = 0.72f;
        [SerializeField] private float lightPulseAmplitude = 0.18f;
        [SerializeField] private float lightPulseSpeed = 2.1f;
        [SerializeField] private float lightBaseOuterRadius = 3.4f;

        [Header("--- Speech Pulse Response ---")]
        [SerializeField] private float speechCoreScaleBonus = 0.18f;
        [SerializeField] private float speechAuraScaleBonus = 0.28f;
        [SerializeField] private float speechRimEmissionBonus = 1.65f;
        [SerializeField] private float speechThreadEmissionBonus = 1.25f;
        [SerializeField] private float speechAuraIntensityBonus = 0.65f;
        [SerializeField] private float speechLightIntensityBonus = 0.75f;
        [SerializeField] private float speechLightRadiusBonus = 0.9f;

        [Header("--- Orbiting Energy Tendrils ---")]
        [SerializeField] private OrbitTendrilConfig[] orbitingTendrils;

        private MaterialPropertyBlock _coreMpb;
        private MaterialPropertyBlock _auraMpb;
        private float _accumulatedTime;
        private float _speechPulse;
        private float _targetSpeechPulse;
        private float _lightningCastUntil;
        public float DialogueSpeechPulse { get; set; }

        private static readonly int CustomTimeId = Shader.PropertyToID("_CustomTime");
        private static readonly int VoidCoreColorId = Shader.PropertyToID("_VoidCoreColor");
        private static readonly int MidArcheColorId = Shader.PropertyToID("_MidArcheColor");
        private static readonly int RimEnergyColorId = Shader.PropertyToID("_RimEnergyColor");
        private static readonly int ThreadColorId = Shader.PropertyToID("_ThreadColor");
        private static readonly int RimEmissionId = Shader.PropertyToID("_RimEmission");
        private static readonly int ThreadEmissionId = Shader.PropertyToID("_ThreadEmission");
        private static readonly int AuraIntensityId = Shader.PropertyToID("_AuraIntensity");
        private static readonly int SwirlStrengthId = Shader.PropertyToID("_SwirlStrength");

        public float DramaticTension
        {
            get => dramaticTension;
            set => dramaticTension = Mathf.Clamp01(value);
        }

        public Light2D ArcheLight => archeLight;

        private void OnEnable()
        {
            var pool = Combat.Environment.LevelLightingPool.For(gameObject.scene);
            _lightingSettings = null;
            if (pool) ApplySettings(pool.dramaturg);
            EnsurePropertyBlocks();
            ClearTrails();
            UpdateVisuals(0f);
        }

        private void Update()
        {
            float dt = Application.isPlaying ? Mathf.Min(Time.deltaTime, 0.05f) : 0.016f;
            float speedBoost = Mathf.Lerp(1f, 1.55f, dramaticTension) * energyFlowMultiplier * (1f + _speechPulse * 0.45f);

            if (Application.isPlaying)
            {
                float castPulse = Mathf.Clamp01((_lightningCastUntil - Time.time) / 0.3f);
                float targetPulse = Mathf.Max(Mathf.Max(_targetSpeechPulse, DialogueSpeechPulse), castPulse);
                _speechPulse = Mathf.Lerp(_speechPulse, targetPulse, 1f - Mathf.Exp(-18f * dt));
                _accumulatedTime += dt * speedBoost;
            }
            else
            {
                _speechPulse = 0f;
                _targetSpeechPulse = 0f;
                _accumulatedTime = Time.realtimeSinceStartup * speedBoost;
            }

            UpdateVisuals(_accumulatedTime);
        }

        public void SetTension(float tension01)
        {
            dramaticTension = Mathf.Clamp01(tension01);
        }

        /// <summary>
        /// Задаёт текущую амплитуду пульсации речи [0..1] — сгусток расширяется и вспыхивает контуром.
        /// </summary>
        public void SetSpeechPulse(float pulse01)
        {
            _targetSpeechPulse = Mathf.Clamp01(pulse01);
        }

        public void EmitSpeechSparks(int count = 3)
        {
            if (sparksParticles != null && count > 0 && Application.isPlaying)
            {
                sparksParticles.Emit(count);
            }
        }

        public void PlayLightningCast()
        {
            _lightningCastUntil = Time.time + 0.45f;
            EmitSpeechSparks(8);
        }

        public void ClearTrails()
        {
            if (orbitingTendrils == null) return;
            for (int i = 0; i < orbitingTendrils.Length; i++)
            {
                if (orbitingTendrils[i].Trail != null)
                {
                    orbitingTendrils[i].Trail.Clear();
                }
            }
        }

        private void EnsurePropertyBlocks()
        {
            if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();
            if (_auraMpb == null) _auraMpb = new MaterialPropertyBlock();
        }

        private void UpdateVisuals(float t)
        {
            UpdatePivotAndScales(t);
            UpdateShaderProperties(t);
            UpdateOrbitingTendrils(t);
            UpdatePointLight(t);
        }

        private void UpdatePivotAndScales(float t)
        {
            float hoverX = Mathf.Sin(t * floatSpeed * 0.77f) * floatAmplitudeX
                         + Mathf.Cos(t * floatSpeed * 1.43f) * (floatAmplitudeX * 0.35f);
            float hoverY = Mathf.Sin(t * floatSpeed) * floatAmplitudeY
                         + Mathf.Sin(t * floatSpeed * 2.1f + 0.8f) * (floatAmplitudeY * 0.22f);
            float tilt = Mathf.Sin(t * floatSpeed * 0.65f + 0.4f) * tiltAmplitudeDegrees;

            if (visualPivot != null)
            {
                visualPivot.localPosition = new Vector3(hoverX, hoverY, 0f);
                visualPivot.localRotation = Quaternion.Euler(0f, 0f, tilt);
            }

            float breathWave = Mathf.Sin(t * breathSpeed);
            float inverseBreath = Mathf.Cos(t * breathSpeed * 1.15f);

            if (coreRenderer != null)
            {
                float speechScale = 1f + _speechPulse * speechCoreScaleBonus;
                float sx = (1f + breathWave * breathScaleAmplitude) * speechScale;
                float sy = (1f - breathWave * (breathScaleAmplitude * 0.75f) + inverseBreath * (breathScaleAmplitude * 0.35f)) * speechScale;
                coreRenderer.transform.localScale = new Vector3(coreBaseScale.x * sx, coreBaseScale.y * sy, 1f);
            }

            if (auraRenderer != null)
            {
                float speechAuraScale = 1f + _speechPulse * speechAuraScaleBonus;
                float auraWave = Mathf.Sin(t * breathSpeed * 0.82f + 1.2f);
                float sx = (1f + auraWave * (breathScaleAmplitude * 1.45f)) * speechAuraScale;
                float sy = (1f + Mathf.Cos(t * breathSpeed * 0.95f) * (breathScaleAmplitude * 1.25f)) * speechAuraScale;
                auraRenderer.transform.localScale = new Vector3(auraBaseScale.x * sx, auraBaseScale.y * sy, 1f);
                auraRenderer.transform.localPosition = new Vector3(-hoverX * 0.22f, -hoverY * 0.18f, 0f);
            }
        }

        private void UpdateShaderProperties(float t)
        {
            EnsurePropertyBlocks();

            Color midCol = Color.Lerp(neutralMidIndigo, tenseMidColor, dramaticTension);
            Color rimCol = Color.Lerp(neutralRimViolet, tenseRimColor, dramaticTension);
            Color threadCol = Color.Lerp(neutralThreadLilac, tenseThreadColor, dramaticTension);

            float pulse = Mathf.Sin(t * 2.4f) * 0.18f;

            if (coreRenderer != null)
            {
                coreRenderer.GetPropertyBlock(_coreMpb);
                _coreMpb.SetFloat(CustomTimeId, t);
                _coreMpb.SetColor(VoidCoreColorId, neutralVoidCore);
                _coreMpb.SetColor(MidArcheColorId, midCol);
                _coreMpb.SetColor(RimEnergyColorId, rimCol);
                _coreMpb.SetColor(ThreadColorId, threadCol);
                _coreMpb.SetFloat(RimEmissionId, Mathf.Lerp(1.65f, 2.35f, dramaticTension) + pulse + _speechPulse * speechRimEmissionBonus);
                _coreMpb.SetFloat(ThreadEmissionId, 0.95f + _speechPulse * speechThreadEmissionBonus);
                _coreMpb.SetFloat(AuraIntensityId, 0.75f + _speechPulse * speechAuraIntensityBonus);
                _coreMpb.SetFloat(SwirlStrengthId, Mathf.Lerp(1.6f, 2.35f, dramaticTension) + _speechPulse * 0.85f);
                coreRenderer.SetPropertyBlock(_coreMpb);
            }

            if (auraRenderer != null)
            {
                auraRenderer.GetPropertyBlock(_auraMpb);
                _auraMpb.SetFloat(CustomTimeId, t * 0.85f + 19.7f);
                _auraMpb.SetColor(VoidCoreColorId, neutralVoidCore);
                _auraMpb.SetColor(MidArcheColorId, midCol);
                _auraMpb.SetColor(RimEnergyColorId, rimCol);
                _auraMpb.SetColor(ThreadColorId, threadCol);
                _auraMpb.SetFloat(RimEmissionId, Mathf.Lerp(1.1f, 1.75f, dramaticTension) - pulse * 0.5f + _speechPulse * (speechRimEmissionBonus * 0.65f));
                _auraMpb.SetFloat(ThreadEmissionId, 0.25f + _speechPulse * (speechThreadEmissionBonus * 0.45f));
                _auraMpb.SetFloat(AuraIntensityId, 1.1f + _speechPulse * (speechAuraIntensityBonus * 0.9f));
                _auraMpb.SetFloat(SwirlStrengthId, Mathf.Lerp(-1.25f, -1.9f, dramaticTension) - _speechPulse * 0.7f);
                auraRenderer.SetPropertyBlock(_auraMpb);
            }
        }

        private void UpdateOrbitingTendrils(float t)
        {
            if (orbitingTendrils == null) return;

            for (int i = 0; i < orbitingTendrils.Length; i++)
            {
                OrbitTendrilConfig cfg = orbitingTendrils[i];
                if (cfg.Anchor == null) continue;

                float angle = t * cfg.AngularSpeed + cfg.PhaseOffset;
                float radialMod = 1f + 0.16f * Mathf.Sin(t * 1.9f + cfg.PhaseOffset * 2.1f);
                float x = Mathf.Cos(angle) * cfg.RadiusX * radialMod;
                float y = Mathf.Sin(angle) * cfg.RadiusY * radialMod
                        + Mathf.Sin(angle * 2f + t * 1.3f) * cfg.VerticalWobble;

                float tiltRad = cfg.TiltDegrees * Mathf.Deg2Rad;
                float cosT = Mathf.Cos(tiltRad);
                float sinT = Mathf.Sin(tiltRad);
                Vector3 localPos = new Vector3(x * cosT - y * sinT, x * sinT + y * cosT, 0f);

                cfg.Anchor.localPosition = localPos;
            }
        }

        private void UpdatePointLight(float t)
        {
            if (archeLight == null) return;

            float pulse = Mathf.Sin(t * lightPulseSpeed) * lightPulseAmplitude
                        + Mathf.Cos(t * lightPulseSpeed * 1.7f) * (lightPulseAmplitude * 0.35f);
            archeLight.intensity = Mathf.Max(0.1f, lightBaseIntensity + pulse + _speechPulse * speechLightIntensityBonus);
            archeLight.pointLightOuterRadius = lightBaseOuterRadius + _speechPulse * speechLightRadiusBonus;

            Color lightNeutral = Color.Lerp(neutralMidIndigo, neutralRimViolet, 0.7f);
            Color lightTense = Color.Lerp(tenseMidColor, tenseRimColor, 0.7f);
            archeLight.color = Color.Lerp(_lightingSettings?.color ?? lightNeutral,
                _lightingSettings?.tenseColor ?? lightTense, dramaticTension);
        }

        private Combat.Environment.DramaturgLightSettings _lightingSettings;

        public void ApplySettings(Combat.Environment.DramaturgLightSettings settings)
        {
            if (!archeLight) return;
            _lightingSettings = settings;
            settings.Apply(archeLight);
            lightBaseIntensity = settings.intensity;
            lightBaseOuterRadius = settings.outerRadius;
            lightPulseAmplitude = settings.pulse;
            lightPulseSpeed = settings.speed;
            speechLightIntensityBonus = settings.speechIntensity;
            speechLightRadiusBonus = settings.speechRadius;
        }

        public void CaptureSettings(Combat.Environment.DramaturgLightSettings settings)
        {
            if (!archeLight) return;
            settings.Capture(archeLight);
            settings.intensity = lightBaseIntensity;
            settings.outerRadius = lightBaseOuterRadius;
            settings.color = Color.Lerp(neutralMidIndigo, neutralRimViolet, 0.7f);
            settings.tenseColor = Color.Lerp(tenseMidColor, tenseRimColor, 0.7f);
            settings.pulse = lightPulseAmplitude;
            settings.speed = lightPulseSpeed;
            settings.speechIntensity = speechLightIntensityBonus;
            settings.speechRadius = speechLightRadiusBonus;
        }
    }
}
