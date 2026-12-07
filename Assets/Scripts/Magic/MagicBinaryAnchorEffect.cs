// Assets/Scripts/Magic/MagicBinaryAnchorEffect.cs
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Magic
{
    /// <summary>
    /// Уникальный стиль для "Якоря возврата": голограмма двоичного кода (0 и 1),
    /// угловые скобки-фиксаторы с микро-глитчами, потоки падающих/всплывающих битов и URP Light2D.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicBinaryAnchorEffect : MonoBehaviour
    {
        private sealed class BinaryColumnBit
        {
            public Transform tr;
            public SpriteRenderer sr;
            public float colX;
            public float yPos;
            public float speed;
            public float flipTimer;
            public float glitchTimer;
            public bool isOne;
            public bool useSecondary;
            public float baseScale;
        }

        private sealed class GlitchBar
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public float activeTimer;
            public float cooldown;
        }

        private sealed class BurstBit
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float gravityUp;
            public float flipTimer;
            public float elapsed;
            public float lifetime;
            public float startScale;
            public bool isOne;
            public Color color;
            public bool isBar;
        }

        private static Sprite _digit0Sprite;
        private static Sprite _digit1Sprite;
        private static Sprite _bracketSprite;
        private static Sprite _glitchBarSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");

        private SpriteRenderer _frameSr;
        private SpriteRenderer _centerBitSr;
        private MaterialPropertyBlock _mpb;
        private readonly List<BinaryColumnBit> _bits = new List<BinaryColumnBit>(14);
        private readonly List<GlitchBar> _bars = new List<GlitchBar>(2);
        private readonly List<BurstBit> _burstBits = new List<BurstBit>(20);

        private Component _light2D;
        private PropertyInfo _lightIntensityProp;
        private PropertyInfo _lightColorProp;

        private bool _isBurst;
        private float _burstDuration;
        private float _elapsed;
        private float _baseScale = 1.15f;
        private int _sortingOrder = 112;
        private float _intensityScale = 1f;
        private float _urgency01;
        private float _centerFlipTimer;
        private bool _centerIsOne;
        private bool _isVisible = true;

        private Color _primaryColor = new Color(0.10f, 1.00f, 0.68f, 1f);
        private Color _secondaryColor = new Color(0.28f, 0.96f, 1.00f, 1f);
        private float _baseLightIntensity = 1.25f;

        public static MagicBinaryAnchorEffect CreatePersistent(
            Vector3 pos,
            Transform parent,
            float scale = 1.15f,
            int sortingOrder = 112)
        {
            var go = new GameObject("MagicBinaryAnchor");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicBinaryAnchorEffect>();
            eff.InitPersistent(scale, sortingOrder);
            return eff;
        }

        public static MagicBinaryAnchorEffect SpawnBurst(
            Vector3 pos,
            Color primary,
            Color secondary,
            int bitCount = 16,
            float scale = 1.0f,
            float duration = 0.48f,
            int sortingOrder = 132)
        {
            var go = new GameObject("MagicBinaryAnchorBurst");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicBinaryAnchorEffect>();
            eff.InitBurst(primary, secondary, bitCount, scale, duration, sortingOrder);
            return eff;
        }

        private void InitPersistent(float scale, int sortingOrder)
        {
            EnsureSprites();
            _isBurst = false;
            _baseScale = Mathf.Max(0.4f, scale);
            _sortingOrder = sortingOrder;
            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.15f);
            _mpb.SetFloat(CoreWhitenessId, 0.22f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            // Голографические угловые скобки [  ] с тонкими скан-линиями
            var frameObj = new GameObject("BinaryFrame");
            frameObj.transform.SetParent(transform, false);
            frameObj.transform.localScale = Vector3.one * (_baseScale * 1.18f);
            _frameSr = frameObj.AddComponent<SpriteRenderer>();
            _frameSr.sprite = _bracketSprite;
            _frameSr.sharedMaterial = glowMat;
            _frameSr.sortingOrder = _sortingOrder;
            _frameSr.color = new Color(_secondaryColor.r, _secondaryColor.g, _secondaryColor.b, 0.85f);
            _frameSr.SetPropertyBlock(_mpb);

            // Центральный крупный бит (0 <-> 1)
            var centerObj = new GameObject("CenterBit");
            centerObj.transform.SetParent(transform, false);
            centerObj.transform.localScale = Vector3.one * (_baseScale * 0.92f);
            _centerBitSr = centerObj.AddComponent<SpriteRenderer>();
            _centerIsOne = Random.value > 0.5f;
            _centerBitSr.sprite = _centerIsOne ? _digit1Sprite : _digit0Sprite;
            _centerBitSr.sharedMaterial = glowMat;
            _centerBitSr.sortingOrder = _sortingOrder + 2;
            _centerBitSr.color = _primaryColor;
            _centerBitSr.SetPropertyBlock(_mpb);

            // 14 потоковых битов 0 и 1 в 4 цифровых колонках
            float[] columns = { -0.46f, -0.17f, 0.17f, 0.46f };
            for (int i = 0; i < 14; i++)
            {
                float colX = columns[i % columns.Length] * _baseScale;
                float yPos = Mathf.Lerp(-0.56f, 0.68f, (i / 14f + Random.Range(0f, 0.08f)) % 1f) * _baseScale;
                bool isOne = Random.value > 0.5f;
                bool sec = (i % 3 == 0);
                float bScale = _baseScale * Random.Range(0.36f, 0.54f);

                var bObj = new GameObject($"Bit_{i}");
                bObj.transform.SetParent(transform, false);
                bObj.transform.localPosition = new Vector3(colX, yPos, 0f);
                bObj.transform.localScale = new Vector3(bScale, bScale, 1f);

                var sr = bObj.AddComponent<SpriteRenderer>();
                sr.sprite = isOne ? _digit1Sprite : _digit0Sprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = _sortingOrder + (sec ? 1 : 2);
                sr.color = sec ? _secondaryColor : _primaryColor;
                sr.SetPropertyBlock(_mpb);

                _bits.Add(new BinaryColumnBit
                {
                    tr = bObj.transform,
                    sr = sr,
                    colX = colX,
                    yPos = yPos,
                    speed = Random.Range(0.55f, 1.15f) * _baseScale,
                    flipTimer = Random.Range(0.08f, 0.35f),
                    glitchTimer = Random.Range(0.25f, 1.1f),
                    isOne = isOne,
                    useSecondary = sec,
                    baseScale = bScale
                });
            }

            // 2 периодические полосы цифрового глитча
            for (int i = 0; i < 2; i++)
            {
                var gObj = new GameObject($"GlitchBar_{i}");
                gObj.transform.SetParent(transform, false);
                var gSr = gObj.AddComponent<SpriteRenderer>();
                gSr.sprite = _glitchBarSprite;
                gSr.sharedMaterial = glowMat;
                gSr.sortingOrder = _sortingOrder + 3;
                gSr.SetPropertyBlock(_mpb);
                gObj.SetActive(false);

                _bars.Add(new GlitchBar
                {
                    obj = gObj,
                    sr = gSr,
                    activeTimer = 0f,
                    cooldown = Random.Range(0.15f, 0.65f)
                });
            }

            _light2D = MagicFeedbackVfx.AttachPointLight2D(
                gameObject,
                _primaryColor,
                3.6f * _baseScale,
                _baseLightIntensity,
                out _lightIntensityProp,
                out _lightColorProp);
        }

        private void InitBurst(Color primary, Color secondary, int bitCount, float scale, float duration, int sortingOrder)
        {
            EnsureSprites();
            _isBurst = true;
            _primaryColor = primary;
            _secondaryColor = secondary;
            _baseScale = Mathf.Max(0.4f, scale);
            _burstDuration = Mathf.Max(0.14f, duration);
            _sortingOrder = sortingOrder;

            _mpb = new MaterialPropertyBlock();
            _mpb.SetFloat(EmissionId, 2.3f);
            _mpb.SetFloat(CoreWhitenessId, 0.24f);
            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();

            int count = Mathf.Clamp(bitCount, 6, 28);
            for (int i = 0; i < count; i++)
            {
                float ang = ((i / (float)count) * 360f + Random.Range(-14f, 14f)) * Mathf.Deg2Rad;
                float spd = Random.Range(1.8f, 5.2f) * _baseScale;
                bool isOne = Random.value > 0.5f;
                Color col = (i % 3 == 0) ? secondary : primary;
                float s = Random.Range(0.40f, 0.68f) * _baseScale;

                var obj = new GameObject($"BurstBit_{i}");
                obj.transform.SetParent(transform, false);
                obj.transform.localPosition = new Vector3(Random.Range(-0.18f, 0.18f), Random.Range(-0.18f, 0.18f), 0f);
                obj.transform.localScale = new Vector3(s, s, 1f);

                var sr = obj.AddComponent<SpriteRenderer>();
                sr.sprite = isOne ? _digit1Sprite : _digit0Sprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = _sortingOrder + (i % 2);
                sr.color = col;
                sr.SetPropertyBlock(_mpb);

                _burstBits.Add(new BurstBit
                {
                    obj = obj,
                    sr = sr,
                    velocity = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd + Vector2.up * 0.85f,
                    gravityUp = Random.Range(1.2f, 2.6f),
                    flipTimer = Random.Range(0.05f, 0.14f),
                    elapsed = 0f,
                    lifetime = _burstDuration * Random.Range(0.68f, 1.0f),
                    startScale = s,
                    isOne = isOne,
                    color = col,
                    isBar = false
                });
            }

            for (int b = 0; b < 3; b++)
            {
                var obj = new GameObject($"BurstBar_{b}");
                obj.transform.SetParent(transform, false);
                float sx = Random.Range(0.55f, 1.05f) * _baseScale;
                float sy = Random.Range(0.22f, 0.42f) * _baseScale;
                obj.transform.localPosition = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.4f, 0.4f), 0f);
                obj.transform.localScale = new Vector3(sx, sy, 1f);

                var sr = obj.AddComponent<SpriteRenderer>();
                sr.sprite = _glitchBarSprite;
                sr.sharedMaterial = glowMat;
                sr.sortingOrder = _sortingOrder + 2;
                sr.color = secondary;
                sr.SetPropertyBlock(_mpb);

                _burstBits.Add(new BurstBit
                {
                    obj = obj,
                    sr = sr,
                    velocity = new Vector2(Random.Range(-2.5f, 2.5f), Random.Range(-0.4f, 0.6f)),
                    gravityUp = 0f,
                    flipTimer = 99f,
                    elapsed = 0f,
                    lifetime = Mathf.Min(0.18f, _burstDuration * 0.42f),
                    startScale = sx,
                    isOne = false,
                    color = secondary,
                    isBar = true
                });
            }
        }

        public void SetPalette(Color primary, Color secondary, float urgency01)
        {
            _primaryColor = primary;
            _secondaryColor = secondary;
            _urgency01 = Mathf.Clamp01(urgency01);

            if (_light2D != null && _lightColorProp != null)
            {
                try { _lightColorProp.SetValue(_light2D, primary, null); } catch { }
            }
        }

        public void SetIntensityScale(float intensity01)
        {
            _intensityScale = Mathf.Clamp(intensity01, 0f, 1.5f);
        }

        private void SetRenderersVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_frameSr != null) _frameSr.enabled = visible;
            if (_centerBitSr != null) _centerBitSr.enabled = visible;
            for (int i = 0; i < _bits.Count; i++)
            {
                if (_bits[i].sr != null) _bits[i].sr.enabled = visible;
            }
            for (int i = 0; i < _bars.Count; i++)
            {
                if (_bars[i].sr != null) _bars[i].sr.enabled = visible;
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
                UpdateBurst(dt);
                return;
            }

            if (EtherealSpell.IsPlayerEthereal)
            {
                SetRenderersVisible(false);
                return;
            }
            SetRenderersVisible(true);

            // Дыхание рамки и микро-глитч при срочности
            if (_frameSr != null)
            {
                float breath = 1f + 0.05f * Mathf.Sin(_elapsed * Mathf.Lerp(4.2f, 14f, _urgency01));
                _frameSr.transform.localScale = Vector3.one * (_baseScale * 1.18f * breath);
                float gx = _urgency01 > 0.3f && Random.value < (0.12f * _urgency01) ? Random.Range(-0.06f, 0.06f) : 0f;
                _frameSr.transform.localPosition = new Vector3(gx, 0f, 0f);
                Color fc = _secondaryColor;
                fc.a = Mathf.Lerp(0.65f, 0.96f, 0.5f + 0.5f * Mathf.Sin(_elapsed * 6f)) * Mathf.Clamp01(_intensityScale);
                _frameSr.color = fc;
            }

            // Переключение центрального бита 0 <-> 1
            _centerFlipTimer -= dt;
            if (_centerFlipTimer <= 0f)
            {
                _centerFlipTimer = Mathf.Lerp(0.24f, 0.07f, _urgency01);
                _centerIsOne = !_centerIsOne;
                if (_centerBitSr != null)
                {
                    _centerBitSr.sprite = _centerIsOne ? _digit1Sprite : _digit0Sprite;
                }
            }
            if (_centerBitSr != null)
            {
                float pulse = 0.90f + 0.14f * Mathf.Sin(_elapsed * Mathf.Lerp(5.5f, 16f, _urgency01));
                _centerBitSr.transform.localScale = Vector3.one * (_baseScale * 0.92f * pulse);
                Color cc = _primaryColor;
                cc.a = 0.96f * Mathf.Clamp01(_intensityScale);
                _centerBitSr.color = cc;
            }

            // Потоки 0 и 1 в колонках
            float minY = -0.58f * _baseScale;
            float maxY = 0.72f * _baseScale;
            float colSpeedMult = Mathf.Lerp(1.0f, 1.95f, _urgency01);

            for (int i = 0; i < _bits.Count; i++)
            {
                BinaryColumnBit b = _bits[i];
                b.yPos += b.speed * colSpeedMult * dt;
                if (b.yPos > maxY)
                {
                    b.yPos = minY;
                    b.isOne = Random.value > 0.5f;
                    if (b.sr != null) b.sr.sprite = b.isOne ? _digit1Sprite : _digit0Sprite;
                }

                b.flipTimer -= dt;
                if (b.flipTimer <= 0f)
                {
                    b.flipTimer = Random.Range(0.10f, 0.34f) * Mathf.Lerp(1f, 0.45f, _urgency01);
                    b.isOne = !b.isOne;
                    if (b.sr != null) b.sr.sprite = b.isOne ? _digit1Sprite : _digit0Sprite;
                }

                float jitterX = 0f;
                b.glitchTimer -= dt;
                if (b.glitchTimer <= 0f)
                {
                    b.glitchTimer = Random.Range(0.18f, 0.75f);
                    jitterX = Random.Range(-0.045f, 0.045f) * _baseScale;
                }

                b.tr.localPosition = new Vector3(b.colX + jitterX, b.yPos, 0f);

                if (b.sr != null)
                {
                    float u = Mathf.InverseLerp(minY, maxY, b.yPos);
                    float edgeAlpha = Mathf.Sin(u * Mathf.PI);
                    Color bc = b.useSecondary ? _secondaryColor : _primaryColor;
                    bc.a = Mathf.Clamp01(edgeAlpha * 1.15f) * 0.88f * Mathf.Clamp01(_intensityScale);
                    b.sr.color = bc;
                }
            }

            // Полосы глитча
            for (int i = 0; i < _bars.Count; i++)
            {
                GlitchBar bar = _bars[i];
                if (bar.activeTimer > 0f)
                {
                    bar.activeTimer -= dt;
                    if (bar.activeTimer <= 0f && bar.obj != null) bar.obj.SetActive(false);
                }
                else
                {
                    bar.cooldown -= dt;
                    if (bar.cooldown <= 0f)
                    {
                        bar.cooldown = Random.Range(0.16f, 0.60f) * Mathf.Lerp(1f, 0.38f, _urgency01);
                        bar.activeTimer = Random.Range(0.035f, 0.085f);
                        if (bar.obj != null && bar.sr != null)
                        {
                            bar.obj.SetActive(true);
                            bar.obj.transform.localPosition = new Vector3(
                                Random.Range(-0.35f, 0.35f) * _baseScale,
                                Random.Range(-0.48f, 0.48f) * _baseScale,
                                0f);
                            bar.obj.transform.localScale = new Vector3(
                                Random.Range(0.5f, 1.15f) * _baseScale,
                                Random.Range(0.18f, 0.34f) * _baseScale,
                                1f);
                            Color gc = Random.value > 0.4f ? _secondaryColor : _primaryColor;
                            gc.a = 0.72f * Mathf.Clamp01(_intensityScale);
                            bar.sr.color = gc;
                        }
                    }
                }
            }

            if (_light2D != null && _lightIntensityProp != null)
            {
                float flicker = 0.90f + 0.10f * Mathf.Sin(_elapsed * 18f);
                try { _lightIntensityProp.SetValue(_light2D, _baseLightIntensity * _intensityScale * flicker, null); } catch { }
            }
        }

        private void UpdateBurst(float dt)
        {
            for (int i = _burstBits.Count - 1; i >= 0; i--)
            {
                BurstBit b = _burstBits[i];
                b.elapsed += dt;
                if (b.elapsed >= b.lifetime)
                {
                    if (b.obj != null) Destroy(b.obj);
                    _burstBits.RemoveAt(i);
                    continue;
                }

                float k = Mathf.Clamp01(b.elapsed / b.lifetime);
                if (!b.isBar)
                {
                    b.velocity *= Mathf.Clamp01(1f - 3.6f * dt);
                    b.velocity.y += b.gravityUp * dt;
                    b.flipTimer -= dt;
                    if (b.flipTimer <= 0f)
                    {
                        b.flipTimer = Random.Range(0.06f, 0.14f);
                        b.isOne = !b.isOne;
                        if (b.sr != null) b.sr.sprite = b.isOne ? _digit1Sprite : _digit0Sprite;
                    }
                }

                b.obj.transform.localPosition += (Vector3)(b.velocity * dt);

                if (b.sr != null)
                {
                    Color c = b.color;
                    c.a = Mathf.Clamp01((1f - k) * (1f - k * 0.4f));
                    b.sr.color = c;
                }
            }

            if (_elapsed >= _burstDuration && _burstBits.Count == 0)
            {
                Destroy(gameObject);
            }
        }

        private static void EnsureSprites()
        {
            if (_digit0Sprite == null) _digit0Sprite = CreateDigitSprite(isOne: false);
            if (_digit1Sprite == null) _digit1Sprite = CreateDigitSprite(isOne: true);
            if (_bracketSprite == null) _bracketSprite = CreateBracketSprite(32);
            if (_glitchBarSprite == null) _glitchBarSprite = CreateGlitchBarSprite();
        }

        private static Sprite CreateDigitSprite(bool isOne)
        {
            const int w = 7;
            const int h = 9;
            string[] rows = isOne
                ? new[]
                {
                    "...##..",
                    "..###..",
                    ".####..",
                    "...##..",
                    "...##..",
                    "...##..",
                    "...##..",
                    "...##..",
                    ".######"
                }
                : new[]
                {
                    ".#####.",
                    "##...##",
                    "##..###",
                    "##.#.##",
                    "###..##",
                    "##...##",
                    "##...##",
                    "##...##",
                    ".#####."
                };

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++)
                {
                    bool on = row[x] == '#';
                    tex.SetPixel(x, y, on ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
        }

        private static Sprite CreateBracketSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            int arm = 7;
            int min = 2;
            int max = size - 3;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float a = 0f;

                    bool nearLeft = x >= min && x <= min + 1;
                    bool nearRight = x >= max - 1 && x <= max;
                    bool nearBottom = y >= min && y <= min + 1;
                    bool nearTop = y >= max - 1 && y <= max;

                    bool inArmX = (x >= min && x <= min + arm) || (x >= max - arm && x <= max);
                    bool inArmY = (y >= min && y <= min + arm) || (y >= max - arm && y <= max);

                    if (((nearLeft || nearRight) && inArmY) || ((nearBottom || nearTop) && inArmX))
                    {
                        a = 1f;
                    }
                    else if (x >= min + 3 && x <= max - 3 && y >= min + 3 && y <= max - 3 && (y % 4 == 0))
                    {
                        a = 0.14f;
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 32f);
        }

        private static Sprite CreateGlitchBarSprite()
        {
            const int w = 16;
            const int h = 4;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool solid = (y == 1 || y == 2) || (x % 3 == 0);
                    tex.SetPixel(x, y, solid ? new Color(1f, 1f, 1f, 0.92f) : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
        }
    }
}
