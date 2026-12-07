// Assets/Scripts/Magic/MagicRuneSealEffect.cs
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Magic
{
    /// <summary>
    /// Уникальный стиль для "Связи душ": полые астральные рунические печати без тёмной дыры в центре.
    /// Противовращающееся внешнее кольцо с рунами, восьмиконечная геометрическая сигила,
    /// орбитирующие 4-конечные звёздные искры и лёгкий URP Light2D. Полная поддержка Time.unscaledDeltaTime.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicRuneSealEffect : MonoBehaviour
    {
        private sealed class OrbitStar
        {
            public Transform tr;
            public SpriteRenderer sr;
            public float angleRad;
            public float angularSpeed;
            public float radius;
            public float baseScale;
        }

        private sealed class BurstStar
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float spinSpeed;
            public float elapsed;
            public float lifetime;
            public float startScale;
            public Color color;
        }

        private static Sprite _outerRuneSprite;
        private static Sprite _innerSigilSprite;
        private static Sprite _starSparkSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");

        private Transform _outerTr;
        private SpriteRenderer _outerSr;
        private Transform _innerTr;
        private SpriteRenderer _innerSr;
        private MaterialPropertyBlock _mpb;

        private readonly List<OrbitStar> _orbitStars = new List<OrbitStar>(3);
        private readonly List<BurstStar> _burstStars = new List<BurstStar>(12);

        private Component _light2D;
        private PropertyInfo _lightIntensityProp;
        private PropertyInfo _lightColorProp;

        private bool _isBurst;
        private float _burstDuration;
        private float _elapsed;
        private float _baseScale = 1.0f;
        private float _intensityScale = 1f;
        private bool _useUnscaledTime;
        private bool _showInEthereal;
        private bool _isVisible = true;
        private int _sortingOrder = 116;

        private Color _primaryColor = new Color(0.95f, 0.24f, 0.82f, 1f);
        private Color _accentColor = new Color(1.00f, 0.86f, 0.42f, 1f);
        private float _emission = 2.2f;
        private float _baseLightIntensity = 0.85f;

        public static MagicRuneSealEffect CreatePersistent(
            Vector3 pos,
            Transform parent,
            Color primary,
            Color accent,
            float scale = 1.0f,
            int sortingOrder = 116,
            bool useUnscaledTime = false,
            float lightIntensityMult = 0.55f,
            bool showInEthereal = false)
        {
            var go = new GameObject("MagicRuneSeal");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicRuneSealEffect>();
            eff.InitPersistent(primary, accent, scale, sortingOrder, useUnscaledTime, lightIntensityMult, showInEthereal);
            return eff;
        }

        public static MagicRuneSealEffect SpawnBurst(
            Vector3 pos,
            Color primary,
            Color accent,
            float scale = 1.6f,
            float duration = 0.40f,
            int sortingOrder = 140,
            bool useUnscaledTime = false)
        {
            var go = new GameObject("MagicRuneSealBurst");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicRuneSealEffect>();
            eff.InitBurst(primary, accent, scale, duration, sortingOrder, useUnscaledTime);
            return eff;
        }

        private void InitPersistent(
            Color primary,
            Color accent,
            float scale,
            int sortingOrder,
            bool useUnscaledTime,
            float lightIntensityMult,
            bool showInEthereal)
        {
            EnsureSprites();
            _isBurst = false;
            _primaryColor = primary;
            _accentColor = accent;
            _baseScale = Mathf.Max(0.35f, scale);
            _sortingOrder = sortingOrder;
            _useUnscaledTime = useUnscaledTime;
            _showInEthereal = showInEthereal;
            _baseLightIntensity = 0.95f * Mathf.Max(0f, lightIntensityMult);

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, _emission);
            _mpb.SetFloat(CoreWhitenessId, 0.28f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            var outerObj = new GameObject("OuterRuneRing");
            outerObj.transform.SetParent(transform, false);
            outerObj.transform.localScale = Vector3.one * _baseScale;
            _outerTr = outerObj.transform;
            _outerSr = outerObj.AddComponent<SpriteRenderer>();
            _outerSr.sprite = _outerRuneSprite;
            _outerSr.sharedMaterial = glowMat;
            _outerSr.sortingOrder = _sortingOrder;
            _outerSr.color = _primaryColor;
            _outerSr.SetPropertyBlock(_mpb);

            var innerObj = new GameObject("InnerAstralSigil");
            innerObj.transform.SetParent(transform, false);
            innerObj.transform.localScale = Vector3.one * (_baseScale * 0.88f);
            _innerTr = innerObj.transform;
            _innerSr = innerObj.AddComponent<SpriteRenderer>();
            _innerSr.sprite = _innerSigilSprite;
            _innerSr.sharedMaterial = glowMat;
            _innerSr.sortingOrder = _sortingOrder + 1;
            _innerSr.color = _accentColor;
            _innerSr.SetPropertyBlock(_mpb);

            for (int i = 0; i < 3; i++)
            {
                var starObj = new GameObject($"OrbitStar_{i}");
                starObj.transform.SetParent(transform, false);
                float starScale = _baseScale * 0.36f;
                starObj.transform.localScale = Vector3.one * starScale;

                var sr = starObj.AddComponent<SpriteRenderer>();
                sr.sprite = _starSparkSprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = _sortingOrder + 2;
                sr.color = i == 0 ? _accentColor : _primaryColor;
                sr.SetPropertyBlock(_mpb);

                _orbitStars.Add(new OrbitStar
                {
                    tr = starObj.transform,
                    sr = sr,
                    angleRad = (i / 3f) * Mathf.PI * 2f,
                    angularSpeed = 2.4f,
                    radius = _baseScale * 0.62f,
                    baseScale = starScale
                });
            }

            if (_baseLightIntensity > 0.02f)
            {
                _light2D = MagicFeedbackVfx.AttachPointLight2D(
                    gameObject,
                    _primaryColor,
                    2.8f * _baseScale,
                    _baseLightIntensity,
                    out _lightIntensityProp,
                    out _lightColorProp);
            }
        }

        private void InitBurst(Color primary, Color accent, float scale, float duration, int sortingOrder, bool useUnscaledTime)
        {
            EnsureSprites();
            _isBurst = true;
            _primaryColor = primary;
            _accentColor = accent;
            _baseScale = Mathf.Max(0.4f, scale);
            _burstDuration = Mathf.Max(0.14f, duration);
            _sortingOrder = sortingOrder;
            _useUnscaledTime = useUnscaledTime;
            _emission = 2.35f;

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, _emission);
            _mpb.SetFloat(CoreWhitenessId, 0.30f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            var outerObj = new GameObject("BurstRuneRing");
            outerObj.transform.SetParent(transform, false);
            outerObj.transform.localScale = Vector3.one * (_baseScale * 0.5f);
            _outerTr = outerObj.transform;
            _outerSr = outerObj.AddComponent<SpriteRenderer>();
            _outerSr.sprite = _outerRuneSprite;
            _outerSr.sharedMaterial = glowMat;
            _outerSr.sortingOrder = _sortingOrder;
            _outerSr.color = _primaryColor;
            _outerSr.SetPropertyBlock(_mpb);

            var innerObj = new GameObject("BurstAstralSigil");
            innerObj.transform.SetParent(transform, false);
            innerObj.transform.localScale = Vector3.one * (_baseScale * 0.45f);
            _innerTr = innerObj.transform;
            _innerSr = innerObj.AddComponent<SpriteRenderer>();
            _innerSr.sprite = _innerSigilSprite;
            _innerSr.sharedMaterial = glowMat;
            _innerSr.sortingOrder = _sortingOrder + 1;
            _innerSr.color = _accentColor;
            _innerSr.SetPropertyBlock(_mpb);

            const int starCount = 10;
            for (int i = 0; i < starCount; i++)
            {
                float ang = ((i / (float)starCount) * 360f + Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
                float spd = Random.Range(2.2f, 5.4f) * _baseScale * 0.72f;
                float s = Random.Range(0.28f, 0.52f) * _baseScale * 0.65f;
                Color c = (i % 2 == 0) ? accent : primary;

                var starObj = new GameObject($"BurstStar_{i}");
                starObj.transform.SetParent(transform, false);
                starObj.transform.localScale = Vector3.one * s;
                var sr = starObj.AddComponent<SpriteRenderer>();
                sr.sprite = _starSparkSprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = _sortingOrder + 2;
                sr.color = c;
                sr.SetPropertyBlock(_mpb);

                _burstStars.Add(new BurstStar
                {
                    obj = starObj,
                    sr = sr,
                    velocity = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd,
                    spinSpeed = Random.Range(-320f, 320f),
                    elapsed = 0f,
                    lifetime = _burstDuration * Random.Range(0.70f, 1.0f),
                    startScale = s,
                    color = c
                });
            }
        }

        public void SetPalette(Color primary, Color accent, float emission = 2.2f)
        {
            _primaryColor = primary;
            _accentColor = accent;
            _emission = Mathf.Clamp(emission, 0.8f, 4.5f);

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, _emission);
            _mpb.SetFloat(CoreWhitenessId, 0.28f);

            if (_outerSr != null) _outerSr.SetPropertyBlock(_mpb);
            if (_innerSr != null) _innerSr.SetPropertyBlock(_mpb);
            for (int i = 0; i < _orbitStars.Count; i++)
            {
                if (_orbitStars[i].sr != null) _orbitStars[i].sr.SetPropertyBlock(_mpb);
            }

            if (_light2D != null && _lightColorProp != null)
            {
                try { _lightColorProp.SetValue(_light2D, primary, null); } catch { }
            }
        }

        public void SetIntensityScale(float intensity01)
        {
            _intensityScale = Mathf.Clamp(intensity01, 0f, 1.5f);
        }

        private void SetVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_outerSr != null) _outerSr.enabled = visible;
            if (_innerSr != null) _innerSr.enabled = visible;
            for (int i = 0; i < _orbitStars.Count; i++)
            {
                if (_orbitStars[i].sr != null) _orbitStars[i].sr.enabled = visible;
            }
            if (_light2D != null && _lightIntensityProp != null && !visible)
            {
                try { _lightIntensityProp.SetValue(_light2D, 0f, null); } catch { }
            }
        }

        private void Update()
        {
            float dt = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            if (dt <= 0f) return;
            _elapsed += dt;

            if (_isBurst)
            {
                UpdateBurst(dt);
                return;
            }

            bool hidden = !_showInEthereal && EtherealSpell.IsPlayerEthereal;
            SetVisible(!hidden);
            if (hidden) return;

            float pulse = 1f + 0.06f * Mathf.Sin(_elapsed * 5.2f);
            float alpha = Mathf.Clamp01(_intensityScale);

            if (_outerTr != null)
            {
                _outerTr.Rotate(0f, 0f, 34f * dt);
                _outerTr.localScale = Vector3.one * (_baseScale * pulse);
                if (_outerSr != null)
                {
                    Color oc = _primaryColor;
                    oc.a *= alpha * 0.94f;
                    _outerSr.color = oc;
                }
            }

            if (_innerTr != null)
            {
                _innerTr.Rotate(0f, 0f, -52f * dt);
                _innerTr.localScale = Vector3.one * (_baseScale * 0.88f * (2f - pulse * 0.96f));
                if (_innerSr != null)
                {
                    Color ic = _accentColor;
                    ic.a *= alpha * 0.96f;
                    _innerSr.color = ic;
                }
            }

            for (int i = 0; i < _orbitStars.Count; i++)
            {
                OrbitStar s = _orbitStars[i];
                s.angleRad += s.angularSpeed * dt;
                float r = s.radius * pulse;
                s.tr.localPosition = new Vector3(Mathf.Cos(s.angleRad) * r, Mathf.Sin(s.angleRad) * r, 0f);
                s.tr.Rotate(0f, 0f, 120f * dt);
                float twinkle = 0.72f + 0.35f * Mathf.Sin(_elapsed * 9f + i * 2.1f);
                s.tr.localScale = Vector3.one * (s.baseScale * twinkle);
                if (s.sr != null)
                {
                    Color sc = i == 0 ? _accentColor : _primaryColor;
                    sc.a *= alpha * 0.92f;
                    s.sr.color = sc;
                }
            }

            if (_light2D != null && _lightIntensityProp != null)
            {
                float flicker = 0.90f + 0.10f * Mathf.Sin(_elapsed * 7f);
                try { _lightIntensityProp.SetValue(_light2D, _baseLightIntensity * alpha * flicker, null); } catch { }
            }
        }

        private void UpdateBurst(float dt)
        {
            float t = Mathf.Clamp01(_elapsed / _burstDuration);
            float easeOut = 1f - (1f - t) * (1f - t);
            float fade = Mathf.Clamp01(1f - t);

            if (_outerTr != null)
            {
                _outerTr.Rotate(0f, 0f, 110f * dt);
                _outerTr.localScale = Vector3.one * (_baseScale * Mathf.Lerp(0.55f, 1.85f, easeOut));
                if (_outerSr != null)
                {
                    Color c = _primaryColor;
                    c.a = fade;
                    _outerSr.color = c;
                }
            }

            if (_innerTr != null)
            {
                _innerTr.Rotate(0f, 0f, -165f * dt);
                _innerTr.localScale = Vector3.one * (_baseScale * Mathf.Lerp(0.45f, 1.60f, easeOut));
                if (_innerSr != null)
                {
                    Color c = _accentColor;
                    c.a = fade;
                    _innerSr.color = c;
                }
            }

            for (int i = _burstStars.Count - 1; i >= 0; i--)
            {
                BurstStar b = _burstStars[i];
                b.elapsed += dt;
                if (b.elapsed >= b.lifetime)
                {
                    if (b.obj != null) Destroy(b.obj);
                    _burstStars.RemoveAt(i);
                    continue;
                }

                float k = Mathf.Clamp01(b.elapsed / b.lifetime);
                b.velocity *= Mathf.Clamp01(1f - 3.8f * dt);
                b.obj.transform.localPosition += (Vector3)(b.velocity * dt);
                b.obj.transform.Rotate(0f, 0f, b.spinSpeed * dt);
                float sc = b.startScale * (1f - 0.55f * k);
                b.obj.transform.localScale = Vector3.one * sc;
                if (b.sr != null)
                {
                    Color c = b.color;
                    c.a = 1f - k * k;
                    b.sr.color = c;
                }
            }

            if (_elapsed >= _burstDuration && _burstStars.Count == 0)
            {
                Destroy(gameObject);
            }
        }

        private static void EnsureSprites()
        {
            if (_outerRuneSprite == null) _outerRuneSprite = CreateOuterRuneRingSprite(64);
            if (_innerSigilSprite == null) _innerSigilSprite = CreateInnerAstralSigilSprite(64);
            if (_starSparkSprite == null) _starSparkSprite = CreateFourPointStarSprite(12);
        }

        private static Sprite CreateOuterRuneRingSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float rRing = size * 0.41f;
            float rOuterTick = size * 0.47f;
            float rInnerTick = size * 0.35f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float deg = Mathf.Repeat(ang * Mathf.Rad2Deg, 45f);
                    bool nearSpoke = Mathf.Abs(deg - 22.5f) <= 3.5f || deg <= 2.2f || deg >= 42.8f;

                    float a = 0f;
                    // Тонкое внешнее кольцо
                    if (Mathf.Abs(d - rRing) <= 1.25f)
                    {
                        a = 0.95f;
                    }
                    // 8 радиальных рунических насечек и маленьких глифов на кольце
                    else if (d >= rInnerTick && d <= rOuterTick && (deg <= 2.4f || deg >= 42.6f))
                    {
                        a = 1f;
                    }
                    else if (Mathf.Abs(d - (rRing - 2.6f)) <= 0.85f && nearSpoke && Mathf.Abs(deg - 22.5f) <= 2.2f)
                    {
                        a = 0.72f;
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 48f);
        }

        private static Sprite CreateInnerAstralSigilSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float sqA = size * 0.28f; // осевой квадрат
            float sqB = size * 0.28f; // квадрат на 45° (ромб)

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - half);
                    float dy = Mathf.Abs(y - half);

                    // Полый квадрат 1 (оси X/Y)
                    float edge1 = Mathf.Abs(Mathf.Max(dx, dy) - sqA);
                    // Полый квадрат 2 (повернутый на 45°)
                    float rotX = Mathf.Abs(dx + dy) * 0.7071f;
                    float rotY = Mathf.Abs(dx - dy) * 0.7071f;
                    float edge2 = Mathf.Abs(Mathf.Max(rotX, rotY) - sqB);

                    float a = 0f;
                    if (edge1 <= 1.05f || edge2 <= 1.05f)
                    {
                        a = 0.96f;
                    }
                    // Точки в 4 вершинах ромба
                    else if ((Mathf.Abs(dx - sqB * 1.414f) <= 1.5f && dy <= 1.5f) ||
                             (Mathf.Abs(dy - sqB * 1.414f) <= 1.5f && dx <= 1.5f))
                    {
                        a = 1f;
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 48f);
        }

        private static Sprite CreateFourPointStarSprite(int size)
        {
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
                    float dx = Mathf.Abs(x - half) / half;
                    float dy = Mathf.Abs(y - half) / half;
                    float star = (dx <= 0.18f && dy <= 0.95f) || (dy <= 0.18f && dx <= 0.95f)
                        ? Mathf.Clamp01(1f - Mathf.Max(dx, dy) * 0.55f)
                        : 0f;
                    float center = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2.2f);
                    float a = Mathf.Max(star, center);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
