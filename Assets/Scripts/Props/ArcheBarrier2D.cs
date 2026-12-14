using System.Collections.Generic;
using Magic;
using UnityEngine;

namespace Combat.Props
{
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class ArcheBarrier2D : MonoBehaviour
    {
        private readonly List<Collider2D> ignored = new List<Collider2D>();
        private BoxCollider2D wall;

        private void OnEnable()
        {
            wall = GetComponent<BoxCollider2D>();
            EtherealSpell.OnEtherealStateChanged += SetPassage;
            SetPassage(EtherealSpell.IsPlayerEthereal);
        }

        private void OnDisable()
        {
            EtherealSpell.OnEtherealStateChanged -= SetPassage;
            SetPassage(false);
        }

        private void SetPassage(bool open)
        {
            foreach (var col in ignored)
                if (col && wall) Physics2D.IgnoreCollision(wall, col, false);
            ignored.Clear();
            if (!open || !EtherealSpell.ActiveInstance) return;
            foreach (var col in EtherealSpell.ActiveInstance.GetComponentsInChildren<Collider2D>())
            {
                if (col.isTrigger || Physics2D.GetIgnoreCollision(wall, col)) continue;
                Physics2D.IgnoreCollision(wall, col);
                ignored.Add(col);
            }
        }
    }
}
