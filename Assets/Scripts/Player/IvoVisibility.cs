using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

[RequireComponent(typeof(Camera))]
public sealed class IvoVisibility : MonoBehaviour
{
    [SerializeField] private CompositeCollider2D[] walls;
    [Tooltip("Итоговый цвет пустоты после цветокоррекции камеры.")]
    [SerializeField] private Color shadowColor = new Color32(6, 11, 26, 255);
    [SerializeField] private bool showCameraBackgroundInVoid;
    internal bool ShowCameraBackgroundInVoid => showCameraBackgroundInVoid;
    private GameObject overlay;

    private void OnEnable()
    {
        overlay = CreateOverlay(GetComponent<Camera>(), null);
    }

    public GameObject CreateOverlay(Camera camera, Transform subject)
    {
        var overlay = new GameObject("Видимость Иво", typeof(RectTransform), typeof(Canvas));
        overlay.transform.SetParent(camera.transform, false);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MinValue;
        var mask = new GameObject("Тени за стенами", typeof(RectTransform), typeof(CanvasRenderer)).AddComponent<IvoWallShadow>();
        mask.transform.SetParent(overlay.transform, false);
        mask.rectTransform.anchorMin = Vector2.zero;
        mask.rectTransform.anchorMax = Vector2.one;
        mask.rectTransform.offsetMin = mask.rectTransform.offsetMax = Vector2.zero;
        mask.raycastTarget = false;
        mask.color = shadowColor;
        mask.view = camera;
        mask.player = subject;
        mask.settings = this;
        mask.walls = walls;
        foreach (var wall in walls ?? System.Array.Empty<CompositeCollider2D>())
        {
            if (wall && wall.TryGetComponent<Combat.Environment.TilemapEdgeFadeController>(out var edgeFade))
            {
                mask.PreserveTiles(wall.GetComponent<Tilemap>(), edgeFade.BackgroundTilemap, shadowColor);
                break;
            }
        }
        return overlay;
    }

    private void OnDisable()
    {
        if (overlay) Destroy(overlay);
    }
}

[ExecuteAlways]
internal sealed class IvoWallShadow : MaskableGraphic
{
    internal Camera view;
    internal CompositeCollider2D[] walls;
    internal Transform player;
    internal IvoVisibility settings;
    private Collider2D playerBody;
    private readonly List<Vector2> path = new List<Vector2>();
    private readonly List<RaycastHit2D> eyeHits = new List<RaycastHit2D>();
    private Tilemap solid;
    private Tilemap background;
    private Material shadowMaterial;
    private Texture2D solidCells;
    private Vector3Int firstCell;
    private bool cellsDirty;
    private Vector2 gridOrigin;
    private Vector2 gridU;
    private Vector2 gridV;

    internal void PreserveTiles(Tilemap tilemap, Tilemap backgroundTilemap, Color shadowColor)
    {
        if (!tilemap) return;
        solid = tilemap;
        background = backgroundTilemap;
        shadowMaterial = new Material(Resources.Load<Shader>("IvoWallShadow"));
        shadowMaterial.SetColor("_ShadowColor", shadowColor);
        material = shadowMaterial;
        cellsDirty = true;
        Tilemap.tilemapTileChanged += OnTilemapChanged;
    }

    private void OnTilemapChanged(Tilemap tilemap, Tilemap.SyncTile[] changes)
    {
        if (tilemap == solid || tilemap == background) cellsDirty = true;
    }

    protected override void OnDestroy()
    {
        Tilemap.tilemapTileChanged -= OnTilemapChanged;
        Release(solidCells);
        Release(shadowMaterial);
        base.OnDestroy();
    }

    private static void Release(Object value)
    {
        if (!value) return;
        if (Application.isPlaying) Destroy(value);
        else DestroyImmediate(value);
    }

    private void UpdateSolidCells()
    {
        cellsDirty = false;
        BoundsInt bounds = solid.cellBounds;
        firstCell = new Vector3Int(bounds.xMin - 1, bounds.yMin - 1, 0);
        int width = Mathf.Max(1, bounds.size.x) + 2;
        int height = Mathf.Max(1, bounds.size.y) + 2;
        Release(solidCells);
        solidCells = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var tiles = solid.GetTilesBlock(new BoundsInt(firstCell, new Vector3Int(width, height, 1)));
        var pixels = new Color32[tiles.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            Vector3Int cell = firstCell + new Vector3Int(i % width, i / width, 0);
            bool hasBackground = background && background.HasTile(background.WorldToCell(solid.GetCellCenterWorld(cell)));
            pixels[i] = new Color32(tiles[i] ? (byte)255 : (byte)0, hasBackground ? (byte)255 : (byte)0, 0, 255);
        }
        solidCells.SetPixels32(pixels);
        solidCells.Apply(false, true);
        shadowMaterial.SetTexture("_SolidCells", solidCells);
        shadowMaterial.SetVector("_GridSize", new Vector4(width, height, 1f / width, 1f / height));
    }

    private void LateUpdate()
    {
        if (!player)
        {
            player = GameObject.FindWithTag("Player")?.transform;
            playerBody = player ? player.GetComponent<Collider2D>() : null;
        }
        if (solid && cellsDirty) UpdateSolidCells();
        if (shadowMaterial)
            shadowMaterial.SetFloat("_ShowCameraBackgroundInVoid", settings && settings.ShowCameraBackgroundInVoid ? 1f : 0f);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!view || !player || walls == null) return;
        if (solidCells)
        {
            gridOrigin = Project(solid.CellToWorld(firstCell));
            Vector2 x = Project(solid.CellToWorld(firstCell + Vector3Int.right * solidCells.width)) - gridOrigin;
            Vector2 y = Project(solid.CellToWorld(firstCell + Vector3Int.up * solidCells.height)) - gridOrigin;
            float determinant = x.x * y.y - x.y * y.x;
            if (Mathf.Abs(determinant) < 0.0001f) return;
            gridU = new Vector2(y.y, -y.x) / determinant;
            gridV = new Vector2(-x.y, x.x) / determinant;
        }

        Vector3 eyeWorld = GetEyePosition();
        Vector2 eye = Project(eyeWorld);
        float reach = rectTransform.rect.size.magnitude * 3f + eye.magnitude;
        float feather = Mathf.Max(1f, (Project(eyeWorld + view.transform.right * 0.45f) - eye).magnitude);
        foreach (var wall in walls)
        {
            if (!wall || !wall.isActiveAndEnabled) continue;
            for (int p = 0; p < wall.pathCount; p++)
            {
                path.Clear();
                wall.GetPath(p, path);
                if (path.Count < 2) continue;
                Vector2 a = Project(wall.transform.TransformPoint(path[path.Count - 1] + wall.offset));
                foreach (Vector2 point in path)
                {
                    Vector2 b = Project(wall.transform.TransformPoint(point + wall.offset));
                    Vector2 da = (a - eye).normalized;
                    Vector2 db = (b - eye).normalized;
                    int start = mesh.currentVertCount;
                    AddShadowVertex(mesh, a);
                    AddShadowVertex(mesh, b);
                    AddShadowVertex(mesh, b + db * reach);
                    AddShadowVertex(mesh, eye + (da + db).normalized * reach);
                    AddShadowVertex(mesh, a + da * reach);
                    mesh.AddTriangle(start, start + 1, start + 2);
                    mesh.AddTriangle(start, start + 2, start + 3);
                    mesh.AddTriangle(start, start + 3, start + 4);
                    float cross = da.x * db.y - da.y * db.x;
                    if (Mathf.Abs(cross) > 0.0001f)
                    {
                        float side = Mathf.Sign(cross);
                        AddFeather(mesh, a, da, -side, reach, feather);
                        AddFeather(mesh, b, db, side, reach, feather);
                    }
                    a = b;
                }
            }
        }
    }

    private Vector3 GetEyePosition()
    {
        const float clearance = 0.08f;
        Vector3 desired = player.position + player.up * 0.45f;
        if (!playerBody || !playerBody.enabled) return desired;

        Vector2 center = playerBody.bounds.center;
        Vector2 eye = playerBody.ClosestPoint(desired);
        eye = Vector2.MoveTowards(eye, center, clearance);

        // A contact can still overlap the body slightly during a physics step.
        Vector2 direction = (eye - center).normalized;
        float distance = Vector2.Distance(center, eye);
        Physics2D.Linecast(center, eye, new ContactFilter2D { useTriggers = false }, eyeHits);
        foreach (var hit in eyeHits)
        {
            if (System.Array.IndexOf(walls, hit.collider) >= 0)
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - clearance));
        }

        Vector2 position = center + direction * distance;
        return new Vector3(position.x, position.y, player.position.z);
    }

    private void AddFeather(VertexHelper mesh, Vector2 corner, Vector2 direction, float side, float reach, float width)
    {
        Vector2 normal = new Vector2(-direction.y, direction.x) * side;
        // Grow the penumbra away from the corner, then keep it at a fixed width.
        Vector2 near = corner + direction * (width * 3f);
        Vector2 far = corner + direction * reach;
        int start = mesh.currentVertCount;
        AddShadowVertex(mesh, corner);
        AddShadowVertex(mesh, near);
        AddShadowVertex(mesh, near + normal * width, 0);
        AddShadowVertex(mesh, far);
        AddShadowVertex(mesh, far + normal * width, 0);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start + 1, start + 3, start + 4);
        mesh.AddTriangle(start + 1, start + 4, start + 2);
    }

    private void AddShadowVertex(VertexHelper mesh, Vector2 position, byte opacity = 255)
    {
        Vector2 offset = position - gridOrigin;
        var uv = new Vector2(Vector2.Dot(offset, gridU), Vector2.Dot(offset, gridV));
        mesh.AddVert(position, new Color32(255, 255, 255, opacity), uv);
    }

    private Vector2 Project(Vector3 world)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,
            view.WorldToScreenPoint(world), null, out Vector2 local);
        return local;
    }
}
