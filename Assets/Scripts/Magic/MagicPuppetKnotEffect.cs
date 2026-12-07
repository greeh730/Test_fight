// Assets/Scripts/Magic/MagicPuppetKnotEffect.cs
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Magic
{
    /// <summary>
    /// Уникальный стиль для "Нити захвата": призрачные марионеточные крестовины (без тёмного ядра),
    /// пунктирная алмазная петля и шёлковые нити, натяжение которых отзывается на рывок мышью.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicPuppetKnotEffect : MonoBehaviour
    {
        private sealed class SnapSpark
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

        private static Sprite _crossbarSprite;
        private static Sprite _stitchFrameSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");

        private Transform _crossTr;
        private SpriteRenderer _crossSr;
        private Transform _stitchTr;
        private SpriteRenderer _stitchSr;
        private MaterialPropertyBlock _mpb;

        private readonly List<SnapSpark> _sparks = new List<SnapSpark>(8);

        private Component _light2D;
        private PropertyInfo _lightIntensityProp;
        private PropertyInfo _lightColorProp;

        private bool _isBurst;
        private float _burstDuration;
        private float _elapsed;
        private float _baseScale = 0.85f;
        private float _tension01;
        private int _sortingOrder = 113;
        private bool _isVisible = true;
        private float _baseLightIntensity = 0.72f;

        private static readonly Color RelaxPrimary = new Color(0.78f, 0.66f, 1.00f, 1f);   // #C8A8FF
        private static readonly Color RelaxAccent = new Color(0.55f, 0.92f, 1.00f, 1f);    // #8CEBFF
        private static readonly Color TautPrimary = new Color(1.00f, 0.95f, 0.65f, 1f);    // #FFF2A6
        private static readonly Color TautAccent = new Color(1.00f, 1.00f, 0.90f, 1f);

        public static MagicPuppetKnotEffect CreatePersistent(
            Vector3 pos,
            Transform parent,
            float scale = 0.85f,
            int sortingOrder = 113)
        {
            var go = new GameObject("MagicPuppetKnot");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicPuppetKnotEffect>();
            eff.InitPersistent(scale, sortingOrder);
            return eff;
        }

        public static MagicPuppetKnotEffect SpawnSnapBurst(
            Vector3 pos,
            Vector2 pullDir,
            int sortingOrder = 132)
        {
            var go = new GameObject("MagicPuppetSnapBurst");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicPuppetKnotEffect>();
            eff.InitSnapBurst(pullDir, sortingOrder);
            return eff;
        }

        private void InitPersistent(float scale, int sortingOrder)
        {
            EnsureSprites();
            _isBurst = false;
            _baseScale = Mathf.Max(0.35f, scale);
            _sortingOrder = sortingOrder;

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.15f);
            _mpb.SetFloat(CoreWhitenessId, 0.28f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            var stitchObj = new GameObject("StitchFrame");
            stitchObj.transform.SetParent(transform, false);
            stitchObj.transform.localScale = Vector3.one * _baseScale;
            _stitchTr = stitchObj.transform;
            _stitchSr = stitchObj.AddComponent<SpriteRenderer>();
            _stitchSr.sprite = _stitchFrameSprite;
            _stitchSr.sharedMaterial = glowMat;
            _stitchSr.sortingOrder = _sortingOrder;
            _stitchSr.color = RelaxAccent;
            _stitchSr.SetPropertyBlock(_mpb);

            var crossObj = new GameObject("PuppetCrossbar");
            crossObj.transform.SetParent(transform, false);
            crossObj.transform.localScale = Vector3.one * _baseScale;
            _crossTr = crossObj.transform;
            _crossSr = crossObj.AddComponent<SpriteRenderer>();
            _crossSr.sprite = _crossbarSprite;
            _crossSr.sharedMaterial = glowMat;
            _crossSr.sortingOrder = _sortingOrder + 1;
            _crossSr.color = RelaxPrimary;
            _crossSr.SetPropertyBlock(_mpb);

            _light2D = MagicFeedbackVfx.AttachPointLight2D(
                gameObject,
                RelaxPrimary,
                2.4f * _baseScale,
                _baseLightIntensity,
                out _lightIntensityProp,
                out _lightColorProp);
        }

        private void InitSnapBurst(Vector2 pullDir, int sortingOrder)
        {
            EnsureSprites();
            _isBurst = true;
            _burstDuration = 0.36f;
            _sortingOrder = sortingOrder;

            Vector2 dir = pullDir.sqrMagnitude > 0.001f ? pullDir.normalized : Vector2.left;
            float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

            // Два тонких шёлковых надрыва без отвлекающих колец и вспышек экрана
            MagicFeedbackVfx.SpawnSlashStreak(transform.position, baseAngle + 14f, TautPrimary, 1.55f, 0.09f, 0.14f, sortingOrder);
            MagicFeedbackVfx.SpawnSlashStreak(transform.position, baseAngle - 14f, RelaxAccent, 1.45f, 0.08f, 0.14f, sortingOrder);

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.25f);
            _mpb.SetFloat(CoreWhitenessId, 0.30f);
            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            for (int i = 0; i < 6; i++)
            {
                bool alongPull = i < 2;
                float ang = alongPull
                    ? (baseAngle + (i == 0 ? 12f : -12f)) * Mathf.Deg2Rad
                    : ((i - 2) * 90f + 45f) * Mathf.Deg2Rad;
                float spd = alongPull ? Random.Range(3.5f, 5.2f) : Random.Range(1.6f, 3.2f);
                Color c = (i % 2 == 0) ? TautPrimary : RelaxPrimary;
                float sc = Random.Range(0.26f, 0.42f);

                var spObj = new GameObject($"SnapCross_{i}");
                spObj.transform.SetParent(transform, false);
                spObj.transform.localScale = Vector3.one * sc;
                var sr = spObj.AddComponent<SpriteRenderer>();
                sr.sprite = _crossbarSprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = sortingOrder + 1;
                sr.color = c;
                sr.SetPropertyBlock(_mpb);

                _sparks.Add(new SnapSpark
                {
                    obj = spObj,
                    sr = sr,
                    velocity = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd,
                    spinSpeed = Random.Range(-260f, 260f),
                    elapsed = 0f,
                    lifetime = _burstDuration * Random.Range(0.72f, 1.0f),
                    startScale = sc,
                    color = c
                });
            }
        }

        public void SetTension(float tension01)
        {
            _tension01 = Mathf.Clamp01(tension01);
        }

        private void SetVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_crossSr != null) _crossSr.enabled = visible;
            if (_stitchSr != null) _stitchSr.enabled = visible;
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
                UpdateSnapBurst(dt);
                return;
            }

            if (EtherealSpell.IsPlayerEthereal)
            {
                SetVisible(false);
                return;
            }
            SetVisible(true);

            Color primary = Color.Lerp(RelaxPrimary, TautPrimary, _tension01);
            Color accent = Color.Lerp(RelaxAccent, TautAccent, _tension01);

            // Мягкое покачивание марионетки в покое, тугая вибрация при натяжении
            float swayAngle = Mathf.Lerp(12f * Mathf.Sin(_elapsed * 2.8f), 2.5f * Mathf.Sin(_elapsed * 42f), _tension01);
            float scaleMult = Mathf.Lerp(1.0f + 0.06f * Mathf.Sin(_elapsed * 4.5f), 0.78f, _tension01);
            Vector3 vibOffset = _tension01 > 0.1f
                ? new Vector3(Mathf.Sin(_elapsed * 58f) * 0.03f * _tension01, Mathf.Cos(_elapsed * 64f) * 0.03f * _tension01, 0f)
                : new Vector3(0f, Mathf.Sin(_elapsed * 3.2f) * 0.04f, 0f);

            if (_crossTr != null)
            {
                _crossTr.localPosition = vibOffset;
                _crossTr.localRotation = Quaternion.Euler(0f, 0f, swayAngle);
                _crossTr.localScale = Vector3.one * (_baseScale * scaleMult);
                if (_crossSr != null) _crossSr.color = primary;
            }

            if (_stitchTr != null)
            {
                _stitchTr.localPosition = vibOffset;
                _stitchTr.Rotate(0f, 0f, Mathf.Lerp(26f, 95f, _tension01) * dt);
                _stitchTr.localScale = Vector3.one * (_baseScale * Mathf.Lerp(1.08f, 0.85f, _tension01));
                if (_stitchSr != null) _stitchSr.color = accent;
            }

            if (_mpb != null)
            {
                _mpb.SetFloat(EmissionId, Mathf.Lerp(2.15f, 2.85f, _tension01));
                if (_crossSr != null) _crossSr.SetPropertyBlock(_mpb);
                if (_stitchSr != null) _stitchSr.SetPropertyBlock(_mpb);
            }

            if (_light2D != null)
            {
                if (_lightColorProp != null)
                {
                    try { _lightColorProp.SetValue(_light2D, primary, null); } catch { }
                }
                if (_lightIntensityProp != null)
                {
                    float lightVal = _baseLightIntensity * Mathf.Lerp(0.85f, 1.35f, _tension01);
                    try { _lightIntensityProp.SetValue(_light2D, lightVal, null); } catch { }
                }
            }
        }

        private void UpdateSnapBurst(float dt)
        {
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                SnapSpark s = _sparks[i];
                s.elapsed += dt;
                if (s.elapsed >= s.lifetime)
                {
                    if (s.obj != null) Destroy(s.obj);
                    _sparks.RemoveAt(i);
                    continue;
                }

                float k = Mathf.Clamp01(s.elapsed / s.lifetime);
                s.velocity *= Mathf.Clamp01(1f - 4.2f * dt);
                s.obj.transform.localPosition += (Vector3)(s.velocity * dt);
                s.obj.transform.Rotate(0f, 0f, s.spinSpeed * dt);
                s.obj.transform.localScale = Vector3.one * (s.startScale * (1f - 0.55f * k));

                if (s.sr != null)
                {
                    Color c = s.color;
                    c.a = 1f - k * k;
                    s.sr.color = c;
                }
            }

            if (_elapsed >= _burstDuration && _sparks.Count == 0)
            {
                Destroy(gameObject);
            }
        }

        private static void EnsureSprites()
        {
            if (_crossbarSprite == null) _crossbarSprite = CreatePuppetCrossbarSprite(48);
            if (_stitchFrameSprite == null) _stitchFrameSprite = CreateStitchFrameSprite(48);
        }

        private static Sprite CreatePuppetCrossbarSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float armLen = size * 0.36f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float adx = Mathf.Abs(dx);
                    float ady = Mathf.Abs(dy);

                    // Диагональная крестовина X
                    float diagDist = Mathf.Abs(adx - ady) * 0.7071f;
                    bool onCross = diagDist <= 1.15f && Mathf.Max(adx, ady) >= 3.0f && Mathf.Max(adx, ady) <= armLen;

                    // Маленькая полая ромбовидная петля в центре
                    float manhattan = adx + ady;
                    bool onLoop = Mathf.Abs(manhattan - 4.5f) <= 0.9f;

                    // 4 шёлковых кисточки/узелка на концах крестовины
                    bool onTip = Mathf.Abs(adx - armLen) <= 2.2f && Mathf.Abs(ady - armLen) <= 2.2f;

                    float a = (onCross || onLoop || onTip) ? 1f : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 40f);
        }

        private static Sprite CreateStitchFrameSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            float ring = size * 0.40f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float adx = Mathf.Abs(x - half);
                    float ady = Mathf.Abs(y - half);
                    float manhattan = adx + ady;

                    bool onEdge = Mathf.Abs(manhattan - ring) <= 1.0f;
                    bool dash = ((Mathf.FloorToInt(adx + ady * 0.5f) + x) % 5) < 3;
                    float a = (onEdge && dash) ? 0.85f : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 40f);
        }
    }
}
