using Combat.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class StoryTriggerZoneWindow : EditorWindow
{
    private string zoneName = "Обучение — бочки";
    private Vector2 size = new Vector2(3f, 4f);
    private bool placing;
    private static readonly Color Outline = new Color(1f, 0.72f, 0.16f);

    [MenuItem("Tools/Сюжет/Триггерные зоны")]
    private static void Open() => GetWindow<StoryTriggerZoneWindow>("Триггерные зоны");

    private void OnEnable() => SceneView.duringSceneGui += DrawPlacement;

    private void OnDisable()
    {
        SceneView.duringSceneGui -= DrawPlacement;
        placing = false;
        SceneView.RepaintAll();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Сцена", SceneManager.GetActiveScene().name);
        zoneName = EditorGUILayout.TextField("Название зоны", zoneName);
        size = EditorGUILayout.Vector2Field("Размер зоны", size);
        using (new EditorGUI.DisabledScope(!placing && !CanPlace()))
        {
            if (GUILayout.Button(placing ? "Отменить размещение" : "Разместить в сцене"))
            {
                placing = !placing;
                SceneView.RepaintAll();
            }
        }
        if (placing)
            EditorGUILayout.HelpBox("Щёлкните в окне Scene, чтобы поставить центр зоны. Esc — отмена.", MessageType.Info);
    }

    private bool CanPlace() =>
        !EditorApplication.isPlayingOrWillChangePlaymode && PrefabStageUtility.GetCurrentPrefabStage() == null &&
        !string.IsNullOrWhiteSpace(zoneName) && size.x > 0f && size.y > 0f;

    private void DrawPlacement(SceneView view)
    {
        if (!placing) return;
        Event input = Event.current;
        if (!CanPlace() || (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape))
        {
            if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape) input.Use();
            FinishPlacement();
            return;
        }
        if (input.alt) return;
        Ray ray = HandleUtility.GUIPointToWorldRay(input.mousePosition);
        if (!new Plane(Vector3.forward, Vector3.zero).Raycast(ray, out float distance)) return;
        Vector3 center = ray.GetPoint(distance);
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (input.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
        if (input.type == EventType.MouseMove) view.Repaint();
        if (input.type == EventType.Repaint) DrawBox(Matrix4x4.identity, center, size, zoneName);
        if (input.type != EventType.MouseDown || input.button != 0) return;

        var zone = new GameObject(zoneName.Trim());
        zone.transform.position = center;
        var box = zone.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = size;
        zone.AddComponent<TutorialTriggerZone>();
        Undo.RegisterCreatedObjectUndo(zone, "Создать триггерную зону");
        EditorSceneManager.MarkSceneDirty(zone.scene);
        Selection.activeGameObject = zone;
        input.Use();
        FinishPlacement();
    }

    private void FinishPlacement()
    {
        placing = false;
        Repaint();
        SceneView.RepaintAll();
    }

    [InitializeOnLoadMethod]
    private static void RegisterSelectionOutline()
    {
        SceneView.duringSceneGui += DrawSelectedBoxes;
    }

    private static void DrawSelectedBoxes(SceneView view)
    {
        if (Event.current.type != EventType.Repaint) return;
        foreach (var selected in Selection.gameObjects)
        {
            foreach (var box in selected.GetComponents<BoxCollider2D>())
            {
                Vector2 half = box.size * 0.5f;
                Vector2 center = box.offset;
                Vector3[] corners =
                {
                    center + new Vector2(-half.x, -half.y),
                    center + new Vector2(-half.x, half.y),
                    center + half,
                    center + new Vector2(half.x, -half.y)
                };
                using (new Handles.DrawingScope(Color.white, box.transform.localToWorldMatrix))
                {
                    Handles.DrawSolidRectangleWithOutline(corners, new Color(1f, 0.72f, 0.16f, 0.15f), Color.clear);
                    Handles.color = Outline;
                    Handles.DrawAAPolyLine(4f, corners[0], corners[1], corners[2], corners[3], corners[0]);
                }
            }
        }
    }

    [DrawGizmo(GizmoType.Selected)]
    private static void DrawSelectedGameBox(BoxCollider2D box, GizmoType _)
    {
        if (Camera.current == null || Camera.current.cameraType != CameraType.Game) return;
        Gizmos.matrix = box.transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.72f, 0.16f, 0.15f);
        Gizmos.DrawCube(box.offset, box.size);
        Gizmos.color = Outline;
        Gizmos.DrawWireCube(box.offset, box.size);
    }

    [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
    private static void DrawZone(TutorialTriggerZone zone, GizmoType _)
    {
        if (zone.TryGetComponent(out BoxCollider2D box))
            DrawBox(zone.transform.localToWorldMatrix, box.offset, box.size, zone.ZoneId);
    }

    private static void DrawBox(Matrix4x4 matrix, Vector3 center, Vector2 dimensions, string label)
    {
        using (new Handles.DrawingScope(Outline, matrix))
        {
            Handles.DrawWireCube(center, new Vector3(dimensions.x, dimensions.y, 0f));
            Handles.Label(center + Vector3.up * (dimensions.y * 0.5f), label);
        }
    }
}
