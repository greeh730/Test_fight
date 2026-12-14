using Combat.Props;
using UnityEngine;
using UnityEngine.UI;

public sealed class ArcheWalletUI : MonoBehaviour
{
    private Canvas canvas;
    private CanvasGroup visibility;
    private Image icon;
    private Text amount;
    private float lastPickup = float.NegativeInfinity;
    private bool nearShop;
    private bool pulsePickup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        var root = new GameObject("Кошелёк Архе", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        DontDestroyOnLoad(root);
        root.AddComponent<ArcheWalletUI>();
    }

    private void Awake()
    {
        canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        canvas.enabled = false;
        visibility = gameObject.AddComponent<CanvasGroup>();
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        icon = CreateElement<Image>("Частица Архе", -84, 54, 54);
        var asset = Resources.Load<GameObject>("VFX/ArcheParticle");
        icon.sprite = asset.GetComponentInChildren<SpriteRenderer>().sprite;
        icon.preserveAspect = true;
        amount = CreateElement<Text>("Количество", -24, 240, 54);
        amount.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        amount.fontSize = 32;
        amount.fontStyle = FontStyle.Bold;
        amount.alignment = TextAnchor.MiddleRight;
        ArcheParticlePickup.OnArcheChanged += ShowPickup;
    }

    private T CreateElement<T>(string label, float x, float width, float height) where T : Graphic
    {
        var element = new GameObject(label, typeof(RectTransform)).AddComponent<T>();
        var rt = element.rectTransform;
        rt.SetParent(transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.one;
        rt.anchoredPosition = new Vector2(x, -16);
        rt.sizeDelta = new Vector2(width, height);
        element.raycastTarget = false;
        return element;
    }

    private void ShowPickup(int gained, int total)
    {
        SetBalance(total);
        lastPickup = Time.unscaledTime;
        visibility.alpha = 1f;
        canvas.enabled = true;
        pulsePickup = gained > 0;
        UpdatePulse(pulsePickup ? 1f : 0f);
    }

    private void Update()
    {
        bool near = ShopUpgrade2D.PlayerNearUpgrade();
        if (nearShop != near)
        {
            nearShop = near;
            SetBalance(ArcheParticlePickup.CollectedArche);
            canvas.enabled = true;
        }
        if (!canvas.enabled) return;
        float elapsed = Time.unscaledTime - lastPickup;
        UpdatePulse(pulsePickup ? Mathf.Clamp01(1f - elapsed / 0.32f) : 0f);
        if (nearShop)
        {
            visibility.alpha = 1f;
            return;
        }
        visibility.alpha = Mathf.SmoothStep(1f, 0f, (elapsed - 5f) / 0.5f);
        if (elapsed >= 5.5f) canvas.enabled = false;
    }

    private void SetBalance(int total)
    {
        amount.text = total.ToString();
        var anchor = nearShop ? Vector2.up : Vector2.one;
        foreach (var rect in new[] { amount.rectTransform, icon.rectTransform })
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        amount.alignment = nearShop ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        amount.rectTransform.anchoredPosition = new Vector2(nearShop ? 84f : -24f, -16f);
        icon.rectTransform.anchoredPosition = new Vector2(nearShop ? 24f : -32f - amount.preferredWidth * 1.16f, -16f);
    }

    private void UpdatePulse(float strength)
    {
        amount.color = Color.Lerp(Color.white, new Color(1f, 0.82f, 0.2f), strength);
        amount.rectTransform.localScale = Vector3.one * (1f + 0.16f * strength);
    }

    private void OnDestroy() => ArcheParticlePickup.OnArcheChanged -= ShowPickup;
}
