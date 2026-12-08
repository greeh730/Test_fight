// Assets/Scripts/Cutscene/CutsceneSwordGate2D.cs
using UnityEngine;
using Combat.Player;
using Combat.Common;

namespace Combat.Cutscene
{
    /// <summary>
    /// Физический барьер, который не пускает игрока дальше, пока он не подберёт меч с Вовы.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public class CutsceneSwordGate2D : MonoBehaviour
    {
        [SerializeField] private CutsceneSwordPickup2D requiredSword;
        [SerializeField] private string blockedMessage = "Сначала подберите меч [E]!";
        [SerializeField] private float messageCooldown = 1.6f;

        private float _lastHintTime = -10f;

        private void OnEnable()
        {
            if (requiredSword != null)
            {
                requiredSword.OnSwordPickedUp += HandleSwordPickedUp;
                if (requiredSword.HasPickedUpSword)
                {
                    gameObject.SetActive(false);
                }
            }
        }

        private void OnDisable()
        {
            if (requiredSword != null)
            {
                requiredSword.OnSwordPickedUp -= HandleSwordPickedUp;
            }
        }

        private void HandleSwordPickedUp()
        {
            gameObject.SetActive(false);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (collision == null || collision.collider == null) return;
            if (requiredSword != null && requiredSword.HasPickedUpSword)
            {
                gameObject.SetActive(false);
                return;
            }

            bool isPlayer = collision.collider.CompareTag("Player") ||
                            collision.collider.GetComponentInParent<PlayerController2D>() != null;
            if (!isPlayer) return;

            if (Time.time - _lastHintTime >= messageCooldown)
            {
                _lastHintTime = Time.time;
                Vector3 msgPos = collision.collider.transform.position;
                CombatFloatingText.Spawn(msgPos, blockedMessage, new Color(1f, 0.45f, 0.35f), 1.35f, 0.7f);
            }
        }
    }
}
