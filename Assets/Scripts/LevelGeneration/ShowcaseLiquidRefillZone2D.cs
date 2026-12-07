// Assets/Scripts/LevelGeneration/ShowcaseLiquidRefillZone2D.cs
using UnityEngine;

namespace LevelGeneration
{
    /// <summary>
    /// Зона автоподзарядки ячеек жидкости на стенде показа механик,
    /// чтобы игрок мог свободно протестировать все способности и магию.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class ShowcaseLiquidRefillZone2D : MonoBehaviour
    {
        [SerializeField, Range(1, 6)] private int minCells = 2;
        [SerializeField] private float checkInterval = 0.6f;

        private float _timer;
        private bool _playerInside;

        private void Awake()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other != null && other.CompareTag("Player"))
            {
                _playerInside = true;
                TryRefill();
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (other != null && other.CompareTag("Player"))
            {
                _playerInside = false;
            }
        }

        private void Update()
        {
            if (!_playerInside) return;
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                _timer = checkInterval;
                TryRefill();
            }
        }

        private void TryRefill()
        {
            if (FocusManager.Instance != null && !FocusManager.Instance.HasCells(minCells))
            {
                FocusManager.Instance.EnsureMinimumCells(minCells, instantVisual: false);
            }
        }
    }
}
