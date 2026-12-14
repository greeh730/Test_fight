using Combat.Cameras;
using Combat.Environment;
using Combat.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TestFight.Editor
{
    [InitializeOnLoad]
    internal static class LevelMannequinPreview
    {
        internal static Camera View { get; private set; }
        private static GameObject dummy;
        private static Camera source;
        private static Light2D aura;
        private static CameraFollow2D follow;
        private static LevelLightingPool pool;
        private static bool restoreDarkening;

        static LevelMannequinPreview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) Stop();
            };
            EditorSceneManager.activeSceneChangedInEditMode += (_, __) => Stop();
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
        }

        internal static void Toggle()
        {
            if (View) { Stop(); return; }
            var scene = SceneManager.GetActiveScene();
            PlayerBreathingGlow2D player = null;
            source = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!player) player = root.GetComponentInChildren<PlayerBreathingGlow2D>(true);
                foreach (var cam in root.GetComponentsInChildren<Camera>(true))
                    if (cam.CompareTag("MainCamera")) source = cam;
            }
            if (!player || !source)
            {
                EditorUtility.DisplayDialog("Финальный визуал", "На уровне нужны Иво и основная камера.", "ОК");
                return;
            }

            dummy = new GameObject("Манекен Иво");
            dummy.hideFlags = HideFlags.DontSave;
            dummy.transform.SetPositionAndRotation(player.transform.position, player.transform.rotation);
            dummy.transform.localScale = player.transform.lossyScale;
            var sprite = dummy.AddComponent<SpriteRenderer>();
            EditorUtility.CopySerialized(player.GetComponent<SpriteRenderer>(), sprite);
            var face = player.transform.Find("Face");
            if (face && face.TryGetComponent<SpriteRenderer>(out var faceSprite))
            {
                var copy = Child("Лицо", face, player.transform);
                EditorUtility.CopySerialized(faceSprite, copy.AddComponent<SpriteRenderer>());
            }
            if (player.AuraLight)
            {
                var copy = Child("Свет Иво", player.AuraLight.transform, player.transform);
                aura = copy.AddComponent<Light2D>();
                EditorUtility.CopySerialized(player.AuraLight, aura);
            }
            pool = System.Array.Find(Resources.LoadAll<LevelLightingPool>(LevelLightingPool.Directory),
                item => item.scenePaths.Contains(scene.path));
            var go = new GameObject("Камера просмотра уровня");
            go.hideFlags = HideFlags.HideAndDontSave;
            View = go.AddComponent<Camera>();
            View.CopyFrom(source);
            if (source.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                EditorUtility.CopySerialized(data, View.GetUniversalAdditionalCameraData());
            View.depth = source.depth + 1;
            follow = source.GetComponent<CameraFollow2D>();
            if (source.TryGetComponent<IvoVisibility>(out var visibility))
                visibility.CreateOverlay(View, dummy.transform);
            restoreDarkening = LevelDarkeningToggle.IsDarkeningDisabled;
            if (restoreDarkening) LevelDarkeningToggle.SetDarkeningDisabled(false);
            Selection.activeGameObject = dummy;
            UnityEditor.Tools.current = Tool.Move;
            SceneView.lastActiveSceneView?.FrameSelected();
            EditorApplication.update += Tick;
            Tick();
        }

        private static GameObject Child(string name, Transform original, Transform player)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(dummy.transform, false);
            go.transform.localPosition = player.InverseTransformPoint(original.position);
            go.transform.localRotation = Quaternion.Inverse(player.rotation) * original.rotation;
            go.transform.localScale = original.localScale;
            return go;
        }

        private static void Tick()
        {
            if (!dummy || !source || !View) { Stop(); return; }
            Vector3 pos = dummy.transform.position;
            if (follow) pos += (Vector3)follow.Offset;
            pos.z = source.transform.position.z;
            View.transform.SetPositionAndRotation(pos, source.transform.rotation);
            View.backgroundColor = source.backgroundColor;
            if (aura && pool) pool.ivo.Apply(aura);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        private static void Stop()
        {
            EditorApplication.update -= Tick;
            if (View) Object.DestroyImmediate(View.gameObject);
            if (dummy) Object.DestroyImmediate(dummy);
            View = null;
            if (restoreDarkening) LevelDarkeningToggle.SetDarkeningDisabled(true);
            restoreDarkening = false;
            SceneView.RepaintAll();
        }
    }
}
