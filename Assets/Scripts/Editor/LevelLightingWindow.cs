using System;
using System.IO;
using System.Linq;
using Combat.Characters;
using Combat.Environment;
using Combat.Player;
using EasterEggs;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TestFight.Editor
{
    public sealed class LevelLightingWindow : EditorWindow
    {
        private const string Folder = "Assets/Resources/" + LevelLightingPool.Directory;
        [SerializeField] private LevelLightingPool selected;
        private LevelLightingPool[] pools;
        private SceneAsset[] levels;
        private SerializedObject settings;
        private Vector2 scroll;
        private bool showLevels = true;
        private string newPoolName = "";

        [MenuItem("Tools/Освещение уровней")]
        public static void Open() => GetWindow<LevelLightingWindow>("Освещение уровней");

        private void OnEnable() => Reload();
        private void OnProjectChange() => Reload();

        private void OnInspectorUpdate()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && LevelLightingScenePreview.HasSources)
                SceneView.RepaintAll();
        }

        private void Reload()
        {
            pools = Resources.LoadAll<LevelLightingPool>(LevelLightingPool.Directory)
                .OrderBy(p => p.name).ToArray();
            levels = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" })
                .Select(id => AssetDatabase.LoadAssetAtPath<SceneAsset>(AssetDatabase.GUIDToAssetPath(id)))
                .Where(s => s).OrderBy(s => s.name).ToArray();
            if (!selected) selected = pools.FirstOrDefault();
            settings = selected ? new SerializedObject(selected) : null;
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (pools.Length > 0)
                {
                    int index = EditorGUILayout.Popup("Пул сцен", Array.IndexOf(pools, selected), pools.Select(p => p.name).ToArray());
                    if (index >= 0 && pools[index] != selected)
                    {
                        selected = pools[index];
                        settings = new SerializedObject(selected);
                    }
                }
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            using (new EditorGUILayout.HorizontalScope())
            {
                newPoolName = EditorGUILayout.TextField("Название нового пула", newPoolName);
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(newPoolName) ||
                    newPoolName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                    if (GUILayout.Button("Создать", GUILayout.Width(80))) CreatePool();
            }
            if (!selected)
            {
                EditorGUILayout.HelpBox("Создай пул, затем отметь уровни с общим освещением.", MessageType.Info);
                return;
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            showLevels = EditorGUILayout.Foldout(showLevels, "Уровни пула", true);
            if (showLevels)
            {
                foreach (var scene in levels)
                {
                    var owner = pools.FirstOrDefault(p => p != selected && p.levels.Contains(scene));
                    bool assigned = selected.levels.Contains(scene);
                    using (new EditorGUI.DisabledScope(owner || Application.isPlaying))
                    {
                        bool include = EditorGUILayout.ToggleLeft(owner ? scene.name + "   (" + owner.name + ")" : scene.name, assigned);
                        if (include != assigned)
                        {
                            Undo.RecordObject(selected, "Изменить уровни пула");
                            if (include) selected.levels.Add(scene);
                            else selected.levels.Remove(scene);
                            selected.SyncPaths();
                            Persist();
                        }
                    }
                }
            }
            settings.Update();
            Field("candles", "Свечи");
            Field("torches", "Факелы");
            Field("world", "Глобальный свет — окружение");
            Field("background", "Глобальный свет — фон");
            Field("characters", "Глобальный свет — персонажи");
            Field("ivo", "Иво");
            Field("dramaturg", "Драматург");
            Field("robert", "Роберт");
            if (settings.ApplyModifiedProperties())
            {
                Persist();
                if (Application.isPlaying) RefreshPlayingLevels();
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox("Изменения сразу видны в окне Scene на уровнях этого пула.", MessageType.None);
            var view = SceneView.lastActiveSceneView;
            if (!Application.isPlaying && view && (!view.sceneLighting || LevelDarkeningToggle.IsDarkeningDisabled))
            {
                if (GUILayout.Button("Показать освещение в Scene"))
                {
                    LevelDarkeningToggle.SetDarkeningDisabled(false);
                    view.sceneLighting = true;
                    view.Repaint();
                }
            }
        }

        private void Field(string property, string label) =>
            EditorGUILayout.PropertyField(settings.FindProperty(property), new GUIContent(label), true);

        private void Persist()
        {
            EditorUtility.SetDirty(selected);
            AssetDatabase.SaveAssetIfDirty(selected);
            LevelLightingScenePreview.Refresh();
        }

        private void CreatePool()
        {
            string name = newPoolName.Trim();
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/Resources", LevelLightingPool.Directory);
            var pool = CreateInstance<LevelLightingPool>();
            InitializeFromScene(pool, SceneManager.GetActiveScene());
            AssetDatabase.CreateAsset(pool, AssetDatabase.GenerateUniqueAssetPath(Folder + "/" + name + ".asset"));
            selected = pool;
            newPoolName = "";
            Reload();
        }

        private static T Prefab<T>(string path) where T : Component =>
            AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<T>(true);

        internal static void InitializeFromScene(LevelLightingPool pool, Scene scene)
        {
            Prefab<PixelFireFlicker2D>("Assets/Prefabs/Environment/Candles_Tile_Light2D.prefab").CaptureSettings(pool.candles);
            Prefab<PixelFireFlicker2D>("Assets/Prefabs/Environment/Torch_Tile_Light2D.prefab").CaptureSettings(pool.torches);
            pool.ivo.Capture(Prefab<PlayerBreathingGlow2D>("Assets/Prefabs/Characters/Player.prefab").AuraLight);
            pool.robert.Capture(Prefab<Light2D>("Assets/Resources/Prefabs/Robert_Guardian.prefab"));
            Prefab<DramaturgEntityVisual>("Assets/Prefabs/Characters/Dramaturg_DarkArche.prefab").CaptureSettings(pool.dramaturg);
            var captured = new System.Collections.Generic.HashSet<AmbientLightSettings>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var light in root.GetComponentsInChildren<Light2D>(true))
                {
                    var ambient = pool.Ambient(light);
                    if (ambient != null && captured.Add(ambient)) ambient.Capture(light);
                }
                foreach (var fire in root.GetComponentsInChildren<PixelFireFlicker2D>(true))
                {
                    var entry = pool.Fire(fire.transform);
                    if (entry != null && captured.Add(entry)) fire.CaptureSettings(entry);
                }
                foreach (var player in root.GetComponentsInChildren<PlayerBreathingGlow2D>(true))
                    if (player.AuraLight && captured.Add(pool.ivo)) pool.ivo.Capture(player.AuraLight);
                foreach (var actor in root.GetComponentsInChildren<DramaturgEntityVisual>(true))
                    if (captured.Add(pool.dramaturg)) actor.CaptureSettings(pool.dramaturg);
                foreach (var actor in root.GetComponentsInChildren<RobertGuardian2D>(true))
                    if (actor.TryGetComponent<Light2D>(out var light) && captured.Add(pool.robert)) pool.robert.Capture(light);
            }
        }

        private void RefreshPlayingLevels()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || !selected.scenePaths.Contains(scene.path)) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var light in root.GetComponentsInChildren<Light2D>(true))
                        selected.Ambient(light)?.Apply(light);
                    foreach (var fire in root.GetComponentsInChildren<PixelFireFlicker2D>(true))
                    {
                        var entry = selected.Fire(fire.transform);
                        if (entry != null) fire.ApplySettings(entry);
                    }
                    foreach (var player in root.GetComponentsInChildren<PlayerBreathingGlow2D>(true))
                        player.ApplySettings(selected.ivo);
                    foreach (var actor in root.GetComponentsInChildren<DramaturgEntityVisual>(true))
                        actor.ApplySettings(selected.dramaturg);
                    foreach (var actor in root.GetComponentsInChildren<RobertGuardian2D>(true))
                        if (actor.TryGetComponent<Light2D>(out var light)) selected.robert.Apply(light);
                }
            }
        }
    }

    internal sealed class LightingLevelPathUpdater : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] previous)
        {
            if (!moved.Concat(deleted).Any(p => p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))) return;
            foreach (var pool in Resources.LoadAll<LevelLightingPool>(LevelLightingPool.Directory))
            {
                var old = pool.scenePaths.ToArray();
                pool.SyncPaths();
                if (old.SequenceEqual(pool.scenePaths)) continue;
                EditorUtility.SetDirty(pool);
                AssetDatabase.SaveAssetIfDirty(pool);
            }
        }
    }
}
