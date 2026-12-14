using UnityEngine;
using Combat.Common;

namespace Combat.Player
{
    /// <summary>
    /// Спавнит светящиеся пиксельные частицы крови игрока при получении урона.
    /// Частицы вылетают в направлении удара (ударили справа -> летят влево и наоборот),
    /// падают под действием гравитации и остаются лежать на полу.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerHealth2D))]
    public class PlayerBloodVfx2D : MonoBehaviour
    {
        [Header("--- Material & Visual ---")]
        [SerializeField] private Material bloodMaterial;
        [SerializeField] private Color baseColor = new Color(0.82f, 0.63f, 0.08f, 1.0f);
        [SerializeField] private Color brightColor = new Color(1.0f, 1.0f, 0.66f, 1.0f);
        [SerializeField] private string sortingLayerName = "Characters";
        [SerializeField] private int sortingOrder = 2;

        [Header("--- Droplet Count & Size (World Units, 64 PPU) ---")]
        [SerializeField] private int minDroplets = 12;
        [SerializeField] private int maxDroplets = 48;
        [SerializeField] private float referenceDamage = 10f;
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
        [SerializeField] private int maxActiveDroplets = 320;
        [SerializeField] private bool snapToPixelGrid = true;
        [SerializeField] private float pixelGridPPU = 64f;

        private PlayerHealth2D _health;
        private PixelDropletSimulation2D _sim;

        private void Awake()
        {
            _health = GetComponent<PlayerHealth2D>();
            _sim = new PixelDropletSimulation2D("PlayerBloodPool", "BloodDroplet", solidLayers);
        }

        private void OnEnable()
        {
            if (_health == null) _health = GetComponent<PlayerHealth2D>();
            if (_health != null) _health.OnBloodImpact += HandleBloodImpact;
        }

        private void OnDisable()
        {
            if (_health != null) _health.OnBloodImpact -= HandleBloodImpact;
        }

        private void OnDestroy()
        {
            _sim?.Dispose();
        }

        private PixelDropletSimulation2D.Settings BuildSettings() => new PixelDropletSimulation2D.Settings
        {
            material = bloodMaterial,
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

        private void HandleBloodImpact(float damage, Vector2 hitPoint, Vector2 splatterDir)
        {
            if (!Application.isPlaying || _sim == null) return;

            float dirX = Mathf.Abs(splatterDir.x) > 0.05f ? Mathf.Sign(splatterDir.x) : -1f;
            Vector2 spawnCenter = new Vector2(transform.position.x, hitPoint.y);
            var col = GetComponent<Collider2D>();
            if (col != null)
            {
                spawnCenter = new Vector2(col.bounds.center.x + dirX * 0.08f, col.bounds.center.y + Random.Range(-0.12f, 0.15f));
            }

            _sim.SpawnBurst(spawnCenter, damage, dirX, BuildSettings());
        }

        private void Update()
        {
            _sim?.Tick(Time.deltaTime, BuildSettings());
        }

        [ContextMenu("Clear Landed Blood")]
        public void ClearAllBlood()
        {
            _sim?.Clear();
        }
    }
}
