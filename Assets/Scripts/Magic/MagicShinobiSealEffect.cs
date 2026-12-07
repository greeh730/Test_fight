// Assets/Scripts/Magic/MagicShinobiSealEffect.cs
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Magic
{
    /// <summary>
    /// Уникальный стиль для "Кунай-рывка": острая 4-лепестковая печать сюрикена шиноби (без тёмной дыры),
    /// диагональные X-росчерки клинков и стальные искры.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicShinobiSealEffect : MonoBehaviour
    {
        private sealed class RazorSpark
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float elapsed;
            public float lifetime;
            public float startScale;
            public Color color;
        }

        private static Sprite _bladeSealSprite;
        private static Sprite _cornerMarkSprite;
        private static Sprite _sparkStreakSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");

        private Transform _sealTr;
        private SpriteRenderer _sealSr;
        private Transform _cornersTr;
        private SpriteRenderer _cornersSr;
        private MaterialPropertyBlock _mpb;

        private readonly List<RazorSpark> _sparks = new List<RazorSpark>(12);

        private Component _light2D;
        private PropertyInfo _lightIntensityProp;
        private PropertyInfo _lightColorProp;

        private bool _isBurst;
        private float _burstDuration;
        private float _elapsed;
        private float _baseScale = 0.90f;
        private int _sortingOrder = 110;
        private bool _isEnemy = true;
        private bool _expiring;
        private float _pulse01 = 0.5f;
        private float _sparkTimer;
        private bool _isVisible = true;
        private float _baseLightIntensity = 0.78f;

        private static readonly Color EnemyPrimary = new Color(1.00f, 0.86f, 0.25f, 1f);
        private static readonly Color EnemyAccent = new Color(0.28f, 0.96f, 0.88f, 1f);
        private static readonly Color WallPrimary = new Color(0.28f, 0.96f, 0.86f, 1f);
        private static readonly Color WallAccent = new Color(0.92f, 0.98f, 1.00f, 1f);
        private static readonly Color ExpiringPrimary = new Color(1.00f, 0.48f, 0.16f, 1f);
        private static readonly Color ExpiringAccent = new Color(1.00f, 0.85f, 0.30f, 1f);

        public static MagicShinobiSealEffect CreatePersistent(
            Vector3 pos,
            Transform parent,
            float scale = 0.90f,
            int sortingOrder = 110)
        {
            var go = new GameObject("MagicShinobiSeal");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicShinobiSealEffect>();
            eff.InitPersistent(scale, sortingOrder);
            return eff;
        }

        public static MagicShinobiSealEffect SpawnBladeCrossBurst(
            Vector3 pos,
            Color primary,
            Color accent,
            float scale = 1.4f,
            int sortingOrder = 132)
        {
            var go = new GameObject("MagicShinobiBladeCrossBurst");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicShinobiSealEffect>();
            eff.InitBurst(primary, accent, scale, sortingOrder);
            return eff;
        }

        private void InitPersistent(float scale, int sortingOrder)
        {
            EnsureSprites();
            _isBurst = false;
            _baseScale = Mathf.Max(0.35f, scale);
            _sortingOrder = sortingOrder;

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.25f);
            _mpb.SetFloat(CoreWhitenessId, 0.30f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            var cornersObj = new GameObject("CornerBrackets");
            cornersObj.transform.SetParent(transform, false);
            cornersObj.transform.localScale = Vector3.one * (_baseScale * 1.15f);
            _cornersTr = cornersObj.transform;
            _cornersSr = cornersObj.AddComponent<SpriteRenderer>();
            _cornersSr.sprite = _cornerMarkSprite;
            _cornersSr.sharedMaterial = glowMat;
            _cornersSr.sortingOrder = _sortingOrder;
            _cornersSr.color = EnemyAccent;
            _cornersSr.SetPropertyBlock(_mpb);

            var sealObj = new GameObject("BladeSeal");
            sealObj.transform.SetParent(transform, false);
            sealObj.transform.localScale = Vector3.one * _baseScale;
            _sealTr = sealObj.transform;
            _sealSr = sealObj.AddComponent<SpriteRenderer>();
            _sealSr.sprite = _bladeSealSprite;
            _sealSr.sharedMaterial = glowMat;
            _sealSr.sortingOrder = _sortingOrder + 1;
            _sealSr.color = EnemyPrimary;
            _sealSr.SetPropertyBlock(_mpb);

            _light2D = MagicFeedbackVfx.AttachPointLight2D(
                gameObject,
                EnemyPrimary,
                2.6f * _baseScale,
                _baseLightIntensity,
                out _lightIntensityProp,
                out _lightColorProp);
        }

        private void InitBurst(Color primary, Color accent, float scale, int sortingOrder)
        {
            EnsureSprites();
            _isBurst = true;
            _burstDuration = 0.38f;
            _baseScale = Mathf.Max(0.4f, scale);
            _sortingOrder = sortingOrder;

            // Чёткий перекрещенный X-росчерк (+38° и -38°)
            float sLen = 1.65f * _baseScale;
            MagicFeedbackVfx.SpawnSlashStreak(transform.position, 38f, primary, sLen, 0.15f, 0.16f, sortingOrder);
            MagicFeedbackVfx.SpawnSlashStreak(transform.position, -38f, accent, sLen * 0.92f, 0.14f, 0.16f, sortingOrder);

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.4f);
            _mpb.SetFloat(CoreWhitenessId, 0.32f);
            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            for (int i = 0; i < 10; i++)
            {
                float angDeg = (i / 10f) * 360f + Random.Range(-15f, 15f);
                float angRad = angDeg * Mathf.Deg2Rad;
                float spd = Random.Range(3.2f, 6.8f) * _baseScale * 0.8f;
                Color c = (i % 3 == 0) ? accent : primary;
                float sc = Random.Range(0.42f, 0.72f) * _baseScale * 0.7f;

                var spObj = new GameObject($"RazorSpark_{i}");
                spObj.transform.SetParent(transform, false);
                spObj.transform.localRotation = Quaternion.Euler(0f, 0f, angDeg);
                spObj.transform.localScale = new Vector3(sc, sc * 0.75f, 1f);

                var sr = spObj.AddComponent<SpriteRenderer>();
                sr.sprite = _sparkStreakSprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = sortingOrder + 1;
                sr.color = c;
                sr.SetPropertyBlock(_mpb);

                _sparks.Add(new RazorSpark
                {
                    obj = spObj,
                    sr = sr,
                    velocity = new Vector2(Mathf.Cos(angRad), Mathf.Sin(angRad)) * spd,
                    elapsed = 0f,
                    lifetime = _burstDuration * Random.Range(0.65f, 1.0f),
                    startScale = sc,
                    color = c
                });
            }
        }

        public void SetState(bool isEnemy, bool expiring, float pulse01)
        {
            _isEnemy = isEnemy;
            _expiring = expiring;
            _pulse01 = Mathf.Clamp01(pulse01);
        }

        private void SetVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_sealSr != null) _sealSr.enabled = visible;
            if (_cornersSr != null) _cornersSr.enabled = visible;
            for (int i = 0; i < _sparks.Count; i++)
            {
                if (_sparks[i].sr != null) _sparks[i].sr.enabled = visible;
            }
            if (_light2D != null && _lightIntensityProp != null && !visible)
            {
                try { _lightIntensityProp.SetValue(_light2D, 0f, null); } catch { }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _elapsed += dt;

            if (_isBurst)
            {
                UpdateSparks(dt);
                if (_elapsed >= _burstDuration && _sparks.Count == 0) Destroy(gameObject);
                return;
            }

            if (EtherealSpell.IsPlayerEthereal)
            {
                SetVisible(false);
                return;
            }
            SetVisible(true);

            Color primary = _expiring ? ExpiringPrimary : (_isEnemy ? EnemyPrimary : WallPrimary);
            Color accent = _expiring ? ExpiringAccent : (_isEnemy ? EnemyAccent : WallAccent);

            float rotSpeed = _expiring ? 220f : (_isEnemy ? 115f : 72f);
            float scaleMod = Mathf.Lerp(0.92f, 1.16f, _pulse01);

            if (_sealTr != null)
            {
                _sealTr.Rotate(0f, 0f, rotSpeed * dt);
                _sealTr.localScale = Vector3.one * (_baseScale * scaleMod);
                if (_sealSr != null) _sealSr.color = primary;
            }

            if (_cornersTr != null)
            {
                float cScale = _baseScale * Mathf.Lerp(1.24f, 1.04f, _pulse01);
                _cornersTr.localScale = Vector3.one * cScale;
                if (_cornersSr != null)
                {
                    Color cc = accent;
                    cc.a = Mathf.Lerp(0.65f, 0.98f, _pulse01);
                    _cornersSr.color = cc;
                }
            }

            _sparkTimer -= dt;
            if (_sparkTimer <= 0f)
            {
                _sparkTimer = _expiring ? 0.14f : 0.28f;
                SpawnPersistentSpark(Random.value > 0.4f ? primary : accent);
            }
            UpdateSparks(dt);

            if (_light2D != null)
            {
                if (_lightColorProp != null)
                {
                    try { _lightColorProp.SetValue(_light2D, primary, null); } catch { }
                }
                if (_lightIntensityProp != null)
                {
                    float lVal = _baseLightIntensity * Mathf.Lerp(0.8f, 1.25f, _pulse01);
                    try { _lightIntensityProp.SetValue(_light2D, lVal, null); } catch { }
                }
            }
        }

        private void SpawnPersistentSpark(Color c)
        {
            if (_sparks.Count >= 8) return;
            EnsureSprites();

            float angDeg = Random.Range(0f, 360f);
            float angRad = angDeg * Mathf.Deg2Rad;
            float sc = Random.Range(0.24f, 0.40f) * _baseScale;

            var spObj = new GameObject("ShinobiSpark");
            spObj.transform.SetParent(transform, false);
            spObj.transform.localPosition = new Vector3(Mathf.Cos(angRad), Mathf.Sin(angRad), 0f) * (0.38f * _baseScale);
            spObj.transform.localRotation = Quaternion.Euler(0f, 0f, angDeg);
            spObj.transform.localScale = new Vector3(sc, sc * 0.7f, 1f);

            var sr = spObj.AddComponent<SpriteRenderer>();
            sr.sprite = _sparkStreakSprite;
            sr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            sr.sortingOrder = _sortingOrder + 2;
            sr.color = c;
            if (_mpb != null) sr.SetPropertyBlock(_mpb);

            _sparks.Add(new RazorSpark
            {
                obj = spObj,
                sr = sr,
                velocity = new Vector2(Mathf.Cos(angRad), Mathf.Sin(angRad)) * Random.Range(1.4f, 2.8f),
                elapsed = 0f,
                lifetime = Random.Range(0.18f, 0.30f),
                startScale = sc,
                color = c
            });
        }

        private void UpdateSparks(float dt)
        {
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                RazorSpark s = _sparks[i];
                s.elapsed += dt;
                if (s.elapsed >= s.lifetime)
                {
                    if (s.obj != null) Destroy(s.obj);
                    _sparks.RemoveAt(i);
                    continue;
                }

                float k = Mathf.Clamp01(s.elapsed / s.lifetime);
                s.velocity *= Mathf.Clamp01(1f - 3.8f * dt);
                s.obj.transform.localPosition += (Vector3)(s.velocity * dt);
                s.obj.transform.localScale = new Vector3(s.startScale * (1f - 0.35f * k), s.startScale * 0.7f * (1f - k), 1f);

                if (s.sr != null)
                {
                    Color c = s.color;
                    c.a = 1f - k * k;
                    s.sr.color = c;
                }
            }
        }

        private static void EnsureSprites()
        {
            if (_bladeSealSprite == null) _bladeSealSprite = CreateShurikenBladeSprite(48);
            if (_cornerMarkSprite == null) _cornerMarkSprite = CreateCornerBracketsSprite(48);
            if (_sparkStreakSprite == null) _sparkStreakSprite = CreateRazorSparkSprite();
        }

        private static Sprite CreateShurikenBladeSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float outer = size * 0.42f;
            float inner = size * 0.14f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - half);
                    float dy = Mathf.Abs(y - half);

                    // 4-лепестковый полый сюрикен (четыре острые вершины + полая середина)
                    float starDist = (dx + dy * 0.35f <= outer && dy <= dx * 0.42f + 1.5f)
                        ? 1f
                        : ((dy + dx * 0.35f <= outer && dx <= dy * 0.42f + 1.5f) ? 1f : 0f);

                    float radial = Mathf.Sqrt(dx * dx + dy * dy);
                    bool hollowMid = radial < inner;
                    bool onContour = starDist > 0.5f && (radial >= outer * 0.52f || Mathf.Abs(dx - dy * 0.42f) <= 1.4f || Mathf.Abs(dy - dx * 0.42f) <= 1.4f);

                    float a = (!hollowMid && onContour) ? 1f : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 40f);
        }

        private static Sprite CreateCornerBracketsSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            int min = 4;
            int max = size - 5;
            int arm = 8;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool xBar = (x >= min && x <= min + 1) || (x >= max - 1 && x <= max);
                    bool yBar = (y >= min && y <= min + 1) || (y >= max - 1 && y <= max);
                    bool xArm = (x >= min && x <= min + arm) || (x >= max - arm && x <= max);
                    bool yArm = (y >= min && y <= min + arm) || (y >= max - arm && y <= max);

                    float a = ((xBar && yArm) || (yBar && xArm)) ? 1f : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 40f);
        }

        private static Sprite CreateRazorSparkSprite()
        {
            const int w = 16;
            const int h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float cy = (h - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    float env = Mathf.Sin(u * Mathf.PI);
                    float dy = Mathf.Abs(y - cy);
                    float a = dy <= env * 1.4f ? Mathf.Clamp01(env * 1.25f) : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
