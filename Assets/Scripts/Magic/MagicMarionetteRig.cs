// Assets/Scripts/Magic/MagicMarionetteRig.cs
using UnityEngine;
using Combat.Common;

namespace Magic
{
    /// <summary>
    /// Уникальный стиль для "Нити захвата" (по референсу):
    /// при попадании иглы из точки удара вверх выстреливают 4 нити и разворачивают
    /// над врагом парящую марионеточную крестовину-держатель.
    /// </summary>
    [DisallowMultipleComponent]
    public class MagicMarionetteRig : MonoBehaviour
    {
        private const int StringSegments = 6;
        private const int StringCount = 4;
        private const float DeployDuration = 0.18f;

        private static Sprite _crossbarSprite;

        private static readonly int EmissionId = Shader.PropertyToID("_Emission");
        private static readonly int CoreWhitenessId = Shader.PropertyToID("_CoreWhiteness");

        private static readonly Vector2[] BarLocalAnchors =
        {
            new Vector2(-0.56f, -0.02f),
            new Vector2(-0.07f, -0.04f),
            new Vector2( 0.08f, -0.04f),
            new Vector2( 0.56f, -0.02f)
        };

        private static readonly Color RelaxedBarColor = new Color(0.95f, 0.90f, 0.80f, 1.00f);
        private static readonly Color TautBarColor = new Color(1.00f, 0.95f, 0.68f, 1.00f);
        private static readonly Color RelaxedStringColor = new Color(0.95f, 0.92f, 0.85f, 0.84f);
        private static readonly Color TautStringColor = new Color(1.00f, 0.95f, 0.70f, 0.98f);

        private ICombatEntity2D _entity;
        private Collider2D _col;
        private int _sortingOrder = 113;

        private Transform _barTr;
        private SpriteRenderer _barSr;
        private MaterialPropertyBlock _barMpb;
        private readonly LineRenderer[] _strings = new LineRenderer[StringCount];

        private bool _isDetaching;
        private float _detachElapsed;
        private Vector2 _detachPullDir;
        private Bounds _lastBounds;
        private Vector2 _hitLocalOffset;
        private float _deployElapsed;
        private float _elapsed;
        private bool _isVisible = true;
        private float _phase;

        private Vector3 HitWorldPos => _lastBounds.center + (Vector3)_hitLocalOffset;

        public Vector3 ControlBarCenter
        {
            get
            {
                Vector3 barPos = _barTr != null ? _barTr.position : transform.position;
                if (_isDetaching || _deployElapsed >= DeployDuration)
                {
                    return barPos;
                }
                float move01 = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_deployElapsed - 0.04f) / 0.14f));
                return Vector3.Lerp(HitWorldPos, barPos, move01);
            }
        }

        public static MagicMarionetteRig CreatePersistent(
            ICombatEntity2D entity,
            Collider2D col,
            Vector2 hitPoint,
            int sortingOrder = 113)
        {
            var go = new GameObject("MagicMarionetteRig");
            go.transform.position = Vector3.zero;
            var rig = go.AddComponent<MagicMarionetteRig>();
            rig.Init(entity, col, hitPoint, sortingOrder);
            return rig;
        }

        private void Init(ICombatEntity2D entity, Collider2D col, Vector2 hitPoint, int sortingOrder)
        {
            EnsureSprites();
            _entity = entity;
            _col = col != null ? col : (entity != null && entity.gameObject != null ? entity.gameObject.GetComponent<Collider2D>() : null);
            _sortingOrder = sortingOrder;
            _phase = Random.Range(0f, Mathf.PI * 2f);
            _deployElapsed = 0f;

            _barMpb = new MaterialPropertyBlock();
            _barMpb.SetFloat(EmissionId, 1.18f);
            _barMpb.SetFloat(CoreWhitenessId, 0.05f);

            var barObj = new GameObject("MarionetteCrossbar");
            barObj.transform.SetParent(transform, false);
            barObj.transform.localScale = new Vector3(0.18f, 0.55f, 1f);
            _barTr = barObj.transform;

            _barSr = barObj.AddComponent<SpriteRenderer>();
            _barSr.sprite = _crossbarSprite;
            _barSr.sharedMaterial = MagicFeedbackVfx.GetGlowParticleMaterial();
            _barSr.color = new Color(RelaxedBarColor.r, RelaxedBarColor.g, RelaxedBarColor.b, 0f);
            _barSr.sortingOrder = _sortingOrder + 1;
            _barSr.SetPropertyBlock(_barMpb);

            Material unlitMat = MagicFeedbackVfx.GetUnlitMaterial();
            for (int i = 0; i < StringCount; i++)
            {
                var sObj = new GameObject($"MarionetteString_{i}");
                sObj.transform.SetParent(transform, false);
                var lr = sObj.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = StringSegments;
                lr.sharedMaterial = unlitMat;
                lr.startWidth = 0.022f;
                lr.endWidth = 0.022f;
                lr.startColor = RelaxedStringColor;
                lr.endColor = RelaxedStringColor;
                lr.sortingOrder = _sortingOrder;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                _strings[i] = lr;
            }

            CaptureEntityBounds();
            Vector2 delta = hitPoint - (Vector2)_lastBounds.center;
            float maxX = Mathf.Max(0.25f, _lastBounds.extents.x * 1.25f);
            float maxY = Mathf.Max(0.35f, _lastBounds.extents.y * 1.25f);
            _hitLocalOffset = new Vector2(Mathf.Clamp(delta.x, -maxX, maxX), Mathf.Clamp(delta.y, -maxY, maxY));

            UpdateRig(transform.position, 0f, false);
        }

        public void UpdateRig(Vector3 playerPos, float tension, bool nearExpiry)
        {
            if (_isDetaching) return;

            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_deployElapsed < DeployDuration)
            {
                _deployElapsed = Mathf.Min(DeployDuration, _deployElapsed + dt);
            }

            bool hidden = EtherealSpell.IsPlayerEthereal ||
                          _entity == null ||
                          _entity.gameObject == null ||
                          !_entity.gameObject.activeInHierarchy ||
                          _entity.IsDead;

            SetVisible(!hidden);
            if (hidden) return;

            CaptureEntityBounds();

            float t = Mathf.Clamp01(tension);
            float topY = _lastBounds.max.y;
            float cx = _lastBounds.center.x;
            float halfW = Mathf.Max(0.32f, _lastBounds.extents.x);
            float halfH = Mathf.Max(0.45f, _lastBounds.extents.y);

            float stringShoot01 = Mathf.Clamp01(_deployElapsed / 0.12f);
            float stringShootEase = 1f - Mathf.Pow(1f - stringShoot01, 3f);

            float barReveal01 = Mathf.Clamp01((_deployElapsed - 0.06f) / 0.12f);
            float barEase = 1f - Mathf.Pow(1f - barReveal01, 2.5f);
            float barOvershoot = Mathf.Sin(barReveal01 * Mathf.PI) * 0.08f;
            float barScaleX = barReveal01 < 1f ? (Mathf.Lerp(0.18f, 1.0f, barEase) + barOvershoot) : 1.0f;
            float barScaleY = barReveal01 < 1f ? Mathf.Lerp(0.55f, 1.0f, barEase) : 1.0f;
            float barRiseOffset = barReveal01 < 1f ? (-0.24f * (1f - barEase)) : 0f;
            float barRevealAlpha = barReveal01 < 1f ? Mathf.Clamp01(barReveal01 * 1.4f) : 1f;

            float swayAngle = 7.0f * Mathf.Sin(_elapsed * 2.4f + _phase);
            float pullDirX = Mathf.Abs(playerPos.x - cx) > 0.05f ? Mathf.Sign(playerPos.x - cx) : 1f;
            float tiltAngle = Mathf.Lerp(swayAngle, pullDirX * -22.0f, t);

            float hoverOffsetY = Mathf.Lerp(0.05f * Mathf.Sin(_elapsed * 3.1f + _phase), 0.14f, t);
            float vibX = t > 0.08f ? Mathf.Sin(_elapsed * 52f + _phase) * 0.025f * t : 0f;
            float vibY = t > 0.08f ? Mathf.Cos(_elapsed * 58f + _phase) * 0.020f * t : 0f;

            if (_barTr != null)
            {
                _barTr.position = new Vector3(cx + vibX, topY + 0.92f + hoverOffsetY + vibY + barRiseOffset, 0f);
                _barTr.rotation = Quaternion.Euler(0f, 0f, tiltAngle);
                _barTr.localScale = new Vector3(barScaleX, barScaleY, 1f);
            }

            float blink = nearExpiry && t <= 0.01f ? (0.45f + 0.55f * Mathf.Sin(_elapsed * 14f)) : 1f;

            if (_barSr != null)
            {
                Color barCol = Color.Lerp(RelaxedBarColor, TautBarColor, t);
                barCol.a *= blink * barRevealAlpha;
                _barSr.color = barCol;

                if (_barMpb != null)
                {
                    _barMpb.SetFloat(EmissionId, Mathf.Lerp(1.18f, 1.75f, t));
                    _barMpb.SetFloat(CoreWhitenessId, Mathf.Lerp(0.05f, 0.22f, t));
                    _barSr.SetPropertyBlock(_barMpb);
                }
            }

            Vector3[] bodyTargets =
            {
                new Vector3(cx - halfW * 0.58f, _lastBounds.center.y + halfH * 0.12f, 0f),
                new Vector3(cx - halfW * 0.12f, topY - halfH * 0.22f, 0f),
                new Vector3(cx + halfW * 0.14f, _lastBounds.center.y - halfH * 0.10f, 0f),
                new Vector3(cx + halfW * 0.58f, _lastBounds.center.y + halfH * 0.12f, 0f)
            };

            UpdateStringsGeometry(bodyTargets, t, blink, stringShootEase);
        }

        public void DetachAndFade(Vector2 pullDir)
        {
            if (_isDetaching) return;
            _isDetaching = true;
            _detachElapsed = 0f;
            _detachPullDir = pullDir.sqrMagnitude > 0.001f ? pullDir.normalized : Vector2.left;
            SetVisible(true);
        }

        private void Update()
        {
            if (!_isDetaching) return;

            float dt = Time.deltaTime;
            _detachElapsed += dt;
            const float fadeDur = 0.26f;
            float k = Mathf.Clamp01(_detachElapsed / fadeDur);
            float alpha = 1f - k;

            if (_barTr != null)
            {
                Vector3 jerk = new Vector3(_detachPullDir.x * 1.4f, 0.65f, 0f) * dt * (1f - k);
                _barTr.position += jerk;
                float jerkTilt = Mathf.Sign(_detachPullDir.x != 0f ? _detachPullDir.x : 1f) * -28f;
                _barTr.rotation = Quaternion.Euler(0f, 0f, jerkTilt);
                _barTr.localScale = Vector3.one;
            }

            if (_barSr != null)
            {
                Color c = TautBarColor;
                c.a = alpha;
                _barSr.color = c;
            }

            float halfW = Mathf.Max(0.32f, _lastBounds.extents.x);
            float halfH = Mathf.Max(0.45f, _lastBounds.extents.y);
            float cx = _lastBounds.center.x;
            float topY = _lastBounds.max.y;

            Vector3[] bodyTargets =
            {
                new Vector3(cx - halfW * 0.58f, _lastBounds.center.y + halfH * 0.12f, 0f),
                new Vector3(cx - halfW * 0.12f, topY - halfH * 0.22f, 0f),
                new Vector3(cx + halfW * 0.14f, _lastBounds.center.y - halfH * 0.10f, 0f),
                new Vector3(cx + halfW * 0.58f, _lastBounds.center.y + halfH * 0.12f, 0f)
            };

            UpdateStringsGeometry(bodyTargets, 1f, alpha, 1f);

            if (_detachElapsed >= fadeDur)
            {
                Destroy(gameObject);
            }
        }

        private void CaptureEntityBounds()
        {
            if (_entity == null || _entity.gameObject == null) return;
            if (_col != null)
            {
                _lastBounds = _col.bounds;
            }
            else
            {
                Vector3 pos = _entity.transform.position + Vector3.up * 0.55f;
                _lastBounds = new Bounds(pos, new Vector3(0.75f, 1.15f, 0f));
            }
        }

        private void UpdateStringsGeometry(Vector3[] bodyTargets, float tension, float alphaMult, float stringShootEase)
        {
            if (_barTr == null) return;

            float width = Mathf.Lerp(0.022f, 0.032f, tension);
            Color sCol = Color.Lerp(RelaxedStringColor, TautStringColor, tension);
            sCol.a *= alphaMult;
            float slackAmp = (1f - tension) * 0.045f * stringShootEase;

            Vector3 hitOrigin = HitWorldPos;
            hitOrigin.z = 0f;

            for (int i = 0; i < StringCount; i++)
            {
                LineRenderer lr = _strings[i];
                if (lr == null) continue;

                lr.startWidth = width;
                lr.endWidth = width;
                lr.startColor = sCol;
                lr.endColor = sCol;

                Vector3 topWorld = _barTr.TransformPoint(new Vector3(BarLocalAnchors[i].x, BarLocalAnchors[i].y, 0f));
                Vector3 botWorld = bodyTargets[i];
                topWorld.z = 0f;
                botWorld.z = 0f;

                if (stringShootEase < 0.999f)
                {
                    botWorld = Vector3.Lerp(hitOrigin, botWorld, stringShootEase);
                    topWorld = Vector3.Lerp(hitOrigin, topWorld, stringShootEase);
                }

                float sideSign = (i < 2) ? -1f : 1f;
                for (int p = 0; p < StringSegments; p++)
                {
                    float u = p / (float)(StringSegments - 1);
                    Vector3 pt = Vector3.Lerp(topWorld, botWorld, u);
                    if (slackAmp > 0.001f)
                    {
                        pt.x += Mathf.Sin(u * Mathf.PI) * slackAmp * sideSign;
                    }
                    else if (tension > 0.15f && p > 0 && p < StringSegments - 1)
                    {
                        pt.x += Mathf.Sin(_elapsed * 55f + i * 1.4f + p) * 0.012f * tension;
                    }
                    lr.SetPosition(p, pt);
                }
            }
        }

        private void SetVisible(bool visible)
        {
            if (_isVisible == visible) return;
            _isVisible = visible;
            if (_barSr != null) _barSr.enabled = visible;
            for (int i = 0; i < StringCount; i++)
            {
                if (_strings[i] != null) _strings[i].enabled = visible;
            }
        }

        private static void EnsureSprites()
        {
            if (_crossbarSprite == null) _crossbarSprite = CreateCrossbarSprite();
        }

        private static Sprite CreateCrossbarSprite()
        {
            const int w = 64;
            const int h = 24;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color woodLight = new Color(0.95f, 0.88f, 0.72f, 1f);
            Color woodMid = new Color(0.80f, 0.70f, 0.52f, 1f);
            Color woodDark = new Color(0.45f, 0.36f, 0.24f, 1f);
            Color knotCol = new Color(1.00f, 0.96f, 0.88f, 1f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    tex.SetPixel(x, y, clear);
                }
            }

            // Главная слегка наклонная в перспективе горизонтальная перекладина (x: 4..59, y: ~9..13)
            for (int x = 4; x <= 59; x++)
            {
                float u = (x - 4f) / 55f;
                int centerY = Mathf.RoundToInt(Mathf.Lerp(11.4f, 9.6f, u));
                for (int dy = -2; dy <= 2; dy++)
                {
                    int py = centerY + dy;
                    if (py < 0 || py >= h) continue;
                    Color c = dy >= 1 ? woodLight : (dy >= 0 ? woodMid : woodDark);
                    if (x == 4 || x == 59) c = woodDark;
                    tex.SetPixel(x, py, c);
                }
            }

            // Короткая центральная поперечная перемычка в перспективе 3/4 (как на фото-референсе)
            for (int i = 0; i <= 7; i++)
            {
                int px = 31 + Mathf.RoundToInt(i * 0.45f);
                int py = 10 + i;
                for (int dx = -1; dx <= 2; dx++)
                {
                    int xx = px + dx;
                    if (xx < 0 || xx >= w || py < 0 || py >= h) continue;
                    Color c = dx <= 0 ? woodLight : (dx == 1 ? woodMid : woodDark);
                    tex.SetPixel(xx, py, c);
                }
            }

            // Узелки крепления нитей (левый край, центр-лев, центр-прав, правый край)
            int[] knotXs = { 6, 28, 35, 57 };
            for (int k = 0; k < knotXs.Length; k++)
            {
                int kx = knotXs[k];
                float u = (kx - 4f) / 55f;
                int ky = Mathf.RoundToInt(Mathf.Lerp(11.4f, 9.6f, u));
                for (int dy = -2; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = kx + dx;
                        int yy = ky + dy;
                        if (xx >= 0 && xx < w && yy >= 0 && yy < h)
                        {
                            tex.SetPixel(xx, yy, knotCol);
                        }
                    }
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.46f), 42f);
        }
    }
}
