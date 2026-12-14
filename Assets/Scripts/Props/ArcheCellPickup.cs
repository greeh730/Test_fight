using System.Collections.Generic;
using Combat.Player;
using UnityEngine;

namespace Combat.Props
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class ArcheCellPickup : MonoBehaviour
    {
        private static readonly HashSet<string> Collected = new();
        [SerializeField] private string pickupId;
        private string key;

        public static int UnlockedCapacity => Mathf.Min(1 + Collected.Count, FocusLiquidSimulation.MaxSupportedCells);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCollection() => Collected.Clear();

        public static string[] GetCollectedCells()
        {
            var cells = new string[Collected.Count];
            Collected.CopyTo(cells);
            return cells;
        }

        public static void RestoreCollectedCells(string[] cells)
        {
            Collected.Clear();
            if (cells != null) Collected.UnionWith(cells);
            FocusManager.Instance.SetMaxCells(UnlockedCapacity);
            foreach (var pickup in FindObjectsByType<ArcheCellPickup>(FindObjectsInactive.Include))
                if (!string.IsNullOrEmpty(pickup.key)) pickup.gameObject.SetActive(!Collected.Contains(pickup.key));
        }

        private void Awake()
        {
            key = gameObject.scene.path + ":" + (string.IsNullOrEmpty(pickupId)
                ? transform.position.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                : pickupId);
            GetComponent<CircleCollider2D>().isTrigger = true;
            if (Collected.Contains(key)) gameObject.SetActive(false);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            var player = other.GetComponentInParent<PlayerHealth2D>();
            if (!player || player.IsDead || UnlockedCapacity >= FocusLiquidSimulation.MaxSupportedCells ||
                !Collected.Add(key)) return;
            FocusManager.Instance.SetMaxCells(UnlockedCapacity);
            gameObject.SetActive(false);
        }
    }
}
