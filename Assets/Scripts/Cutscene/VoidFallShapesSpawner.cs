using System.Collections.Generic;
using UnityEngine;

namespace Combat.Cutscene
{
    /// <summary>
    /// Спавнит редкие светящиеся геометрические фигуры (синие треугольники, зелёные ромбы, красные квадраты)
    /// по бокам траектории падения Иво с HDR-эмишеном, глубиной и внешней короной.
    /// </summary>
    [DisallowMultipleComponent]
    public class VoidFallShapesSpawner : MonoBehaviour
    {
        private struct ActiveShape
        {
            public GameObject Go;
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float SpinSpeed;
        }

        [Header("--- References ---")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Sprite fullQuadSprite;
        [SerializeField] private Material geometricShapeMaterial;

        [Header("--- Blue Triangle Palette ---")]
        [SerializeField] private Color blueCoreColor = new Color(0.74f, 0.90f, 1.0f, 1f);
        [SerializeField] private Color blueEdgeColor = new Color(0.18f, 0.52f, 1.0f, 1f);
        [SerializeField] private Color blueCoronaColor = new Color(0.26f, 0.62f, 1.0f, 1f);

        [Header("--- Green Diamond Palette ---")]
        [SerializeField] private Color greenCoreColor = new Color(0.70f, 1.0f, 0.76f, 1f);
        [SerializeField] private Color greenEdgeColor = new Color(0.14f, 0.78f, 0.32f, 1f);
        [SerializeField] private Color greenCoronaColor = new Color(0.22f, 0.88f, 0.42f, 1f);

        [Header("--- Red Square Palette ---")]
        [SerializeField] private Color redCoreColor = new Color(1.0f, 0.74f, 0.72f, 1f);
        [SerializeField] private Color redEdgeColor = new Color(0.92f, 0.16f, 0.22f, 1f);
        [SerializeField] private Color redCoronaColor = new Color(0.98f, 0.24f, 0.30f, 1f);

        [Header("--- HDR Emission ---")]
        [SerializeField] private float coreEmission = 2.15f;
        [SerializeField] private float edgeBrightness = 0.78f;
        [SerializeField] private float coronaIntensity = 0.50f;

        [Header("--- Spawn Timing & Placement ---")]
        [SerializeField] private float minSpawnInterval = 0.55f;
        [SerializeField] private float maxSpawnInterval = 1.15f;
        [SerializeField] private int maxActiveShapes = 8;
        [SerializeField] private float minSideOffset = 0.54f;
        [SerializeField] private float maxSideOffset = 1.38f;
        [SerializeField] private float minScale = 0.22f;
        [SerializeField] private float maxScale = 0.36f;
        [SerializeField] private float minAlpha = 0.62f;
        [SerializeField] private float maxAlpha = 0.96f;
        [SerializeField] private int sortingOrder = 5;

        private readonly List<ActiveShape> _active = new List<ActiveShape>();
        private readonly Queue<ActiveShape> _pool = new Queue<ActiveShape>();
        private MaterialPropertyBlock _mpb;

        private bool _isSpawning;
        private float _centerX;
        private float _nextSpawnTime;
        private int _lastSideSign = 1;

        private static readonly int ShapeTypeId = Shader.PropertyToID("_ShapeType");
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int CoronaColorId = Shader.PropertyToID("_CoronaColor");
        private static readonly int CoreEmissionId = Shader.PropertyToID("_CoreEmission");
        private static readonly int EdgeBrightnessId = Shader.PropertyToID("_EdgeBrightness");
        private static readonly int CoronaIntensityId = Shader.PropertyToID("_CoronaIntensity");

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            _mpb = new MaterialPropertyBlock();
        }

        private void Update()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null) return;

            float camY = targetCamera.transform.position.y;
            float halfH = targetCamera.orthographicSize;
            float despawnY = camY + halfH + 0.55f;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                ActiveShape shape = _active[i];
                if (shape.Transform == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                if (Mathf.Abs(shape.SpinSpeed) > 0.01f)
                {
                    shape.Transform.Rotate(0f, 0f, shape.SpinSpeed * Time.deltaTime);
                }

                if (shape.Transform.position.y > despawnY)
                {
                    shape.Go.SetActive(false);
                    _pool.Enqueue(shape);
                    _active.RemoveAt(i);
                }
            }

            if (_isSpawning && Time.time >= _nextSpawnTime && _active.Count < maxActiveShapes)
            {
                SpawnNextShape(camY - halfH - 0.35f);
                _nextSpawnTime = Time.time + UnityEngine.Random.Range(minSpawnInterval, maxSpawnInterval);
            }
        }

        public void SetSpawningActive(bool active, float fallCenterX)
        {
            _centerX = fallCenterX;
            if (_isSpawning == active) return;
            _isSpawning = active;

            if (_isSpawning)
            {
                _nextSpawnTime = Time.time;
            }
        }

        public void ClearAll()
        {
            _isSpawning = false;
            for (int i = 0; i < _active.Count; i++)
            {
                if (_active[i].Go != null)
                {
                    _active[i].Go.SetActive(false);
                    _pool.Enqueue(_active[i]);
                }
            }
            _active.Clear();
        }

        private void SpawnNextShape(float spawnY)
        {
            ActiveShape shape = AcquireShape();

            int kind = UnityEngine.Random.Range(0, 3);
            Color coreCol = blueCoreColor;
            Color edgeCol = blueEdgeColor;
            Color coronaCol = blueCoronaColor;

            if (kind == 1)
            {
                coreCol = greenCoreColor;
                edgeCol = greenEdgeColor;
                coronaCol = greenCoronaColor;
            }
            else if (kind == 2)
            {
                coreCol = redCoreColor;
                edgeCol = redEdgeColor;
                coronaCol = redCoronaColor;
            }

            int side = UnityEngine.Random.value < 0.72f ? -_lastSideSign : _lastSideSign;
            _lastSideSign = side;

            float x = _centerX + side * UnityEngine.Random.Range(minSideOffset, maxSideOffset);
            float scale = UnityEngine.Random.Range(minScale, maxScale);
            float alpha = UnityEngine.Random.Range(minAlpha, maxAlpha);

            shape.Transform.position = new Vector3(x, spawnY, 0f);
            shape.Transform.localScale = new Vector3(scale, scale, 1f);
            shape.Transform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-14f, 14f));
            shape.SpinSpeed = UnityEngine.Random.Range(-10f, 10f);

            if (shape.Renderer != null)
            {
                shape.Renderer.sprite = fullQuadSprite;
                shape.Renderer.color = new Color(1f, 1f, 1f, alpha);

                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                shape.Renderer.GetPropertyBlock(_mpb);
                _mpb.SetFloat(ShapeTypeId, kind);
                _mpb.SetColor(CoreColorId, coreCol);
                _mpb.SetColor(EdgeColorId, edgeCol);
                _mpb.SetColor(CoronaColorId, coronaCol);
                _mpb.SetFloat(CoreEmissionId, coreEmission);
                _mpb.SetFloat(EdgeBrightnessId, edgeBrightness);
                _mpb.SetFloat(CoronaIntensityId, coronaIntensity);
                shape.Renderer.SetPropertyBlock(_mpb);
            }

            shape.Go.SetActive(true);
            _active.Add(shape);
        }

        private ActiveShape AcquireShape()
        {
            if (_pool.Count > 0)
            {
                return _pool.Dequeue();
            }

            GameObject go = new GameObject("FallGeometricShape");
            go.transform.SetParent(transform, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = fullQuadSprite;
            if (geometricShapeMaterial != null) sr.sharedMaterial = geometricShapeMaterial;
            sr.sortingOrder = sortingOrder;

            return new ActiveShape
            {
                Go = go,
                Transform = go.transform,
                Renderer = sr
            };
        }
    }
}
