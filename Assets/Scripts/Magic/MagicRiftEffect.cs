// Assets/Scripts/Magic/MagicRiftEffect.cs
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Magic
{
    public enum RiftStyle
    {
        VoidPurple = 0,
        SoulMagenta = 1,
        ThreadViolet = 2,
        KunaiJadeGold = 3,
        SwapGoldViolet = 4,
        CrimsonShatter = 5
    }

    /// <summary>
    /// Многослойный HDR-эффект магического разлома в стиле HD-2D:
    /// 1) Бурлящий пиксельный разлом (Custom/MagicPixelRift) с тёмным/ярким ядром и мягким ореолом.
    /// 2) 2–3 вращающиеся дуги-полумесяцы вокруг кромки.
    /// 3) Светящиеся шарики-искры разного размера, улетающие от краёв.
    /// 4) Динамический мерцающий URP Light2D для подсветки стен и окружения.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicRiftEffect : MonoBehaviour
    {
        private sealed class WispOrbit
        {
            public Transform tr;
            public SpriteRenderer sr;
            public float speedDeg;
            public float baseScale;
        }

        private sealed class FloatingOrb
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public Vector2 velocity;
            public float elapsed;
            public float lifetime;
            public float startScale;
            public Color baseColor;
        }

        private SpriteRenderer _riftSr;
        private MaterialPropertyBlock _mpb;
        private readonly List<WispOrbit> _wisps = new List<WispOrbit>(3);
        private readonly List<FloatingOrb> _orbs = new List<FloatingOrb>(16);

        private Component _light2D;
        private PropertyInfo _lightIntensityProp;
        private PropertyInfo _lightColorProp;

        private bool _isBurst;
        private float _burstDuration;
        private float _elapsed;
        private float _baseScale = 1.6f;
        private float _intensityScale = 1f;
        private bool _useUnscaledTime;
        private bool _showInEthereal;
        private bool _isVisible = true;
        private float _orbSpawnTimer;
        private int _sortingOrder = 112;

        private Color _coreColor;
        private Color _rimColor;
        private Color _auraColor;
        private Color _glowColor;
        private Color _wispColor;
        private Color _orbColor;
        private float _coreEmission;
        private float _rimEmission;
        private float _auraEmission;
        private float _glowIntensity;
        private float _baseLightIntensity;
        private float _lightRadius;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AuraColorId = Shader.PropertyToID("_AuraColor");
        private static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
        private static readonly int CoreEmissionId = Shader.PropertyToID("_CoreEmission");
        private static readonly int RimEmissionId = Shader.PropertyToID("_RimEmission");
        private static readonly int AuraEmissionId = Shader.PropertyToID("_AuraEmission");
        private static readonly int GlowIntensityId = Shader.PropertyToID("_GlowIntensity");
        private static readonly int PixelDensityId = Shader.PropertyToID("_PixelDensity");
        private static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
        private static readonly int UnscaledTimeId = Shader.PropertyToID("_UnscaledTime");

        public static MagicRiftEffect CreatePersistent(
            Vector3 pos,
            Transform parent,
            RiftStyle style,
            float scale = 1.6f,
            int sortingOrder = 112,
            bool useUnscaledTime = false,
            float lightIntensityMult = 1f,
            bool showInEthereal = false)
        {
            var go = new GameObject($"MagicRift_{style}");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(pos.x, pos.y, 0f);
            }
            else
            {
                go.transform.position = new Vector3(pos.x, pos.y, 0f);
            }

            var eff = go.AddComponent<MagicRiftEffect>();
            eff.Init(style, scale, sortingOrder, isBurst: false, burstDuration: 0f, useUnscaledTime, lightIntensityMult, showInEthereal);
            return eff;
        }

        public static MagicRiftEffect SpawnBurst(
            Vector3 pos,
            RiftStyle style,
            float scale = 2.0f,
            float duration = 0.45f,
            int sortingOrder = 132,
            bool useUnscaledTime = false,
            bool showInEthereal = false)
        {
            var go = new GameObject($"MagicRiftBurst_{style}");
            go.hideFlags = HideFlags.DontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var eff = go.AddComponent<MagicRiftEffect>();
            eff.Init(style, scale, sortingOrder, isBurst: true, burstDuration: Mathf.Max(0.12f, duration), useUnscaledTime, 1.15f, showInEthereal);
            eff.BurstInitialOrbs(12);
            return eff;
        }

        private void Init(
            RiftStyle style,
            float scale,
            int sortingOrder,
            bool isBurst,
            float burstDuration,
            bool useUnscaledTime,
            float lightIntensityMult,
            bool showInEthereal)
        {
            _baseScale = Mathf.Max(0.35f, scale);
            _sortingOrder = sortingOrder;
            _isBurst = isBurst;
            _burstDuration = burstDuration;
            _useUnscaledTime = useUnscaledTime;
            _showInEthereal = showInEthereal;
            _mpb = new MaterialPropertyBlock();

            ApplyPreset(style, lightIntensityMult);
            BuildHierarchy();
            ApplyShaderProperties(isBurst ? 0.4f : 1f);
        }

        private void ApplyPreset(RiftStyle style, float lightIntensityMult)
        {
            switch (style)
            {
                case RiftStyle.SoulMagenta:
                    _coreColor = new Color(0.03f, 0.005f, 0.04f, 1f);
                    _rimColor = new Color(1.0f, 0.24f, 0.78f, 1f);
                    _auraColor = new Color(0.68f, 0.08f, 0.72f, 1f);
                    _glowColor = new Color(0.88f, 0.16f, 0.76f, 1f);
                    _wispColor = new Color(1.0f, 0.65f, 0.92f, 0.85f);
                    _orbColor = new Color(1.0f, 0.75f, 0.96f, 1f);
                    _coreEmission = 0f;
                    _rimEmission = 2.85f;
                    _auraEmission = 1.45f;
                    _glowIntensity = 1.05f;
                    _baseLightIntensity = 1.0f * lightIntensityMult;
                    _lightRadius = 3.2f * Mathf.Clamp(_baseScale, 0.8f, 2.2f);
                    break;

                case RiftStyle.ThreadViolet:
                    _coreColor = new Color(0.04f, 0.01f, 0.08f, 1f);
                    _rimColor = new Color(0.66f, 0.28f, 1.0f, 1f);
                    _auraColor = new Color(0.38f, 0.10f, 0.85f, 1f);
                    _glowColor = new Color(0.55f, 0.22f, 1.0f, 1f);
                    _wispColor = new Color(0.82f, 0.64f, 1.0f, 0.82f);
                    _orbColor = new Color(0.88f, 0.72f, 1.0f, 1f);
                    _coreEmission = 0.05f;
                    _rimEmission = 2.65f;
                    _auraEmission = 1.35f;
                    _glowIntensity = 0.95f;
                    _baseLightIntensity = 0.9f * lightIntensityMult;
                    _lightRadius = 2.8f * Mathf.Clamp(_baseScale, 0.7f, 2.0f);
                    break;

                case RiftStyle.KunaiJadeGold:
                    _coreColor = new Color(0.01f, 0.04f, 0.05f, 1f);
                    _rimColor = new Color(0.22f, 0.96f, 0.84f, 1f);
                    _auraColor = new Color(0.95f, 0.78f, 0.22f, 1f);
                    _glowColor = new Color(0.25f, 0.92f, 0.88f, 1f);
                    _wispColor = new Color(1.0f, 0.90f, 0.45f, 0.88f);
                    _orbColor = new Color(0.55f, 0.98f, 1.0f, 1f);
                    _coreEmission = 0f;
                    _rimEmission = 2.75f;
                    _auraEmission = 1.50f;
                    _glowIntensity = 1.0f;
                    _baseLightIntensity = 1.05f * lightIntensityMult;
                    _lightRadius = 3.0f * Mathf.Clamp(_baseScale, 0.7f, 2.0f);
                    break;

                case RiftStyle.SwapGoldViolet:
                    _coreColor = new Color(1.0f, 0.94f, 0.58f, 1f);
                    _rimColor = new Color(0.82f, 0.34f, 1.0f, 1f);
                    _auraColor = new Color(1.0f, 0.72f, 0.18f, 1f);
                    _glowColor = new Color(0.75f, 0.40f, 1.0f, 1f);
                    _wispColor = new Color(1.0f, 0.90f, 0.48f, 0.92f);
                    _orbColor = new Color(0.96f, 0.72f, 1.0f, 1f);
                    _coreEmission = 2.1f;
                    _rimEmission = 2.95f;
                    _auraEmission = 1.55f;
                    _glowIntensity = 1.25f;
                    _baseLightIntensity = 1.5f * lightIntensityMult;
                    _lightRadius = 4.2f;
                    break;

                case RiftStyle.CrimsonShatter:
                    _coreColor = new Color(0.05f, 0.005f, 0.005f, 1f);
                    _rimColor = new Color(1.0f, 0.24f, 0.16f, 1f);
                    _auraColor = new Color(0.88f, 0.12f, 0.22f, 1f);
                    _glowColor = new Color(1.0f, 0.22f, 0.15f, 1f);
                    _wispColor = new Color(1.0f, 0.55f, 0.35f, 0.90f);
                    _orbColor = new Color(1.0f, 0.65f, 0.42f, 1f);
                    _coreEmission = 0f;
                    _rimEmission = 3.1f;
                    _auraEmission = 1.65f;
                    _glowIntensity = 1.2f;
                    _baseLightIntensity = 1.45f * lightIntensityMult;
                    _lightRadius = 3.8f;
                    break;

                case RiftStyle.VoidPurple:
                default:
                    // Точная палитра под референс: чёрная пустота внутри + неоновый фиолетово-лиловый разлом
                    _coreColor = new Color(0.015f, 0.003f, 0.03f, 1f);
                    _rimColor = new Color(0.84f, 0.28f, 1.0f, 1f);
                    _auraColor = new Color(0.46f, 0.08f, 0.92f, 1f);
                    _glowColor = new Color(0.58f, 0.14f, 1.0f, 1f);
                    _wispColor = new Color(0.82f, 0.66f, 1.0f, 0.84f);
                    _orbColor = new Color(0.94f, 0.58f, 1.0f, 1f);
                    _coreEmission = 0f;
                    _rimEmission = 2.95f;
                    _auraEmission = 1.55f;
                    _glowIntensity = 1.25f;
                    _baseLightIntensity = 1.35f * lightIntensityMult;
                    _lightRadius = 3.6f * Mathf.Clamp(_baseScale * 0.7f, 0.8f, 1.8f);
                    break;
            }
        }

        private void BuildHierarchy()
        {
            var riftObj = new GameObject("RiftCore");
            riftObj.transform.SetParent(transform, false);
            riftObj.transform.localScale = Vector3.one * _baseScale;

            _riftSr = riftObj.AddComponent<SpriteRenderer>();
            _riftSr.sprite = MagicFeedbackVfx.GetWhiteQuadSprite();
            _riftSr.sharedMaterial = MagicFeedbackVfx.GetPixelRiftMaterial();
            _riftSr.sortingOrder = _sortingOrder;

            Material particleMat = MagicFeedbackVfx.GetGlowParticleMaterial();
            Sprite crescentSprite = MagicFeedbackVfx.GetCrescentSprite();

            float[] speeds = { 135f, -175f, 95f };
            float[] mults = { 0.86f, 0.98f, 0.74f };
            for (int i = 0; i < 3; i++)
            {
                var wObj = new GameObject($"WispArc_{i}");
                wObj.transform.SetParent(transform, false);
                wObj.transform.localRotation = Quaternion.Euler(0f, 0f, i * 120f + Random.Range(-15f, 15f));
                float wScale = _baseScale * mults[i];
                wObj.transform.localScale = new Vector3(wScale, wScale, 1f);

                var wSr = wObj.AddComponent<SpriteRenderer>();
                wSr.sprite = crescentSprite;
                wSr.sharedMaterial = particleMat;
                wSr.color = _wispColor;
                wSr.sortingOrder = _sortingOrder + 1;

                _wisps.Add(new WispOrbit
                {
                    tr = wObj.transform,
                    sr = wSr,
                    speedDeg = speeds[i],
                    baseScale = wScale
                });
            }

            if (_baseLightIntensity > 0.02f)
            {
                _light2D = MagicFeedbackVfx.AttachPointLight2D(
                    gameObject,
                    _rimColor,
                    _lightRadius,
                    _baseLightIntensity,
                    out _lightIntensityProp,
                    out _lightColorProp);
            }
        }

        public void SetPalette(Color core, Color rim, Color aura, Color glow, float coreEmission = 0f, float rimEmission = 2.9f)
        {
            _coreColor = core;
            _rimColor = rim;
            _auraColor = aura;
            _glowColor = glow;
            _coreEmission = coreEmission;
            _rimEmission = rimEmission;
            _wispColor = Color.Lerp(rim, Color.white, 0.42f);
            _wispColor.a = 0.86f;
            _orbColor = Color.Lerp(rim, Color.white, 0.50f);

            if (_light2D != null && _lightColorProp != null)
            {
                try { _lightColorProp.SetValue(_light2D, rim, null); } catch { }
            }

            ApplyShaderProperties(_intensityScale);
        }

        public void SetIntensityScale(float intensity01)
        {
            _intensityScale = Mathf.Clamp01(intensity01);
            ApplyShaderProperties(_intensityScale);
        }

        public void SetVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_riftSr != null) _riftSr.enabled = visible;
            for (int i = 0; i < _wisps.Count; i++)
            {
                if (_wisps[i].sr != null) _wisps[i].sr.enabled = visible;
            }
            for (int i = 0; i < _orbs.Count; i++)
            {
                if (_orbs[i].sr != null) _orbs[i].sr.enabled = visible;
            }
            if (_light2D != null && _lightIntensityProp != null && !visible)
            {
                try { _lightIntensityProp.SetValue(_light2D, 0f, null); } catch { }
            }
        }

        private void BurstInitialOrbs(int count)
        {
            for (int i = 0; i < count; i++)
            {
                SpawnAmbientOrb(burstSpeedBoost: 2.2f);
            }
        }

        private void SpawnAmbientOrb(float burstSpeedBoost = 1.0f)
        {
            if (_orbs.Count >= 18) return;

            float angle = Random.Range(0f, Mathf.PI * 2f);
            float rad = _baseScale * Random.Range(0.22f, 0.44f);
            Vector3 offset = new Vector3(Mathf.Cos(angle) * rad, Mathf.Sin(angle) * rad * 1.15f, 0f);

            var go = new GameObject("RiftOrb");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = offset;

            bool mediumOrb = Random.value < 0.42f;
            float s = _baseScale * (mediumOrb ? Random.Range(0.085f, 0.14f) : Random.Range(0.032f, 0.065f));
            go.transform.localScale = new Vector3(s, s, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = mediumOrb ? MagicFeedbackVfx.GetSoftOrbSprite() : MagicFeedbackVfx.GetCircleSprite();
            sr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            sr.color = _orbColor;
            sr.sortingOrder = _sortingOrder + 2;
            sr.enabled = _isVisible;

            Vector2 outVel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (Random.Range(0.45f, 1.35f) * burstSpeedBoost);
            outVel.y += Random.Range(0.45f, 1.10f) * burstSpeedBoost;

            _orbs.Add(new FloatingOrb
            {
                obj = go,
                sr = sr,
                velocity = outVel,
                elapsed = 0f,
                lifetime = Random.Range(0.32f, 0.68f),
                startScale = s,
                baseColor = _orbColor
            });
        }

        private void ApplyShaderProperties(float mult)
        {
            if (_riftSr == null) return;
            _riftSr.GetPropertyBlock(_mpb);
            Color tint = Color.white;
            tint.a = mult;
            _mpb.SetColor(ColorId, tint);
            _mpb.SetColor(CoreColorId, _coreColor);
            _mpb.SetColor(RimColorId, _rimColor);
            _mpb.SetColor(AuraColorId, _auraColor);
            _mpb.SetColor(GlowColorId, _glowColor);
            _mpb.SetFloat(CoreEmissionId, _coreEmission * mult);
            _mpb.SetFloat(RimEmissionId, _rimEmission * (0.4f + 0.6f * mult));
            _mpb.SetFloat(AuraEmissionId, _auraEmission * mult);
            _mpb.SetFloat(GlowIntensityId, _glowIntensity * mult);
            _mpb.SetFloat(PixelDensityId, 34f);
            _mpb.SetFloat(FlowSpeedId, 1.75f);
            _mpb.SetFloat(UnscaledTimeId, _useUnscaledTime ? Time.unscaledTime : 0f);
            _riftSr.SetPropertyBlock(_mpb);
        }

        private void Update()
        {
            if (!_showInEthereal && EtherealSpell.IsPlayerEthereal)
            {
                SetVisible(false);
                return;
            }
            if (!_isVisible)
            {
                SetVisible(true);
            }

            float dt = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float tNow = _useUnscaledTime ? Time.unscaledTime : Time.time;
            _elapsed += dt;

            float lifeFade = 1f;
            float scaleAnim = 1f;
            if (_isBurst)
            {
                float progress = Mathf.Clamp01(_elapsed / _burstDuration);
                if (progress >= 1f)
                {
                    Destroy(gameObject);
                    return;
                }

                float open = Mathf.Clamp01(progress / 0.22f);
                float close = 1f - Mathf.Pow(progress, 2.2f);
                scaleAnim = Mathf.Lerp(0.45f, 1.18f, open) * Mathf.Lerp(1f, 0.72f, progress * progress);
                lifeFade = close;
            }

            if (_riftSr != null)
            {
                float breath = 1f + 0.045f * Mathf.Sin(tNow * 6.5f);
                _riftSr.transform.localScale = Vector3.one * (_baseScale * scaleAnim * breath);
                ApplyShaderProperties(lifeFade * _intensityScale);
            }

            for (int i = 0; i < _wisps.Count; i++)
            {
                WispOrbit w = _wisps[i];
                if (w.tr == null || w.sr == null) continue;
                w.tr.Rotate(0f, 0f, w.speedDeg * dt);
                float pulse = 1f + 0.06f * Mathf.Sin(tNow * 7f + i * 2f);
                w.tr.localScale = Vector3.one * (w.baseScale * scaleAnim * pulse);
                Color wc = _wispColor;
                wc.a = _wispColor.a * lifeFade * _intensityScale;
                w.sr.color = wc;
            }

            if (!_isBurst)
            {
                _orbSpawnTimer -= dt;
                if (_orbSpawnTimer <= 0f)
                {
                    _orbSpawnTimer = 0.07f;
                    SpawnAmbientOrb(1.0f);
                }
            }

            for (int i = _orbs.Count - 1; i >= 0; i--)
            {
                FloatingOrb orb = _orbs[i];
                if (orb.obj == null)
                {
                    _orbs.RemoveAt(i);
                    continue;
                }

                orb.elapsed += dt;
                float t = Mathf.Clamp01(orb.elapsed / orb.lifetime);
                orb.velocity *= Mathf.Exp(-2.2f * dt);
                orb.obj.transform.localPosition += (Vector3)(orb.velocity * dt);
                float s = Mathf.Lerp(orb.startScale, 0.005f, t * t);
                orb.obj.transform.localScale = new Vector3(s, s, 1f);

                Color oc = orb.baseColor;
                oc.a = (1f - t * t) * _intensityScale;
                orb.sr.color = oc;

                if (t >= 1f)
                {
                    Destroy(orb.obj);
                    _orbs.RemoveAt(i);
                }
            }

            if (_light2D != null && _lightIntensityProp != null)
            {
                float flicker = 0.88f + 0.12f * Mathf.Sin(tNow * 14f);
                float val = _baseLightIntensity * lifeFade * _intensityScale * flicker;
                try { _lightIntensityProp.SetValue(_light2D, val, null); } catch { }
            }
        }
    }
}
