using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(FocusUI))]
internal sealed class FocusUIEditor : Editor
{
    private FocusLiquidSimulation preview;
    private int fill = 250;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Предпросмотр ячеек", EditorStyles.boldLabel);
        fill = EditorGUILayout.IntSlider("Заполнение", fill, 0, 600);
        preview ??= new FocusLiquidSimulation();
        preview.PouringColor = serializedObject.FindProperty("pouringLiquidColor").colorValue;
        preview.ReadyCellColor = serializedObject.FindProperty("readyCellColor").colorValue;
        preview.FrameColor = serializedObject.FindProperty("frameColor").colorValue;
        preview.EmptyChamberColor = serializedObject.FindProperty("emptyChamberColor").colorValue;
        preview.SnapToLogicalUnits(fill, 100f);
        preview.StepAndRender(1f / 30f);
        var area = GUILayoutUtility.GetRect(64f, 245f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(area, new Color(0.14f, 0.15f, 0.17f));
        GUI.DrawTexture(area, preview.Texture, ScaleMode.ScaleToFit, true);
    }

    private void OnDisable()
    {
        preview?.Dispose();
        preview = null;
    }
}
