using UnityEngine;
using UnityEngine.UI;
using Combat.Player;

namespace Combat.UI
{
    /// <summary>
    /// Full-screen bloody edge vignette shown when player health drops below 50%.
    /// As player health drops further toward zero, the vignette becomes brighter and spreads inward.
    /// </summary>
    [DisallowMultipleComponent]
    public class BloodVignetteUI : MonoBehaviour
    {
        private static BloodVignetteUI _instance;
        public static BloodVignetteUI Instance => _instance;

        [Header("--- References ---")]
        [SerializeField] private PlayerHealth2D playerHealth;
        [SerializeField] private RectTransform rootRectTransform;
        [SerializeField] private Image vignetteImage;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Material vignetteMaterialTemplate;

        [Header("--- Visibility Threshold ---")]
        [Tooltip("Vignette appears when HP ratio (Current / Max) drops strictly below this value (0.5 = 50%).")]
        [SerializeField, Range(0.05f, 0.95f)] private float healthThreshold = 0.5f;

        [Header("--- Brightness & Alpha ---")]
        [SerializeField, Range(0f, 1f)] private float minAlphaAtThreshold = 0.18f;
        [SerializeField, Range(0f, 1f)] private float maxAlphaAtZeroHp = 0.72f;
        [SerializeField] private Color darkBloodColor = new Color(0.60f, 0.45f, 0.04f, 1f);
        [SerializeField] private Color brightBloodColor = new Color(0.98f, 0.88f, 0.15f, 1f);

        [Header("--- Screen Edge Coverage ---")]
        [Tooltip("Inner clear radius just below the threshold (larger = thinner edge vignette).")]
        [SerializeField, Range(0.3f, 1.3f)] private float innerRadiusAtThreshold = 0.90f;
        [Tooltip("Inner clear radius near 0% HP (smaller = fills much more screen area inward).")]
        [SerializeField, Range(0.1f, 0.9f)] private float innerRadiusAtZeroHp = 0.48f;
        [SerializeField, Range(0.5f, 1.45f)] private float outerRadiusAtThreshold = 1.32f;
        [SerializeField, Range(0.35f, 1.3f)] private float outerRadiusAtZeroHp = 1.04f;
        [SerializeField, Range(0f, 0.35f)] private float edgeNoiseAmount = 0.14f;

        [Header("--- Dynamics & Heartbeat ---")]
        [SerializeField, Range(0.4f, 2f)] private float severityCurvePower = 0.85f;
        [SerializeField] private float fadeLerpSpeed = 8f;
        [SerializeField, Range(0f, 0.5f)] private float pulseStartRatio = 0.35f;
        [SerializeField] private float minPulseSpeed = 2.4f;
        [SerializeField] private float maxPulseSpeed = 5.4f;
        [SerializeField, Range(0f, 0.25f)] private float pulseAlphaBoost = 0.08f;

        private Material _runtimeMaterial;
        private float _targetSeverity;
        private float _currentSeverity;
        private float _currentHpRatio = 1f;

        private static readonly int SeverityProp = Shader.PropertyToID("_Severity");
        private static readonly int InnerRadiusProp = Shader.PropertyToID("_InnerRadius");
        private static readonly int OuterRadiusProp = Shader.PropertyToID("_OuterRadius");
        private static readonly int PulseProp = Shader.PropertyToID("_Pulse");
        private static readonly int EdgeNoiseProp = Shader.PropertyToID("_EdgeNoiseAmount");
        private static readonly int DarkColorProp = Shader.PropertyToID("_DarkColor");
        private static readonly int BrightColorProp = Shader.PropertyToID("_BrightColor");

        private void Awake()
        {
            if (_instance == null)
            {
                _instance = this;
            }
            else if (_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            EnsureUIHierarchy();
            FindPlayerHealth();
        }

        private void OnEnable()
        {
            FindPlayerHealth();
            SubscribeEvents();
            RefreshFromHealth(instant: true);
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            if (_runtimeMaterial != null)
            {
                Destroy(_runtimeMaterial);
                _runtimeMaterial = null;
            }
        }

        private void Start()
        {
            FindPlayerHealth();
            RefreshFromHealth(instant: true);
        }

        private void Update()
        {
            if (playerHealth == null)
            {
                FindPlayerHealth();
                if (playerHealth != null)
                {
                    SubscribeEvents();
                    RefreshFromHealth(instant: false);
                }
            }
            else
            {
                EvaluateTargetSeverity(playerHealth.CurrentHealth, playerHealth.MaxHealth);
            }

            _currentSeverity = Mathf.MoveTowards(_currentSeverity, _targetSeverity, Time.deltaTime * Mathf.Max(0.1f, fadeLerpSpeed * 0.2f));
            _currentSeverity = Mathf.Lerp(_currentSeverity, _targetSeverity, 1f - Mathf.Exp(-fadeLerpSpeed * Time.deltaTime));

            if (_targetSeverity <= 0.0001f && _currentSeverity < 0.002f)
            {
                _currentSeverity = 0f;
            }

            ApplyVisuals(_currentSeverity);
        }

        public void EnsureUIHierarchy()
        {
            rootRectTransform = GetComponent<RectTransform>();
            if (rootRectTransform == null) rootRectTransform = gameObject.AddComponent<RectTransform>();

            rootRectTransform.anchorMin = Vector2.zero;
            rootRectTransform.anchorMax = Vector2.one;
            rootRectTransform.offsetMin = Vector2.zero;
            rootRectTransform.offsetMax = Vector2.zero;
            rootRectTransform.localScale = Vector3.one;

            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            vignetteImage = GetComponent<Image>();
            if (vignetteImage == null) vignetteImage = gameObject.AddComponent<Image>();
            vignetteImage.sprite = null;
            vignetteImage.type = Image.Type.Simple;
            vignetteImage.color = Color.white;
            vignetteImage.raycastTarget = false;

            EnsureRuntimeMaterial();
            ApplyVisuals(0f);
        }

        public void RefreshFromHealth(bool instant = false)
        {
            if (playerHealth == null)
            {
                _currentHpRatio = 1f;
                _targetSeverity = 0f;
            }
            else
            {
                EvaluateTargetSeverity(playerHealth.CurrentHealth, playerHealth.MaxHealth);
            }

            if (instant)
            {
                _currentSeverity = _targetSeverity;
            }

            ApplyVisuals(_currentSeverity);
        }

        private void EnsureRuntimeMaterial()
        {
            if (_runtimeMaterial != null) return;

            if (vignetteMaterialTemplate != null)
            {
                _runtimeMaterial = new Material(vignetteMaterialTemplate);
            }
            else
            {
                Shader shader = Shader.Find("UI/BloodVignette");
                if (shader != null)
                {
                    _runtimeMaterial = new Material(shader);
                }
            }

            if (_runtimeMaterial != null && vignetteImage != null)
            {
                _runtimeMaterial.hideFlags = HideFlags.DontSave;
                vignetteImage.material = _runtimeMaterial;
            }
        }

        private void FindPlayerHealth()
        {
            if (playerHealth == null)
            {
                playerHealth = FindAnyObjectByType<PlayerHealth2D>();
            }
        }

        private void SubscribeEvents()
        {
            if (playerHealth != null)
            {
                playerHealth.onHealthChanged.RemoveListener(HandleHealthChanged);
                playerHealth.onHealthChanged.AddListener(HandleHealthChanged);
                playerHealth.onDeath.RemoveListener(HandleDeath);
                playerHealth.onDeath.AddListener(HandleDeath);
                playerHealth.onRespawn.RemoveListener(HandleRespawn);
                playerHealth.onRespawn.AddListener(HandleRespawn);
            }

            PlayerHealth2D.OnAnyPlayerDeath -= HandleDeath;
            PlayerHealth2D.OnAnyPlayerDeath += HandleDeath;
            PlayerHealth2D.OnAnyPlayerRespawn -= HandleRespawn;
            PlayerHealth2D.OnAnyPlayerRespawn += HandleRespawn;
        }

        private void UnsubscribeEvents()
        {
            if (playerHealth != null)
            {
                playerHealth.onHealthChanged.RemoveListener(HandleHealthChanged);
                playerHealth.onDeath.RemoveListener(HandleDeath);
                playerHealth.onRespawn.RemoveListener(HandleRespawn);
            }

            PlayerHealth2D.OnAnyPlayerDeath -= HandleDeath;
            PlayerHealth2D.OnAnyPlayerRespawn -= HandleRespawn;
        }

        private void HandleHealthChanged(float current, float max)
        {
            EvaluateTargetSeverity(current, max);
        }

        private void HandleDeath()
        {
            _currentHpRatio = 0f;
            _targetSeverity = 1f;
        }

        private void HandleRespawn()
        {
            FindPlayerHealth();
            RefreshFromHealth(instant: true);
        }

        private void EvaluateTargetSeverity(float current, float max)
        {
            _currentHpRatio = max > 0.001f ? Mathf.Clamp01(current / max) : 1f;

            if (_currentHpRatio >= healthThreshold)
            {
                _targetSeverity = 0f;
                return;
            }

            float normalizedDrop = Mathf.Clamp01((healthThreshold - _currentHpRatio) / Mathf.Max(0.01f, healthThreshold));
            _targetSeverity = Mathf.Pow(normalizedDrop, severityCurvePower);
        }

        private void ApplyVisuals(float severity)
        {
            if (vignetteImage == null || canvasGroup == null) return;

            bool visible = severity > 0.001f;
            if (vignetteImage.enabled != visible)
            {
                vignetteImage.enabled = visible;
            }

            if (!visible)
            {
                canvasGroup.alpha = 0f;
                return;
            }

            float pulse = 0f;
            if (_currentHpRatio < pulseStartRatio && pulseStartRatio > 0.001f)
            {
                float pulseT = Mathf.Clamp01((pulseStartRatio - _currentHpRatio) / pulseStartRatio);
                float pulseSpeed = Mathf.Lerp(minPulseSpeed, maxPulseSpeed, pulseT);
                pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed);
            }

            float alpha = Mathf.Lerp(minAlphaAtThreshold, maxAlphaAtZeroHp, severity) + pulse * pulseAlphaBoost * severity;
            canvasGroup.alpha = Mathf.Clamp01(alpha);

            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(SeverityProp, severity);
                _runtimeMaterial.SetFloat(InnerRadiusProp, Mathf.Lerp(innerRadiusAtThreshold, innerRadiusAtZeroHp, severity));
                _runtimeMaterial.SetFloat(OuterRadiusProp, Mathf.Lerp(outerRadiusAtThreshold, outerRadiusAtZeroHp, severity));
                _runtimeMaterial.SetFloat(PulseProp, pulse);
                _runtimeMaterial.SetFloat(EdgeNoiseProp, edgeNoiseAmount);
                _runtimeMaterial.SetColor(DarkColorProp, darkBloodColor);
                _runtimeMaterial.SetColor(BrightColorProp, brightBloodColor);
            }
            else
            {
                vignetteImage.color = Color.Lerp(darkBloodColor, brightBloodColor, severity);
            }
        }

        public static BloodVignetteUI EnsureExists(Canvas targetCanvas = null)
        {
            if (_instance != null) return _instance;

            if (targetCanvas == null)
            {
                targetCanvas = FindAnyObjectByType<Canvas>();
            }

            if (targetCanvas == null)
            {
                var cGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                targetCanvas = cGo.GetComponent<Canvas>();
                targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }

            Transform existing = targetCanvas.transform.Find("BloodVignette");
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject("BloodVignette");
                go.transform.SetParent(targetCanvas.transform, false);

                Transform focusVig = targetCanvas.transform.Find("FocusVignette");
                if (focusVig != null)
                {
                    go.transform.SetSiblingIndex(focusVig.GetSiblingIndex() + 1);
                }
                else
                {
                    go.transform.SetAsFirstSibling();
                }
            }

            var ui = go.GetComponent<BloodVignetteUI>();
            if (ui == null) ui = go.AddComponent<BloodVignetteUI>();
            ui.EnsureUIHierarchy();
            ui.RefreshFromHealth(instant: true);
            _instance = ui;
            return ui;
        }
    }
}
