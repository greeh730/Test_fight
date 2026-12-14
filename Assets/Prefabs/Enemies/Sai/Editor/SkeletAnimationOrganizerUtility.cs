// Assets/Prefabs/Enemies/Sai/Editor/SkeletAnimationOrganizerUtility.cs
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class SkeletAnimationOrganizerUtility
{
    private readonly struct FrameSegment
    {
        public readonly string folderName;
        public readonly int startFrame;
        public readonly int endFrame;

        public FrameSegment(string folderName, int startFrame, int endFrame)
        {
            this.folderName = folderName;
            this.startFrame = startFrame;
            this.endFrame = endFrame;
        }
    }

    private static readonly FrameSegment[] Segments = new FrameSegment[]
    {
        new FrameSegment("01_Walk_Aim_1",    1,   45),
        new FrameSegment("_Pauses",         46,   63), // пауза + переход в шаг
        new FrameSegment("02_Walk_Aim_2",   64,   99),
        new FrameSegment("_Pauses",        100,  114), // пауза + переход опускания лука
        new FrameSegment("03_Melee_Bash",  115,  146),
        new FrameSegment("_Pauses",        147,  163), // пауза + переход в стойку прыжка
        new FrameSegment("04_Jump",        164,  208),
        new FrameSegment("_Pauses",        209,  226),
        new FrameSegment("05_Hit_Flinch",  227,  246),
        new FrameSegment("_Pauses",        247,  263), // пауза + переход в присед
        new FrameSegment("06_Crouch_Run",  264,  279),
        new FrameSegment("_Pauses",        280,  296), // пауза + вставание из приседа
        new FrameSegment("07_Sheathe_Walk",297,  334),
        new FrameSegment("_Pauses",        335,  351), // пауза + переход в воздух
        new FrameSegment("08_Air_Evade",   352,  384),
        new FrameSegment("_Pauses",        385,  396), // пауза + воздушные кадры выхода
        new FrameSegment("09_Draw_Bow",    397,  401),
        new FrameSegment("10_Aim_Idle",    402,  515),
        new FrameSegment("_Pauses",        516,  533),
        new FrameSegment("11_Aim_Hold",    534,  633),
        new FrameSegment("_Pauses",        634,  647),
        new FrameSegment("12_Shoot_Lower", 648,  677),
        new FrameSegment("_Pauses",        678,  685),
    };

    private const float TargetPixelsPerUnit = 50f;

    [MenuItem("Tools/Skelet/Organize Animations & Assign Normals")]
    public static void OrganizeAndSetupAll()
    {
        var directions = new[]
        {
            ("Assets/Prefabs/Enemies/Sai/Art/Направо", "l_anim_right_f"),
            ("Assets/Prefabs/Enemies/Sai/Art/Налево",  "l_anim_left_f")
        };

        var movedPairs = new List<(string mainPath, string normalPath)>(1400);
        int moveErrors = 0;

        try
        {
            EditorUtility.DisplayProgressBar("Skelet Organizer", "Создаю папки...", 0.05f);

            // 1. Создаём целевые папки и подпапки Normals ДО StartAssetEditing, чтобы AssetDatabase сразу их видел
            foreach (var (rootFolder, _) in directions)
            {
                if (!AssetDatabase.IsValidFolder(rootFolder))
                {
                    Debug.LogWarning($"[SkeletOrganizer] Папка не найдена: {rootFolder}");
                    continue;
                }

                var createdFolders = new HashSet<string>();
                for (int s = 0; s < Segments.Length; s++)
                {
                    string segFolder = $"{rootFolder}/{Segments[s].folderName}";
                    if (createdFolders.Add(segFolder))
                    {
                        EnsureFolder(segFolder);
                        EnsureFolder($"{segFolder}/Normals");
                    }
                }
            }
            AssetDatabase.Refresh();

            AssetDatabase.StartAssetEditing();

            foreach (var (rootFolder, prefix) in directions)
            {
                if (!AssetDatabase.IsValidFolder(rootFolder)) continue;

                // 2. Перемещаем кадры + нормали через AssetDatabase (сохраняем .meta и GUID)
                for (int s = 0; s < Segments.Length; s++)
                {
                    FrameSegment seg = Segments[s];
                    string targetDir = $"{rootFolder}/{seg.folderName}";
                    string normalDir = $"{targetDir}/Normals";

                    for (int f = seg.startFrame; f <= seg.endFrame; f++)
                    {
                        string frameTag = f.ToString("D4");
                        string mainName = $"{prefix}{frameTag}.png";
                        string normName = $"{prefix}{frameTag}_normal.png";

                        string dstMain = $"{targetDir}/{mainName}";
                        string dstNorm = $"{normalDir}/{normName}";

                        string srcMain = FindExistingAssetPath(rootFolder, targetDir, mainName);
                        string srcNorm = FindExistingAssetPath(rootFolder, normalDir, normName);

                        if (!string.IsNullOrEmpty(srcMain) && srcMain != dstMain)
                        {
                            string err = AssetDatabase.MoveAsset(srcMain, dstMain);
                            if (!string.IsNullOrEmpty(err))
                            {
                                Debug.LogWarning($"[SkeletOrganizer] Move error {srcMain} -> {dstMain}: {err}");
                                moveErrors++;
                                dstMain = srcMain;
                            }
                        }

                        if (!string.IsNullOrEmpty(srcNorm) && srcNorm != dstNorm)
                        {
                            string err = AssetDatabase.MoveAsset(srcNorm, dstNorm);
                            if (!string.IsNullOrEmpty(err))
                            {
                                Debug.LogWarning($"[SkeletOrganizer] Move error {srcNorm} -> {dstNorm}: {err}");
                                moveErrors++;
                                dstNorm = srcNorm;
                            }
                        }

                        if (File.Exists(ToFullPath(dstMain)))
                        {
                            movedPairs.Add((dstMain, File.Exists(ToFullPath(dstNorm)) ? dstNorm : null));
                        }
                    }
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        AssetDatabase.Refresh();

        // 3. Настраиваем сначала все карты нормалей (Default, Linear sRGB=false, Point, Uncompressed)
        int configuredNormals = 0;
        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < movedPairs.Count; i++)
            {
                string normPath = movedPairs[i].normalPath;
                if (string.IsNullOrEmpty(normPath)) continue;

                if (i % 40 == 0)
                {
                    EditorUtility.DisplayProgressBar("Skelet Organizer", $"Настройка нормалей ({i}/{movedPairs.Count})...", 0.25f + 0.30f * (i / (float)Mathf.Max(1, movedPairs.Count)));
                }

                var normImporter = AssetImporter.GetAtPath(normPath) as TextureImporter;
                if (normImporter == null) continue;

                normImporter.textureType = TextureImporterType.Default;
                normImporter.sRGBTexture = false;
                normImporter.alphaIsTransparency = false;
                normImporter.mipmapEnabled = false;
                normImporter.filterMode = FilterMode.Point;
                normImporter.wrapMode = TextureWrapMode.Clamp;
                normImporter.textureCompression = TextureImporterCompression.Uncompressed;
                normImporter.npotScale = TextureImporterNPOTScale.None;
                normImporter.SaveAndReimport();
                configuredNormals++;
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        // 4. Настраиваем основные спрайты (Sprite Single, Point, Uncompressed, PPU=50, Center) и привязываем _NormalMap
        int configuredSprites = 0;
        int assignedNormalLinks = 0;
        try
        {
            AssetDatabase.StartAssetEditing();
            for (int i = 0; i < movedPairs.Count; i++)
            {
                var (mainPath, normPath) = movedPairs[i];

                if (i % 40 == 0)
                {
                    EditorUtility.DisplayProgressBar("Skelet Organizer", $"Настройка спрайтов и привязка _NormalMap ({i}/{movedPairs.Count})...", 0.55f + 0.43f * (i / (float)Mathf.Max(1, movedPairs.Count)));
                }

                var mainImporter = AssetImporter.GetAtPath(mainPath) as TextureImporter;
                if (mainImporter == null) continue;

                mainImporter.textureType = TextureImporterType.Sprite;
                mainImporter.spriteImportMode = SpriteImportMode.Single;
                mainImporter.filterMode = FilterMode.Point;
                mainImporter.wrapMode = TextureWrapMode.Clamp;
                mainImporter.mipmapEnabled = false;
                mainImporter.alphaIsTransparency = true;
                mainImporter.textureCompression = TextureImporterCompression.Uncompressed;
                mainImporter.npotScale = TextureImporterNPOTScale.None;

                var settings = new TextureImporterSettings();
                mainImporter.ReadTextureSettings(settings);
                settings.spriteMode = (int)SpriteImportMode.Single;
                settings.spritePixelsPerUnit = TargetPixelsPerUnit;
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                settings.spritePivot = new Vector2(0.5f, 0.5f);
                settings.spriteMeshType = SpriteMeshType.Tight;
                settings.filterMode = FilterMode.Point;
                settings.wrapMode = TextureWrapMode.Clamp;
                settings.mipmapEnabled = false;
                mainImporter.SetTextureSettings(settings);

                if (!string.IsNullOrEmpty(normPath))
                {
                    Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
                    if (normalTex != null)
                    {
                        mainImporter.secondarySpriteTextures = new[]
                        {
                            new SecondarySpriteTexture
                            {
                                name = "_NormalMap",
                                texture = normalTex
                            }
                        };
                        assignedNormalLinks++;
                    }
                }

                mainImporter.SaveAndReimport();
                configuredSprites++;
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[SkeletOrganizer] Готово! Сортировано и настроено: {configuredSprites} спрайтов, {configuredNormals} нормалей (привязано _NormalMap: {assignedNormalLinks}), ошибок перемещения: {moveErrors}.");
    }

    private static string FindExistingAssetPath(string rootFolder, string preferredDir, string fileName)
    {
        string preferred = $"{preferredDir}/{fileName}";
        if (File.Exists(ToFullPath(preferred))) return preferred;

        string directRoot = $"{rootFolder}/{fileName}";
        if (File.Exists(ToFullPath(directRoot))) return directRoot;

        string rootFull = ToFullPath(rootFolder);
        if (Directory.Exists(rootFull))
        {
            string[] matches = Directory.GetFiles(rootFull, fileName, SearchOption.AllDirectories);
            if (matches.Length > 0)
            {
                string normFull = matches[0].Replace('\\', '/');
                string normData = Application.dataPath.Replace('\\', '/');
                if (normFull.StartsWith(normData, StringComparison.OrdinalIgnoreCase))
                {
                    return "Assets" + normFull.Substring(normData.Length);
                }
            }
        }

        return null;
    }

    [MenuItem("Tools/Skelet/Move Transition Frames To _Pauses (Fast)")]
    public static void MoveTransitionFramesFast()
    {
        var directions = new[]
        {
            ("Assets/Prefabs/Enemies/Sai/Art/Направо", "l_anim_right_f"),
            ("Assets/Prefabs/Enemies/Sai/Art/Налево",  "l_anim_left_f")
        };

        int moved = 0;
        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (var (rootFolder, prefix) in directions)
            {
                if (!AssetDatabase.IsValidFolder(rootFolder)) continue;

                for (int s = 0; s < Segments.Length; s++)
                {
                    FrameSegment seg = Segments[s];
                    string targetDir = $"{rootFolder}/{seg.folderName}";
                    string normalDir = $"{targetDir}/Normals";

                    for (int f = seg.startFrame; f <= seg.endFrame; f++)
                    {
                        string frameTag = f.ToString("D4");
                        string mainName = $"{prefix}{frameTag}.png";
                        string normName = $"{prefix}{frameTag}_normal.png";

                        string dstMain = $"{targetDir}/{mainName}";
                        string dstNorm = $"{normalDir}/{normName}";

                        string srcMain = FindExistingAssetPath(rootFolder, targetDir, mainName);
                        if (!string.IsNullOrEmpty(srcMain) && srcMain != dstMain)
                        {
                            if (string.IsNullOrEmpty(AssetDatabase.MoveAsset(srcMain, dstMain))) moved++;
                        }

                        string srcNorm = FindExistingAssetPath(rootFolder, normalDir, normName);
                        if (!string.IsNullOrEmpty(srcNorm) && srcNorm != dstNorm)
                        {
                            if (string.IsNullOrEmpty(AssetDatabase.MoveAsset(srcNorm, dstNorm))) moved++;
                        }
                    }
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[SkeletOrganizer] Перенесено переходных файлов в _Pauses: {moved}");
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
}
#endif
