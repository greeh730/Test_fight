// Assets/Scripts/Editor/BackgroundParallaxSetupUtility.cs
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Background;

namespace Combat.Editor
{
    /// <summary>
    /// Настраивает спрайты заднего фона в Assets/Background/ (arena1, arena2, arena4:
    /// PPU=64, Point, FullRect, Uncompressed, Repeat, Pivot BottomCenter),
    /// удаляет старый Background_Arena_Wall из тайлов и создаёт 3-слойный параллакс-фон на сцене.
    /// </summary>
    public static class BackgroundParallaxSetupUtility
    {
        private const string BgRoot = "Assets/Background";
        private const string EnvParentName = "--- ENVIRONMENT & ARENA ---";
        private const string OldWallName = "Background_Arena_Wall";
        private const string ParallaxObjName = "Arena_Parallax_Background";

        [MenuItem("Tools/Background/Setup Arena Parallax Background")]
        public static void SetupAll()
        {
            Sprite arena1 = ConfigureBackgroundSprite($"{BgRoot}/arena1.png", ppu: 64f);
            Sprite arena2 = ConfigureBackgroundSprite($"{BgRoot}/arena2.png", ppu: 64f);
            Sprite arena4 = ConfigureBackgroundSprite($"{BgRoot}/arena4.png", ppu: 64f);

            Scene activeScene = SceneManager.GetActiveScene();
            GameObject envParent = GameObject.Find(EnvParentName);

            // 1. Удаляем старый фон из тайтлов/спрайта стены
            if (envParent != null)
            {
                Transform oldWall = envParent.transform.Find(OldWallName);
                if (oldWall != null)
                {
                    Object.DestroyImmediate(oldWall.gameObject);
                    Debug.Log($"[BackgroundParallaxSetupUtility] Removed old '{OldWallName}' from scene.");
                }
            }
            else
            {
                GameObject oldWallGlobal = GameObject.Find(OldWallName);
                if (oldWallGlobal != null)
                {
                    Object.DestroyImmediate(oldWallGlobal);
                    Debug.Log($"[BackgroundParallaxSetupUtility] Removed old '{OldWallName}' from scene.");
                }
            }

            // 2. Создаём или обновляем 3-слойный параллакс
            GameObject parallaxGo = null;
            if (envParent != null)
            {
                Transform existing = envParent.transform.Find(ParallaxObjName);
                if (existing != null) parallaxGo = existing.gameObject;
            }
            if (parallaxGo == null)
            {
                parallaxGo = GameObject.Find(ParallaxObjName);
            }
            if (parallaxGo == null)
            {
                parallaxGo = new GameObject(ParallaxObjName);
                if (envParent != null)
                {
                    parallaxGo.transform.SetParent(envParent.transform, false);
                }
            }

            parallaxGo.transform.position = Vector3.zero;
            parallaxGo.transform.rotation = Quaternion.identity;
            parallaxGo.transform.localScale = Vector3.one;

            var controller = parallaxGo.GetComponent<ArenaParallaxController2D>();
            if (controller == null)
            {
                controller = parallaxGo.AddComponent<ArenaParallaxController2D>();
            }

            // Единый пресет (тот же, что у генератора сцены ShowcaseAndBattle).
            // Дальний слой следует за камерой сильнее ближнего; Y-факторы ненулевые.
            // Standalone-сцена: без X-клипа (58) и без клипа низа.
            ArenaParallaxPreset.ApplyTo(controller, arena1, arena2, arena4, shortNames: false, clipX: false, clipBottom: false);

            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(parallaxGo);

            if (activeScene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[BackgroundParallaxSetupUtility] Configured Assets/Background sprites (PPU=64, Point, FullRect, Uncompressed, Repeat, BottomCenter) and saved 3-layer Arena_Parallax_Background in scene.");
        }

        private static Sprite ConfigureBackgroundSprite(string assetPath, float ppu)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BackgroundParallaxSetupUtility] TextureImporter not found at: {assetPath}");
                return null;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = ppu;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.maxTextureSize = 2048;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = ppu;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            settings.spritePivot = new Vector2(0.5f, 0f);
            settings.spriteExtrude = 1;
            settings.spriteGenerateFallbackPhysicsShape = false;
            settings.alphaIsTransparency = true;
            settings.filterMode = FilterMode.Point;
            settings.mipmapEnabled = false;
            settings.wrapMode = TextureWrapMode.Repeat;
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
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }
    }
}
