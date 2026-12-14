using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Tilemaps;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TestFight.Editor
{
    /// <summary>
    /// Определяет целевой Tilemap-слой по пути ассета и имени тайла,
    /// а также содержит общие операции маршрутизации и глобального стирания.
    /// </summary>
    public static class TileLayerRouter
    {
        public const string BarrelTileAssetPath = "Assets/LevelTiles/Decor/_Tiles/Бочка.asset";
        public const string BarrelPrefabAssetPath = "Assets/Prefabs/Props/DestructibleBarrel.prefab";
        private const string BarrelContainerName = "Props_Barrels";

        public static bool IsBarrelTile(TileBase tile)
        {
            if (tile == null) return false;
            string assetPath = AssetDatabase.GetAssetPath(tile);
            if (!string.IsNullOrEmpty(assetPath) &&
                string.Equals(assetPath.Replace('\\', '/'), BarrelTileAssetPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return string.Equals(tile.name, "Бочка", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(tile.name, "Бочка_Tile", StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryPaintBarrelPrefab(GridLayout gridLayout, Vector3Int cellPos)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPrefabAssetPath);
            if (prefab == null) return false;

            Transform container = null;
            if (gridLayout != null)
            {
                Transform existingContainer = gridLayout.transform.Find(BarrelContainerName);
                if (existingContainer == null)
                {
                    var containerGo = new GameObject(BarrelContainerName);
                    Undo.RegisterCreatedObjectUndo(containerGo, "Create Barrels Container");
                    Undo.SetTransformParent(containerGo.transform, gridLayout.transform, "Parent Barrels Container");
                    containerGo.transform.localPosition = Vector3.zero;
                    container = containerGo.transform;
                }
                else
                {
                    container = existingContainer;
                }

                // Не дублируем бочку в той же клетке
                var existingBarrels = UnityEngine.Object.FindObjectsByType<Combat.Props.DestructibleBarrel>(FindObjectsInactive.Include);
                for (int i = 0; i < existingBarrels.Length; i++)
                {
                    var b = existingBarrels[i];
                    if (b == null || b.gameObject.scene != gridLayout.gameObject.scene) continue;
                    Vector3Int bCell = gridLayout.WorldToCell(b.transform.position + Vector3.up * 0.1f);
                    if (bCell.x == cellPos.x && bCell.y == cellPos.y)
                    {
                        return true;
                    }
                }
            }

            Vector3 worldPos = gridLayout != null
                ? gridLayout.CellToWorld(cellPos) + new Vector3(gridLayout.cellSize.x * 0.5f, 0f, 0f)
                : new Vector3(cellPos.x + 0.5f, cellPos.y, 0f);

            var instance = PrefabUtility.InstantiatePrefab(prefab, container) as GameObject;
            if (instance == null)
            {
                instance = UnityEngine.Object.Instantiate(prefab, container);
            }
            instance.transform.position = worldPos;
            Undo.RegisterCreatedObjectUndo(instance, "Paint Destructible Barrel");
            return true;
        }

        public static void EraseBarrelsInBounds(GridLayout gridLayout, BoundsInt bounds)
        {
            if (gridLayout == null) return;

            var existingBarrels = UnityEngine.Object.FindObjectsByType<Combat.Props.DestructibleBarrel>(FindObjectsInactive.Include);
            for (int i = 0; i < existingBarrels.Length; i++)
            {
                var b = existingBarrels[i];
                if (b == null || b.gameObject.scene != gridLayout.gameObject.scene) continue;
                Vector3Int bCell = gridLayout.WorldToCell(b.transform.position + Vector3.up * 0.1f);
                if (bCell.x >= bounds.xMin && bCell.x < bounds.xMax &&
                    bCell.y >= bounds.yMin && bCell.y < bounds.yMax)
                {
                    Undo.DestroyObjectImmediate(b.gameObject);
                }
            }
        }

        public static Combat.Props.DestructibleBarrel FindBarrelInBounds(GridLayout gridLayout, BoundsInt bounds)
        {
            if (gridLayout == null) return null;

            var existingBarrels = UnityEngine.Object.FindObjectsByType<Combat.Props.DestructibleBarrel>(FindObjectsInactive.Include);
            for (int i = 0; i < existingBarrels.Length; i++)
            {
                var b = existingBarrels[i];
                if (b == null || b.gameObject.scene != gridLayout.gameObject.scene) continue;
                Vector3Int bCell = gridLayout.WorldToCell(b.transform.position + Vector3.up * 0.1f);
                if (bCell.x >= bounds.xMin && bCell.x < bounds.xMax &&
                    bCell.y >= bounds.yMin && bCell.y < bounds.yMax)
                {
                    return b;
                }
            }
            return null;
        }

        public static Tilemap ResolveTargetTilemap(GridLayout gridLayout, GameObject brushTarget, TileBase tile)
        {
            Tilemap fallback = brushTarget != null ? brushTarget.GetComponent<Tilemap>() : null;
            if (gridLayout == null || tile == null) return fallback;

            string[] candidateNames = GetPreferredLayerNames(tile);
            if (candidateNames == null || candidateNames.Length == 0) return fallback;

            Tilemap[] allMaps = gridLayout.GetComponentsInChildren<Tilemap>(true);
            for (int c = 0; c < candidateNames.Length; c++)
            {
                for (int i = 0; i < allMaps.Length; i++)
                {
                    if (allMaps[i] != null && string.Equals(allMaps[i].name, candidateNames[c], StringComparison.OrdinalIgnoreCase))
                    {
                        return allMaps[i];
                    }
                }
            }

            return fallback;
        }

        private static string[] GetPreferredLayerNames(TileBase tile)
        {
            string assetPath = AssetDatabase.GetAssetPath(tile);
            string normPath = string.IsNullOrEmpty(assetPath) ? string.Empty : assetPath.Replace('\\', '/');
            string tileName = tile.name ?? string.Empty;

            if (normPath.IndexOf("/Background/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("walltile", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Background" };
            }

            if (normPath.IndexOf("/Platforms/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Плотформа", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Platform", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Platforms" };
            }

            if (normPath.IndexOf("/Decor/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("bones", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("candles", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("spiderweb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("spikes", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Decor" };
            }

            if (normPath.IndexOf("/Foreground/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Foreground" };
            }

            if (normPath.IndexOf("/Floor/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Пол", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Floor", "Tilemap_Solid" };
            }

            if (normPath.IndexOf("/Walls/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Стена", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Walls", "Tilemap_Solid" };
            }

            if (normPath.IndexOf("/Ceiling/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("ceiling", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("потолок", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Ceiling", "Tilemap_Solid" };
            }

            if (normPath.IndexOf("/Connecting_tiles/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                normPath.IndexOf("/Stairs/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                normPath.IndexOf("/New_tilest/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Соединение", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Продолжение", StringComparison.OrdinalIgnoreCase) >= 0 ||
                tileName.IndexOf("Лестница", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new[] { "Tilemap_Solid", "Tilemap_Walls", "Tilemap_Floor" };
            }

            return Array.Empty<string>();
        }

        public static Tilemap[] GetAllTilemaps(GridLayout gridLayout, GameObject brushTarget)
        {
            if (gridLayout != null)
            {
                var maps = gridLayout.GetComponentsInChildren<Tilemap>(true);
                if (maps != null && maps.Length > 0) return maps;
            }

            if (brushTarget != null)
            {
                var single = brushTarget.GetComponent<Tilemap>();
                if (single != null) return new[] { single };
            }

            return Array.Empty<Tilemap>();
        }

        public static void RegisterGridUndo(GridLayout gridLayout, GameObject brushTarget, string actionName)
        {
            Tilemap[] maps = GetAllTilemaps(gridLayout, brushTarget);
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i] != null)
                {
                    Undo.RegisterCompleteObjectUndo(maps[i], actionName);
                }
            }
        }

        public static void EraseBoundsAcrossAllLayers(GridLayout gridLayout, GameObject brushTarget, BoundsInt bounds)
        {
            EraseBarrelsInBounds(gridLayout, bounds);

            Tilemap[] maps = GetAllTilemaps(gridLayout, brushTarget);
            for (int i = 0; i < maps.Length; i++)
            {
                Tilemap tm = maps[i];
                if (tm == null) continue;

                bool touched = false;
                foreach (Vector3Int cellPos in bounds.allPositionsWithin)
                {
                    if (tm.HasTile(cellPos))
                    {
                        if (!touched)
                        {
                            Undo.RegisterCompleteObjectUndo(tm, "Global Erase Tiles");
                            touched = true;
                        }
                        tm.SetTile(cellPos, null);
                    }
                }
            }
        }

        [MenuItem("Tools/Level/Sort Current Grid Tiles By Layer", priority = 40)]
        public static void SortCurrentGridTilesByLayer()
        {
            Grid grid = Selection.activeGameObject != null
                ? Selection.activeGameObject.GetComponentInParent<Grid>()
                : null;
            if (grid == null)
            {
                grid = UnityEngine.Object.FindAnyObjectByType<Grid>(FindObjectsInactive.Include);
            }

            if (grid == null)
            {
                Debug.LogWarning("[TileLayerRouter] В активной сцене не найден Grid.");
                return;
            }

            Tilemap[] allMaps = grid.GetComponentsInChildren<Tilemap>(true);
            var moves = new List<(Tilemap from, Tilemap to, Vector3Int pos, TileBase tile, Matrix4x4 mat, Color col)>();

            for (int i = 0; i < allMaps.Length; i++)
            {
                Tilemap src = allMaps[i];
                if (src == null) continue;

                foreach (Vector3Int pos in src.cellBounds.allPositionsWithin)
                {
                    TileBase tile = src.GetTile(pos);
                    if (tile == null) continue;

                    Tilemap dst = ResolveTargetTilemap(grid, src.gameObject, tile);
                    if (dst != null && dst != src)
                    {
                        moves.Add((src, dst, pos, tile, src.GetTransformMatrix(pos), src.GetColor(pos)));
                    }
                }
            }

            if (moves.Count == 0)
            {
                Debug.Log("<color=#00FFAA>[TileLayerRouter]</color> Все тайлы уже лежат на своих слоях.");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            RegisterGridUndo(grid, grid.gameObject, "Sort Grid Tiles By Layer");

            foreach (var m in moves)
            {
                m.to.SetTile(m.pos, m.tile);
                m.to.SetTransformMatrix(m.pos, m.mat);
                m.to.SetColor(m.pos, m.col);
                m.from.SetTile(m.pos, null);
            }

            for (int i = 0; i < allMaps.Length; i++)
            {
                if (allMaps[i] != null) allMaps[i].CompressBounds();
            }

            Undo.CollapseUndoOperations(undoGroup);
            Debug.Log($"<color=#00FFAA>[TileLayerRouter]</color> Перенесено тайлов на правильные слои: {moves.Count}");
        }
    }

    /// <summary>
    /// Умная кисть: автоматически раскладывает тайлы по слоям (Background/Decor/Solid/Platforms)
    /// и при включённом eraseAllLayers стирает ластиком (D) сразу со всех слоёв Grid.
    /// </summary>
    [InitializeOnLoad]
    internal static class SmartAutoLayerBrushAutoSelect
    {
        static SmartAutoLayerBrushAutoSelect()
        {
            EditorApplication.delayCall += () =>
            {
                if (SessionState.GetBool("SmartAutoLayerBrush_Initialized", false)) return;
                if (GridPaintingState.gridBrush == null || GridPaintingState.gridBrush.GetType() == typeof(GridBrush))
                {
                    foreach (var b in GridPaintingState.brushes)
                    {
                        if (b is SmartAutoLayerBrush)
                        {
                            GridPaintingState.gridBrush = b;
                            SessionState.SetBool("SmartAutoLayerBrush_Initialized", true);
                            break;
                        }
                    }
                }
            };
        }
    }

    [CustomGridBrush(true, false, false, "Smart Auto-Layer Brush")]
    public class SmartAutoLayerBrush : GridBrush
    {
        [Tooltip("Автоматически класть фоновые тайлы в Tilemap_Background, платформы в Tilemap_Platforms, декор в Tilemap_Decor, стены/пол в Tilemap_Solid.")]
        public bool autoRouteLayers = true;

        [Tooltip("Ластик (D) стирает тайлы сразу со всех слоёв Grid, а не только с Active Tilemap.")]
        public bool eraseAllLayers = true;

        public override void Paint(GridLayout gridLayout, GameObject brushTarget, Vector3Int position)
        {
            Vector3Int min = position - pivot;
            BoundsInt bounds = new BoundsInt(min, size);
            var touched = new HashSet<Tilemap>();

            foreach (Vector3Int cellPos in bounds.allPositionsWithin)
            {
                Vector3Int localPos = cellPos - min;
                int idx = GetCellIndexWrapAround(localPos.x, localPos.y, localPos.z);
                if (idx < 0 || idx >= cells.Length) continue;

                BrushCell cell = cells[idx];
                if (cell.tile == null) continue;

                if (TileLayerRouter.IsBarrelTile(cell.tile))
                {
                    TileLayerRouter.TryPaintBarrelPrefab(gridLayout, cellPos);
                    continue;
                }

                if (!autoRouteLayers)
                {
                    base.Paint(gridLayout, brushTarget, position);
                    return;
                }

                Tilemap targetMap = TileLayerRouter.ResolveTargetTilemap(gridLayout, brushTarget, cell.tile);
                if (targetMap == null) continue;

                if (touched.Add(targetMap))
                {
                    Undo.RegisterCompleteObjectUndo(targetMap, "Smart Paint Tiles");
                }

                targetMap.SetTile(cellPos, cell.tile);
                targetMap.SetTransformMatrix(cellPos, cell.matrix);
                targetMap.SetColor(cellPos, cell.color);
            }
        }

        public override void BoxFill(GridLayout gridLayout, GameObject brushTarget, BoundsInt position)
        {
            var touched = new HashSet<Tilemap>();
            foreach (Vector3Int cellPos in position.allPositionsWithin)
            {
                Vector3Int offset = cellPos - position.min;
                int idx = GetCellIndexWrapAround(offset.x, offset.y, offset.z);
                if (idx < 0 || idx >= cells.Length) continue;

                BrushCell cell = cells[idx];
                if (cell.tile == null) continue;

                if (TileLayerRouter.IsBarrelTile(cell.tile))
                {
                    TileLayerRouter.TryPaintBarrelPrefab(gridLayout, cellPos);
                    continue;
                }

                if (!autoRouteLayers)
                {
                    base.BoxFill(gridLayout, brushTarget, position);
                    return;
                }

                Tilemap targetMap = TileLayerRouter.ResolveTargetTilemap(gridLayout, brushTarget, cell.tile);
                if (targetMap == null) continue;

                if (touched.Add(targetMap))
                {
                    Undo.RegisterCompleteObjectUndo(targetMap, "Smart BoxFill Tiles");
                }

                targetMap.SetTile(cellPos, cell.tile);
                targetMap.SetTransformMatrix(cellPos, cell.matrix);
                targetMap.SetColor(cellPos, cell.color);
            }
        }

        public override void FloodFill(GridLayout gridLayout, GameObject brushTarget, Vector3Int position)
        {
            if (autoRouteLayers && cellCount > 0 && cells[0].tile != null)
            {
                Tilemap routed = TileLayerRouter.ResolveTargetTilemap(gridLayout, brushTarget, cells[0].tile);
                if (routed != null)
                {
                    Undo.RegisterCompleteObjectUndo(routed, "Smart FloodFill Tiles");
                    base.FloodFill(gridLayout, routed.gameObject, position);
                    return;
                }
            }

            base.FloodFill(gridLayout, brushTarget, position);
        }

        public override void Erase(GridLayout gridLayout, GameObject brushTarget, Vector3Int position)
        {
            if (!eraseAllLayers)
            {
                base.Erase(gridLayout, brushTarget, position);
                return;
            }

            BoundsInt bounds = new BoundsInt(position - pivot, size);
            TileLayerRouter.EraseBoundsAcrossAllLayers(gridLayout, brushTarget, bounds);
        }

        public override void BoxErase(GridLayout gridLayout, GameObject brushTarget, BoundsInt position)
        {
            if (!eraseAllLayers)
            {
                base.BoxErase(gridLayout, brushTarget, position);
                return;
            }

            TileLayerRouter.EraseBoundsAcrossAllLayers(gridLayout, brushTarget, position);
        }

        public override void Pick(GridLayout gridLayout, GameObject brushTarget, BoundsInt position, Vector3Int pickStart)
        {
            if (TileLayerRouter.FindBarrelInBounds(gridLayout, position) != null)
            {
                var barrelTile = AssetDatabase.LoadAssetAtPath<TileBase>(TileLayerRouter.BarrelTileAssetPath);
                if (barrelTile != null)
                {
                    Init(Vector3Int.one);
                    SetTile(Vector3Int.zero, barrelTile);
                    return;
                }
            }

            Tilemap[] maps = TileLayerRouter.GetAllTilemaps(gridLayout, brushTarget);
            if (maps.Length <= 1)
            {
                base.Pick(gridLayout, brushTarget, position, pickStart);
                return;
            }

            // При пипетке на сцене (I) берём верхний видимый непустой слой в выбранной клетке
            Array.Sort(maps, (a, b) =>
            {
                var ra = a != null ? a.GetComponent<TilemapRenderer>() : null;
                var rb = b != null ? b.GetComponent<TilemapRenderer>() : null;
                int oa = ra != null ? ra.sortingOrder : 0;
                int ob = rb != null ? rb.sortingOrder : 0;
                return ob.CompareTo(oa);
            });

            for (int i = 0; i < maps.Length; i++)
            {
                Tilemap tm = maps[i];
                if (tm == null) continue;
                foreach (Vector3Int p in position.allPositionsWithin)
                {
                    if (tm.HasTile(p))
                    {
                        base.Pick(gridLayout, tm.gameObject, position, pickStart);
                        return;
                    }
                }
            }

            base.Pick(gridLayout, brushTarget, position, pickStart);
        }
    }

    [CustomEditor(typeof(SmartAutoLayerBrush))]
    public class SmartAutoLayerBrushEditor : GridBrushEditor
    {
        public override void RegisterUndo(GameObject brushTarget, GridBrushBase.Tool tool)
        {
            if (brushTarget != null)
            {
                Grid grid = brushTarget.GetComponentInParent<Grid>();
                TileLayerRouter.RegisterGridUndo(grid, brushTarget, tool.ToString());
                return;
            }
            base.RegisterUndo(brushTarget, tool);
        }

        public override void OnPaintInspectorGUI()
        {
            var b = target as SmartAutoLayerBrush;
            if (b != null)
            {
                EditorGUI.BeginChangeCheck();
                b.autoRouteLayers = EditorGUILayout.ToggleLeft("Авто-слои (Фон / Декор / Платформы / Стены)", b.autoRouteLayers);
                b.eraseAllLayers = EditorGUILayout.ToggleLeft("Ластик (D) стирает со всех слоёв сразу", b.eraseAllLayers);
                if (EditorGUI.EndChangeCheck())
                {
                    EditorUtility.SetDirty(b);
                }
                EditorGUILayout.Space(4);
            }
            base.OnPaintInspectorGUI();
        }
    }

    /// <summary>
    /// Выделенная кисть-ластик: стирает тайлы со всех слоёв Grid сразу и в режиме Кисти (B), и Ластика (D), и Прямоугольника (U).
    /// </summary>
    [CustomGridBrush(true, false, false, "Global Eraser Brush")]
    public class GlobalEraserBrush : GridBrush
    {
        public override void Paint(GridLayout gridLayout, GameObject brushTarget, Vector3Int position)
        {
            Erase(gridLayout, brushTarget, position);
        }

        public override void BoxFill(GridLayout gridLayout, GameObject brushTarget, BoundsInt position)
        {
            BoxErase(gridLayout, brushTarget, position);
        }

        public override void Erase(GridLayout gridLayout, GameObject brushTarget, Vector3Int position)
        {
            BoundsInt bounds = new BoundsInt(position - pivot, size);
            TileLayerRouter.EraseBoundsAcrossAllLayers(gridLayout, brushTarget, bounds);
        }

        public override void BoxErase(GridLayout gridLayout, GameObject brushTarget, BoundsInt position)
        {
            TileLayerRouter.EraseBoundsAcrossAllLayers(gridLayout, brushTarget, position);
        }
    }

    [CustomEditor(typeof(GlobalEraserBrush))]
    public class GlobalEraserBrushEditor : GridBrushEditor
    {
        public override void RegisterUndo(GameObject brushTarget, GridBrushBase.Tool tool)
        {
            if (brushTarget != null)
            {
                Grid grid = brushTarget.GetComponentInParent<Grid>();
                TileLayerRouter.RegisterGridUndo(grid, brushTarget, "Global Erase Tiles");
                return;
            }
            base.RegisterUndo(brushTarget, tool);
        }

        public override void OnPaintSceneGUI(GridLayout gridLayout, GameObject brushTarget, BoundsInt position, GridBrushBase.Tool tool, bool executing)
        {
            if (gridLayout != null)
            {
                Vector3 min = gridLayout.CellToWorld(position.min);
                Vector3 max = gridLayout.CellToWorld(position.max);
                Vector3[] verts =
                {
                    new Vector3(min.x, min.y, 0f),
                    new Vector3(min.x, max.y, 0f),
                    new Vector3(max.x, max.y, 0f),
                    new Vector3(max.x, min.y, 0f)
                };
                Handles.DrawSolidRectangleWithOutline(verts, new Color(1f, 0.25f, 0.25f, 0.18f), new Color(1f, 0.3f, 0.3f, 0.9f));
            }
        }

        public override void OnPaintInspectorGUI()
        {
            EditorGUILayout.HelpBox("Глобальный ластик: клик Кистью (B), Ластиком (D) или Прямоугольником (U) стирает тайлы сразу со всех слоёв Grid.", MessageType.Info);
        }
    }
}
