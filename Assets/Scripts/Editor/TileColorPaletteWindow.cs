using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace TestFight.Editor
{
    public sealed class TileColorPaletteWindow : EditorWindow
    {
        private readonly List<Tilemap> maps = new List<Tilemap>();
        private Vector2 scroll;
        private Scene cachedScene;
        private readonly List<SpriteRenderer> mist = new List<SpriteRenderer>();
        private readonly List<ParticleSystem> dust = new List<ParticleSystem>();
        [SerializeField] private int tab;
        private readonly List<SerializedObject> fades = new List<SerializedObject>();
        private readonly List<SerializedObject> visibility = new List<SerializedObject>();
        private Camera levelCamera;

        [MenuItem("Tools/Настройка визуала")]
        public static void Open() => GetWindow<TileColorPaletteWindow>("Настройка визуала");

        private void OnEnable()
        {
            EditorApplication.hierarchyChanged += Collect;
            Undo.undoRedoPerformed += Repaint;
            Collect();
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= Collect;
            Undo.undoRedoPerformed -= Repaint;
        }

        private void Collect()
        {
            maps.Clear();
            mist.Clear();
            dust.Clear();
            titleContent = new GUIContent("Настройка визуала");
            fades.Clear();
            visibility.Clear();
            levelCamera = null;
            var scene = SceneManager.GetActiveScene();
            cachedScene = scene;
            if (scene.isLoaded)
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                        if (camera.CompareTag("MainCamera")) levelCamera = camera;
                    foreach (var sprite in root.GetComponentsInChildren<SpriteRenderer>(true))
                        if (sprite.sharedMaterial && sprite.sharedMaterial.shader.name == "Custom/AtmosphereDepthMist") mist.Add(sprite);
                    foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
                        if (ps.name == "BackgroundDustParticles" || ps.name == "Ambient_Abyss_Dust") dust.Add(ps);
                    foreach (var fade in root.GetComponentsInChildren<Combat.Environment.TilemapEdgeFadeController>(true))
                        fades.Add(new SerializedObject(fade));
                    foreach (var view in root.GetComponentsInChildren<IvoVisibility>(true))
                        visibility.Add(new SerializedObject(view));
                    foreach (var map in root.GetComponentsInChildren<Tilemap>(true))
                        if (map.GetComponent<TilemapRenderer>()) maps.Add(map);
                }
            Repaint();
        }

        private void OnGUI()
        {
            var scene = SceneManager.GetActiveScene();
            if (cachedScene != scene) Collect();
            EditorGUILayout.LabelField(scene.name, EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button(LevelMannequinPreview.View ? "Завершить просмотр уровня" : "Финальный визуал · манекен Иво"))
                    LevelMannequinPreview.Toggle();
            tab = GUILayout.Toolbar(tab, new[] { "Палитра тайлов", "Затемнение", "Туман и частицы" });
            if (tab == 2)
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                using (var area = new EditorGUILayout.ScrollViewScope(scroll))
                {
                    scroll = area.scrollPosition;
                    foreach (var sprite in mist) if (sprite) DrawMist(sprite);
                    foreach (var ps in dust) if (ps) DrawDust(ps);
                    if (mist.Count + dust.Count == 0) EditorGUILayout.HelpBox("В сцене нет атмосферных эффектов визуального теста.", MessageType.Info);
                }
                return;
            }
            if (tab == 1)
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                using (var area = new EditorGUILayout.ScrollViewScope(scroll))
                {
                    scroll = area.scrollPosition;
                    foreach (var fade in fades)
                    {
                        if (!fade.targetObject) continue;
                        fade.Update();
                        EditorGUILayout.LabelField(fade.targetObject.name, EditorStyles.boldLabel);
                        Field(fade, "fadeColor", "Цвет края");
                        Field(fade, "fadeStart", "Начало перехода");
                        Field(fade, "fadeEnd", "Полное затемнение");
                        Field(fade, "alphaFadeStrength", "Растворение края");
                        Field(fade, "syncCameraBackground", "Фон камеры в цвет края");
                        if (fade.ApplyModifiedProperties()) SceneView.RepaintAll();
                        using (new EditorGUI.DisabledScope(!levelCamera))
                            if (GUILayout.Button("Подобрать фон по цвету края"))
                                MatchBackgroundToEdge(fade.FindProperty("fadeColor").colorValue);
                    }
                    foreach (var view in visibility)
                    {
                        if (!view.targetObject) continue;
                        view.Update();
                        Field(view, "shadowColor", "За пределами обзора Иво");
                        view.ApplyModifiedProperties();
                    }
                    if (fades.Count == 0)
                        EditorGUILayout.HelpBox("На этом уровне нет компонента затемнения краёв тайлов.", MessageType.Info);
                    if (LevelDarkeningToggle.IsDarkeningDisabled && GUILayout.Button("Показать затемнение в Scene"))
                        LevelDarkeningToggle.SetDarkeningDisabled(false);
                }
                return;
            }
            if (maps.Count == 0)
            {
                EditorGUILayout.HelpBox("В открытой сцене нет слоёв тайлов.", MessageType.Info);
                return;
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                var first = maps.Find(map => map);
                if (!first) return;
                EditorGUI.showMixedValue = maps.Exists(map => map && map.color != first.color);
                EditorGUI.BeginChangeCheck();
                var all = Tint("Все слои", first.color);
                if (EditorGUI.EndChangeCheck())
                    foreach (var map in maps)
                        if (map) SetTint(map, all);
                EditorGUI.showMixedValue = false;
                scroll = EditorGUILayout.BeginScrollView(scroll);
                foreach (var map in maps)
                {
                    if (!map) continue;
                    EditorGUI.BeginChangeCheck();
                    var tint = Tint(map.name, map.color);
                    if (EditorGUI.EndChangeCheck()) SetTint(map, tint);
                }
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.HelpBox("Оттенок слоя применяется к уложенным и новым тайлам. Белый цвет показывает исходную палитру. Для усиления цвета используй экспозицию HDR.", MessageType.None);
        }

        private void MatchBackgroundToEdge(Color color)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Подобрать фон по цвету края");
            color.a = 1f;
            var cameraSettings = new SerializedObject(levelCamera);
            cameraSettings.FindProperty("m_BackGroundColor").colorValue = color;
            cameraSettings.ApplyModifiedProperties();

            if (levelCamera.TryGetComponent<IvoVisibility>(out var mask))
            {
                var maskSettings = new SerializedObject(mask);
                maskSettings.FindProperty("showCameraBackgroundInVoid").boolValue = true;
                maskSettings.ApplyModifiedProperties();
            }
            Undo.CollapseUndoOperations(group);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
        private static void DrawMist(SpriteRenderer sprite)
        {
            EditorGUILayout.LabelField("Туман · " + sprite.name, EditorStyles.boldLabel);
            DrawEffectSwitch(sprite, "Туман включён");
            if (LevelDarkeningToggle.IsDarkeningDisabled && GUILayout.Button("Показать атмосферу в Scene"))
                LevelDarkeningToggle.SetDarkeningDisabled(false);
            if (GUILayout.Button("Найти область тумана в Scene"))
                SceneView.lastActiveSceneView?.Frame(sprite.bounds, false);
            Material m = sprite.sharedMaterial;
            EditorGUI.BeginChangeCheck();
            Color top = EditorGUILayout.ColorField("Цвет дымки", m.GetColor("_MistColor"));
            Color bottom = EditorGUILayout.ColorField("Цвет у пола", m.GetColor("_BottomColor"));
            float density = EditorGUILayout.Slider("Плотность", m.GetFloat("_Density"), 0, 0.8f);
            float boost = EditorGUILayout.Slider("Плотность у пола", m.GetFloat("_BottomBoost"), 0, 0.8f);
            float height = EditorGUILayout.Slider("Высота у пола", m.GetFloat("_BottomHeight"), 0.05f, 1);
            float scale = EditorGUILayout.Slider("Масштаб облаков", m.GetFloat("_NoiseScale"), 0.05f, 2);
            float noise = EditorGUILayout.Slider("Неоднородность", m.GetFloat("_NoiseStrength"), 0, 1);
            float edge = EditorGUILayout.Slider("Мягкость края", m.GetFloat("_EdgeFade"), 0, 0.25f);
            Vector2 drift = EditorGUILayout.Vector2Field("Дрейф", m.GetVector("_DriftSpeed"));
            if (!EditorGUI.EndChangeCheck()) return;
            string id = AssetDatabase.AssetPathToGUID(sprite.gameObject.scene.path);
            if (string.IsNullOrEmpty(id)) return;
            string path = "Assets/Materials/Mist_" + id + ".mat";
            if (AssetDatabase.GetAssetPath(m) != path)
            {
                var local = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!local)
                {
                    local = new Material(m);
                    AssetDatabase.CreateAsset(local, path);
                }
                Undo.RecordObject(sprite, "Материал тумана уровня");
                sprite.sharedMaterial = local;
                PrefabUtility.RecordPrefabInstancePropertyModifications(sprite);
                m = local;
            }
            Undo.RecordObject(m, "Изменить туман");
            m.SetColor("_MistColor", top);
            m.SetColor("_BottomColor", bottom);
            m.SetFloat("_Density", density);
            m.SetFloat("_BottomBoost", boost);
            m.SetFloat("_BottomHeight", height);
            m.SetFloat("_NoiseScale", scale);
            m.SetFloat("_NoiseStrength", noise);
            m.SetFloat("_EdgeFade", edge);
            m.SetVector("_DriftSpeed", drift);
            EditorUtility.SetDirty(m);
            SceneView.RepaintAll();
        }

        private static void DrawDust(ParticleSystem ps)
        {
            EditorGUILayout.LabelField("Частицы · " + ps.name, EditorStyles.boldLabel);
            DrawEffectSwitch(ps.GetComponent<ParticleSystemRenderer>(), "Частицы включены");
            var main = ps.main;
            var emission = ps.emission;
            EditorGUI.BeginChangeCheck();
            float rate = Mathf.Max(0, EditorGUILayout.FloatField("Частота появления", emission.rateOverTimeMultiplier));
            float size = Mathf.Max(0, EditorGUILayout.FloatField("Размер", main.startSizeMultiplier));
            float speed = EditorGUILayout.FloatField("Скорость", main.startSpeedMultiplier);
            float life = Mathf.Max(0.01f, EditorGUILayout.FloatField("Время жизни", main.startLifetimeMultiplier));
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUI.BeginChangeCheck();
            Color color = EditorGUILayout.ColorField("Цвет частиц", main.startColor.color);
            bool recolor = EditorGUI.EndChangeCheck();
            if (changed || recolor)
            {
                Undo.RecordObject(ps, "Изменить частицы");
                if (changed)
                {
                    emission.rateOverTimeMultiplier = rate;
                    main.startSizeMultiplier = size;
                    main.startSpeedMultiplier = speed;
                    main.startLifetimeMultiplier = life;
                }
                if (recolor) main.startColor = color;
                PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
                EditorSceneManager.MarkSceneDirty(ps.gameObject.scene);
            }
            if (GUILayout.Button("Показать частицы в Scene") || changed || recolor)
            {
                ps.Simulate(Mathf.Clamp(life, 1, 15), false, true, false);
                SceneView.RepaintAll();
            }
        }

        private static void DrawEffectSwitch(Renderer renderer, string label)
        {
            if (!renderer) return;
            bool visible = renderer.enabled && renderer.gameObject.activeInHierarchy;
            if (EditorGUILayout.Toggle(label, visible) == visible) return;
            SetEffectVisible(renderer, !visible);
        }

        internal static void SetEffectVisible(Renderer renderer, bool visible)
        {
            var obj = renderer.gameObject;
            var group = obj.transform.parent;
            if (visible && group && group.name == "PrologueDepthMist" && !group.gameObject.activeSelf)
            {
                // Waking the shared prefab must not switch on its other effect.
                foreach (var sibling in group.GetComponentsInChildren<Renderer>(true))
                    if (sibling != renderer && sibling.enabled)
                    {
                        Undo.RecordObject(sibling, "Видимость атмосферы");
                        sibling.enabled = false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(sibling);
                    }
                Undo.RecordObject(group.gameObject, "Включить атмосферу");
                group.gameObject.SetActive(true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(group.gameObject);
            }
            if (visible && !obj.activeSelf)
            {
                Undo.RecordObject(obj, "Включить эффект");
                obj.SetActive(true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
            }
            Undo.RecordObject(renderer, "Видимость эффекта");
            renderer.enabled = visible;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            EditorSceneManager.MarkSceneDirty(obj.scene);
            SceneView.RepaintAll();
        }
        private static Color Tint(string label, Color color) =>
            EditorGUILayout.ColorField(new GUIContent(label), color, true, false, true);

        private static void Field(SerializedObject source, string property, string label) =>
            EditorGUILayout.PropertyField(source.FindProperty(property), new GUIContent(label));

        private static void SetTint(Tilemap map, Color tint)
        {
            Undo.RecordObject(map, "Палитра тайлов");
            tint.a = map.color.a;
            map.color = tint;
            PrefabUtility.RecordPrefabInstancePropertyModifications(map);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            SceneView.RepaintAll();
        }
    }
}


