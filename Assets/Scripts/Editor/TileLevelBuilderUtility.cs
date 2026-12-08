#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NavMeshPlus.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TestFight.Editor
{
    public enum TileLayerKind
    {
        Floor = 0,
        Walls = 1,
        Ceiling = 2,
        Background = 3,
        Platforms = 4,
        Decor = 5
    }

    public enum CustomHitboxKind
    {
        Solid = 0,
        OneWayPlatform = 1,
        TriggerZone = 2
    }

    public readonly struct TileLayerInfo
    {
        public readonly TileLayerKind Kind;
        public readonly string FolderName;
        public readonly string DisplayName;
        public readonly string TilemapName;
        public readonly int DefaultSortingOrder;
        public readonly bool HasSolidCollider;
        public readonly bool IsOneWay;

        public TileLayerInfo(
            TileLayerKind kind,
            string folderName,
            string displayName,
            string tilemapName,
            int defaultSortingOrder,
            bool hasSolidCollider,
            bool isOneWay)
        {
            Kind = kind;
            FolderName = folderName;
            DisplayName = displayName;
            TilemapName = tilemapName;
            DefaultSortingOrder = defaultSortingOrder;
            HasSolidCollider = hasSolidCollider;
            IsOneWay = isOneWay;
        }
    }

    /// <summary>
    /// Утилиты для организации папок тайлов (Floor, Walls, Ceiling, Background, Platforms, Decor),
    /// импорта PNG-тайлов, создания Grid/Tilemap-слоёв, запекания BoxCollider2D и перестроения NavMesh2D.
    /// </summary>
    public static class TileLevelBuilderUtility
    {
        public const string DefaultRootFolder = "Assets/LevelTiles";
        public const string DefaultGridName = "Level_TileGrid";
        public const string HitboxesGroupName = "Hitboxes";

        public static readonly TileLayerInfo[] DefaultLayers =
        {
            new TileLayerInfo(TileLayerKind.Floor, "Floor", "Пол", "Tilemap_Floor", 0, true, false),
            new TileLayerInfo(TileLayerKind.Walls, "Walls", "Стены", "Tilemap_Walls", 0, true, false),
            new TileLayerInfo(TileLayerKind.Ceiling, "Ceiling", "Потолок", "Tilemap_Ceiling", 0, true, false),
            new TileLayerInfo(TileLayerKind.Background, "Background", "Задний фон", "Tilemap_Background", -95, false, false),
            new TileLayerInfo(TileLayerKind.Platforms, "Platforms", "Платформы", "Tilemap_Platforms", 1, true, true),
            new TileLayerInfo(TileLayerKind.Decor, "Decor", "Декор", "Tilemap_Decor", -50, false, false)
        };

        public static TileLayerInfo GetLayerInfo(TileLayerKind kind)
        {
            for (int i = 0; i < DefaultLayers.Length; i++)
            {
                if (DefaultLayers[i].Kind == kind) return DefaultLayers[i];
            }
            return DefaultLayers[0];
        }

        public static bool TryFindLayerInfoByFolder(string folderName, out TileLayerInfo info)
        {
            for (int i = 0; i < DefaultLayers.Length; i++)
            {
                if (string.Equals(DefaultLayers[i].FolderName, folderName, StringComparison.OrdinalIgnoreCase))
                {
                    info = DefaultLayers[i];
                    return true;
                }
            }
            info = default;
            return false;
        }

        /// <summary>
        /// Гарантирует существование корневой папки и подпапок Floor, Walls, Ceiling, Background, Platforms, Decor.
        /// </summary>
        public static void EnsureLibraryFolders(string rootFolder = DefaultRootFolder)
        {
            string normalizedRoot = NormalizeAssetFolderPath(rootFolder);
            EnsureAssetFolderRecursive(normalizedRoot);

            for (int i = 0; i < DefaultLayers.Length; i++)
            {
                string subPath = $"{normalizedRoot}/{DefaultLayers[i].FolderName}";
                if (!AssetDatabase.IsValidFolder(subPath))
                {
                    AssetDatabase.CreateFolder(normalizedRoot, DefaultLayers[i].FolderName);
                }
            }

            AssetDatabase.Refresh();
        }

        /// <summary>
        /// Возвращает список всех папок категорий внутри rootFolder: сначала стандартные 6, затем любые пользовательские.
        /// </summary>
        public static List<string> GetCategoryFolders(string rootFolder)
        {
            string normalizedRoot = NormalizeAssetFolderPath(rootFolder);
            var result = new List<string>();
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < DefaultLayers.Length; i++)
            {
                string name = DefaultLayers[i].FolderName;
                result.Add(name);
                added.Add(name);
            }

            if (AssetDatabase.IsValidFolder(normalizedRoot))
            {
                string[] subFolders = AssetDatabase.GetSubFolders(normalizedRoot);
                Array.Sort(subFolders, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < subFolders.Length; i++)
                {
                    string folderName = Path.GetFileName(subFolders[i]);
                    if (string.IsNullOrEmpty(folderName) ||
                        string.Equals(folderName, "_Tiles", StringComparison.OrdinalIgnoreCase) ||
                        added.Contains(folderName))
                    {
                        continue;
                    }
                    result.Add(folderName);
                    added.Add(folderName);
                }
            }

            return result;
        }

        /// <summary>
        /// Возвращает относительные пути всех вложенных подпапок внутри категории (исключая служебные _Tiles).
        /// </summary>
        public static List<string> GetSubfoldersInCategory(string categoryFolderPath)
        {
            var result = new List<string>();
            string normalized = NormalizeAssetFolderPath(categoryFolderPath);
            if (!AssetDatabase.IsValidFolder(normalized)) return result;

            CollectSubfoldersRecursive(normalized, normalized, result);
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private static void CollectSubfoldersRecursive(string rootPrefix, string currentFolder, List<string> result)
        {
            string[] subs = AssetDatabase.GetSubFolders(currentFolder);
            for (int i = 0; i < subs.Length; i++)
            {
                string sub = subs[i].Replace('\\', '/');
                string name = Path.GetFileName(sub);
                if (string.IsNullOrEmpty(name) || string.Equals(name, "_Tiles", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string rel = sub.Length > rootPrefix.Length + 1 ? sub.Substring(rootPrefix.Length + 1) : name;
                result.Add(rel);
                CollectSubfoldersRecursive(rootPrefix, sub, result);
            }
        }

        /// <summary>
        /// Настраивает все PNG в корневой папке и любых вложенных подпапках (кроме _Tiles)
        /// и создаёт/обновляет Tile-ассеты в &lt;folder&gt;/_Tiles/.
        /// </summary>
        public static int ImportSpritesAndBuildTiles(string rootFolder, float ppu = 64f)
        {
            string normalizedRoot = NormalizeAssetFolderPath(rootFolder);
            EnsureLibraryFolders(normalizedRoot);

            float safePpu = Mathf.Max(1f, ppu);
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? "";
            string diskRoot = Path.Combine(projectRoot, normalizedRoot);
            var pngAssetPaths = new List<string>();

            try
            {
                AssetDatabase.StartAssetEditing();
                if (Directory.Exists(diskRoot))
                {
                    string[] pngFiles = Directory.GetFiles(diskRoot, "*.png", SearchOption.AllDirectories);
                    for (int i = 0; i < pngFiles.Length; i++)
                    {
                        string fullPath = pngFiles[i].Replace('\\', '/');
                        if (fullPath.IndexOf("/_Tiles/", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                        string relToProject = fullPath.StartsWith(projectRoot.Replace('\\', '/') + "/", StringComparison.OrdinalIgnoreCase)
                            ? fullPath.Substring(projectRoot.Length + 1)
                            : $"{normalizedRoot}/{Path.GetFileName(fullPath)}";

                        if (ConfigureSpriteImporter(relToProject, safePpu))
                        {
                            pngAssetPaths.Add(relToProject);
                        }
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh();

            int tileCount = 0;
            for (int i = 0; i < pngAssetPaths.Count; i++)
            {
                string spritePath = pngAssetPaths[i];
                string folderPath = Path.GetDirectoryName(spritePath)?.Replace('\\', '/') ?? normalizedRoot;
                string tilesSubFolder = $"{folderPath}/_Tiles";
                if (!AssetDatabase.IsValidFolder(tilesSubFolder))
                {
                    AssetDatabase.CreateFolder(folderPath, "_Tiles");
                }

                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (sprite == null) continue;

                string baseName = Path.GetFileNameWithoutExtension(spritePath);
                string tilePath = $"{tilesSubFolder}/{baseName}.asset";

                Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(tilePath);
                if (tile == null)
                {
                    tile = ScriptableObject.CreateInstance<Tile>();
                    tile.sprite = sprite;
                    tile.color = Color.white;
                    tile.colliderType = Tile.ColliderType.Grid;
                    AssetDatabase.CreateAsset(tile, tilePath);
                }
                else
                {
                    tile.sprite = sprite;
                    tile.color = Color.white;
                    tile.colliderType = Tile.ColliderType.Grid;
                    EditorUtility.SetDirty(tile);
                }

                tileCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[TileLevelBuilder] Импортировано PNG: {pngAssetPaths.Count}, создано/обновлено Tile: {tileCount}.");
            return tileCount;
        }

        private static bool ConfigureSpriteImporter(string assetPath, float ppu)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return false;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = ppu;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePivot = new Vector2(0.5f, 0.5f);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.filterMode = FilterMode.Point;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.mipmapEnabled = false;
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
            return true;
        }

        /// <summary>
        /// Загружает TileBase из указанной папки (при includeSubfolders=true — включая все вложенные подпапки).
        /// </summary>
        public static List<TileBase> LoadTilesInFolder(string folderPath, bool includeSubfolders = true)
        {
            var result = new List<TileBase>();
            string normalized = NormalizeAssetFolderPath(folderPath);
            if (!AssetDatabase.IsValidFolder(normalized)) return result;

            string tilesSub = $"{normalized}/_Tiles";
            string[] searchFolders = includeSubfolders
                ? new[] { normalized }
                : (AssetDatabase.IsValidFolder(tilesSub) ? new[] { normalized, tilesSub } : new[] { normalized });

            string[] guids = AssetDatabase.FindAssets("t:TileBase", searchFolders);
            var seen = new HashSet<string>();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!seen.Add(path)) continue;

                if (!includeSubfolders)
                {
                    string dir = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
                    if (!string.Equals(dir, normalized, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(dir, tilesSub, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                TileBase tile = AssetDatabase.LoadAssetAtPath<TileBase>(path);
                if (tile != null) result.Add(tile);
            }

            result.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        /// <summary>
        /// Находит или создаёт Grid и все 6 базовых Tilemap-слоёв уровня.
        /// </summary>
        public static Grid EnsureLevelGrid(string gridName = DefaultGridName)
        {
            GameObject gridGo = GameObject.Find(gridName);
            Grid grid;

            if (gridGo != null)
            {
                grid = gridGo.GetComponent<Grid>();
                if (grid == null) grid = Undo.AddComponent<Grid>(gridGo);
            }
            else
            {
                gridGo = new GameObject(gridName);
                Undo.RegisterCreatedObjectUndo(gridGo, "Create Level TileGrid");
                grid = gridGo.AddComponent<Grid>();
                grid.cellSize = new Vector3(1f, 1f, 0f);
            }

            for (int i = 0; i < DefaultLayers.Length; i++)
            {
                EnsureTilemapLayer(grid, DefaultLayers[i]);
            }

            EnsureHitboxesRoot(grid);
            return grid;
        }

        /// <summary>
        /// Находит или создаёт Tilemap для стандартного или пользовательского слоя внутри Grid.
        /// </summary>
        public static Tilemap EnsureTilemapForCategory(Grid grid, string folderName)
        {
            if (grid == null) return null;

            if (TryFindLayerInfoByFolder(folderName, out TileLayerInfo info))
            {
                return EnsureTilemapLayer(grid, info);
            }

            var customInfo = new TileLayerInfo(
                TileLayerKind.Decor,
                folderName,
                folderName,
                $"Tilemap_{folderName}",
                -10,
                false,
                false);
            return EnsureTilemapLayer(grid, customInfo);
        }

        public static Tilemap EnsureTilemapLayer(Grid grid, TileLayerInfo info)
        {
            if (grid == null) return null;

            Transform existing = grid.transform.Find(info.TilemapName);
            GameObject layerGo;

            if (existing != null)
            {
                layerGo = existing.gameObject;
            }
            else
            {
                layerGo = new GameObject(info.TilemapName);
                Undo.RegisterCreatedObjectUndo(layerGo, $"Create {info.TilemapName}");
                layerGo.transform.SetParent(grid.transform, false);
            }

            Tilemap tilemap = layerGo.GetComponent<Tilemap>();
            if (tilemap == null) tilemap = Undo.AddComponent<Tilemap>(layerGo);

            TilemapRenderer renderer = layerGo.GetComponent<TilemapRenderer>();
            if (renderer == null) renderer = Undo.AddComponent<TilemapRenderer>(layerGo);
            if (existing == null)
            {
                renderer.sortingOrder = info.DefaultSortingOrder;
            }

            if (info.HasSolidCollider && existing == null)
            {
                AttachSolidCompositeCollider(layerGo, info.IsOneWay);
            }

            return tilemap;
        }

        private static void AttachSolidCompositeCollider(GameObject layerGo, bool oneWay)
        {
            TilemapCollider2D tmCol = layerGo.GetComponent<TilemapCollider2D>();
            if (tmCol == null) tmCol = Undo.AddComponent<TilemapCollider2D>(layerGo);
            tmCol.compositeOperation = Collider2D.CompositeOperation.Merge;

            Rigidbody2D rb = layerGo.GetComponent<Rigidbody2D>();
            if (rb == null) rb = Undo.AddComponent<Rigidbody2D>(layerGo);
            rb.bodyType = RigidbodyType2D.Static;

            CompositeCollider2D composite = layerGo.GetComponent<CompositeCollider2D>();
            if (composite == null) composite = Undo.AddComponent<CompositeCollider2D>(layerGo);
            composite.geometryType = CompositeCollider2D.GeometryType.Polygons;

            if (oneWay)
            {
                PlatformEffector2D effector = layerGo.GetComponent<PlatformEffector2D>();
                if (effector == null) effector = Undo.AddComponent<PlatformEffector2D>(layerGo);
                effector.useOneWay = true;
                effector.surfaceArc = 170f;
                composite.usedByEffector = true;
            }
        }

        public static Transform EnsureHitboxesRoot(Grid grid)
        {
            if (grid == null) return null;
            Transform root = grid.transform.Find(HitboxesGroupName);
            if (root != null) return root;

            var go = new GameObject(HitboxesGroupName);
            Undo.RegisterCreatedObjectUndo(go, "Create Hitboxes Root");
            go.transform.SetParent(grid.transform, false);
            return go.transform;
        }

        /// <summary>
        /// Запекает занятые ячейки Tilemap в минимальное число прямоугольных BoxCollider2D (жадное слияние).
        /// </summary>
        public static int BakeBoxHitboxesFromTilemap(
            Tilemap source,
            Transform hitboxesRoot,
            string prefix,
            bool oneWayPlatform,
            bool disableTilemapCollider)
        {
            if (source == null || hitboxesRoot == null) return 0;

            source.CompressBounds();
            BoundsInt bounds = source.cellBounds;
            if (bounds.size.x <= 0 || bounds.size.y <= 0) return 0;

            int width = bounds.size.x;
            int height = bounds.size.y;
            bool[,] occupied = new bool[width, height];
            bool any = false;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var cell = new Vector3Int(bounds.xMin + x, bounds.yMin + y, 0);
                    if (source.HasTile(cell))
                    {
                        occupied[x, y] = true;
                        any = true;
                    }
                }
            }

            if (!any) return 0;

            ClearBakedHitboxesForPrefix(hitboxesRoot, prefix);

            var rects = GreedyMergeOccupiedCells(occupied, width, height);
            Grid grid = source.layoutGrid;
            Vector3 cellSize = grid != null ? grid.cellSize : Vector3.one;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName($"Bake Hitboxes ({prefix})");

            for (int i = 0; i < rects.Count; i++)
            {
                RectInt r = rects[i];
                var minCell = new Vector3Int(bounds.xMin + r.xMin, bounds.yMin + r.yMin, 0);
                var maxCell = new Vector3Int(bounds.xMin + r.xMax - 1, bounds.yMin + r.yMax - 1, 0);

                CustomHitboxKind kind = oneWayPlatform ? CustomHitboxKind.OneWayPlatform : CustomHitboxKind.Solid;
                GameObject boxGo = CreateHitboxObject(
                    source.transform,
                    cellSize,
                    minCell,
                    maxCell,
                    hitboxesRoot,
                    $"{prefix}_Hitbox_{i + 1:D2}",
                    kind);
                Undo.RegisterCreatedObjectUndo(boxGo, $"Bake Hitbox {i + 1}");
            }

            if (disableTilemapCollider)
            {
                TilemapCollider2D tmCol = source.GetComponent<TilemapCollider2D>();
                if (tmCol != null)
                {
                    Undo.RecordObject(tmCol, "Disable TilemapCollider2D");
                    tmCol.enabled = false;
                }
                CompositeCollider2D comp = source.GetComponent<CompositeCollider2D>();
                if (comp != null)
                {
                    Undo.RecordObject(comp, "Disable CompositeCollider2D");
                    comp.enabled = false;
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            return rects.Count;
        }

        public static int ClearBakedHitboxesForPrefix(Transform hitboxesRoot, string prefix)
        {
            if (hitboxesRoot == null || string.IsNullOrEmpty(prefix)) return 0;
            string match = $"{prefix}_Hitbox_";
            int removed = 0;

            for (int i = hitboxesRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = hitboxesRoot.GetChild(i);
                if (child.name.StartsWith(match, StringComparison.Ordinal))
                {
                    Undo.DestroyObjectImmediate(child.gameObject);
                    removed++;
                }
            }
            return removed;
        }

        /// <summary>
        /// Создаёт прямоугольный BoxCollider2D по ячейкам сетки (для ручного инструмента «Хитбокс»).
        /// </summary>
        public static GameObject CreateCustomHitboxRect(
            Grid grid,
            Vector3Int cellA,
            Vector3Int cellB,
            Transform hitboxesRoot,
            CustomHitboxKind kind)
        {
            if (grid == null || hitboxesRoot == null) return null;

            var minCell = new Vector3Int(Mathf.Min(cellA.x, cellB.x), Mathf.Min(cellA.y, cellB.y), 0);
            var maxCell = new Vector3Int(Mathf.Max(cellA.x, cellB.x), Mathf.Max(cellA.y, cellB.y), 0);

            string tagLabel = kind switch
            {
                CustomHitboxKind.OneWayPlatform => "PlatformHitbox",
                CustomHitboxKind.TriggerZone => "TriggerHitbox",
                _ => "CustomHitbox"
            };

            string objName = $"{tagLabel}_{hitboxesRoot.childCount + 1:D2}";
            GameObject go = CreateHitboxObject(grid.transform, grid.cellSize, minCell, maxCell, hitboxesRoot, objName, kind);
            Undo.RegisterCreatedObjectUndo(go, "Create Custom Hitbox");
            return go;
        }

        private static GameObject CreateHitboxObject(
            Transform gridTransform,
            Vector3 cellSize,
            Vector3Int minCell,
            Vector3Int maxCell,
            Transform hitboxesRoot,
            string objName,
            CustomHitboxKind kind)
        {
            float sizeX = (maxCell.x - minCell.x + 1) * cellSize.x;
            float sizeY = (maxCell.y - minCell.y + 1) * cellSize.y;
            float localCenterX = (minCell.x + (maxCell.x - minCell.x + 1) * 0.5f) * cellSize.x;
            float localCenterY = (minCell.y + (maxCell.y - minCell.y + 1) * 0.5f) * cellSize.y;

            Vector3 worldPos = gridTransform.TransformPoint(new Vector3(localCenterX, localCenterY, 0f));

            var go = new GameObject(objName);
            go.transform.SetParent(hitboxesRoot, false);
            go.transform.position = worldPos;

            var box = go.AddComponent<BoxCollider2D>();
            box.size = new Vector2(sizeX, sizeY);

            if (kind == CustomHitboxKind.TriggerZone)
            {
                box.isTrigger = true;
            }
            else if (kind == CustomHitboxKind.OneWayPlatform)
            {
                box.usedByEffector = true;
                var effector = go.AddComponent<PlatformEffector2D>();
                effector.useOneWay = true;
                effector.surfaceArc = 170f;
            }

            return go;
        }

        private static List<RectInt> GreedyMergeOccupiedCells(bool[,] occupied, int width, int height)
        {
            var rects = new List<RectInt>();
            bool[,] visited = new bool[width, height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!occupied[x, y] || visited[x, y]) continue;

                    int w = 1;
                    while (x + w < width && occupied[x + w, y] && !visited[x + w, y])
                    {
                        w++;
                    }

                    int h = 1;
                    bool canGrow = true;
                    while (y + h < height && canGrow)
                    {
                        for (int kx = 0; kx < w; kx++)
                        {
                            if (!occupied[x + kx, y + h] || visited[x + kx, y + h])
                            {
                                canGrow = false;
                                break;
                            }
                        }
                        if (canGrow) h++;
                    }

                    for (int ry = 0; ry < h; ry++)
                    {
                        for (int rx = 0; rx < w; rx++)
                        {
                            visited[x + rx, y + ry] = true;
                        }
                    }

                    rects.Add(new RectInt(x, y, w, h));
                }
            }

            return rects;
        }

        /// <summary>
        /// Перестраивает 2D NavMesh, если на сцене есть NavMeshSurface.
        /// </summary>
        public static bool RebuildNavMeshIfPresent()
        {
            var surface = UnityEngine.Object.FindFirstObjectByType<NavMeshSurface>();
            if (surface == null)
            {
                Debug.LogWarning("[TileLevelBuilder] На сцене не найден NavMeshSurface (NavMeshPlus).");
                return false;
            }

            surface.BuildNavMesh();
            Debug.Log("[TileLevelBuilder] NavMesh2D перестроен.");
            return true;
        }

        public static string NormalizeAssetFolderPath(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath)) return DefaultRootFolder;
            return folderPath.Trim().Replace('\\', '/').TrimEnd('/');
        }

        private static void EnsureAssetFolderRecursive(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
#endif
