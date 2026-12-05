using UnityEngine;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет эффектом стремительного падения вокруг камеры:
    /// вертикальные белые линии скорости и мелкие встречные частицы, привязанные к интенсивности падения.
    /// </summary>
    [DisallowMultipleComponent]
    public class VoidFallWindFX : MonoBehaviour
    {
        private struct WindElement
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float NormX;
            public float NormY;
            public float SpeedFactor;
            public float BaseAlpha;
            public Vector2 BaseScale;
            public float TiltDeg;
        }

        [Header("--- References ---")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Sprite streakSprite;
        [SerializeField] private Sprite moteSprite;
        [SerializeField] private Material unlitMaterial;
        [SerializeField] private AudioSource windAudioSource;
        [SerializeField] private AudioClip windLoopClip;

        [Header("--- Speed Lines (Линии скорости) ---")]
        [SerializeField] private int streakCount = 0;
        [SerializeField] private float streakMinSpeed = 2.8f;
        [SerializeField] private float streakMaxSpeed = 5.4f;
        [SerializeField] private float streakMinWidth = 0.006f;
        [SerializeField] private float streakMaxWidth = 0.015f;
        [SerializeField] private float streakMinLength = 0.25f;
        [SerializeField] private float streakMaxLength = 0.78f;
        [SerializeField] private Color streakColor = new Color(0.95f, 0.97f, 1f, 1f);

        [Header("--- Mini Particles (Мелкие встречные частицы) ---")]
        [SerializeField] private int miniParticleCount = 0;
        [SerializeField] private float moteMinSpeed = 1.8f;
        [SerializeField] private float moteMaxSpeed = 4.2f;
        [SerializeField] private float moteMinSize = 0.012f;
        [SerializeField] private float moteMaxSize = 0.036f;
        [SerializeField] private Color moteWhiteColor = new Color(1f, 1f, 1f, 1f);
        [SerializeField] private Color moteYellowColor = new Color(1f, 0.92f, 0.45f, 1f);
        [SerializeField] private int sortingOrder = 12;

        private WindElement[] _streaks;
        private WindElement[] _motes;
        private float _intensity;
        private bool _built;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            EnsureBuilt();
            SetIntensity(0f);
        }

        private void LateUpdate()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null) return;

            Vector3 camPos = targetCamera.transform.position;
            transform.position = new Vector3(camPos.x, camPos.y, 0f);

            if (_intensity <= 0.001f) return;

            float halfH = targetCamera.orthographicSize;
            float halfW = halfH * targetCamera.aspect;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            UpdateGroup(_streaks, halfW, halfH, streakMinSpeed, streakMaxSpeed, dt, true);
            UpdateGroup(_motes, halfW, halfH, moteMinSpeed, moteMaxSpeed, dt, false);

            if (windAudioSource != null && windAudioSource.isPlaying)
            {
                windAudioSource.volume = _intensity;
            }
        }

        public void SetIntensity(float intensity01)
        {
            _intensity = Mathf.Clamp01(intensity01);
            bool active = _intensity > 0.001f;

            if (_built)
            {
                SetGroupVisible(_streaks, active);
                SetGroupVisible(_motes, active);
            }

            if (windAudioSource != null && windLoopClip != null)
            {
                if (active && !windAudioSource.isPlaying)
                {
                    windAudioSource.clip = windLoopClip;
                    windAudioSource.loop = true;
                    windAudioSource.volume = _intensity;
                    windAudioSource.Play();
                }
                else if (!active && windAudioSource.isPlaying)
                {
                    windAudioSource.Stop();
                }
            }
        }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Destroy(transform.GetChild(i).gameObject);
            }

            _streaks = BuildGroup("FallStreak_", Mathf.Max(0, streakCount), streakSprite, true);
            _motes = BuildGroup("FallMote_", Mathf.Max(0, miniParticleCount), moteSprite, false);
        }

        private WindElement[] BuildGroup(string prefix, int count, Sprite sprite, bool isStreak)
        {
            WindElement[] arr = new WindElement[count];
            for (int i = 0; i < count; i++)
            {
                GameObject go = new GameObject(prefix + i);
                go.transform.SetParent(transform, false);

                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                if (unlitMaterial != null) sr.sharedMaterial = unlitMaterial;
                sr.sortingOrder = sortingOrder;

                Vector2 scale;
                float tilt = 0f;
                float alpha;
                Color baseCol;

                if (isStreak)
                {
                    float w = UnityEngine.Random.Range(streakMinWidth, streakMaxWidth);
                    float l = UnityEngine.Random.Range(streakMinLength, streakMaxLength);
                    scale = new Vector2(w, l);
                    tilt = UnityEngine.Random.Range(-3.5f, 3.5f);
                    alpha = UnityEngine.Random.Range(0.18f, 0.55f);
                    baseCol = streakColor;
                }
                else
                {
                    float s = UnityEngine.Random.Range(moteMinSize, moteMaxSize);
                    scale = new Vector2(s, s);
                    alpha = UnityEngine.Random.Range(0.32f, 0.82f);
                    baseCol = UnityEngine.Random.value < 0.45f ? moteYellowColor : moteWhiteColor;
                }

                go.transform.localScale = new Vector3(scale.x, scale.y, 1f);
                go.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                baseCol.a = 0f;
                sr.color = baseCol;

                arr[i] = new WindElement
                {
                    Transform = go.transform,
                    Renderer = sr,
                    NormX = UnityEngine.Random.Range(-1.05f, 1.05f),
                    NormY = UnityEngine.Random.Range(-1.3f, 1.3f),
                    SpeedFactor = UnityEngine.Random.Range(0f, 1f),
                    BaseAlpha = alpha,
                    BaseScale = scale,
                    TiltDeg = tilt
                };
            }
            return arr;
        }

        private void UpdateGroup(WindElement[] group, float halfW, float halfH, float minSpd, float maxSpd, float dt, bool stretchWithIntensity)
        {
            if (group == null) return;

            float spanY = halfH * 2.6f;
            float minY = -halfH * 1.3f;
            float maxY = halfH * 1.3f;

            for (int i = 0; i < group.Length; i++)
            {
                WindElement el = group[i];
                if (el.Transform == null) continue;

                float spd = Mathf.Lerp(minSpd, maxSpd, el.SpeedFactor) * _intensity;
                float worldY = el.NormY * halfH + spd * dt;

                if (worldY > maxY)
                {
                    worldY = minY - UnityEngine.Random.Range(0f, 0.25f);
                    el.NormX = UnityEngine.Random.Range(-1.05f, 1.05f);
                }

                el.NormY = halfH > 0.001f ? worldY / halfH : 0f;
                el.Transform.localPosition = new Vector3(el.NormX * halfW, worldY, 0f);

                if (stretchWithIntensity)
                {
                    float lenMult = Mathf.Lerp(0.35f, 1.15f, _intensity);
                    el.Transform.localScale = new Vector3(el.BaseScale.x, el.BaseScale.y * lenMult, 1f);
                }

                if (el.Renderer != null)
                {
                    Color c = el.Renderer.color;
                    c.a = el.BaseAlpha * _intensity;
                    el.Renderer.color = c;
                }

                group[i] = el;
            }
        }

        private static void SetGroupVisible(WindElement[] group, bool visible)
        {
            if (group == null) return;
            for (int i = 0; i < group.Length; i++)
            {
                if (group[i].Transform != null && group[i].Transform.gameObject.activeSelf != visible)
                {
                    group[i].Transform.gameObject.SetActive(visible);
                }
            }
        }
    }
}
