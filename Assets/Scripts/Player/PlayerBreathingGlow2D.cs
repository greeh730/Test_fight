using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Combat.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerHealth2D), typeof(SpriteRenderer))]
    public sealed class PlayerBreathingGlow2D : MonoBehaviour
    {
        [SerializeField] private Light2D auraLight;

        private static readonly int EmissionIntensity = Shader.PropertyToID("_EmissionIntensity");

        private PlayerHealth2D _health;
        private SpriteRenderer _sprite;
        private MaterialPropertyBlock _properties;
        private float _baseLight;
        private float _baseEmission;
        private bool _hasEmission;
        private float _phase;
        private float _breathCount;
        private float _distress;

        // Signed brightness change shared by the sprite, the room light, and the vignette.
        public float BrightnessOffset { get; private set; }

        private void Awake()
        {
            _health = GetComponent<PlayerHealth2D>();
            _sprite = GetComponent<SpriteRenderer>();
            _properties = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            var pool = Combat.Environment.LevelLightingPool.For(gameObject.scene);
            if (pool) ApplySettings(pool.ivo);
            if (auraLight != null) _baseLight = auraLight.intensity;

            Material material = _sprite.sharedMaterial;
            _hasEmission = material != null && material.HasProperty(EmissionIntensity);
            if (_hasEmission)
            {
                _sprite.GetPropertyBlock(_properties);
                _baseEmission = _properties.HasFloat(EmissionIntensity)
                    ? _properties.GetFloat(EmissionIntensity)
                    : material.GetFloat(EmissionIntensity);
            }
        }

        private void Update()
        {
            if (_health.IsDead)
            {
                if (BrightnessOffset != 0f) ApplyBrightness(0f);
                _phase = _breathCount = _distress = 0f;
                return;
            }

            float missingHealth = _health.MaxHealth > 0f
                ? 1f - Mathf.Clamp01(_health.CurrentHealth / _health.MaxHealth)
                : 0f;
            _distress = Mathf.MoveTowards(_distress, missingHealth, Time.deltaTime * 3f);
            float strain = _distress * _distress;

            // At low HP, vary the time between breaths and add a second, shorter gasp.
            float irregularity = Mathf.PerlinNoise(_breathCount * 0.78f, 0.61f);
            float rate = Mathf.Lerp(0.32f, 2.2f, strain);
            rate *= Mathf.Lerp(1f, Mathf.Lerp(0.78f, 1.22f, irregularity), strain);
            float step = rate * Time.deltaTime;
            _breathCount += step;
            _phase = Mathf.Repeat(_phase + step, 1f);

            float smoothBreath = 0.5f - 0.5f * Mathf.Cos(_phase * Mathf.PI * 2f);
            float gasp = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(_phase - 0.24f) / 0.24f), 1.6f);
            float catchBreath = 0.55f * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(_phase - 0.63f) / 0.17f), 2f);
            float wave = Mathf.Lerp(smoothBreath, Mathf.Max(gasp, catchBreath), strain);
            ApplyBrightness((wave * 2f - 1f) * Mathf.Lerp(0.025f, 0.34f, strain));
        }

        public Light2D AuraLight => auraLight;

        public void ApplySettings(Combat.Environment.LocalLightSettings settings)
        {
            if (!auraLight) return;
            settings.Apply(auraLight);
            _baseLight = settings.intensity;
        }

        private void OnDisable()
        {
            ApplyBrightness(0f);
        }

        private void ApplyBrightness(float offset)
        {
            BrightnessOffset = offset;
            float multiplier = 1f + offset;
            if (auraLight != null) auraLight.intensity = _baseLight * multiplier;
            if (_hasEmission)
            {
                _sprite.GetPropertyBlock(_properties);
                _properties.SetFloat(EmissionIntensity, _baseEmission * multiplier);
                _sprite.SetPropertyBlock(_properties);
            }
        }
    }
}
