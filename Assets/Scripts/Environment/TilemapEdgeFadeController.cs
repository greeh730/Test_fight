using UnityEngine;
using UnityEngine.Tilemaps;

namespace Combat.Environment
{
    /// <summary>
    /// Автоматически помечает внешние границы тайлмапа (стороны, где нет ни тайлов этого слоя, ни фоновых тайлов)
    /// и передаёт маску в шейдер Custom/TilemapSolidEdgeFade для плавного ухода в темноту.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
    public class TilemapEdgeFadeController : MonoBehaviour
    {
        [Tooltip("Фоновый Tilemap, чтобы отличать внутреннее пространство комнаты от внешней пустоты.")]
        [SerializeField] private Tilemap backgroundTilemap;

        public Tilemap BackgroundTilemap => backgroundTilemap;

        [Tooltip("С какой доли тайла от внешнего края начинается затемнение (0.5 = ровно с половины тайла).")]
        [Range(0.05f, 1.0f)]
        [SerializeField] private float fadeStart = 0.5f;

        [Tooltip("На какой доле у внешнего края тайл полностью уходит в темноту.")]
        [Range(0.0f, 0.95f)]
        [SerializeField] private float fadeEnd = 0.04f;

        [Tooltip("Цвет, в который уходят внешние края пола, стен и потолка.")]
        [SerializeField] private Color fadeColor = Color.black;

        [Tooltip("Автоматически красить фон Main Camera в тот же цвет, чтобы не было видно стыка.")]
        [SerializeField] private bool syncCameraBackground = true;

        [Tooltip("Насколько сильно также растворять прозрачность (Alpha) у края.")]
        [Range(0.0f, 1.0f)]
        [SerializeField] private float alphaFadeStrength = 0.0f;

        private Tilemap _tilemap;
        private TilemapRenderer _renderer;
        private Texture2D _maskTex;
        private Texture2D _cornerMaskTex;
        private Texture2D _mistMask;
        private readonly System.Collections.Generic.List<SpriteRenderer> _mistRenderers = new();
        private MaterialPropertyBlock _mpb;
        private bool _dirty = true;

        private static readonly int EdgeMaskTexId = Shader.PropertyToID("_EdgeMaskTex");
        private static readonly int CornerMaskTexId = Shader.PropertyToID("_CornerMaskTex");
        private static readonly int MaskOriginId = Shader.PropertyToID("_MaskOrigin");
        private static readonly int MaskSizeId = Shader.PropertyToID("_MaskSize");
        private static readonly int GridOriginId = Shader.PropertyToID("_GridOrigin");
        private static readonly int CellSizeId = Shader.PropertyToID("_CellSize");
        private static readonly int FadeStartId = Shader.PropertyToID("_FadeStart");
        private static readonly int FadeEndId = Shader.PropertyToID("_FadeEnd");
        private static readonly int FadeColorId = Shader.PropertyToID("_FadeColor");
        private static readonly int AlphaFadeId = Shader.PropertyToID("_AlphaFadeStrength");

        private void OnEnable()
        {
            _tilemap = GetComponent<Tilemap>();
            _renderer = GetComponent<TilemapRenderer>();
            if (backgroundTilemap == null)
            {
                var bgGo = GameObject.Find("Tilemap_Background");
                if (bgGo != null) backgroundTilemap = bgGo.GetComponent<Tilemap>();
            }

            Tilemap.tilemapTileChanged += OnTilemapTileChanged;
            _dirty = true;
            RebuildMask();
        }

        private void OnDisable()
        {
            Tilemap.tilemapTileChanged -= OnTilemapTileChanged;
            UpdateMistMask(false);
            if (_maskTex != null)
            {
                if (Application.isPlaying) Destroy(_maskTex);
                else DestroyImmediate(_maskTex);
                _maskTex = null;
            }
            if (_cornerMaskTex != null)
            {
                if (Application.isPlaying) Destroy(_cornerMaskTex);
                else DestroyImmediate(_cornerMaskTex);
                _cornerMaskTex = null;
            }
        }

        private void OnValidate()
        {
            if (fadeEnd >= fadeStart) fadeEnd = Mathf.Max(0f, fadeStart - 0.05f);
            _dirty = true;
        }

        private void LateUpdate()
        {
            if (_dirty)
            {
                RebuildMask();
            }
        }

        private void OnTilemapTileChanged(Tilemap tm, Tilemap.SyncTile[] tiles)
        {
            if (tm == _tilemap || tm == backgroundTilemap)
            {
                _dirty = true;
            }
        }

        [ContextMenu("Rebuild Edge Fade Mask")]
        public void RebuildMask()
        {
            if (!gameObject.scene.isLoaded)
            {
                _dirty = true;
                return;
            }
            _dirty = false;
            if (_tilemap == null) _tilemap = GetComponent<Tilemap>();
            if (_renderer == null) _renderer = GetComponent<TilemapRenderer>();
            if (_tilemap == null || _renderer == null) return;

            _tilemap.CompressBounds();
            BoundsInt bounds = _tilemap.cellBounds;
            int w = Mathf.Max(1, bounds.size.x);
            int h = Mathf.Max(1, bounds.size.y);

            if (_maskTex == null || _maskTex.width != w || _maskTex.height != h)
            {
                if (_maskTex != null)
                {
                    if (Application.isPlaying) Destroy(_maskTex);
                    else DestroyImmediate(_maskTex);
                }
                _maskTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
                {
                    name = "TilemapEdgeFadeMask",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };
            }

            if (_cornerMaskTex == null || _cornerMaskTex.width != w || _cornerMaskTex.height != h)
            {
                if (_cornerMaskTex != null)
                {
                    if (Application.isPlaying) Destroy(_cornerMaskTex);
                    else DestroyImmediate(_cornerMaskTex);
                }
                _cornerMaskTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
                {
                    name = "TilemapCornerFadeMask",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };
            }

            Color32[] pixels = new Color32[w * h];
            Color32[] cornerPixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int cy = bounds.yMin + y;
                for (int x = 0; x < w; x++)
                {
                    int cx = bounds.xMin + x;
                    var pos = new Vector3Int(cx, cy, 0);
                    if (!_tilemap.HasTile(pos))
                    {
                        pixels[y * w + x] = new Color32(0, 0, 0, 0);
                        cornerPixels[y * w + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    bool voidL = IsVoidCell(cx - 1, cy);
                    bool voidR = IsVoidCell(cx + 1, cy);
                    bool voidB = IsVoidCell(cx, cy - 1);
                    bool voidT = IsVoidCell(cx, cy + 1);

                    pixels[y * w + x] = new Color32(
                        (byte)(voidL ? 255 : 0),
                        (byte)(voidR ? 255 : 0),
                        (byte)(voidB ? 255 : 0),
                        (byte)(voidT ? 255 : 0)
                    );

                    bool cornerBL = !voidL && !voidB && IsVoidCell(cx - 1, cy - 1);
                    bool cornerBR = !voidR && !voidB && IsVoidCell(cx + 1, cy - 1);
                    bool cornerTL = !voidL && !voidT && IsVoidCell(cx - 1, cy + 1);
                    bool cornerTR = !voidR && !voidT && IsVoidCell(cx + 1, cy + 1);

                    cornerPixels[y * w + x] = new Color32(
                        (byte)(cornerBL ? 255 : 0),
                        (byte)(cornerBR ? 255 : 0),
                        (byte)(cornerTL ? 255 : 0),
                        (byte)(cornerTR ? 255 : 0)
                    );
                }
            }

            _maskTex.SetPixels32(pixels);
            _maskTex.Apply(false, false);

            _cornerMaskTex.SetPixels32(cornerPixels);
            _cornerMaskTex.Apply(false, false);

            Vector3 cellSize = _tilemap.layoutGrid != null ? _tilemap.layoutGrid.cellSize : Vector3.one;
            Vector3 worldMin = _tilemap.CellToWorld(bounds.min);
            Vector3 gridOrigin = _tilemap.transform.position;

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetTexture(EdgeMaskTexId, _maskTex);
            _mpb.SetTexture(CornerMaskTexId, _cornerMaskTex);
            _mpb.SetVector(MaskOriginId, new Vector4(worldMin.x, worldMin.y, 0f, 0f));
            _mpb.SetVector(MaskSizeId, new Vector4(w * cellSize.x, h * cellSize.y, 1f, 1f));
            _mpb.SetVector(GridOriginId, new Vector4(gridOrigin.x, gridOrigin.y, 0f, 0f));
            _mpb.SetVector(CellSizeId, new Vector4(cellSize.x, cellSize.y, 1f, 1f));
            _mpb.SetFloat(FadeStartId, fadeStart);
            _mpb.SetFloat(FadeEndId, fadeEnd);
            _mpb.SetColor(FadeColorId, fadeColor);
            _mpb.SetFloat(AlphaFadeId, alphaFadeStrength);
            _renderer.SetPropertyBlock(_mpb);
            UpdateMistMask(true);

            if (syncCameraBackground && Camera.main != null)
            {
                Camera.main.backgroundColor = new Color(fadeColor.r, fadeColor.g, fadeColor.b, 1f);
            }
        }

        private void UpdateMistMask(bool enabled)
        {
            var properties = new MaterialPropertyBlock();
            foreach (var mist in _mistRenderers)
            {
                if (!mist) continue;
                mist.GetPropertyBlock(properties);
                properties.SetFloat("_UseLevelMask", 0f);
                mist.SetPropertyBlock(properties);
            }
            _mistRenderers.Clear();
            if (_mistMask)
            {
                if (Application.isPlaying) Destroy(_mistMask);
                else DestroyImmediate(_mistMask);
                _mistMask = null;
            }
            if (!enabled || !backgroundTilemap || !backgroundTilemap.layoutGrid) return;

            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var mist in root.GetComponentsInChildren<SpriteRenderer>(true))
                    if (mist.sharedMaterial && mist.sharedMaterial.shader.name == "Custom/AtmosphereDepthMist")
                        _mistRenderers.Add(mist);
            if (_mistRenderers.Count == 0) return;

            BoundsInt bounds = backgroundTilemap.cellBounds;
            int width = bounds.size.x;
            int height = bounds.size.y;
            if (width <= 0 || height <= 0) return;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var cell = new Vector3Int(bounds.xMin + x, bounds.yMin + y, 0);
                bool interior = backgroundTilemap.HasTile(cell) &&
                    !_tilemap.HasTile(_tilemap.WorldToCell(backgroundTilemap.GetCellCenterWorld(cell)));
                pixels[y * width + x] = interior ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 255);
            }
            _mistMask = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = "Atmosphere interior",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _mistMask.SetPixels32(pixels);
            _mistMask.Apply(false, true);
            foreach (var mist in _mistRenderers)
            {
                mist.GetPropertyBlock(properties);
                properties.SetFloat("_UseLevelMask", 1f);
                properties.SetTexture("_LevelMask", _mistMask);
                properties.SetMatrix("_LevelWorldToLocal", backgroundTilemap.transform.worldToLocalMatrix);
                Vector3 origin = backgroundTilemap.CellToLocal(bounds.min);
                Vector3 size = backgroundTilemap.CellToLocal(bounds.max) - origin;
                properties.SetVector("_LevelBounds", new Vector4(origin.x, origin.y, size.x, size.y));
                mist.SetPropertyBlock(properties);
            }
        }

        private bool IsVoidCell(int x, int y)
        {
            var pos = new Vector3Int(x, y, 0);
            if (_tilemap.HasTile(pos)) return false;
            if (backgroundTilemap != null && backgroundTilemap.HasTile(pos)) return false;
            return true;
        }
    }
}
