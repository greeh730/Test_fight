// Assets/Scripts/Magic/EtherealRealmVisualController.cs
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using Combat;
using Combat.Background;
using Combat.Player;
using Combat.ProceduralGeneration;
using Combat.Props;
using Combat.UI;
using LevelGeneration;

namespace Magic
{
    /// <summary>
    /// Управляет визуальным стилем режима "Бесплотность" в духе IntroCutscene:
    /// - Анимация входа и выхода (золотисто-белая вспышка, ударное кольцо, виньетка, плавный масштаб примитивов).
    /// - Полное скрытие оригинальных моделей (включая модель игрока) и замена сцены на тёмную пустоту
    ///   с блуждающими белыми частицами Архе, светящейся жёлтой сферой героя (Custom/VoidSolarSphere),
    ///   светящимися красными примитивами врагов (Custom/VoidGeometricShape) и тонкими контурами платформ.
    /// </summary>
    [DisallowMultipleComponent]
    public class EtherealRealmVisualController : MonoBehaviour
    {
        private enum PrimitiveKind
        {
            Player = 0,
            EnemyMelee = 1,
            EnemyArcher = 2,
            Dummy = 3,
            Environment = 4,
            Prop = 5,
            PickupGreen = 6,
            PickupArcheOrb = 7,
            Hazard = 8,
            Projectile = 9
        }

        private struct HiddenRendererState
        {
            public bool origForceOff;
            public bool origEnabled;
        }

        private sealed class TrackedProxy
        {
            public Transform source;
            public Collider2D col;
            public SpriteRenderer sourceSpriteRenderer;
            public EnemyAIController2D enemy;
            public EnemyArcherAI2D archer;
            public Rigidbody2D rb;
            public GameObject proxyObj;
            public SpriteRenderer mainSr;
            public MaterialPropertyBlock mpb;
            public PrimitiveKind kind;
            public Vector3 baseScale;
            public float popProgress;
            public bool isFadingOut;
            public float baseCoreEmission;
            public float baseCoronaIntensity;
        }

        private sealed class ShockwaveEffect
        {
            public GameObject obj;
            public SpriteRenderer sr;
            public float elapsed;
            public float duration;
            public float startScale;
            public float endScale;
            public Color baseColor;
        }

        private sealed class AmbientMote
        {
            public Transform transform;
            public SpriteRenderer sr;
            public Vector2 position;
            public Vector2 velocity;
            public float baseAlpha;
            public float noiseSeedX;
            public float noiseSeedY;
            public float shimmerPhase;
            public float shimmerSpeed;
        }

        [Header("--- Длительность переходов ---")]
        [SerializeField] private float transitionInDuration = 0.50f;
        [SerializeField] private float transitionOutDuration = 0.46f;

        [Header("--- Ссылки на шейдеры (опционально) ---")]
        [SerializeField] private Shader solarSphereShader;
        [SerializeField] private Shader geometricShapeShader;

        [Header("--- Палитра пустоты (IntroCutscene) ---")]
        [SerializeField] private Color backdropColor = Color.black;
        [SerializeField] private Color environmentFillColor = new Color(0.015f, 0.018f, 0.028f, 1f);
        [SerializeField] private Color environmentLineColor = new Color(0.72f, 0.78f, 0.92f, 0.26f);

        [Header("--- Герой (Жёлтая сфера Иво) ---")]
        [SerializeField] private Color playerCoreColor = new Color(1.0f, 0.96f, 0.68f, 1f);
        [SerializeField] private Color playerEdgeColor = new Color(1.0f, 0.80f, 0.08f, 1f);
        [SerializeField] private Color playerCoronaColor = new Color(1.0f, 0.85f, 0.22f, 1f);

        [Header("--- Враги (Красные примитивы) ---")]
        [SerializeField] private Color enemyCoreColor = new Color(1.0f, 0.76f, 0.74f, 1f);
        [SerializeField] private Color enemyEdgeColor = new Color(0.94f, 0.14f, 0.20f, 1f);
        [SerializeField] private Color enemyCoronaColor = new Color(1.0f, 0.22f, 0.28f, 1f);
        [SerializeField] private Color dummyCoreColor = new Color(1.0f, 0.82f, 0.72f, 1f);
        [SerializeField] private Color dummyEdgeColor = new Color(0.85f, 0.32f, 0.22f, 1f);
        [SerializeField] private Color dummyCoronaColor = new Color(0.95f, 0.42f, 0.28f, 1f);

        [Header("--- Прочие объекты ---")]
        [SerializeField] private Color propCoreColor = new Color(0.74f, 0.90f, 1.0f, 1f);
        [SerializeField] private Color propEdgeColor = new Color(0.18f, 0.52f, 1.0f, 1f);
        [SerializeField] private Color propCoronaColor = new Color(0.26f, 0.62f, 1.0f, 1f);

        [SerializeField] private Color pickupCoreColor = new Color(0.70f, 1.0f, 0.76f, 1f);
        [SerializeField] private Color pickupEdgeColor = new Color(0.14f, 0.78f, 0.32f, 1f);
        [SerializeField] private Color pickupCoronaColor = new Color(0.22f, 0.88f, 0.42f, 1f);

        [SerializeField] private Color hazardCoreColor = new Color(1.0f, 0.74f, 0.88f, 1f);
        [SerializeField] private Color hazardEdgeColor = new Color(0.96f, 0.12f, 0.48f, 1f);
        [SerializeField] private Color hazardCoronaColor = new Color(1.0f, 0.24f, 0.58f, 1f);

        [Header("--- Частицы Архе на фоне ---")]
        [SerializeField] private int ambientMoteCount = 28;
        [SerializeField] private float moteMinScale = 0.045f;
        [SerializeField] private float moteMaxScale = 0.13f;

        [Header("--- Эффекты входа / выхода ---")]
        [SerializeField] private Color flashColor = new Color(1.0f, 0.96f, 0.78f, 0.80f);
        [SerializeField] private Color vignetteColor = new Color(0.12f, 0.14f, 0.22f, 0.45f);
        [SerializeField] private float dynamicScanInterval = 0.15f;

        public static EtherealRealmVisualController ActiveInstance { get; private set; }
        public bool IsRealmVisualActive => _isRealmVisualActive;

        private readonly Dictionary<Renderer, HiddenRendererState> _hiddenRenderers = new Dictionary<Renderer, HiddenRendererState>();
        private readonly List<Renderer> _hiddenRenderersList = new List<Renderer>();
        private readonly HashSet<Transform> _proxiedSources = new HashSet<Transform>();
        private readonly List<TrackedProxy> _proxies = new List<TrackedProxy>();
        private readonly List<ShockwaveEffect> _shockwaves = new List<ShockwaveEffect>();
        private readonly List<AmbientMote> _archeMotes = new List<AmbientMote>();

        private Transform _playerTransform;
        private GameObject _worldRoot;
        private GameObject _backdropObj;
        private GameObject _overlayCanvasObj;
        private Image _flashImage;
        private Image _vignetteImage;
        private Image _retroWipeImage;
        private Material _retroWipeMat;
        private Text _statusLabel;
        private GameObject _focusBarBgObj;
        private RectTransform _focusBarFillRt;
        private Image _focusBarFillImg;

        private Coroutine _transitionRoutine;
        private bool _isRealmVisualActive;
        private float _scanTimer;
        private float _pulseClock;
        private float _proxyScaleMultiplier = 1f;

        private static Material _unlitSpriteMat;
        private static Material _solarSphereMat;
        private static Material _geometricShapeMat;
        private static Sprite _fullQuadSprite;
        private static Sprite _circleSprite;
        private static Sprite _ringSprite;
        private static Sprite _squareSprite;
        private static Sprite _vignetteSprite;

        private static readonly int ShapeTypeId = Shader.PropertyToID("_ShapeType");
        private static readonly int SphereRadiusId = Shader.PropertyToID("_SphereRadius");
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
        private static readonly int CoreEmissionId = Shader.PropertyToID("_CoreEmission");
        private static readonly int EdgeBrightnessId = Shader.PropertyToID("_EdgeBrightness");
        private static readonly int DepthPowerId = Shader.PropertyToID("_DepthPower");
        private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");
        private static readonly int CoronaFalloffId = Shader.PropertyToID("_CoronaFalloff");
        private static readonly int WipeProgressId = Shader.PropertyToID("_Progress");
        private static readonly int WipePhaseId = Shader.PropertyToID("_Phase");
        private static readonly int WipeDirId = Shader.PropertyToID("_Direction");
        private static readonly int WipeTimeId = Shader.PropertyToID("_TimeSeed");
        private static readonly int WipeStripeAId = Shader.PropertyToID("_StripeA");
        private static readonly int WipeStripeBId = Shader.PropertyToID("_StripeB");
        private static readonly int WipeStripeCId = Shader.PropertyToID("_StripeC");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveInstance = null;
        }

        public static EtherealRealmVisualController GetOrCreate()
        {
            if (ActiveInstance != null) return ActiveInstance;

#if UNITY_6000_0_OR_NEWER
            ActiveInstance = FindAnyObjectByType<EtherealRealmVisualController>();
#else
            ActiveInstance = FindObjectOfType<EtherealRealmVisualController>();
#endif
            if (ActiveInstance != null) return ActiveInstance;

            var go = new GameObject("[EtherealRealmVisualController]");
            ActiveInstance = go.AddComponent<EtherealRealmVisualController>();
            return ActiveInstance;
        }

        private void Awake()
        {
            if (ActiveInstance != null && ActiveInstance != this)
            {
                Destroy(gameObject);
                return;
            }
            ActiveInstance = this;
        }

        private void OnDisable()
        {
            ForceImmediateRestore();
        }

        private void OnDestroy()
        {
            ForceImmediateRestore();
            if (_retroWipeMat != null)
            {
                Destroy(_retroWipeMat);
                _retroWipeMat = null;
            }
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }
        }

        public void EnterEtherealRealm(Transform playerTransform)
        {
            _playerTransform = playerTransform;
            EnsureAssets();
            EnsureOverlayCanvas();

            if (_transitionRoutine != null)
            {
                StopCoroutine(_transitionRoutine);
            }
            _transitionRoutine = StartCoroutine(EnterTransitionRoutine(playerTransform));
        }

        public void ExitEtherealRealm(Transform playerTransform)
        {
            _playerTransform = playerTransform != null ? playerTransform : _playerTransform;
            EnsureAssets();
            EnsureOverlayCanvas();

            if (_transitionRoutine != null)
            {
                StopCoroutine(_transitionRoutine);
            }
            _transitionRoutine = StartCoroutine(ExitTransitionRoutine(_playerTransform));
        }

        public void ForceImmediateRestore()
        {
            if (_transitionRoutine != null)
            {
                StopCoroutine(_transitionRoutine);
                _transitionRoutine = null;
            }

            _isRealmVisualActive = false;
            _proxyScaleMultiplier = 1f;

            RestoreAllOriginalRenderers();
            DestroyAllProxiesAndRoots();
            ClearShockwaves();

            SetFlashAlpha(0f);
            SetVignetteAlpha(0f);
            SetRetroWipe(0f, 0f, 1f);
            if (_retroWipeImage != null)
            {
                _retroWipeImage.gameObject.SetActive(false);
            }
            if (_overlayCanvasObj != null)
            {
                _overlayCanvasObj.SetActive(false);
            }
        }

        private IEnumerator EnterTransitionRoutine(Transform playerTransform)
        {
            if (_overlayCanvasObj != null) _overlayCanvasObj.SetActive(true);
            SetStatusLabelVisible(false);
            SetFlashAlpha(0f);

            SetRetroWipePalette(
                new Color(1.0f, 0.88f, 0.25f, 1f),
                new Color(0.58f, 0.24f, 1.0f, 1f),
                new Color(0.96f, 0.98f, 1.0f, 1f));

            float dur = Mathf.Max(0.24f, transitionInDuration);
            float coverDur = dur * 0.46f;
            float holdDur = 0.035f;
            float revealDur = Mathf.Max(0.10f, dur - coverDur - holdDur);

            if (_retroWipeImage != null)
            {
                _retroWipeImage.gameObject.SetActive(true);
            }

            float elapsed = 0f;
            while (elapsed < coverDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, coverDur));
                SetRetroWipe(t, 1f, 1f);
                yield return null;
            }
            SetRetroWipe(1f, 1f, 1f);

            ApplyPrimitiveWorld(playerTransform);
            SetStatusLabelVisible(true);
            SetVignetteAlpha(vignetteColor.a);

            float holdElapsed = 0f;
            while (holdElapsed < holdDur)
            {
                holdElapsed += Time.unscaledDeltaTime;
                SetRetroWipe(1f, 1f, 1f);
                yield return null;
            }

            float revealElapsed = 0f;
            while (revealElapsed < revealDur)
            {
                revealElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(revealElapsed / revealDur);
                SetRetroWipe(t, 2f, 1f);
                yield return null;
            }

            SetRetroWipe(0f, 0f, 1f);
            if (_retroWipeImage != null)
            {
                _retroWipeImage.gameObject.SetActive(false);
            }
            SetVignetteAlpha(vignetteColor.a);
            _transitionRoutine = null;
        }

        private IEnumerator ExitTransitionRoutine(Transform playerTransform)
        {
            if (_overlayCanvasObj != null) _overlayCanvasObj.SetActive(true);
            SetStatusLabelVisible(false);
            SetFlashAlpha(0f);

            SetRetroWipePalette(
                new Color(0.55f, 0.92f, 1.0f, 1f),
                new Color(0.76f, 0.44f, 1.0f, 1f),
                new Color(1.0f, 0.95f, 0.72f, 1f));

            float dur = Mathf.Max(0.24f, transitionOutDuration);
            float coverDur = dur * 0.46f;
            float holdDur = 0.035f;
            float revealDur = Mathf.Max(0.10f, dur - coverDur - holdDur);

            if (_retroWipeImage != null)
            {
                _retroWipeImage.gameObject.SetActive(true);
            }

            float elapsed = 0f;
            while (elapsed < coverDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, coverDur));
                SetRetroWipe(t, 1f, -1f);
                yield return null;
            }
            SetRetroWipe(1f, 1f, -1f);

            _isRealmVisualActive = false;
            _proxyScaleMultiplier = 1f;
            RestoreAllOriginalRenderers();
            DestroyAllProxiesAndRoots();
            SetVignetteAlpha(0f);

            float holdElapsed = 0f;
            while (holdElapsed < holdDur)
            {
                holdElapsed += Time.unscaledDeltaTime;
                SetRetroWipe(1f, 1f, -1f);
                yield return null;
            }

            float revealElapsed = 0f;
            while (revealElapsed < revealDur)
            {
                revealElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(revealElapsed / revealDur);
                SetRetroWipe(t, 2f, -1f);
                yield return null;
            }

            SetRetroWipe(0f, 0f, -1f);
            if (_retroWipeImage != null)
            {
                _retroWipeImage.gameObject.SetActive(false);
            }
            if (_overlayCanvasObj != null) _overlayCanvasObj.SetActive(false);
            _transitionRoutine = null;
        }

        private void SetRetroWipePalette(Color stripeA, Color stripeB, Color stripeC)
        {
            if (_retroWipeMat == null) return;
            _retroWipeMat.SetColor(WipeStripeAId, stripeA);
            _retroWipeMat.SetColor(WipeStripeBId, stripeB);
            _retroWipeMat.SetColor(WipeStripeCId, stripeC);
        }

        private void SetRetroWipe(float progress, float phase, float direction)
        {
            if (_retroWipeMat == null) return;
            _retroWipeMat.SetFloat(WipeProgressId, Mathf.Clamp01(progress));
            _retroWipeMat.SetFloat(WipePhaseId, phase);
            _retroWipeMat.SetFloat(WipeDirId, direction);
            _retroWipeMat.SetFloat(WipeTimeId, Time.unscaledTime);
        }

        private void ApplyPrimitiveWorld(Transform playerTransform)
        {
            RestoreAllOriginalRenderers();
            DestroyAllProxiesAndRoots();

            _isRealmVisualActive = true;
            _proxyScaleMultiplier = 1f;
            _scanTimer = dynamicScanInterval;

            _worldRoot = new GameObject("EtherealPrimitiveWorld");
            BuildBlackVoidBackdrop();
            SpawnAmbientArcheMotes();
            ScanAndSimplifySceneRenderers(playerTransform);
        }

        private void BuildBlackVoidBackdrop()
        {
            _backdropObj = new GameObject("EtherealVoidBackdrop");
            _backdropObj.transform.SetParent(_worldRoot.transform, false);
            var bgSr = _backdropObj.AddComponent<SpriteRenderer>();
            bgSr.sprite = _squareSprite;
            bgSr.sharedMaterial = _unlitSpriteMat;
            bgSr.color = backdropColor;
            bgSr.sortingOrder = -900;
            _backdropObj.transform.localScale = new Vector3(160f, 100f, 1f);

            SyncBackdropToCamera();
        }

        private void SpawnAmbientArcheMotes()
        {
            _archeMotes.Clear();
            Camera cam = Camera.main;
            Vector3 center = cam != null ? cam.transform.position : Vector3.zero;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize + 1.5f : 7.5f;
            float halfW = cam != null && cam.orthographic ? halfH * cam.aspect + 1.5f : 13.5f;

            for (int i = 0; i < ambientMoteCount; i++)
            {
                var moteObj = new GameObject($"EtherealArcheMote_{i}");
                moteObj.transform.SetParent(_worldRoot.transform, false);

                float x = center.x + UnityEngine.Random.Range(-halfW, halfW);
                float y = center.y + UnityEngine.Random.Range(-halfH, halfH);
                float scale = UnityEngine.Random.Range(moteMinScale, moteMaxScale);
                float alpha = UnityEngine.Random.Range(0.35f, 0.95f);

                moteObj.transform.position = new Vector3(x, y, 0f);
                moteObj.transform.localScale = new Vector3(scale, scale, 1f);

                var sr = moteObj.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = _unlitSpriteMat;
                sr.sprite = _circleSprite;
                sr.color = new Color(0.95f, 0.97f, 1f, alpha);
                sr.sortingOrder = -850;

                _archeMotes.Add(new AmbientMote
                {
                    transform = moteObj.transform,
                    sr = sr,
                    position = new Vector2(x, y),
                    velocity = Vector2.zero,
                    baseAlpha = alpha,
                    noiseSeedX = UnityEngine.Random.Range(0f, 1000f),
                    noiseSeedY = UnityEngine.Random.Range(0f, 1000f),
                    shimmerPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    shimmerSpeed = UnityEngine.Random.Range(1.4f, 3.2f)
                });
            }
        }

        private void UpdateAmbientArcheMotes(float dt)
        {
            if (_archeMotes.Count == 0) return;

            Camera cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            float halfH = cam != null && cam.orthographic ? cam.orthographicSize + 1.5f : 7.5f;
            float halfW = cam != null && cam.orthographic ? halfH * cam.aspect + 1.5f : 13.5f;
            float t = Time.unscaledTime;

            for (int i = 0; i < _archeMotes.Count; i++)
            {
                AmbientMote m = _archeMotes[i];
                if (m.transform == null) continue;

                float nx = Mathf.PerlinNoise(m.noiseSeedX, t * 0.28f) * 2f - 1f;
                float ny = Mathf.PerlinNoise(m.noiseSeedY, t * 0.28f) * 2f - 1f;
                m.velocity += new Vector2(nx, ny) * (0.45f * dt);
                m.velocity *= Mathf.Exp(-2.2f * dt);
                if (m.velocity.sqrMagnitude > 0.16f)
                {
                    m.velocity = m.velocity.normalized * 0.4f;
                }
                m.position += m.velocity * dt;

                if (m.position.x < camPos.x - halfW) m.position.x += halfW * 2f;
                else if (m.position.x > camPos.x + halfW) m.position.x -= halfW * 2f;
                if (m.position.y < camPos.y - halfH) m.position.y += halfH * 2f;
                else if (m.position.y > camPos.y + halfH) m.position.y -= halfH * 2f;

                m.transform.position = new Vector3(m.position.x, m.position.y, 0f);

                if (m.sr != null)
                {
                    float shimmer = Mathf.Sin(t * m.shimmerSpeed + m.shimmerPhase) * 0.12f;
                    Color c = m.sr.color;
                    c.a = Mathf.Clamp(m.baseAlpha + shimmer, 0.2f, 1f);
                    m.sr.color = c;
                }
            }
        }

        private void ScanAndSimplifySceneRenderers(Transform playerTransform)
        {
#if UNITY_6000_0_OR_NEWER
            Renderer[] allRenderers = FindObjectsByType<Renderer>();
#else
            Renderer[] allRenderers = FindObjectsOfType<Renderer>();
#endif

            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (ShouldSkipRenderer(r)) continue;

                HideOriginalRenderer(r);

                Transform ownerRoot = ResolveSemanticOwner(r.transform, playerTransform, out PrimitiveKind kind);
                if (ownerRoot != null && !_proxiedSources.Contains(ownerRoot))
                {
                    CreateProxyForOwner(ownerRoot, r, kind);
                }
            }

            if (playerTransform != null)
            {
                Renderer[] playerRenderers = playerTransform.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < playerRenderers.Length; i++)
                {
                    Renderer pr = playerRenderers[i];
                    if (pr != null && !ShouldSkipRenderer(pr))
                    {
                        HideOriginalRenderer(pr);
                    }
                }

                if (!_proxiedSources.Contains(playerTransform))
                {
                    CreateProxyForOwner(playerTransform, playerTransform.GetComponent<Renderer>(), PrimitiveKind.Player);
                }
            }
        }

        private void HideOriginalRenderer(Renderer r)
        {
            if (r == null) return;
            if (!_hiddenRenderers.ContainsKey(r))
            {
                _hiddenRenderers[r] = new HiddenRendererState
                {
                    origForceOff = r.forceRenderingOff,
                    origEnabled = r.enabled
                };
                _hiddenRenderersList.Add(r);
            }

            r.forceRenderingOff = true;
            r.enabled = false;
        }

        private bool ShouldSkipRenderer(Renderer r)
        {
            if (r == null) return true;
            if (_worldRoot != null && r.transform.IsChildOf(_worldRoot.transform)) return true;

            for (int i = 0; i < _shockwaves.Count; i++)
            {
                if (_shockwaves[i].obj != null && r.transform.IsChildOf(_shockwaves[i].obj.transform))
                {
                    return true;
                }
            }

            if (r.GetComponentInParent<Canvas>() != null) return true;
            if (r.GetComponent<CursorTrailController>() != null || r.GetComponentInParent<CursorTrailController>() != null) return true;
            if (IsDescendantOfNamed(r.transform, "Player_MagicCards_Visual")) return true;
            if (r.GetComponentInParent<SoulLinkTether>() != null || r.gameObject.name.StartsWith("SoulLink")) return true;
            if (r.gameObject.name.StartsWith("MagicVfx_")) return true;
            if (r.gameObject.name == "Combat_FloatingText") return true;

            return false;
        }

        private static bool IsDescendantOfNamed(Transform t, string nameSubstring)
        {
            while (t != null)
            {
                if (t.name.Contains(nameSubstring)) return true;
                t = t.parent;
            }
            return false;
        }

        private static Transform ResolveSemanticOwner(Transform t, Transform playerTransform, out PrimitiveKind kind)
        {
            if (playerTransform != null && (t == playerTransform || t.IsChildOf(playerTransform)))
            {
                kind = PrimitiveKind.Player;
                return playerTransform;
            }

            var pc = t.GetComponentInParent<PlayerController2D>();
            if (pc != null)
            {
                kind = PrimitiveKind.Player;
                return pc.transform;
            }

            var archer = t.GetComponentInParent<EnemyArcherAI2D>();
            if (archer != null)
            {
                kind = PrimitiveKind.EnemyArcher;
                return archer.transform;
            }

            var enemy = t.GetComponentInParent<EnemyAIController2D>();
            if (enemy != null)
            {
                kind = PrimitiveKind.EnemyMelee;
                return enemy.transform;
            }

            var dummy = t.GetComponentInParent<CombatDummy2D>();
            if (dummy != null)
            {
                kind = PrimitiveKind.Dummy;
                return dummy.transform;
            }

            var arrow = t.GetComponentInParent<ArcherArrowProjectile>();
            if (arrow != null)
            {
                kind = PrimitiveKind.Projectile;
                return arrow.transform;
            }

            var fireball = t.GetComponentInParent<FireballProjectile>();
            if (fireball != null)
            {
                kind = PrimitiveKind.Projectile;
                return fireball.transform;
            }

            var kunai = t.GetComponentInParent<KunaiProjectile>();
            if (kunai != null)
            {
                kind = PrimitiveKind.Projectile;
                return kunai.transform;
            }

            var trap = t.GetComponentInParent<CombatTrap2D>();
            if (trap != null)
            {
                kind = PrimitiveKind.Hazard;
                return trap.transform;
            }

            var hazard = t.GetComponentInParent<ArenaHazard2D>();
            if (hazard != null)
            {
                kind = PrimitiveKind.Hazard;
                return hazard.transform;
            }

            var arche = t.GetComponentInParent<ArcheParticlePickup>();
            if (arche != null)
            {
                kind = PrimitiveKind.PickupArcheOrb;
                return arche.transform;
            }

            var potion = t.GetComponentInParent<HealingPotionPickup>();
            if (potion != null)
            {
                kind = PrimitiveKind.PickupGreen;
                return potion.transform;
            }

            var barrel = t.GetComponentInParent<DestructibleBarrel>();
            if (barrel != null)
            {
                kind = PrimitiveKind.Prop;
                return barrel.transform;
            }

            if (t.GetComponentInParent<ParallaxBackgroundController2D>() != null)
            {
                kind = PrimitiveKind.Environment;
                return null;
            }

            Collider2D col = t.GetComponent<Collider2D>();
            if (col != null && !col.isTrigger && (t.GetComponent<SpriteRenderer>() != null || t.GetComponent<TilemapRenderer>() != null))
            {
                kind = PrimitiveKind.Environment;
                return t;
            }

            kind = PrimitiveKind.Environment;
            return null;
        }

        private void CreateProxyForOwner(Transform owner, Renderer sourceRenderer, PrimitiveKind kind)
        {
            if (owner == null || _worldRoot == null) return;
            if (kind == PrimitiveKind.EnemyMelee || kind == PrimitiveKind.EnemyArcher)
            {
                var e = owner.GetComponent<EnemyAIController2D>();
                if (e != null && e.IsDead) return;
            }

            _proxiedSources.Add(owner);

            Collider2D col = owner.GetComponent<Collider2D>();
            Bounds bounds = GetSemanticBounds(owner, col, sourceRenderer);

            var proxyObj = new GameObject($"Proxy_{kind}_{owner.name}");
            proxyObj.transform.SetParent(_worldRoot.transform, false);
            proxyObj.transform.position = new Vector3(bounds.center.x, bounds.center.y, 0f);

            SpriteRenderer mainSr = null;
            MaterialPropertyBlock mpb = null;
            Vector3 baseScale = Vector3.one;
            float baseEmission = 2.4f;
            float baseCorona = 0.55f;

            switch (kind)
            {
                case PrimitiveKind.Player:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.45f, 1.9f, 2.7f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.8f;
                    baseCorona = 0.65f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupSolarSphereRenderer(mainSr, out mpb, playerCoreColor, playerEdgeColor, playerCoronaColor, baseEmission, 0.72f, 1.85f, baseCorona, 4.6f, 0.42f, 120);
                    AttachSolarTrail(proxyObj, playerCoreColor, playerEdgeColor, playerCoronaColor);
                    break;
                }

                case PrimitiveKind.EnemyArcher:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.5f, 1.8f, 3.0f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.35f;
                    baseCorona = 0.56f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupGeometricShapeRenderer(mainSr, out mpb, 0f, enemyCoreColor, enemyEdgeColor, enemyCoronaColor, baseEmission, 0.78f, 1.65f, baseCorona, 4.8f, 110);
                    break;
                }

                case PrimitiveKind.EnemyMelee:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.45f, 1.75f, 2.9f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.35f;
                    baseCorona = 0.56f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupGeometricShapeRenderer(mainSr, out mpb, 2f, enemyCoreColor, enemyEdgeColor, enemyCoronaColor, baseEmission, 0.78f, 1.65f, baseCorona, 4.8f, 110);
                    break;
                }

                case PrimitiveKind.Dummy:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.35f, 1.6f, 2.6f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.0f;
                    baseCorona = 0.46f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupGeometricShapeRenderer(mainSr, out mpb, 2f, dummyCoreColor, dummyEdgeColor, dummyCoronaColor, baseEmission, 0.75f, 1.65f, baseCorona, 5.0f, 105);
                    break;
                }

                case PrimitiveKind.Prop:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.35f, 1.2f, 2.5f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.0f;
                    baseCorona = 0.45f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupGeometricShapeRenderer(mainSr, out mpb, 2f, propCoreColor, propEdgeColor, propCoronaColor, baseEmission, 0.78f, 1.65f, baseCorona, 5.2f, 95);
                    break;
                }

                case PrimitiveKind.PickupGreen:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.4f, 0.9f, 1.6f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.15f;
                    baseCorona = 0.50f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupGeometricShapeRenderer(mainSr, out mpb, 1f, pickupCoreColor, pickupEdgeColor, pickupCoronaColor, baseEmission, 0.78f, 1.65f, baseCorona, 5.2f, 100);
                    break;
                }

                case PrimitiveKind.PickupArcheOrb:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.45f, 0.95f, 1.65f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.9f;
                    baseCorona = 0.55f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupSolarSphereRenderer(mainSr, out mpb, Color.white, new Color(0.76f, 0.85f, 1f, 1f), new Color(0.85f, 0.92f, 1f, 1f), baseEmission, 0.62f, 1.85f, baseCorona, 5.2f, 0.42f, 100);
                    break;
                }

                case PrimitiveKind.Hazard:
                {
                    float quadSize = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.y) * 1.35f, 1.0f, 2.4f);
                    baseScale = new Vector3(quadSize, quadSize, 1f);
                    baseEmission = 2.2f;
                    baseCorona = 0.52f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupGeometricShapeRenderer(mainSr, out mpb, 0f, hazardCoreColor, hazardEdgeColor, hazardCoronaColor, baseEmission, 0.78f, 1.65f, baseCorona, 5.0f, 100);
                    break;
                }

                case PrimitiveKind.Projectile:
                {
                    baseScale = new Vector3(0.9f, 0.9f, 1f);
                    baseEmission = 2.7f;
                    baseCorona = 0.62f;

                    mainSr = proxyObj.AddComponent<SpriteRenderer>();
                    SetupSolarSphereRenderer(mainSr, out mpb, new Color(1f, 0.86f, 0.72f, 1f), new Color(1f, 0.34f, 0.14f, 1f), new Color(1f, 0.45f, 0.18f, 1f), baseEmission, 0.75f, 1.7f, baseCorona, 5.0f, 0.36f, 115);
                    break;
                }

                case PrimitiveKind.Environment:
                default:
                {
                    float w = Mathf.Max(0.15f, bounds.size.x);
                    float h = Mathf.Max(0.15f, bounds.size.y);
                    baseScale = Vector3.one;

                    var fillObj = new GameObject("Fill");
                    fillObj.transform.SetParent(proxyObj.transform, false);
                    fillObj.transform.localScale = new Vector3(w, h, 1f);
                    mainSr = fillObj.AddComponent<SpriteRenderer>();
                    mainSr.sprite = _squareSprite;
                    mainSr.sharedMaterial = _unlitSpriteMat;
                    mainSr.color = environmentFillColor;
                    mainSr.sortingOrder = 10;

                    var lr = proxyObj.AddComponent<LineRenderer>();
                    lr.useWorldSpace = false;
                    lr.loop = true;
                    lr.positionCount = 4;
                    lr.startWidth = 0.045f;
                    lr.endWidth = 0.045f;
                    lr.sharedMaterial = _unlitSpriteMat;
                    lr.startColor = environmentLineColor;
                    lr.endColor = environmentLineColor;
                    lr.sortingOrder = 11;
                    lr.numCornerVertices = 2;

                    float hw = w * 0.5f;
                    float hh = h * 0.5f;
                    lr.SetPosition(0, new Vector3(-hw, -hh, 0f));
                    lr.SetPosition(1, new Vector3(-hw, hh, 0f));
                    lr.SetPosition(2, new Vector3(hw, hh, 0f));
                    lr.SetPosition(3, new Vector3(hw, -hh, 0f));
                    break;
                }
            }

            proxyObj.transform.localScale = baseScale * 0.12f;

            _proxies.Add(new TrackedProxy
            {
                source = owner,
                col = col,
                sourceSpriteRenderer = sourceRenderer as SpriteRenderer,
                enemy = owner.GetComponent<EnemyAIController2D>(),
                archer = owner.GetComponent<EnemyArcherAI2D>(),
                rb = owner.GetComponent<Rigidbody2D>(),
                proxyObj = proxyObj,
                mainSr = mainSr,
                mpb = mpb,
                kind = kind,
                baseScale = baseScale,
                popProgress = 0f,
                isFadingOut = false,
                baseCoreEmission = baseEmission,
                baseCoronaIntensity = baseCorona
            });
        }

        private void SetupSolarSphereRenderer(
            SpriteRenderer sr,
            out MaterialPropertyBlock mpb,
            Color core,
            Color edge,
            Color corona,
            float coreEmission,
            float edgeBrightness,
            float depthPower,
            float coronaIntensity,
            float coronaFalloff,
            float sphereRadius,
            int sortingOrder)
        {
            sr.sortingOrder = sortingOrder;
            if (_solarSphereMat != null)
            {
                sr.sprite = _fullQuadSprite;
                sr.sharedMaterial = _solarSphereMat;
                sr.color = Color.white;

                mpb = new MaterialPropertyBlock();
                sr.GetPropertyBlock(mpb);
                mpb.SetFloat(SphereRadiusId, sphereRadius);
                mpb.SetColor(CoreColorId, core);
                mpb.SetColor(EdgeColorId, edge);
                mpb.SetColor(CoronaColorId, corona);
                mpb.SetFloat(CoreEmissionId, coreEmission);
                mpb.SetFloat(EdgeBrightnessId, edgeBrightness);
                mpb.SetFloat(DepthPowerId, depthPower);
                mpb.SetFloat(CoronaIntensityId, coronaIntensity);
                mpb.SetFloat(CoronaFalloffId, coronaFalloff);
                sr.SetPropertyBlock(mpb);
            }
            else
            {
                sr.sprite = _circleSprite;
                sr.sharedMaterial = _unlitSpriteMat;
                sr.color = edge;
                mpb = null;
            }
        }

        private void SetupGeometricShapeRenderer(
            SpriteRenderer sr,
            out MaterialPropertyBlock mpb,
            float shapeType,
            Color core,
            Color edge,
            Color corona,
            float coreEmission,
            float edgeBrightness,
            float depthPower,
            float coronaIntensity,
            float coronaFalloff,
            int sortingOrder)
        {
            sr.sortingOrder = sortingOrder;
            if (_geometricShapeMat != null)
            {
                sr.sprite = _fullQuadSprite;
                sr.sharedMaterial = _geometricShapeMat;
                sr.color = Color.white;

                mpb = new MaterialPropertyBlock();
                sr.GetPropertyBlock(mpb);
                mpb.SetFloat(ShapeTypeId, shapeType);
                mpb.SetColor(CoreColorId, core);
                mpb.SetColor(EdgeColorId, edge);
                mpb.SetColor(CoronaColorId, corona);
                mpb.SetFloat(CoreEmissionId, coreEmission);
                mpb.SetFloat(EdgeBrightnessId, edgeBrightness);
                mpb.SetFloat(DepthPowerId, depthPower);
                mpb.SetFloat(CoronaIntensityId, coronaIntensity);
                mpb.SetFloat(CoronaFalloffId, coronaFalloff);
                sr.SetPropertyBlock(mpb);
            }
            else
            {
                sr.sprite = _squareSprite;
                sr.sharedMaterial = _unlitSpriteMat;
                sr.color = edge;
                mpb = null;
            }
        }

        private void AttachSolarTrail(GameObject targetObj, Color core, Color edge, Color corona)
        {
            var trailObj = new GameObject("SphereMotionTrail");
            trailObj.transform.SetParent(targetObj.transform, false);

            var tr = trailObj.AddComponent<TrailRenderer>();
            tr.time = 0.28f;
            tr.minVertexDistance = 0.04f;
            tr.startWidth = 0.42f;
            tr.endWidth = 0.02f;
            tr.sortingOrder = 118;
            tr.sharedMaterial = _unlitSpriteMat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.numCapVertices = 4;

            Color head = Color.Lerp(core, edge, 0.35f);
            Color mid = Color.Lerp(edge, corona, 0.5f);
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(head, 0f),
                    new GradientColorKey(mid, 0.45f),
                    new GradientColorKey(corona, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.52f, 0f),
                    new GradientAlphaKey(0.22f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                }
            );
            tr.colorGradient = grad;
        }

        private void LateUpdate()
        {
            UpdateShockwaves();

            if (!_isRealmVisualActive) return;

            float dt = Time.unscaledDeltaTime;
            _pulseClock += dt;

            EnforceHiddenRenderers();
            SyncBackdropToCamera();
            UpdateAmbientArcheMotes(dt);
            UpdateTrackedProxies(dt);
            UpdateLowFocusWarning();

            _scanTimer -= dt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = dynamicScanInterval;
                ScanAndSimplifySceneRenderers(_playerTransform);
            }
        }

        private void EnforceHiddenRenderers()
        {
            for (int i = _hiddenRenderersList.Count - 1; i >= 0; i--)
            {
                Renderer r = _hiddenRenderersList[i];
                if (r == null)
                {
                    _hiddenRenderersList.RemoveAt(i);
                    continue;
                }

                if (!r.forceRenderingOff) r.forceRenderingOff = true;
                if (r.enabled) r.enabled = false;
            }
        }

        private void UpdateTrackedProxies(float dt)
        {
            float focusRatio = 1f;
            if (EtherealSpell.ActiveInstance != null && EtherealSpell.IsPlayerEthereal)
            {
                focusRatio = EtherealSpell.ActiveInstance.RemainingDurationRatio01;
            }
            bool lowFocus = focusRatio < 0.25f;

            for (int i = _proxies.Count - 1; i >= 0; i--)
            {
                TrackedProxy p = _proxies[i];
                if (p.source == null || !p.source.gameObject.activeInHierarchy || p.proxyObj == null)
                {
                    if (p.proxyObj != null) Destroy(p.proxyObj);
                    _proxies.RemoveAt(i);
                    continue;
                }

                if (p.enemy != null && p.enemy.IsDead)
                {
                    p.isFadingOut = true;
                }

                if (p.isFadingOut)
                {
                    if (p.mainSr != null)
                    {
                        Color c = p.mainSr.color;
                        c.a = Mathf.MoveTowards(c.a, 0f, dt * 4f);
                        p.mainSr.color = c;
                    }
                    p.proxyObj.transform.localScale = Vector3.MoveTowards(p.proxyObj.transform.localScale, Vector3.zero, dt * 3f);

                    if (p.mainSr == null || p.mainSr.color.a <= 0.02f)
                    {
                        Destroy(p.proxyObj);
                        _proxies.RemoveAt(i);
                    }
                    continue;
                }

                p.proxyObj.transform.position = GetProxyCenter(p);
                p.popProgress = Mathf.Min(1f, p.popProgress + dt * 4.8f);
                float popCurve = EvaluateSmoothAppear(p.popProgress);

                Vector3 targetScale = p.baseScale;
                if (p.kind == PrimitiveKind.Player)
                {
                    float breathWave = Mathf.Sin(_pulseClock * (lowFocus ? 9.5f : 2.1f));
                    targetScale *= 1f + 0.032f * breathWave;

                    if (p.mpb != null && p.mainSr != null)
                    {
                        float coronaBoost = lowFocus ? (0.35f * (0.5f + 0.5f * breathWave)) : (0.08f * breathWave);
                        float emissionBoost = lowFocus ? (0.5f * breathWave) : (0.15f * breathWave);
                        p.mainSr.GetPropertyBlock(p.mpb);
                        p.mpb.SetFloat(CoronaIntensityId, Mathf.Max(0.15f, p.baseCoronaIntensity + coronaBoost));
                        p.mpb.SetFloat(CoreEmissionId, Mathf.Max(1.0f, p.baseCoreEmission + emissionBoost));
                        p.mainSr.SetPropertyBlock(p.mpb);
                    }
                }
                else if (p.kind == PrimitiveKind.EnemyArcher && p.archer != null)
                {
                    float tilt = p.archer.FacingDirection < 0f ? 10f : -10f;
                    p.proxyObj.transform.rotation = Quaternion.Euler(0f, 0f, tilt);
                }
                else if (p.kind == PrimitiveKind.Environment)
                {
                    p.proxyObj.transform.rotation = p.source.rotation;
                }

                p.proxyObj.transform.localScale = targetScale * (popCurve * _proxyScaleMultiplier);
            }
        }

        private void UpdateLowFocusWarning()
        {
            if (_vignetteImage == null || _transitionRoutine != null) return;

            float ratio = 1f;
            if (EtherealSpell.ActiveInstance != null && EtherealSpell.IsPlayerEthereal)
            {
                ratio = EtherealSpell.ActiveInstance.RemainingDurationRatio01;
            }

            float alpha = vignetteColor.a;
            if (ratio < 0.25f)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(_pulseClock * 9.5f);
                alpha = Mathf.Lerp(vignetteColor.a, Mathf.Min(0.75f, vignetteColor.a * 1.65f), wave);
            }
            SetVignetteAlpha(alpha);

            if (_focusBarFillRt != null && _focusBarFillImg != null)
            {
                _focusBarFillRt.localScale = new Vector3(ratio, 1f, 1f);
                if (ratio < 0.25f)
                {
                    float wave = 0.5f + 0.5f * Mathf.Sin(_pulseClock * 11f);
                    _focusBarFillImg.color = Color.Lerp(new Color(1f, 0.28f, 0.22f, 0.95f), new Color(1f, 0.65f, 0.2f, 1f), wave);
                }
                else
                {
                    _focusBarFillImg.color = new Color(1f, 0.90f, 0.28f, 0.95f);
                }
            }
        }

        private void SyncBackdropToCamera()
        {
            Camera cam = Camera.main;
            if (cam == null || _backdropObj == null) return;

            Vector3 camPos = cam.transform.position;
            _backdropObj.transform.position = new Vector3(camPos.x, camPos.y, 0f);
        }

        private void SpawnShockwave(Vector3 center, float startScale, float endScale, float duration, Color color)
        {
            var go = new GameObject("EtherealShockwaveRing");
            go.transform.position = center;
            go.transform.localScale = Vector3.one * startScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = _unlitSpriteMat;
            sr.sprite = _ringSprite;
            sr.color = color;
            sr.sortingOrder = 400;

            _shockwaves.Add(new ShockwaveEffect
            {
                obj = go,
                sr = sr,
                elapsed = 0f,
                duration = Mathf.Max(0.08f, duration),
                startScale = startScale,
                endScale = endScale,
                baseColor = color
            });
        }

        private void UpdateShockwaves()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = _shockwaves.Count - 1; i >= 0; i--)
            {
                ShockwaveEffect sw = _shockwaves[i];
                if (sw.obj == null)
                {
                    _shockwaves.RemoveAt(i);
                    continue;
                }

                sw.elapsed += dt;
                float t = Mathf.Clamp01(sw.elapsed / sw.duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                float scale = Mathf.Lerp(sw.startScale, sw.endScale, eased);
                sw.obj.transform.localScale = new Vector3(scale, scale, 1f);

                Color c = sw.baseColor;
                c.a = sw.baseColor.a * (1f - t * t);
                sw.sr.color = c;

                if (t >= 1f)
                {
                    Destroy(sw.obj);
                    _shockwaves.RemoveAt(i);
                }
            }
        }

        private void ClearShockwaves()
        {
            for (int i = 0; i < _shockwaves.Count; i++)
            {
                if (_shockwaves[i].obj != null) Destroy(_shockwaves[i].obj);
            }
            _shockwaves.Clear();
        }

        private void RestoreAllOriginalRenderers()
        {
            foreach (var kvp in _hiddenRenderers)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.forceRenderingOff = kvp.Value.origForceOff;
                    kvp.Key.enabled = kvp.Value.origEnabled;
                }
            }
            _hiddenRenderers.Clear();
            _hiddenRenderersList.Clear();
        }

        private void DestroyAllProxiesAndRoots()
        {
            for (int i = 0; i < _proxies.Count; i++)
            {
                if (_proxies[i].proxyObj != null) Destroy(_proxies[i].proxyObj);
            }
            _proxies.Clear();
            _proxiedSources.Clear();
            _archeMotes.Clear();

            if (_worldRoot != null)
            {
                Destroy(_worldRoot);
                _worldRoot = null;
                _backdropObj = null;
            }
        }

        private void EnsureOverlayCanvas()
        {
            if (_overlayCanvasObj != null) return;

            _overlayCanvasObj = new GameObject("EtherealOverlayCanvas");
            _overlayCanvasObj.transform.SetParent(transform, false);

            var canvas = _overlayCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 450;

            var scaler = _overlayCanvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var vigObj = new GameObject("Vignette", typeof(RectTransform), typeof(Image));
            vigObj.transform.SetParent(_overlayCanvasObj.transform, false);
            StretchFull(vigObj.GetComponent<RectTransform>());
            _vignetteImage = vigObj.GetComponent<Image>();
            _vignetteImage.sprite = _vignetteSprite;
            _vignetteImage.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, 0f);
            _vignetteImage.raycastTarget = false;

            var flashObj = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            flashObj.transform.SetParent(_overlayCanvasObj.transform, false);
            StretchFull(flashObj.GetComponent<RectTransform>());
            _flashImage = flashObj.GetComponent<Image>();
            _flashImage.color = new Color(flashColor.r, flashColor.g, flashColor.b, 0f);
            _flashImage.raycastTarget = false;

            var wipeObj = new GameObject("RetroLoadWipe", typeof(RectTransform), typeof(Image));
            wipeObj.transform.SetParent(_overlayCanvasObj.transform, false);
            StretchFull(wipeObj.GetComponent<RectTransform>());
            _retroWipeImage = wipeObj.GetComponent<Image>();
            _retroWipeImage.color = Color.white;
            _retroWipeImage.raycastTarget = false;
            Shader wipeShader = Shader.Find("UI/EtherealRetroLoad");
            if (wipeShader != null)
            {
                _retroWipeMat = new Material(wipeShader);
                _retroWipeImage.material = _retroWipeMat;
            }
            wipeObj.SetActive(false);

            var labelObj = new GameObject("StatusLabel", typeof(RectTransform), typeof(Text), typeof(Outline));
            labelObj.transform.SetParent(_overlayCanvasObj.transform, false);
            RectTransform lrt = labelObj.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.5f, 1f);
            lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 1f);
            lrt.anchoredPosition = new Vector2(0f, -24f);
            lrt.sizeDelta = new Vector2(720f, 44f);

            _statusLabel = labelObj.GetComponent<Text>();
            _statusLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _statusLabel.fontSize = 22;
            _statusLabel.fontStyle = FontStyle.Bold;
            _statusLabel.alignment = TextAnchor.MiddleCenter;
            _statusLabel.color = new Color(1f, 0.94f, 0.55f, 0.88f);
            _statusLabel.text = "БЕСПЛОТНОСТЬ  •  WASD / Пробел — полёт  •  ПКМ — выход";
            _statusLabel.raycastTarget = false;

            var outline = labelObj.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            _statusLabel.gameObject.SetActive(false);

            _focusBarBgObj = new GameObject("FocusBarBg", typeof(RectTransform), typeof(Image));
            _focusBarBgObj.transform.SetParent(_overlayCanvasObj.transform, false);
            var bgRt = _focusBarBgObj.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0.5f, 1f);
            bgRt.anchorMax = new Vector2(0.5f, 1f);
            bgRt.pivot = new Vector2(0.5f, 1f);
            bgRt.anchoredPosition = new Vector2(0f, -72f);
            bgRt.sizeDelta = new Vector2(340f, 8f);
            var bgImg = _focusBarBgObj.GetComponent<Image>();
            bgImg.color = new Color(0.08f, 0.08f, 0.12f, 0.85f);
            bgImg.raycastTarget = false;

            var fillObj = new GameObject("FocusBarFill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(_focusBarBgObj.transform, false);
            _focusBarFillRt = fillObj.GetComponent<RectTransform>();
            _focusBarFillRt.anchorMin = Vector2.zero;
            _focusBarFillRt.anchorMax = Vector2.one;
            _focusBarFillRt.pivot = new Vector2(0f, 0.5f);
            _focusBarFillRt.offsetMin = Vector2.zero;
            _focusBarFillRt.offsetMax = Vector2.zero;
            _focusBarFillImg = fillObj.GetComponent<Image>();
            _focusBarFillImg.color = new Color(1f, 0.90f, 0.28f, 0.95f);
            _focusBarFillImg.raycastTarget = false;

            _focusBarBgObj.SetActive(false);
            _overlayCanvasObj.SetActive(false);
        }

        private void SetFlashAlpha(float alpha)
        {
            if (_flashImage == null) return;
            _flashImage.color = new Color(flashColor.r, flashColor.g, flashColor.b, Mathf.Clamp01(alpha));
        }

        private void SetVignetteAlpha(float alpha)
        {
            if (_vignetteImage == null) return;
            _vignetteImage.color = new Color(vignetteColor.r, vignetteColor.g, vignetteColor.b, Mathf.Clamp01(alpha));
        }

        private void SetStatusLabelVisible(bool visible)
        {
            if (_statusLabel != null)
            {
                _statusLabel.gameObject.SetActive(visible);
            }
            if (_focusBarBgObj != null)
            {
                _focusBarBgObj.SetActive(visible);
            }
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Vector3 GetTargetCenter(Transform t)
        {
            if (t == null) return Vector3.zero;
            var col = t.GetComponent<Collider2D>();
            return col != null ? new Vector3(col.bounds.center.x, col.bounds.center.y, 0f) : new Vector3(t.position.x, t.position.y, 0f);
        }

        private static Vector3 GetProxyCenter(TrackedProxy p)
        {
            if (p.col != null && p.col.enabled)
            {
                Vector3 c = p.col.bounds.center;
                return new Vector3(c.x, c.y, 0f);
            }
            if (p.sourceSpriteRenderer != null)
            {
                Vector3 c = p.sourceSpriteRenderer.bounds.center;
                return new Vector3(c.x, c.y, 0f);
            }
            return new Vector3(p.source.position.x, p.source.position.y, 0f);
        }

        private static Bounds GetSemanticBounds(Transform owner, Collider2D col, Renderer sourceRenderer)
        {
            if (col != null && col.enabled) return col.bounds;
            if (sourceRenderer != null) return sourceRenderer.bounds;
            return new Bounds(owner.position, Vector3.one);
        }

        private static float EvaluateSmoothAppear(float t)
        {
            if (t >= 1f) return 1f;
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            return Mathf.Lerp(0.12f, 1f, eased);
        }

        private void EnsureAssets()
        {
            if (_unlitSpriteMat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader != null) _unlitSpriteMat = new Material(shader);
            }

            if (_solarSphereMat == null)
            {
                Shader s = solarSphereShader != null ? solarSphereShader : Shader.Find("Custom/VoidSolarSphere");
                if (s != null) _solarSphereMat = new Material(s);
            }

            if (_geometricShapeMat == null)
            {
                Shader s = geometricShapeShader != null ? geometricShapeShader : Shader.Find("Custom/VoidGeometricShape");
                if (s != null) _geometricShapeMat = new Material(s);
            }

            if (_fullQuadSprite == null) _fullQuadSprite = CreateFullQuadSprite();
            if (_circleSprite == null) _circleSprite = CreateCircleSprite(128);
            if (_ringSprite == null) _ringSprite = CreateRingSprite(128, 0.36f, 0.48f);
            if (_squareSprite == null) _squareSprite = CreateSquareSprite(32);
            if (_vignetteSprite == null) _vignetteSprite = CreateVignetteSprite(128);
        }

        private static Sprite CreateFullQuadSprite()
        {
            const int size = 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, Color.white);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float radius = half - 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float a = Mathf.Clamp01((radius - d) * 0.85f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateRingSprite(int size, float innerNorm, float outerNorm)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float inner = innerNorm * size;
            float outer = outerNorm * size;
            float mid = (inner + outer) * 0.5f;
            float halfWidth = (outer - inner) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float diff = Mathf.Abs(d - mid);
                    float a = Mathf.Clamp01(1f - diff / Mathf.Max(1f, halfWidth));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateSquareSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, Color.white);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateVignetteSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01((r - 0.52f) / 0.85f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
