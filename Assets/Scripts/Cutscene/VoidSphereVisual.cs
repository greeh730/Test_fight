using UnityEngine;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет визуалом и параметрами шейдера Custom/VoidSolarSphere
    /// для созданных сфер (жёлтый/зелёный Роберт, жёлтый Иво и т.д.).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public class VoidSphereVisual : MonoBehaviour
    {
        [Header("--- Appearance ---")]
        [SerializeField] private float baseScale = 0.34f;
        [SerializeField] private Color coreColor = new Color(1f, 0.96f, 0.68f, 1f);
        [SerializeField] private Color edgeColor = new Color(1f, 0.80f, 0.08f, 1f);
        [SerializeField] private Color coronaColor = new Color(1f, 0.85f, 0.22f, 1f);
        [SerializeField] private float coreEmission = 2.8f;
        [SerializeField] private float edgeBrightness = 0.72f;
        [SerializeField] private float depthPower = 1.85f;
        [SerializeField] private float coronaIntensity = 0.58f;

        [Header("--- Motion Trail ---")]
        [SerializeField] private TrailRenderer motionTrail;
        [SerializeField] private float trailHeadAlpha = 0.48f;
        [SerializeField] private float trailMidAlpha = 0.20f;
        [SerializeField] private float trailRearOffset = 0.095f;

        [Header("--- Idle Breathing ---")]
        [SerializeField] private bool enableIdleBreathing = true;
        [SerializeField] private float breathCycleDuration = 3.8f;
        [SerializeField] private float breathScaleAmplitude = 0.010f;

        private SpriteRenderer _renderer;
        private MaterialPropertyBlock _mpb;

        private float _scaleMultiplier = 1f;
        private float _emissionMultiplier = 1f;
        private float _breathPhase;
        private Vector3 _prevWorldPos;
        private Vector2 _smoothedRearDir = Vector2.left;
        private bool _hasPrevPos;

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
        private static readonly int CoreEmissionId = Shader.PropertyToID("_CoreEmission");
        private static readonly int EdgeBrightnessId = Shader.PropertyToID("_EdgeBrightness");
        private static readonly int DepthPowerId = Shader.PropertyToID("_DepthPower");
        private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");

        public float BaseScale => baseScale;

        private void Awake()
        {
            _renderer = GetComponent<SpriteRenderer>();
            if (motionTrail == null) motionTrail = GetComponentInChildren<TrailRenderer>(true);
            if (motionTrail != null)
            {
                motionTrail.emitting = false;
                motionTrail.Clear();
            }
            _mpb = new MaterialPropertyBlock();
            _breathPhase = UnityEngine.Random.Range(0f, 1f);
            ApplyProperties(0f);
            SyncTrailGradient();
        }

        private void Update()
        {
            float breathWave = 0f;
            if (enableIdleBreathing && breathCycleDuration > 0.05f)
            {
                _breathPhase += Time.deltaTime / breathCycleDuration;
                if (_breathPhase > 1f) _breathPhase -= 1f;
                breathWave = Mathf.Sin(_breathPhase * Mathf.PI * 2f);
            }

            float finalScale = (baseScale + breathWave * breathScaleAmplitude) * _scaleMultiplier;
            transform.localScale = new Vector3(finalScale, finalScale, 1f);

            ApplyProperties(breathWave);
        }

        private void LateUpdate()
        {
            UpdateRearTrailAnchor();
        }

        private void UpdateRearTrailAnchor()
        {
            Vector3 currentPos = transform.position;
            if (!_hasPrevPos)
            {
                _prevWorldPos = currentPos;
                _hasPrevPos = true;
            }

            if (motionTrail != null && motionTrail.transform != transform)
            {
                Vector2 delta = (Vector2)(currentPos - _prevWorldPos);
                if (delta.sqrMagnitude > 0.000001f)
                {
                    Vector2 targetRear = -delta.normalized;
                    _smoothedRearDir = Vector2.Lerp(_smoothedRearDir, targetRear, 1f - Mathf.Exp(-18f * Time.deltaTime));
                    if (_smoothedRearDir.sqrMagnitude > 0.0001f) _smoothedRearDir.Normalize();
                }

                float rearDist = trailRearOffset * _scaleMultiplier;
                motionTrail.transform.position = currentPos + (Vector3)(_smoothedRearDir * rearDist);
            }

            _prevWorldPos = currentPos;
        }

        public void SetPalette(Color newCore, Color newEdge, Color newCorona)
        {
            coreColor = newCore;
            edgeColor = newEdge;
            coronaColor = newCorona;
            ApplyProperties(0f);
            SyncTrailGradient();
        }

        public void SetTrailEmitting(bool emitting, Vector2? initialMoveDirection = null)
        {
            if (motionTrail == null) motionTrail = GetComponentInChildren<TrailRenderer>(true);
            if (motionTrail == null) return;

            if (initialMoveDirection.HasValue && initialMoveDirection.Value.sqrMagnitude > 0.0001f)
            {
                _smoothedRearDir = -initialMoveDirection.Value.normalized;
            }

            _prevWorldPos = transform.position;
            _hasPrevPos = true;

            if (motionTrail.transform != transform)
            {
                motionTrail.transform.position = transform.position + (Vector3)(_smoothedRearDir * (trailRearOffset * _scaleMultiplier));
            }

            if (emitting)
            {
                SyncTrailGradient();
                motionTrail.Clear();
            }
            motionTrail.emitting = emitting;
        }

        private void SyncTrailGradient()
        {
            if (motionTrail == null) return;

            Color head = Color.Lerp(coreColor, edgeColor, 0.35f);
            Color mid = Color.Lerp(edgeColor, coronaColor, 0.5f);

            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(head, 0f),
                    new GradientColorKey(mid, 0.45f),
                    new GradientColorKey(coronaColor, 1f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(trailHeadAlpha, 0f),
                    new GradientAlphaKey(trailMidAlpha, 0.4f),
                    new GradientAlphaKey(0f, 1f)
                });
            motionTrail.colorGradient = grad;
        }

        public void SetEmissionProfile(float newCoreEmission, float newEdgeBrightness, float newCoronaIntensity)
        {
            coreEmission = Mathf.Max(0f, newCoreEmission);
            edgeBrightness = Mathf.Max(0.05f, newEdgeBrightness);
            coronaIntensity = Mathf.Max(0f, newCoronaIntensity);
            ApplyProperties(0f);
        }

        public void SetDepthPower(float newDepthPower)
        {
            depthPower = Mathf.Max(0.08f, newDepthPower);
            ApplyProperties(0f);
        }

        public void SetAppearProgress(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            // Мягкий вылет из точки с лёгким набором яркости
            float eased = 1f - Mathf.Pow(1f - p, 3f);
            _scaleMultiplier = eased;
            _emissionMultiplier = Mathf.Lerp(0.15f, 1f, p);

            float finalScale = baseScale * _scaleMultiplier;
            transform.localScale = new Vector3(finalScale, finalScale, 1f);
            ApplyProperties(0f);
        }

        public void SetScaleAndEmissionMultipliers(float scaleMult, float emissionMult)
        {
            _scaleMultiplier = Mathf.Max(0f, scaleMult);
            _emissionMultiplier = Mathf.Max(0f, emissionMult);
        }

        private void ApplyProperties(float breathWave)
        {
            if (_renderer == null) _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(CoreColorId, coreColor);
            _mpb.SetColor(EdgeColorId, edgeColor);
            _mpb.SetColor(CoronaColorId, coronaColor);
            _mpb.SetFloat(CoreEmissionId, Mathf.Max(0f, (coreEmission + breathWave * 0.12f) * _emissionMultiplier));
            _mpb.SetFloat(EdgeBrightnessId, Mathf.Max(0f, edgeBrightness * _emissionMultiplier));
            _mpb.SetFloat(DepthPowerId, depthPower);
            _mpb.SetFloat(CoronaIntensityId, Mathf.Max(0f, (coronaIntensity + breathWave * 0.03f) * _emissionMultiplier));
            _renderer.SetPropertyBlock(_mpb);
        }
    }
}
