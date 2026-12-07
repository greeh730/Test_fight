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

        private List<TileBase> _paletteTiles = new List<TileBase>();
        private int _selectedTileIndex = 0;
        private string _searchFilter = string.Empty;

        private bool _paintModeEnabled = false;
        private PaintTool _activeTool = PaintTool.Brush;
        private int _brushSize = 1;
        private bool _randomFromFolder = false;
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

        [MenuItem("Tools/Level/Tile Level Builder", priority = 25)]
        public static void OpenWindow()
        {
            var win = GetWindow<TileLevelBuilderWindow>();
            win.titleContent = new GUIContent("Tile Level Builder");
            win.minSize = new Vector2(360f, 520f);
            win.Show();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            RefreshFoldersAndTiles();
            if (_targetGrid == null)
            {
                var existing = GameObject.Find(TileLevelBuilderUtility.DefaultGridName);
                if (existing != null) _targetGrid = existing.GetComponent<Grid>();
            }
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            _isDragging = false;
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
                _paletteTiles.Clear();
                return;
            }

            string folderName = _categoryFolders[_selectedCategoryIndex];
            string fullFolder = $"{TileLevelBuilderUtility.NormalizeAssetFolderPath(_rootFolder)}/{folderName}";
            _paletteTiles = TileLevelBuilderUtility.LoadTilesInFolder(fullFolder);

            if (_selectedTileIndex >= _paletteTiles.Count)
            {
                _selectedTileIndex = Mathf.Max(0, _paletteTiles.Count - 1);
            }
        }

        private string SelectedCategoryFolder =>
            _categoryFolders.Count > 0 ? _categoryFolders[_selectedCategoryIndex] : "Floor";

        private Tilemap GetActiveTilemap()
        {
            if (_targetGrid == null) return null;
            string folder = SelectedCategoryFolder;
            string tmName = TileLevelBuilderUtility.TryFindLayerInfoByFolder(folder, out TileLayerInfo info)
                ? info.TilemapName
                : $"Tilemap_{folder}";

            Transform child = _targetGrid.transform.Find(tmName);
            return child != null ? child.GetComponent<Tilemap>() : null;
        }

        private void OnGUI()
        {
            _mainScroll = EditorGUILayout.BeginScrollView(_mainScroll);

            DrawLibrarySection();
            EditorGUILayout.Space(6);
            DrawSceneLayersSection();
            EditorGUILayout.Space(6);
            DrawToolsSection();
            EditorGUILayout.Space(6);
            DrawPaletteSection();
            EditorGUILayout.Space(6);
            DrawHitboxesSection();

            EditorGUILayout.EndScrollView();
        }

        private void DrawLibrarySection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("1. Библиотека тайлов по папкам", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _rootFolder = EditorGUILayout.TextField("Корневая папка", _rootFolder);
            if (EditorGUI.EndChangeCheck())
            {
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
                        _selectedCategoryIndex = idx;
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
            EditorGUILayout.LabelField($"4. Палитра: {SelectedCategoryFolder} ({_paletteTiles.Count})", EditorStyles.boldLabel);
            EditorGUILayout.EndHorizontal();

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
                    Texture2D preview = GetTilePreviewTexture(tile);

                    bool isSelected = realIdx == _selectedTileIndex;
                    Color prevBg = GUI.backgroundColor;
                    if (isSelected) GUI.backgroundColor = new Color(1f, 0.85f, 0.2f);

                    var content = new GUIContent(preview, tile.name);
                    if (GUILayout.Button(content, GUILayout.Width(tileBtnSize), GUILayout.Height(tileBtnSize)))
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

        private static Texture2D GetTilePreviewTexture(TileBase tile)
        {
            if (tile == null) return null;
            if (tile is Tile t && t.sprite != null)
            {
                Texture2D preview = AssetPreview.GetAssetPreview(t.sprite);
                if (preview != null) return preview;
                return t.sprite.texture;
            }
            return AssetPreview.GetAssetPreview(tile);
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

        private void ApplyBrushAtCell(Vector3Int centerCell, bool erase)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null) return;
            if (!erase && _paletteTiles.Count == 0) return;

            if (_paintUndoGroup < 0) Undo.RecordObject(map, erase ? "Erase Tiles" : "Paint Tiles");

            int minOffset = -(_brushSize - 1) / 2;
            int maxOffset = _brushSize / 2;

            for (int dy = minOffset; dy <= maxOffset; dy++)
            {
                for (int dx = minOffset; dx <= maxOffset; dx++)
                {
                    var pos = new Vector3Int(centerCell.x + dx, centerCell.y + dy, 0);
                    map.SetTile(pos, erase ? null : GetTileToPaint());
                }
            }

            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        private void ApplyRectangle(Vector3Int cellA, Vector3Int cellB)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null || _paletteTiles.Count == 0) return;

            int xMin = Mathf.Min(cellA.x, cellB.x);
            int xMax = Mathf.Max(cellA.x, cellB.x);
            int yMin = Mathf.Min(cellA.y, cellB.y);
            int yMax = Mathf.Max(cellA.y, cellB.y);

            Undo.RecordObject(map, "Paint Tile Rectangle");
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    map.SetTile(new Vector3Int(x, y, 0), GetTileToPaint());
                }
            }
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        private void FloodFillAtCell(Vector3Int startCell)
        {
            Tilemap map = EnsureActiveTilemapForEdit();
            if (map == null || _paletteTiles.Count == 0) return;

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
                map.SetTile(cur, _randomFromFolder ? GetTileToPaint() : fixedTile);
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
            GUILayout.BeginArea(new Rect(12, 12, 310, 46), EditorStyles.helpBox);
            string toolStr = Event.current.shift ? "Ластик (Shift)" : _activeTool.ToString();
            GUILayout.Label($"Слой: {SelectedCategoryFolder}  |  Инструмент: {toolStr}", EditorStyles.boldLabel);
            GUILayout.Label($"Ячейка: ({_hoveredCell.x}, {_hoveredCell.y})  |  Alt+ЛКМ — вращение камеры", EditorStyles.miniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
#endif
