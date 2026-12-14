using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Combat.Props
{
    public sealed class BreakableTerrainTile : Tile
    {
        [SerializeField] private Color debrisColor = Color.gray;

        public static bool BreakCell(Tilemap map, Vector3Int cell)
        {
            var tile = map.GetTile<BreakableTerrainTile>(cell);
            if (!tile) return false;
            Color color = tile.debrisColor * map.GetColor(cell) * map.color;
            map.SetTile(cell, null);
            PropBreakFx.SpawnDebris(map.GetCellCenterWorld(cell), color, 9, 0.35f);
            return true;
        }

        public sealed class Strike
        {
            private readonly List<Tilemap> maps = new List<Tilemap>();
            private Scene cachedScene;

            // A stationary box is the sword hitbox. A moving box follows a focus cut.
            public bool Apply(Scene scene, Vector2 from, Vector2 to, Vector2 halfSize)
            {
                if (cachedScene != scene)
                {
                    cachedScene = scene;
                    maps.Clear();
                    foreach (var root in scene.GetRootGameObjects())
                        maps.AddRange(root.GetComponentsInChildren<Tilemap>(true));
                }
                bool broken = false;
                Vector2 min = Vector2.Min(from, to) - halfSize;
                Vector2 max = Vector2.Max(from, to) + halfSize;
                foreach (var map in maps)
                {
                    if (!map || !map.gameObject.activeInHierarchy) continue;
                    var a = map.WorldToCell(min);
                    var b = map.WorldToCell(max);
                    var c = map.WorldToCell(new Vector2(min.x, max.y));
                    var d = map.WorldToCell(new Vector2(max.x, min.y));
                    var first = Vector3Int.Min(Vector3Int.Min(a,b), Vector3Int.Min(c,d));
                    var last = Vector3Int.Max(Vector3Int.Max(a,b), Vector3Int.Max(c,d));
                    for (int y = first.y; y <= last.y; y++)
                    for (int x = first.x; x <= last.x; x++)
                    {
                        var cell = new Vector3Int(x, y, 0);
                        var tile = map.GetTile<BreakableTerrainTile>(cell);
                        if (!tile) continue;
                        Vector3 center = map.GetCellCenterWorld(cell);
                        Vector2 extent = (Vector2)(map.CellToWorld(cell + new Vector3Int(1,1,0)) - map.CellToWorld(cell)) * 0.5f;
                        var bounds = new Bounds(center, new Vector3(2 * (Mathf.Abs(extent.x) + halfSize.x),
                            2 * (Mathf.Abs(extent.y) + halfSize.y), 1));
                        var start = new Vector3(from.x, from.y, center.z);
                        var delta = to - from;
                        if (!bounds.Contains(start) && (!bounds.IntersectRay(new Ray(start, delta.normalized), out float distance)
                            || distance > delta.magnitude)) continue;
                        broken |= BreakCell(map, cell);
                    }
                }
                return broken;
            }
        }
    }
}
