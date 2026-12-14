using Combat.Cameras;
using UnityEditor;
using UnityEngine;

namespace TestFight.Editor
{
    [CustomEditor(typeof(CameraVisualFilterController))]
    public class CameraVisualFilterControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var ctrl = (CameraVisualFilterController)target;

            EditorGUILayout.LabelField("Быстрые пресеты фильтров камеры", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Пролог"))
            {
                Undo.RecordObject(ctrl, "Apply Prologue Filter Preset");
                ctrl.ApplyPreset(VisualFilterPreset.PrologueColdDungeon);
            }
            if (GUILayout.Button("Магазин"))
            {
                Undo.RecordObject(ctrl, "Apply Shop Filter Preset");
                ctrl.ApplyPreset(VisualFilterPreset.WarmShopSanctuary);
            }
            if (GUILayout.Button("Босс"))
            {
                Undo.RecordObject(ctrl, "Apply Boss Filter Preset");
                ctrl.ApplyPreset(VisualFilterPreset.DramaticBoss);
            }
            if (GUILayout.Button("Сброс (Raw)"))
            {
                Undo.RecordObject(ctrl, "Apply Raw Neutral Filter Preset");
                ctrl.ApplyPreset(VisualFilterPreset.RawNeutral);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            DrawDefaultInspector();
        }
    }
}
