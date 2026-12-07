using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering.Universal;
using UnityEngine.EventSystems;
using UnityEngine.Tilemaps;
using NavMeshPlus.Components;
using NavMeshPlus.Extensions;
using Combat;
using Combat.Background;
using Combat.Cameras;
using Combat.Navigation;
using Combat.ProceduralGeneration;
using LevelGeneration;

namespace TestFight.Editor
{
    /// <summary>
    /// Генерирует сцену Assets/Scenes/ShowcaseAndBattle.unity:
    /// - Слева (X = -4..58): локация показа механик с фоном из Tilemap (Assets/New_tilest)
    /// - Справа (X = 58..150): арена боя с 3-слойным параллаксом и 3 закрывающимися отсеками (5 мечников + 3 лучника).
    /// </summary>
    public static class ShowcaseAndBattleSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/ShowcaseAndBattle.unity";
        private const string TilesFolder = "Assets/New_tilest/Tiles";

        [MenuItem("Tools/Level/Build Showcase & Battle Scene", priority = 20)]
        public static void BuildShowcaseAndBattleScene()
        {
            // 1. Гарантируем настройку спрайтов и Tile-ассетов из New_tilest
            NewTilestSetupUtility.SetupAllTiles();

            // 2. Создаём чистую сцену
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var squareSprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png");
            if (squareSprite == null)
            {
                squareSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            }

            // Префабы
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/Player.prefab");
            var fighterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_Fighter.prefab");
            var archerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_Archer.prefab");
            var dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/CombatDummy.prefab");
            var doorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Environment/DungeonPortcullisDoor.prefab");
            var barrelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Props/DestructibleBarrel.prefab");
            var potionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Props/HealingPotion.prefab");
            var canvasPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/CombatCanvas.prefab");
            var soundMgrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Audio/SoundManager.prefab");
            var settingsMgrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Managers/CombatSettingsManager.prefab");
            var saveMgrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Managers/CombatSaveManager.prefab");
            var circleChargePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Focus/CircleCharge.prefab");
            var weakPointPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Focus/WeakPoint.prefab");
            var crossSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Focus/CrossSprite.png");
            var crystalSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Tiles/VictoryCrystal.png");

            // Корневые группы
            var rootShowcase = new GameObject("--- SHOWCASE ZONE (TILEMAP) ---");
            var rootArena = new GameObject("--- BATTLE ARENA (PARALLAX) ---");
            var rootLights = new GameObject("--- LIGHTS & CAMERA ---");
            var rootManagers = new GameObject("--- MANAGERS & SYSTEMS ---");
            var rootEntities = new GameObject("--- CHARACTERS & ENEMIES ---");

            // 3. EventSystem
            var eventSystemObj = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            eventSystemObj.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            eventSystemObj.AddComponent<StandaloneInputModule>();
#endif
            eventSystemObj.transform.SetParent(rootManagers.transform);

            // 4. Глобальный свет и камера
            var lightObj = new GameObject("Global Light 2D", typeof(Light2D));
            lightObj.transform.SetParent(rootLights.transform);
            var light2D = lightObj.GetComponent<Light2D>();
            light2D.lightType = Light2D.LightType.Global;
            light2D.color = new Color(0.80f, 0.88f, 1.0f, 1f);
            light2D.intensity = 0.72f;

            var camObj = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener),
                typeof(UniversalAdditionalCameraData), typeof(CameraFollow2D));
            camObj.transform.SetParent(rootLights.transform);
            camObj.tag = "MainCamera";
            var cam = camObj.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.8f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.07f, 0.11f, 1.0f);
            camObj.transform.position = new Vector3(2f, 2.5f, -10f);

            var camFollow = camObj.GetComponent<CameraFollow2D>();
            camFollow.DeadzoneSize = new Vector2(0.6f, 0.4f);
            camFollow.Offset = new Vector2(0f, 1.0f);
            camFollow.SmoothTimeX = 0.12f;
            camFollow.SmoothTimeY = 0.15f;
            camFollow.EnableZoom = true;
            camFollow.MinOrthoSize = 3.0f;

            // Цвета геометрии
            Color floorShowcaseCol = new Color(0.11f, 0.13f, 0.18f, 1f);
            Color floorArenaCol = new Color(0.10f, 0.11f, 0.15f, 1f);
            Color wallCol = new Color(0.08f, 0.10f, 0.14f, 1f);
            Color platShowcaseCol = new Color(0.20f, 0.27f, 0.38f, 1f);
            Color platArenaCol = new Color(0.24f, 0.22f, 0.28f, 1f);

            // =========================================================================
            // 5. ЛЕВАЯ ЗОНА: ПОКАЗ МЕХАНИК (X = -4..58) + TILEMAP ИЗ NEW_TILEST
            // =========================================================================
            BuildShowcaseTilemap(rootShowcase.transform, rootLights.transform);

            CreateBox("Floor_Showcase", new Vector3(27f, -0.5f, 0f), new Vector3(62f, 1f, 1f),
                floorShowcaseCol, squareSprite, rootShowcase.transform, false);
            CreateBox("Wall_Left", new Vector3(-4.5f, 6.5f, 0f), new Vector3(1f, 14f, 1f),
                wallCol, squareSprite, rootShowcase.transform, false);
            CreateBox("Ceiling_Main", new Vector3(73f, 13.5f, 0f), new Vector3(156f, 1f, 1f),
                wallCol, squareSprite, rootShowcase.transform, false);

            // Станция 1: Движение, прыжки, рывок и односторонние платформы (X = 0..14)
            CreateWorldLabel("Label_Station1",
                "1. ДВИЖЕНИЕ И ПРЫЖКИ\nA / D — бег   |   SPACE — прыжок\nSHIFT — рывок (уклонение)",
                new Vector3(7f, 6.5f, 0f), new Color(0.75f, 0.92f, 1f), rootShowcase.transform);
            CreatePlatform("Plat_Showcase_1A", new Vector3(8f, 2.4f, 0f), new Vector3(4.2f, 0.35f, 1f),
                platShowcaseCol, squareSprite, rootShowcase.transform);
            CreatePlatform("Plat_Showcase_1B", new Vector3(12.5f, 4.4f, 0f), new Vector3(4.2f, 0.35f, 1f),
                platShowcaseCol, squareSprite, rootShowcase.transform);

            // Станция 2: Бой, колесо фехтования, слабые точки и парирование (X = 16..30)
            CreateWorldLabel("Label_Station2",
                "2. БОЙ И ПАРИРОВАНИЕ\nЛКМ — удар (колесо фехтования)\nПКМ — парирование   |   Бей по слабым точкам",
                new Vector3(22.5f, 6.5f, 0f), new Color(1f, 0.86f, 0.55f), rootShowcase.transform);

            if (dummyPrefab != null)
            {
                InstantiatePrefabAt(dummyPrefab, "CombatDummy_Combat1", new Vector3(20.5f, 0.5f, 0f), rootEntities.transform, scene);
                InstantiatePrefabAt(dummyPrefab, "CombatDummy_Combat2", new Vector3(24.0f, 0.5f, 0f), rootEntities.transform, scene);
            }
            if (barrelPrefab != null)
            {
                InstantiatePrefabAt(barrelPrefab, "Barrel_Showcase_1", new Vector3(27.0f, 0.55f, 0f), rootShowcase.transform, scene);
                InstantiatePrefabAt(barrelPrefab, "Barrel_Showcase_2", new Vector3(28.3f, 0.55f, 0f), rootShowcase.transform, scene);
            }

            // Станция 3: Шкала жидкости, Удар фокуса (1 ячейка) и Бесплотность (2 ячейки) (X = 32..46)
            CreateWorldLabel("Label_Station3",
                "3. ЖИДКОСТЬ И СПОСОБНОСТИ\nКрутые действия заряжают ячейки (1 = Удар фокуса, 2 = Бесплотность)\nQ / E — способности   |   Эта зона восполняет заряд",
                new Vector3(38.5f, 6.5f, 0f), new Color(0.80f, 1.0f, 0.35f), rootShowcase.transform);

            var refillGo = new GameObject("Showcase_LiquidRefillZone", typeof(BoxCollider2D), typeof(ShowcaseLiquidRefillZone2D));
            refillGo.transform.position = new Vector3(38.5f, 2.0f, 0f);
            refillGo.transform.SetParent(rootShowcase.transform);
            var refillBox = refillGo.GetComponent<BoxCollider2D>();
            refillBox.isTrigger = true;
            refillBox.size = new Vector2(10f, 4f);

            // Подсветка зоны заряда на полу
            var padGo = new GameObject("Showcase_RefillPadVisual", typeof(SpriteRenderer));
            padGo.transform.position = new Vector3(38.5f, 0.06f, 0f);
            padGo.transform.localScale = new Vector3(10f, 0.12f, 1f);
            padGo.transform.SetParent(rootShowcase.transform);
            var padSr = padGo.GetComponent<SpriteRenderer>();
            padSr.sprite = squareSprite;
            padSr.color = new Color(0.79f, 1.0f, 0.0f, 0.55f);
            padSr.sortingOrder = -5;
            CreatePointLight("Light_RefillZone", new Vector3(38.5f, 2.2f, 0f), new Color(0.78f, 1f, 0.2f), 1.6f, 7f, rootLights.transform);

            if (dummyPrefab != null)
            {
                InstantiatePrefabAt(dummyPrefab, "CombatDummy_MagicTest", new Vector3(42.5f, 0.5f, 0f), rootEntities.transform, scene);
            }

            // Станция 4: Переход к арене боя (X = 48..58)
            CreateWorldLabel("Label_Station4",
                "4. АРЕНА БОЯ\nВпереди 3 сектора: враги выходят группами по 2-3",
                new Vector3(52.5f, 5.5f, 0f), new Color(1f, 0.45f, 0.45f), rootShowcase.transform);
            if (potionPrefab != null)
            {
                InstantiatePrefabAt(potionPrefab, "Potion_BeforeArena", new Vector3(52.5f, 0.5f, 0f), rootShowcase.transform, scene);
            }

            // =========================================================================
            // 6. ПРАВАЯ ЗОНА: АРЕНА БОЯ С ПАРАЛЛАКСОМ (X = 58..150) И 3 ОТСЕКАМИ
            // =========================================================================
            SetupArenaParallax(rootArena.transform);

            CreateBox("Floor_Arena", new Vector3(104f, -0.5f, 0f), new Vector3(92f, 1f, 1f),
                floorArenaCol, squareSprite, rootArena.transform, false);
            CreateBox("Wall_Right", new Vector3(150.5f, 6.5f, 0f), new Vector3(1f, 14f, 1f),
                wallCol, squareSprite, rootArena.transform, false);

            // Тёплый/драматичный свет на арене
            CreatePointLight("Light_Arena_S1", new Vector3(73f, 6.5f, 0f), new Color(1.0f, 0.55f, 0.35f), 2.2f, 15f, rootLights.transform);
            CreatePointLight("Light_Arena_S2", new Vector3(103f, 6.5f, 0f), new Color(0.95f, 0.45f, 0.55f), 2.2f, 15f, rootLights.transform);
            CreatePointLight("Light_Arena_S3", new Vector3(132f, 6.5f, 0f), new Color(0.65f, 0.55f, 1.0f), 2.4f, 15f, rootLights.transform);

            // Решётчатые двери между отсеками
            var door1Entrance = CreatePortcullisDoor(doorPrefab, "Door_Sector1_Entrance", new Vector3(58f, 0f, 0f), false, rootArena.transform, scene);
            var door1Exit = CreatePortcullisDoor(doorPrefab, "Door_Sector1_Exit", new Vector3(88f, 0f, 0f), true, rootArena.transform, scene);
            var door2Exit = CreatePortcullisDoor(doorPrefab, "Door_Sector2_Exit", new Vector3(118f, 0f, 0f), true, rootArena.transform, scene);
            var door3Exit = CreatePortcullisDoor(doorPrefab, "Door_Sector3_Exit", new Vector3(144f, 0f, 0f), true, rootArena.transform, scene);

            // --- СЕКТОР 1 (X = 60..88): 2 мечника + 1 лучник ---
            CreatePlatform("Plat_S1_Archer", new Vector3(83f, 2.5f, 0f), new Vector3(5f, 0.35f, 1f),
                platArenaCol, squareSprite, rootArena.transform);
            if (barrelPrefab != null)
            {
                InstantiatePrefabAt(barrelPrefab, "Barrel_S1", new Vector3(68f, 0.55f, 0f), rootArena.transform, scene);
            }

            var s1Enemies = new List<EnemyAIController2D>();
            SpawnFighter(fighterPrefab, "S1_Fighter_1", new Vector3(72f, 0.5f, 0f), rootEntities.transform, scene, s1Enemies);
            SpawnFighter(fighterPrefab, "S1_Fighter_2", new Vector3(77f, 0.5f, 0f), rootEntities.transform, scene, s1Enemies);
            SpawnArcher(archerPrefab, "S1_Archer_1", new Vector3(83f, 3.2f, 0f), rootEntities.transform, scene, s1Enemies);

            CreateSectorController("Sector_1_Trigger", "Сектор 1: Авангард",
                new Vector3(63f, 3f, 0f), new Vector2(6f, 6f),
                door1Entrance, door1Exit, s1Enemies, null, Vector3.zero, rootArena.transform);

            // --- СЕКТОР 2 (X = 88..118): 2 мечника + 1 лучник ---
            CreatePlatform("Plat_S2_Mid", new Vector3(102f, 2.5f, 0f), new Vector3(4.2f, 0.35f, 1f),
                platArenaCol, squareSprite, rootArena.transform);
            CreatePlatform("Plat_S2_Archer", new Vector3(112f, 3.0f, 0f), new Vector3(5f, 0.35f, 1f),
                platArenaCol, squareSprite, rootArena.transform);

            var s2Enemies = new List<EnemyAIController2D>();
            SpawnFighter(fighterPrefab, "S2_Fighter_1", new Vector3(100f, 0.5f, 0f), rootEntities.transform, scene, s2Enemies);
            SpawnFighter(fighterPrefab, "S2_Fighter_2", new Vector3(105.5f, 0.5f, 0f), rootEntities.transform, scene, s2Enemies);
            SpawnArcher(archerPrefab, "S2_Archer_1", new Vector3(112f, 3.7f, 0f), rootEntities.transform, scene, s2Enemies);

            CreateSectorController("Sector_2_Trigger", "Сектор 2: Засада",
                new Vector3(92f, 3f, 0f), new Vector2(6f, 6f),
                door1Exit, door2Exit, s2Enemies, potionPrefab, new Vector3(115f, 0.6f, 0f), rootArena.transform);

            // --- СЕКТОР 3 (X = 118..144): 1 мечник + 1 лучник ---
            CreatePlatform("Plat_S3_Archer", new Vector3(139f, 2.5f, 0f), new Vector3(5f, 0.35f, 1f),
                platArenaCol, squareSprite, rootArena.transform);
            if (barrelPrefab != null)
            {
                InstantiatePrefabAt(barrelPrefab, "Barrel_S3", new Vector3(127f, 0.55f, 0f), rootArena.transform, scene);
            }

            var s3Enemies = new List<EnemyAIController2D>();
            SpawnFighter(fighterPrefab, "S3_Fighter_1", new Vector3(130f, 0.5f, 0f), rootEntities.transform, scene, s3Enemies);
            SpawnArcher(archerPrefab, "S3_Archer_1", new Vector3(139f, 3.2f, 0f), rootEntities.transform, scene, s3Enemies);

            CreateSectorController("Sector_3_Trigger", "Сектор 3: Последний рубеж",
                new Vector3(122f, 3f, 0f), new Vector2(6f, 6f),
                door2Exit, door3Exit, s3Enemies, null, Vector3.zero, rootArena.transform);

            // --- КРИСТАЛЛ ПОБЕДЫ (X = 147) ---
            CreateVictoryCrystal(crystalSprite, new Vector3(147f, 1.5f, 0f), rootArena.transform, rootLights.transform);

            // =========================================================================
            // 7. ИГРОК, ИНТЕРФЕЙС, МЕНЕДЖЕРЫ И NAVMESH
            // =========================================================================
            GameObject playerObj = null;
            if (playerPrefab != null)
            {
                playerObj = InstantiatePrefabAt(playerPrefab, "Player", new Vector3(2f, 0.5f, 0f), rootEntities.transform, scene);
                camFollow.Target = playerObj.transform;
            }

            GameObject canvasObj = null;
            if (canvasPrefab != null)
            {
                canvasObj = (GameObject)PrefabUtility.InstantiatePrefab(canvasPrefab, scene);
                canvasObj.name = "CombatCanvas";
                canvasObj.transform.SetParent(rootManagers.transform);
                if (canvasObj.transform.Find("PlayerHealthBar") == null)
                {
                    var hbGo = new GameObject("PlayerHealthBar", typeof(RectTransform), typeof(Combat.UI.PlayerHealthBarUI));
                    hbGo.transform.SetParent(canvasObj.transform, false);
                }
            }

            if (settingsMgrPrefab != null)
            {
                var sm = (GameObject)PrefabUtility.InstantiatePrefab(settingsMgrPrefab, scene);
                sm.name = "[CombatSettingsManager]";
                sm.transform.SetParent(rootManagers.transform);
            }

            if (saveMgrPrefab != null)
            {
                var svm = (GameObject)PrefabUtility.InstantiatePrefab(saveMgrPrefab, scene);
                svm.name = "[CombatSaveManager]";
                svm.transform.SetParent(rootManagers.transform);
            }

            if (soundMgrPrefab != null)
            {
                var snd = (GameObject)PrefabUtility.InstantiatePrefab(soundMgrPrefab, scene);
                snd.name = "[SoundManager]";
                snd.transform.SetParent(rootManagers.transform);
            }

            // FocusManager + WeakPointSpawner
            var focusObj = new GameObject("FocusManager", typeof(FocusManager), typeof(WeakPointSpawner));
            focusObj.transform.SetParent(rootManagers.transform);
            var focusMgr = focusObj.GetComponent<FocusManager>();
            var wps = focusObj.GetComponent<WeakPointSpawner>();

            var fmSer = new SerializedObject(focusMgr);
            fmSer.FindProperty("circleChargePrefab").objectReferenceValue = circleChargePrefab;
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
            wpsSer.FindProperty("weakPointPrefab").objectReferenceValue = weakPointPrefab;
            wpsSer.FindProperty("crossSprite").objectReferenceValue = crossSprite;
            wpsSer.ApplyModifiedPropertiesWithoutUndo();

            // Навигация и ArenaDirector2D (БЕЗ CombatSectorLock2D — используются 3 ArenaEncounterSector2D)
            var navGraphObj = new GameObject("[SYSTEM] PlatformNavGraph2D", typeof(PlatformNavGraph2D));
            navGraphObj.transform.SetParent(rootManagers.transform);

            var navMeshObj = new GameObject("[SYSTEM] NavMesh2D_Manager",
                typeof(NavMesh2DManager), typeof(NavMeshSurface), typeof(CollectSources2d));
            navMeshObj.transform.SetParent(rootManagers.transform);
            var surface = navMeshObj.GetComponent<NavMeshSurface>();
            if (surface != null)
            {
                surface.BuildNavMesh();
            }

            var directorObj = new GameObject("[SYSTEM] ArenaDirector2D", typeof(ArenaDirector2D));
            directorObj.transform.SetParent(rootManagers.transform);

            // 8. Сохраняем сцену и регистрируем в Build Settings
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);

            Debug.Log($"<color=#00FFAA><b>[ShowcaseAndBattle]</b></color> Сцена <b>{ScenePath}</b> успешно создана!");
        }

        private static void BuildShowcaseTilemap(Transform parent, Transform lightsParent)
        {
            var gridGo = new GameObject("Grid_Showcase", typeof(Grid));
            gridGo.transform.SetParent(parent);
            var grid = gridGo.GetComponent<Grid>();
            grid.cellSize = new Vector3(1f, 1f, 0f);

            var tilemapGo = new GameObject("Tilemap_Showcase_Background", typeof(Tilemap), typeof(TilemapRenderer));
            tilemapGo.transform.SetParent(gridGo.transform);
            var tilemap = tilemapGo.GetComponent<Tilemap>();
            var renderer = tilemapGo.GetComponent<TilemapRenderer>();
            renderer.sortingOrder = -95;

            Tile LoadTile(string name) => AssetDatabase.LoadAssetAtPath<Tile>($"{TilesFolder}/{name}.asset");

            var baseTiles = new[]
            {
                LoadTile("blue_walltile"),
                LoadTile("blue_walltile2"),
                LoadTile("blue_walltile3"),
                LoadTile("blue_walltile4")
            };
            var cracks = LoadTile("blue_walltile_cracks");
            var moss1 = LoadTile("blue_walltile_moss");
            var moss2 = LoadTile("blue_walltile_moss2");
            var blood1 = LoadTile("blue_walltile_blood");
            var blood2 = LoadTile("blue_walltile_blood2");
            var chains1 = LoadTile("blue_walltile_chains");
            var chains2 = LoadTile("blue_walltile_chains2");
            var torch = LoadTile("blue_walltile_torch");
            var window = LoadTile("blue_walltile_window");

            for (int x = -4; x < 58; x++)
            {
                for (int y = 0; y < 13; y++)
                {
                    int hash = Mathf.Abs(x * 73856093 ^ y * 19349663);
                    Tile chosen = baseTiles[hash % baseTiles.Length];

                    // Окна вдоль верхнего яруса каждые 10 тайлов
                    if (y == 8 && (x + 2) % 10 == 0 && window != null)
                    {
                        chosen = window;
                    }
                    // Факелы на высоте y == 4 каждые 8 тайлов + точечный свет
                    else if (y == 4 && (x + 4) % 8 == 0 && torch != null)
                    {
                        chosen = torch;
                        CreatePointLight($"Light_Torch_{x}", new Vector3(x + 0.5f, y + 0.5f, 0f),
                            new Color(1.0f, 0.72f, 0.30f), 1.6f, 6.5f, lightsParent);
                    }
                    // Цепи под потолком
                    else if (y == 10 && hash % 7 == 0 && chains1 != null)
                    {
                        chosen = (hash % 2 == 0 || chains2 == null) ? chains1 : chains2;
                    }
                    // Мох у основания стены
                    else if (y <= 1 && hash % 5 == 0 && moss1 != null)
                    {
                        chosen = (hash % 2 == 0 || moss2 == null) ? moss1 : moss2;
                    }
                    // Кровь ближе к боевой станции и выходу
                    else if (x >= 18 && y <= 3 && hash % 11 == 0 && blood1 != null)
                    {
                        chosen = (hash % 2 == 0 || blood2 == null) ? blood1 : blood2;
                    }
                    // Трещины
                    else if (hash % 9 == 0 && cracks != null)
                    {
                        chosen = cracks;
                    }

                    if (chosen != null)
                    {
                        tilemap.SetTile(new Vector3Int(x, y, 0), chosen);
                    }
                }
            }
        }

        private static void SetupArenaParallax(Transform parent)
        {
            var parallaxGo = new GameObject("Arena_Parallax", typeof(ArenaParallaxController2D));
            parallaxGo.transform.position = new Vector3(0f, 6.5f, 0f);
            parallaxGo.transform.SetParent(parent);

            var parallax = parallaxGo.GetComponent<ArenaParallaxController2D>();
            var s1 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Background/arena1.png");
            var s2 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Background/arena2.png");
            var s4 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Background/arena4.png");

            // Единый пресет: дальний слой следует за камерой сильнее ближнего,
            // Y-факторы ненулевые, слои непрозрачны, низ клипается по полу (Y = -1).
            ArenaParallaxPreset.ApplyTo(parallax, s1, s2, s4, shortNames: true, clipBottom: true);
        }

        private static SectorBarrierDoor2D CreatePortcullisDoor(GameObject prefab, string name, Vector3 pos, bool startClosed,
            Transform parent, UnityEngine.SceneManagement.Scene scene)
        {
            if (prefab == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.position = pos;
            go.transform.SetParent(parent);
            var door = go.GetComponent<SectorBarrierDoor2D>();
            if (door != null)
            {
                door.SetClosed(startClosed);
            }
            return door;
        }

        private static void SpawnFighter(GameObject prefab, string name, Vector3 pos, Transform parent,
            UnityEngine.SceneManagement.Scene scene, List<EnemyAIController2D> list)
        {
            if (prefab == null) return;
            var go = InstantiatePrefabAt(prefab, name, pos, parent, scene);
            var ai = go.GetComponent<EnemyAIController2D>();
            if (ai != null)
            {
                DisableRespawn(ai);
                SetStamina(ai, 220f);
                list.Add(ai);
            }
        }

        private static void SetStamina(Component enemyComp, float value)
        {
            var so = new SerializedObject(enemyComp);
            so.FindProperty("maxStamina").floatValue = value;
            so.FindProperty("currentStamina").floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SpawnArcher(GameObject prefab, string name, Vector3 pos, Transform parent,
            UnityEngine.SceneManagement.Scene scene, List<EnemyAIController2D> list)
        {
            if (prefab == null) return;
            var go = InstantiatePrefabAt(prefab, name, pos, parent, scene);
            var ai = go.GetComponent<EnemyAIController2D>();
            if (ai != null)
            {
                DisableRespawn(ai);
                list.Add(ai);
            }
        }

        private static void DisableRespawn(Component enemyComp)
        {
            var so = new SerializedObject(enemyComp);
            var prop = so.FindProperty("respawnOnDeath");
            if (prop != null)
            {
                prop.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void CreateSectorController(string name, string title, Vector3 triggerPos, Vector2 triggerSize,
            SectorBarrierDoor2D entranceDoor, SectorBarrierDoor2D exitDoor, List<EnemyAIController2D> enemies,
            GameObject pickupPrefab, Vector3 pickupPos, Transform parent)
        {
            var go = new GameObject(name, typeof(BoxCollider2D), typeof(ArenaEncounterSector2D));
            go.transform.position = triggerPos;
            go.transform.SetParent(parent);

            var box = go.GetComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = triggerSize;

            Transform pickupSpawn = null;
            if (pickupPrefab != null)
            {
                var spawnGo = new GameObject($"{name}_PickupSpawn");
                spawnGo.transform.position = pickupPos;
                spawnGo.transform.SetParent(go.transform);
                pickupSpawn = spawnGo.transform;
            }

            var sector = go.GetComponent<ArenaEncounterSector2D>();
            sector.Configure(title, entranceDoor, exitDoor, enemies, pickupPrefab, pickupSpawn);
        }

        private static void CreateVictoryCrystal(Sprite crystalSprite, Vector3 pos, Transform parent, Transform lightsParent)
        {
            var go = new GameObject("VictoryCrystal", typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(VictoryCrystal));
            go.transform.position = pos;
            go.transform.SetParent(parent);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = crystalSprite;
            sr.sortingOrder = 5;

            var col = go.GetComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(1.4f, 2.0f);

            CreatePointLight("Light_VictoryCrystal", pos, new Color(0.3f, 0.9f, 1.0f), 2.5f, 8f, lightsParent);
        }

        private static GameObject InstantiatePrefabAt(GameObject prefab, string name, Vector3 pos, Transform parent,
            UnityEngine.SceneManagement.Scene scene)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.position = pos;
            go.transform.SetParent(parent);
            return go;
        }

        private static void CreateBox(string name, Vector3 pos, Vector3 size, Color col, Sprite sprite, Transform parent, bool isTrigger)
        {
            var go = new GameObject(name, typeof(SpriteRenderer), typeof(BoxCollider2D));
            go.transform.position = pos;
            go.transform.localScale = size;
            go.transform.SetParent(parent);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = col;
            sr.drawMode = SpriteDrawMode.Simple;

            var box = go.GetComponent<BoxCollider2D>();
            box.size = Vector2.one;
            box.offset = Vector2.zero;
            box.isTrigger = isTrigger;
        }

        private static void CreatePlatform(string name, Vector3 pos, Vector3 size, Color col, Sprite sprite, Transform parent)
        {
            var go = new GameObject(name, typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(PlatformEffector2D));
            go.transform.position = pos;
            go.transform.localScale = size;
            go.transform.SetParent(parent);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = col;

            var box = go.GetComponent<BoxCollider2D>();
            box.size = Vector2.one;
            box.offset = Vector2.zero;
            box.usedByEffector = true;

            var effector = go.GetComponent<PlatformEffector2D>();
            effector.useOneWay = true;
            effector.surfaceArc = 170f;
        }

        private static void CreatePointLight(string name, Vector3 pos, Color color, float intensity, float radius, Transform parent)
        {
            var lightGo = new GameObject(name, typeof(Light2D));
            lightGo.transform.position = pos;
            lightGo.transform.SetParent(parent);

            var l2d = lightGo.GetComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = color;
            l2d.intensity = intensity;
            l2d.pointLightOuterRadius = radius;
            l2d.pointLightInnerRadius = radius * 0.25f;
        }

        private static void CreateWorldLabel(string name, string text, Vector3 pos, Color color, Transform parent)
        {
            var go = new GameObject(name, typeof(TextMesh));
            go.transform.position = pos;
            go.transform.SetParent(parent);

            var tm = go.GetComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 28;
            tm.characterSize = 0.08f;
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
            for (int i = 0; i < currentScenes.Length; i++)
            {
                newScenes[i] = currentScenes[i];
            }
            newScenes[newScenes.Length - 1] = new EditorBuildSettingsScene(path, true);
            EditorBuildSettings.scenes = newScenes;
        }
    }
}
