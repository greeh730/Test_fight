using Combat.Player;
using UnityEngine;

namespace Combat.Environment
{
    [RequireComponent(typeof(LevelRotationTrigger2D))]
    public sealed class VisualTestRotationPanel : MonoBehaviour
    {
        [SerializeField] private PlayerController2D player;
        private LevelRotationTrigger2D rotationController;

        private void Awake() => rotationController = GetComponent<LevelRotationTrigger2D>();

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(Screen.width - 232, 12, 220, 104), GUI.skin.box);
            GUILayout.Label("Поворот уровня");
            bool previouslyEnabled = GUI.enabled;
            GUI.enabled = previouslyEnabled && player != null && !rotationController.IsRotating && Time.timeScale > 0f;
            DrawRow(90);
            DrawRow(180);
            GUI.enabled = previouslyEnabled;
            GUILayout.EndArea();
        }

        private void DrawRow(int degrees)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Влево {degrees}°")) rotationController.Rotate(player, degrees);
            if (GUILayout.Button($"Вправо {degrees}°")) rotationController.Rotate(player, -degrees);
            GUILayout.EndHorizontal();
        }
    }
}
