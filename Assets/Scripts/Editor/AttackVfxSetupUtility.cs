// Assets/Scripts/Editor/AttackVfxSetupUtility.cs
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Combat.VFX;
using Fencing;

namespace Combat.Editor
{
    /// <summary>
    /// Настраивает параметры импорта для всех спрайтов ударов в Assets/VFX/Удары 2/
    /// (PPU=50, Point, FullRect, Uncompressed, точные pivot), генерирует AttackVfxCatalog
    /// и обновляет SwordSlashVFX.prefab + префабы врагов.
    /// </summary>
    public static class AttackVfxSetupUtility
    {
        private const string VfxRoot = "Assets/VFX/Удары 2";
        private const string CatalogAssetPath = "Assets/Resources/VFX/AttackVfxCatalog.asset";
        private const string SlashPrefabPath = "Assets/Prefabs/VFX/SwordSlashVFX.prefab";
        private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
        private const string EnemyFighterPrefabPath = "Assets/Prefabs/Enemies/Enemy_Fighter.prefab";
        private const string EnemyArcherPrefabPath = "Assets/Prefabs/Enemies/Enemy_Archer.prefab";

        [MenuItem("Tools/VFX/Configure Attack & Focus VFX")]
        public static void ConfigureAll()
        {
            Sprite[] midSlash = ConfigureSequence("Удар середина", 5, ppu: 50f, SpriteAlignment.Center, new Vector2(0.5f, 0.5f));
            Sprite[] highSlash = ConfigureSequence("Удар верх", 5, ppu: 50f, SpriteAlignment.Center, new Vector2(0.5f, 0.5f));
            Sprite[] lowSlash = ConfigureSequence("Удар низ", 5, ppu: 50f, SpriteAlignment.Center, new Vector2(0.5f, 0.5f));
            Sprite[] focus = ConfigureSequence("Фокус", 4, ppu: 50f, SpriteAlignment.Custom, new Vector2(0f, 0.5f));

            EnsureDirectory("Assets/Resources");
            EnsureDirectory("Assets/Resources/VFX");

            AttackVfxCatalog catalog = AssetDatabase.LoadAssetAtPath<AttackVfxCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AttackVfxCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }

            catalog.slash1Frames = midSlash;
            catalog.slash2Frames = highSlash;
            catalog.slash3Frames = lowSlash;
            catalog.focusStrikeFrames = focus;
            EditorUtility.SetDirty(catalog);

            UpdateSlashPrefab(SlashPrefabPath, midSlash, highSlash, lowSlash, assignSprites: true);
            UpdateSlashPrefab(PlayerPrefabPath, midSlash, highSlash, lowSlash, assignSprites: true);
            UpdateSlashPrefab(EnemyFighterPrefabPath, midSlash, highSlash, lowSlash, assignSprites: true);
            UpdateSlashPrefab(EnemyArcherPrefabPath, midSlash, highSlash, lowSlash, assignSprites: true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AttackVfxSetupUtility] Configured all Удары 2 sprites (PPU=50, Point, FullRect, Uncompressed) and updated AttackVfxCatalog & prefabs.");
        }

        private static Sprite[] ConfigureSequence(string subFolder, int frameCount, float ppu, SpriteAlignment alignment, Vector2 customPivot)
        {
            var sprites = new List<Sprite>(frameCount);
            for (int i = 1; i <= frameCount; i++)
            {
                string path = $"{VfxRoot}/{subFolder}/{i}.png";
                ConfigureSingleSpriteImporter(path, ppu, alignment, customPivot);
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp != null)
                {
                    sprites.Add(sp);
                }
            }
            return sprites.ToArray();
        }

        private static void ConfigureSingleSpriteImporter(string assetPath, float ppu, SpriteAlignment alignment, Vector2 customPivot)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[AttackVfxSetupUtility] TextureImporter not found at: {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = ppu;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = ppu;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteAlignment = (int)alignment;
            settings.spritePivot = alignment == SpriteAlignment.Center ? new Vector2(0.5f, 0.5f) : customPivot;
            settings.spriteExtrude = 1;
            settings.spriteGenerateFallbackPhysicsShape = false;
            settings.alphaIsTransparency = true;
            settings.filterMode = FilterMode.Point;
            settings.mipmapEnabled = false;
            importer.SetTextureSettings(settings);

            var standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = false;
            standalone.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(standalone);

            var webgl = importer.GetPlatformTextureSettings("WebGL");
            webgl.overridden = false;
            webgl.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(webgl);

            importer.SaveAndReimport();
        }

        private static void UpdateSlashPrefab(string prefabPath, Sprite[] midSlash, Sprite[] highSlash, Sprite[] lowSlash, bool assignSprites)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null) return;

            try
            {
                var components = root.GetComponentsInChildren<SwordSlashVFX>(true);
                for (int i = 0; i < components.Length; i++)
                {
                    var vfx = components[i];
                    if (vfx == null) continue;

                    var so = new SerializedObject(vfx);
                    if (assignSprites)
                    {
                        SetSpriteArray(so.FindProperty("slashFrames"), midSlash);
                        SetSpriteArray(so.FindProperty("midSlashFrames"), midSlash);
                        SetSpriteArray(so.FindProperty("highSlashFrames"), highSlash);
                        SetSpriteArray(so.FindProperty("lowSlashFrames"), lowSlash);
                    }

                    var scaleProp = so.FindProperty("baseScale");
                    if (scaleProp != null) scaleProp.vector3Value = Vector3.one;

                    var durProp = so.FindProperty("frameDuration");
                    if (durProp != null) durProp.floatValue = 0.036f;

                    var highOffProp = so.FindProperty("highSlashOffset");
                    if (highOffProp != null) highOffProp.vector2Value = Vector2.zero;

                    var lowOffProp = so.FindProperty("lowSlashOffset");
                    if (lowOffProp != null) lowOffProp.vector2Value = Vector2.zero;

                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(vfx);
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetSpriteArray(SerializedProperty prop, Sprite[] sprites)
        {
            if (prop == null || sprites == null) return;
            prop.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            }
        }

        private static void EnsureDirectory(string unityFolder)
        {
            if (!AssetDatabase.IsValidFolder(unityFolder))
            {
                string parent = Path.GetDirectoryName(unityFolder)?.Replace('\\', '/');
                string name = Path.GetFileName(unityFolder);
                if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
                {
                    AssetDatabase.CreateFolder(parent, name);
                }
            }
        }
    }
}
