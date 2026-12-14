using UnityEngine;
using Fencing;
using Combat.Cutscene;
using Combat.Dialogue;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.UI
{
    /// <summary>
    /// Рисует шлейф за игровым прицелом (IntroCursorUI) при зажатии ЛКМ.
    /// На старте зажатия шлейф белый, а после определения зоны атаки меняет цвет:
    /// Верх (High) — красный, Центр (Mid) — жёлтый, Низ (Low) — синий.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public class GameCursorTrail : MonoBehaviour
    {
        [Header("--- Ссылки ---")]
        [SerializeField] private IntroCursorUI cursorUI;
        [SerializeField] private FencingWheel fencingWheel;
        [SerializeField] private FencingPlayer fencingPlayer;

        [Header("--- Параметры шлейфа ---")]
        [SerializeField] private float trailTime = 0.22f;
        [SerializeField] private float startWidth = 0.18f;
        [SerializeField] private float endWidth = 0.015f;
        [SerializeField] private float minVertexDistance = 0.03f;
        [SerializeField] private int sortingOrder = 500;
        [SerializeField] private float worldZ = 0f;

        [Header("--- Определение типа атаки ---")]
        [Tooltip("Минимальное смещение шарика (доля от радиуса свободной зоны), после которого определяется тип атаки.")]
        [Range(0.05f, 1.0f)]
        [SerializeField] private float detectFractionOfFreeZone = 0.25f;

        [Tooltip("Скорость плавного перехода цвета шлейфа.")]
        [SerializeField] private float colorLerpSpeed = 18f;

        [Header("--- Цвета по типу атаки ---")]
        [SerializeField] private Color undeterminedColor = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] private Color highAttackColor = new Color(1f, 0.20f, 0.20f, 0.95f);
        [SerializeField] private Color midAttackColor = new Color(1f, 0.88f, 0.16f, 0.95f);
        [SerializeField] private Color lowAttackColor = new Color(0.22f, 0.65f, 1f, 0.95f);

        private GameObject _trailGo;
        private TrailRenderer _trailRenderer;
        private Material _trailMaterial;
        private Camera _mainCam;

        private bool _isHolding;
        private CombatLevel? _confirmedAttackLevel;
        private Color _currentTrailColor;
        private Color _lastAppliedColor;

        private readonly Gradient _gradient = new Gradient();
        private readonly GradientColorKey[] _colorKeys = new GradientColorKey[2];
        private readonly GradientAlphaKey[] _alphaKeys = new GradientAlphaKey[3];

        private void Awake()
        {
            if (cursorUI == null) cursorUI = GetComponent<IntroCursorUI>();
            ResolveCombatReferences();
            EnsureWorldTrailObject();
            _currentTrailColor = undeterminedColor;
            ApplyTrailColor(_currentTrailColor, force: true);
        }

        private void OnEnable()
        {
            ResolveCombatReferences();
            SubscribeWheel();
            EnsureWorldTrailObject();
            StopEmittingAndClear();
        }

        private void OnDisable()
        {
            UnsubscribeWheel();
            StopEmittingAndClear();
        }

        private void OnDestroy()
        {
            UnsubscribeWheel();
            if (_trailGo != null)
            {
                Destroy(_trailGo);
                _trailGo = null;
                _trailRenderer = null;
            }
            if (_trailMaterial != null)
            {
                Destroy(_trailMaterial);
                _trailMaterial = null;
            }
        }

        private void ResolveCombatReferences()
        {
            if (fencingWheel == null)
            {
                fencingWheel = FindAnyObjectByType<FencingWheel>();
            }
            if (fencingPlayer == null)
            {
                fencingPlayer = FindAnyObjectByType<FencingPlayer>();
            }
        }

        private void SubscribeWheel()
        {
            if (fencingWheel != null)
            {
                fencingWheel.OnAttack -= HandleWheelAttack;
                fencingWheel.OnAttack += HandleWheelAttack;
            }
        }

        private void UnsubscribeWheel()
        {
            if (fencingWheel != null)
            {
                fencingWheel.OnAttack -= HandleWheelAttack;
            }
        }

        private void HandleWheelAttack(Fencing.AttackDirection dir)
        {
            if (_isHolding && dir != Fencing.AttackDirection.None)
            {
                _confirmedAttackLevel = dir.ToCombatLevel();
            }
        }

        private void EnsureWorldTrailObject()
        {
            if (_trailRenderer != null) return;

            _trailGo = new GameObject("GameCursorTrail_World");
            _trailRenderer = _trailGo.AddComponent<TrailRenderer>();
            _trailRenderer.time = trailTime;
            _trailRenderer.minVertexDistance = minVertexDistance;
            _trailRenderer.startWidth = startWidth;
            _trailRenderer.endWidth = endWidth;
            _trailRenderer.sortingOrder = sortingOrder;
            _trailRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trailRenderer.receiveShadows = false;
            _trailRenderer.numCapVertices = 4;
            _trailRenderer.numCornerVertices = 4;
            _trailRenderer.emitting = false;

            Shader unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            if (unlitShader != null)
            {
                _trailMaterial = new Material(unlitShader);
                _trailRenderer.sharedMaterial = _trailMaterial;
            }
        }

        private void LateUpdate()
        {
            if (_trailRenderer == null) EnsureWorldTrailObject();
            if (_trailRenderer == null) return;

            if (fencingWheel == null) ResolveCombatReferences();

            bool blocked = PauseMenuController.IsGamePaused
                           || CombatSettingsUI.IsAnyOpen
                           || (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
                           || (fencingWheel != null && fencingWheel.IsPanelOpen)
                           || (cursorUI != null && !cursorUI.IsActive);

            bool held = !blocked && ReadLeftMouseHeld();

            if (!held)
            {
                if (_isHolding)
                {
                    _isHolding = false;
                    _confirmedAttackLevel = null;
                    _trailRenderer.emitting = false;
                }
                return;
            }

            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            Vector3 worldPos = GetCursorWorldPosition();

            if (!_isHolding)
            {
                _isHolding = true;
                _confirmedAttackLevel = null;
                _currentTrailColor = undeterminedColor;
                ApplyTrailColor(_currentTrailColor, force: true);

                _trailGo.transform.position = worldPos;
                _trailRenderer.Clear();
                _trailRenderer.emitting = true;
                SubscribeWheel();
            }
            else
            {
                _trailGo.transform.position = worldPos;
            }

            Color targetColor = ResolveTargetTrailColor();
            float lerpT = 1f - Mathf.Exp(-colorLerpSpeed * Time.unscaledDeltaTime);
            _currentTrailColor = Color.Lerp(_currentTrailColor, targetColor, lerpT);
            ApplyTrailColor(_currentTrailColor, force: false);
        }

        private Color ResolveTargetTrailColor()
        {
            if (fencingWheel == null) return undeterminedColor;

            // Если удар уже сработал в рамках этого зажатия (и новая затяжка ещё не началась)
            if (_confirmedAttackLevel.HasValue && (fencingPlayer != null && fencingPlayer.IsAttacking))
            {
                return GetColorForLevel(_confirmedAttackLevel.Value);
            }

            AttackOrb orb = fencingWheel.Orb;
            if (orb != null && orb.IsHeld)
            {
                float threshold = Mathf.Max(0.08f, fencingWheel.FreeZoneRadius * detectFractionOfFreeZone);
                if (orb.LocalPosition.magnitude >= threshold)
                {
                    Fencing.AttackDirection dir = fencingWheel.GetAimDirection(orb.LocalPosition);
                    if (dir != Fencing.AttackDirection.None)
                    {
                        _confirmedAttackLevel = dir.ToCombatLevel();
                        return GetColorForLevel(_confirmedAttackLevel.Value);
                    }
                }
                return undeterminedColor;
            }

            if (_confirmedAttackLevel.HasValue)
            {
                return GetColorForLevel(_confirmedAttackLevel.Value);
            }

            return undeterminedColor;
        }

        private Color GetColorForLevel(CombatLevel level)
        {
            switch (level)
            {
                case CombatLevel.High: return highAttackColor;
                case CombatLevel.Mid:  return midAttackColor;
                case CombatLevel.Low:  return lowAttackColor;
                default:               return undeterminedColor;
            }
        }

        private void ApplyTrailColor(Color c, bool force)
        {
            if (_trailRenderer == null) return;
            if (!force && ApproximatelySameColor(c, _lastAppliedColor)) return;

            _lastAppliedColor = c;

            _colorKeys[0] = new GradientColorKey(c, 0f);
            _colorKeys[1] = new GradientColorKey(c * 0.85f, 1f);

            _alphaKeys[0] = new GradientAlphaKey(c.a, 0f);
            _alphaKeys[1] = new GradientAlphaKey(c.a * 0.65f, 0.45f);
            _alphaKeys[2] = new GradientAlphaKey(0f, 1f);

            _gradient.SetKeys(_colorKeys, _alphaKeys);
            _trailRenderer.colorGradient = _gradient;
        }

        private static bool ApproximatelySameColor(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.005f
                && Mathf.Abs(a.g - b.g) < 0.005f
                && Mathf.Abs(a.b - b.b) < 0.005f
                && Mathf.Abs(a.a - b.a) < 0.005f;
        }

        private Vector3 GetCursorWorldPosition()
        {
            Vector2 screenPos = cursorUI != null ? cursorUI.CurrentScreenPosition : IntroCursorUI.GetPointerScreenPosition();
            float depth = Mathf.Abs(_mainCam.transform.position.z - worldZ);
            Vector3 worldPos = _mainCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, depth));
            worldPos.z = worldZ;
            return worldPos;
        }

        private void StopEmittingAndClear()
        {
            _isHolding = false;
            _confirmedAttackLevel = null;
            if (_trailRenderer != null)
            {
                _trailRenderer.emitting = false;
                _trailRenderer.Clear();
            }
        }

        private static bool ReadLeftMouseHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                return Mouse.current.leftButton.isPressed;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                return Input.GetMouseButton(0);
            }
            catch
            {
                return false;
            }
#else
            return false;
#endif
        }
    }
}
