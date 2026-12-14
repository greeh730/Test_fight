// Assets/Prefabs/Enemies/Sai/Editor/SkeletArcherAnimatorSetupUtility.cs
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static class SkeletArcherAnimatorSetupUtility
{
    // Внимание: в рендере художника спрайты из папки "Налево" (l_anim_left) смотрят ВПРАВО (+X),
    // что совпадает со стандартом EnemyAIController2D (flipX = FacingDirection < 0f).
    private const string SpritesRoot = "Assets/Prefabs/Enemies/Sai/Art/Налево";
    private const string AnimationsRoot = "Assets/Prefabs/Enemies/Sai/Art/Animations";
    private const string ControllerPath = "Assets/Prefabs/Enemies/Sai/Art/Animations/Archer_AnimatorController.controller";
    private const string ArcherPrefabPath = "Assets/Prefabs/Enemies/Sai.prefab";
    private const float ClipFrameRate = 30f;

    [MenuItem("Tools/Skelet/Build Archer Animator & Apply to Prefab")]
    public static void BuildAndApplyToArcher()
    {
        EnsureFolder(AnimationsRoot);

        // 1. Создаём/обновляем все AnimationClip-ы из рассортированных папок (30 fps, PPU=50, _NormalMap уже привязаны)
        AnimationClip idleClip = CreateOrUpdateClip("Archer_Idle", LoadSpritesFromFolder($"{SpritesRoot}/10_Aim_Idle"), loop: true);
        AnimationClip walkClip = CreateOrUpdateClip("Archer_Walk", LoadSpritesFromFolder($"{SpritesRoot}/01_Walk_Aim_1"), loop: true);
        AnimationClip runClip = CreateOrUpdateClip("Archer_Run", LoadSpritesFromFolder($"{SpritesRoot}/02_Walk_Aim_2"), loop: true);
        AnimationClip jumpClip = CreateOrUpdateClip("Archer_Jump", LoadSpritesFromFolder($"{SpritesRoot}/04_Jump"), loop: false);
        AnimationClip hitClip = CreateOrUpdateClip("Archer_Hit", LoadSpritesFromFolder($"{SpritesRoot}/05_Hit_Flinch"), loop: false);
        AnimationClip stunClip = CreateOrUpdateClip("Archer_Stun", LoadSpritesFromFolder($"{SpritesRoot}/05_Hit_Flinch", skipFirst: 3), loop: true);

        // Mid_attack: 09_Draw_Bow (8 кадров) + 12_Shoot_Lower (30 кадров) -> спуск тетивы ровно на кадре 21 из 38 (21/38)
        var midAttackSprites = new List<Sprite>();
        midAttackSprites.AddRange(LoadSpritesFromFolder($"{SpritesRoot}/09_Draw_Bow"));
        midAttackSprites.AddRange(LoadSpritesFromFolder($"{SpritesRoot}/12_Shoot_Lower"));
        AnimationClip midAttackClip = CreateOrUpdateClip("Archer_Mid_Attack", midAttackSprites, loop: false);

        var bashSprites = LoadSpritesFromFolder($"{SpritesRoot}/03_Melee_Bash");
        AnimationClip highAttackClip = CreateOrUpdateClip("Archer_High_Attack", bashSprites, loop: false);
        AnimationClip lowAttackClip = CreateOrUpdateClip("Archer_Low_Attack", bashSprites, loop: false);

        // Дополнительные клипы из набора художника
        AnimationClip crouchRunClip = CreateOrUpdateClip("Archer_Crouch_Run", LoadSpritesFromFolder($"{SpritesRoot}/06_Crouch_Run"), loop: true);
        AnimationClip sheatheWalkClip = CreateOrUpdateClip("Archer_Sheathe_Walk", LoadSpritesFromFolder($"{SpritesRoot}/07_Sheathe_Walk"), loop: true);
        AnimationClip airEvadeClip = CreateOrUpdateClip("Archer_Air_Evade", LoadSpritesFromFolder($"{SpritesRoot}/08_Air_Evade"), loop: false);
        AnimationClip aimHoldClip = CreateOrUpdateClip("Archer_Aim_Hold", LoadSpritesFromFolder($"{SpritesRoot}/11_Aim_Hold"), loop: true);

        // 2. Собираем Archer_AnimatorController.controller с точными именами состояний для EnemyAnimationController2D
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller != null)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
        }
        controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idleState = AddState(sm, "Idle", idleClip);
        sm.defaultState = idleState;

        AddState(sm, "Walk", walkClip);
        AddState(sm, "Run", runClip);
        AddState(sm, "Jump", jumpClip);
        AddState(sm, "Mid_attack", midAttackClip);
        AddState(sm, "High_attack", highAttackClip);
        AddState(sm, "Low_Attack", lowAttackClip);
        AddState(sm, "Hit", hitClip);
        AddState(sm, "Stun", stunClip);
        AddState(sm, "Crouch_Run", crouchRunClip);
        AddState(sm, "Sheathe_Walk", sheatheWalkClip);
        AddState(sm, "Air_Evade", airEvadeClip);
        AddState(sm, "Aim_Hold", aimHoldClip);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 3. Применяем к префабу Sai.prefab
        Sprite defaultIdleSprite = idleClip != null
            ? LoadSpritesFromFolder($"{SpritesRoot}/10_Aim_Idle")[0]
            : null;

        bool prefabUpdated = ApplyToArcherPrefab(controller, defaultIdleSprite);

        // 4. Также обновляем уже стоящих лучников в открытой сцене (если есть)
        int sceneUpdated = 0;
        var sceneArchers = UnityEngine.Object.FindObjectsByType<EnemyArcherAI2D>(FindObjectsInactive.Include);
        for (int i = 0; i < sceneArchers.Length; i++)
        {
            if (sceneArchers[i] == null) continue;
            ConfigureArcherObject(sceneArchers[i].gameObject, controller, defaultIdleSprite);
            EditorUtility.SetDirty(sceneArchers[i].gameObject);
            sceneUpdated++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[SkeletArcherAnimator] Готово! Создано 13 клипов и '{ControllerPath}'. Prefab '{ArcherPrefabPath}' обновлён={prefabUpdated}, в текущей сцене обновлено лучников={sceneUpdated}.");
    }

    private static bool ApplyToArcherPrefab(RuntimeAnimatorController controller, Sprite defaultSprite)
    {
        if (!File.Exists(ToFullPath(ArcherPrefabPath)))
        {
            Debug.LogWarning($"[SkeletArcherAnimator] Префаб не найден: {ArcherPrefabPath}");
            return false;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(ArcherPrefabPath);
        try
        {
            ConfigureArcherObject(root, controller, defaultSprite);
            PrefabUtility.SaveAsPrefabAsset(root, ArcherPrefabPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void ConfigureArcherObject(GameObject root, RuntimeAnimatorController controller, Sprite defaultSprite)
    {
        if (root == null) return;

        var sr = root.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            if (defaultSprite != null) sr.sprite = defaultSprite;
            sr.color = Color.white;
        }

        var animator = root.GetComponent<Animator>();
        if (animator == null) animator = root.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;

        var animCtrl = root.GetComponent<EnemyAnimationController2D>();
        if (animCtrl != null)
        {
            var so = new SerializedObject(animCtrl);
            SetObjProp(so, "animator", animator);
            SetObjProp(so, "animatorControllerAsset", controller);
            SetObjProp(so, "sr", sr);
            SetObjProp(so, "rb", root.GetComponent<Rigidbody2D>());
            SetObjProp(so, "enemyAI", root.GetComponent<EnemyAIController2D>());
            // Для Archer_Mid_Attack (5 кадров Draw 0397..0401 + 30 кадров Shoot 0648..0677 = 35 кадров; выстрел на 18 кадре)
            SetFloatProp(so, "midStrikeStartNorm", 18f / 35f);
            SetFloatProp(so, "midStrikeEndNorm", 23f / 35f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        var archerAI = root.GetComponent<EnemyArcherAI2D>();
        if (archerAI != null)
        {
            var soAI = new SerializedObject(archerAI);
            var normColProp = soAI.FindProperty("normalColor");
            if (normColProp != null)
            {
                normColProp.colorValue = Color.white;
            }
            soAI.ApplyModifiedPropertiesWithoutUndo();
        }

        Transform face = root.transform.Find("Face");
        if (face != null)
        {
            var faceSr = face.GetComponent<SpriteRenderer>();
            if (faceSr != null) faceSr.enabled = false;
            face.gameObject.SetActive(false);
        }
    }

    private static void SetObjProp(SerializedObject so, string propName, UnityEngine.Object value)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.objectReferenceValue = value;
    }

    private static void SetFloatProp(SerializedObject so, string propName, float value)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.floatValue = value;
    }

    private static AnimatorState AddState(AnimatorStateMachine sm, string stateName, AnimationClip clip)
    {
        AnimatorState st = sm.AddState(stateName);
        st.motion = clip;
        return st;
    }

    private static List<Sprite> LoadSpritesFromFolder(string folderAssetPath, int skipFirst = 0)
    {
        var list = new List<Sprite>();
        string fullDir = ToFullPath(folderAssetPath);
        if (!Directory.Exists(fullDir))
        {
            Debug.LogWarning($"[SkeletArcherAnimator] Папка не найдена: {folderAssetPath}");
            return list;
        }

        string[] files = Directory.GetFiles(fullDir, "*.png", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        for (int i = Mathf.Max(0, skipFirst); i < files.Length; i++)
        {
            string relPath = ToAssetPath(files[i]);
            Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(relPath);
            if (sp != null)
            {
                list.Add(sp);
            }
        }
        return list;
    }

    private static AnimationClip CreateOrUpdateClip(string clipName, IReadOnlyList<Sprite> sprites, bool loop)
    {
        string clipPath = $"{AnimationsRoot}/{clipName}.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        bool isNew = clip == null;
        if (isNew)
        {
            clip = new AnimationClip();
        }
        else
        {
            clip.ClearCurves();
        }

        clip.frameRate = ClipFrameRate;

        if (sprites != null && sprites.Count > 0)
        {
            var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            int keyCount = sprites.Count + 1;
            var keys = new ObjectReferenceKeyframe[keyCount];

            for (int i = 0; i < sprites.Count; i++)
            {
                keys[i] = new ObjectReferenceKeyframe
                {
                    time = i / ClipFrameRate,
                    value = sprites[i]
                };
            }

            // Фиксируем длительность последнего кадра равной ровно 1/30 сек
            keys[sprites.Count] = new ObjectReferenceKeyframe
            {
                time = sprites.Count / ClipFrameRate,
                value = loop ? sprites[0] : sprites[sprites.Count - 1]
            };

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        if (isNew)
        {
            AssetDatabase.CreateAsset(clip, clipPath);
        }
        else
        {
            EditorUtility.SetDirty(clip);
        }

        return clip;
    }

    private static void EnsureFolder(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
        string parent = Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
        string folderName = Path.GetFileName(assetFolderPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }
        AssetDatabase.CreateFolder(parent, folderName);
    }

    private static string ToFullPath(string assetPath)
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        return Path.Combine(projectRoot ?? "", assetPath);
    }

    private static string ToAssetPath(string fullPath)
    {
        string normFull = fullPath.Replace('\\', '/');
        string normData = Application.dataPath.Replace('\\', '/');
        if (normFull.StartsWith(normData, StringComparison.OrdinalIgnoreCase))
        {
            return "Assets" + normFull.Substring(normData.Length);
        }
        return normFull;
    }
}
#endif
