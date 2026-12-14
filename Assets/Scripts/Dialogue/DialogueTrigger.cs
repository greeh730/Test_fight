using System.Collections.Generic;
using UnityEngine;
using Combat.Player;

namespace Combat.Dialogue
{
    /// <summary>
    /// Удобный компонент для запуска последовательности диалоговых реплик
    /// через метод <see cref="TriggerDialogue"/> (из TutorialTriggerZone.onEnter)
    /// или автоматически при входе игрока в Trigger2D.
    /// </summary>
    [DisallowMultipleComponent]
    public class DialogueTrigger : MonoBehaviour
    {
        [Header("--- Settings ---")]
        [Tooltip("Срабатывать автоматически в OnTriggerEnter2D (выключите, если вызываете через TutorialTriggerZone.onEnter)")]
        [SerializeField] private bool triggerOnColliderEnter = false;
        [SerializeField] private bool triggerOnce = true;

        [Header("--- Dialogue Lines ---")]
        [SerializeField] private List<DialogueLine> lines = new List<DialogueLine>();

        private bool _hasTriggered;

        public void TriggerDialogue()
        {
            if (triggerOnce && _hasTriggered) return;
            if (lines == null || lines.Count == 0) return;

            _hasTriggered = true;

            DialogueUI.EnsureExists();
            var manager = DialogueManager.EnsureExists();
            manager.PlaySequence(lines);
        }

        public void ResetTrigger()
        {
            _hasTriggered = false;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!triggerOnColliderEnter) return;
            if (triggerOnce && _hasTriggered) return;

            var player = other.GetComponent<PlayerController2D>() ?? other.GetComponentInParent<PlayerController2D>();
            if (player == null && (other.CompareTag("Player") || other.transform.root.CompareTag("Player")))
            {
                player = other.transform.root.GetComponentInChildren<PlayerController2D>();
            }

            if (player != null)
            {
                TriggerDialogue();
            }
        }
    }
}
