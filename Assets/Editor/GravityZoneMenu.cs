using Combat.Environment;
using UnityEditor;
using UnityEngine;

internal static class GravityZoneMenu
{
    [MenuItem("GameObject/2D Object/Зона поворота гравитации", false, 20)]
    private static void Create()
    {
        var parent = Selection.activeTransform;
        if (!parent || EditorUtility.IsPersistent(parent)) parent = null;
        var grid = parent ? parent.GetComponentInParent<Grid>() : Object.FindAnyObjectByType<Grid>();
        var zone = new GameObject("Зона поворота гравитации");
        Undo.RegisterCreatedObjectUndo(zone, "Создать зону поворота");
        if (grid) Undo.SetTransformParent(zone.transform, grid.transform, "Поместить зону на Grid");
        var view = SceneView.lastActiveSceneView;
        var position = view ? view.pivot : Vector3.zero;
        zone.transform.position = new Vector3(position.x, position.y, grid ? grid.transform.position.z : 0f);
        CreateSensor(zone.transform, "Вход", Vector2.zero, new Vector2(2, 0.5f), 0, 1);
        CreateSensor(zone.transform, "Возврат", new Vector2(1, -2), new Vector2(0.5f, 2), 1, 0);
        Selection.activeGameObject = zone;
    }

    private static void CreateSensor(Transform parent, string label, Vector2 offset, Vector2 size, int from, int to)
    {
        var zone = new GameObject(label);
        Undo.RegisterCreatedObjectUndo(zone, label);
        Undo.SetTransformParent(zone.transform, parent, label);
        zone.transform.localPosition = offset;
        var box = Undo.AddComponent<BoxCollider2D>(zone);
        box.size = size;
        box.isTrigger = true;
        var settings = new SerializedObject(Undo.AddComponent<FloorSideTrigger2D>(zone));
        settings.FindProperty("sourceSide").enumValueIndex = from;
        settings.FindProperty("floorSide").enumValueIndex = to;
        settings.ApplyModifiedProperties();
    }
}
