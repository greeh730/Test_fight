#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TestFight.Editor
{
    /// <summary>
    /// Свободный холст без сетки (Tools/Level/Free Canvas Builder (Без сетки)):
    /// расстановка отдельных спрайтов (Штамп) или растягивание повторяющихся блоков (Tiled),
    /// поворот, отражение, настройка привязки (или вообще без неё), слоёв и коллайдеров.
    /// </summary>
    public class FreeCanvasLevelBuilderWindow : EditorWindow
    {
        private enum FreeTool
        {
            Stamp = 0,
            TiledRect = 1,
            Erase = 2
        }

        private enum SnapPreset
        {
            Free = 0,
            Px1 = 1,
            Px8 = 2,
            Px16 = 3,
            Px32 = 4,
            Px64 = 5
        }

        private enum ColliderPreset
        {
            None = 0,
            SolidBox = 1,
            OneWayPlatform = 2,
            TriggerZone = 3
        }

        private const string CanvasRootName = "Level_FreeCanvas";
        private static readonly string[] SnapLabels = { "Нет (свободно)", "1 px", "8 px", "16 px", "32 px", "64 px (1м)" };
        private static readonly float[] SnapSteps = { 0f, 1f / 64f, 8f / 64f, 16f / 64f, 32f / 64f, 1f };

        [SerializeField] private string _sourceFolder = "Assets/LevelTiles";
        [SerializeField] private string _searchFilter = string.Empty;
        [SerializeField] private bool _placementEnabled = false;
        [SerializeField] private FreeTool _activeTool = FreeTool.Stamp;
        [SerializeField] private SnapPreset _snapPreset = SnapPreset.Free;
        [SerializeField] private ColliderPreset _colliderPreset = ColliderPreset.SolidBox;
        [SerializeField] private int _sortingOrder = 0;
        [SerializeField] private string _groupName = "WallsAndFloor";
        [SerializeField] private bool _flipX = false;
        [SerializeField] private bool _flipY = false;
        [SerializeField] private float _rotationDeg = 0f;
        [SerializeField] private float _uniformScale = 1f;

        private readonly List<string> _categoryFolders = new List<string>();
        private int _selectedCategoryIndex = 0;
        private readonly List<string> _subfolders = new List<string>();
        private int _selectedSubfolderIndex = 0;
        private readonly List<Sprite> _sprites = new List<Sprite>();
        private int _selectedSpriteIndex = 0;

        private Vector2 _mainScroll;
        private Vector2 _paletteScroll;

        // Состояние Scene View
        private bool _hasMousePos;
        private Vector2 _mouseWorldPos;
        private bool _isDraggingRect;
        private Vector2 _dragStartWorld;

        [MenuItem("Tools/Level/Free Canvas Builder (Без сетки)", priority = 24)]
        public static void OpenWindow()
        {
            var win = GetWindow<FreeCanvasLevelBuilderWindow>();
            win.titleContent = new GUIContent("Free Canvas Builder");
            win.minSize = new Vector2(370f, 540f);
            win.Show();
            win.Focus();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            LevelDarkeningToggle.StateChanged += OnDarkeningStateChanged;
            RefreshFoldersAndSprites();
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            LevelDarkeningToggle.StateChanged -= OnDarkeningStateChanged;
            _isDraggingRect = false;
        }

        private void OnDarkeningStateChanged(bool _)
        {
            Repaint();
        }

        public void RefreshFoldersAndSprites()
        {
            _sourceFolder = TileLevelBuilderUtility.NormalizeAssetFolderPath(_sourceFolder);
            _categoryFolders.Clear();

            if (AssetDatabase.IsValidFolder(_sourceFolder))
            {
                string[] subs = AssetDatabase.GetSubFolders(_sourceFolder);
                Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < subs.Length; i++)
                {
                    string name = Path.GetFileName(subs[i]);
                    if (string.Equals(name, "_Tiles", StringComparison.OrdinalIgnoreCase)) continue;
                    _categoryFolders.Add(name);
                }
            }

            if (_selectedCategoryIndex < 0 || _selectedCategoryIndex >= _categoryFolders.Count)
            {
                _selectedCategoryIndex = 0;
            }

            RefreshSubfoldersAndSprites();
        }

        private void RefreshSubfoldersAndSprites()
        {
            _subfolders.Clear();
            _sprites.Clear();

            string targetFolder = _sourceFolder;
            if (_categoryFolders.Count > 0)
            {
                targetFolder = $"{_sourceFolder}/{_categoryFolders[_selectedCategoryIndex]}";
                var foundSubs = TileLevelBuilderUtility.GetSubfoldersInCategory(targetFolder);
                _subfolders.AddRange(foundSubs);
            }

            string scanFolder = targetFolder;
            bool recursive = true;
            if (_subfolders.Count > 0)
            {
                int maxIdx = _subfolders.Count + 1;
                if (_selectedSubfolderIndex < 0 || _selectedSubfolderIndex > maxIdx) _selectedSubfolderIndex = 0;

                if (_selectedSubfolderIndex == 1)
                {
                    recursive = false;
                }
                else if (_selectedSubfolderIndex >= 2)
                {
                    scanFolder = $"{targetFolder}/{_subfolders[_selectedSubfolderIndex - 2]}";
                    recursive = false;
                }
            }
            else
            {
                _selectedSubfolderIndex = 0;
            }

            LoadSpritesFromFolder(scanFolder, recursive, _sprites);
            if (_selectedSpriteIndex >= _sprites.Count)
            {
                _selectedSpriteIndex = Mathf.Max(0, _sprites.Count - 1);
            }
        }

        public static void LoadSpritesFromFolder(string folderPath, bool recursive, List<Sprite> output)
        {
            output.Clear();
            if (!AssetDatabase.IsValidFolder(folderPath)) return;

            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath });
            var seen = new HashSet<string>();

            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                if (!seen.Add(path)) continue;

                if (!recursive)
                {
                    string dir = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
                    if (!string.Equals(dir, folderPath, StringComparison.OrdinalIgnoreCase)) continue;
                }

                UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
                for (int a = 0; a < assets.Length; a++)
                {
                    if (assets[a] is Sprite sp && sp != null)
                    {
                        output.Add(sp);
                    }
                }
            }

            output.Sort((a, b) => CompareSpriteNamesNaturally(a.name, b.name));
        }

        private static int CompareSpriteNamesNaturally(string a, string b)
        {
            int idxA = a.LastIndexOf('_');
            int idxB = b.LastIndexOf('_');
            if (idxA > 0 && idxB > 0 &&
                string.Equals(a.Substring(0, idxA), b.Substring(0, idxB), StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(a.Substring(idxA + 1), out int numA) &&
                int.TryParse(b.Substring(idxB + 1), out int numB))
            {
                return numA.CompareTo(numB);
            }
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private Sprite SelectedSprite =>
            _selectedSpriteIndex >= 0 && _selectedSpriteIndex < _sprites.Count ? _sprites[_selectedSpriteIndex] : null;

        private void OnGUI()
        {
            _mainScroll = EditorGUILayout.BeginScrollView(_mainScroll);

            LevelDarkeningToggle.DrawEditorToggleButton();
            EditorGUILayout.Space(4);

            DrawSourceSection();
            EditorGUILayout.Space(6);
            DrawPlacementToolsSection();
            EditorGUILayout.Space(6);
            DrawLayerAndTransformSection();
            EditorGUILayout.Space(6);
            DrawPaletteSection();
            EditorGUILayout.Space(6);
            DrawUtilitySection();

            EditorGUILayout.EndScrollView();
        }

        private void DrawSourceSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("1. Источник спрайтов", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            Color oldBg = GUI.backgroundColor;

            GUI.backgroundColor = _sourceFolder.Contains("LevelTiles") ? new Color(0.4f, 0.88f, 1f) : oldBg;
            if (GUILayout.Button("LevelTiles", GUILayout.Height(26)))
            {
                _sourceFolder = "Assets/LevelTiles";
                _selectedCategoryIndex = 0;
                _selectedSubfolderIndex = 0;
                RefreshFoldersAndSprites();
            }

            GUI.backgroundColor = _sourceFolder.Contains("New_tilest") ? new Color(1f, 0.84f, 0.35f) : oldBg;
            if (GUILayout.Button("New_tilest", GUILayout.Height(26)))
            {
                _sourceFolder = "Assets/New_tilest";
                _selectedCategoryIndex = 0;
                _selectedSubfolderIndex = 0;
                RefreshFoldersAndSprites();
            }

            GUI.backgroundColor = oldBg;
            if (GUILayout.Button("Обновить", GUILayout.Width(76), GUILayout.Height(26)))
            {
                RefreshFoldersAndSprites();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUI.BeginChangeCheck();
            _sourceFolder = EditorGUILayout.TextField("Папка", _sourceFolder);
            if (EditorGUI.EndChangeCheck())
            {
                _selectedCategoryIndex = 0;
                _selectedSubfolderIndex = 0;
                RefreshFoldersAndSprites();
            }

            if (_categoryFolders.Count > 0)
            {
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
                        string display = TileLevelBuilderUtility.TryFindLayerInfoByFolder(folderName, out TileLayerInfo info)
                            ? info.DisplayName
                            : folderName;

                        GUI.backgroundColor = idx == _selectedCategoryIndex ? new Color(0.45f, 0.92f, 1f) : oldBg;
                        if (GUILayout.Button(display, GUILayout.Height(24)))
                        {
                            _selectedCategoryIndex = idx;
                            _selectedSubfolderIndex = 0;
                            ApplyLayerDefaultsForFolder(folderName);
                            RefreshSubfoldersAndSprites();
                        }
                        GUI.backgroundColor = oldBg;
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }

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
                    RefreshSubfoldersAndSprites();
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void ApplyLayerDefaultsForFolder(string folderName)
        {
            if (string.Equals(folderName, "Background", StringComparison.OrdinalIgnoreCase))
            {
                _sortingOrder = -95;
                _colliderPreset = ColliderPreset.None;
                _groupName = "Background";
            }
            else if (string.Equals(folderName, "Decor", StringComparison.OrdinalIgnoreCase))
            {
                _sortingOrder = -50;
                _colliderPreset = ColliderPreset.None;
                _groupName = "Decor";
            }
            else if (string.Equals(folderName, "Platforms", StringComparison.OrdinalIgnoreCase))
            {
                _sortingOrder = 1;
                _colliderPreset = ColliderPreset.OneWayPlatform;
                _groupName = "Platforms";
            }
            else
            {
                _sortingOrder = 0;
                _colliderPreset = ColliderPreset.SolidBox;
                _groupName = "WallsAndFloor";
            }
        }

        private void DrawPlacementToolsSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("2. Режим холста (без сетки)", EditorStyles.boldLabel);

            Color oldBg = GUI.backgroundColor;
            GUI.backgroundColor = _placementEnabled ? new Color(0.4f, 0.95f, 0.45f) : new Color(0.85f, 0.85f, 0.85f);
            string toggleLabel = _placementEnabled
                ? "Режим расстановки: ВКЛ (ЛКМ — поставить, Shift+ЛКМ — удалить)"
                : "Режим расстановки: ВЫКЛ (нажмите, чтобы рисовать)";
            if (GUILayout.Button(toggleLabel, GUILayout.Height(30)))
            {
                _placementEnabled = !_placementEnabled;
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = oldBg;

            string[] toolNames = { "Штамп (1)", "Растянуть Tiled (2)", "Ластик (3)" };
            _activeTool = (FreeTool)GUILayout.SelectionGrid((int)_activeTool, toolNames, 3, GUILayout.Height(28));

            _snapPreset = (SnapPreset)EditorGUILayout.Popup("Привязка к шагу", (int)_snapPreset, SnapLabels);

            EditorGUILayout.EndVertical();
        }

        private void DrawLayerAndTransformSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("3. Слой, коллайдер и поворот", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Фон (-95)")) { _sortingOrder = -95; _colliderPreset = ColliderPreset.None; _groupName = "Background"; }
            if (GUILayout.Button("Декор (-50)")) { _sortingOrder = -50; _colliderPreset = ColliderPreset.None; _groupName = "Decor"; }
            if (GUILayout.Button("Пол/Стены (0)")) { _sortingOrder = 0; _colliderPreset = ColliderPreset.SolidBox; _groupName = "WallsAndFloor"; }
            if (GUILayout.Button("Платф. (+1)")) { _sortingOrder = 1; _colliderPreset = ColliderPreset.OneWayPlatform; _groupName = "Platforms"; }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _sortingOrder = EditorGUILayout.IntField("Order in Layer", _sortingOrder);
            _groupName = EditorGUILayout.TextField("Папка в Hierarchy", _groupName);
            EditorGUILayout.EndHorizontal();

            _colliderPreset = (ColliderPreset)EditorGUILayout.EnumPopup("Коллайдер объекта", _colliderPreset);

            EditorGUILayout.BeginHorizontal();
            Color oldBg = GUI.backgroundColor;
            GUI.backgroundColor = _flipX ? new Color(0.45f, 0.88f, 1f) : oldBg;
            if (GUILayout.Button("Flip X (X)", GUILayout.Height(24))) { _flipX = !_flipX; SceneView.RepaintAll(); }

            GUI.backgroundColor = _flipY ? new Color(0.45f, 0.88f, 1f) : oldBg;
            if (GUILayout.Button("Flip Y (Y)", GUILayout.Height(24))) { _flipY = !_flipY; SceneView.RepaintAll(); }
            GUI.backgroundColor = oldBg;

            if (GUILayout.Button("-90°", GUILayout.Width(42), GUILayout.Height(24))) { _rotationDeg = Mathf.Repeat(_rotationDeg + 90f, 360f); SceneView.RepaintAll(); }
            if (GUILayout.Button("+90°", GUILayout.Width(42), GUILayout.Height(24))) { _rotationDeg = Mathf.Repeat(_rotationDeg - 90f, 360f); SceneView.RepaintAll(); }
            if (GUILayout.Button("Сброс", GUILayout.Width(50), GUILayout.Height(24)))
            {
                _flipX = false;
                _flipY = false;
                _rotationDeg = 0f;
                _uniformScale = 1f;
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _rotationDeg = EditorGUILayout.FloatField("Поворот (°)", _rotationDeg);
            _uniformScale = Mathf.Max(0.1f, EditorGUILayout.FloatField("Масштаб", _uniformScale));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawPaletteSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"4. Спрайты ({_sprites.Count})", EditorStyles.boldLabel);

            _searchFilter = EditorGUILayout.TextField("Поиск", _searchFilter);

            var filtered = new List<int>();
            for (int i = 0; i < _sprites.Count; i++)
            {
                Sprite sp = _sprites[i];
                if (sp == null) continue;
                if (string.IsNullOrEmpty(_searchFilter) ||
                    sp.name.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    filtered.Add(i);
                }
            }

            if (filtered.Count == 0)
            {
                EditorGUILayout.HelpBox($"В папке «{_sourceFolder}» не найдено спрайтов.", MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }

            float btnSize = 58f;
            int perRow = Mathf.Max(4, Mathf.FloorToInt((position.width - 42f) / (btnSize + 4f)));
            _paletteScroll = EditorGUILayout.BeginScrollView(_paletteScroll, GUILayout.Height(210));

            Color oldBg = GUI.backgroundColor;
            for (int i = 0; i < filtered.Count; i += perRow)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = 0; j < perRow; j++)
                {
                    int listPos = i + j;
                    if (listPos >= filtered.Count)
                    {
                        GUILayout.FlexibleSpace();
                        continue;
                    }

                    int realIdx = filtered[listPos];
                    Sprite sp = _sprites[realIdx];
                    GUI.backgroundColor = realIdx == _selectedSpriteIndex ? new Color(1f, 0.85f, 0.2f) : oldBg;

                    bool clicked = GUILayout.Button(new GUIContent("", sp.name), GUILayout.Width(btnSize), GUILayout.Height(btnSize));
                    Rect btnRect = GUILayoutUtility.GetLastRect();
                    DrawSpriteSlice(btnRect, sp, 1f);

                    if (clicked)
                    {
                        _selectedSpriteIndex = realIdx;
                        if (_activeTool == FreeTool.Erase) _activeTool = FreeTool.Stamp;
                        SceneView.RepaintAll();
                    }
                    GUI.backgroundColor = oldBg;
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndScrollView();

            if (SelectedSprite != null)
            {
                EditorGUILayout.LabelField($"Выбран: {SelectedSprite.name} ({SelectedSprite.rect.width}×{SelectedSprite.rect.height} px)", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawUtilitySection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Перестроить NavMesh2D", GUILayout.Height(26)))
            {
                bool ok = TileLevelBuilderUtility.RebuildNavMeshIfPresent();
                ShowNotification(new GUIContent(ok ? "NavMesh2D обновлён" : "NavMeshSurface не найден"));
            }
            if (GUILayout.Button("Выделить Level_FreeCanvas", GUILayout.Height(26)))
            {
                var root = GameObject.Find(CanvasRootName);
                if (root != null) Selection.activeGameObject = root;
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private static void DrawSpriteSlice(Rect rect, Sprite sp, float alpha)
        {
            if (sp == null || sp.texture == null) return;
            Rect inner = new Rect(rect.x + 4f, rect.y + 4f, rect.width - 8f, rect.height - 8f);
            if (inner.width <= 1f || inner.height <= 1f) return;

            Texture2D tex = sp.texture;
            Rect tr = sp.textureRect;
            Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(inner, tex, uv, true);
            GUI.color = prev;
        }

        private void OnSceneGUI(SceneView sceneView)
        {
            if (!_placementEnabled) return;

            Event e = Event.current;
            if (e == null) return;

            HandleSceneShortcuts(e);
            if (e.alt) return;

            if (!TryGetMouseWorldPos(e.mousePosition, out Vector2 rawWorld))
            {
                _hasMousePos = false;
                return;
            }

            _hasMousePos = true;
            _mouseWorldPos = ApplySnap(rawWorld);

            if (e.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            if (e.button == 0)
            {
                HandleSceneMouse(e, rawWorld);
            }

            if (e.type == EventType.Repaint)
            {
                DrawSceneGhostPreview(sceneView);
            }

            DrawSceneHud();

            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag)
            {
                sceneView.Repaint();
            }
        }

        private void HandleSceneShortcuts(Event e)
        {
            if (e.type != EventType.KeyDown || e.control || e.alt) return;

            bool used = true;
            switch (e.keyCode)
            {
                case KeyCode.Alpha1: _activeTool = FreeTool.Stamp; break;
                case KeyCode.Alpha2: _activeTool = FreeTool.TiledRect; break;
                case KeyCode.Alpha3: _activeTool = FreeTool.Erase; break;
                case KeyCode.X: _flipX = !_flipX; break;
                case KeyCode.Y: _flipY = !_flipY; break;
                case KeyCode.LeftBracket: _rotationDeg = Mathf.Repeat(_rotationDeg + 90f, 360f); break;
                case KeyCode.RightBracket: _rotationDeg = Mathf.Repeat(_rotationDeg - 90f, 360f); break;
                case KeyCode.Q: _rotationDeg = Mathf.Repeat(_rotationDeg + 15f, 360f); break;
                case KeyCode.E: _rotationDeg = Mathf.Repeat(_rotationDeg - 15f, 360f); break;
                default: used = false; break;
            }

            if (used)
            {
                e.Use();
                Repaint();
                SceneView.RepaintAll();
            }
        }

        private void HandleSceneMouse(Event e, Vector2 rawWorld)
        {
            bool eraseMode = e.shift || _activeTool == FreeTool.Erase;

            if (e.type == EventType.MouseDown)
            {
                if (eraseMode)
                {
                    EraseCanvasObjectAt(rawWorld);
                }
                else if (_activeTool == FreeTool.Stamp)
                {
                    PlaceStampSprite(_mouseWorldPos);
                }
                else if (_activeTool == FreeTool.TiledRect)
                {
                    _isDraggingRect = true;
                    _dragStartWorld = _mouseWorldPos;
                }
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _isDraggingRect)
            {
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _isDraggingRect)
            {
                _isDraggingRect = false;
                if (!eraseMode && _activeTool == FreeTool.TiledRect)
                {
                    PlaceTiledSpriteRect(_dragStartWorld, _mouseWorldPos);
                }
                e.Use();
            }
        }

        private Transform EnsureGroupParent()
        {
            GameObject root = GameObject.Find(CanvasRootName);
            if (root == null)
            {
                root = new GameObject(CanvasRootName);
                Undo.RegisterCreatedObjectUndo(root, $"Create {CanvasRootName}");
            }

            string cleanGroup = string.IsNullOrWhiteSpace(_groupName) ? "Default" : _groupName.Trim();
            Transform group = root.transform.Find(cleanGroup);
            if (group == null)
            {
                var grpGo = new GameObject(cleanGroup);
                Undo.RegisterCreatedObjectUndo(grpGo, $"Create {cleanGroup}");
                grpGo.transform.SetParent(root.transform, false);
                group = grpGo.transform;
            }
            return group;
        }

        private void PlaceStampSprite(Vector2 pos)
        {
            Sprite sp = SelectedSprite;
            if (sp == null) return;

            Transform parent = EnsureGroupParent();
            var go = new GameObject(sp.name);
            Undo.RegisterCreatedObjectUndo(go, $"Place {sp.name}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, _rotationDeg);
            go.transform.localScale = Vector3.one * _uniformScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.flipX = _flipX;
            sr.flipY = _flipY;
            sr.sortingOrder = _sortingOrder;
            sr.drawMode = SpriteDrawMode.Simple;

            AttachColliderIfNeeded(go, autoTiling: false);
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        private void PlaceTiledSpriteRect(Vector2 cornerA, Vector2 cornerB)
        {
            Sprite sp = SelectedSprite;
            if (sp == null) return;

            float w = Mathf.Abs(cornerB.x - cornerA.x);
            float h = Mathf.Abs(cornerB.y - cornerA.y);
            if (w < 0.08f || h < 0.08f)
            {
                // Если просто кликнули в режиме TiledRect — ставим размером в 1 спрайт
                w = Mathf.Max(0.2f, sp.bounds.size.x * _uniformScale);
                h = Mathf.Max(0.2f, sp.bounds.size.y * _uniformScale);
                cornerA = cornerB - new Vector2(w * 0.5f, h * 0.5f);
                cornerB = cornerB + new Vector2(w * 0.5f, h * 0.5f);
            }

            Vector2 center = (cornerA + cornerB) * 0.5f;
            Transform parent = EnsureGroupParent();
            var go = new GameObject($"{sp.name}_Tiled");
            Undo.RegisterCreatedObjectUndo(go, $"Place Tiled {sp.name}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(center.x, center.y, 0f);
            go.transform.localScale = Vector3.one;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.flipX = _flipX;
            sr.flipY = _flipY;
            sr.sortingOrder = _sortingOrder;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = new Vector2(w / _uniformScale, h / _uniformScale);
            go.transform.localScale = Vector3.one * _uniformScale;

            AttachColliderIfNeeded(go, autoTiling: true);
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        private void AttachColliderIfNeeded(GameObject go, bool autoTiling)
        {
            if (_colliderPreset == ColliderPreset.None) return;

            var box = go.AddComponent<BoxCollider2D>();
            if (autoTiling)
            {
                box.autoTiling = true;
            }

            if (_colliderPreset == ColliderPreset.TriggerZone)
            {
                box.isTrigger = true;
            }
            else if (_colliderPreset == ColliderPreset.OneWayPlatform)
            {
                box.usedByEffector = true;
                var eff = go.AddComponent<PlatformEffector2D>();
                eff.useOneWay = true;
                eff.surfaceArc = 170f;
            }
        }

        private static void EraseCanvasObjectAt(Vector2 worldPos)
        {
            GameObject root = GameObject.Find(CanvasRootName);
            if (root == null) return;

            SpriteRenderer best = null;
            int bestOrder = int.MinValue;
            float bestDistSq = float.MaxValue;

            var renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null) continue;
                Bounds b = sr.bounds;
                b.Expand(new Vector3(0.05f, 0.05f, 10f));
                if (!b.Contains(new Vector3(worldPos.x, worldPos.y, b.center.z))) continue;

                float d2 = ((Vector2)sr.transform.position - worldPos).sqrMagnitude;
                if (sr.sortingOrder > bestOrder || (sr.sortingOrder == bestOrder && d2 < bestDistSq))
                {
                    bestOrder = sr.sortingOrder;
                    bestDistSq = d2;
                    best = sr;
                }
            }

            if (best != null)
            {
                var scene = best.gameObject.scene;
                Undo.DestroyObjectImmediate(best.gameObject);
                EditorSceneManager.MarkSceneDirty(scene);
            }
        }

        private Vector2 ApplySnap(Vector2 raw)
        {
            float step = SnapSteps[(int)_snapPreset];
            if (step <= 0f) return raw;
            return new Vector2(Mathf.Round(raw.x / step) * step, Mathf.Round(raw.y / step) * step);
        }

        private static bool TryGetMouseWorldPos(Vector2 mouseGuiPos, out Vector2 worldPos)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mouseGuiPos);
            var plane = new Plane(Vector3.forward, Vector3.zero);
            if (!plane.Raycast(ray, out float enter))
            {
                worldPos = Vector2.zero;
                return false;
            }
            Vector3 pt = ray.GetPoint(enter);
            worldPos = new Vector2(pt.x, pt.y);
            return true;
        }

        private void DrawSceneGhostPreview(SceneView sceneView)
        {
            if (!_hasMousePos) return;

            bool eraseMode = Event.current.shift || _activeTool == FreeTool.Erase;
            if (eraseMode)
            {
                Handles.color = new Color(1f, 0.3f, 0.3f, 0.9f);
                Handles.DrawWireDisc(_mouseWorldPos, Vector3.forward, 0.35f);
                return;
            }

            if (_activeTool == FreeTool.TiledRect && _isDraggingRect)
            {
                float xMin = Mathf.Min(_dragStartWorld.x, _mouseWorldPos.x);
                float yMin = Mathf.Min(_dragStartWorld.y, _mouseWorldPos.y);
                float w = Mathf.Abs(_mouseWorldPos.x - _dragStartWorld.x);
                float h = Mathf.Abs(_mouseWorldPos.y - _dragStartWorld.y);
                if (w > 0.01f && h > 0.01f)
                {
                    var rect = new Rect(xMin, yMin, w, h);
                    Handles.DrawSolidRectangleWithOutline(rect, new Color(0.3f, 0.85f, 1f, 0.22f), new Color(0.3f, 0.85f, 1f, 0.95f));
                }
                return;
            }

            Sprite sp = SelectedSprite;
            if (sp == null) return;

            Vector2 size = (Vector2)sp.bounds.size * _uniformScale;
            Vector2 half = size * 0.5f;
            var stampRect = new Rect(_mouseWorldPos.x - half.x, _mouseWorldPos.y - half.y, size.x, size.y);
            Handles.DrawSolidRectangleWithOutline(stampRect, new Color(0.4f, 1f, 0.6f, 0.16f), new Color(0.4f, 1f, 0.6f, 0.9f));

            // Рисуем полупрозрачный призрак самого спрайта под курсором
            Vector2 guiMin = HandleUtility.WorldToGUIPoint(new Vector3(_mouseWorldPos.x - half.x, _mouseWorldPos.y + half.y, 0f));
            Vector2 guiMax = HandleUtility.WorldToGUIPoint(new Vector3(_mouseWorldPos.x + half.x, _mouseWorldPos.y - half.y, 0f));
            Rect guiRect = new Rect(guiMin.x, guiMin.y, guiMax.x - guiMin.x, guiMax.y - guiMin.y);

            if (guiRect.width > 2f && guiRect.height > 2f && sp.texture != null)
            {
                Handles.BeginGUI();
                Texture2D tex = sp.texture;
                Rect tr = sp.textureRect;
                Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
                if (_flipX) { uv.x += uv.width; uv.width = -uv.width; }
                if (_flipY) { uv.y += uv.height; uv.height = -uv.height; }

                Matrix4x4 oldMat = GUI.matrix;
                if (Mathf.Abs(_rotationDeg) > 0.01f)
                {
                    GUIUtility.RotateAroundPivot(-_rotationDeg, guiRect.center);
                }

                Color oldCol = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.65f);
                GUI.DrawTextureWithTexCoords(guiRect, tex, uv, true);
                GUI.color = oldCol;
                GUI.matrix = oldMat;
                Handles.EndGUI();
            }
        }

        private void DrawSceneHud()
        {
            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(12, 12, 390, 50), EditorStyles.helpBox);
            string toolStr = Event.current.shift ? "Ластик (Shift)" : _activeTool.ToString();
            GUILayout.Label($"Свободный холст | {toolStr} | Order: {_sortingOrder} | Шаг: {SnapLabels[(int)_snapPreset]}", EditorStyles.boldLabel);
            GUILayout.Label($"X={_mouseWorldPos.x:F2}, Y={_mouseWorldPos.y:F2} | X/Y: Flip, Q/E и [/]: Поворот", EditorStyles.miniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
#endif
