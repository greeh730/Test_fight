using Combat.Player;
using UnityEngine;

namespace Combat.Props
{
    public sealed class SpikeTileHazard : MonoBehaviour
    {
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.isTrigger || !other.attachedRigidbody) return;
            if (other.attachedRigidbody.TryGetComponent<PlayerHealth2D>(out var player))
                player.Die();
        }
    }
}
