using Combat.Player;
using Fencing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

internal sealed class IvoHitboxWindow : EditorWindow
{
    private static readonly AttackDirection[] RightZones =
        { AttackDirection.UpRight, AttackDirection.Right, AttackDirection.DownRight };
    private static readonly AttackDirection[] LeftZones =
        { AttackDirection.UpLeft, AttackDirection.Left, AttackDirection.DownLeft };
    private static readonly string[] Heights = { "headHeight", "bodyHeight", "legsHeight" };
    private static readonly string[] ZoneNames = { "Верх", "Центр", "Низ" };
    private static readonly Color[] ZoneColors = { Color.cyan, new Color(0.35f, 0.65f, 1f), new Color(1f, 0.65f, 0.2f) };

    [SerializeField] private PlayerController2D player;
    private int zone;

    [MenuItem("Tools/Хитбоксы Иво")]
    private static void Open() => GetWindow<IvoHitboxWindow>("Хитбоксы Иво");

    private void OnEnable() => SceneView.duringSceneGui += DrawScene;

    private void OnDisable()
    {
        SceneView.duringSceneGui -= DrawScene;
        SceneView.RepaintAll();
    }

    private void OnGUI()
    {
        if (!player)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) player = stage.prefabContentsRoot.GetComponentInChildren<PlayerController2D>(true);
            else player = FindAnyObjectByType<PlayerController2D>(FindObjectsInactive.Include);
        }

        player = (PlayerController2D)EditorGUILayout.ObjectField("Иво", player, typeof(PlayerController2D), true);
        if (GUILayout.Button("Открыть префаб Иво"))
        {
            var stage = PrefabStageUtility.OpenPrefab("Assets/Prefabs/Characters/Player.prefab");
            if (stage != null) player = stage.prefabContentsRoot.GetComponent<PlayerController2D>();
            SceneView.RepaintAll();
            return;
        }

        if (!player) return;
        if (EditorUtility.IsPersistent(player))
        {
            EditorGUILayout.HelpBox("Открой префаб в Prefab Mode для редактирования.", MessageType.Info);
            return;
        }

        if (GUILayout.Button("Показать Иво в Scene View"))
        {
            Selection.activeGameObject = player.gameObject;
            if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.FrameSelected();
        }

        EditorGUI.BeginChangeCheck();
        var capsule = player.GetComponent<CapsuleCollider2D>();
        if (capsule)
        {
            EditorGUILayout.LabelField("Коллайдер тела", EditorStyles.boldLabel);
            var body = new SerializedObject(capsule);
            Draw(body, "m_Offset", "Смещение");
            Draw(body, "m_Size", "Размер");
            body.ApplyModifiedProperties();
            if (GUILayout.Button("Выбрать тело для Edit Collider"))
                Selection.activeGameObject = player.gameObject;
        }

        var hitbox = player.GetComponentInChildren<SwordHitbox>(true);
        if (hitbox)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Удары мечом", EditorStyles.boldLabel);
            zone = GUILayout.Toolbar(zone, ZoneNames);
            var fields = new SerializedObject(hitbox);
            Draw(fields, Heights[zone], "Высота зоны");
            Draw(fields, "horizontalReach", "Вылет");
            Draw(fields, "playerBodyEdge", "Край тела");
            Draw(fields, "boxSize", "Размер прямоугольников");
            fields.ApplyModifiedProperties();
            EditorGUILayout.HelpBox("Круг у выбранной зоны задаёт высоту, квадраты — ширину и высоту прямоугольника. Левая и правая стороны зеркальны. Размер общий для шести зон.", MessageType.Info);
        }
        if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
    }

    private static void Draw(SerializedObject settings, string field, string label)
    {
        var property = settings.FindProperty(field);
        if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(label));
    }

    private void DrawScene(SceneView view)
    {
        if (!player || EditorUtility.IsPersistent(player)) return;
        var hitbox = player.GetComponentInChildren<SwordHitbox>(true);
        if (!hitbox) return;

        using (new Handles.DrawingScope(Color.white, Matrix4x4.identity))
        {
            for (int i = 0; i < ZoneNames.Length; i++)
            {
                Handles.color = ZoneColors[i];
                DrawBox(hitbox, LeftZones[i]);
                DrawBox(hitbox, RightZones[i]);
            }

            Handles.color = ZoneColors[zone];
            Vector3 center = hitbox.transform.position + (Vector3)hitbox.GetAttackZoneOffset(RightZones[zone]);
            Vector2 size = hitbox.BoxSize;
            Vector3 right = center + Vector3.right * size.x * 0.5f;
            Vector3 top = center + Vector3.up * size.y * 0.5f;
            float handleSize = HandleUtility.GetHandleSize(center) * 0.06f;

            EditorGUI.BeginChangeCheck();
            Vector3 movedCenter = Handles.Slider(center, Vector3.up, handleSize, Handles.DotHandleCap, 0f);
            Vector3 movedRight = Handles.Slider(right, Vector3.right, handleSize, Handles.RectangleHandleCap, 0f);
            Vector3 movedTop = Handles.Slider(top, Vector3.up, handleSize, Handles.RectangleHandleCap, 0f);
            if (!EditorGUI.EndChangeCheck()) return;

            var settings = new SerializedObject(hitbox);
            settings.FindProperty(Heights[zone]).floatValue = movedCenter.y - hitbox.transform.position.y;
            settings.FindProperty("boxSize").vector2Value = new Vector2(
                Mathf.Max(0.05f, 2f * (movedRight.x - center.x)),
                Mathf.Max(0.05f, 2f * (movedTop.y - center.y)));
            settings.ApplyModifiedProperties();
            Repaint();
        }
    }

    private static void DrawBox(SwordHitbox hitbox, AttackDirection direction)
    {
        Vector3 center = hitbox.transform.position + (Vector3)hitbox.GetAttackZoneOffset(direction);
        Handles.DrawWireCube(center, new Vector3(hitbox.BoxSize.x, hitbox.BoxSize.y, 0f));
    }
}
