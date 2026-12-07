// Assets/Scripts/LevelGeneration/ArenaParallaxController2D.cs
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.Background
{
    /// <summary>
    /// Трёхслойный параллакс-контроллер для арены (arena1 -> arena2 -> arena4).
    /// Бесшовно повторяет каждый слой по горизонтали (3 тайла) и сдвигает слои
    /// с разной глубиной относительно опорной позиции камеры.
    /// Работает как в Play Mode, так и в режиме редактирования ([ExecuteAlways]).
    ///
    /// Семантика parallaxFactor: 1 = слой движется вместе с камерой (бесконечно далеко),
    /// 0 = слой закреплён в мире (близкий план). Поэтому ДАЛЬНИЙ слой имеет БОЛЬШИЙ factor.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(250)]
    public class ArenaParallaxController2D : MonoBehaviour
    {
        [Serializable]
        public class ParallaxLayerConfig
        {
            public string layerName = "Layer";
            public Sprite sprite;

            [Tooltip("X/Y follow камеры: 1 = движется с камерой (далеко), 0 = закреплён в мире (близко). Дальний слой должен иметь БОЛЬШИЙ factor.")]
            public Vector2 parallaxFactor = new Vector2(0.96f, 0.88f);

            [Tooltip("Мировая позиция слоя при referenceCameraPos: X — анкор арены, Y — низ спрайта (pivot BottomCenter).")]
            public Vector2 baseOffset = new Vector2(92f, -1.6f);

            [Tooltip("Единый (uniform) масштаб спрайта слоя.")]
            public float spriteScale = 1.32f;

            [Tooltip("Зеркальная укладка соседних тайлов для не-бесшовных картинок. Требует pivot X = 0.5.")]
            public bool mirrorXTiles = true;

            public float zOffset = 2.0f;
            public string sortingLayerName = "Default";
            public int sortingOrder = -100;
            public Color tint = new Color(0.69f, 0.81f, 0.92f, 1f);
        }

        [Header("--- Камера и точка отсчёта ---")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Vector2 referenceCameraPos = new Vector2(92f, 2.5f);

        [Header("--- Ограничение области (для совмещённых сцен) ---")]
        [SerializeField] private bool clipBeforeMinX = false;
        [SerializeField] private float minWorldX = 58f;

        [Tooltip("Опционально: обрезать низ прямоугольной маской по мировой Y. По умолчанию выключено (legacy).")]
        [SerializeField] private bool clipMinY = false;
        [SerializeField] private float minWorldY = -1f;

        [Header("--- Слои параллакса (от дальнего к ближнему) ---")]
        [SerializeField] private List<ParallaxLayerConfig> layers = new List<ParallaxLayerConfig>();

        private readonly List<Transform> _layerRoots = new List<Transform>();
        private readonly List<float> _tileWidths = new List<float>();

        private static readonly string[] TileNames = { "Tile_Left", "Tile_Center", "Tile_Right" };

        private SpriteMask _clipMask;
        private bool _lateUpdateRan;
        private bool _configDirty = true;
        private int _configHash;

        public List<ParallaxLayerConfig> Layers
        {
            get { return layers; }
            set { SetLayers(value); }
        }

        public Vector2 ReferenceCameraPos
        {
            get { return referenceCameraPos; }
            set { referenceCameraPos = value; _configDirty = true; }
        }

        public bool ClipBeforeMinX
        {
            get { return clipBeforeMinX; }
            set { clipBeforeMinX = value; }
        }

        public float MinWorldX
        {
            get { return minWorldX; }
            set { minWorldX = value; }
        }

        public bool ClipMinY
        {
            get { return clipMinY; }
            set { clipMinY = value; }
        }

        public float MinWorldY
        {
            get { return minWorldY; }
            set { minWorldY = value; }
        }

        private void OnEnable()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            _configDirty = true;
            EnsureLayerHierarchy(true);
            UpdateParallaxPositions(false);
        }

        private void OnValidate()
        {
            // Никогда не создаём объекты из OnValidate (ошибки lifecycle при импорте/компиляции).
            // Только помечаем конфиг грязным и обновляем уже существующую иерархию.
            _configDirty = true;
            if (!isActiveAndEnabled) return;
            EnsureLayerHierarchy(false);
            UpdateParallaxPositions(false);
        }

        public void SetLayers(List<ParallaxLayerConfig> newLayers)
        {
            layers = newLayers ?? new List<ParallaxLayerConfig>();
            _configDirty = true;

            // Если имена и количество слоёв не изменились — переиспользуем существующие
            // объекты слоёв/тайлов (применяем конфиг на месте). Иначе — полная перестройка.
            if (CanReuseExistingHierarchy())
            {
                _layerRoots.Clear();
                _tileWidths.Clear();
                for (int i = 0; i < layers.Count; i++)
                {
                    _layerRoots.Add(transform.GetChild(i));
                    _tileWidths.Add(TileWidthFor(layers[i]));
                }
                _configHash = 0;
                EnsureLayerHierarchy(true);
                UpdateParallaxPositions(true);
                return;
            }

            RebuildLayers();
        }

        /// <summary>Совпадают ли текущие дочерние объекты с конфигом (count + порядок имён).</summary>
        private bool CanReuseExistingHierarchy()
        {
            if (transform.childCount != layers.Count) return false;
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i] == null) return false;
                if (transform.GetChild(i).name != LayerNameFor(layers[i], i)) return false;
            }
            return true;
        }

        /// <summary>Одна точка входа для builder/utility: опорная позиция камеры + клип по X (legacy).</summary>
        public void Configure(Vector2 referenceCameraPosValue, bool clipEnabled, float clipMinX)
        {
            Configure(referenceCameraPosValue, clipEnabled, clipMinX, false, 0f);
        }

        /// <summary>Опорная позиция камеры + прямоугольный клип (X и опционально низ по Y). Верх не клипается.</summary>
        public void Configure(Vector2 referenceCameraPosValue, bool clipEnabled, float clipMinX, bool clipBottom, float clipMinYValue)
        {
            referenceCameraPos = referenceCameraPosValue;
            clipBeforeMinX = clipEnabled;
            minWorldX = clipMinX;
            clipMinY = clipBottom;
            minWorldY = clipMinYValue;
            _configDirty = true;
            UpdateParallaxPositions(true);
        }

        public void SetWorldClip(bool enabled, float minX)
        {
            clipBeforeMinX = enabled;
            minWorldX = minX;
            UpdateParallaxPositions(false);
        }

        public void SetWorldClip(bool enabled, float minX, bool clipBottom, float minY)
        {
            clipBeforeMinX = enabled;
            minWorldX = minX;
            clipMinY = clipBottom;
            minWorldY = minY;
            UpdateParallaxPositions(false);
        }

        public void SetReferenceCameraPos(Vector2 referencePos)
        {
            referenceCameraPos = referencePos;
            _configDirty = true;
            UpdateParallaxPositions(false);
        }

        /// <summary>
        /// Точная прямоугольная маска: параллакс виден только правее minWorldX,
        /// а при clipMinY — только выше minWorldY. Верх/право не ограничиваются.
        /// </summary>
        private void EnsureClipMask()
        {
            if (_clipMask == null)
            {
                var existing = GameObject.Find("[ArenaParallaxClipMask]");
                if (existing != null) _clipMask = existing.GetComponent<SpriteMask>();
            }
            if (_clipMask == null)
            {
                var go = new GameObject("[ArenaParallaxClipMask]", typeof(SpriteMask));
                go.hideFlags = HideFlags.DontSave;
                _clipMask = go.GetComponent<SpriteMask>();
            }
            if (_clipMask.sprite == null)
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color32[16];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.Apply();
                tex.hideFlags = HideFlags.DontSave;
                var spr = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
                spr.hideFlags = HideFlags.DontSave;
                _clipMask.sprite = spr;
            }

            const float halfExtent = 250f;
            float centerX = minWorldX + halfExtent;
            // Legacy (clipMinY = false): маска по Y центрирована в 0 и покрывает ±250 — фактически без клипа.
            // С clipMinY: низ маски ровно на minWorldY, верх = minWorldY + 500 (верх не клипается).
            float centerY = clipMinY ? (minWorldY + halfExtent) : 0f;
            _clipMask.transform.position = new Vector3(centerX, centerY, 0f);
            _clipMask.transform.localScale = new Vector3(500f, 500f, 1f);
        }

        public void RebuildLayers()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
            _layerRoots.Clear();
            _tileWidths.Clear();
            _configHash = 0;

            EnsureLayerHierarchy(true);
            UpdateParallaxPositions(true);
        }

        private static string LayerNameFor(ParallaxLayerConfig cfg, int index)
        {
            return string.IsNullOrEmpty(cfg.layerName) ? $"ParallaxLayer_{index}" : cfg.layerName;
        }

        private static float TileWidthFor(ParallaxLayerConfig cfg)
        {
            float scale = Mathf.Max(0.01f, cfg.spriteScale);
            float baseWidth = cfg.sprite != null ? cfg.sprite.bounds.size.x : 31.25f;
            return Mathf.Max(0.01f, baseWidth * scale);
        }

        private int ComputeConfigHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + layers.Count;
                for (int i = 0; i < layers.Count; i++)
                {
                    ParallaxLayerConfig c = layers[i];
                    hash = hash * 31 + (c == null ? 0 : 1);
                    if (c == null) continue;
                    hash = hash * 31 + (c.layerName != null ? c.layerName.GetHashCode() : 0);
                    hash = hash * 31 + (c.sprite != null ? c.sprite.GetHashCode() : 0);
                    hash = hash * 31 + c.parallaxFactor.x.GetHashCode();
                    hash = hash * 31 + c.parallaxFactor.y.GetHashCode();
                    hash = hash * 31 + c.baseOffset.x.GetHashCode();
                    hash = hash * 31 + c.baseOffset.y.GetHashCode();
                    hash = hash * 31 + c.spriteScale.GetHashCode();
                    hash = hash * 31 + (c.mirrorXTiles ? 1 : 0);
                    hash = hash * 31 + c.zOffset.GetHashCode();
                    hash = hash * 31 + (c.sortingLayerName != null ? c.sortingLayerName.GetHashCode() : 0);
                    hash = hash * 31 + c.sortingOrder;
                    hash = hash * 31 + ((Color32)c.tint).GetHashCode();
                }
                hash = hash * 31 + referenceCameraPos.x.GetHashCode();
                hash = hash * 31 + referenceCameraPos.y.GetHashCode();
                return hash;
            }
        }

        /// <summary>
        /// Строит иерархию при необходимости и применяет настройки к существующим слоям.
        /// allowCreate=false — безопасный путь для OnValidate (никакого создания объектов).
        /// </summary>
        private void EnsureLayerHierarchy(bool allowCreate)
        {
            bool structureOk = _layerRoots.Count == layers.Count && transform.childCount == layers.Count;
            if (structureOk)
            {
                for (int i = 0; i < _layerRoots.Count; i++)
                {
                    if (_layerRoots[i] == null) { structureOk = false; break; }
                }
            }

            int hash = ComputeConfigHash();
            if (structureOk && !_configDirty && hash == _configHash)
            {
                return;
            }

            if (!structureOk)
            {
                if (!allowCreate) return;

                _layerRoots.Clear();
                _tileWidths.Clear();

                for (int i = 0; i < layers.Count; i++)
                {
                    ParallaxLayerConfig cfg = layers[i];
                    string goName = cfg != null ? LayerNameFor(cfg, i) : $"ParallaxLayer_{i}";

                    Transform existing = transform.Find(goName);
                    GameObject layerGo;
                    if (existing != null)
                    {
                        layerGo = existing.gameObject;
                    }
                    else
                    {
                        layerGo = new GameObject(goName);
                        layerGo.transform.SetParent(transform, false);
                    }

                    _layerRoots.Add(layerGo.transform);
                    _tileWidths.Add(cfg != null ? TileWidthFor(cfg) : 31.25f);
                }
            }

            if (_layerRoots.Count == layers.Count)
            {
                ApplyConfigToLayers(allowCreate);
            }

            _configHash = hash;
            _configDirty = false;
        }

        private void ApplyConfigToLayers(bool allowCreate)
        {
            for (int i = 0; i < layers.Count && i < _layerRoots.Count; i++)
            {
                Transform layerRoot = _layerRoots[i];
                ParallaxLayerConfig cfg = layers[i];
                if (layerRoot == null || cfg == null) continue;

                float tileWidth = TileWidthFor(cfg);
                _tileWidths[i] = tileWidth;

                layerRoot.localRotation = Quaternion.identity;
                layerRoot.localScale = Vector3.one;

                EnsureLayerTiles(layerRoot, cfg, tileWidth, allowCreate);
            }
        }

        private static void EnsureLayerTiles(Transform layerRoot, ParallaxLayerConfig cfg, float tileWidth, bool allowCreate)
        {
            for (int t = 0; t < 3; t++)
            {
                Transform child = layerRoot.Find(TileNames[t]);
                GameObject tileGo;
                if (child != null)
                {
                    tileGo = child.gameObject;
                }
                else
                {
                    if (!allowCreate) continue;
                    tileGo = new GameObject(TileNames[t]);
                    tileGo.transform.SetParent(layerRoot, false);
                }

                tileGo.transform.localPosition = new Vector3((t - 1) * tileWidth, 0f, 0f);
                tileGo.transform.localRotation = Quaternion.identity;

                var sr = tileGo.GetComponent<SpriteRenderer>();
                if (sr == null)
                {
                    if (!allowCreate) continue;
                    sr = tileGo.AddComponent<SpriteRenderer>();
                }

                sr.sprite = cfg.sprite;
                sr.color = cfg.tint;
                sr.sortingLayerName = string.IsNullOrEmpty(cfg.sortingLayerName) ? "Default" : cfg.sortingLayerName;
                sr.sortingOrder = cfg.sortingOrder;
                sr.drawMode = SpriteDrawMode.Simple;
            }
        }

        private void LateUpdate()
        {
            _lateUpdateRan = true;
            UpdateParallaxPositions(true);
        }

        private void UpdateParallaxPositions(bool allowCreate)
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
            if (targetCamera == null) return;

            EnsureLayerHierarchy(allowCreate);
            if (_layerRoots.Count != layers.Count) return;

            Vector3 camPos = targetCamera.transform.position;
            Vector2 camDelta = new Vector2(camPos.x - referenceCameraPos.x, camPos.y - referenceCameraPos.y);

            for (int i = 0; i < layers.Count && i < _layerRoots.Count; i++)
            {
                Transform layerRoot = _layerRoots[i];
                if (layerRoot == null) continue;

                ParallaxLayerConfig cfg = layers[i];
                if (cfg == null) continue;

                float worldX = cfg.baseOffset.x + camDelta.x * cfg.parallaxFactor.x;
                float worldY = cfg.baseOffset.y + camDelta.y * cfg.parallaxFactor.y;

                float tileWidth = i < _tileWidths.Count && _tileWidths[i] > 0.1f ? _tileWidths[i] : 31.25f;
                int wrapIndex = Mathf.RoundToInt((camPos.x - worldX) / tileWidth);
                worldX += wrapIndex * tileWidth;

                layerRoot.position = new Vector3(worldX, worldY, cfg.zOffset);

                // Зеркальная укладка: чётность абсолютного индекса тайла (wrapIndex + t - 1).
                // Пивоты по X центрированные, поэтому отражение вокруг центра тайла бесшовно.
                float s = Mathf.Max(0.01f, cfg.spriteScale);
                for (int t = 0; t < 3; t++)
                {
                    Transform tileT = layerRoot.Find(TileNames[t]);
                    if (tileT == null) continue;
                    float sx = s;
                    if (cfg.mirrorXTiles)
                    {
                        int absIndex = wrapIndex + t - 1;
                        int parity = ((absIndex % 2) + 2) % 2;
                        if (parity == 1) sx = -s;
                    }
                    tileT.localScale = new Vector3(sx, s, 1f);
                }

                if (clipBeforeMinX)
                {
                    if (!_lateUpdateRan) continue;
                    EnsureClipMask();
                    for (int c = 0; c < layerRoot.childCount; c++)
                    {
                        Transform tileT = layerRoot.GetChild(c);
                        if (tileT == null) continue;
                        var tileSr = tileT.GetComponent<SpriteRenderer>();
                        if (tileSr != null && tileSr.maskInteraction != SpriteMaskInteraction.VisibleInsideMask)
                        {
                            tileSr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                        }
                        if (!tileT.gameObject.activeSelf) tileT.gameObject.SetActive(true);
                    }
                }
                else
                {
                    // Клип выключен: снимаем маску со слоя, иначе старый [ArenaParallaxClipMask]
                    // продолжит обрезать тайлы левее minWorldX (регрессия standalone-сцены).
                    for (int c = 0; c < layerRoot.childCount; c++)
                    {
                        Transform tileT = layerRoot.GetChild(c);
                        if (tileT == null) continue;
                        var tileSr = tileT.GetComponent<SpriteRenderer>();
                        if (tileSr != null && tileSr.maskInteraction != SpriteMaskInteraction.None)
                        {
                            tileSr.maskInteraction = SpriteMaskInteraction.None;
                        }
                    }
                }
            }
        }
    }
}
