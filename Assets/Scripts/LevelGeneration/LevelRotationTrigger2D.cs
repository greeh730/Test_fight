using Combat.Player;
using Combat.Tutorial;
using Combat.UI;
using UnityEngine;

namespace Combat.Environment
{
    [DisallowMultipleComponent]
    public sealed class LevelRotationTrigger2D : MonoBehaviour
    {
        [Tooltip("Корневые объекты уровня. Дочерние объекты поворачиваются вместе с ними.")]
        [SerializeField] private Transform[] scenery;
        [Tooltip("Положительный угол — против часовой стрелки, отрицательный — по часовой.")]
        [SerializeField] private float angle = 180f;
        [Min(0.01f)] [SerializeField] private float duration = 1.5f;
        [Tooltip("Если не задан, центр поворота находится в центре игрока.")]
        [SerializeField] private Transform pivot;

        private struct Pose
        {
            public Transform target;
            public Vector3 position;
            public Vector3 centerOffset;
            public Quaternion rotation;
            public bool upright;
        }

        private Pose[] poses;
        private Vector3 center;
        private float elapsed;
        private float activeAngle;
        public bool IsRotating => poses != null;
        public float MapAngle { get; private set; }
        private float previousTimeScale;
        private bool previousPauseBlock;

        private void OnEnable()
        {
            if (TryGetComponent<TutorialTriggerZone>(out var zone)) zone.OnPlayerEntered += Begin;
        }

        private void OnDisable()
        {
            if (TryGetComponent<TutorialTriggerZone>(out var zone)) zone.OnPlayerEntered -= Begin;
            if (poses != null) Finish();
        }

        private void Begin(PlayerController2D player) => Rotate(player, angle);

        public void Rotate(PlayerController2D player, float degrees)
        {
            if (player == null || poses != null || Time.timeScale <= 0f || scenery == null || scenery.Length == 0) return;
            activeAngle = degrees;
            var body = player.GetComponent<Rigidbody2D>();
            center = pivot != null ? pivot.position : body != null ? (Vector3)body.worldCenterOfMass : player.transform.position;
            var targets = new System.Collections.Generic.List<Pose>();
            foreach (var root in scenery)
                if (root != null) targets.Add(Capture(root, false));
            foreach (var enemy in FindObjectsByType<EnemyAIController2D>(FindObjectsInactive.Include))
                if (enemy.gameObject.scene == gameObject.scene) targets.Add(Capture(enemy.transform, true));
            targets.Add(Capture(player.transform, true));
            poses = targets.ToArray();
            elapsed = 0f;
            previousTimeScale = Time.timeScale;
            previousPauseBlock = PauseMenuController.SuppressPauseInput;
            PauseMenuController.SuppressPauseInput = true;
            Time.timeScale = 0f;
        }

        private static Pose Capture(Transform target, bool upright)
        {
            var offset = Vector3.zero;
            if (upright && target.TryGetComponent<Rigidbody2D>(out var body))
                offset = (Vector3)body.worldCenterOfMass - target.position;
            return new Pose { target = target, position = target.position, centerOffset = offset,
                rotation = target.rotation, upright = upright };
        }

        private void Update()
        {
            if (poses == null) return;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= duration) Finish();
            else Apply(Mathf.SmoothStep(0f, 1f, elapsed / duration));
        }

        private void Apply(float progress)
        {
            var turn = Quaternion.AngleAxis(activeAngle * progress, Vector3.forward);
            foreach (var pose in poses)
            {
                if (pose.target == null) continue;
                pose.target.SetPositionAndRotation(center + turn * (pose.position + pose.centerOffset - center) - pose.centerOffset,
                    pose.upright ? pose.rotation : turn * pose.rotation);
            }
        }

        private void Finish()
        {
            Apply(1f);
            MapAngle = Mathf.Repeat(MapAngle + activeAngle, 360f);
            poses = null;
            Physics2D.SyncTransforms();
            Time.timeScale = previousTimeScale;
            PauseMenuController.SuppressPauseInput = previousPauseBlock;
            foreach (var graph in FindObjectsByType<Navigation.PlatformNavGraph2D>(FindObjectsInactive.Exclude))
                if (graph.gameObject.scene == gameObject.scene) graph.BuildNavGraph();
        }
    }
}
