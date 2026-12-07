// Assets/Scripts/Magic/MagicMirrorShatterEffect.cs
using System.Collections.Generic;
using UnityEngine;

namespace Magic
{
    /// <summary>
    /// Уникальный стиль для "Обмена местами": раскол хроно-зеркала — вертикальная вспышка-трещина
    /// пространства и разлёт кристальных осколков.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicMirrorShatterEffect : MonoBehaviour
    {
        private sealed class CrystalShard
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float spinDeg;
            public float elapsed;
            public float lifetime;
            public float startScaleX;
            public float startScaleY;
            public Color color;
        }

        private static Sprite _slitSprite;
        private static Sprite _shardSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");

        private SpriteRenderer _slitSr;
        private MaterialPropertyBlock _mpb;
        private readonly List<CrystalShard> _shards = new List<CrystalShard>(12);

        private Color _primaryColor;
        private Color _accentColor;
        private float _scale;
        private float _duration;
        private float _elapsed;

        public static MagicMirrorShatterEffect SpawnShatter(
            Vector3 pos,
            Color primary,
            Color accent,
            float scale = 1.35f,
            float duration = 0.48f,
            int sortingOrder = 130)
        {
            var go = new GameObject("MagicMirrorShatter");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicMirrorShatterEffect>();
            eff.Init(primary, accent, scale, duration, sortingOrder);
            return eff;
        }

        private void Init(Color primary, Color accent, float scale, float duration, int sortingOrder)
        {
            EnsureSprites();
            _primaryColor = primary;
            _accentColor = accent;
            _scale = Mathf.Max(0.4f, scale);
            _duration = Mathf.Max(0.18f, duration);

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.4f);
            _mpb.SetFloat(CoreWhitenessId, 0.35f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            // Вертикальная вспышка-трещина зеркала
            var slitObj = new GameObject("MirrorSlit");
            slitObj.transform.SetParent(transform, false);
            slitObj.transform.localScale = new Vector3(0.45f * _scale, 1.35f * _scale, 1f);
            _slitSr = slitObj.AddComponent<SpriteRenderer>();
            _slitSr.sprite = _slitSprite;
            _slitSr.sharedMaterial = glowMat;
            _slitSr.sortingOrder = sortingOrder + 1;
            _slitSr.color = Color.Lerp(primary, Color.white, 0.4f);
            _slitSr.SetPropertyBlock(_mpb);

            // 12 вращающихся гранёных кристальных осколков
            const int shardCount = 12;
            for (int i = 0; i < shardCount; i++)
            {
                float ang = ((i / (float)shardCount) * 360f + Random.Range(-12f, 12f)) * Mathf.Deg2Rad;
                float spd = Random.Range(2.4f, 5.8f) * _scale;
                bool useAccent = (i % 2 == 1);
                Color col = useAccent ? _accentColor : _primaryColor;
                float sx = Random.Range(0.28f, 0.56f) * _scale;
                float sy = Random.Range(0.40f, 0.72f) * _scale;

                var shardObj = new GameObject($"Shard_{i}");
                shardObj.transform.SetParent(transform, false);
                shardObj.transform.localPosition = new Vector3(Random.Range(-0.14f, 0.14f), Random.Range(-0.45f, 0.45f), 0f);
                shardObj.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                shardObj.transform.localScale = new Vector3(sx, sy, 1f);

                var sr = shardObj.AddComponent<SpriteRenderer>();
                sr.sprite = _shardSprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = sortingOrder + (i % 2);
                sr.color = col;
                sr.SetPropertyBlock(_mpb);

                _shards.Add(new CrystalShard
                {
                    obj = shardObj,
                    sr = sr,
                    velocity = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd,
                    spinDeg = Random.Range(-420f, 420f),
                    elapsed = 0f,
                    lifetime = _duration * Random.Range(0.72f, 1.0f),
                    startScaleX = sx,
                    startScaleY = sy,
                    color = col
                });
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _elapsed += dt;

            // Краткая вертикальная трещина (0.14с), затем исчезает
            if (_slitSr != null)
            {
                const float slitLife = 0.15f;
                if (_elapsed < slitLife)
                {
                    float u = _elapsed / slitLife;
                    float w = Mathf.Lerp(0.75f, 0.08f, u) * _scale;
                    float h = Mathf.Lerp(1.1f, 1.7f, u) * _scale;
                    _slitSr.transform.localScale = new Vector3(w, h, 1f);
                    Color c = Color.Lerp(_primaryColor, Color.white, 0.45f);
                    c.a = 1f - u;
                    _slitSr.color = c;
                }
                else
                {
                    _slitSr.enabled = false;
                }
            }

            for (int i = _shards.Count - 1; i >= 0; i--)
            {
                CrystalShard s = _shards[i];
                s.elapsed += dt;
                if (s.elapsed >= s.lifetime)
                {
                    if (s.obj != null) Destroy(s.obj);
                    _shards.RemoveAt(i);
                    continue;
                }

                float k = Mathf.Clamp01(s.elapsed / s.lifetime);
                s.velocity *= Mathf.Clamp01(1f - 3.2f * dt);
                s.obj.transform.localPosition += (Vector3)(s.velocity * dt);
                s.obj.transform.Rotate(0f, 0f, s.spinDeg * dt);
                float shrink = 1f - 0.55f * k;
                s.obj.transform.localScale = new Vector3(s.startScaleX * shrink, s.startScaleY * shrink, 1f);

                if (s.sr != null)
                {
                    Color c = s.color;
                    c.a = Mathf.Clamp01(1f - k * k);
                    s.sr.color = c;
                }
            }

            if (_elapsed >= _duration && _shards.Count == 0)
            {
                Destroy(gameObject);
            }
        }

        private static void EnsureSprites()
        {
            if (_slitSprite == null) _slitSprite = CreateSpatialSlitSprite();
            if (_shardSprite == null) _shardSprite = CreateCrystalShardSprite();
        }

        private static Sprite CreateSpatialSlitSprite()
        {
            const int w = 16;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float ny = Mathf.Abs(y - cy) / cy;
                float halfWidth = (1f - ny) * (w * 0.42f);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x - cx);
                    float a = (dx <= halfWidth) ? Mathf.Clamp01(1f - dx / Mathf.Max(0.5f, halfWidth)) : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 36f);
        }

        private static Sprite CreateCrystalShardSprite()
        {
            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - half) * 1.35f;
                    float dy = Mathf.Abs(y - half);
                    float d = dx + dy;
                    float a = 0f;
                    if (d <= half * 0.92f)
                    {
                        bool rim = d >= half * 0.58f;
                        a = rim ? 1f : 0.72f;
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 24f);
        }
    }
}
