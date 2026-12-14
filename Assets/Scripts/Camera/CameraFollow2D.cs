// Assets/Scripts/Camera/CameraFollow2D.cs
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.Cameras
{
    /// <summary>
    /// Плавная и отзывчивая 2D-камера слежения за персонажем с поддержкой регулировки зума (дальности) колесиком мыши.
    /// Решает проблему дергания камеры:
    /// 1. Использует непрерывную плавающую мертвую зону (Continuous Bounding Box) без скачков позиций.
    /// 2. Исполняется в LateUpdate с высоким приоритетом [DefaultExecutionOrder(100)] после интерполяции Rigidbody2D.
    /// 3. Сглаживает движение и зум через Mathf.SmoothDamp с защитой от микро-спайков кадров (clamped delta time).
    /// 4. Позволяет регулировать дальность обзора на колесико мыши (zoom in / zoom out) с плавным сглаживанием.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public class CameraFollow2D : MonoBehaviour
    {
        [Header("--- Target (Цель слежения) ---")]
        [Tooltip("Объект, за которым следует камера (обычно игрок)")]
        [SerializeField] private Transform target;

        [Header("--- Deadzone Box (Мёртвая зона) ---")]
        [Tooltip("Размер коробки мертвой зоны (Ширина, Высота). Внутри коробки микро-смещения персонажа не дергают камеру. При выходе за границу коробка мягко скользит с игроком.")]
        [SerializeField] private Vector2 deadzoneSize = new Vector2(0.6f, 0.4f);

        [Tooltip("Смещение фокуса камеры относительно цели (X, Y)")]
        [SerializeField] private Vector2 offset = Vector2.zero;

        [Header("--- Smooth Follow (Плавность следования) ---")]
        [Tooltip("Время сглаживания по горизонтали в секундах (0.1 - 0.15 для быстрой и плавной отзывчивости)")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float smoothTimeX = 0.12f;

        [Tooltip("Время сглаживания по вертикали в секундах")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float smoothTimeY = 0.15f;

        [Header("--- Zoom (Регулировка дальности / масштаба) ---")]
        [Tooltip("Включить регулировку дальности камеры колёсиком мыши")]
        [SerializeField] private bool enableZoom = true;

        [Tooltip("Камера (если не указана, берется Camera на этом объекте или Camera.main)")]
        [SerializeField] private Camera targetCamera;

        [Tooltip("Минимальный размер ортографической камеры (максимальное приближение)")]
        [Range(1f, 20f)]
        [SerializeField] private float minOrthoSize = 3.0f;

        [Tooltip("Максимальный размер ортографической камеры (максимальное отдаление)")]
        [Range(2f, 30f)]
        [SerializeField] private float maxOrthoSize = 14.0f;

        [Tooltip("Шаг изменения масштаба на один щелчок колёсика")]
        [Range(0.1f, 5f)]
        [SerializeField] private float zoomStep = 0.8f;

        [Tooltip("Плавность перехода зума (время сглаживания)")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float zoomSmoothTime = 0.12f;

        [Tooltip("Инвертировать направление вращения колёсика")]
        [SerializeField] private bool invertZoom = false;

        [Tooltip("Сбрасывать зум к исходному значению при нажатии на среднюю кнопку мыши (клик по колёсику)")]
        [SerializeField] private bool resetOnMiddleClick = true;

        [Tooltip("Игнорировать скролл зума, если курсор находится над элементом интерфейса (UI)")]
        [SerializeField] private bool blockZoomOverUI = true;

        [Header("--- Cursor Follow (Слежение за курсором) ---")]
        [Tooltip("Смещать камеру в сторону курсора мыши")]
        [SerializeField] private bool followCursor = true;

        [Tooltip("Насколько сильно камера тянется к курсору (0 = только за игроком, 0.35 = комфортное опережение, 1 = максимально к курсору)")]
        [Range(0f, 1f)]
        [SerializeField] private float cursorFollowWeight = 0.35f;

        [Tooltip("Максимальное смещение камеры от игрока в сторону курсора по X и Y")]
        [SerializeField] private Vector2 maxCursorOffset = new Vector2(4.5f, 2.5f);

        [Tooltip("Плавность движения камеры за курсором")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float cursorSmoothTime = 0.14f;

        [Tooltip("Радиус вокруг игрока, в котором курсор не сдвигает камеру")]
        [SerializeField] private float cursorDeadRadius = 0.25f;

        [Header("--- Gizmos ---")]
        [SerializeField] private bool drawGizmosInEditor = true;

        // Runtime Focus State
        private Vector2 _focusPoint;
        private Vector2 _currentVelocity;
        private Vector2 _currentCursorOffset;
        private Vector2 _cursorOffsetVelocity;
        private bool _isInitialized = false;

        // Runtime Zoom State
        private bool _isZoomInitialized = false;
        private float _defaultOrthoSize = 6.8f;
        private float _targetOrthoSize = 6.8f;
        private float _zoomVelocity = 0f;

        private Coroutine _shakeRoutine;
        private Vector2 _shakeOffset = Vector2.zero;

        internal static Vector2? TestCursorScreenOverride { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnSubsystemRegistration()
        {
            TestCursorScreenOverride = null;
        }

        #region Properties
        public Transform Target { get => target; set => target = value; }
        public Vector2 DeadzoneSize { get => deadzoneSize; set => deadzoneSize = new Vector2(Mathf.Max(0f, value.x), Mathf.Max(0f, value.y)); }
        public Vector2 Offset { get => offset; set => offset = value; }
        public float SmoothTimeX { get => smoothTimeX; set => smoothTimeX = Mathf.Max(0.01f, value); }
        public float SmoothTimeY { get => smoothTimeY; set => smoothTimeY = Mathf.Max(0.01f, value); }

        public bool EnableZoom { get => enableZoom; set => enableZoom = value; }
        public Camera TargetCamera { get => targetCamera; set => targetCamera = value; }
        public float MinOrthoSize { get => minOrthoSize; set => minOrthoSize = Mathf.Max(0.5f, value); }
        public float MaxOrthoSize { get => maxOrthoSize; set => maxOrthoSize = Mathf.Max(minOrthoSize, value); }
        public float ZoomStep { get => zoomStep; set => zoomStep = Mathf.Max(0.05f, value); }
        public float ZoomSmoothTime { get => zoomSmoothTime; set => zoomSmoothTime = Mathf.Max(0.01f, value); }
        public bool InvertZoom { get => invertZoom; set => invertZoom = value; }
        public bool ResetOnMiddleClick { get => resetOnMiddleClick; set => resetOnMiddleClick = value; }
        public bool BlockZoomOverUI { get => blockZoomOverUI; set => blockZoomOverUI = value; }

        public bool FollowCursor { get => followCursor; set => followCursor = value; }
        public float CursorFollowWeight { get => cursorFollowWeight; set => cursorFollowWeight = Mathf.Clamp01(value); }
        public Vector2 MaxCursorOffset { get => maxCursorOffset; set => maxCursorOffset = new Vector2(Mathf.Max(0f, value.x), Mathf.Max(0f, value.y)); }
        public float CursorSmoothTime { get => cursorSmoothTime; set => cursorSmoothTime = Mathf.Max(0.01f, value); }
        public Vector2 CurrentCursorOffset => _currentCursorOffset;

        public float DefaultOrthoSize => _defaultOrthoSize;
        public float TargetOrthoSize => _targetOrthoSize;
        public float CurrentOrthoSize => targetCamera != null ? (targetCamera.orthographic ? targetCamera.orthographicSize : targetCamera.fieldOfView) : _targetOrthoSize;
        #endregion

        private void Awake()
        {
            InitCamera();
        }

        private void Start()
        {
            InitCamera();

            if (target == null)
            {
                var player = GameObject.FindWithTag("Player");
                if (player == null) player = GameObject.Find("Player");
                if (player != null) target = player.transform;
            }

            if (target != null)
            {
                SnapToTarget();
                _isInitialized = true;
            }
        }

        private void InitCamera()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
                if (targetCamera == null) targetCamera = Camera.main;
            }

            if (targetCamera != null && !_isZoomInitialized)
            {
                _defaultOrthoSize = targetCamera.orthographic ? targetCamera.orthographicSize : targetCamera.fieldOfView;
                _targetOrthoSize = _defaultOrthoSize;
                _isZoomInitialized = true;
            }
        }

        /// <summary>
        /// Мгновенно перемещает камеру на цель без сглаживания (при спавне, телепортах).
        /// </summary>
        public void SnapToTarget()
        {
            if (target == null) return;
            _focusPoint = target.position;
            _currentVelocity = Vector2.zero;
            _currentCursorOffset = Vector2.zero;
            _cursorOffsetVelocity = Vector2.zero;

            Vector3 snapPos = new Vector3(
                _focusPoint.x + offset.x,
                _focusPoint.y + offset.y,
                transform.position.z
            );
            transform.position = snapPos;
        }

        /// <summary>
        /// Программно задать желаемый зум камеры.
        /// </summary>
        public void SetZoom(float size, bool instant = false)
        {
            InitCamera();
            _targetOrthoSize = Mathf.Clamp(size, minOrthoSize, maxOrthoSize);
            if (instant && targetCamera != null)
            {
                if (targetCamera.orthographic)
                    targetCamera.orthographicSize = _targetOrthoSize;
                else
                    targetCamera.fieldOfView = _targetOrthoSize;
                _zoomVelocity = 0f;
            }
        }

        /// <summary>
        /// Сбросить зум камеры к исходному значению.
        /// </summary>
        public void ResetZoom(bool instant = false)
        {
            SetZoom(_defaultOrthoSize, instant);
        }

        private float GetScrollDelta()
        {
            float scroll = 0f;

#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                float raw = Mouse.current.scroll.ReadValue().y;
                // В Windows WHEEL_DELTA = 120 на один клик колесика
                if (Mathf.Abs(raw) >= 100f)
                {
                    scroll = raw / 120f;
                }
                else if (Mathf.Abs(raw) > 0.001f)
                {
                    scroll = raw;
                }
            }
#endif

            if (Mathf.Approximately(scroll, 0f))
            {
                try
                {
                    scroll = Input.mouseScrollDelta.y;
                    if (Mathf.Approximately(scroll, 0f))
                    {
                        scroll = Input.GetAxis("Mouse ScrollWheel") * 10f;
                    }
                }
                catch
                {
                    // Игнорируем в случае строгого New Input System
                }
            }

            return scroll;
        }

        private bool IsMiddleClickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame)
                return true;
#endif
            try
            {
                return Input.GetMouseButtonDown(2);
            }
            catch
            {
                return false;
            }
        }

        private void HandleZoom()
        {
            if (!enableZoom) return;
            if (targetCamera == null) InitCamera();
            if (targetCamera == null) return;

            // Если игра на паузе, игнорируем ввод зума
            if (Combat.UI.PauseMenuController.IsGamePaused)
                return;

            // Если активен FocusManager (замедление времени / прицеливание по уязвимостям), отдаем управление ему
            if (global::FocusManager.Instance != null && global::FocusManager.Instance.IsFocusActive)
                return;

            // Блокировка зума над элементами UI, чтобы скролл в меню/списках не двигал камеру
            if (blockZoomOverUI && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            if (resetOnMiddleClick && IsMiddleClickPressed())
            {
                ResetZoom(false);
            }
            else
            {
                float scroll = GetScrollDelta();
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    float dir = invertZoom ? -1f : 1f;
                    // Скролл вверх (scroll > 0) приближает (уменьшает ортографический размер)
                    // Скролл вниз (scroll < 0) отдаляет (увеличивает ортографический размер)
                    _targetOrthoSize -= scroll * zoomStep * dir;
                    _targetOrthoSize = Mathf.Clamp(_targetOrthoSize, minOrthoSize, maxOrthoSize);
                }
            }

            float dt = Time.timeScale > 0.001f ? Time.deltaTime : Time.unscaledDeltaTime;
            dt = Mathf.Clamp(dt, 0.0001f, 0.05f);

            if (targetCamera.orthographic)
            {
                if (Mathf.Abs(targetCamera.orthographicSize - _targetOrthoSize) > 0.0001f)
                {
                    targetCamera.orthographicSize = Mathf.SmoothDamp(
                        targetCamera.orthographicSize,
                        _targetOrthoSize,
                        ref _zoomVelocity,
                        Mathf.Max(0.01f, zoomSmoothTime),
                        Mathf.Infinity,
                        dt
                    );
                }
            }
            else
            {
                if (Mathf.Abs(targetCamera.fieldOfView - _targetOrthoSize) > 0.0001f)
                {
                    targetCamera.fieldOfView = Mathf.SmoothDamp(
                        targetCamera.fieldOfView,
                        _targetOrthoSize,
                        ref _zoomVelocity,
                        Mathf.Max(0.01f, zoomSmoothTime),
                        Mathf.Infinity,
                        dt
                    );
                }
            }
        }

        private void LateUpdate()
        {
            HandleZoom();

            if (target == null) return;

            if (!_isInitialized)
            {
                SnapToTarget();
                _isInitialized = true;
            }

            Vector2 playerPos = target.position;
            float halfWidth = Mathf.Max(0f, deadzoneSize.x * 0.5f);
            float halfHeight = Mathf.Max(0f, deadzoneSize.y * 0.5f);

            // 1. Непрерывная мёртвая зона (Continuous Bounding Box)
            // Фокус движется ТОЛЬКО когда персонаж выходит за край коробки,
            // при этом смещение происходит ровно на величину выхода за край — БЕЗ резких скачков!
            float deltaX = playerPos.x - _focusPoint.x;
            if (Mathf.Abs(deltaX) > halfWidth)
            {
                _focusPoint.x = playerPos.x - Mathf.Sign(deltaX) * halfWidth;
            }

            float deltaY = playerPos.y - _focusPoint.y;
            if (Mathf.Abs(deltaY) > halfHeight)
            {
                _focusPoint.y = playerPos.y - Mathf.Sign(deltaY) * halfHeight;
            }

            // 2. Смещение в сторону курсора мыши
            float dt = Time.timeScale > 0.001f ? Time.deltaTime : Time.unscaledDeltaTime;
            dt = Mathf.Clamp(dt, 0.0001f, 0.05f);

            Vector2 desiredCursorOffset = ComputeDesiredCursorOffset(_focusPoint, playerPos);
            _currentCursorOffset = Vector2.SmoothDamp(
                _currentCursorOffset,
                desiredCursorOffset,
                ref _cursorOffsetVelocity,
                Mathf.Max(0.01f, cursorSmoothTime),
                Mathf.Infinity,
                dt
            );

            // 3. Целевая позиция камеры
            float targetX = _focusPoint.x + offset.x + _currentCursorOffset.x;
            float targetY = _focusPoint.y + offset.y + _currentCursorOffset.y;

            // 4. Идеально плавный SmoothDamp
            float newX = Mathf.SmoothDamp(transform.position.x, targetX, ref _currentVelocity.x, Mathf.Max(0.01f, smoothTimeX), Mathf.Infinity, dt);
            float newY = Mathf.SmoothDamp(transform.position.y, targetY, ref _currentVelocity.y, Mathf.Max(0.01f, smoothTimeY), Mathf.Infinity, dt);

            transform.position = new Vector3(newX + _shakeOffset.x, newY + _shakeOffset.y, transform.position.z);
        }

        internal Vector2 SmoothCutsceneCursorOffset(Vector2 current, ref Vector2 velocity)
        {
            Vector2 desired = ComputeDesiredCursorOffset(Vector2.zero, Vector2.zero, cutscene: true);
            float dt = Time.timeScale > 0.001f ? Time.deltaTime : Time.unscaledDeltaTime;
            return Vector2.SmoothDamp(current, desired, ref velocity, Mathf.Max(0.01f, cursorSmoothTime),
                Mathf.Infinity, Mathf.Clamp(dt, 0.0001f, 0.05f));
        }

        private Vector2 ComputeDesiredCursorOffset(Vector2 baseFocusPoint, Vector2 playerPos, bool cutscene = false)
        {
            if (!followCursor || cursorFollowWeight <= 0.001f)
            {
                return Vector2.zero;
            }

            if (Combat.UI.PauseMenuController.IsGamePaused || Combat.UI.CombatSettingsUI.IsAnyOpen || Time.timeScale <= 0.001f)
            {
                return cutscene ? Vector2.zero : _currentCursorOffset;
            }

            if (!cutscene && Combat.Dialogue.DialogueManager.Instance != null && Combat.Dialogue.DialogueManager.Instance.IsDialogueActive)
            {
                return Vector2.zero;
            }

            if (targetCamera == null) InitCamera();
            if (targetCamera == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return Vector2.zero;
            }

            if (!TryGetMouseScreenPosition(out Vector2 mouseScreen))
            {
                return Vector2.zero;
            }

            Vector2 camCenterBase = baseFocusPoint + offset;
            float halfH = targetCamera.orthographic
                ? targetCamera.orthographicSize
                : Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) *
                  Mathf.Abs(transform.position.z - (target ? target.position.z : 0f));
            float halfW = halfH * targetCamera.aspect;

            float ndcX = Mathf.Clamp((mouseScreen.x / Screen.width - 0.5f) * 2f, -1f, 1f);
            float ndcY = Mathf.Clamp((mouseScreen.y / Screen.height - 0.5f) * 2f, -1f, 1f);

            Vector2 mouseWorldFromBase = camCenterBase + new Vector2(ndcX * halfW, ndcY * halfH);
            Vector2 fromPlayer = cutscene ? new Vector2(ndcX * halfW, ndcY * halfH) : mouseWorldFromBase - playerPos;
            if (fromPlayer.magnitude <= cursorDeadRadius)
            {
                return Vector2.zero;
            }

            Vector2 rawOffset = fromPlayer * cursorFollowWeight;
            rawOffset.x = Mathf.Clamp(rawOffset.x, -maxCursorOffset.x, maxCursorOffset.x);
            rawOffset.y = Mathf.Clamp(rawOffset.y, -maxCursorOffset.y, maxCursorOffset.y);
            return cutscene ? (Vector2)(targetCamera.transform.rotation * rawOffset) : rawOffset;
        }

        public static bool TryGetMouseScreenPosition(out Vector2 screenPos)
        {
            if (TestCursorScreenOverride.HasValue)
            {
                screenPos = TestCursorScreenOverride.Value;
                return true;
            }
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                screenPos = Mouse.current.position.ReadValue();
                return true;
            }
#endif
            try
            {
                screenPos = Input.mousePosition;
                return true;
            }
            catch
            {
                screenPos = Vector2.zero;
                return false;
            }
        }

        /// <summary>
        /// Тряска экрана (импульс при взрывах или сильных ударах).
        /// </summary>
        public void StopShake()
        {
            if (_shakeRoutine != null)
            {
                StopCoroutine(_shakeRoutine);
                _shakeRoutine = null;
            }
            _shakeOffset = Vector2.zero;
        }

        public void Shake(float duration = 0.35f, float intensity = 0.45f)
        {
            if (!gameObject.activeInHierarchy) return;
            if (_shakeRoutine != null) StopCoroutine(_shakeRoutine);
            _shakeRoutine = StartCoroutine(ShakeRoutine(duration, intensity));
        }

        private IEnumerator ShakeRoutine(float duration, float intensity)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float progress = elapsed / duration;
                float currentIntensity = Mathf.Lerp(intensity, 0f, progress);
                _shakeOffset = UnityEngine.Random.insideUnitCircle * currentIntensity;
                yield return null;
            }
            _shakeOffset = Vector2.zero;
            _shakeRoutine = null;
        }

        private void OnDrawGizmos()
        {
            if (!drawGizmosInEditor) return;

            Vector2 center = Application.isPlaying ? _focusPoint : (target != null ? (Vector2)target.position : (Vector2)transform.position);

            // Отрисовка коробки мертвой зоны в окне Scene
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.75f);
            Gizmos.DrawWireCube(new Vector3(center.x + offset.x, center.y + offset.y, 0f), new Vector3(deadzoneSize.x, deadzoneSize.y, 0.1f));

            // Точка центра коробки (фокус)
            Gizmos.color = new Color(1f, 0.85f, 0.15f, 0.9f);
            Gizmos.DrawWireSphere(new Vector3(center.x + offset.x, center.y + offset.y, 0f), 0.08f);

            // Если задан offset, рисуем вектор до камеры
            if (offset.sqrMagnitude > 0.001f)
            {
                Gizmos.color = new Color(1f, 0.3f, 0.4f, 0.6f);
                Gizmos.DrawLine(new Vector3(center.x, center.y, 0f), new Vector3(center.x + offset.x, center.y + offset.y, 0f));
                Gizmos.DrawWireSphere(new Vector3(center.x + offset.x, center.y + offset.y, 0f), 0.06f);
            }
        }
    }
}
