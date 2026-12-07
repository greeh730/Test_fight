// Assets/Scripts/Player/GlitchDashVfx.cs
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Combat.Player
{
    /// <summary>
    /// Полноэкранный глитч-оверлей (CRT scanlines + RGB-полосы) и хроматические призраки
    /// при срабатывании Глюк-дэша.
    /// </summary>
    public class GlitchDashVfx : MonoBehaviour
    {
        private static GlitchDashVfx _instance;

        private Canvas _canvas;
        private Image _overlayImage;
        private Material _glitchMaterial;
        private Coroutine _overlayRoutine;

        private static readonly int PropIntensity = Shader.PropertyToID("_Intensity");
        private static readonly int PropTimeSeed = Shader.PropertyToID("_TimeSeed");
        private static readonly int PropDirection = Shader.PropertyToID("_Direction");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private static GlitchDashVfx EnsureInstance()
        {
            if (_instance != null) return _instance;

            var go = new GameObject("[GlitchDashVfx]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GlitchDashVfx>();
            _instance.BuildOverlay();
            return _instance;
        }

        private void BuildOverlay()
        {
            if (_canvas != null) return;

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 450;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var imgObj = new GameObject("GlitchOverlay", typeof(RectTransform), typeof(Image));
            imgObj.transform.SetParent(transform, false);

            var rt = imgObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _overlayImage = imgObj.GetComponent<Image>();
            _overlayImage.raycastTarget = false;
            _overlayImage.color = Color.white;

            Shader glitchShader = Shader.Find("UI/GlitchDash");
            if (glitchShader != null)
            {
                _glitchMaterial = new Material(glitchShader);
                _glitchMaterial.SetFloat(PropIntensity, 0f);
                _overlayImage.material = _glitchMaterial;
            }
            else
            {
                _overlayImage.color = new Color(0.2f, 0.9f, 1f, 0.25f);
            }

            _overlayImage.enabled = false;
        }

        public static void Trigger(Vector3 oldPos, Vector3 newPos, float direction, Sprite playerSprite, Vector3 playerScale, bool flipX)
        {
            var inst = EnsureInstance();
            inst.PlayGlitchEffect(oldPos, newPos, direction, playerSprite, playerScale, flipX);
        }

        private void PlayGlitchEffect(Vector3 oldPos, Vector3 newPos, float direction, Sprite playerSprite, Vector3 playerScale, bool flipX)
        {
            if (_overlayRoutine != null) StopCoroutine(_overlayRoutine);
            _overlayRoutine = StartCoroutine(OverlayRoutine(direction));

            if (playerSprite != null)
            {
                SpawnAfterimageGhosts(oldPos, newPos, playerSprite, playerScale, flipX);
            }
        }

        private IEnumerator OverlayRoutine(float direction)
        {
            if (_overlayImage == null) BuildOverlay();
            _overlayImage.enabled = true;

            const float duration = 0.26f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                float flicker = (Mathf.Sin(elapsed * 95f) > -0.35f) ? 1.0f : 0.45f;
                float intensity = Mathf.Pow(1f - t, 1.35f) * flicker;

                if (_glitchMaterial != null)
                {
                    _glitchMaterial.SetFloat(PropIntensity, intensity);
                    _glitchMaterial.SetFloat(PropTimeSeed, Time.unscaledTime * 3.7f);
                    _glitchMaterial.SetFloat(PropDirection, direction);
                }
                else
                {
                    _overlayImage.color = new Color(0.2f, 0.95f, 1f, intensity * 0.35f);
                }

                yield return null;
            }

            if (_glitchMaterial != null)
            {
                _glitchMaterial.SetFloat(PropIntensity, 0f);
            }
            _overlayImage.enabled = false;
            _overlayRoutine = null;
        }

        private static void SpawnAfterimageGhosts(Vector3 oldPos, Vector3 newPos, Sprite sprite, Vector3 scale, bool flipX)
        {
            Color[] colors = new Color[]
            {
                new Color(1.0f, 0.22f, 0.25f, 0.72f),
                new Color(0.20f, 1.0f, 0.45f, 0.65f),
                new Color(0.25f, 0.75f, 1.0f, 0.72f)
            };

            for (int i = 0; i < 3; i++)
            {
                float frac = i / 2.0f;
                Vector3 pos = Vector3.Lerp(oldPos, newPos, frac);
                pos.y += Random.Range(-0.08f, 0.08f);

                var ghostObj = new GameObject($"GlitchGhost_{i}");
                ghostObj.transform.position = pos;
                ghostObj.transform.localScale = scale;

                var sr = ghostObj.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.flipX = flipX;
                sr.color = colors[i];
                sr.sortingOrder = 18 - i;

                var ghost = ghostObj.AddComponent<GlitchAfterimageGhost>();
                ghost.Init(colors[i], 0.18f + i * 0.03f);
            }
        }
    }

    internal class GlitchAfterimageGhost : MonoBehaviour
    {
        private SpriteRenderer _sr;
        private Color _baseColor;
        private float _duration;
        private float _elapsed;

        public void Init(Color baseColor, float duration)
        {
            _sr = GetComponent<SpriteRenderer>();
            _baseColor = baseColor;
            _duration = Mathf.Max(0.05f, duration);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);

            if (_sr != null)
            {
                Color c = _baseColor;
                c.a = Mathf.Lerp(_baseColor.a, 0f, t);
                _sr.color = c;
            }

            transform.position += new Vector3(Random.Range(-0.06f, 0.06f), 0f, 0f);

            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }
    }
}
