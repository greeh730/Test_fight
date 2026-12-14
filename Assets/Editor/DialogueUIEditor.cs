using Combat.Dialogue;
using UnityEditor;
using UnityEngine;

namespace Combat.Editor
{
    [CustomEditor(typeof(DialogueUI))]
    public class DialogueUIEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var ui = (DialogueUI)target;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Превью стилей рамки (Scene / Game View)", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Враги (Подземелье)", GUILayout.Height(28)))
            {
                ui.EditorPreviewVova();
            }
            if (GUILayout.Button("Драматург (Тёмная Архе)", GUILayout.Height(28)))
            {
                ui.EditorPreviewDramaturg();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Роберт (Аномалия)", GUILayout.Height(28)))
            {
                ui.EditorPreviewRobert();
            }
            if (GUILayout.Button("Скрыть превью", GUILayout.Height(28)))
            {
                ui.EditorHidePreview();
            }
            EditorGUILayout.EndHorizontal();

            Transform win = ui.transform.Find("DialogueWindow");
            if (win != null && GUILayout.Button("Выбрать DialogueWindow (настройки рамки и VFX)"))
            {
                Selection.activeGameObject = win.gameObject;
            }

            EditorGUILayout.HelpBox(
                "Превью живое: в режиме редактирования работают падающий дым, молнии и нити Роберта. " +
                "После просмотра нажмите «Скрыть превью» (в Play Mode окно скрывается само).",
                MessageType.None);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(6);
            DrawDefaultInspector();
        }
    }
}
