using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Combat.UI
{
    /// <summary>
    /// Отображает видимый шлейф (TrailRenderer) от позиции курсора при зажатии ЛКМ
    /// и скрывает системный курсор, чтобы не перекрывать эффект.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TrailRenderer))]
    public class CursorTrailController : MonoBehaviour
    {
        [Header("--- References ---")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private TrailRenderer trailRenderer;

        [Header("--- Crosshair Cursor ---")]
        [SerializeField] private Texture2D crosshairCursor;
        [SerializeField] private Vector2 cursorHotspot = new Vector2(32f, 32f);
        [SerializeField] private bool useCrosshairCursor = true;

        [Header("--- Cursor & Trail Settings ---")]
        [SerializeField] private bool alwaysHideCursor = false;
        [SerializeField] private float worldZ = 0f;
        [SerializeField] private int sortingOrder = 500;
        [SerializeField] private float trailTime = 0.25f;
        [SerializeField] private float startWidth = 0.22f;
        [SerializeField] private float endWidth = 0.02f;
        [SerializeField] private float minVertexDistance = 0.04f;

        [Header("--- Colors ---")]
        [SerializeField] private Color startColor = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] private Color midColor = new Color(0.55f, 0.88f, 1f, 0.75f);
        [SerializeField] private Color endColor = new Color(0.3f, 0.7f, 1f, 0f);

        private bool _isHolding;
        private Texture2D _runtimeCrosshairTexture;

        private void Reset()
        {
            trailRenderer = GetComponent<TrailRenderer>();
            ConfigureTrailRenderer();
        }

        private void Awake()
        {
            if (trailRenderer == null)
            {
                trailRenderer = GetComponent<TrailRenderer>();
            }

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            ConfigureTrailRenderer();
            trailRenderer.emitting = false;
            trailRenderer.Clear();
            ApplyCrosshairCursor();
        }

        private void OnEnable()
        {
            ApplyCrosshairCursor();

            if (alwaysHideCursor)
            {
                Cursor.visible = false;
            }
        }

        private void OnDisable()
        {
            if (trailRenderer != null)
            {
                trailRenderer.emitting = false;
                trailRenderer.Clear();
            }

            _isHolding = false;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
        }

        private void OnDestroy()
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;

            if (_runtimeCrosshairTexture != null)
            {
                Destroy(_runtimeCrosshairTexture);
                _runtimeCrosshairTexture = null;
            }
        }

        private void Update()
        {
            if (PauseMenuController.IsGamePaused || Magic.SoulLinkSpell.IsSelectingTargets)
            {
                if (_isHolding)
                {
                    _isHolding = false;
                    if (trailRenderer != null) trailRenderer.emitting = false;
                }
                if (!Cursor.visible) Cursor.visible = true;
                return;
            }

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }

            bool isPressed = ReadLeftMouseHeld();

            if (isPressed)
            {
                Vector3 worldPos = GetCursorWorldPosition();

                if (!_isHolding)
                {
                    _isHolding = true;
                    transform.position = worldPos;
                    trailRenderer.Clear();
                    trailRenderer.emitting = true;
                }
                else
                {
                    transform.position = worldPos;
                }

                if (Cursor.visible)
                {
                    Cursor.visible = false;
                }
            }
            else
            {
                if (_isHolding)
                {
                    _isHolding = false;
                    trailRenderer.emitting = false;
                }

                if (!alwaysHideCursor && !Cursor.visible)
                {
                    Cursor.visible = true;
                }
                else if (alwaysHideCursor && Cursor.visible)
                {
                    Cursor.visible = false;
                }
            }
        }

        private void ApplyCrosshairCursor()
        {
            if (!useCrosshairCursor) return;

            Texture2D tex = crosshairCursor;
            Vector2 hotspot = cursorHotspot;

            if (tex == null)
            {
                tex = GetOrCreateRuntimeCrosshair();
                hotspot = new Vector2(tex.width * 0.5f, tex.height * 0.5f);
            }

            Cursor.SetCursor(tex, hotspot, CursorMode.Auto);
        }

        private Texture2D GetOrCreateRuntimeCrosshair()
        {
            if (_runtimeCrosshairTexture != null) return _runtimeCrosshairTexture;

            const int size = 32;
            const float center = (size - 1) * 0.5f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color outline = new Color(0f, 0f, 0f, 0.85f);
            Color ringColor = new Color(0.55f, 0.88f, 1f, 0.95f);
            Color tickColor = new Color(1f, 1f, 1f, 0.95f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float adx = Mathf.Abs(dx);
                    float ady = Mathf.Abs(dy);

                    bool isDot = dist <= 1.6f;
                    bool isRing = Mathf.Abs(dist - 9.5f) <= 1.0f;
                    bool isTick = (adx <= 1.0f && ady >= 5.5f && ady <= 14.0f) ||
                                  (ady <= 1.0f && adx >= 5.5f && adx <= 14.0f);
                    bool isOutline = dist <= 2.7f ||
                                     Mathf.Abs(dist - 9.5f) <= 2.0f ||
                                     (adx <= 2.0f && ady >= 4.5f && ady <= 15.0f) ||
                                     (ady <= 2.0f && adx >= 4.5f && adx <= 15.0f);

                    if (isDot || isTick) tex.SetPixel(x, y, tickColor);
                    else if (isRing) tex.SetPixel(x, y, ringColor);
                    else if (isOutline) tex.SetPixel(x, y, outline);
                    else tex.SetPixel(x, y, clear);
                }
            }

            tex.Apply();
            _runtimeCrosshairTexture = tex;
            return tex;
        }

        private void ConfigureTrailRenderer()
        {
            if (trailRenderer == null) return;

            trailRenderer.time = trailTime;
            trailRenderer.minVertexDistance = minVertexDistance;
            trailRenderer.startWidth = startWidth;
            trailRenderer.endWidth = endWidth;
            trailRenderer.sortingOrder = sortingOrder;
            trailRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trailRenderer.receiveShadows = false;
            trailRenderer.numCapVertices = 4;
            trailRenderer.numCornerVertices = 4;

            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(startColor, 0f),
                    new GradientColorKey(midColor, 0.45f),
                    new GradientColorKey(endColor, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(startColor.a, 0f),
                    new GradientAlphaKey(midColor.a, 0.45f),
                    new GradientAlphaKey(endColor.a, 1f)
                }
            );
            trailRenderer.colorGradient = gradient;

            if (trailRenderer.sharedMaterial == null)
            {
                Shader unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (unlitShader == null)
                {
                    unlitShader = Shader.Find("Sprites/Default");
                }

                if (unlitShader != null)
                {
                    trailRenderer.sharedMaterial = new Material(unlitShader);
                }
            }
        }

        private Vector3 GetCursorWorldPosition()
        {
            Vector2 screenPos = ReadMouseScreenPosition();
            float depth = Mathf.Abs(targetCamera.transform.position.z - worldZ);
            Vector3 worldPos = targetCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, depth));
            worldPos.z = worldZ;
            return worldPos;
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

        private static Vector2 ReadMouseScreenPosition()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                return Mouse.current.position.ReadValue();
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
            try
            {
                return Input.mousePosition;
            }
            catch
            {
                return Vector2.zero;
            }
#else
            return Vector2.zero;
#endif
        }
    }
}
