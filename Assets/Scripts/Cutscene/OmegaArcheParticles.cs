using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет постоянным роем частиц Архе вокруг Омеги:
    /// ровно заданное количество частиц (по умолчанию 20), которые никогда не исчезают,
    /// хаотично блуждают по шуму Перлина и мягко удерживаются в пределах заданного радиуса.
    /// </summary>
    [DisallowMultipleComponent]
    public class OmegaArcheParticles : MonoBehaviour
    {
        private struct MoteState
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public Vector2 Velocity;
            public float BaseScale;
            public float BaseAlpha;
            public float NoiseSeedX;
            public float NoiseSeedY;
            public float ShimmerPhase;
            public float ShimmerSpeed;
        }

        [Header("--- References ---")]
        [SerializeField] private Transform followTarget;
        [SerializeField] private Sprite moteSprite;
        [SerializeField] private Material moteMaterial;
        [SerializeField] private int sortingOrder = 8;

        [Header("--- Particle Count & Bounds ---")]
        [SerializeField] private int particleCount = 20;
        [SerializeField] private float minRadius = 0.22f;
        [SerializeField] private float maxRadius = 0.68f;

        [Header("--- Motion ---")]
        [SerializeField] private float wanderStrength = 0.58f;
        [SerializeField] private float wanderFrequency = 0.38f;
        [SerializeField] private float maxSpeed = 0.34f;
        [SerializeField] private float damping = 2.6f;
        [SerializeField] private float boundaryReturnForce = 2.2f;
        [SerializeField] private float innerPushForce = 1.6f;
        [SerializeField] private float attentiveSpeedMultiplier = 0.55f;

        [Header("--- Visuals ---")]
        [SerializeField] private float minScale = 0.018f;
        [SerializeField] private float maxScale = 0.045f;
        [SerializeField] private float minAlpha = 0.45f;
        [SerializeField] private float maxAlpha = 0.92f;
        [SerializeField] private float shimmerAmplitude = 0.07f;

        private MoteState[] _motes;
        private bool _isAttentive;
        private float _speedBlend = 1f;

        private void Awake()
        {
            if (followTarget == null)
            {
                GameObject point = GameObject.Find("IntroWhitePoint");
                if (point != null) followTarget = point.transform;
            }

            CreateMotes();
        }

        private void Update()
        {
            if (_motes == null || _motes.Length == 0) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector2 center = followTarget != null ? (Vector2)followTarget.position : (Vector2)transform.position;

            float targetMult = _isAttentive ? attentiveSpeedMultiplier : 1f;
            _speedBlend = Mathf.Lerp(_speedBlend, targetMult, 1f - Mathf.Exp(-6f * dt));

            float time = Time.time;

            for (int i = 0; i < _motes.Length; i++)
            {
                MoteState mote = _motes[i];
                if (mote.Transform == null) continue;

                // Случайное плавное блуждание (2D шум Перлина)
                float nx = Mathf.PerlinNoise(mote.NoiseSeedX, time * wanderFrequency) * 2f - 1f;
                float ny = Mathf.PerlinNoise(mote.NoiseSeedY, time * wanderFrequency) * 2f - 1f;
                Vector2 wanderAccel = new Vector2(nx, ny) * wanderStrength;

                // Мягкое удержание в кольце [minRadius .. maxRadius] вокруг Омеги
                Vector2 toMote = mote.Position - center;
                float dist = toMote.magnitude;
                Vector2 dir = dist > 0.0001f ? toMote / dist : Vector2.right;

                Vector2 boundAccel = Vector2.zero;
                if (dist > maxRadius)
                {
                    float excess = dist - maxRadius;
                    boundAccel = -dir * (excess * boundaryReturnForce);
                }
                else if (dist < minRadius)
                {
                    float deficit = minRadius - dist;
                    boundAccel = dir * (deficit * innerPushForce);
                }

                mote.Velocity += (wanderAccel + boundAccel) * dt;
                mote.Velocity *= Mathf.Exp(-damping * dt);

                float currentMaxSpeed = maxSpeed * _speedBlend;
                if (mote.Velocity.sqrMagnitude > currentMaxSpeed * currentMaxSpeed)
                {
                    mote.Velocity = mote.Velocity.normalized * currentMaxSpeed;
                }

                mote.Position += mote.Velocity * dt;
                mote.Transform.position = new Vector3(mote.Position.x, mote.Position.y, 0f);

                // Лёгкое мерцание, но частицы никогда не гаснут полностью
                if (mote.Renderer != null)
                {
                    float shimmer = Mathf.Sin(time * mote.ShimmerSpeed + mote.ShimmerPhase) * shimmerAmplitude;
                    Color c = mote.Renderer.color;
                    c.a = Mathf.Clamp(mote.BaseAlpha + shimmer, 0.25f, 1f);
                    mote.Renderer.color = c;
                }

                _motes[i] = mote;
            }
        }

        public void SetAttentive(bool attentive)
        {
            _isAttentive = attentive;
        }

        public void ClearAllImmediatelyForSkip()
        {
            StopAllCoroutines();
            _isAttentive = false;
            if (_motes != null)
            {
                for (int i = 0; i < _motes.Length; i++)
                {
                    if (_motes[i].Transform != null)
                    {
                        Destroy(_motes[i].Transform.gameObject);
                    }
                }
                _motes = Array.Empty<MoteState>();
            }
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Destroy(transform.GetChild(i).gameObject);
            }
        }

        public void PulseOutward(float impulse)
        {
            if (_motes == null) return;
            Vector2 center = followTarget != null ? (Vector2)followTarget.position : (Vector2)transform.position;

            for (int i = 0; i < _motes.Length; i++)
            {
                Vector2 dir = _motes[i].Position - center;
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : UnityEngine.Random.insideUnitCircle.normalized;
                _motes[i].Velocity += dir * impulse;
            }
        }

        /// <summary>
        /// Извлекает count частиц из роя вокруг Омеги и направляет их в targetWorldPos,
        /// плавно перекрашивая в targetColor для сборки новой сферы.
        /// </summary>
        public void ExtractAndConvergeMotes(
            int count,
            Vector3 targetWorldPos,
            Color targetColor,
            float travelDuration,
            Action<float> onProgress,
            Action onComplete)
        {
            if (_motes == null || _motes.Length == 0 || count <= 0)
            {
                onProgress?.Invoke(1f);
                onComplete?.Invoke();
                return;
            }

            int takeCount = Mathf.Min(count, _motes.Length);

            // Берём частицы, которые ближе к направлению цели, чтобы поток выглядел естественно
            List<int> indices = new List<int>(_motes.Length);
            for (int i = 0; i < _motes.Length; i++) indices.Add(i);
            Vector2 target2D = targetWorldPos;
            indices.Sort((a, b) =>
            {
                float da = Vector2.SqrMagnitude(_motes[a].Position - target2D);
                float db = Vector2.SqrMagnitude(_motes[b].Position - target2D);
                return da.CompareTo(db);
            });

            HashSet<int> takenSet = new HashSet<int>();
            List<MoteState> extracted = new List<MoteState>(takeCount);
            for (int i = 0; i < takeCount; i++)
            {
                int idx = indices[i];
                takenSet.Add(idx);
                extracted.Add(_motes[idx]);
            }

            List<MoteState> remaining = new List<MoteState>(_motes.Length - takeCount);
            for (int i = 0; i < _motes.Length; i++)
            {
                if (!takenSet.Contains(i))
                {
                    remaining.Add(_motes[i]);
                }
            }
            _motes = remaining.ToArray();

            StartCoroutine(ConvergeExtractedRoutine(extracted, target2D, targetColor, travelDuration, onProgress, onComplete));
        }

        private IEnumerator ConvergeExtractedRoutine(
            List<MoteState> extracted,
            Vector2 target2D,
            Color targetColor,
            float duration,
            Action<float> onProgress,
            Action onComplete)
        {
            int count = extracted.Count;
            Vector2[] startPositions = new Vector2[count];
            Vector2[] controlOffsets = new Vector2[count];
            float[] startScales = new float[count];
            float[] startAlphas = new float[count];
            float[] delays = new float[count];

            Vector2 originCenter = followTarget != null ? (Vector2)followTarget.position : (Vector2)transform.position;
            Vector2 mainDir = (target2D - originCenter);
            Vector2 perpDir = mainDir.sqrMagnitude > 0.0001f
                ? new Vector2(-mainDir.y, mainDir.x).normalized
                : Vector2.up;

            for (int i = 0; i < count; i++)
            {
                startPositions[i] = extracted[i].Position;
                startScales[i] = extracted[i].BaseScale;
                startAlphas[i] = extracted[i].Renderer != null ? extracted[i].Renderer.color.a : 0.85f;
                // Небольшой разброс по дуге и времени старта, чтобы частицы текли живым потоком
                float side = (i % 2 == 0 ? 1f : -1f) * UnityEngine.Random.Range(0.18f, 0.52f);
                float lift = UnityEngine.Random.Range(-0.15f, 0.2f);
                controlOffsets[i] = perpDir * side + mainDir.normalized * lift;
                delays[i] = UnityEngine.Random.Range(0f, 0.22f);
            }

            float totalDuration = Mathf.Max(0.2f, duration);
            float elapsed = 0f;

            while (elapsed < totalDuration)
            {
                elapsed += Time.deltaTime;
                float globalT = Mathf.Clamp01(elapsed / totalDuration);

                for (int i = 0; i < count; i++)
                {
                    MoteState mote = extracted[i];
                    if (mote.Transform == null) continue;

                    float localSpan = Mathf.Max(0.1f, 1f - delays[i]);
                    float localT = Mathf.Clamp01((globalT - delays[i]) / localSpan);
                    // Плавный старт и ускорение к центру сборки
                    float eased = localT * localT * (3f - 2f * localT);
                    float pull = Mathf.Pow(eased, 1.25f);

                    Vector2 p0 = startPositions[i];
                    Vector2 p1 = Vector2.Lerp(p0, target2D, 0.45f) + controlOffsets[i];
                    Vector2 p2 = target2D;

                    // Квадратичная кривая Безье к точке сборки
                    float u = 1f - pull;
                    Vector2 pos = u * u * p0 + 2f * u * pull * p1 + pull * pull * p2;
                    mote.Transform.position = new Vector3(pos.x, pos.y, 0f);

                    // При подлёте в центр чуть сжимаются и вливаются в новую сферу
                    float scaleMult = pull < 0.78f ? Mathf.Lerp(1f, 1.2f, pull / 0.78f) : Mathf.Lerp(1.2f, 0.15f, (pull - 0.78f) / 0.22f);
                    float s = startScales[i] * scaleMult;
                    mote.Transform.localScale = new Vector3(s, s, 1f);

                    if (mote.Renderer != null)
                    {
                        Color col = Color.Lerp(Color.white, targetColor, Mathf.Clamp01(localT * 1.4f));
                        float alphaFade = pull < 0.82f ? Mathf.Lerp(startAlphas[i], 1f, pull) : Mathf.Lerp(1f, 0f, (pull - 0.82f) / 0.18f);
                        col.a = alphaFade;
                        mote.Renderer.color = col;
                    }
                }

                onProgress?.Invoke(globalT);
                yield return null;
            }

            for (int i = 0; i < count; i++)
            {
                if (extracted[i].Transform != null)
                {
                    Destroy(extracted[i].Transform.gameObject);
                }
            }

            onProgress?.Invoke(1f);
            onComplete?.Invoke();
        }

        /// <summary>
        /// Собирает все оставшиеся вокруг Омеги частицы обратно в его центр (отслеживая его движение).
        /// </summary>
        public void GatherAllIntoFollowTarget(float duration, Action onComplete)
        {
            if (_motes == null || _motes.Length == 0)
            {
                onComplete?.Invoke();
                return;
            }

            List<MoteState> gathered = new List<MoteState>(_motes);
            _motes = Array.Empty<MoteState>();
            StartCoroutine(GatherIntoMovingTargetRoutine(gathered, duration, onComplete));
        }

        private IEnumerator GatherIntoMovingTargetRoutine(List<MoteState> gathered, float duration, Action onComplete)
        {
            int count = gathered.Count;
            Vector2[] startPositions = new Vector2[count];
            Vector2[] swirlOffsets = new Vector2[count];
            float[] startScales = new float[count];
            float[] startAlphas = new float[count];

            for (int i = 0; i < count; i++)
            {
                startPositions[i] = gathered[i].Position;
                startScales[i] = gathered[i].BaseScale;
                startAlphas[i] = gathered[i].Renderer != null ? gathered[i].Renderer.color.a : 0.85f;
                Vector2 radial = startPositions[i] - (followTarget != null ? (Vector2)followTarget.position : Vector2.zero);
                Vector2 perp = radial.sqrMagnitude > 0.0001f ? new Vector2(-radial.y, radial.x).normalized : Vector2.up;
                swirlOffsets[i] = perp * UnityEngine.Random.Range(0.12f, 0.28f) * (i % 2 == 0 ? 1f : -1f);
            }

            float totalDuration = Mathf.Max(0.15f, duration);
            float elapsed = 0f;

            while (elapsed < totalDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / totalDuration);
                float eased = t * t * (3f - 2f * t);
                Vector2 liveTarget = followTarget != null ? (Vector2)followTarget.position : (Vector2)transform.position;

                for (int i = 0; i < count; i++)
                {
                    MoteState mote = gathered[i];
                    if (mote.Transform == null) continue;

                    Vector2 p0 = startPositions[i];
                    Vector2 p1 = Vector2.Lerp(p0, liveTarget, 0.45f) + swirlOffsets[i];
                    float u = 1f - eased;
                    Vector2 pos = u * u * p0 + 2f * u * eased * p1 + eased * eased * liveTarget;
                    mote.Transform.position = new Vector3(pos.x, pos.y, 0f);

                    float scaleMult = eased < 0.7f ? Mathf.Lerp(1f, 1.15f, eased / 0.7f) : Mathf.Lerp(1.15f, 0.1f, (eased - 0.7f) / 0.3f);
                    float s = startScales[i] * scaleMult;
                    mote.Transform.localScale = new Vector3(s, s, 1f);

                    if (mote.Renderer != null)
                    {
                        Color col = mote.Renderer.color;
                        col.a = eased < 0.75f ? startAlphas[i] : Mathf.Lerp(startAlphas[i], 0f, (eased - 0.75f) / 0.25f);
                        mote.Renderer.color = col;
                    }
                }

                yield return null;
            }

            for (int i = 0; i < count; i++)
            {
                if (gathered[i].Transform != null)
                {
                    Destroy(gathered[i].Transform.gameObject);
                }
            }

            onComplete?.Invoke();
        }

        private void CreateMotes()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Destroy(transform.GetChild(i).gameObject);
            }

            Vector2 center = followTarget != null ? (Vector2)followTarget.position : (Vector2)transform.position;
            int count = Mathf.Max(1, particleCount);
            _motes = new MoteState[count];

            for (int i = 0; i < count; i++)
            {
                GameObject moteObj = new GameObject("ArcheMote_" + i);
                moteObj.transform.SetParent(transform, true);

                float angle = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
                float radius = UnityEngine.Random.Range(minRadius, maxRadius);
                Vector2 pos = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                moteObj.transform.position = new Vector3(pos.x, pos.y, 0f);

                float scale = UnityEngine.Random.Range(minScale, maxScale);
                moteObj.transform.localScale = new Vector3(scale, scale, 1f);

                SpriteRenderer sr = moteObj.AddComponent<SpriteRenderer>();
                sr.sprite = moteSprite;
                if (moteMaterial != null) sr.sharedMaterial = moteMaterial;
                sr.sortingOrder = sortingOrder;

                float baseAlpha = UnityEngine.Random.Range(minAlpha, maxAlpha);
                sr.color = new Color(1f, 1f, 1f, baseAlpha);

                _motes[i] = new MoteState
                {
                    Transform = moteObj.transform,
                    Renderer = sr,
                    Position = pos,
                    Velocity = UnityEngine.Random.insideUnitCircle * (maxSpeed * 0.4f),
                    BaseScale = scale,
                    BaseAlpha = baseAlpha,
                    NoiseSeedX = UnityEngine.Random.Range(0f, 1000f),
                    NoiseSeedY = UnityEngine.Random.Range(0f, 1000f),
                    ShimmerPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    ShimmerSpeed = UnityEngine.Random.Range(1.1f, 2.3f)
                };
            }
        }
    }
}
