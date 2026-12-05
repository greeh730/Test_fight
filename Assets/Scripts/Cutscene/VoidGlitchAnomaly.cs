using UnityEngine;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет чёрно-красным «лагающим» пятном угрозы и окружающим его хаотичным шумом:
    /// квантованные рывки формы/масштаба и телепортирующиеся помехи вокруг комка.
    /// </summary>
    [DisallowMultipleComponent]
    public class VoidGlitchAnomaly : MonoBehaviour
    {
        private struct NoiseShard
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 BaseOffset;
            public float NextSnapTime;
        }

        [Header("--- References ---")]
        [SerializeField] private Sprite shardSprite;
        [SerializeField] private Material shardMaterial;
        [SerializeField] private AudioSource glitchAudioSource;
        [SerializeField] private AudioClip glitchLoopClip;

        [Header("--- Entity Lag & Aggression ---")]
        [SerializeField] private float lagTickRate = 11f;
        [SerializeField] private Vector3 baseScale = new Vector3(1.38f, 1.38f, 1f);
        [SerializeField] private float scaleJitterAmount = 0.08f;
        [SerializeField] private float positionJitterAmount = 0.025f;

        [Header("--- Surrounding Noise Shards ---")]
        [SerializeField] private int shardCount = 26;
        [SerializeField] private float innerShardRadius = 0.38f;
        [SerializeField] private float outerShardRadius = 0.92f;
        [SerializeField] private Color darkShardColor = new Color(0.18f, 0.15f, 0.17f, 0.88f);
        [SerializeField] private Color crimsonShardColor = new Color(0.92f, 0.08f, 0.14f, 0.95f);
        [SerializeField] private float crimsonChance = 0.38f;
        [SerializeField] private int shardSortingOrder = 11;

        private Vector3 _anchorPosition;
        private float _nextLagTickTime;
        private NoiseShard[] _shards;
        private bool _shardsCreated;
        private float _eruptionScaleBonus;
        private float _eruptionTimer;
        private float _eruptionDuration;

        private void Awake()
        {
            _anchorPosition = transform.position;
            EnsureShardsCreated();
        }

        private void OnEnable()
        {
            _anchorPosition = transform.position;
            _nextLagTickTime = Time.time;
            if (glitchAudioSource != null && glitchLoopClip != null && !glitchAudioSource.isPlaying)
            {
                glitchAudioSource.clip = glitchLoopClip;
                glitchAudioSource.loop = true;
                glitchAudioSource.Play();
            }
        }

        private void OnDisable()
        {
            if (glitchAudioSource != null && glitchAudioSource.isPlaying)
            {
                glitchAudioSource.Stop();
            }
        }

        private void Update()
        {
            float now = Time.time;

            float eruptionScale = 1f;
            if (_eruptionTimer > 0f && _eruptionDuration > 0f)
            {
                _eruptionTimer = Mathf.Max(0f, _eruptionTimer - Time.deltaTime);
                float t = _eruptionTimer / _eruptionDuration;
                eruptionScale = 1f + _eruptionScaleBonus * (t * t);
            }

            // Дискретные «лагающие» рывки комка
            if (now >= _nextLagTickTime)
            {
                float interval = lagTickRate > 0.5f ? 1f / lagTickRate : 0.1f;
                _nextLagTickTime = now + interval * UnityEngine.Random.Range(0.75f, 1.35f);

                float sx = baseScale.x * eruptionScale * (1f + UnityEngine.Random.Range(-scaleJitterAmount, scaleJitterAmount));
                float sy = baseScale.y * eruptionScale * (1f + UnityEngine.Random.Range(-scaleJitterAmount, scaleJitterAmount));
                transform.localScale = new Vector3(sx, sy, 1f);

                Vector2 jitter = UnityEngine.Random.insideUnitCircle * positionJitterAmount;
                transform.position = _anchorPosition + new Vector3(jitter.x, jitter.y, 0f);
            }

            UpdateNoiseShards(now);
        }

        public void TriggerExplosionEruption(float overshootBonus = 0.45f, float duration = 0.35f)
        {
            EnsureShardsCreated();
            _eruptionScaleBonus = Mathf.Max(0f, overshootBonus);
            _eruptionDuration = Mathf.Max(0.05f, duration);
            _eruptionTimer = _eruptionDuration;

            transform.localScale = baseScale * (1f + _eruptionScaleBonus);
            _nextLagTickTime = Time.time + 0.04f;

            if (_shards != null)
            {
                for (int i = 0; i < _shards.Length; i++)
                {
                    RandomizeShard(ref _shards[i], Time.time);
                    if (_shards[i].Transform != null)
                    {
                        _shards[i].Transform.localPosition *= 1.35f;
                    }
                }
            }
        }

        public void SetAnchorPosition(Vector3 worldPos)
        {
            _anchorPosition = worldPos;
            transform.position = worldPos;
        }

        private void EnsureShardsCreated()
        {
            if (_shardsCreated) return;
            _shardsCreated = true;

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (transform.GetChild(i).name.StartsWith("GlitchShard_"))
                {
                    Destroy(transform.GetChild(i).gameObject);
                }
            }

            int count = Mathf.Max(0, shardCount);
            _shards = new NoiseShard[count];

            for (int i = 0; i < count; i++)
            {
                GameObject shardObj = new GameObject("GlitchShard_" + i);
                shardObj.transform.SetParent(transform, false);

                SpriteRenderer sr = shardObj.AddComponent<SpriteRenderer>();
                sr.sprite = shardSprite;
                if (shardMaterial != null) sr.sharedMaterial = shardMaterial;
                sr.sortingOrder = shardSortingOrder;

                _shards[i] = new NoiseShard
                {
                    Transform = shardObj.transform,
                    Renderer = sr,
                    NextSnapTime = Time.time + UnityEngine.Random.Range(0f, 0.15f)
                };

                RandomizeShard(ref _shards[i], Time.time);
            }
        }

        private void UpdateNoiseShards(float now)
        {
            if (_shards == null) return;

            for (int i = 0; i < _shards.Length; i++)
            {
                if (now >= _shards[i].NextSnapTime)
                {
                    RandomizeShard(ref _shards[i], now);
                }
            }
        }

        private void RandomizeShard(ref NoiseShard shard, float now)
        {
            if (shard.Transform == null) return;

            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float radius = UnityEngine.Random.Range(innerShardRadius, outerShardRadius);
            Vector2 localPos = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            shard.Transform.localPosition = new Vector3(localPos.x, localPos.y, 0f);

            // Чередуем тонкие горизонтальные глитч-полоски и мелкие квадратные фрагменты
            bool isLine = UnityEngine.Random.value < 0.65f;
            float w = isLine ? UnityEngine.Random.Range(0.05f, 0.22f) : UnityEngine.Random.Range(0.02f, 0.055f);
            float h = isLine ? UnityEngine.Random.Range(0.008f, 0.024f) : w;
            shard.Transform.localScale = new Vector3(w, h, 1f);

            if (shard.Renderer != null)
            {
                bool isRed = UnityEngine.Random.value < crimsonChance;
                Color c = isRed ? crimsonShardColor : darkShardColor;
                // Иногда коротко вспыхивает или на мгновение пропадает
                c.a *= UnityEngine.Random.value < 0.18f ? 0.1f : UnityEngine.Random.Range(0.55f, 1.0f);
                shard.Renderer.color = c;
            }

            shard.NextSnapTime = now + UnityEngine.Random.Range(0.04f, 0.16f);
        }
    }
}
