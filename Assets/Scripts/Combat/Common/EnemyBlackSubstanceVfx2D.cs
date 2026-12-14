using UnityEngine;

namespace Combat.Common
{
    /// <summary>
    /// Общий менеджер чёрной субстанции при ударах по любым врагам.
    /// Капли вылетают в сторону от направления удара, падают на пол и остаются там лежать
    /// (даже после смерти врага).
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyBlackSubstanceVfx2D : MonoBehaviour
    {
        private static EnemyBlackSubstanceVfx2D _instance;
        public static EnemyBlackSubstanceVfx2D Instance => _instance;

        [Header("--- Visual (Black Substance) ---")]
        [SerializeField] private Material substanceMaterial;
        [SerializeField] private Color baseColor = new Color(0.015f, 0.015f, 0.025f, 0.98f);
        [SerializeField] private Color brightColor = new Color(0.08f, 0.065f, 0.13f, 0.98f);
        [SerializeField] private string sortingLayerName = "Characters";
        [SerializeField] private int sortingOrder = 2;

        [Header("--- Droplet Count & Size (64 PPU) ---")]
        [SerializeField] private int minDroplets = 12;
        [SerializeField] private int maxDroplets = 48;
        [SerializeField] private float referenceDamage = 15f;
        [SerializeField] private int dropletsAtReferenceDamage = 14;
        [SerializeField] private Vector2 airSizeRange = new Vector2(6f / 64f, 10.5f / 64f);
        [SerializeField] private Vector2 landedWidthRange = new Vector2(7.5f / 64f, 15f / 64f);
        [SerializeField] private Vector2 landedHeightRange = new Vector2(3f / 64f, 4.8f / 64f);

        [Header("--- Physics & Pooling ---")]
        [SerializeField] private float gravity = -22f;
        [SerializeField] private Vector2 horizontalSpeedRange = new Vector2(2.0f, 6.2f);
        [SerializeField] private Vector2 verticalSpeedRange = new Vector2(1.4f, 4.8f);
        [SerializeField] private float verticalSpreadBias = 0.35f;
        [SerializeField] private LayerMask solidLayers = ~0;
        [SerializeField] private int maxActiveDroplets = 400;
        [SerializeField] private bool snapToPixelGrid = true;
        [SerializeField] private float pixelGridPPU = 64f;

        [Header("--- Death Explosion ---")]
        [SerializeField] private int defaultDeathExplosionCount = 55;
        [SerializeField] private Vector2 deathExplosionSpeedRange = new Vector2(2.6f, 9.2f);
        [SerializeField] private float explosionFlashDuration = 0.24f;
        [SerializeField] private float explosionFlashMaxScale = 1.45f;

        private PixelDropletSimulation2D _sim;
        private readonly System.Collections.Generic.List<ExplosionFlash> _flashes = new System.Collections.Generic.List<ExplosionFlash>(8);
        private static Sprite s_FlashSprite;

        private class ExplosionFlash
        {
            public GameObject go;
            public Transform tr;
            public SpriteRenderer sr;
            public float elapsed;
            public float duration;
            public float maxScale;
        }

        public static EnemyBlackSubstanceVfx2D EnsureExists()
        {
            if (_instance != null) return _instance;

            _instance = FindFirstObjectByType<EnemyBlackSubstanceVfx2D>();
            if (_instance != null) return _instance;

            var go = new GameObject("EnemyBlackSubstanceVfx");
            _instance = go.AddComponent<EnemyBlackSubstanceVfx2D>();
            return _instance;
        }

        public static void SpawnFromEnemyHit(Vector2 spawnCenter, float damage, float dirX)
        {
            if (!Application.isPlaying) return;
            EnsureExists().SpawnBurst(spawnCenter, damage, dirX);
        }

        public static void SpawnDeathExplosion(Vector2 center, int count = -1)
        {
            if (!Application.isPlaying) return;
            EnsureExists().TriggerDeathExplosion(center, count);
        }

        private void Awake()
        {
            if (_instance == null) _instance = this;
            else if (_instance != this) { Destroy(gameObject); return; }

            _sim = new PixelDropletSimulation2D("EnemyBlackSubstancePool", "BlackSubstanceDroplet", solidLayers);
        }

        private void OnEnable()
        {
            if (_instance == null) _instance = this;
            if (_sim == null) _sim = new PixelDropletSimulation2D("EnemyBlackSubstancePool", "BlackSubstanceDroplet", solidLayers);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            _sim?.Dispose();
            for (int i = 0; i < _flashes.Count; i++)
            {
                if (_flashes[i].go != null) Destroy(_flashes[i].go);
            }
            _flashes.Clear();
        }

        private PixelDropletSimulation2D.Settings BuildSettings() => new PixelDropletSimulation2D.Settings
        {
            material = substanceMaterial,
            baseColor = baseColor,
            brightColor = brightColor,
            sortingLayerName = sortingLayerName,
            sortingOrder = sortingOrder,
            minDroplets = minDroplets,
            maxDroplets = maxDroplets,
            referenceDamage = referenceDamage,
            dropletsAtReferenceDamage = dropletsAtReferenceDamage,
            airSizeRange = airSizeRange,
            landedWidthRange = landedWidthRange,
            landedHeightRange = landedHeightRange,
            gravity = gravity,
            horizontalSpeedRange = horizontalSpeedRange,
            verticalSpeedRange = verticalSpeedRange,
            verticalSpreadBias = verticalSpreadBias,
            solidLayers = solidLayers,
            maxActiveDroplets = maxActiveDroplets,
            snapToPixelGrid = snapToPixelGrid,
            pixelGridPPU = pixelGridPPU
        };

        public void SpawnBurst(Vector2 spawnCenter, float damage, float dirX)
        {
            if (!Application.isPlaying || _sim == null) return;
            _sim.SpawnBurst(spawnCenter, damage, dirX, BuildSettings());
        }

        public void TriggerDeathExplosion(Vector2 center, int count = -1)
        {
            if (!Application.isPlaying || _sim == null) return;
            int actualCount = count > 0 ? count : defaultDeathExplosionCount;
            _sim.SpawnRadialExplosion(center, actualCount, deathExplosionSpeedRange.x, deathExplosionSpeedRange.y, BuildSettings());
            SpawnExplosionFlash(center);
        }

        private void SpawnExplosionFlash(Vector2 center)
        {
            EnsureFlashSprite();
            var go = new GameObject("BlackExplosionFlash");
            go.transform.position = new Vector3(center.x, center.y, 0f);
            go.transform.localScale = new Vector3(0.25f, 0.25f, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s_FlashSprite;
            if (substanceMaterial != null) sr.sharedMaterial = substanceMaterial;
            if (!string.IsNullOrEmpty(sortingLayerName)) sr.sortingLayerName = sortingLayerName;
            sr.sortingOrder = sortingOrder + 1;
            sr.color = new Color(baseColor.r, baseColor.g, baseColor.b, 0.92f);

            _flashes.Add(new ExplosionFlash
            {
                go = go,
                tr = go.transform,
                sr = sr,
                elapsed = 0f,
                duration = Mathf.Max(0.08f, explosionFlashDuration),
                maxScale = explosionFlashMaxScale
            });
        }

        private static void EnsureFlashSprite()
        {
            if (s_FlashSprite != null) return;
            const int size = 24;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) * 0.5f;
            var cols = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    cols[y * size + x] = d <= 0.95f ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            s_FlashSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private void Update()
        {
            _sim?.Tick(Time.deltaTime, BuildSettings());

            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                var f = _flashes[i];
                if (f.go == null)
                {
                    _flashes.RemoveAt(i);
                    continue;
                }
                f.elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(f.elapsed / f.duration);
                if (t >= 1f)
                {
                    Destroy(f.go);
                    _flashes.RemoveAt(i);
                    continue;
                }
                float scale = Mathf.Lerp(0.25f, f.maxScale, 1f - (1f - t) * (1f - t));
                f.tr.localScale = new Vector3(scale, scale, 1f);
                Color c = f.sr.color;
                c.a = (1f - t) * 0.92f;
                f.sr.color = c;
            }
        }

        [ContextMenu("Clear Landed Substance")]
        public void ClearAll()
        {
            _sim?.Clear();
        }
    }
}
