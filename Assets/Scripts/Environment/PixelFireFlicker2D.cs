using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Combat.Environment
{
    /// <summary>
    /// Лёгкое живое потрескивание и мерцание для 2D-света факелов и свечей.
    /// Работает в Play Mode (или при включённом previewInEditMode) поверх базовых значений Light2D.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Light2D))]
    public class PixelFireFlicker2D : MonoBehaviour
    {
        [Header("--- Flicker Strength ---")]
        [Tooltip("Относительное колебание яркости (например 0.08 = ±8% от базовой яркости Light2D).")]
        [Range(0f, 0.5f)]
        [SerializeField] private float intensityAmplitude = 0.08f;

        [Tooltip("Амплитуда колебания внешнего радиуса света в юнитах (даёт живой сдвиг пиксельного контура на стенах).")]
        [Range(0f, 0.5f)]
        [SerializeField] private float radiusAmplitude = 0.10f;

        [Tooltip("Лёгкое дрожание позиции источника огня (в юнитах).")]
        [Range(0f, 0.08f)]
        [SerializeField] private float positionJitter = 0.02f;

        [Header("--- Rhythm & Crackle ---")]
        [Tooltip("Скорость мерцания.")]
        [Range(0.5f, 20f)]
        [SerializeField] private float speed = 5.5f;

        [Tooltip("Характер потрескивания: 0 = мягкое покачивание, 1 = более резкие всполохи.")]
        [Range(0f, 1f)]
        [SerializeField] private float crackleSharpness = 0.35f;

        [Tooltip("Частота обновления кадров мерцания (Гц) для пиксель-арт ритма. 0 = плавно каждый кадр.")]
        [Range(0f, 30f)]
        [SerializeField] private float stepRateHz = 12f;

        [Tooltip("Сдвиг фазы шума (0 = вычисляется автоматически, чтобы разные факелы не мигали синхронно).")]
        [SerializeField] private float seedOffset = 0f;

        private Light2D _light;
        private float _baseIntensity;
        private float _baseOuterRadius;
        private Vector3 _baseLocalPos;
        private bool _capturedBase;
        private float _effectiveSeed;
        private float _lastSampleTime = -999f;

        private void Awake()
        {
            var settings = LevelLightingPool.For(gameObject.scene)?.Fire(transform);
            if (settings != null) ApplySettings(settings);
            Initialize();
        }

        public void ApplySettings(FireLightSettings settings)
        {
            RestoreBase();
            _capturedBase = false;
            settings.Apply(GetComponent<Light2D>());
            intensityAmplitude = settings.intensityAmplitude;
            radiusAmplitude = settings.radiusAmplitude;
            positionJitter = settings.positionJitter;
            speed = settings.speed;
            crackleSharpness = settings.crackleSharpness;
            stepRateHz = settings.stepRateHz;
            seedOffset = settings.seedOffset;
            Initialize();
            enabled = settings.flicker;
        }

        public void CaptureSettings(FireLightSettings settings)
        {
            settings.Capture(GetComponent<Light2D>());
            settings.flicker = enabled;
            settings.intensityAmplitude = intensityAmplitude;
            settings.radiusAmplitude = radiusAmplitude;
            settings.positionJitter = positionJitter;
            settings.speed = speed;
            settings.crackleSharpness = crackleSharpness;
            settings.stepRateHz = stepRateHz;
            settings.seedOffset = seedOffset;
        }

        private void OnEnable()
        {
            Initialize();
        }

        private void OnDisable()
        {
            RestoreBase();
        }

        private void Initialize()
        {
            if (_light == null) _light = GetComponent<Light2D>();
            if (_light == null) return;

            if (!_capturedBase)
            {
                _baseIntensity = _light.intensity;
                _baseOuterRadius = _light.pointLightOuterRadius;
                _baseLocalPos = transform.localPosition;
                _capturedBase = true;
            }

            _effectiveSeed = Mathf.Abs(seedOffset) > 0.001f
                ? seedOffset
                : Mathf.Abs(transform.position.x * 17.3f + transform.position.y * 31.7f + 5.1f) % 1000f;
            _lastSampleTime = -999f;
        }

        private void RestoreBase()
        {
            if (!_capturedBase || _light == null) return;
            _light.intensity = _baseIntensity;
            _light.pointLightOuterRadius = _baseOuterRadius;
            transform.localPosition = _baseLocalPos;
        }

        private void Update()
        {
            if (_light == null || !_capturedBase) return;

            float t = Time.time;
            if (stepRateHz > 0.01f)
            {
                float step = 1f / stepRateHz;
                if (t - _lastSampleTime < step) return;
                t = Mathf.Floor(t * stepRateHz) * step;
                _lastSampleTime = Time.time;
            }

            Sample(t, _effectiveSeed, speed, crackleSharpness, positionJitter, out float combined, out Vector3 offset);
            _light.intensity = Mathf.Max(0f, _baseIntensity * (1f + combined * intensityAmplitude));
            _light.pointLightOuterRadius = Mathf.Max(0.1f, _baseOuterRadius + combined * radiusAmplitude);
            if (positionJitter > 0.0001f) transform.localPosition = _baseLocalPos + offset;
        }

        public static void Sample(float t, float seed, float speed, float sharpness, float jitter,
            out float combined, out Vector3 offset)
        {
            float n1 = Mathf.PerlinNoise(seed, t * speed) * 2f - 1f;
            float n2 = Mathf.PerlinNoise(seed + 37.3f, t * speed * 2.7f) * 2f - 1f;
            float crackle = Mathf.Sign(n2) * Mathf.Pow(Mathf.Abs(n2), 2.2f);
            combined = Mathf.Lerp(n1, n1 * 0.55f + crackle * 0.75f, sharpness);
            offset = new Vector3(Mathf.PerlinNoise(seed + 11.1f, t * speed * 1.9f) * 2f - 1f,
                Mathf.PerlinNoise(seed + 73.7f, t * speed * 2.3f) * 2f - 1f, 0f) * jitter;
        }
    }
}
