// Assets/Scripts/Focus/FocusStrikeVFX.cs
using UnityEngine;
using Combat.VFX;

/// <summary>
/// Визуальный pixel-art эффект фокусного выпада (Assets/VFX/Удары 2/Фокус/1..4.png).
/// Работает в реальном времени (Time.unscaledDeltaTime), чтобы чётко проигрываться во время slow-mo фокуса.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public class FocusStrikeVFX : MonoBehaviour
{
    private const float FadeDuration = 0.16f;

    private static Material _unlitMat;

    private SpriteRenderer _sr;
    private Sprite[] _frames;
    private float _strikeDuration = 0.2f;
    private float _elapsed;
    private Color _baseColor = Color.white;

    public static FocusStrikeVFX Spawn(
        Vector3 origin,
        Vector2 direction,
        float strikeRange,
        float strikeWidth,
        float strikeDuration,
        Sprite[] customFrames = null)
    {
        Sprite[] frames = ResolveFrames(customFrames);
        if (frames == null || frames.Length == 0 || frames[0] == null)
        {
            return null;
        }

        EnsureMaterial();

        var go = new GameObject("FocusStrikeVFX");
        go.transform.position = new Vector3(origin.x, origin.y, -1.1f);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = _unlitMat;
        sr.sortingOrder = 46;
        sr.sprite = frames[0];

        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
        float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        go.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
        sr.flipY = dir.x < 0f;

        Sprite refSprite = frames[frames.Length - 1] != null ? frames[frames.Length - 1] : frames[0];
        float nativeWidth = refSprite != null && refSprite.pixelsPerUnit > 0.01f
            ? (refSprite.rect.width / refSprite.pixelsPerUnit)
            : 4.0f;
        float scaleX = Mathf.Max(0.4f, strikeRange / Mathf.Max(0.25f, nativeWidth));
        float scaleY = Mathf.Clamp(strikeWidth / 1.15f, 0.9f, 2.2f);
        go.transform.localScale = new Vector3(scaleX, scaleY, 1f);

        var vfx = go.AddComponent<FocusStrikeVFX>();
        vfx._sr = sr;
        vfx._frames = frames;
        vfx._strikeDuration = Mathf.Max(0.05f, strikeDuration);
        vfx._elapsed = 0f;
        vfx._baseColor = Color.white;
        sr.color = Color.white;

        return vfx;
    }

    public void SetImpactTint(Color tint)
    {
        _baseColor = tint;
        if (_sr != null)
        {
            Color c = tint;
            c.a *= _sr.color.a;
            _sr.color = c;
        }
    }

    private void Update()
    {
        if (_frames == null || _frames.Length == 0 || _sr == null)
        {
            Destroy(gameObject);
            return;
        }

        _elapsed += Time.unscaledDeltaTime;
        float totalDuration = _strikeDuration + FadeDuration;

        if (_elapsed >= totalDuration)
        {
            Destroy(gameObject);
            return;
        }

        float p = _elapsed / _strikeDuration;
        int idx = Mathf.Clamp(Mathf.FloorToInt(p * _frames.Length), 0, _frames.Length - 1);

        if (_frames[idx] != null && _sr.sprite != _frames[idx])
        {
            _sr.sprite = _frames[idx];
        }

        float alpha = 1f;
        if (_elapsed > _strikeDuration)
        {
            float fadeT = Mathf.Clamp01((_elapsed - _strikeDuration) / FadeDuration);
            alpha = 1f - fadeT * fadeT;
        }

        Color col = _baseColor;
        col.a *= alpha;
        _sr.color = col;
    }

    private static Sprite[] ResolveFrames(Sprite[] customFrames)
    {
        if (customFrames != null && customFrames.Length > 0 && customFrames[0] != null)
        {
            return customFrames;
        }

        AttackVfxCatalog catalog = AttackVfxCatalog.Load();
        if (catalog != null && catalog.focusStrikeFrames != null && catalog.focusStrikeFrames.Length > 0 && catalog.focusStrikeFrames[0] != null)
        {
            return catalog.focusStrikeFrames;
        }

#if UNITY_EDITOR
        var fallback = new Sprite[4];
        for (int i = 0; i < 4; i++)
        {
            fallback[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/VFX/Удары 2/Фокус/{i + 1}.png");
        }
        if (fallback[0] != null) return fallback;
#endif
        return null;
    }

    private static void EnsureMaterial()
    {
        if (_unlitMat != null) return;
        Shader s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (s == null) s = Shader.Find("Sprites/Default");
        if (s != null) _unlitMat = new Material(s);
    }
}
