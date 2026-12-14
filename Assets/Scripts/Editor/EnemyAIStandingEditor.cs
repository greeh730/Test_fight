using Combat;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(EnemyAIController2D), true)]
internal sealed class EnemyAIStandingEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var enemy = (EnemyAIController2D)target;
        if (GUILayout.Button(enemy.KeepStanding ? "Включить ИИ" : "Выключить ИИ · стоять на месте"))
        {
            Undo.RecordObject(enemy, "Переключить ИИ врага");
            enemy.KeepStanding = !enemy.KeepStanding;
            PrefabUtility.RecordPrefabInstancePropertyModifications(enemy);
        }
        DrawDefaultInspector();
    }
}
