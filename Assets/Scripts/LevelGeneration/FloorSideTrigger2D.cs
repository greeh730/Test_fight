using Combat.Player;
using UnityEngine;

namespace Combat.Environment
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class FloorSideTrigger2D : MonoBehaviour
    {
        private enum FloorSide
        {
            [InspectorName("Снизу")] Bottom,
            [InspectorName("Справа")] Right,
            [InspectorName("Сверху")] Top,
            [InspectorName("Слева")] Left
        }

        [SerializeField] private LevelRotationTrigger2D rotationController;
        [InspectorName("Куда повернуть пол")]
        [SerializeField] private FloorSide floorSide = FloorSide.Right;
        [InspectorName("Активна при положении пола")]
        [SerializeField] private FloorSide sourceSide;
        private bool armed;
        private BoxCollider2D zone;

        private void Reset()
        {
            GetComponent<BoxCollider2D>().isTrigger = true;
            rotationController = GetComponentInParent<LevelRotationTrigger2D>() ??
                FindAnyObjectByType<LevelRotationTrigger2D>();
        }

        private void Awake() => zone = GetComponent<BoxCollider2D>();

        private void FixedUpdate()
        {
            if (!MatchesPlane())
            {
                armed = false;
                return;
            }
            if (armed) return;

            // Arm only after the destination zone is completely clear of the player.
            var hits = new System.Collections.Generic.List<Collider2D>();
            zone.Overlap(ContactFilter2D.noFilter, hits);
            foreach (var hit in hits)
                if (hit.GetComponentInParent<PlayerController2D>()) return;
            armed = true;
        }

        private bool MatchesPlane() => rotationController && !rotationController.IsRotating &&
            sourceSide != floorSide &&
            Mathf.Abs(Mathf.DeltaAngle(rotationController.MapAngle, -90f * (int)sourceSide)) < 0.1f;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!armed || !MatchesPlane() || Time.timeScale <= 0f) return;
            var player = other.GetComponentInParent<PlayerController2D>();
            var body = other.attachedRigidbody;
            if (!player || !body || body.linearVelocity.y >= 0f) return;
            armed = false;
            rotationController.Rotate(player, Mathf.DeltaAngle(rotationController.MapAngle, -90f * (int)floorSide));
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = sourceSide == FloorSide.Bottom ? Color.cyan : Color.yellow;
            Gizmos.DrawWireCube(box.offset, box.size);
            Gizmos.matrix = Matrix4x4.identity;
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.TransformPoint(box.offset), name);
#endif
        }
    }
}