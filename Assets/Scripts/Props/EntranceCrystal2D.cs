using UnityEngine;
using Combat.Common;
using Combat.Player;

namespace Combat.Props
{
    /// <summary>
    /// Кристалл входа в локацию.
    /// При загрузке сцены перемещает игрока (и камеру) в точку кристалла.
    /// </summary>
    [DisallowMultipleComponent]
    public class EntranceCrystal2D : MonoBehaviour
    {
        [Header("--- Точка появления ---")]
        [Tooltip("Автоматически перенести игрока к этому кристаллу при старте сцены.")]
        [SerializeField] private bool teleportPlayerOnStart = true;

        [Tooltip("Смещение позиции игрока относительно кристалла.")]
        [SerializeField] private Vector3 spawnOffset = Vector3.zero;

        [Tooltip("Сбросить скорость игрока при появлении.")]
        [SerializeField] private bool resetVelocity = true;

        [Header("--- Эффекты ---")]
        [SerializeField] private bool spawnSparksOnArrive = true;

        private void Start()
        {
            if (!teleportPlayerOnStart) return;

            Transform playerTransform = null;
            var pc = FindAnyObjectByType<PlayerController2D>();
            if (pc != null)
            {
                playerTransform = pc.transform;
            }
            else
            {
                var playerGo = GameObject.FindGameObjectWithTag("Player");
                if (playerGo != null) playerTransform = playerGo.transform;
            }

            if (playerTransform == null) return;

            Vector3 targetPos = transform.position + spawnOffset;
            playerTransform.position = targetPos;

            if (resetVelocity)
            {
                var rb = playerTransform.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.linearVelocity = Vector2.zero;
                }
            }

            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                cam.transform.position = new Vector3(targetPos.x, targetPos.y, camPos.z);

                var camFollow = cam.GetComponent<Combat.Cameras.CameraFollow2D>();
                if (camFollow != null)
                {
                    if (camFollow.Target == null)
                    {
                        camFollow.Target = playerTransform;
                    }
                    camFollow.SnapToTarget();
                }
            }

            if (spawnSparksOnArrive)
            {
                CombatHitSparks.SpawnWhiteSparks(targetPos, Vector2.up, 14);
            }
        }
    }
}
