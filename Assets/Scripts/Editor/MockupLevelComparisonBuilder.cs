#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using NavMeshPlus.Components;
using NavMeshPlus.Extensions;
using Combat;
using Combat.Cameras;
using Combat.Cutscene;
using Combat.Dialogue;
using Combat.Navigation;
using Combat.ProceduralGeneration;

namespace TestFight.Editor
{
    /// <summary>
    /// Генерирует сцену Assets/Scenes/MockupLevelComparison.unity с двумя вариантами локации по макетам:
    /// - Слева (Variant_1_LevelTiles, X = 0): полностью из Assets/LevelTiles/
    /// - Справа (Variant_2_NewTilest, X = 130): конструкция из Assets/New_tilest/full_tileset_sharp-export.png,
    ///   а задний фон — только из Assets/LevelTiles/Background/.
    /// </summary>
    public static class MockupLevelComparisonBuilder
    {
        private const string ScenePath = "Assets/Scenes/MockupLevelComparison.unity";
        private const string NewTilestSpritePath = "Assets/New_tilest/full_tileset_sharp-export.png";
        private const string NewTilestTilesDir = "Assets/New_tilest/_Tiles";
        private const string NewTilestRuleTilePath = "Assets/New_tilest/NewTilest_RuleTile.asset";

        private const int MapMinX = -3;
        private const int MapMaxX = 118;
        private const int MapMinY = -2;
        private const int MapMaxY = 28;
        private const int MapWidth = MapMaxX - MapMinX + 1;
        private const int MapHeight = MapMaxY - MapMinY + 1;

        private const int Variant1OriginX = 0;
        private const int Variant2OriginX = 130;

        // Точная таблица 8-соседнего битового автотайлинга (N=1, NE=2, E=4, SE=8, S=16, SW=32, W=64, NW=128)
        private static readonly Dictionary<int, int> NewTilestBitmaskToIndex = new Dictionary<int, int>
        {
            { 4, 0 },   { 92, 1 },  { 124, 2 }, { 116, 3 }, { 80, 4 },
            { 16, 5 },  { 20, 6 },  { 87, 7 },  { 223, 8 }, { 241, 9 },
            { 21, 10 }, { 64, 11 }, { 29, 12 }, { 117, 13 }, { 85, 14 },
            { 71, 15 }, { 221, 16 }, { 125, 17 }, { 112, 18 }, { 31, 19 },
            { 253, 20 }, { 113, 21 }, { 28, 22 }, { 127, 23 }, { 247, 24 },
            { 209, 25 }, { 23, 26 }, { 199, 27 }, { 213, 28 }, { 95, 29 },
            { 255, 30 }, { 245, 31 }, { 81, 32 }, { 5, 33 },  { 84, 34 },
            { 93, 35 }, { 119, 36 }, { 215, 37 }, { 193, 38 }, { 17, 39 },
            { 1, 40 },  { 7, 41 },  { 197, 42 }, { 69, 43 }, { 68, 44 }, { 65, 45 }
        };

        private struct LevelTilesSet
        {
            public TileBase Floor;
            public TileBase FloorBroken;
            public TileBase Ceiling;
            public TileBase WallEdge;
            public TileBase WallBroken;
            public TileBase WallFill;
            public TileBase PlatRegular;
            public TileBase PlatRegular2;
            public TileBase PlatMoss;
            public TileBase PlatBlood;
            public TileBase PlatCliff;
            public TileBase Candles1;
            public TileBase Candles2;
            public TileBase Candles3;
            public TileBase Bones1;
            public TileBase Bones2;
            public TileBase Spiderweb;
        }

        private struct BackgroundTilesSet
        {
            public TileBase[] Base;
            public TileBase[] Cracks;
            public TileBase[] Moss;
            public TileBase[] Chains;
            public TileBase[] Torches;
            public TileBase[] Windows;
        }

        private struct PrefabBundle
        {
            public Sprite SquareSprite;
            public GameObject Player;
            public GameObject Fighter;
            public GameObject Archer;
            public GameObject Dummy;
            public GameObject Barrel;
            public GameObject Potion;
            public GameObject Canvas;
            public GameObject SoundMgr;
            public GameObject SettingsMgr;
            public GameObject SaveMgr;
            public GameObject CircleCharge;
            public GameObject WeakPoint;
            public Sprite CrossSprite;
        }

        [MenuItem("Tools/Level/Build Mockup Level Comparison (2 Variants)", priority = 22)]
        public static void BuildMockupLevelComparisonScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            TileBase[] newTilest = EnsureNewTilestAssets();
            RuleTile newTilestRuleTile = EnsureNewTilestRuleTile();
            BackgroundTilesSet bgTiles = LoadBackgroundTiles();
            LevelTilesSet levelTiles = LoadLevelTiles();
            PrefabBundle prefabs = LoadPrefabs();

            var rootVariant1 = new GameObject("--- VARIANT 1: LevelTiles (ALL) ---");
            var rootVariant2 = new GameObject("--- VARIANT 2: New_tilest + LevelTiles BG ---");
            var rootLights = new GameObject("--- LIGHTS & CAMERA ---");
            var rootManagers = new GameObject("--- MANAGERS & SYSTEMS ---");

            SetupEventSystem(rootManagers.transform);
            SetupLightingAndCamera(rootLights.transform, out CameraFollow2D camFollow);

            // Общая маска геометрии: true = камень, false = воздух
            bool[,] solid = BuildLayoutSolidGrid();
            bool[,] air = ComputeAirMask(solid);

            // Заголовки над двумя вариантами
            CreateWorldLabel("Header_Variant1",
                "ВАРИАНТ 1: ТОЛЬКО Assets/LevelTiles",
                new Vector3(Variant1OriginX + 55f, 25.5f, 0f), new Color(0.45f, 0.95f, 1f), rootVariant1.transform, 38);
            CreateWorldLabel("Header_Variant2",
                "ВАРИАНТ 2: New_tilest (конструкция) + LevelTiles (только фон)",
                new Vector3(Variant2OriginX + 55f, 25.5f, 0f), new Color(1f, 0.85f, 0.4f), rootVariant2.transform, 38);

            // 1. Левая локация: только Assets/LevelTiles
            BuildVariant1LevelTiles(Variant1OriginX, solid, air, levelTiles, bgTiles, rootVariant1.transform, rootLights.transform);
            PopulateMockupDetails(Variant1OriginX, "V1", prefabs, rootVariant1.transform, rootLights.transform, scene, spawnPlayer: true, camFollow: camFollow);

            // 2. Правая локация: конструкция из New_tilest (RuleTile + платформы), фон из LevelTiles/Background
            BuildVariant2NewTilest(Variant2OriginX, solid, air, newTilest, newTilestRuleTile, bgTiles, rootVariant2.transform, rootLights.transform);
            PopulateMockupDetails(Variant2OriginX, "V2", prefabs, rootVariant2.transform, rootLights.transform, scene, spawnPlayer: false, camFollow: null);

            // 3. Системы сцены, менеджеры и NavMesh2D
            SetupManagersAndNavMesh(prefabs, camFollow != null && camFollow.Target != null ? camFollow.Target.gameObject : null, rootManagers.transform, scene);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);

            Debug.Log($"<color=#00FFAA><b>[MockupLevelComparison]</b></color> Сцена <b>{ScenePath}</b> успешно создана!");
        }

        // =====================================================================
        // ПОДГОТОВКА ТАЙЛОВ И ПРЕФАБОВ
        // =====================================================================

        private static TileBase[] EnsureNewTilestAssets()
        {
            var result = new TileBase[46];
            UnityEngine.Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(NewTilestSpritePath);
            var spriteMap = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            for (int i = 0; i < allAssets.Length; i++)
            {
                if (allAssets[i] is Sprite sp)
                {
                    spriteMap[sp.name] = sp;
                }
            }

            if (spriteMap.Count < 46)
            {
                Debug.LogWarning($"[MockupLevelComparison] Ожидалось 46 спрайтов в {NewTilestSpritePath}, найдено: {spriteMap.Count}.");
            }

            if (!AssetDatabase.IsValidFolder(NewTilestTilesDir))
            {
                AssetDatabase.CreateFolder("Assets/New_tilest", "_Tiles");
            }

            for (int i = 0; i < 46; i++)
            {
                string spriteName = $"full_tileset_sharp-export_{i}";
                if (!spriteMap.TryGetValue(spriteName, out Sprite sprite) || sprite == null) continue;

                string tilePath = $"{NewTilestTilesDir}/newtile_{i:D2}.asset";
                Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(tilePath);
                if (tile == null)
                {
                    tile = ScriptableObject.CreateInstance<Tile>();
                    tile.sprite = sprite;
                    tile.color = Color.white;
                    tile.colliderType = Tile.ColliderType.Sprite;
                    AssetDatabase.CreateAsset(tile, tilePath);
                }
                else
                {
                    tile.sprite = sprite;
                    tile.color = Color.white;
                    tile.colliderType = Tile.ColliderType.Sprite;
                    EditorUtility.SetDirty(tile);
                }

                result[i] = tile;
            }

            AssetDatabase.SaveAssets();
            return result;
        }

        private static TileBase LoadTile(string path)
        {
            TileBase tile = AssetDatabase.LoadAssetAtPath<TileBase>(path);
            if (tile == null)
            {
                Debug.LogWarning($"[MockupLevelComparison] Не найден тайл: {path}");
            }
            return tile;
        }

        private static LevelTilesSet LoadLevelTiles()
        {
            const string lt = "Assets/LevelTiles";
            return new LevelTilesSet
            {
                Floor = LoadTile($"{lt}/Floor/_Tiles/Пол.asset"),
                FloorBroken = LoadTile($"{lt}/Floor/_Tiles/Пол сломаный.asset"),
                Ceiling = LoadTile($"{lt}/Ceiling/_Tiles/ceiling.asset"),
                WallEdge = LoadTile($"{lt}/Walls/Стена/_Tiles/Стена.asset"),
                WallBroken = LoadTile($"{lt}/Walls/Стена/_Tiles/Стена сломаная.asset"),
                WallFill = LoadTile($"{lt}/Walls/Стена/_Tiles/Стена продолжение.asset"),
                PlatRegular = LoadTile($"{lt}/Platforms/_Tiles/Плотформа обычная.asset"),
                PlatRegular2 = LoadTile($"{lt}/Platforms/_Tiles/Плотформа обычная 2.asset"),
                PlatMoss = LoadTile($"{lt}/Platforms/_Tiles/Плотформа обычная с плесенью.asset"),
                PlatBlood = LoadTile($"{lt}/Platforms/_Tiles/Плотформа обычная с кровякой.asset"),
                PlatCliff = LoadTile($"{lt}/Platforms/_Tiles/Плотформа обрыва.asset"),
                Candles1 = LoadTile($"{lt}/Decor/_Tiles/candles.asset"),
                Candles2 = LoadTile($"{lt}/Decor/_Tiles/candles2.asset"),
                Candles3 = LoadTile($"{lt}/Decor/_Tiles/candles3.asset"),
                Bones1 = LoadTile($"{lt}/Decor/_Tiles/bones1.asset"),
                Bones2 = LoadTile($"{lt}/Decor/_Tiles/bones2.asset"),
                Spiderweb = LoadTile($"{lt}/Decor/_Tiles/spiderweb1.asset")
            };
        }

        private static BackgroundTilesSet LoadBackgroundTiles()
        {
            const string y = "Assets/LevelTiles/Background/желтые/_Tiles";
            const string m = "Assets/LevelTiles/Background/замшелые/_Tiles";

            return new BackgroundTilesSet
            {
                Base = new[]
                {
                    LoadTile($"{y}/walltile.asset"),
                    LoadTile($"{y}/walltile2.asset"),
                    LoadTile($"{y}/walltile3.asset"),
                    LoadTile($"{y}/walltile4.asset")
                },
                Cracks = new[]
                {
                    LoadTile($"{y}/walltile_cracks.asset"),
                    LoadTile($"{m}/walltile_cracks_mossy.asset")
                },
                Moss = new[]
                {
                    LoadTile($"{y}/walltile_moss.asset"),
                    LoadTile($"{y}/walltile_moss2.asset"),
                    LoadTile($"{m}/walltile_mossy.asset"),
                    LoadTile($"{m}/walltile2_mossy.asset")
                },
                Chains = new[]
                {
                    LoadTile($"{y}/walltile_chains.asset"),
                    LoadTile($"{y}/walltile_chains2.asset"),
                    LoadTile($"{m}/walltile_chains_mossy.asset")
                },
                Torches = new[]
                {
                    LoadTile($"{y}/walltile_torch.asset"),
                    LoadTile($"{m}/walltile_torch_mossy.asset")
                },
                Windows = new[]
                {
                    LoadTile($"{y}/walltile_window.asset"),
                    LoadTile($"{m}/walltile_window_mossy.asset")
                }
            };
        }

        private static PrefabBundle LoadPrefabs()
        {
            var sq = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png");
            if (sq == null) sq = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

            return new PrefabBundle
            {
                SquareSprite = sq,
                Player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/Player.prefab"),
                Fighter = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_Fighter.prefab"),
                Archer = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_Archer.prefab"),
                Dummy = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/CombatDummy.prefab"),
                Barrel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Props/DestructibleBarrel.prefab"),
                Potion = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Props/HealingPotion.prefab"),
                Canvas = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/CombatCanvas.prefab"),
                SoundMgr = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Audio/SoundManager.prefab"),
                SettingsMgr = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Managers/CombatSettingsManager.prefab"),
                SaveMgr = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Managers/CombatSaveManager.prefab"),
                CircleCharge = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Focus/CircleCharge.prefab"),
                WeakPoint = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Focus/WeakPoint.prefab"),
                CrossSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Focus/CrossSprite.png")
            };
        }

        // =====================================================================
        // ОБЩИЙ МАКЕТ ПЕЩЕРЫ/ПОДЗЕМЕЛЬЯ (5 СЕКЦИЙ ПО 2 СКРИНАМ)
        // =====================================================================

        private static bool[,] BuildLayoutSolidGrid()
        {
            bool[,] solid = new bool[MapWidth, MapHeight];
            for (int x = 0; x < MapWidth; x++)
            {
                for (int y = 0; y < MapHeight; y++)
                {
                    solid[x, y] = true;
                }
            }

            void Carve(int x0, int x1, int y0, int y1)
            {
                for (int x = x0; x <= x1; x++)
                {
                    for (int y = y0; y <= y1; y++)
                    {
                        int gx = x - MapMinX;
                        int gy = y - MapMinY;
                        if (gx >= 0 && gx < MapWidth && gy >= 0 && gy < MapHeight)
                        {
                            solid[gx, gy] = false;
                        }
                    }
                }
            }

            // 1. Входная вертикальная шахта сверху + верхний коридор + спуск вниз
            Carve(4, 9, 16, MapMaxY);
            Carve(4, 23, 16, 20);
            Carve(19, 23, 10, 20);

            // 2. Комната с бочками и зельями (X = 19..34, Y = 10..15)
            Carve(19, 34, 10, 15);
            Carve(35, 36, 10, 13); // Проём в зал обучения

            // 3. Зал обучения бою со сводом («Меч в потолке» + «Учим драться»)
            Carve(37, 38, 10, 14);
            Carve(39, 40, 10, 15);
            Carve(41, 42, 10, 16);
            Carve(43, 44, 10, 17);
            Carve(45, 62, 10, 18);
            Carve(63, 64, 10, 13); // Проём в наклонный спуск

            // 4. Нисходящий ступенчатый туннель к залу кат-сцены
            Carve(65, 66, 9, 13);
            Carve(67, 68, 8, 12);
            Carve(69, 70, 7, 11);
            Carve(71, 72, 6, 10);
            Carve(73, 74, 5, 9);
            Carve(75, 81, 4, 8);

            // 5. Большой зал мини-кат-сцены и проход вправо («Роберт исчезает Иво подходит»)
            Carve(82, 108, 4, 14);
            Carve(109, 115, 4, 8);

            return solid;
        }

        private static bool[,] ComputeAirMask(bool[,] solid)
        {
            bool[,] air = new bool[MapWidth, MapHeight];
            for (int x = 0; x < MapWidth; x++)
            {
                for (int y = 0; y < MapHeight; y++)
                {
                    air[x, y] = !solid[x, y];
                }
            }
            return air;
        }

        private static bool IsSolidAt(bool[,] solid, int worldX, int worldY)
        {
            int gx = worldX - MapMinX;
            int gy = worldY - MapMinY;
            if (gx < 0 || gx >= MapWidth || gy < 0 || gy >= MapHeight) return true;
            return solid[gx, gy];
        }

        private static bool ShouldPaintBackgroundAt(bool[,] solid, int worldX, int worldY)
        {
            if (!IsSolidAt(solid, worldX, worldY)) return true;

            // 1-тайловый кант за твёрдыми краями, чтобы прозрачные отступы тайлов не давали щелей
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!IsSolidAt(solid, worldX + dx, worldY + dy)) return true;
                }
            }
            return false;
        }

        // =====================================================================
        // ПОСТРОЕНИЕ ВАРИАНТА 1 (ТОЛЬКО LevelTiles)
        // =====================================================================

        private static void BuildVariant1LevelTiles(
            int originX,
            bool[,] solid,
            bool[,] air,
            LevelTilesSet lt,
            BackgroundTilesSet bg,
            Transform parent,
            Transform lightsParent)
        {
            CreateGridLayers("Grid_Variant1_LevelTiles", originX, parent,
                out Tilemap bgMap, out Tilemap decorMap, out Tilemap solidMap, out Tilemap platMap);

            PaintBackgroundTilemap(bgMap, originX, solid, air, bg, lightsParent);

            var flipXMatrix = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));

            for (int x = MapMinX; x <= MapMaxX; x++)
            {
                for (int y = MapMinY; y <= MapMaxY; y++)
                {
                    int hash = Mathf.Abs(x * 73856093 ^ y * 19349663);

                    if (IsSolidAt(solid, x, y))
                    {
                        bool airUp = !IsSolidAt(solid, x, y + 1);
                        bool airDown = !IsSolidAt(solid, x, y - 1);
                        bool airRight = !IsSolidAt(solid, x + 1, y);
                        bool airLeft = !IsSolidAt(solid, x - 1, y);

                        TileBase chosen;
                        Matrix4x4 matrix = Matrix4x4.identity;

                        if (airUp)
                        {
                            chosen = (hash % 5 == 0 && lt.FloorBroken != null) ? lt.FloorBroken : lt.Floor;
                        }
                        else if (airDown)
                        {
                            chosen = lt.Ceiling;
                        }
                        else if (airRight)
                        {
                            chosen = (hash % 4 == 0 && lt.WallBroken != null) ? lt.WallBroken : lt.WallEdge;
                        }
                        else if (airLeft)
                        {
                            chosen = (hash % 4 == 0 && lt.WallBroken != null) ? lt.WallBroken : lt.WallEdge;
                            matrix = flipXMatrix;
                        }
                        else
                        {
                            chosen = lt.WallFill;
                        }

                        if (chosen != null)
                        {
                            var cell = new Vector3Int(x, y, 0);
                            solidMap.SetTile(cell, chosen);
                            if (matrix != Matrix4x4.identity) solidMap.SetTransformMatrix(cell, matrix);
                        }
                    }
                    else
                    {
                        // Декор из LevelTiles/Decor/ в ключевых точках комнат
                        bool floorBelow = IsSolidAt(solid, x, y - 1);
                        bool ceilAbove = IsSolidAt(solid, x, y + 1);
                        bool wallLeft = IsSolidAt(solid, x - 1, y);
                        bool wallRight = IsSolidAt(solid, x + 1, y);
                        var cell = new Vector3Int(x, y, 0);

                        if (ceilAbove && wallRight && y < 22 && lt.Spiderweb != null)
                        {
                            decorMap.SetTile(cell, lt.Spiderweb);
                        }
                        else if (ceilAbove && wallLeft && y < 22 && lt.Spiderweb != null)
                        {
                            decorMap.SetTile(cell, lt.Spiderweb);
                            decorMap.SetTransformMatrix(cell, flipXMatrix);
                        }
                        else if (floorBelow && !wallLeft && !wallRight && x >= 12 && x <= 107)
                        {
                            if (x == 21 || x == 47 || x == 60 || x == 84 || x == 104)
                            {
                                TileBase candle = (hash % 3) switch
                                {
                                    0 => lt.Candles1,
                                    1 => lt.Candles2,
                                    _ => lt.Candles3
                                };
                                if (candle != null) decorMap.SetTile(cell, candle);
                            }
                            else if (x == 33 || x == 55 || x == 97)
                            {
                                TileBase bone = hash % 2 == 0 ? lt.Bones1 : lt.Bones2;
                                if (bone != null) decorMap.SetTile(cell, bone);
                            }
                        }
                    }
                }
            }

            // Полка под лучника в зале 5 (X = 82..88, Y = 9) из LevelTiles/Platforms/
            for (int px = 82; px <= 88; px++)
            {
                var cell = new Vector3Int(px, 9, 0);
                if (px == 88 && lt.PlatCliff != null)
                {
                    platMap.SetTile(cell, lt.PlatCliff);
                    platMap.SetTransformMatrix(cell, flipXMatrix);
                }
                else
                {
                    TileBase pt = (px % 4) switch
                    {
                        0 => lt.PlatMoss,
                        1 => lt.PlatRegular,
                        2 => lt.PlatRegular2,
                        _ => lt.PlatBlood
                    };
                    if (pt != null) platMap.SetTile(cell, pt);
                }
            }
        }

        // =====================================================================
        // ПОСТРОЕНИЕ ВАРИАНТА 2 (New_tilest + ТОЛЬКО ФОН ИЗ LevelTiles/Background)
        // =====================================================================

        [MenuItem("Tools/Level/Generate New_tilest RuleTile", priority = 23)]
        public static RuleTile EnsureNewTilestRuleTile()
        {
            UnityEngine.Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(NewTilestSpritePath);
            var spriteMap = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            for (int i = 0; i < allAssets.Length; i++)
            {
                if (allAssets[i] is Sprite sp) spriteMap[sp.name] = sp;
            }

            RuleTile ruleTile = AssetDatabase.LoadAssetAtPath<RuleTile>(NewTilestRuleTilePath);
            if (ruleTile == null)
            {
                ruleTile = ScriptableObject.CreateInstance<RuleTile>();
                AssetDatabase.CreateAsset(ruleTile, NewTilestRuleTilePath);
            }

            spriteMap.TryGetValue("full_tileset_sharp-export_30", out Sprite defaultSprite);
            ruleTile.m_DefaultSprite = defaultSprite;
            ruleTile.m_DefaultColliderType = Tile.ColliderType.Sprite;
            ruleTile.m_TilingRules = new List<RuleTile.TilingRule>(46);

            foreach (var kv in NewTilestBitmaskToIndex)
            {
                int mask = kv.Key;
                int spriteIdx = kv.Value;
                if (!spriteMap.TryGetValue($"full_tileset_sharp-export_{spriteIdx}", out Sprite sp) || sp == null) continue;

                var rule = new RuleTile.TilingRule
                {
                    m_Id = spriteIdx + 1,
                    m_Sprites = new[] { sp },
                    m_ColliderType = Tile.ColliderType.Sprite,
                    m_Output = RuleTile.TilingRuleOutput.OutputSprite.Single,
                    m_Neighbors = new List<int>(),
                    m_NeighborPositions = new List<Vector3Int>()
                };

                bool hasN = (mask & 1) != 0;
                bool hasNE = (mask & 2) != 0;
                bool hasE = (mask & 4) != 0;
                bool hasSE = (mask & 8) != 0;
                bool hasS = (mask & 16) != 0;
                bool hasSW = (mask & 32) != 0;
                bool hasW = (mask & 64) != 0;
                bool hasNW = (mask & 128) != 0;

                AddRuleNeighbor(rule, new Vector3Int(0, 1, 0), hasN);
                AddRuleNeighbor(rule, new Vector3Int(1, 0, 0), hasE);
                AddRuleNeighbor(rule, new Vector3Int(0, -1, 0), hasS);
                AddRuleNeighbor(rule, new Vector3Int(-1, 0, 0), hasW);

                if (hasN && hasE) AddRuleNeighbor(rule, new Vector3Int(1, 1, 0), hasNE);
                if (hasS && hasE) AddRuleNeighbor(rule, new Vector3Int(1, -1, 0), hasSE);
                if (hasS && hasW) AddRuleNeighbor(rule, new Vector3Int(-1, -1, 0), hasSW);
                if (hasN && hasW) AddRuleNeighbor(rule, new Vector3Int(-1, 1, 0), hasNW);

                ruleTile.m_TilingRules.Add(rule);
            }

            EditorUtility.SetDirty(ruleTile);
            AssetDatabase.SaveAssets();
            Debug.Log($"[MockupLevelComparison] RuleTile сохранён ({ruleTile.m_TilingRules.Count} правил): {NewTilestRuleTilePath}");
            return ruleTile;
        }

        private static void AddRuleNeighbor(RuleTile.TilingRule rule, Vector3Int pos, bool isSolid)
        {
            rule.m_NeighborPositions.Add(pos);
            rule.m_Neighbors.Add(isSolid
                ? RuleTile.TilingRuleOutput.Neighbor.This
                : RuleTile.TilingRuleOutput.Neighbor.NotThis);
        }

        private static void BuildVariant2NewTilest(
            int originX,
            bool[,] solid,
            bool[,] air,
            TileBase[] newTilest,
            RuleTile ruleTile,
            BackgroundTilesSet bg,
            Transform parent,
            Transform lightsParent)
        {
            CreateGridLayers("Grid_Variant2_NewTilest", originX, parent,
                out Tilemap bgMap, out Tilemap decorMap, out Tilemap solidMap, out Tilemap platMap);

            // Слой декора оставляем пустым в Варианте 2 (только фон берётся из LevelTiles)
            decorMap.gameObject.SetActive(false);

            PaintBackgroundTilemap(bgMap, originX, solid, air, bg, lightsParent);

            for (int x = MapMinX; x <= MapMaxX; x++)
            {
                for (int y = MapMinY; y <= MapMaxY; y++)
                {
                    if (!IsSolidAt(solid, x, y)) continue;

                    if (ruleTile != null)
                    {
                        solidMap.SetTile(new Vector3Int(x, y, 0), ruleTile);
                    }
                    else
                    {
                        int mask = Compute8Bitmask(solid, x, y);
                        int tileIdx = NewTilestBitmaskToIndex.TryGetValue(mask, out int found) ? found : 30;
                        TileBase tile = tileIdx >= 0 && tileIdx < newTilest.Length ? newTilest[tileIdx] : null;
                        if (tile != null) solidMap.SetTile(new Vector3Int(x, y, 0), tile);
                    }
                }
            }

            solidMap.RefreshAllTiles();

            // Выступ для лучника (X = 82..88, Y = 9) — только тайлы из New_tilest (newtile_44 + конец newtile_11)
            for (int px = 82; px <= 88; px++)
            {
                TileBase pTile = (px == 88) ? newTilest[11] : newTilest[44];
                if (pTile != null)
                {
                    platMap.SetTile(new Vector3Int(px, 9, 0), pTile);
                }
            }
        }

        private static int Compute8Bitmask(bool[,] solid, int x, int y)
        {
            bool n = IsSolidAt(solid, x, y + 1);
            bool e = IsSolidAt(solid, x + 1, y);
            bool s = IsSolidAt(solid, x, y - 1);
            bool w = IsSolidAt(solid, x - 1, y);

            bool ne = n && e && IsSolidAt(solid, x + 1, y + 1);
            bool se = s && e && IsSolidAt(solid, x + 1, y - 1);
            bool sw = s && w && IsSolidAt(solid, x - 1, y - 1);
            bool nw = n && w && IsSolidAt(solid, x - 1, y + 1);

            int mask = 0;
            if (n) mask += 1;
            if (ne) mask += 2;
            if (e) mask += 4;
            if (se) mask += 8;
            if (s) mask += 16;
            if (sw) mask += 32;
            if (w) mask += 64;
            if (nw) mask += 128;
            return mask;
        }

        // =====================================================================
        // ОБЩИЙ ФОН ИЗ Assets/LevelTiles/Background/
        // =====================================================================

        private static void PaintBackgroundTilemap(
            Tilemap bgMap,
            int originX,
            bool[,] solid,
            bool[,] air,
            BackgroundTilesSet bg,
            Transform lightsParent)
        {
            for (int x = MapMinX; x <= MapMaxX; x++)
            {
                for (int y = MapMinY; y <= MapMaxY; y++)
                {
                    if (!ShouldPaintBackgroundAt(solid, x, y)) continue;

                    int hash = Mathf.Abs(x * 73856093 ^ y * 19349663);
                    bool isAir = !IsSolidAt(solid, x, y);
                    bool airBelowSolid = isAir && IsSolidAt(solid, x, y + 1);
                    bool airAboveFloor = isAir && IsSolidAt(solid, x, y - 1);

                    TileBase chosen = bg.Base[hash % bg.Base.Length];

                    if (isAir)
                    {
                        // Факелы со светом каждые 10 клеток по длине залов
                        if (x >= 10 && x <= 106 && (x - 10) % 10 == 0 &&
                            ((y == 13 && (x >= 20 && x <= 62)) || (y == 7 && x >= 83 && x <= 106) || y == 18))
                        {
                            TileBase torch = bg.Torches[hash % bg.Torches.Length];
                            if (torch != null)
                            {
                                chosen = torch;
                                CreatePointLight(
                                    $"Light_Torch_{originX}_{x}_{y}",
                                    new Vector3(originX + x + 0.5f, y + 0.5f, 0f),
                                    new Color(1.0f, 0.72f, 0.30f),
                                    1.65f,
                                    7.0f,
                                    lightsParent);
                            }
                        }
                        // Окна в верхнем коридоре и зале кат-сцены
                        else if ((y == 16 && (x == 50 || x == 57)) || (y == 11 && (x == 92 || x == 100)))
                        {
                            TileBase win = bg.Windows[hash % bg.Windows.Length];
                            if (win != null) chosen = win;
                        }
                        // Цепи под потолком
                        else if (airBelowSolid && hash % 4 == 0)
                        {
                            TileBase ch = bg.Chains[hash % bg.Chains.Length];
                            if (ch != null) chosen = ch;
                        }
                        // Замшелые кирпичи ближе к полу
                        else if ((airAboveFloor || hash % 6 == 0) && bg.Moss.Length > 0)
                        {
                            if (hash % 3 == 0)
                            {
                                TileBase moss = bg.Moss[hash % bg.Moss.Length];
                                if (moss != null) chosen = moss;
                            }
                        }
                        else if (hash % 8 == 0 && bg.Cracks.Length > 0)
                        {
                            TileBase cr = bg.Cracks[hash % bg.Cracks.Length];
                            if (cr != null) chosen = cr;
                        }
                    }

                    if (chosen != null)
                    {
                        bgMap.SetTile(new Vector3Int(x, y, 0), chosen);
                    }
                }
            }
        }

        private static void CreateGridLayers(
            string gridName,
            int originX,
            Transform parent,
            out Tilemap bgMap,
            out Tilemap decorMap,
            out Tilemap solidMap,
            out Tilemap platMap)
        {
            var gridGo = new GameObject(gridName, typeof(Grid));
            gridGo.transform.position = new Vector3(originX, 0f, 0f);
            gridGo.transform.SetParent(parent, false);
            gridGo.GetComponent<Grid>().cellSize = new Vector3(1f, 1f, 0f);

            bgMap = CreateChildTilemap(gridGo.transform, "Tilemap_Background", -95, hasCollider: false, isOneWay: false);
            decorMap = CreateChildTilemap(gridGo.transform, "Tilemap_Decor", -50, hasCollider: false, isOneWay: false);
            solidMap = CreateChildTilemap(gridGo.transform, "Tilemap_Solid", 0, hasCollider: true, isOneWay: false);
            platMap = CreateChildTilemap(gridGo.transform, "Tilemap_Platforms", 1, hasCollider: true, isOneWay: true);
        }

        private static Tilemap CreateChildTilemap(Transform gridParent, string name, int sortingOrder, bool hasCollider, bool isOneWay)
        {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(gridParent, false);

            var tm = go.GetComponent<Tilemap>();
            var renderer = go.GetComponent<TilemapRenderer>();
            renderer.sortingOrder = sortingOrder;

            if (hasCollider)
            {
                var tmCol = go.AddComponent<TilemapCollider2D>();
                tmCol.compositeOperation = Collider2D.CompositeOperation.Merge;

                var rb = go.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Static;

                var comp = go.AddComponent<CompositeCollider2D>();
                comp.geometryType = CompositeCollider2D.GeometryType.Polygons;

                if (isOneWay)
                {
                    var eff = go.AddComponent<PlatformEffector2D>();
                    eff.useOneWay = true;
                    eff.surfaceArc = 170f;
                    comp.usedByEffector = true;
                }
            }

            return tm;
        }

        // =====================================================================
        // ОБЪЕКТЫ МАКЕТА: БОЧКИ, МЕЧ В ПОТОЛКЕ, БОЕЦ, КАТ-СЦЕНА И ЗАЛ
        // =====================================================================

        private static void PopulateMockupDetails(
            int originX,
            string tag,
            PrefabBundle prefabs,
            Transform parent,
            Transform lightsParent,
            Scene scene,
            bool spawnPlayer,
            CameraFollow2D camFollow)
        {
            var propsRoot = new GameObject($"{tag}_Props_And_Entities");
            propsRoot.transform.SetParent(parent, false);

            // Точка спавна игрока в начале верхнего левого коридора
            if (spawnPlayer && prefabs.Player != null)
            {
                var player = InstantiatePrefabAt(prefabs.Player, "Player", new Vector3(originX + 6.5f, 17.6f, 0f), propsRoot.transform, scene);
                if (camFollow != null) camFollow.Target = player.transform;
            }
            else
            {
                CreateWorldLabel($"{tag}_SpawnHint", "Старт Варианта 2\n(Перетащите сюда Player для теста)",
                    new Vector3(originX + 6.5f, 18.2f, 0f), new Color(1f, 0.85f, 0.4f), propsRoot.transform, 22);
            }

            // Секция B: «Бочки с зельями» (X = 24..33, пол на Y = 10)
            if (prefabs.Barrel != null)
            {
                float[] xs = { 24.5f, 26.0f, 27.5f, 29.0f, 30.5f, 32.0f, 25.3f, 27.0f, 28.8f, 31.0f };
                float[] ys = { 10.55f, 10.55f, 10.55f, 10.55f, 10.55f, 10.55f, 11.75f, 11.75f, 11.75f, 11.75f };
                for (int i = 0; i < xs.Length; i++)
                {
                    InstantiatePrefabAt(prefabs.Barrel, $"{tag}_Barrel_{i + 1}", new Vector3(originX + xs[i], ys[i], 0f), propsRoot.transform, scene);
                }
            }
            if (prefabs.Potion != null)
            {
                InstantiatePrefabAt(prefabs.Potion, $"{tag}_Potion_1", new Vector3(originX + 26.6f, 10.55f, 0f), propsRoot.transform, scene);
                InstantiatePrefabAt(prefabs.Potion, $"{tag}_Potion_2", new Vector3(originX + 30.0f, 10.55f, 0f), propsRoot.transform, scene);
            }
            CreateWorldLabel($"{tag}_Label_Barrels", "Бочки с зельями",
                new Vector3(originX + 28.5f, 8.2f, 0f), new Color(1f, 0.85f, 0.55f), propsRoot.transform, 24);

            // Секция C: «Меч в потолке» + спарринг-боец («Учим драться по направлениям, пока без смертей и убийств»)
            CreateCeilingSwordVisual(originX + 54.0f, 18.4f, prefabs.SquareSprite, propsRoot.transform, lightsParent, tag);
            CreateWorldLabel($"{tag}_Label_CeilingSword", "Меч в потолке",
                new Vector3(originX + 54.0f, 20.6f, 0f), new Color(0.85f, 0.95f, 1f), propsRoot.transform, 24);

            if (prefabs.Dummy != null)
            {
                InstantiatePrefabAt(prefabs.Dummy, $"{tag}_SparringNPC", new Vector3(originX + 55.0f, 10.5f, 0f), propsRoot.transform, scene);
            }
            CreateWorldLabel($"{tag}_Label_CombatTut", "Бла бла\nУчим драться по направлениям, пока без смертей и убийств.",
                new Vector3(originX + 52.5f, 8.1f, 0f), new Color(0.75f, 0.95f, 1f), propsRoot.transform, 22);

            // Секция E: Зал кат-сцены (пол на Y = 4, полка Y = 10)
            CreateWorldLabel($"{tag}_Label_CutsceneHall", "Мини касцена, задаём контекст",
                new Vector3(originX + 95.0f, 16.5f, 0f), new Color(1f, 0.8f, 0.45f), propsRoot.transform, 26);

            if (prefabs.Archer != null)
            {
                var archer = InstantiatePrefabAt(prefabs.Archer, $"{tag}_HallArcher", new Vector3(originX + 85.0f, 10.5f, 0f), propsRoot.transform, scene);
                DisableRespawn(archer);
            }
            if (prefabs.Fighter != null)
            {
                var f1 = InstantiatePrefabAt(prefabs.Fighter, $"{tag}_HallFighter_1", new Vector3(originX + 91.5f, 4.5f, 0f), propsRoot.transform, scene);
                var f2 = InstantiatePrefabAt(prefabs.Fighter, $"{tag}_HallFighter_2", new Vector3(originX + 95.0f, 4.5f, 0f), propsRoot.transform, scene);
                DisableRespawn(f1);
                DisableRespawn(f2);
            }

            // Заглушки для фиолетового щитовика, парящей сферы, и зелёного Роберта / Драматурга (чтобы всё было как на макете)
            CreatePlaceholderActor($"{tag}_ShieldEnemy_Placeholder", "Щитовик (Enemy_Shield)",
                new Vector3(originX + 99.0f, 5.1f, 0f), new Vector3(1.1f, 2.1f, 1f), new Color(0.65f, 0.3f, 0.9f), prefabs.SquareSprite, propsRoot.transform);
            CreatePlaceholderActor($"{tag}_VoidOrb_Placeholder", "Бла бла бла",
                new Vector3(originX + 97.5f, 10.2f, 0f), new Vector3(1.3f, 1.3f, 1f), new Color(0.55f, 0.15f, 0.85f), prefabs.SquareSprite, propsRoot.transform);
            var robertGo = CreatePlaceholderActor($"{tag}_RobertDramaturg", "Роберт / Драматург",
                new Vector3(originX + 104.0f, 5.0f, 0f), new Vector3(0.95f, 2.0f, 1f), new Color(0.25f, 0.85f, 0.35f), prefabs.SquareSprite, propsRoot.transform);

            CreateWorldLabel($"{tag}_Label_Outro", "Роберт исчезает Иво подходит →",
                new Vector3(originX + 114.5f, 7.0f, 0f), new Color(0.55f, 1f, 0.65f), propsRoot.transform, 22);

            // Готовая триггерная зона кат-сцены на входе в большой зал
            SetupHallCutsceneTrigger(originX, tag, robertGo.transform, propsRoot.transform);
        }

        private static void SetupHallCutsceneTrigger(int originX, string tag, Transform robertActor, Transform parent)
        {
            var trigGo = new GameObject($"Cutscene_{tag}_HallIntro", typeof(BoxCollider2D), typeof(CutsceneTrigger2D));
            trigGo.transform.position = new Vector3(originX + 80.5f, 6.0f, 0f);
            trigGo.transform.SetParent(parent, false);

            var box = trigGo.GetComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = new Vector2(3.5f, 4.5f);

            var camPtGo = new GameObject("CamPoint_HallCenter");
            camPtGo.transform.SetParent(trigGo.transform, false);
            camPtGo.transform.position = new Vector3(originX + 95.0f, 8.8f, 0f);

            var wpGo = new GameObject("Waypoint_RobertExit");
            wpGo.transform.SetParent(trigGo.transform, false);
            wpGo.transform.position = new Vector3(originX + 113.0f, 5.0f, 0f);

            var trigger = trigGo.GetComponent<CutsceneTrigger2D>();
            trigger.cutsceneName = $"{tag}: Мини-катсцена зала";
            trigger.playOnce = true;
            trigger.lockPlayerControl = true;
            trigger.showLetterboxBars = true;

            trigger.steps = new List<CutsceneStep>
            {
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraMove,
                    stepLabel = "Показать зал и врагов",
                    cameraTargetPoint = camPtGo.transform,
                    changeOrthoSize = true,
                    targetOrthoSize = 6.5f,
                    duration = 1.1f
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Dialogue,
                    stepLabel = "Контекст перед боем",
                    dialogueLines = new List<DialogueLine>
                    {
                        new DialogueLine("Незнакомец (Сфера)", "Бла бла бла... (задаём контекст)", new Color(0.75f, 0.45f, 1f)),
                        new DialogueLine("Роберт", "Драматург наблюдает...", new Color(0.4f, 0.95f, 0.5f))
                    }
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.MoveActor,
                    stepLabel = "Роберт уходит",
                    actor = robertActor,
                    moveTargetPoint = wpGo.transform,
                    moveSpeed = 5.0f,
                    waitForCompletion = false
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraReturnToPlayer,
                    stepLabel = "Вернуть камеру к игроку",
                    duration = 0.8f
                }
            };
        }

        private static void CreateCeilingSwordVisual(float x, float y, Sprite sq, Transform parent, Transform lightsParent, string tag)
        {
            var pivot = new GameObject($"{tag}_CeilingSword");
            pivot.transform.position = new Vector3(x, y, 0f);
            pivot.transform.rotation = Quaternion.Euler(0f, 0f, -28f);
            pivot.transform.SetParent(parent, false);

            var blade = new GameObject("Blade", typeof(SpriteRenderer));
            blade.transform.SetParent(pivot.transform, false);
            blade.transform.localScale = new Vector3(0.22f, 1.8f, 1f);
            var bSr = blade.GetComponent<SpriteRenderer>();
            bSr.sprite = sq;
            bSr.color = new Color(0.88f, 0.92f, 0.98f);
            bSr.sortingOrder = 4;

            var guard = new GameObject("Guard", typeof(SpriteRenderer));
            guard.transform.SetParent(pivot.transform, false);
            guard.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            guard.transform.localScale = new Vector3(0.65f, 0.14f, 1f);
            var gSr = guard.GetComponent<SpriteRenderer>();
            gSr.sprite = sq;
            gSr.color = new Color(0.85f, 0.65f, 0.25f);
            gSr.sortingOrder = 5;

            CreatePointLight($"Light_Sword_{tag}", new Vector3(x, y - 0.5f, 0f), new Color(0.6f, 0.85f, 1f), 1.4f, 5f, lightsParent);
        }

        private static GameObject CreatePlaceholderActor(string name, string label, Vector3 pos, Vector3 scale, Color col, Sprite sq, Transform parent)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.transform.SetParent(parent, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sq;
            sr.color = col;
            sr.sortingOrder = 3;

            CreateWorldLabel($"{name}_Label", label, pos + new Vector3(0f, scale.y * 0.65f + 0.5f, 0f), col, parent, 20);
            return go;
        }

        // =====================================================================
        // СИСТЕМЫ СЦЕНЫ, КАМЕРА, МЕНЕДЖЕРЫ И NAVMESH2D
        // =====================================================================

        private static void SetupEventSystem(Transform parent)
        {
            var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
            go.transform.SetParent(parent, false);
        }

        private static void SetupLightingAndCamera(Transform parent, out CameraFollow2D camFollow)
        {
            var lightObj = new GameObject("Global Light 2D", typeof(Light2D));
            lightObj.transform.SetParent(parent, false);
            var l2d = lightObj.GetComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Global;
            l2d.color = new Color(0.82f, 0.88f, 1.0f, 1f);
            l2d.intensity = 0.72f;

            var camObj = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener),
                typeof(UniversalAdditionalCameraData), typeof(CameraFollow2D));
            camObj.transform.SetParent(parent, false);
            camObj.tag = "MainCamera";
            var cam = camObj.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 1f);
            camObj.transform.position = new Vector3(6.5f, 17.5f, -10f);

            camFollow = camObj.GetComponent<CameraFollow2D>();
            camFollow.DeadzoneSize = new Vector2(0.6f, 0.4f);
            camFollow.Offset = new Vector2(0f, 1.0f);
            camFollow.SmoothTimeX = 0.12f;
            camFollow.SmoothTimeY = 0.15f;
            camFollow.EnableZoom = true;
            camFollow.MinOrthoSize = 3.0f;
            camFollow.MaxOrthoSize = 25.0f;
        }

        private static void SetupManagersAndNavMesh(PrefabBundle prefabs, GameObject playerObj, Transform parent, Scene scene)
        {
            GameObject canvasObj = null;
            if (prefabs.Canvas != null)
            {
                canvasObj = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.Canvas, scene);
                canvasObj.name = "CombatCanvas";
                canvasObj.transform.SetParent(parent, false);
                if (canvasObj.transform.Find("PlayerHealthBar") == null)
                {
                    var hbGo = new GameObject("PlayerHealthBar", typeof(RectTransform), typeof(Combat.UI.PlayerHealthBarUI));
                    hbGo.transform.SetParent(canvasObj.transform, false);
                }
            }

            if (prefabs.SettingsMgr != null)
            {
                var sm = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.SettingsMgr, scene);
                sm.name = "[CombatSettingsManager]";
                sm.transform.SetParent(parent, false);
            }
            if (prefabs.SaveMgr != null)
            {
                var svm = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.SaveMgr, scene);
                svm.name = "[CombatSaveManager]";
                svm.transform.SetParent(parent, false);
            }
            if (prefabs.SoundMgr != null)
            {
                var snd = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.SoundMgr, scene);
                snd.name = "[SoundManager]";
                snd.transform.SetParent(parent, false);
            }

            var focusObj = new GameObject("FocusManager", typeof(FocusManager), typeof(WeakPointSpawner));
            focusObj.transform.SetParent(parent, false);
            var focusMgr = focusObj.GetComponent<FocusManager>();
            var wps = focusObj.GetComponent<WeakPointSpawner>();

            var fmSer = new SerializedObject(focusMgr);
            fmSer.FindProperty("circleChargePrefab").objectReferenceValue = prefabs.CircleCharge;
            fmSer.FindProperty("weakPointSpawner").objectReferenceValue = wps;
            if (playerObj != null)
            {
                fmSer.FindProperty("playerFocusController").objectReferenceValue =
                    playerObj.GetComponent<Combat.Player.PlayerFocusController>();
                var fw = playerObj.GetComponentInChildren<Fencing.FencingWheel>();
                if (fw != null) fmSer.FindProperty("fencingWheel").objectReferenceValue = fw;
            }
            if (canvasObj != null)
            {
                var vignette = canvasObj.transform.Find("FocusVignette");
                if (vignette != null) fmSer.FindProperty("vignetteCanvasGroup").objectReferenceValue = vignette.GetComponent<CanvasGroup>();
            }
            fmSer.ApplyModifiedPropertiesWithoutUndo();

            var wpsSer = new SerializedObject(wps);
            wpsSer.FindProperty("weakPointPrefab").objectReferenceValue = prefabs.WeakPoint;
            wpsSer.FindProperty("crossSprite").objectReferenceValue = prefabs.CrossSprite;
            wpsSer.ApplyModifiedPropertiesWithoutUndo();

            var navGraphObj = new GameObject("[SYSTEM] PlatformNavGraph2D", typeof(PlatformNavGraph2D));
            navGraphObj.transform.SetParent(parent, false);

            var navMeshObj = new GameObject("[SYSTEM] NavMesh2D_Manager",
                typeof(NavMesh2DManager), typeof(NavMeshSurface), typeof(CollectSources2d));
            navMeshObj.transform.SetParent(parent, false);
            var surface = navMeshObj.GetComponent<NavMeshSurface>();
            if (surface != null) surface.BuildNavMesh();

            var directorObj = new GameObject("[SYSTEM] ArenaDirector2D", typeof(ArenaDirector2D));
            directorObj.transform.SetParent(parent, false);
        }

        private static GameObject InstantiatePrefabAt(GameObject prefab, string name, Vector3 pos, Transform parent, Scene scene)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.position = pos;
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void DisableRespawn(GameObject enemyGo)
        {
            if (enemyGo == null) return;
            var ai = enemyGo.GetComponent<EnemyAIController2D>();
            if (ai == null) return;
            var so = new SerializedObject(ai);
            var prop = so.FindProperty("respawnOnDeath");
            if (prop != null)
            {
                prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void CreatePointLight(string name, Vector3 pos, Color color, float intensity, float radius, Transform parent)
        {
            var lightGo = new GameObject(name, typeof(Light2D));
            lightGo.transform.position = pos;
            lightGo.transform.SetParent(parent, false);

            var l2d = lightGo.GetComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = color;
            l2d.intensity = intensity;
            l2d.pointLightOuterRadius = radius;
            l2d.pointLightInnerRadius = radius * 0.25f;
        }

        private static void CreateWorldLabel(string name, string text, Vector3 pos, Color color, Transform parent, int fontSize = 24)
        {
            var go = new GameObject(name, typeof(TextMesh));
            go.transform.position = pos;
            go.transform.SetParent(parent, false);

            var tm = go.GetComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = fontSize;
            tm.characterSize = 0.09f;
            tm.alignment = TextAlignment.Center;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = color;
            tm.fontStyle = FontStyle.Bold;
        }

        private static void AddSceneToBuildSettings(string path)
        {
            var currentScenes = EditorBuildSettings.scenes;
            foreach (var s in currentScenes)
            {
                if (s.path == path) return;
            }

            var newScenes = new EditorBuildSettingsScene[currentScenes.Length + 1];
            for (int i = 0; i < currentScenes.Length; i++) newScenes[i] = currentScenes[i];
            newScenes[newScenes.Length - 1] = new EditorBuildSettingsScene(path, true);
            EditorBuildSettings.scenes = newScenes;
        }
    }
}
#endif
