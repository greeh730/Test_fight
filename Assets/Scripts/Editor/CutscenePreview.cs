#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Combat.Cutscene;

namespace TestFight.Editor
{
    [InitializeOnLoad]
    internal static class CutscenePreview
    {
        private const string ActiveKey = "CutscenePreview.Active";
        private const string TargetKey = "CutscenePreview.Target";
        private const string SceneKey = "CutscenePreview.Scene";
        private const string HierarchyKey = "CutscenePreview.Hierarchy";
        private const string StartSceneKey = "CutscenePreview.PreviousStartScene";
        private const string StepKey = "CutscenePreview.Step";

        static CutscenePreview()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        internal static bool IsActive => SessionState.GetBool(ActiveKey, false);

        internal static void Start(CutsceneTrigger2D trigger, int step = -1)
        {
            if (!trigger || !trigger.isActiveAndEnabled || !trigger.gameObject.scene.isLoaded)
            {
                EditorUtility.DisplayDialog("Предпросмотр катсцены", "Включи триггер в открытой сцене.", "ОК");
                return;
            }

            var path = new Stack<int>();
            for (Transform current = trigger.transform; current != null; current = current.parent)
                path.Push(current.GetSiblingIndex());

            Scene scene = trigger.gameObject.scene;
            SessionState.SetString(SceneKey, string.IsNullOrEmpty(scene.path) ? scene.name : scene.path);
            SessionState.SetString(HierarchyKey, string.Join("/", path));
            SessionState.SetString(TargetKey, GlobalObjectId.GetGlobalObjectIdSlow(trigger).ToString());
            var previousStartScene = EditorSceneManager.playModeStartScene;
            SessionState.SetString(StartSceneKey, previousStartScene ? AssetDatabase.GetAssetPath(previousStartScene) : "");
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(StepKey, step);

            // Enter Play Mode with the currently loaded scenes and their current edits.
            EditorSceneManager.playModeStartScene = null;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!IsActive) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
                EditorApplication.delayCall += RunSelectedCutscene;
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                string previous = SessionState.GetString(StartSceneKey, "");
                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous)
                    ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
                SessionState.EraseBool(ActiveKey);
                SessionState.EraseString(TargetKey);
                SessionState.EraseString(SceneKey);
                SessionState.EraseString(HierarchyKey);
                SessionState.EraseString(StartSceneKey);
                SessionState.EraseInt(StepKey);
            }
        }

        private static void RunSelectedCutscene()
        {
            if (!IsActive || !EditorApplication.isPlaying) return;
            CutsceneTrigger2D trigger = null;
            if (GlobalObjectId.TryParse(SessionState.GetString(TargetKey, ""), out var id))
                trigger = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as CutsceneTrigger2D;
            if (trigger == null) trigger = ResolveHierarchy();

            if (trigger == null || !trigger.isActiveAndEnabled)
            {
                Debug.LogWarning("Предпросмотр катсцены. Выбранный триггер не найден в запущенной сцене.");
                EditorApplication.isPlaying = false;
                return;
            }

            EditorApplication.ExecuteMenuItem("Window/General/Game");
            PlacePreviewPlayer(trigger);
            trigger.PlayCutscene();
        }

        private static void PlacePreviewPlayer(CutsceneTrigger2D trigger)
        {
            foreach (var root in trigger.gameObject.scene.GetRootGameObjects())
            {
                var player = root.GetComponentInChildren<Combat.Player.PlayerController2D>(true);
                if (!player) continue;
                var zone = trigger.GetComponent<Collider2D>();
                Vector3 start = zone ? zone.bounds.center : trigger.transform.position;
                var move = trigger.steps.Find(step => step != null && step.stepType == CutsceneStepType.MoveActor &&
                    (step.usePlayerAsActor || step.actor == player.transform));
                float destinationX = move == null ? start.x :
                    (move.moveTargetPoint ? move.moveTargetPoint.position.x : move.moveFallbackPos.x);
                if (zone) start.x = destinationX < start.x ? zone.bounds.max.x : zone.bounds.min.x;
                start.z = player.transform.position.z;
                player.transform.position = start;
                player.gameObject.SetActive(true);
                if (player.TryGetComponent<Rigidbody2D>(out var body))
                {
                    body.position = start;
                    if (body.bodyType != RigidbodyType2D.Static) body.linearVelocity = Vector2.zero;
                }
                Physics2D.SyncTransforms();
                return;
            }
        }
        private static CutsceneTrigger2D ResolveHierarchy()
        {
            string key = SessionState.GetString(SceneKey, "");
            Scene scene = SceneManager.GetSceneByPath(key);
            if (!scene.IsValid()) scene = SceneManager.GetSceneByName(key);
            if (!scene.isLoaded) return null;

            string[] indices = SessionState.GetString(HierarchyKey, "").Split('/');
            var roots = scene.GetRootGameObjects();
            if (!int.TryParse(indices[0], out int rootIndex) || rootIndex >= roots.Length) return null;
            Transform current = roots[rootIndex].transform;
            for (int i = 1; i < indices.Length; i++)
            {
                if (!int.TryParse(indices[i], out int childIndex) || childIndex >= current.childCount) return null;
                current = current.GetChild(childIndex);
            }
            return current.GetComponent<CutsceneTrigger2D>();
        }
    }
}
#endif

