#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TestFight.Editor
{
    /// <summary>
    /// Удобное окно для сборки уровней из тайлов, сгруппированных по папкам
    /// (Пол, Стены, Потолок, Задний фон, Платформы, Декор и пользовательские подпапки),
    /// с рисованием в Scene View и запеканием / ручной разметкой хитбоксов.
    /// </summary>
    public class TileLevelBuilderWindow : EditorWindow
    {
        private enum PaintTool
        {
            Brush = 0,
            Rectangle = 1,
            FloodFill = 2,
            Erase = 3,
            Eyedropper = 4,
            Hitbox = 5
        }

        private const int MaxFloodFillCells = 4000;

        [SerializeField] private string _rootFolder = TileLevelBuilderUtility.DefaultRootFolder;
        [SerializeField] private float _importPpu = 64f;
        [SerializeField] private Grid _targetGrid;

        private List<string> _categoryFolders = new List<string>();
        private int _selectedCategoryIndex = 0;

        private List<string> _subfolders = new List<string>();
        private int _selectedSubfolderIndex = 0; // 0 = Все подпапки, 1 = (Корень), 2+ = подпапка

        private List<TileBase> _paletteTiles = new List<TileBase>();
        private int _selectedTileIndex = 0;
        private string _searchFilter = string.Empty;

        private bool _paintModeEnabled = false;
        private PaintTool _activeTool = PaintTool.Brush;
        private int _brushSize = 1;
        private bool _randomFromFolder = false;
        private bool _flipX = false;
        private bool _flipY = false;
        private int _rotationSteps = 0; // 0..3 => 0°, 90°, 180°, 270°
        private CustomHitboxKind _hitboxKind = CustomHitboxKind.Solid;
        private bool _disableTilemapColliderOnBake = true;
        private bool _bakeOneWay = false;

        private Vector2 _mainScroll;
        private Vector2 _paletteScroll;

        // Состояние Scene View рисования
        private bool _hasHoveredCell;
        private Vector3Int _hoveredCell;
        private bool _isDragging;
        private Vector3Int _dragStartCell;
        private Vector3Int _lastPaintedCell;
        private int _paintUndoGroup = -1;

        // Быстрый режим для Варианта 2 (New_tilest)
        [SerializeField] private bool _variant2Mode = false;
        [SerializeField] private int _variant2SubMode = 0; // 0 = Камень, 1 = Платформа, 2 = Фон
        private Tilemap _overrideTilemap;
        private TileBase _overrideTile;
        private string _quickModeLabel = string.Empty;

        [MenuItem("Tools/Level/Tile Level Builder", priority = 25)]
        public static void OpenWindow()
        {
            var win = GetWindow<TileLevelBuilderWindow>();
            win.titleContent = new GUIContent("Tile Level Builder");
            win.minSize = new Vector2(360f, 520f);
            win.Show();
        }

        public static void OpenReadyForVariant2()
        {
            var win = GetWindow<TileLevelBuilderWindow>();
            win.titleContent = new GUIContent("Tile Level Builder");
            win.minSize = new Vector2(360f, 520f);
            win.Show();
            win.Focus();
            win._variant2Mode = true;
            win._variant2SubMode = 0;
            win.ApplyVariant2SubMode(0);
            win.Repaint();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            LevelDarkeningToggle.StateChanged += OnDarkeningStateChanged;
            RefreshFoldersAndTiles();
            if (_variant2Mode && FindVariant2Grid() != null)
            {
                ApplyVariant2SubMode(_variant2SubMode);
            }
            else if (_targetGrid == null)
            {
                var existing = GameObject.Find(TileLevelBuilderUtility.DefaultGridName);
                if (existing != null) _targetGrid = existing.GetComponent<Grid>();
            }
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            LevelDarkeningToggle.StateChanged -= OnDarkeningStateChanged;
            _isDragging = false;
        }

        private void OnDarkeningStateChanged(bool _)
        {
            Repaint();
        }

        private void RefreshFoldersAndTiles()
        {
            _categoryFolders = TileLevelBuilderUtility.GetCategoryFolders(_rootFolder);
            if (_selectedCategoryIndex < 0 || _selectedCategoryIndex >= _categoryFolders.Count)
            {
                _selectedCategoryIndex = 0;
            }
            RefreshPaletteTiles();
        }

        private void RefreshPaletteTiles()
        {
            if (_categoryFolders.Count == 0)
            {
                _subfolders.Clear();
                _paletteTiles.Clear();
                return;
            }

            string folderName = _categoryFolders[_selectedCategoryIndex];
            string fullFolder = $"{TileLevelBuilderUtility.NormalizeAssetFolderPath(_rootFolder)}/{folderName}";
            _subfolders = TileLevelBuilderUtility.GetSubfoldersInCategory(fullFolder);

            if (_subfolders.Count == 0)
            {
                _selectedSubfolderIndex = 0;
                _paletteTiles = TileLevelBuilderUtility.LoadTilesInFolder(fullFolder, includeSubfolders: true);
            }
            else
            {
                int maxIdx = _subfolders.Count + 1;
                if (_selectedSubfolderIndex < 0 || _selectedSubfolderIndex > maxIdx)
                {
                    _selectedSubfolderIndex = 0;
                }

                if (_selectedSubfolderIndex == 0)
                {
                    _paletteTiles = TileLevelBuilderUtility.LoadTilesInFolder(fullFolder, includeSubfolders: true);
                }
                else if (_selectedSubfolderIndex == 1)
                {
                    _paletteTiles = TileLevelBuilderUtility.LoadTilesInFolder(fullFolder, includeSubfolders: false);
                }
                else
                {
                    string subRel = _subfolders[_selectedSubfolderIndex - 2];
                    _paletteTiles = TileLevelBuilderUtility.LoadTilesInFolder($"{fullFolder}/{subRel}", includeSubfolders: false);
                }
            }

            if (_selectedTileIndex >= _paletteTiles.Count)
            {
                _selectedTileIndex = Mathf.Max(0, _paletteTiles.Count - 1);
            }
        }

        private string SelectedCategoryFolder =>
            _categoryFolders.Count > 0 ? _categoryFolders[_selectedCategoryIndex] : "Floor";

        private Tilemap GetActiveTilemap()
        {
            if (_overrideTilemap != null) return _overrideTilemap;
            if (_targetGrid == null) return null;
            string folder = SelectedCategoryFolder;
            string tmName = TileLevelBuilderUtility.TryFindLayerInfoByFolder(folder, out TileLayerInfo info)
                ? info.TilemapName
                : $"Tilemap_{folder}";

            Transform child = _targetGrid.transform.Find(tmName);
            return child != null ? child.GetComponent<Tilemap>() : null;
        }

        private void ClearQuickOverride()
        {
            _overrideTilemap = null;
            _overrideTile = null;
            _quickModeLabel = string.Empty;
        }

        private Grid FindVariant2Grid()
        {
            var go = GameObject.Find("Grid_Variant2_NewTilest");
            return go != null ? go.GetComponent<Grid>() : null;
        }

        private void ApplyVariant2SubMode(int subMode)
        {
            _variant2SubMode = Mathf.Clamp(subMode, 0, 2);
            if (subMode == 0) ActivateVariant2Solid();
            else if (subMode == 1) ActivateVariant2Platforms();
            else ActivateVariant2Background();
        }

        private void ActivateVariant2Solid()
        {
            Grid g = FindVariant2Grid();
            if (g == null) return;

            Transform solidTr = g.transform.Find("Tilemap_Solid");
            Tilemap solidMap = solidTr != null ? solidTr.GetComponent<Tilemap>() : null;
            TileBase ruleTile = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/New_tilest/NewTilest_RuleTile.asset");
            if (solidMap == null || ruleTile == null) return;

            _variant2Mode = true;
            _variant2SubMode = 0;
            _targetGrid = g;
            _overrideTilemap = solidMap;
            _overrideTile = ruleTile;
            _quickModeLabel = "Вариант 2 (New_tilest): Камень";
            _subfolders.Clear();
            _paletteTiles = new List<TileBase> { ruleTile };
            _selectedTileIndex = 0;
            _paintModeEnabled = true;
            _activeTool = PaintTool.Brush;
            _brushSize = 1;
            _randomFromFolder = false;
            _flipX = false;
            _flipY = false;
            _rotationSteps = 0;
            SceneView.RepaintAll();
        }

        private void ActivateVariant2Platforms()
        {
            Grid g = FindVariant2Grid();
            if (g == null) return;

            Transform platTr = g.transform.Find("Tilemap_Platforms");
            Tilemap platMap = platTr != null ? platTr.GetComponent<Tilemap>() : null;
            if (platMap == null) return;

            var platTiles = new List<TileBase>();
            var mid = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/New_tilest/_Tiles/newtile_44.asset");
            var end = AssetDatabase.LoadAssetAtPath<TileBase>("Assets/New_tilest/_Tiles/newtile_11.asset");
            if (mid != null) platTiles.Add(mid);
            if (end != null) platTiles.Add(end);

            _variant2Mode = true;
            _variant2SubMode = 1;
            _targetGrid = g;
            _overrideTilemap = platMap;
            _overrideTile = null;
            _quickModeLabel = "Вариант 2 (New_tilest): Платформа";
            _subfolders.Clear();
            _paletteTiles = platTiles;
            _selectedTileIndex = 0;
            _paintModeEnabled = true;
            _activeTool = PaintTool.Brush;
            _brushSize = 1;
            _randomFromFolder = false;
            SceneView.RepaintAll();
        }

        private void ActivateVariant2Background()
        {
            Grid g = FindVariant2Grid();
            if (g == null) return;

            Transform bgTr = g.transform.Find("Tilemap_Background");
            Tilemap bgMap = bgTr != null ? bgTr.GetComponent<Tilemap>() : null;

            _variant2Mode = true;
            _variant2SubMode = 2;
            _targetGrid = g;
            _overrideTilemap = bgMap;
            _overrideTile = null;
            _rootFolder = "Assets/LevelTiles";
            _categoryFolders = TileLevelBuilderUtility.GetCategoryFolders(_rootFolder);
            for (int i = 0; i < _categoryFolders.Count; i++)
            {
                if (string.Equals(_categoryFolders[i], "Background", StringComparison.OrdinalIgnoreCase))
                {
                    _selectedCategoryIndex = i;
                    break;
                }
            }
            _selectedSubfolderIndex = 0;
            RefreshPaletteTiles();
            _quickModeLabel = "Вариант 2: Фон (LevelTiles)";
            _paintModeEnabled = true;
            _activeTool = PaintTool.Brush;
            _brushSize = 1;
            SceneView.RepaintAll();
        }

        private void OnGUI()
        {
            _mainScroll = EditorGUILayout.BeginScrollView(_mainScroll);

            LevelDarkeningToggle.DrawEditorToggleButton();
            EditorGUILayout.Space(4);

            bool hasVariant2 = FindVariant2Grid() != null;
            if (hasVariant2)
            {
                DrawModeSwitcher(hasVariant2);
                EditorGUILayout.Space(6);
            }
            else if (_variant2Mode)
            {
                _variant2Mode = false;
                ClearQuickOverride();
            }

            if (_variant2Mode && hasVariant2)
            {
                DrawQuickVariant2Section();
            }
            else
            {
                DrawLibrarySection();
                EditorGUILayout.Space(6);
                DrawSceneLayersSection();
            }

            EditorGUILayout.Space(6);
            DrawToolsSection();
            EditorGUILayout.Space(6);
            DrawPaletteSection();
            EditorGUILayout.Space(6);
            DrawHitboxesSection();

            EditorGUILayout.EndScrollView();
        }

        private void DrawModeSwitcher(bool hasVariant2)
        {
            EditorGUILayout.BeginHorizontal();
            Color oldBg = GUI.backgroundColor;

            GUI.backgroundColor = !_variant2Mode ? new Color(0.4f, 0.85f, 1f) : oldBg;
            if (GUILayout.Button("Вариант 1 (LevelTiles)", GUILayout.Height(26)))
            {
                _variant2Mode = false;
                ClearQuickOverride();
                var v1 = GameObject.Find("Grid_Variant1_LevelTiles");
                if (v1 != null) _targetGrid = v1.GetComponent<Grid>();
                RefreshFoldersAndTiles();
                SceneView.RepaintAll();
            }

            GUI.backgroundColor = _variant2Mode ? new Color(1f, 0.8f, 0.35f) : oldBg;
            if (GUILayout.Button("Вариант 2 (New_tilest)", GUILayout.Height(26)))
            {
                _variant2Mode = true;
                ApplyVariant2SubMode(_variant2SubMode);
            }

            GUI.backgroundColor = oldBg;
            EditorGUILayout.EndHorizontal();
        }

        private void DrawQuickVariant2Section()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Слои Варианта 2 (New_tilest)", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            Color oldBg = GUI.backgroundColor;

            GUI.backgroundColor = _variant2SubMode == 0 ? new Color(0.45f, 0.95f, 0.55f) : oldBg;
            if (GUILayout.Button("Камень (автотайл)", GUILayout.Height(30)))
            {
                ActivateVariant2Solid();
            }

            GUI.backgroundColor = _variant2SubMode == 1 ? new Color(0.45f, 0.95f, 0.55f) : oldBg;
            if (GUILayout.Button("Платформа", GUILayout.Height(30)))
            {
                ActivateVariant2Platforms();
            }

            GUI.backgroundColor = _variant2SubMode == 2 ? new Color(0.45f, 0.95f, 0.55f) : oldBg;
            if (GUILayout.Button("Фон", GUILayout.Height(30)))
            {
                ActivateVariant2Background();
            }

            GUI.backgroundColor = oldBg;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.LabelField($"Активно: {_quickModeLabel}  |  ЛКМ — рисовать, Shift+ЛКМ — стереть", EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        private void DrawLibrarySection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("1. Библиотека тайлов по папкам", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _rootFolder = EditorGUILayout.TextField("Корневая папка", _rootFolder);
            if (EditorGUI.EndChangeCheck())
            {
                ClearQuickOverride();
                RefreshFoldersAndTiles();
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Создать папки", GUILayout.Height(24)))
            {
                TileLevelBuilderUtility.EnsureLibraryFolders(_rootFolder);
                RefreshFoldersAndTiles();
            }
            if (GUILayout.Button("Открыть папку", GUILayout.Height(24)))
            {
                TileLevelBuilderUtility.EnsureLibraryFolders(_rootFolder);
                string sub = $"{TileLevelBuilderUtility.NormalizeAssetFolderPath(_rootFolder)}/{SelectedCategoryFolder}";
                var folderObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(sub);
                if (folderObj != null) EditorGUIUtility.PingObject(folderObj);
            }
            if (GUILayout.Button("Обновить", GUILayout.Height(24), GUILayout.Width(80)))
            {
                RefreshFoldersAndTiles();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _importPpu = EditorGUILayout.FloatField("PPU спрайтов", _importPpu);
            if (GUILayout.Button("Импорт PNG → Тайлы", GUILayout.Height(22)))
            {
                TileLevelBuilderUtility.ImportSpritesAndBuildTiles(_rootFolder, _importPpu);
                RefreshFoldersAndTiles();
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawSceneLayersSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("2. Сетка уровня и слои", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            _targetGrid = (Grid)EditorGUILayout.ObjectField("Target Grid", _targetGrid, typeof(Grid), true);
            if (GUILayout.Button("Создать / Найти", GUILayout.Width(120)))
            {
                _targetGrid = TileLevelBuilderUtility.EnsureLevelGrid(TileLevelBuilderUtility.DefaultGridName);
                EditorSceneManager.MarkSceneDirty(_targetGrid.gameObject.scene);
            }
            EditorGUILayout.EndHorizontal();

            // Сетка кнопок категорий (по 3 в ряд)
            int cols = 3;
            for (int i = 0; i < _categoryFolders.Count; i += cols)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = 0; j < cols; j++)
                {
                    int idx = i + j;
                    if (idx >= _categoryFolders.Count)
                    {
                        GUILayout.FlexibleSpace();
                        continue;
                    }

                    string folderName = _categoryFolders[idx];
                    string label = TileLevelBuilderUtility.TryFindLayerInfoByFolder(folderName, out TileLayerInfo info)
                        ? info.DisplayName
                        : folderName;

                    bool selected = idx == _selectedCategoryIndex;
                    Color prevBg = GUI.backgroundColor;
                    if (selected) GUI.backgroundColor = new Color(0.35f, 0.85f, 0.95f);

                    if (GUILayout.Button(label, GUILayout.Height(26)))
                    {
                        ClearQuickOverride();
                        _selectedCategoryIndex = idx;
                        _selectedSubfolderIndex = 0;
                        _bakeOneWay = TileLevelBuilderUtility.TryFindLayerInfoByFolder(folderName, out TileLayerInfo li) && li.IsOneWay;
                        RefreshPaletteTiles();
                        SceneView.RepaintAll();
                    }

                    GUI.backgroundColor = prevBg;
                }
                EditorGUILayout.EndHorizontal();
            }

            Tilemap activeMap = GetActiveTilemap();
            if (_targetGrid != null && activeMap == null)
            {
                if (GUILayout.Button($"Создать Tilemap для «{SelectedCategoryFolder}»"))
                {
                    activeMap = TileLevelBuilderUtility.EnsureTilemapForCategory(_targetGrid, SelectedCategoryFolder);
                }
            }
            else if (activeMap != null)
            {
                var tmRenderer = activeMap.GetComponent<TilemapRenderer>();
                var tmCol = activeMap.GetComponent<TilemapCollider2D>();

                EditorGUILayout.BeginHorizontal();
                if (tmRenderer != null)
                {
                    bool visible = EditorGUILayout.ToggleLeft("Видимый", tmRenderer.enabled, GUILayout.Width(80));
                    if (visible != tmRenderer.enabled)
                    {
                        Undo.RecordObject(tmRenderer, "Toggle Layer Visibility");
                        tmRenderer.enabled = visible;
                    }
                    EditorGUI.BeginChangeCheck();
                    int order = EditorGUILayout.IntField("Order", tmRenderer.sortingOrder);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(tmRenderer, "Change Sorting Order");
                        tmRenderer.sortingOrder = order;
                    }
                }
                if (tmCol != null)
                {
                    bool colEnabled = EditorGUILayout.ToggleLeft("Коллайдер", tmCol.enabled, GUILayout.Width(90));
                    if (colEnabled != tmCol.enabled)
                    {
                        Undo.RecordObject(tmCol, "Toggle Layer Collider");
                        tmCol.enabled = colEnabled;
                        var comp = activeMap.GetComponent<CompositeCollider2D>();
                        if (comp != null) comp.enabled = colEnabled;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawToolsSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("3. Инструменты (Scene View)", EditorStyles.boldLabel);

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = _paintModeEnabled ? new Color(0.4f, 0.95f, 0.45f) : new Color(0.85f, 0.85f, 0.85f);
            string modeLabel = _paintModeEnabled ? "Режим рисования: ВКЛ (Shift+ЛКМ — стереть)" : "Режим рисования: ВЫКЛ (нажмите для старта)";
            if (GUILayout.Button(modeLabel, GUILayout.Height(30)))
            {
                _paintModeEnabled = !_paintModeEnabled;
                if (_paintModeEnabled && _targetGrid == null)
                {
                    _targetGrid = TileLevelBuilderUtility.EnsureLevelGrid(TileLevelBuilderUtility.DefaultGridName);
                }
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = prevBg;

            string[] toolNames = { "Кисть (B)", "Прямоуг. (R)", "Заливка (G)", "Ластик (E)", "Пипетка (I)", "Хитбокс (H)" };
            _activeTool = (PaintTool)GUILayout.SelectionGrid((int)_activeTool, toolNames, 3, GUILayout.Height(46));

            if (_activeTool == PaintTool.Brush || _activeTool == PaintTool.Erase)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Размер кисти", GUILayout.Width(95));
                _brushSize = GUILayout.SelectionGrid(_brushSize - 1, new[] { "1×1", "2×2", "3×3" }, 3) + 1;
                EditorGUILayout.EndHorizontal();
            }

            if (_activeTool == PaintTool.Brush || _activeTool == PaintTool.Rectangle || _activeTool == PaintTool.FloodFill)
            {
                _randomFromFolder = EditorGUILayout.ToggleLeft("Случайный тайл из текущей папки", _randomFromFolder);

                EditorGUILayout.BeginHorizontal();
                Color oldBg = GUI.backgroundColor;

                GUI.backgroundColor = _flipX ? new Color(0.45f, 0.88f, 1f) : oldBg;
                if (GUILayout.Button("Flip X (X)", GUILayout.Height(24)))
                {
                    _flipX = !_flipX;
                    SceneView.RepaintAll();
                }

                GUI.backgroundColor = _flipY ? new Color(0.45f, 0.88f, 1f) : oldBg;
                if (GUILayout.Button("Flip Y (Y)", GUILayout.Height(24)))
                {
                    _flipY = !_flipY;
                    SceneView.RepaintAll();
                }

                GUI.backgroundColor = oldBg;
                if (GUILayout.Button("↺ ([)", GUILayout.Width(42), GUILayout.Height(24)))
                {
                    _rotationSteps = (_rotationSteps + 1) % 4;
                    SceneView.RepaintAll();
                }
                if (GUILayout.Button("↻ (])", GUILayout.Width(42), GUILayout.Height(24)))
                {
                    _rotationSteps = (_rotationSteps + 3) % 4;
                    SceneView.RepaintAll();
                }
                GUILayout.Label($"{_rotationSteps * 90}°", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(32), GUILayout.Height(24));

                if (GUILayout.Button("Сброс", GUILayout.Width(50), GUILayout.Height(24)))
                {
                    _flipX = false;
                    _flipY = false;
                    _rotationSteps = 0;
                    SceneView.RepaintAll();
                }
                EditorGUILayout.EndHorizontal();
            }
            else if (_activeTool == PaintTool.Hitbox)
            {
                _hitboxKind = (CustomHitboxKind)EditorGUILayout.EnumPopup("Тип хитбокса", _hitboxKind);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawPaletteSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            string paletteTitle = (_variant2Mode && !string.IsNullOrEmpty(_quickModeLabel))
                ? $"4. Палитра: {_quickModeLabel} ({_paletteTiles.Count})"
                : $"4. Палитра: {SelectedCategoryFolder} ({_paletteTiles.Count})";
            EditorGUILayout.LabelField(paletteTitle, EditorStyles.boldLabel);
            EditorGUILayout.EndHorizontal();

            if (_subfolders.Count > 0)
            {
                var options = new string[_subfolders.Count + 2];
                options[0] = "Все подпапки";
                options[1] = "(Корень категории)";
                for (int i = 0; i < _subfolders.Count; i++) options[i + 2] = _subfolders[i];

                EditorGUI.BeginChangeCheck();
                int nextSub = EditorGUILayout.Popup("Подпапка", _selectedSubfolderIndex, options);
                if (EditorGUI.EndChangeCheck())
                {
                    _selectedSubfolderIndex = nextSub;
                    RefreshPaletteTiles();
                }
            }

            _searchFilter = EditorGUILayout.TextField("Поиск", _searchFilter);

            var filteredIndices = new List<int>();
            for (int i = 0; i < _paletteTiles.Count; i++)
            {
                TileBase tile = _paletteTiles[i];
                if (tile == null) continue;
                if (string.IsNullOrEmpty(_searchFilter) ||
                    tile.name.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    filteredIndices.Add(i);
                }
            }

            if (filteredIndices.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    $"В папке «{_rootFolder}/{SelectedCategoryFolder}» нет тайлов.\n" +
                    "Положите PNG-файлы в эту папку и нажмите «Импорт PNG → Тайлы» (или перетащите готовые Tile-ассеты).",
                    MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }

            float tileBtnSize = 58f;
            int perRow = Mathf.Max(4, Mathf.FloorToInt((position.width - 42f) / (tileBtnSize + 4f)));
            _paletteScroll = EditorGUILayout.BeginScrollView(_paletteScroll, GUILayout.Height(180));

            for (int i = 0; i < filteredIndices.Count; i += perRow)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = 0; j < perRow; j++)
                {
                    int listPos = i + j;
                    if (listPos >= filteredIndices.Count)
                    {
                        GUILayout.FlexibleSpace();
                        continue;
                    }

                    int realIdx = filteredIndices[listPos];
                    TileBase tile = _paletteTiles[realIdx];
                    Sprite tileSprite = GetTileSprite(tile);

                    bool isSelected = realIdx == _selectedTileIndex;
                    Color prevBg = GUI.backgroundColor;
                    if (isSelected) GUI.backgroundColor = new Color(1f, 0.85f, 0.2f);

                    var content = new GUIContent("", tile.name);
                    bool clicked = GUILayout.Button(content, GUILayout.Width(tileBtnSize), GUILayout.Height(tileBtnSize));
                    Rect btnRect = GUILayoutUtility.GetLastRect();
                    DrawSpritePreviewInRect(btnRect, tileSprite, tile);

                    if (clicked)
                    {
                        _selectedTileIndex = realIdx;
                        if (_activeTool == PaintTool.Erase || _activeTool == PaintTool.Eyedropper)
                        {
                            _activeTool = PaintTool.Brush;
                        }
                    }
                    GUI.backgroundColor = prevBg;
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();

            if (_selectedTileIndex >= 0 && _selectedTileIndex < _paletteTiles.Count && _paletteTiles[_selectedTileIndex] != null)
            {
                EditorGUILayout.LabelField($"Выбран: {_paletteTiles[_selectedTileIndex].name}", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawHitboxesSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("5. Хитбоксы и навигация от тайлов", EditorStyles.boldLabel);

            _bakeOneWay = EditorGUILayout.ToggleLeft("Запекать как One-Way платформу (PlatformEffector2D)", _bakeOneWay);
            _disableTilemapColliderOnBake = EditorGUILayout.ToggleLeft("Отключить TilemapCollider2D после запекания", _disableTilemapColliderOnBake);

            Tilemap activeMap = GetActiveTilemap();
            EditorGUI.BeginDisabledGroup(activeMap == null);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Запечь BoxCollider2D из слоя", GUILayout.Height(26)))
            {
                Transform hbRoot = TileLevelBuilderUtility.EnsureHitboxesRoot(_targetGrid);
                int count = TileLevelBuilderUtility.BakeBoxHitboxesFromTilemap(
                    activeMap,
                    hbRoot,
                    SelectedCategoryFolder,
                    _bakeOneWay,
                    _disableTilemapColliderOnBake);
                EditorSceneManager.MarkSceneDirty(activeMap.gameObject.scene);
                ShowNotification(new GUIContent($"Создано хитбоксов: {count}"));
            }

            if (GUILayout.Button("Удалить хитбоксы слоя", GUILayout.Height(26), GUILayout.Width(155)))
            {
                Transform hbRoot = TileLevelBuilderUtility.EnsureHitboxesRoot(_targetGrid);
                int removed = TileLevelBuilderUtility.ClearBakedHitboxesForPrefix(hbRoot, SelectedCategoryFolder);
                EditorSceneManager.MarkSceneDirty(_targetGrid.gameObject.scene);
                ShowNotification(new GUIContent($"Удалено хитбоксов: {removed}"));
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Очистить слой тайлов", GUILayout.Height(24)))
            {
                if (EditorUtility.DisplayDialog(
                    "Очистка слоя",
                    $"Очистить все тайлы на слое «{activeMap.name}»?",
                    "Очистить",
                    "Отмена"))
                {
                    Undo.RecordObject(activeMap, $"Clear {activeMap.name}");
                    activeMap.ClearAllTiles();
                    EditorSceneManager.MarkSceneDirty(activeMap.gameObject.scene);
                }
            }
            EditorGUI.EndDisabledGroup();

            if (GUILayout.Button("Перестроить NavMesh2D", GUILayout.Height(24), GUILayout.Width(165)))
            {
                bool ok = TileLevelBuilderUtility.RebuildNavMeshIfPresent();
                ShowNotification(new GUIContent(ok ? "NavMesh2D обновлён" : "NavMeshSurface не найден"));
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private static Sprite GetTileSprite(TileBase tile)
        {
            if (tile is Tile t) return t.sprite;
            if (tile is RuleTile rt) return rt.m_DefaultSprite;
            return null;
        }

        private static void DrawSpritePreviewInRect(Rect rect, Sprite sprite, TileBase tile)
        {
            Rect inner = new Rect(rect.x + 4f, rect.y + 4f, rect.width - 8f, rect.height - 8f);
            if (sprite != null && sprite.texture != null)
            {
                Texture2D tex = sprite.texture;
                Rect tr = sprite.textureRect;
                Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
                GUI.DrawTextureWithTexCoords(inner, tex, uv, true);
                return;
            }
            Texture2D fallback = AssetPreview.GetAssetPreview(tile);
            if (fallback != null)
            {
                GUI.DrawTexture(inner, fallback, ScaleMode.ScaleToFit);
            }
        }

        private void OnSceneGUI(SceneView sceneView)
        {
            if (!_paintModeEnabled || _targetGrid == null) return;

            Event e = Event.current;
            if (e == null) return;

            HandleKeyboardShortcuts(e);

            // Не перехватываем навигацию камеры (Alt+ЛКМ, ПКМ, СКМ, колесо)
            if (e.alt) return;

            if (!TryGetMouseCell(e.mousePosition, out Vector3Int cell))
            {
                _hasHoveredCell = false;
                return;
            }

            _hasHoveredCell = true;
            _hoveredCell = cell;

            if (e.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            if (e.button == 0)
            {
                HandleLeftMouseInScene(e, cell);
            }

            if (e.type == EventType.Repaint)
            {
                DrawScenePreview();
            }

            DrawSceneOverlayHUD();

            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
            {
                sceneView.Repaint();
            }
        }

        private void HandleKeyboardShortcuts(Event e)
        {
            if (e.type != EventType.KeyDown || e.control || e.alt) return;

            if (e.keyCode == KeyCode.X)
            {
                _flipX = !_flipX;
                e.Use();
                Repaint();
                SceneView.RepaintAll();
                return;
            }
            if (e.keyCode == KeyCode.Y)
            {
                _flipY = !_flipY;
                e.Use();
                Repaint();
                SceneView.RepaintAll();
                return;
            }
            if (e.keyCode == KeyCode.LeftBracket)
            {
                _rotationSteps = (_rotationSteps + 1) % 4;
                e.Use();
                Repaint();
                SceneView.RepaintAll();
                return;
            }
            if (e.keyCode == KeyCode.RightBracket)
            {
                _rotationSteps = (_rotationSteps + 3) % 4;
                e.Use();
                Repaint();
                SceneView.RepaintAll();
                return;
            }

            PaintTool? nextTool = e.keyCode switch
            {
                KeyCode.B => PaintTool.Brush,
                KeyCode.R => PaintTool.Rectangle,
                KeyCode.G => PaintTool.FloodFill,
                KeyCode.E => PaintTool.Erase,
                KeyCode.I => PaintTool.Eyedropper,
                KeyCode.H => PaintTool.Hitbox,
                _ => null
            };

            if (nextTool.HasValue)
            {
                _activeTool = nextTool.Value;
                e.Use();
                Repaint();
            }
        }

        private void HandleLeftMouseInScene(Event e, Vector3Int cell)
        {
            bool eraseOverride = e.shift || _activeTool == PaintTool.Erase;

            if (e.type == EventType.MouseDown)
            {
                _isDragging = true;
                _dragStartCell = cell;
                _lastPaintedCell = new Vector3Int(int.MinValue, int.MinValue, 0);

                if (_activeTool == PaintTool.Eyedropper && !e.shift)
                {
                    PickTileAtCell(cell);
                    _isDragging = false;
                }
                else if (_activeTool == PaintTool.FloodFill && !e.shift)
                {
                    FloodFillAtCell(cell);
                    _isDragging = false;
                }
                else if (eraseOverride || _activeTool == PaintTool.Brush)
                {
                    BeginTilemapUndoStroke(eraseOverride ? "Erase Tiles" : "Paint Tiles");
                    ApplyBrushAtCell(cell, eraseOverride);
                    _lastPaintedCell = cell;
                }

                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _isDragging)
            {
                if ((eraseOverride || _activeTool == PaintTool.Brush) && cell != _lastPaintedCell)
                {
                    ApplyBrushAtCell(cell, eraseOverride);
                    _lastPaintedCell = cell;
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _isDragging)
            {
                if (!eraseOverride && _activeTool == PaintTool.Rectangle)
                {
                    ApplyRectangle(_dragStartCell, cell);
                }
                else if (!eraseOverride && _activeTool == PaintTool.Hitbox)
                {
                    Transform hbRoot = TileLevelBuilderUtility.EnsureHitboxesRoot(_targetGrid);
                    GameObject created = TileLevelBuilderUtility.CreateCustomHitboxRect(_targetGrid, _dragStartCell, cell, hbRoot, _hitboxKind);
                    if (created != null)
                    {
                        Selection.activeGameObject = created;
                        EditorSceneManager.MarkSceneDirty(created.scene);
                    }
                }

                EndTilemapUndoStroke();
                _isDragging = false;
                e.Use();
            }
        }

        private TileBase GetTileToPaint()
        {
            if (_overrideTile != null) return _overrideTile;
            if (_paletteTiles.Count == 0) return null;
            if (_randomFromFolder)
            {
                return _paletteTiles[UnityEngine.Random.Range(0, _paletteTiles.Count)];
            }
            if (_selectedTileIndex >= 0 && _selectedTileIndex < _paletteTiles.Count)
            {
                return _paletteTiles[_selectedTileIndex];
            }
            return _paletteTiles[0];
        }

        private Tilemap EnsureActiveTilemapForEdit()
        {
            Tilemap map = GetActiveTilemap();
            if (map == null && _targetGrid != null)
            {
                map = TileLevelBuilderUtility.EnsureTilemapForCategory(_targetGrid, SelectedCategoryFolder);
            }
            return map;
        }

        private void BeginTilemapUndoStroke(string label)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null) return;
            Undo.IncrementCurrentGroup();
            _paintUndoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(label);
            Undo.RecordObject(map, label);
        }

        private void EndTilemapUndoStroke()
        {
            if (_paintUndoGroup >= 0)
            {
                Undo.CollapseUndoOperations(_paintUndoGroup);
                _paintUndoGroup = -1;
            }
        }

        private Matrix4x4 GetCurrentTileMatrix()
        {
            var rot = Quaternion.Euler(0f, 0f, _rotationSteps * 90f);
            var scale = new Vector3(_flipX ? -1f : 1f, _flipY ? -1f : 1f, 1f);
            return Matrix4x4.TRS(Vector3.zero, rot, scale);
        }

        private void SetTileWithTransform(Tilemap map, Vector3Int pos, TileBase tile)
        {
            map.SetTile(pos, tile);
            if (tile != null && !(tile is RuleTile))
            {
                map.SetTransformMatrix(pos, GetCurrentTileMatrix());
            }
        }

        private void ApplyBrushAtCell(Vector3Int centerCell, bool erase)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null) return;
            if (!erase && _overrideTile == null && _paletteTiles.Count == 0) return;

            if (_paintUndoGroup < 0) Undo.RecordObject(map, erase ? "Erase Tiles" : "Paint Tiles");

            int minOffset = -(_brushSize - 1) / 2;
            int maxOffset = _brushSize / 2;

            for (int dy = minOffset; dy <= maxOffset; dy++)
            {
                for (int dx = minOffset; dx <= maxOffset; dx++)
                {
                    var pos = new Vector3Int(centerCell.x + dx, centerCell.y + dy, 0);
                    SetTileWithTransform(map, pos, erase ? null : GetTileToPaint());
                }
            }

            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        private void ApplyRectangle(Vector3Int cellA, Vector3Int cellB)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null || (_overrideTile == null && _paletteTiles.Count == 0)) return;

            int xMin = Mathf.Min(cellA.x, cellB.x);
            int xMax = Mathf.Max(cellA.x, cellB.x);
            int yMin = Mathf.Min(cellA.y, cellB.y);
            int yMax = Mathf.Max(cellA.y, cellB.y);

            Undo.RecordObject(map, "Paint Tile Rectangle");
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    SetTileWithTransform(map, new Vector3Int(x, y, 0), GetTileToPaint());
                }
            }
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        private void FloodFillAtCell(Vector3Int startCell)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null || (_overrideTile == null && _paletteTiles.Count == 0)) return;

            TileBase replaceTarget = map.GetTile(startCell);
            TileBase fixedTile = _randomFromFolder ? null : GetTileToPaint();
            if (! _randomFromFolder && replaceTarget == fixedTile) return;

            Undo.RecordObject(map, "Flood Fill Tiles");

            var queue = new Queue<Vector3Int>();
            var visited = new HashSet<Vector3Int>();
            queue.Enqueue(startCell);
            visited.Add(startCell);

            // Ограничиваем заливку границами уровня + отступ, если заполняем пустое пространство
            map.CompressBounds();
            BoundsInt bounds = map.cellBounds;
            int margin = 12;
            int minX = Mathf.Min(bounds.xMin, startCell.x) - margin;
            int maxX = Mathf.Max(bounds.xMax, startCell.x) + margin;
            int minY = Mathf.Min(bounds.yMin, startCell.y) - margin;
            int maxY = Mathf.Max(bounds.yMax, startCell.y) + margin;

            int filled = 0;
            while (queue.Count > 0 && filled < MaxFloodFillCells)
            {
                Vector3Int cur = queue.Dequeue();
                SetTileWithTransform(map, cur, _randomFromFolder ? GetTileToPaint() : fixedTile);
                filled++;

                TryEnqueue(cur + Vector3Int.right);
                TryEnqueue(cur + Vector3Int.left);
                TryEnqueue(cur + Vector3Int.up);
                TryEnqueue(cur + Vector3Int.down);
            }

            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);

            void TryEnqueue(Vector3Int next)
            {
                if (next.x < minX || next.x > maxX || next.y < minY || next.y > maxY) return;
                if (visited.Contains(next)) return;
                if (map.GetTile(next) != replaceTarget) return;
                visited.Add(next);
                queue.Enqueue(next);
            }
        }

        private void PickTileAtCell(Vector3Int cell)
        {
            Tilemap map = GetActiveTilemap();
            if (map == null) return;

            TileBase picked = map.GetTile(cell);
            if (picked == null) return;

            int idx = _paletteTiles.IndexOf(picked);
            if (idx >= 0)
            {
                _selectedTileIndex = idx;
                _activeTool = PaintTool.Brush;
                Repaint();
            }
        }

        private bool TryGetMouseCell(Vector2 mouseGuiPos, out Vector3Int cell)
        {
            cell = Vector3Int.zero;
            if (_targetGrid == null) return false;

            Ray ray = HandleUtility.GUIPointToWorldRay(mouseGuiPos);
            var plane = new Plane(_targetGrid.transform.forward, _targetGrid.transform.position);
            if (!plane.Raycast(ray, out float enter)) return false;

            Vector3 worldPoint = ray.GetPoint(enter);
            cell = _targetGrid.WorldToCell(worldPoint);
            cell.z = 0;
            return true;
        }

        private void DrawScenePreview()
        {
            if (!_hasHoveredCell || _targetGrid == null) return;

            bool eraseOverride = Event.current.shift || _activeTool == PaintTool.Erase;
            Vector3Int minCell;
            Vector3Int maxCell;

            if (_isDragging && (_activeTool == PaintTool.Rectangle || _activeTool == PaintTool.Hitbox) && !eraseOverride)
            {
                minCell = new Vector3Int(Mathf.Min(_dragStartCell.x, _hoveredCell.x), Mathf.Min(_dragStartCell.y, _hoveredCell.y), 0);
                maxCell = new Vector3Int(Mathf.Max(_dragStartCell.x, _hoveredCell.x), Mathf.Max(_dragStartCell.y, _hoveredCell.y), 0);
            }
            else if (eraseOverride || _activeTool == PaintTool.Brush)
            {
                int minOffset = -(_brushSize - 1) / 2;
                int maxOffset = _brushSize / 2;
                minCell = new Vector3Int(_hoveredCell.x + minOffset, _hoveredCell.y + minOffset, 0);
                maxCell = new Vector3Int(_hoveredCell.x + maxOffset, _hoveredCell.y + maxOffset, 0);
            }
            else
            {
                minCell = _hoveredCell;
                maxCell = _hoveredCell;
            }

            Vector3 cellSize = _targetGrid.cellSize;
            Vector3 pMin = _targetGrid.CellToWorld(minCell);
            Vector3 pMax = _targetGrid.CellToWorld(maxCell + new Vector3Int(1, 1, 0));
            var rect = new Rect(pMin.x, pMin.y, pMax.x - pMin.x, pMax.y - pMin.y);

            Color fillColor = eraseOverride
                ? new Color(1f, 0.25f, 0.25f, 0.22f)
                : (_activeTool == PaintTool.Hitbox ? new Color(0.25f, 1f, 0.45f, 0.22f) : new Color(0.25f, 0.85f, 1f, 0.22f));
            Color outlineColor = new Color(fillColor.r, fillColor.g, fillColor.b, 0.95f);

            Handles.DrawSolidRectangleWithOutline(rect, fillColor, outlineColor);
        }

        private void DrawSceneOverlayHUD()
        {
            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(12, 12, 390, 48), EditorStyles.helpBox);
            string toolStr = Event.current.shift ? "Ластик (Shift)" : _activeTool.ToString();
            string transformStr = "";
            if (_flipX) transformStr += " FlipX";
            if (_flipY) transformStr += " FlipY";
            if (_rotationSteps != 0) transformStr += $" {_rotationSteps * 90}°";
            string layerTitle = !string.IsNullOrEmpty(_quickModeLabel) ? _quickModeLabel : $"Слой: {SelectedCategoryFolder}";
            GUILayout.Label($"{layerTitle}  |  {toolStr}{transformStr}", EditorStyles.boldLabel);
            GUILayout.Label($"Ячейка: ({_hoveredCell.x}, {_hoveredCell.y})  |  ЛКМ — рисовать, Shift+ЛКМ — стереть", EditorStyles.miniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
#endif
