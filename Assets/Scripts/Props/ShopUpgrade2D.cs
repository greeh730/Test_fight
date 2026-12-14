using System.Collections;
using System.Collections.Generic;
using Combat.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Combat.Props
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class ShopUpgrade2D : MonoBehaviour
    {
        public enum UpgradeKind { Health, Damage, Speed }

        [System.Serializable]
        public struct BonusValues
        {
            public float first;
            public float second;
            public float third;

            public BonusValues(float first, float second, float third)
            {
                this.first = first;
                this.second = second;
                this.third = third;
            }
        }

        public static BonusValues DefaultBonuses(UpgradeKind upgrade) => upgrade switch
        {
            UpgradeKind.Damage => new BonusValues(10f, 10f, 15f),
            UpgradeKind.Speed => new BonusValues(10f, 10f, 10f),
            _ => new BonusValues(15f, 10f, 5f)
        };

        private static readonly List<ShopUpgrade2D> ActiveStalls = new();
        private static readonly HashSet<string> Purchased = new();
        private static int lastPurchaseFrame = -1;
        private string purchaseKey;
        private bool Sold => Purchased.Contains(purchaseKey);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPurchases()
        {
            Purchased.Clear();
            lastPurchaseFrame = -1;
        }

        public static string[] GetPurchases()
        {
            var keys = new string[Purchased.Count];
            Purchased.CopyTo(keys);
            return keys;
        }

        public static void RestorePurchases(string[] keys)
        {
            Purchased.Clear();
            if (keys != null) Purchased.UnionWith(keys);
            foreach (var stall in ActiveStalls)
                stall.SetDisplayVisible(!stall.Sold);
        }

        public static bool PlayerNearUpgrade()
        {
            foreach (var stall in ActiveStalls)
                if (!stall.Sold && stall.player && !stall.player.IsDead &&
                    Vector2.Distance(stall.player.transform.position, stall.transform.position) <= stall.interactionRadius)
                    return true;
            return false;
        }

        [SerializeField] private UpgradeKind kind;
        [SerializeField] private BonusValues bonuses = new BonusValues(15f, 10f, 5f);
        [SerializeField, Min(0)] private int price = 5;
        [SerializeField, Min(0.1f)] private float interactionRadius = 1.6f;
        [SerializeField] private Vector3 panelOffset = new Vector3(0f, 0.52f, 0f);

        private PlayerHealth2D player;
        private SpriteRenderer figure;
        private Light2D figureLight;
        private ParticleSystemRenderer sparks;
        private Canvas canvas;
        private CanvasGroup panel;
        private Text prompt;
        private Text counter;
        private Font font;
        private Camera sceneCamera;
        private bool buying;
        private Transform flyingFigure;
        private SpriteRenderer tintedPlayer;
        private Color previousColor;
        private Color appliedColor;

        private void Awake()
        {
            purchaseKey = gameObject.scene.path + ":" + kind + ":" +
                transform.position.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            figure = GetComponent<SpriteRenderer>();
            figureLight = GetComponentInChildren<Light2D>();
            sparks = GetComponentInChildren<ParticleSystemRenderer>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildUI();
        }

        private void LateUpdate()
        {
            if (!player) player = FindAnyObjectByType<PlayerHealth2D>();
            if (!sceneCamera) sceneCamera = Camera.main;
            Vector3 screen = sceneCamera
                ? sceneCamera.WorldToScreenPoint(transform.position + panelOffset)
                : Vector3.back;
            bool showPanel = CanInteract() && screen.z > 0f;
            if (showPanel)
            {
                panel.transform.position = (Vector2)screen;
                bool affordable = ArcheParticlePickup.CollectedArche >= price;
                prompt.color = affordable ? Color.white : new Color(0.75f, 0.75f, 0.75f);
                if (Keyboard.current?.eKey.wasPressedThisFrame == true) TryPurchase();
            }
            panel.alpha = Mathf.MoveTowards(panel.alpha, showPanel && !buying ? 1f : 0f, Time.unscaledDeltaTime * 6f);

            int count = player ? player.GetShopUpgradeCount(kind) : 0;
            foreach (var stall in ActiveStalls)
            {
                if (stall == this) break;
                if (stall.kind == kind && stall.gameObject.scene == gameObject.scene) count = 0;
            }
            counter.transform.parent.gameObject.SetActive(count > 0);
            if (count > 0)
            {
                counter.text = count.ToString();
                int slot = 0;
                for (int i = 0; i < (int)kind; i++)
                    if (player.GetShopUpgradeCount((UpgradeKind)i) > 0) slot++;
                var badge = (RectTransform)counter.transform.parent;
                badge.anchoredPosition = new Vector2(62f + slot * 100f, 38f);
            }
        }

        private bool CanInteract()
        {
            if (Sold || buying || Time.timeScale <= 0f || !player || player.IsDead || SceneTransitionCrystal2D.HasInteraction) return false;
            Vector2 playerPosition = player.transform.position;
            float distance = (playerPosition - (Vector2)transform.position).sqrMagnitude;
            if (distance > interactionRadius * interactionRadius) return false;
            bool earlierStall = true;
            foreach (var stall in ActiveStalls)
            {
                if (stall == this)
                {
                    earlierStall = false;
                    continue;
                }
                if (stall.Sold || stall.gameObject.scene != gameObject.scene) continue;
                float otherDistance = (playerPosition - (Vector2)stall.transform.position).sqrMagnitude;
                if (otherDistance <= stall.interactionRadius * stall.interactionRadius &&
                    (otherDistance < distance || (otherDistance == distance && earlierStall))) return false;
            }
            return true;
        }

        private bool TryPurchase()
        {
            if (lastPurchaseFrame == Time.frameCount || !CanInteract() ||
                (price != 0 && !ArcheParticlePickup.TrySpend(price))) return false;
            lastPurchaseFrame = Time.frameCount;
            buying = true;
            Purchased.Add(purchaseKey);
            var buyer = player;
            buyer.AddShopUpgrade(kind, bonuses);
            StartCoroutine(AbsorbUpgrade(buyer));
            return true;
        }

        private IEnumerator AbsorbUpgrade(PlayerHealth2D buyer)
        {
            flyingFigure = new GameObject("Поглощение улучшения").transform;
            flyingFigure.SetParent(transform, true);
            Vector3 origin = transform.position;
            Vector3 originalScale = transform.lossyScale;
            var sprite = flyingFigure.gameObject.AddComponent<SpriteRenderer>();
            sprite.sprite = figure.sprite;
            sprite.sharedMaterial = figure.sharedMaterial;
            sprite.sortingLayerID = figure.sortingLayerID;
            sprite.sortingOrder = figure.sortingOrder + 1;
            SetDisplayVisible(false);
            const float flightTime = 0.42f;
            for (float elapsed = 0f; elapsed < flightTime && buyer && !buyer.IsDead; elapsed += Time.deltaTime)
            {
                float progress = elapsed / flightTime;
                Vector3 target = buyer.GetComponent<SpriteRenderer>().bounds.center;
                flyingFigure.position = Vector3.Lerp(origin, target, progress * progress) + Vector3.up * (0.35f * Mathf.Sin(progress * Mathf.PI));
                flyingFigure.localScale = Vector3.Lerp(originalScale, Vector3.zero, progress) / transform.lossyScale.x;
                yield return null;
            }
            Destroy(flyingFigure.gameObject);
            flyingFigure = null;

            if (buyer && !buyer.IsDead)
            {
                tintedPlayer = buyer.GetComponent<SpriteRenderer>();
                previousColor = tintedPlayer.color;
                Color tint = figureLight ? figureLight.color : Color.red;
                for (float elapsed = 0f; elapsed < 0.36f && !buyer.IsDead; elapsed += Time.deltaTime)
                {
                    if (elapsed > 0f && tintedPlayer.color != appliedColor) break;
                    appliedColor = Color.Lerp(tint, previousColor, elapsed / 0.36f);
                    tintedPlayer.color = appliedColor;
                    yield return null;
                }
                ClearTint();
            }
            buying = false;
        }

        private void ClearTint()
        {
            if (tintedPlayer && tintedPlayer.color == appliedColor) tintedPlayer.color = previousColor;
            tintedPlayer = null;
        }

        private void SetDisplayVisible(bool visible)
        {
            figure.enabled = visible;
            if (figureLight) figureLight.enabled = visible;
            if (sparks) sparks.enabled = visible;
        }

        private void OnDisable()
        {
            ActiveStalls.Remove(this);
            StopAllCoroutines();
            ClearTint();
            if (flyingFigure) Destroy(flyingFigure.gameObject);
            buying = false;
            if (canvas) canvas.enabled = false;
            if (panel) panel.alpha = 0f;
        }

        private void OnEnable()
        {
            ActiveStalls.Add(this);
            SetDisplayVisible(!Sold);
            if (canvas) canvas.enabled = true;
        }

        private void OnDestroy()
        {
            if (canvas) Destroy(canvas.gameObject);
        }

        private void BuildUI()
        {
            var root = new GameObject("UI магазина", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 35;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            const float cardWidth = 240f;
            var topCenter = new Vector2(0.5f, 1f);
            float extraHeight = kind == UpgradeKind.Damage ? 24f : 0f;
            var card = AddImage(root.transform, "Улучшение", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(cardWidth, 232f + extraHeight),
                new Color(0.07f, 0.07f, 0.07f, 0.78f));
            card.rectTransform.pivot = new Vector2(0.5f, 0f);
            panel = card.gameObject.AddComponent<CanvasGroup>();
            panel.alpha = 0f;
            AddImage(card.transform, "Акцент", topCenter, new Vector2(0f, -1.5f), new Vector2(cardWidth, 3f),
                figureLight ? figureLight.color : Color.red);
            var benefits = AddText(card.transform, "Баффы", topCenter, new Vector2(0f, -69f - extraHeight / 2f), new Vector2(202f, 98f + extraHeight), 17);
            benefits.alignment = TextAnchor.UpperLeft;
            benefits.lineSpacing = 1.48f;
            benefits.color = new Color(0.12f, 1f, 0.18f);
            benefits.text = kind switch
            {
                UpgradeKind.Damage => FormatBenefits(
                    ("+Урон от обычных атак", bonuses.first), ("+Урон разреза из стойки", bonuses.second),
                    ("+Атаки быстрее вводят\nпротивника в оглушение", bonuses.third)),
                UpgradeKind.Speed => FormatBenefits(
                    ("+Скорость передвижения", bonuses.first), ("+Скорость атак", bonuses.second), ("+Высота прыжка", bonuses.third)),
                _ => FormatBenefits(
                    ("+Усиление лечения", bonuses.second), ("+Запас здоровья", bonuses.first), ("+Сопротивление урону", bonuses.third))
            };

            var cost = AddText(card.transform, "Цена", topCenter, new Vector2(0f, -155f), new Vector2(100f, 40f), 27);
            cost.alignment = TextAnchor.MiddleLeft;
            cost.text = price.ToString();
            cost.color = new Color(1f, 0.88f, 0.12f);
            const float iconSize = 36f;
            const float priceGap = 8f;
            float priceWidth = Mathf.Max(cost.preferredWidth, 1f);
            float priceLeft = -(iconSize + priceGap + priceWidth) / 2f;
            cost.rectTransform.sizeDelta = new Vector2(priceWidth + 2f, 40f);
            cost.rectTransform.anchoredPosition = new Vector2(priceLeft + iconSize + priceGap + (priceWidth + 2f) / 2f, -155f - extraHeight);
            var currencyIcon = AddImage(card.transform, "Частица Архе", topCenter,
                new Vector2(priceLeft + iconSize / 2f, -155f - extraHeight), Vector2.one * iconSize, Color.white);
            currencyIcon.sprite = Resources.Load<GameObject>("VFX/ArcheParticle").GetComponentInChildren<SpriteRenderer>().sprite;
            currencyIcon.preserveAspect = true;

            var keyBackground = AddImage(card.transform, "Клавиша покупки", new Vector2(0.5f, 0f), new Vector2(0f, 6f),
                new Vector2(58f, 44f), new Color(0.035f, 0.035f, 0.035f, 0.84f));
            prompt = AddText(keyBackground.transform, "Подсказка", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58f, 44f), 27);
            prompt.text = "E";

            var badge = AddImage(root.transform, "Купленные улучшения", Vector2.zero, new Vector2(62f, 38f), new Vector2(92f, 42f),
                new Color(0.065f, 0.037f, 0.057f, 0.84f));
            var counterIcon = AddImage(badge.transform, "Иконка улучшения", Vector2.zero, new Vector2(24f, 21f), new Vector2(30f, 30f), Color.white);
            counterIcon.sprite = figure.sprite;
            counterIcon.preserveAspect = true;
            counter = AddText(badge.transform, "Количество", Vector2.zero, new Vector2(61f, 21f), new Vector2(47f, 36f), 22);
            badge.gameObject.SetActive(false);
        }

        private static string FormatBenefits(params (string label, float value)[] entries)
        {
            var enabled = new List<string>(entries.Length);
            foreach (var entry in entries)
                if (entry.value > 0f) enabled.Add(entry.label);
            return string.Join("\n", enabled);
        }

        private static Image AddImage(Transform parent, string label, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var image = AddGraphic<Image>(parent, label, anchor, position, size);
            image.color = color;
            return image;
        }

        private Text AddText(Transform parent, string label, Vector2 anchor, Vector2 position, Vector2 size, int fontSize)
        {
            var text = AddGraphic<Text>(parent, label, anchor, position, size);
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            return text;
        }

        private static T AddGraphic<T>(Transform parent, string label, Vector2 anchor, Vector2 position, Vector2 size) where T : Graphic
        {
            var graphic = new GameObject(label, typeof(RectTransform)).AddComponent<T>();
            var rect = graphic.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            graphic.raycastTarget = false;
            return graphic;
        }
    }
}
