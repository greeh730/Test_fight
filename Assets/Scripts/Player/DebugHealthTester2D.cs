using UnityEngine;
using Combat.Player;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Player
{
    public enum AttackSourceSide
    {
        FromRight = 0,
        FromLeft = 1
    }

    /// <summary>
    /// Уровневый контроллер для тестирования урона (10 и 50), направления удара,
    /// бессмертия на 1 HP и полного лечения по кнопкам и в HUD.
    /// </summary>
    [DisallowMultipleComponent]
    public class DebugHealthTester2D : MonoBehaviour
    {
        [Header("--- Target ---")]
        [SerializeField] private PlayerHealth2D playerHealth;

        [Header("--- Health Test Settings ---")]
        [Min(1f)]
        [SerializeField] private float smallDamageAmount = 10f;

        [Min(1f)]
        [SerializeField] private float heavyDamageAmount = 50f;

        [Tooltip("Не давать HP опуститься ниже 1 (бессмертие на 1 HP).")]
        [SerializeField] private bool immortalAtOneHp = true;

        [Tooltip("Откуда наносится удар (ударили справа -> кровь вылетает влево и наоборот).")]
        [SerializeField] private AttackSourceSide attackSourceSide = AttackSourceSide.FromRight;

#if ENABLE_INPUT_SYSTEM
        [Header("--- Hotkeys (Input System) ---")]
        [SerializeField] private Key toggleSideKey = Key.J;
        [SerializeField] private Key smallDamageKey = Key.K;
        [SerializeField] private Key heavyDamageKey = Key.I;
        [SerializeField] private Key healKey = Key.L;
#else
        [Header("--- Hotkeys ---")]
        [SerializeField] private KeyCode toggleSideKey = KeyCode.J;
        [SerializeField] private KeyCode smallDamageKey = KeyCode.K;
        [SerializeField] private KeyCode heavyDamageKey = KeyCode.I;
        [SerializeField] private KeyCode healKey = KeyCode.L;
#endif

        [Header("--- On-Screen Status & Buttons ---")]
        [SerializeField] private bool showDebugHud = true;

        private GUIStyle _boxStyle;
        private GUIStyle _textStyle;
        private GUIStyle _btnStyle;

        public AttackSourceSide CurrentAttackSide => attackSourceSide;

        private void Awake()
        {
            ResolvePlayerHealth();
        }

        private void Start()
        {
            ResolvePlayerHealth();
            ApplyImmortality();
        }

        private void OnValidate()
        {
            if (Application.isPlaying)
            {
                ApplyImmortality();
            }
        }

        private void ResolvePlayerHealth()
        {
            if (playerHealth != null) return;

            var playerObj = GameObject.FindWithTag("Player") ?? GameObject.Find("Player");
            if (playerObj != null)
            {
                playerHealth = playerObj.GetComponent<PlayerHealth2D>();
            }
            if (playerHealth == null)
            {
                playerHealth = FindFirstObjectByType<PlayerHealth2D>();
            }
        }

        private void ApplyImmortality()
        {
            if (playerHealth == null) return;
            playerHealth.CanDie = !immortalAtOneHp;
        }

        private void Update()
        {
            if (playerHealth == null)
            {
                ResolvePlayerHealth();
                if (playerHealth == null) return;
            }

            ApplyImmortality();

            if (WasKeyPressed(toggleSideKey))
            {
                ToggleAttackSide();
            }

            if (WasKeyPressed(smallDamageKey))
            {
                DealSmallDamage();
            }

            if (WasKeyPressed(heavyDamageKey))
            {
                DealHeavyDamage();
            }

            if (WasKeyPressed(healKey))
            {
                HealToFull();
            }
        }

        public void ToggleAttackSide()
        {
            attackSourceSide = attackSourceSide == AttackSourceSide.FromRight
                ? AttackSourceSide.FromLeft
                : AttackSourceSide.FromRight;
        }

        public void SetAttackSide(AttackSourceSide side)
        {
            attackSourceSide = side;
        }

        [ContextMenu("Deal 10 Damage")]
        public void DealSmallDamage() => DealDamage(smallDamageAmount);

        [ContextMenu("Deal 50 Damage")]
        public void DealHeavyDamage() => DealDamage(heavyDamageAmount);

        // Kept for compatibility
        public void DealTestDamage() => DealSmallDamage();

        public void DealDamage(float amount)
        {
            if (playerHealth == null) ResolvePlayerHealth();
            if (playerHealth == null) return;

            ApplyImmortality();

            // Hit from Right -> blood splatters Left (-1); Hit from Left -> blood splatters Right (+1)
            float dirX = attackSourceSide == AttackSourceSide.FromRight ? -1f : 1f;
            playerHealth.TakeDirectDamage(amount, new Vector2(dirX, 0.3f));
        }

        [ContextMenu("Heal To Full")]
        public void HealToFull()
        {
            if (playerHealth == null) ResolvePlayerHealth();
            if (playerHealth == null) return;

            playerHealth.ResetHealth();
            Debug.Log($"[HEAL] Полное лечение: {playerHealth.CurrentHealth:F0}/{playerHealth.MaxHealth:F0} HP");
        }

#if ENABLE_INPUT_SYSTEM
        private static bool WasKeyPressed(Key key)
        {
            if (key == Key.None) return false;
            var kb = Keyboard.current;
            if (kb != null && kb[key].wasPressedThisFrame) return true;
#if ENABLE_LEGACY_INPUT_MANAGER
            try
            {
                if (System.Enum.TryParse<KeyCode>(key.ToString(), out var kc) && Input.GetKeyDown(kc))
                    return true;
            }
            catch { }
#endif
            return false;
        }
#else
        private static bool WasKeyPressed(KeyCode key)
        {
            return key != KeyCode.None && Input.GetKeyDown(key);
        }
#endif

        private void OnGUI()
        {
            if (!showDebugHud || playerHealth == null) return;

            if (_boxStyle == null)
            {
                _boxStyle = new GUIStyle(GUI.skin.box);
                _boxStyle.normal.background = MakeTex(2, 2, new Color(0.05f, 0.07f, 0.12f, 0.82f));
                _boxStyle.padding = new RectOffset(10, 10, 8, 8);
            }

            if (_textStyle == null)
            {
                _textStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    richText = true
                };
                _textStyle.normal.textColor = Color.white;
            }

            if (_btnStyle == null)
            {
                _btnStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 12
                };
            }

            string hpColor = playerHealth.CurrentHealth <= 1.01f
                ? "#FF5555"
                : (playerHealth.CurrentHealth < playerHealth.MaxHealth * 0.5f ? "#FFCC44" : "#66FF99");

            string immortalTag = immortalAtOneHp ? " <color=#88CCFF>(Бессмертие 1 HP)</color>" : "";
            string sideText = attackSourceSide == AttackSourceSide.FromRight
                ? "Удар СПРАВА -> кровь ВЛЕВО"
                : "Удар СЛЕВА -> кровь ВПРАВО";

            GUILayout.BeginArea(new Rect(16, 16, 410, 108), _boxStyle);
            GUILayout.Label($"<b>HP:</b> <color={hpColor}>{playerHealth.CurrentHealth:F0} / {playerHealth.MaxHealth:F0}</color>{immortalTag}", _textStyle);

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"[{toggleSideKey}] {sideText}", _btnStyle, GUILayout.Height(26)))
            {
                ToggleAttackSide();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"[{smallDamageKey}] -{smallDamageAmount:F0} урона", _btnStyle, GUILayout.Height(26)))
            {
                DealSmallDamage();
            }
            if (GUILayout.Button($"[{heavyDamageKey}] -{heavyDamageAmount:F0} урона", _btnStyle, GUILayout.Height(26)))
            {
                DealHeavyDamage();
            }
            if (GUILayout.Button($"[{healKey}] Лечение", _btnStyle, GUILayout.Height(26)))
            {
                HealToFull();
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        private static Texture2D MakeTex(int width, int height, Color col)
        {
            var pix = new Color[width * height];
            for (int i = 0; i < pix.Length; i++) pix[i] = col;
            var result = new Texture2D(width, height);
            result.SetPixels(pix);
            result.Apply();
            return result;
        }
    }
}
