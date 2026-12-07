// Assets/Scripts/Editor/NewTilestSetupUtility.cs
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class NewTilestSetupUtility
{
    public const string SourceFolder = "Assets/New_tilest";
    public const string TilesFolder = "Assets/New_tilest/Tiles";
    private const float TilePpu = 64f;

    [MenuItem("Tools/Level/Setup New_tilest Sprites & Tiles")]
    public static void SetupAllTiles()
    {
        if (!AssetDatabase.IsValidFolder(SourceFolder))
        {
            Debug.LogWarning($"[NewTilestSetup] Папка не найдена: {SourceFolder}");
            return;
        }

        if (!AssetDatabase.IsValidFolder(TilesFolder))
        {
            AssetDatabase.CreateFolder(SourceFolder, "Tiles");
        }

        string fullSource = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", SourceFolder);
        string[] pngFiles = Directory.GetFiles(fullSource, "*.png", SearchOption.TopDirectoryOnly);

        int configuredSprites = 0;
        int createdTiles = 0;

        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < pngFiles.Length; i++)
            {
                string fileName = Path.GetFileName(pngFiles[i]);
                string assetPath = $"{SourceFolder}/{fileName}";

                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null) continue;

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
                settings.spritePixelsPerUnit = TilePpu;
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                settings.spritePivot = new Vector2(0.5f, 0.5f);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.filterMode = FilterMode.Point;
                settings.wrapMode = TextureWrapMode.Clamp;
                settings.mipmapEnabled = false;
                importer.SetTextureSettings(settings);

                importer.SaveAndReimport();
                configuredSprites++;
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        AssetDatabase.Refresh();

        for (int i = 0; i < pngFiles.Length; i++)
        {
            string baseName = Path.GetFileNameWithoutExtension(pngFiles[i]);
            string spritePath = $"{SourceFolder}/{baseName}.png";
            string tilePath = $"{TilesFolder}/{baseName}.asset";

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            if (sprite == null) continue;

            Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(tilePath);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
                tile.sprite = sprite;
                tile.color = Color.white;
                tile.colliderType = Tile.ColliderType.None;
                AssetDatabase.CreateAsset(tile, tilePath);
                createdTiles++;
            }
            else
            {
                tile.sprite = sprite;
                tile.color = Color.white;
                tile.colliderType = Tile.ColliderType.None;
                EditorUtility.SetDirty(tile);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[NewTilestSetup] Настроено спрайтов: {configuredSprites}, создано новых Tile: {createdTiles}.");
    }
}
#endif
