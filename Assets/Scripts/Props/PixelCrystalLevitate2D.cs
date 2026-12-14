using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Combat.Props
{
    /// <summary>
    /// Плавная (или привязанная к пиксельной сетке) левитация объекта вверх-вниз
    /// с лёгкой пульсацией привязанного 2D-света.
    /// </summary>
    [DisallowMultipleComponent]
    public class PixelCrystalLevitate2D : MonoBehaviour
    {
        [Header("--- Levitation ---")]
        [SerializeField] private float amplitude = 0.14f;
        [SerializeField] private float speed = 2.0f;
        [SerializeField] private float phaseOffset = 0f;

        [Tooltip("Округлять смещение по Y к пиксельной сетке (0 = идеально плавно).")]
        [SerializeField] private float snapPPU = 0f;

        [Header("--- Light Pulse (Optional) ---")]
        [SerializeField] private Light2D crystalLight;
        [Range(0f, 0.5f)]
        [SerializeField] private float lightIntensityPulse = 0.12f;
        [Range(0f, 0.5f)]
        [SerializeField] private float lightRadiusPulse = 0.10f;

        private Vector3 _baseLocalPos;
        private float _baseIntensity;
        private float _baseRadius;
        private bool _hasBaseLight;

        private void Awake()
        {
            _baseLocalPos = transform.localPosition;
            CaptureLight();
        }

        private void OnEnable()
        {
            _baseLocalPos = transform.localPosition;
            CaptureLight();
        }

        private void OnDisable()
        {
            transform.localPosition = _baseLocalPos;
            if (_hasBaseLight && crystalLight != null)
            {
                crystalLight.intensity = _baseIntensity;
                crystalLight.pointLightOuterRadius = _baseRadius;
            }
        }

        private void CaptureLight()
        {
            if (crystalLight == null) crystalLight = GetComponentInChildren<Light2D>();
            if (crystalLight != null && !_hasBaseLight)
            {
                _baseIntensity = crystalLight.intensity;
                _baseRadius = crystalLight.pointLightOuterRadius;
                _hasBaseLight = true;
            }
        }

        private void Update()
        {
            float s = Mathf.Sin(Time.time * speed + phaseOffset);
            float offsetY = s * amplitude;
            if (snapPPU > 0.5f)
            {
                offsetY = Mathf.Round(offsetY * snapPPU) / snapPPU;
            }

            transform.localPosition = _baseLocalPos + new Vector3(0f, offsetY, 0f);

            if (_hasBaseLight && crystalLight != null)
            {
                float norm = s * 0.5f + 0.5f; // 0..1
                crystalLight.intensity = Mathf.Max(0.05f, _baseIntensity * (1f + (norm - 0.5f) * 2f * lightIntensityPulse));
                crystalLight.pointLightOuterRadius = Mathf.Max(0.1f, _baseRadius + (norm - 0.5f) * 2f * lightRadiusPulse);
            }
        }
    }
}
