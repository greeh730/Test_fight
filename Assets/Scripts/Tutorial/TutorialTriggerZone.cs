using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Combat.Player;

namespace Combat.Tutorial
{
    /// <summary>
    /// Легковесная триггер-зона для активации этапов обучения при входе игрока.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider2D))]
    public class TutorialTriggerZone : MonoBehaviour
    {
        public event Action<PlayerController2D> OnPlayerEntered;

        [Header("--- Settings ---")]
        [Tooltip("Срабатывать только один раз")]
        [SerializeField] private bool triggerOnce = true;
        [Tooltip("До первого входа Иво враги этой сцены не могут обнаружить его.")]
        [SerializeField] private bool hidePlayerUntilEntered;
        private static readonly HashSet<TutorialTriggerZone> visibilityZones = new HashSet<TutorialTriggerZone>();

        [Tooltip("Идентификатор зоны (например: EnterDummyRoom, EnterVovaRoom)")]
        [SerializeField] private string zoneId = "";
        [Tooltip("Действия при входе Иво в зону.")]
        [SerializeField] private UnityEvent onEnter = new UnityEvent();

        private bool _hasTriggered = false;

        public string ZoneId => string.IsNullOrWhiteSpace(zoneId) ? gameObject.name : zoneId;
        public bool HasTriggered => _hasTriggered;

        private void OnEnable()
        {
            if (hidePlayerUntilEntered) visibilityZones.Add(this);
        }

        private void OnDisable() => visibilityZones.Remove(this);

        public static bool BlocksEnemyDetection(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var zone in visibilityZones)
                if (!zone._hasTriggered && zone.gameObject.scene == scene) return true;
            return false;
        }

        private void Awake()
        {
            var col = GetComponent<Collider2D>();
            if (col != null)
            {
                col.isTrigger = true;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (triggerOnce && _hasTriggered) return;

            var player = other.GetComponent<PlayerController2D>() ?? other.GetComponentInParent<PlayerController2D>();
            if (player == null && (other.CompareTag("Player") || other.transform.root.CompareTag("Player")))
            {
                player = other.transform.root.GetComponentInChildren<PlayerController2D>();
            }

            if (player != null)
            {
                _hasTriggered = true;
                OnPlayerEntered?.Invoke(player);
                onEnter?.Invoke();
            }
        }

        public void ResetTrigger()
        {
            _hasTriggered = false;
        }
    }
}
