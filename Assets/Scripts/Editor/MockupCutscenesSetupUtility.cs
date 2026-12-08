#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Combat;
using Combat.Cutscene;
using Combat.Dialogue;
using Combat.Props;

namespace TestFight.Editor
{
    /// <summary>
    /// Устанавливает обе сюжетные кат-сцены и их актёров в активной сцене (MockupLevelComparison.unity):
    /// 1) x=43.6, y=-39.9 (маркер Triangle): Скелет жалуется на бочки -> JoJo сближение ->
    ///    бой вне кат-сцены -> сдача Скелета и переход под «Меч в потолке».
    /// 2) x=87.86, y=-44.76 (маркер Triangle (1)): Драматург взрывает врагов (остаются остатки) ->
    ///    Роберт улетает -> Иво заходит -> диалог с Драматургом -> его исчезновение -> переворот комнаты на 180°.
    /// </summary>
    public static class MockupCutscenesSetupUtility
    {
        private const string CutscenesRootName = "--- MOCKUP CUTSCENES ---";

        [MenuItem("Tools/Cutscene/Setup Mockup Cutscenes (Scene 1 & 2)", priority = 31)]
        public static void SetupCutscenesInActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();

            GameObject oldRoot = GameObject.Find(CutscenesRootName);
            if (oldRoot != null)
            {
                Undo.DestroyObjectImmediate(oldRoot);
            }

            var root = new GameObject(CutscenesRootName);
            Undo.RegisterCreatedObjectUndo(root, "Create Mockup Cutscenes");

            var fighterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_Fighter.prefab");
            var archerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Enemy_Archer.prefab");
            var explosionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Magic/FireExplosion.prefab");
            var robertSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/EasterEggs/Robert.png");
            var bones1Sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/LevelTiles/Decor/bones1.png");
            var bones2Sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/LevelTiles/Decor/bones2.png");
            var crystalSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Tiles/VictoryCrystal.png");
            var squareSprite = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png");
            if (squareSprite == null) squareSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

            var crystalPrefab = EnsureTeleportCrystalPrefab(crystalSprite != null ? crystalSprite : squareSprite);

            DisableMarkerIfFound("Triangle");
            DisableMarkerIfFound("Triangle (1)");

            CutsceneTrigger2D firstTrigger = SetupScene1(
                root.transform, scene, fighterPrefab, squareSprite,
                out GameObject scene1SkeletonGo, out GameObject scene1CeilingSwordGo);
            SetupScene2(
                root.transform, scene, fighterPrefab, archerPrefab, explosionPrefab,
                robertSprite, bones1Sprite, bones2Sprite, squareSprite,
                crystalPrefab, scene1SkeletonGo, scene1CeilingSwordGo);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (firstTrigger != null)
            {
                Selection.activeGameObject = firstTrigger.gameObject;
                CutsceneEditorWindow.OpenWindow();
            }

            Debug.Log("<color=#00FFAA><b>[MockupCutscenes]</b></color> Обе кат-сцены установлены и сохранены! Редактируйте реплики через Tools/Cutscene/Cutscene Editor.");
        }

        private static CutsceneTrigger2D SetupScene1(
            Transform parent,
            Scene scene,
            GameObject fighterPrefab,
            Sprite squareSprite,
            out GameObject skeletonGo,
            out GameObject ceilingSwordGo)
        {
            var s1Root = new GameObject("Scene1_SkeletonDuel");
            s1Root.transform.SetParent(parent, false);

            // Меч в потолке (X=55, Y=-36)
            ceilingSwordGo = CreateCeilingSword(s1Root.transform, new Vector3(55.0f, -36.0f, 0f), squareSprite);

            // Скелет-дуэлянт (пол на Y=-40, низ коллайдера -1.43 от центра, поэтому спавн на -38.4)
            if (fighterPrefab != null)
            {
                skeletonGo = (GameObject)PrefabUtility.InstantiatePrefab(fighterPrefab, scene);
                skeletonGo.name = "Skeleton_Duelist";
                skeletonGo.transform.position = new Vector3(56.0f, -38.4f, 0f);
                skeletonGo.transform.SetParent(s1Root.transform, false);
            }
            else
            {
                skeletonGo = new GameObject("Skeleton_Duelist", typeof(SpriteRenderer));
                skeletonGo.transform.position = new Vector3(56.0f, -38.4f, 0f);
                skeletonGo.transform.SetParent(s1Root.transform, false);
            }

            var skeletonAi = skeletonGo.GetComponent<EnemyAIController2D>();
            if (skeletonAi != null)
            {
                var so = new SerializedObject(skeletonAi);
                var canDieProp = so.FindProperty("canDie");
                if (canDieProp != null) canDieProp.boolValue = false;
                var respawnProp = so.FindProperty("respawnOnDeath");
                if (respawnProp != null) respawnProp.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var duel = skeletonGo.AddComponent<CutsceneSparringDuel2D>();

            // Триггер 1A: Intro + JoJo сближение (около Triangle: X=43.59, Y=-39.9)
            var trig1AGo = new GameObject("Cutscene_1A_SkeletonIntro", typeof(BoxCollider2D), typeof(CutsceneTrigger2D));
            trig1AGo.transform.position = new Vector3(43.6f, -39.0f, 0f);
            trig1AGo.transform.SetParent(s1Root.transform, false);
            var col1A = trig1AGo.GetComponent<BoxCollider2D>();
            col1A.isTrigger = true;
            col1A.size = new Vector2(3.0f, 4.0f);

            Transform camHall1 = CreatePoint(trig1AGo.transform, "CamPoint_Hall1", new Vector3(50.5f, -36.5f, 0f));
            Transform camJoJo = CreatePoint(trig1AGo.transform, "CamPoint_JoJo", new Vector3(50.0f, -38.0f, 0f));
            Transform wpIvoJoJo = CreatePoint(trig1AGo.transform, "Waypoint_Ivo_JoJo", new Vector3(48.2f, -38.5f, 0f));
            Transform wpSkelJoJo = CreatePoint(trig1AGo.transform, "Waypoint_Skeleton_JoJo", new Vector3(51.8f, -38.5f, 0f));

            var trig1A = trig1AGo.GetComponent<CutsceneTrigger2D>();
            trig1A.cutsceneName = "Сцена 1А: Скелет и JoJo выход";
            trig1A.playOnce = true;
            trig1A.lockPlayerControl = true;
            trig1A.showLetterboxBars = true;

            trig1A.steps = new List<CutsceneStep>
            {
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraMove,
                    stepLabel = "Камера на зал со Скелетом",
                    cameraTargetPoint = camHall1,
                    changeOrthoSize = true,
                    targetOrthoSize = 5.8f,
                    duration = 0.8f
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Dialogue,
                    stepLabel = "Диалог о бочках",
                    dialogueLines = new List<DialogueLine>
                    {
                        new DialogueLine("Скелет", "Ты сломал наши бочки! Ну ты и злодей...", new Color(0.85f, 0.9f, 1f)),
                        new DialogueLine("Иво", "А ты вообще кто?", new Color(1f, 0.88f, 0.35f)),
                        new DialogueLine("Скелет", "Хватит слов. Иди сюда!", new Color(0.85f, 0.9f, 1f))
                    }
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.JoJoOverlay,
                    stepLabel = "Включить JoJo Го-Го-Го",
                    showJoJoOverlay = true,
                    joJoText = "ゴ  ゴ  ゴ  ゴ"
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraMove,
                    stepLabel = "Приближение камеры (JoJo)",
                    cameraTargetPoint = camJoJo,
                    changeOrthoSize = true,
                    targetOrthoSize = 4.6f,
                    duration = 1.2f,
                    waitForCompletion = false
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.MoveActor,
                    stepLabel = "Иво идёт навстречу",
                    usePlayerAsActor = true,
                    moveTargetPoint = wpIvoJoJo,
                    moveSpeed = 2.2f,
                    waitForCompletion = false
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.MoveActor,
                    stepLabel = "Скелет идёт навстречу",
                    actor = skeletonGo.transform,
                    moveTargetPoint = wpSkelJoJo,
                    moveSpeed = 2.2f,
                    waitForCompletion = true
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.JoJoOverlay,
                    stepLabel = "Убрать JoJo эффект",
                    showJoJoOverlay = false
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraReturnToPlayer,
                    stepLabel = "Возврат камеры — начало боя",
                    duration = 0.6f
                }
            };

            // Триггер 1B: Сдача после боя (запускается из CutsceneSparringDuel2D)
            var trig1BGo = new GameObject("Cutscene_1B_SkeletonSurrender", typeof(BoxCollider2D), typeof(CutsceneTrigger2D));
            trig1BGo.transform.position = new Vector3(53.5f, -38.5f, 0f);
            trig1BGo.transform.SetParent(s1Root.transform, false);
            var col1B = trig1BGo.GetComponent<BoxCollider2D>();
            col1B.isTrigger = true;
            col1B.enabled = false; // Запускается только программно после победы в спарринге

            Transform camSword = CreatePoint(trig1BGo.transform, "CamPoint_UnderSword", new Vector3(54.2f, -36.0f, 0f));
            Transform wpUnderSword = CreatePoint(trig1BGo.transform, "Waypoint_UnderSword", new Vector3(55.0f, -38.5f, 0f));

            var trig1B = trig1BGo.GetComponent<CutsceneTrigger2D>();
            trig1B.cutsceneName = "Сцена 1Б: Скелет сдаётся под мечом";
            trig1B.playOnce = true;
            trig1B.lockPlayerControl = true;
            trig1B.showLetterboxBars = true;

            trig1B.steps = new List<CutsceneStep>
            {
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraMove,
                    stepLabel = "Камера на Скелета и меч в потолке",
                    cameraTargetPoint = camSword,
                    changeOrthoSize = true,
                    targetOrthoSize = 5.6f,
                    duration = 0.7f
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Dialogue,
                    stepLabel = "Сдача Скелета",
                    dialogueLines = new List<DialogueLine>
                    {
                        new DialogueLine("Скелет", "Ладно, ладно, ты победил! Больше не лезу...", new Color(0.85f, 0.9f, 1f)),
                        new DialogueLine("Скелет", "Постою вот тут, в сторонке...", new Color(0.85f, 0.9f, 1f))
                    }
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.MoveActor,
                    stepLabel = "Скелет встаёт прямо под меч",
                    actor = skeletonGo.transform,
                    moveTargetPoint = wpUnderSword,
                    moveSpeed = 3.2f,
                    waitForCompletion = true
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraShake,
                    stepLabel = "Лёгкая дрожь меча",
                    shakeIntensity = 0.12f,
                    duration = 0.25f
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Wait,
                    stepLabel = "Пауза для комического эффекта",
                    duration = 0.45f
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraReturnToPlayer,
                    stepLabel = "Вернуть камеру к Иво",
                    duration = 0.7f
                }
            };

            // Связываем дуэль: привязка ссылок и persistent UnityEvent после 1А
            var duelSo = new SerializedObject(duel);
            duelSo.FindProperty("skeletonEnemy").objectReferenceValue = skeletonAi;
            duelSo.FindProperty("outroCutscene").objectReferenceValue = trig1B;
            duelSo.ApplyModifiedPropertiesWithoutUndo();

            if (trig1A.onCutsceneFinished == null)
            {
                trig1A.onCutsceneFinished = new UnityEngine.Events.UnityEvent();
            }
            UnityEventTools.AddPersistentListener(trig1A.onCutsceneFinished, duel.BeginDuel);
            EditorUtility.SetDirty(trig1A);
            return trig1A;
        }

        private static void SetupScene2(
            Transform parent,
            Scene scene,
            GameObject fighterPrefab,
            GameObject archerPrefab,
            GameObject explosionPrefab,
            Sprite robertSprite,
            Sprite bones1Sprite,
            Sprite bones2Sprite,
            Sprite squareSprite,
            GameObject crystalPrefab,
            GameObject scene1SkeletonGo,
            GameObject scene1CeilingSwordGo)
        {
            var s2Root = new GameObject("Scene2_DramaturgAndFlip");
            s2Root.transform.SetParent(parent, false);

            // Враги в зале (до взрыва стоят на месте, выше пола чтобы не проваливались)
            GameObject archerGo = SpawnFrozenEnemy(archerPrefab, "Hall2_Archer", new Vector3(90.5f, -37.4f, 0f), s2Root.transform, scene);
            GameObject fighter1Go = SpawnFrozenEnemy(fighterPrefab, "Hall2_Fighter_1", new Vector3(93.5f, -43.4f, 0f), s2Root.transform, scene);
            GameObject fighter2Go = SpawnFrozenEnemy(fighterPrefab, "Hall2_Fighter_2", new Vector3(96.0f, -43.4f, 0f), s2Root.transform, scene);

            // Остатки врагов (включаются в момент взрыва)
            var remainsGo = new GameObject("Hall2_EnemyRemains");
            remainsGo.transform.SetParent(s2Root.transform, false);
            CreateRemainsSprite(remainsGo.transform, "Remains_Archer", bones1Sprite, new Vector3(90.5f, -38.7f, 0f));
            CreateRemainsSprite(remainsGo.transform, "Remains_Fighter1", bones2Sprite, new Vector3(93.5f, -44.6f, 0f));
            CreateRemainsSprite(remainsGo.transform, "Remains_Fighter2", bones1Sprite, new Vector3(96.0f, -44.6f, 0f));
            remainsGo.SetActive(false);

            // Роберт из папки EasterEggs
            var robertGo = new GameObject("Hall2_Robert", typeof(SpriteRenderer));
            robertGo.transform.SetParent(s2Root.transform, false);
            robertGo.transform.position = new Vector3(100.2f, -43.6f, 0f);
            robertGo.transform.localScale = new Vector3(-1.8f, 1.8f, 1f);
            var robSr = robertGo.GetComponent<SpriteRenderer>();
            robSr.sprite = robertSprite;
            robSr.sortingOrder = 5;

            // Драматург — временная заглушка (фиолетово-чёрное пятно для второго разработчика)
            var dramaturgGo = new GameObject("Hall2_Dramaturg_Placeholder", typeof(SpriteRenderer));
            dramaturgGo.transform.SetParent(s2Root.transform, false);
            dramaturgGo.transform.position = new Vector3(96.5f, -39.5f, 0f);
            dramaturgGo.transform.localScale = new Vector3(1.5f, 1.5f, 1f);
            var dramSr = dramaturgGo.GetComponent<SpriteRenderer>();
            dramSr.sprite = squareSprite;
            dramSr.color = new Color(0.28f, 0.05f, 0.42f, 0.95f);
            dramSr.sortingOrder = 6;
            CreatePointLight(dramaturgGo.transform, "Light_Dramaturg", Vector3.zero, new Color(0.65f, 0.2f, 1f), 1.8f, 6f);

            // --- ОБЪЕКТЫ ПОСЛЕ ПЕРЕВОРОТА КОМНАТЫ ---
            // 1. Лужа Вовы + упавший меч в зале 1 (берёт позицию из меча в потолке и падает на перевёрнутый пол)
            var vovaSwordPickupGo = CreateVovaSwordPickup(s2Root.transform, new Vector3(55.0f, -36.0f, 0f), squareSprite, bones2Sprite,
                scene1CeilingSwordGo != null ? scene1CeilingSwordGo.transform : null);
            var swordPickupComp = vovaSwordPickupGo.GetComponent<CutsceneSwordPickup2D>();
            vovaSwordPickupGo.SetActive(false);

            // 2. Барьер, не пускающий дальше, пока не подобран меч
            var swordGateGo = CreateSwordProgressGate(s2Root.transform, new Vector3(48.0f, -35.5f, 0f), squareSprite, swordPickupComp);
            swordGateGo.SetActive(false);

            if (swordPickupComp != null)
            {
                var pickupSo = new SerializedObject(swordPickupComp);
                var arrProp = pickupSo.FindProperty("objectsToDisableOnPickup");
                if (arrProp != null)
                {
                    arrProp.arraySize = 1;
                    arrProp.GetArrayElementAtIndex(0).objectReferenceValue = swordGateGo;
                }
                pickupSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 3. Два кристалла телепортации в начале локации (появляются после переворота)
            GameObject crystalAGo = InstantiateCrystal(crystalPrefab, "TeleportCrystal_Start_A", new Vector3(10.0f, -33.3f, 0f), s2Root.transform, scene);
            GameObject crystalBGo = InstantiateCrystal(crystalPrefab, "TeleportCrystal_Start_B", new Vector3(20.0f, -33.3f, 0f), s2Root.transform, scene);
            var crystalA = crystalAGo.GetComponent<TeleportCrystal2D>();
            var crystalB = crystalBGo.GetComponent<TeleportCrystal2D>();
            LinkCrystalsSerialized(crystalA, crystalB);
            crystalAGo.SetActive(false);
            crystalBGo.SetActive(false);

            // Триггер 2 (около Triangle (1): X=87.86, Y=-44.76)
            var trig2Go = new GameObject("Cutscene_2_DramaturgAndFlip", typeof(BoxCollider2D), typeof(CutsceneTrigger2D));
            trig2Go.transform.position = new Vector3(87.86f, -43.5f, 0f);
            trig2Go.transform.SetParent(s2Root.transform, false);
            var col2 = trig2Go.GetComponent<BoxCollider2D>();
            col2.isTrigger = true;
            col2.size = new Vector2(2.8f, 4.0f);

            Transform camHall2 = CreatePoint(trig2Go.transform, "CamPoint_Hall2", new Vector3(95.0f, -41.0f, 0f));
            Transform explodePt = CreatePoint(trig2Go.transform, "ExplosionPoint", new Vector3(96.5f, -41.5f, 0f));
            Transform wpRobertExit = CreatePoint(trig2Go.transform, "Waypoint_RobertFlyOut", new Vector3(107.0f, -33.0f, 0f));
            Transform wpIvoEnter = CreatePoint(trig2Go.transform, "Waypoint_IvoEnterHall", new Vector3(91.5f, -43.5f, 0f));

            var trig2 = trig2Go.GetComponent<CutsceneTrigger2D>();
            trig2.cutsceneName = "Сцена 2: Драматург, взрыв и переворот комнаты";
            trig2.playOnce = true;
            trig2.lockPlayerControl = true;
            trig2.showLetterboxBars = true;

            trig2.steps = new List<CutsceneStep>
            {
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraMove,
                    stepLabel = "Показать зал, врагов и Драматурга",
                    cameraTargetPoint = camHall2,
                    changeOrthoSize = true,
                    targetOrthoSize = 6.2f,
                    duration = 1.0f
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Dialogue,
                    stepLabel = "Речь Драматурга перед взрывом",
                    dialogueLines = new List<DialogueLine>
                    {
                        new DialogueLine("Драматург", "Вы все ужасны... плохие актёры в скверной пьесе.", new Color(0.75f, 0.35f, 1f)),
                        new DialogueLine("Драматург", "Сцена требует зачистки!", new Color(0.75f, 0.35f, 1f))
                    }
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.SpawnPrefab,
                    stepLabel = "Взрыв от Драматурга",
                    prefabToSpawn = explosionPrefab,
                    spawnPoint = explodePt,
                    spawnDestroyAfter = 3f,
                    waitForCompletion = false
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraShake,
                    stepLabel = "Тряска от взрыва",
                    shakeIntensity = 0.65f,
                    duration = 0.55f,
                    waitForCompletion = false
                },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Убрать лучника", targetObject = archerGo, setActive = false, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Убрать мечника 1", targetObject = fighter1Go, setActive = false, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Убрать мечника 2", targetObject = fighter2Go, setActive = false, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Показать остатки врагов", targetObject = remainsGo, setActive = true, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.Wait, stepLabel = "Пауза после взрыва", duration = 0.8f },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Dialogue,
                    stepLabel = "Реакция Роберта",
                    dialogueLines = new List<DialogueLine>
                    {
                        new DialogueLine("Роберт", "О нет, с этим безумцем мне не по пути — я улетаю!", new Color(0.4f, 0.95f, 0.5f))
                    }
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.MoveActor,
                    stepLabel = "Роберт улетает вверх",
                    actor = robertGo.transform,
                    moveTargetPoint = wpRobertExit,
                    moveSpeed = 9.0f,
                    autoFlipX = false,
                    waitForCompletion = true
                },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Скрыть Роберта", targetObject = robertGo, setActive = false, waitForCompletion = false },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.MoveActor,
                    stepLabel = "Иво заходит в зал",
                    usePlayerAsActor = true,
                    moveTargetPoint = wpIvoEnter,
                    moveSpeed = 4.0f,
                    waitForCompletion = true
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.Dialogue,
                    stepLabel = "Диалог Иво и Драматурга",
                    dialogueLines = new List<DialogueLine>
                    {
                        new DialogueLine("Иво", "Что здесь вообще произошло?!", new Color(1f, 0.88f, 0.35f)),
                        new DialogueLine("Драматург", "Пора перевернуть этот акт с ног на голову...", new Color(0.75f, 0.35f, 1f))
                    }
                },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraShake,
                    stepLabel = "Дрожь перед исчезновением",
                    shakeIntensity = 0.22f,
                    duration = 0.35f,
                    waitForCompletion = true
                },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Драматург исчезает", targetObject = dramaturgGo, setActive = false, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.Wait, stepLabel = "Тишина перед переворотом", duration = 0.35f },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraRotate,
                    stepLabel = "Переворот комнаты на 180°",
                    targetRotationZ = 180f,
                    duration = 2.8f,
                    shakeIntensity = 0.26f,
                    zoomPulseAmount = 1.25f,
                    waitForCompletion = true
                },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Скрыть живого Скелета (упал на меч)", targetObject = scene1SkeletonGo, setActive = false, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Скрыть старый меч в потолке", targetObject = scene1CeilingSwordGo, setActive = false, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Показать меч на останках Вовы", targetObject = vovaSwordPickupGo, setActive = true, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Включить барьер до подбора меча", targetObject = swordGateGo, setActive = true, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Появить кристалл телепорта A", targetObject = crystalAGo, setActive = true, waitForCompletion = false },
                new CutsceneStep { stepType = CutsceneStepType.SetObjectActive, stepLabel = "Появить кристалл телепорта B", targetObject = crystalBGo, setActive = true, waitForCompletion = false },
                new CutsceneStep
                {
                    stepType = CutsceneStepType.CameraReturnToPlayer,
                    stepLabel = "Возврат камеры к Иво",
                    duration = 0.7f
                }
            };
        }

        private static GameObject SpawnFrozenEnemy(GameObject prefab, string name, Vector3 pos, Transform parent, Scene scene)
        {
            if (prefab == null) return new GameObject(name);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = name;
            go.transform.position = pos;
            go.transform.SetParent(parent, false);

            var ai = go.GetComponent<EnemyAIController2D>();
            if (ai != null)
            {
                ai.enabled = false;
                var so = new SerializedObject(ai);
                var respawn = so.FindProperty("respawnOnDeath");
                if (respawn != null) respawn.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            var agent = go.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            return go;
        }

        private static void CreateRemainsSprite(Transform parent, string name, Sprite sp, Vector3 pos)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingOrder = 1;
        }

        private static GameObject CreateCeilingSword(Transform parent, Vector3 pos, Sprite sq)
        {
            var pivot = new GameObject("Hall1_CeilingSword");
            pivot.transform.SetParent(parent, false);
            pivot.transform.position = pos;
            pivot.transform.rotation = Quaternion.Euler(0f, 0f, -25f);

            var blade = new GameObject("Blade", typeof(SpriteRenderer));
            blade.transform.SetParent(pivot.transform, false);
            blade.transform.localScale = new Vector3(0.22f, 1.9f, 1f);
            var bSr = blade.GetComponent<SpriteRenderer>();
            bSr.sprite = sq;
            bSr.color = new Color(0.88f, 0.94f, 1f);
            bSr.sortingOrder = 22;

            var guard = new GameObject("Guard", typeof(SpriteRenderer));
            guard.transform.SetParent(pivot.transform, false);
            guard.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            guard.transform.localScale = new Vector3(0.68f, 0.14f, 1f);
            var gSr = guard.GetComponent<SpriteRenderer>();
            gSr.sprite = sq;
            gSr.color = new Color(0.9f, 0.7f, 0.25f);
            gSr.sortingOrder = 23;

            CreatePointLight(pivot.transform, "Light_CeilingSword", new Vector3(0f, -0.5f, 0f), new Color(0.55f, 0.85f, 1f), 1.5f, 5.5f);
            return pivot;
        }

        [MenuItem("Tools/Cutscene/Create Teleport Crystal Prefab", priority = 32)]
        public static void CreateTeleportCrystalPrefabMenu()
        {
            var crystalSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Tiles/VictoryCrystal.png");
            var prefab = EnsureTeleportCrystalPrefab(crystalSprite);
            if (prefab != null)
            {
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
            }
        }

        private static GameObject EnsureTeleportCrystalPrefab(Sprite crystalSprite)
        {
            const string folderPath = "Assets/Prefabs/Props";
            const string prefabPath = folderPath + "/TeleportCrystal.prefab";

            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder(folderPath))
                AssetDatabase.CreateFolder("Assets/Prefabs", "Props");

            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null)
            {
                var exSr = existing.GetComponent<SpriteRenderer>();
                if (exSr != null && exSr.sortingOrder < 20)
                {
                    exSr.sortingOrder = 20;
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssets();
                }
                return existing;
            }

            var go = new GameObject("TeleportCrystal", typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(TeleportCrystal2D));
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = crystalSprite;
            sr.color = new Color(0.45f, 0.92f, 1f, 0.95f);
            sr.sortingOrder = 20;

            var col = go.GetComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(2.0f, 2.4f);

            CreatePointLight(go.transform, "CrystalGlow", Vector3.zero, new Color(0.3f, 0.88f, 1f), 1.7f, 5.5f);

            var saved = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static GameObject InstantiateCrystal(GameObject prefab, string name, Vector3 pos, Transform parent, Scene scene)
        {
            GameObject go = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)
                : new GameObject(name, typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(TeleportCrystal2D));
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
            return go;
        }

        private static void LinkCrystalsSerialized(TeleportCrystal2D a, TeleportCrystal2D b)
        {
            if (a == null || b == null) return;
            var soA = new SerializedObject(a);
            soA.FindProperty("linkedCrystal").objectReferenceValue = b;
            soA.ApplyModifiedPropertiesWithoutUndo();

            var soB = new SerializedObject(b);
            soB.FindProperty("linkedCrystal").objectReferenceValue = a;
            soB.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject CreateVovaSwordPickup(Transform parent, Vector3 pos, Sprite sq, Sprite bonesSprite, Transform sourceCeilingSword)
        {
            var root = new GameObject("Vova_FallenSwordPickup", typeof(BoxCollider2D), typeof(CutsceneSwordPickup2D));
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, 0f, 180f);

            var col = root.GetComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(2.6f, 2.6f);

            // Тёмная лужа / останки Вовы
            var puddleRoot = new GameObject("VovaRemainsPuddle");
            puddleRoot.transform.SetParent(root.transform, false);
            puddleRoot.transform.localPosition = new Vector3(0f, -0.35f, 0f);

            var puddleGo = new GameObject("DarkPuddle", typeof(SpriteRenderer));
            puddleGo.transform.SetParent(puddleRoot.transform, false);
            puddleGo.transform.localScale = new Vector3(2.8f, 0.36f, 1f);
            var pSr = puddleGo.GetComponent<SpriteRenderer>();
            pSr.sprite = sq;
            pSr.color = new Color(0.06f, 0.06f, 0.08f, 0.94f);
            pSr.sortingOrder = 20;

            if (bonesSprite != null)
            {
                var bonesGo = new GameObject("VovaBones", typeof(SpriteRenderer));
                bonesGo.transform.SetParent(puddleRoot.transform, false);
                bonesGo.transform.localPosition = new Vector3(0.25f, 0.08f, 0f);
                var bSr = bonesGo.GetComponent<SpriteRenderer>();
                bSr.sprite = bonesSprite;
                bSr.color = new Color(0.45f, 0.45f, 0.48f, 0.9f);
                bSr.sortingOrder = 21;
            }

            // Воткнутый меч в луже
            var swordRoot = new GameObject("DroppedSwordVisual");
            swordRoot.transform.SetParent(root.transform, false);
            swordRoot.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            swordRoot.transform.localRotation = Quaternion.Euler(0f, 0f, -18f);

            var blade = new GameObject("Blade", typeof(SpriteRenderer));
            blade.transform.SetParent(swordRoot.transform, false);
            blade.transform.localScale = new Vector3(0.22f, 1.8f, 1f);
            var blSr = blade.GetComponent<SpriteRenderer>();
            blSr.sprite = sq;
            blSr.color = new Color(0.88f, 0.95f, 1f);
            blSr.sortingOrder = 22;

            var guard = new GameObject("Guard", typeof(SpriteRenderer));
            guard.transform.SetParent(swordRoot.transform, false);
            guard.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            guard.transform.localScale = new Vector3(0.68f, 0.14f, 1f);
            var gSr = guard.GetComponent<SpriteRenderer>();
            gSr.sprite = sq;
            gSr.color = new Color(0.95f, 0.75f, 0.25f);
            gSr.sortingOrder = 23;

            CreatePointLight(swordRoot.transform, "Light_DroppedSword", Vector3.zero, new Color(1f, 0.85f, 0.4f), 1.6f, 5.0f);

            var pickup = root.GetComponent<CutsceneSwordPickup2D>();
            var so = new SerializedObject(pickup);
            so.FindProperty("swordVisualRoot").objectReferenceValue = swordRoot;
            so.FindProperty("puddleVisualRoot").objectReferenceValue = puddleRoot;
            so.FindProperty("sourceCeilingSword").objectReferenceValue = sourceCeilingSword;
            so.FindProperty("dropWithGravityOnEnable").boolValue = true;
            so.FindProperty("disableFocusOnPickup").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            return root;
        }

        private static GameObject CreateSwordProgressGate(Transform parent, Vector3 pos, Sprite sq, CutsceneSwordPickup2D requiredSword)
        {
            var gate = new GameObject("SwordProgressBlocker", typeof(SpriteRenderer), typeof(BoxCollider2D), typeof(CutsceneSwordGate2D));
            gate.transform.SetParent(parent, false);
            gate.transform.position = pos;

            var sr = gate.GetComponent<SpriteRenderer>();
            sr.sprite = sq;
            sr.color = new Color(0.55f, 0.2f, 0.85f, 0.28f);
            sr.sortingOrder = 22;
            gate.transform.localScale = new Vector3(0.5f, 7.0f, 1f);

            var col = gate.GetComponent<BoxCollider2D>();
            col.isTrigger = false;
            col.size = new Vector2(1.0f, 1.0f);

            var gateComp = gate.GetComponent<CutsceneSwordGate2D>();
            var so = new SerializedObject(gateComp);
            so.FindProperty("requiredSword").objectReferenceValue = requiredSword;
            so.ApplyModifiedPropertiesWithoutUndo();

            return gate;
        }

        private static Transform CreatePoint(Transform parent, string name, Vector3 worldPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            return go.transform;
        }

        private static void CreatePointLight(Transform parent, string name, Vector3 localPos, Color color, float intensity, float radius)
        {
            var go = new GameObject(name, typeof(Light2D));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l2d = go.GetComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = color;
            l2d.intensity = intensity;
            l2d.pointLightOuterRadius = radius;
            l2d.pointLightInnerRadius = radius * 0.25f;
        }

        private static void DisableMarkerIfFound(string markerName)
        {
            var go = GameObject.Find(markerName);
            if (go != null)
            {
                Undo.RecordObject(go, "Disable Triangle Marker");
                go.SetActive(false);
            }
        }
    }
}
#endif
