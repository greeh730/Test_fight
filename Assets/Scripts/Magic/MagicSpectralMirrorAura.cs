// Assets/Scripts/Magic/MagicSpectralMirrorAura.cs
using System.Reflection;
using UnityEngine;
using Combat.Common;

namespace Magic
{
    /// <summary>
    /// Уникальный эзотерический стиль для "Связи душ":
    /// "Спектральное отражение / Зеркальная аура" — плоская светящаяся зеркальная гладь
    /// под ногами цели; при активной связи в ней перевёрнуто вниз головой отражается
    /// связанный напарник, а при выборе целей (ПКМ) на полу видны лишь пустые зеркала.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicSpectralMirrorAura : MonoBehaviour
    {
        private static Sprite _mirrorSurfaceSprite;
        private static Sprite _fallbackSilhouetteSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");
        private static readonly int AccentColorId = Shader.PropertyToID("_AccentColor");
        private static readonly int MirrorPlaneYId = Shader.PropertyToID("_MirrorPlaneY");
        private static readonly int ReflectionDepthId = Shader.PropertyToID("_ReflectionDepth");
        private static readonly int RippleAmpId = Shader.PropertyToID("_RippleAmp");
        private static readonly int FlashId = Shader.PropertyToID("_Flash");
        private static readonly int UnscaledTimeId = Shader.PropertyToID("_UnscaledTime");

        private ICombatEntity2D _hostEntity;
        private Collider2D _hostCol;
        private SpriteRenderer _hostSr;

        private ICombatEntity2D _reflectedEntity;
        private Collider2D _reflectedCol;
        private SpriteRenderer _reflectedSr;

        private Transform _mirrorPlaneTr;
        private SpriteRenderer _mirrorPlaneSr;
        private MaterialPropertyBlock _planeMpb;

        private Transform _reflectionTr;
        private SpriteRenderer _reflectionSr;
        private MaterialPropertyBlock _reflMpb;

        private Component _light2D;
        private PropertyInfo _lightIntensityProp;
        private PropertyInfo _lightColorProp;

        private Color _primaryColor = new Color(0.55f, 0.90f, 1.00f, 0.72f);
        private Color _accentColor = new Color(0.84f, 0.50f, 1.00f, 0.85f);
        private float _intensity01 = 1f;
        private float _shimmerMult = 1f;
        private int _fallbackSortingOrder = 110;
        private bool _useUnscaledTime;
        private bool _showInEthereal;
        private bool _isVisible = true;
        private float _baseLightIntensity = 0.40f;
        private float _phaseOffset;

        private float _elapsed;
        private float _echoTimer;
        private const float EchoDuration = 0.34f;

        private static readonly Color EchoGoldColor = new Color(1.00f, 0.94f, 0.72f, 0.95f);

        public Vector3 MirrorCenter { get; private set; }

        public static MagicSpectralMirrorAura CreatePersistent(
            ICombatEntity2D hostEntity,
            ICombatEntity2D reflectedEntity,
            Transform parent,
            Color primaryColor,
            Color accentColor,
            int fallbackSortingOrder = 110,
            bool useUnscaledTime = false,
            float lightIntensityMult = 0.5f,
            bool showInEthereal = false)
        {
            var go = new GameObject("MagicSpectralMirrorAura");
            if (parent != null) go.transform.SetParent(parent, false);
            Vector3 startPos = hostEntity != null && hostEntity.gameObject != null
                ? hostEntity.transform.position
                : Vector3.zero;
            go.transform.position = Vector3.zero;

            var aura = go.AddComponent<MagicSpectralMirrorAura>();
            aura.MirrorCenter = new Vector3(startPos.x, startPos.y, 0f);
            aura.Init(hostEntity, reflectedEntity, primaryColor, accentColor, fallbackSortingOrder, useUnscaledTime, lightIntensityMult, showInEthereal);
            return aura;
        }

        private void Init(
            ICombatEntity2D hostEntity,
            ICombatEntity2D reflectedEntity,
            Color primaryColor,
            Color accentColor,
            int fallbackSortingOrder,
            bool useUnscaledTime,
            float lightIntensityMult,
            bool showInEthereal)
        {
            EnsureSprites();
            _hostEntity = hostEntity;
            _hostCol = hostEntity != null && hostEntity.gameObject != null
                ? hostEntity.gameObject.GetComponent<Collider2D>()
                : null;
            _reflectedEntity = reflectedEntity;
            _reflectedCol = reflectedEntity != null && reflectedEntity.gameObject != null
                ? reflectedEntity.gameObject.GetComponent<Collider2D>()
                : null;

            _primaryColor = primaryColor;
            _accentColor = accentColor;
            _fallbackSortingOrder = fallbackSortingOrder;
            _useUnscaledTime = useUnscaledTime;
            _showInEthereal = showInEthereal;
            _baseLightIntensity = 0.40f * Mathf.Max(0f, lightIntensityMult);
            _phaseOffset = Random.Range(0f, Mathf.PI * 2f);

            _planeMpb = new MaterialPropertyBlock();
            _planeMpb.SetFloat(EmissionId, 1.65f);
            _planeMpb.SetFloat(CoreWhitenessId, 0.20f);

            _reflMpb = new MaterialPropertyBlock();

            _hostSr = FindBodySpriteRenderer(_hostEntity);
            _reflectedSr = FindBodySpriteRenderer(_reflectedEntity);
            int baseOrder = _hostSr != null ? _hostSr.sortingOrder : _fallbackSortingOrder;
            int surfaceOrder = Mathf.Max(baseOrder, 10) + 1;

            // 1. Плоская светящаяся зеркальная гладь под ногами цели-хоста
            var planeObj = new GameObject("MirrorPoolSurface");
            planeObj.transform.SetParent(transform, false);
            _mirrorPlaneTr = planeObj.transform;
            _mirrorPlaneSr = planeObj.AddComponent<SpriteRenderer>();
            _mirrorPlaneSr.sprite = _mirrorSurfaceSprite;
            _mirrorPlaneSr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            _mirrorPlaneSr.sortingOrder = surfaceOrder;
            _mirrorPlaneSr.color = _primaryColor;
            _mirrorPlaneSr.SetPropertyBlock(_planeMpb);

            // 2. Перевёрнутое вниз головой спектральное отражение связанного напарника
            var reflObj = new GameObject("UpsideDownReflection");
            reflObj.transform.SetParent(transform, false);
            _reflectionTr = reflObj.transform;
            _reflectionSr = reflObj.AddComponent<SpriteRenderer>();
            _reflectionSr.sharedMaterial = MagicFeedbackVfx.GetMirrorReflectionMaterial();
            _reflectionSr.sortingOrder = surfaceOrder + 1;
            _reflectionSr.color = _primaryColor;
            _reflectionSr.SetPropertyBlock(_reflMpb);

            if (_baseLightIntensity > 0.02f)
            {
                _light2D = MagicFeedbackVfx.AttachPointLight2D(
                    planeObj,
                    Color.Lerp(_primaryColor, _accentColor, 0.5f),
                    2.2f,
                    _baseLightIntensity,
                    out _lightIntensityProp,
                    out _lightColorProp);
            }

            SyncVisualFrame();
        }

        public void SetReflectedEntity(ICombatEntity2D reflectedEntity)
        {
            _reflectedEntity = reflectedEntity;
            _reflectedCol = reflectedEntity != null && reflectedEntity.gameObject != null
                ? reflectedEntity.gameObject.GetComponent<Collider2D>()
                : null;
            _reflectedSr = FindBodySpriteRenderer(_reflectedEntity);
        }

        public void SetPalette(Color primaryColor, Color accentColor, float intensity01 = 1f, float shimmerMult = 1f)
        {
            _primaryColor = primaryColor;
            _accentColor = accentColor;
            _intensity01 = Mathf.Clamp(intensity01, 0f, 1.5f);
            _shimmerMult = Mathf.Clamp(shimmerMult, 0.5f, 2.0f);

            if (_light2D != null && _lightColorProp != null)
            {
                try { _lightColorProp.SetValue(_light2D, Color.Lerp(primaryColor, accentColor, 0.5f), null); } catch { }
            }
        }

        public void TriggerEchoFlash(float dirSign = 1f)
        {
            _echoTimer = EchoDuration;
        }

        private void SetRenderersVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_mirrorPlaneSr != null) _mirrorPlaneSr.enabled = visible;
            if (_reflectionSr != null) _reflectionSr.enabled = visible;
            if (_light2D != null && _lightIntensityProp != null && !visible)
            {
                try { _lightIntensityProp.SetValue(_light2D, 0f, null); } catch { }
            }
        }

        private void LateUpdate()
        {
            float dt = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            _elapsed += dt;
            if (_echoTimer > 0f)
            {
                _echoTimer = Mathf.Max(0f, _echoTimer - dt);
            }

            bool hidden = (!_showInEthereal && EtherealSpell.IsPlayerEthereal) ||
                          _hostEntity == null ||
                          _hostEntity.gameObject == null ||
                          !_hostEntity.gameObject.activeInHierarchy ||
                          _hostEntity.IsDead;

            SetRenderersVisible(!hidden);
            if (hidden) return;

            SyncVisualFrame();
        }

        private void SyncVisualFrame()
        {
            if (_hostEntity == null || _hostEntity.gameObject == null) return;

            if (_hostSr == null || !_hostSr.enabled || _hostSr.sprite == null)
            {
                _hostSr = FindBodySpriteRenderer(_hostEntity);
            }
            if (_hostCol == null)
            {
                _hostCol = _hostEntity.gameObject.GetComponent<Collider2D>();
            }

            float echo01 = EchoDuration > 0.001f ? Mathf.Clamp01(_echoTimer / EchoDuration) : 0f;
            float breath = 0.5f + 0.5f * Mathf.Sin(_elapsed * 2.6f + _phaseOffset);

            Bounds hostBounds;
            if (_hostCol != null)
            {
                hostBounds = _hostCol.bounds;
            }
            else if (_hostSr != null)
            {
                hostBounds = _hostSr.bounds;
            }
            else
            {
                hostBounds = new Bounds(_hostEntity.transform.position + Vector3.up * 0.65f, new Vector3(0.85f, 1.3f, 0f));
            }

            float centerX = hostBounds.center.x;
            float mirrorPlaneY = _hostCol != null
                ? _hostCol.bounds.min.y
                : (_hostSr != null ? _hostSr.bounds.min.y : _hostEntity.transform.position.y);
            float poolWidth = Mathf.Max(1.05f, hostBounds.size.x * 1.45f) * Mathf.Lerp(0.96f, 1.06f, breath) * (1f + echo01 * 0.22f);

            MirrorCenter = new Vector3(centerX, mirrorPlaneY, 0f);

            transform.position = Vector3.zero;
            transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            int sortLayerId = _hostSr != null ? _hostSr.sortingLayerID : 0;
            int baseOrder = _hostSr != null ? _hostSr.sortingOrder : _fallbackSortingOrder;
            int surfaceOrder = Mathf.Max(baseOrder, 10) + 1;

            // 1. Плоская эзотерическая зеркальная гладь под ногами цели
            if (_mirrorPlaneTr != null && _mirrorPlaneSr != null)
            {
                _mirrorPlaneTr.position = MirrorCenter;
                _mirrorPlaneTr.rotation = Quaternion.identity;
                _mirrorPlaneTr.localScale = new Vector3(poolWidth, 0.85f + echo01 * 0.20f, 1f);
                _mirrorPlaneSr.sortingLayerID = sortLayerId;
                _mirrorPlaneSr.sortingOrder = surfaceOrder;

                Color planeCol = Color.Lerp(_primaryColor, _accentColor, 0.35f);
                planeCol = Color.Lerp(planeCol, EchoGoldColor, echo01 * 0.85f);
                planeCol.a = Mathf.Clamp01(Mathf.Lerp(0.75f, 0.96f, breath) * _intensity01 + echo01 * 0.25f);
                _mirrorPlaneSr.color = planeCol;

                if (_planeMpb != null)
                {
                    _planeMpb.SetFloat(EmissionId, Mathf.Lerp(1.65f, 2.35f, echo01) * Mathf.Lerp(0.85f, 1.15f, _shimmerMult - 0.5f));
                    _planeMpb.SetFloat(CoreWhitenessId, Mathf.Lerp(0.20f, 0.38f, echo01));
                    _mirrorPlaneSr.SetPropertyBlock(_planeMpb);
                }
            }

            // 2. Перевёрнутое вниз головой отражение связанного напарника (или пустое зеркало, если напарника нет)
            if (_reflectionTr != null && _reflectionSr != null)
            {
                bool hasPartner = _reflectedEntity != null &&
                                  _reflectedEntity.gameObject != null &&
                                  _reflectedEntity.gameObject.activeInHierarchy &&
                                  !_reflectedEntity.IsDead;

                if (!hasPartner)
                {
                    _reflectionSr.enabled = false;
                }
                else
                {
                    _reflectionSr.enabled = _isVisible;

                    if (_reflectedSr == null || !_reflectedSr.enabled || _reflectedSr.sprite == null)
                    {
                        _reflectedSr = FindBodySpriteRenderer(_reflectedEntity);
                    }
                    if (_reflectedCol == null)
                    {
                        _reflectedCol = _reflectedEntity.gameObject.GetComponent<Collider2D>();
                    }

                    const float verticalForeshorten = 0.88f;
                    float reflectedBodyHeight = 1.3f;

                    if (_reflectedSr != null && _reflectedSr.sprite != null)
                    {
                        Vector3 srcPos = _reflectedSr.transform.position;
                        Vector3 srcLossyScale = _reflectedSr.transform.lossyScale;
                        float srcEulerZ = _reflectedSr.transform.eulerAngles.z;

                        float srcFeetY = _reflectedCol != null ? _reflectedCol.bounds.min.y : _reflectedSr.bounds.min.y;
                        float srcPivotAboveFeet = srcPos.y - srcFeetY;
                        float srcCenterX = _reflectedCol != null ? _reflectedCol.bounds.center.x : _reflectedSr.bounds.center.x;
                        float srcPivotOffsetX = srcPos.x - srcCenterX;
                        reflectedBodyHeight = _reflectedCol != null ? _reflectedCol.bounds.size.y : _reflectedSr.bounds.size.y;

                        _reflectionTr.position = new Vector3(centerX + srcPivotOffsetX, mirrorPlaneY - srcPivotAboveFeet * verticalForeshorten, 0f);
                        _reflectionTr.localScale = new Vector3(srcLossyScale.x, -srcLossyScale.y * verticalForeshorten, 1f);
                        _reflectionTr.rotation = Quaternion.Euler(0f, 0f, -srcEulerZ);

                        _reflectionSr.sprite = _reflectedSr.sprite;
                        _reflectionSr.flipX = _reflectedSr.flipX;
                        _reflectionSr.flipY = _reflectedSr.flipY;
                    }
                    else
                    {
                        Bounds refBounds = _reflectedCol != null
                            ? _reflectedCol.bounds
                            : new Bounds(_reflectedEntity.transform.position + Vector3.up * 0.65f, new Vector3(0.85f, 1.3f, 0f));
                        reflectedBodyHeight = Mathf.Max(0.8f, refBounds.size.y);

                        _reflectionTr.position = new Vector3(centerX, mirrorPlaneY - reflectedBodyHeight * verticalForeshorten * 0.5f, 0f);
                        _reflectionTr.localScale = new Vector3(Mathf.Max(0.7f, refBounds.size.x), -reflectedBodyHeight * verticalForeshorten, 1f);
                        _reflectionTr.rotation = Quaternion.identity;

                        _reflectionSr.sprite = _fallbackSilhouetteSprite;
                        _reflectionSr.flipX = false;
                        _reflectionSr.flipY = false;
                    }

                    _reflectionSr.sortingLayerID = sortLayerId;
                    _reflectionSr.sortingOrder = surfaceOrder + 1;

                    Color reflCol = _primaryColor;
                    reflCol.a = Mathf.Clamp01(0.72f * _intensity01 + echo01 * 0.25f);
                    _reflectionSr.color = reflCol;

                    if (_reflMpb != null)
                    {
                        _reflectionSr.GetPropertyBlock(_reflMpb);
                        _reflMpb.SetColor(AccentColorId, _accentColor);
                        _reflMpb.SetFloat(EmissionId, Mathf.Lerp(1.65f, 2.25f, echo01));
                        _reflMpb.SetFloat(MirrorPlaneYId, mirrorPlaneY + 0.02f);
                        _reflMpb.SetFloat(ReflectionDepthId, Mathf.Max(0.8f, reflectedBodyHeight * verticalForeshorten));
                        _reflMpb.SetFloat(RippleAmpId, 0.008f * _shimmerMult);
                        _reflMpb.SetFloat(FlashId, echo01);
                        _reflMpb.SetFloat(UnscaledTimeId, _elapsed);
                        _reflectionSr.SetPropertyBlock(_reflMpb);
                    }
                }
            }

            if (_light2D != null && _lightIntensityProp != null)
            {
                float lightVal = _baseLightIntensity * _intensity01 * (1f + echo01 * 0.85f);
                try { _lightIntensityProp.SetValue(_light2D, lightVal, null); } catch { }
            }
        }

        private static SpriteRenderer FindBodySpriteRenderer(ICombatEntity2D entity)
        {
            if (entity == null || entity.gameObject == null) return null;

            var own = entity.gameObject.GetComponent<SpriteRenderer>();
            if (own != null && own.sprite != null) return own;

            var childRenderers = entity.gameObject.GetComponentsInChildren<SpriteRenderer>(false);
            for (int i = 0; i < childRenderers.Length; i++)
            {
                SpriteRenderer sr = childRenderers[i];
                if (sr != null && sr.enabled && sr.sprite != null && sr.sortingOrder < 50)
                {
                    return sr;
                }
            }
            return own;
        }

        private static void EnsureSprites()
        {
            if (_mirrorSurfaceSprite == null) _mirrorSurfaceSprite = CreateMirrorSurfaceSprite();
            if (_fallbackSilhouetteSprite == null) _fallbackSilhouetteSprite = CreateFallbackSilhouetteSprite();
        }

        private static Sprite CreateMirrorSurfaceSprite()
        {
            const int w = 64;
            const int h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float hx = (w - 1) * 0.5f;
            float hy = (h - 1) * 0.5f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - hx) / (hx * 0.94f);
                    float ny = (y - hy) / (hy * 0.82f);
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    float a = 0f;
                    if (r <= 1.0f)
                    {
                        bool rim = r >= 0.80f;
                        bool horizonGlint = Mathf.Abs(ny) <= 0.16f && Mathf.Abs(nx) <= 0.86f;
                        if (rim)
                        {
                            a = 0.96f;
                        }
                        else if (horizonGlint)
                        {
                            a = 0.62f * (1f - Mathf.Abs(nx) * 0.35f);
                        }
                        else
                        {
                            a = 0.22f * (1f - r * 0.45f);
                        }
                    }

                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 36f);
        }

        private static Sprite CreateFallbackSilhouetteSprite()
        {
            const int w = 24;
            const int h = 36;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            float hx = (w - 1) * 0.5f;
            float hy = (h - 1) * 0.5f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float nx = (x - hx) / hx;
                    float ny = (y - hy) / hy;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = d <= 0.95f ? Mathf.Clamp01(1f - d * 0.85f) : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 28f);
        }
    }
}
