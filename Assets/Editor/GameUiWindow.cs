using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal sealed class GameUiWindow : EditorWindow
{
    private static readonly string[] PrefabPaths =
    {
        "Assets/Prefabs/UI/CombatCanvas.prefab",
        "Assets/Prefabs/UI/DialogueCanvas.prefab",
        "Assets/Prefabs/UI/GameCursorCanvas.prefab",
        "Assets/Prefabs/Managers/CombatSettingsManager.prefab"
    };

    private readonly List<Canvas> canvases = new List<Canvas>();
    private Vector2 scroll;
    private string filter = "";

    [MenuItem("Tools/Интерфейс игры")]
    private static void Open() => GetWindow<GameUiWindow>("Интерфейс игры");

    private void OnEnable() => EditorApplication.hierarchyChanged += Repaint;
    private void OnDisable() => EditorApplication.hierarchyChanged -= Repaint;

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Общие префабы", EditorStyles.boldLabel);
        foreach (string path in PrefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab && GUILayout.Button(prefab.name))
                PrefabStageUtility.OpenPrefab(path);
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Элементы открытой сцены или префаба", EditorStyles.boldLabel);
        filter = EditorGUILayout.TextField("Поиск по имени", filter);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        try
        {
            canvases.Clear();
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
                canvases.AddRange(stage.prefabContentsRoot.GetComponentsInChildren<Canvas>(true));
            else
                foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (canvas.gameObject.scene.IsValid()) canvases.Add(canvas);

            if (canvases.Count == 0)
                EditorGUILayout.HelpBox("Здесь пока нет Canvas. Открой общий префаб выше.", MessageType.Info);
            foreach (var canvas in canvases)
            {
                if (canvas.transform.parent && canvas.transform.parent.GetComponentInParent<Canvas>(true)) continue;
                EditorGUILayout.LabelField(canvas.name, EditorStyles.boldLabel);
                foreach (var rect in canvas.GetComponentsInChildren<RectTransform>(true))
                {
                    if (rect.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!GUILayout.Button(rect.gameObject.activeInHierarchy ? rect.name : rect.name + " (скрыт)")) continue;
                    Selection.activeGameObject = rect.gameObject;
                    EditorGUIUtility.PingObject(rect.gameObject);
                    if (SceneView.lastActiveSceneView)
                        SceneView.lastActiveSceneView.FrameSelected();
                }
            }
        }
        finally
        {
            EditorGUILayout.EndScrollView();
        }
    }
}
