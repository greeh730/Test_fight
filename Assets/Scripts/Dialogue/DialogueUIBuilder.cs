using UnityEngine;
using UnityEngine.UI;

namespace Combat.Dialogue
{
    /// <summary>
    /// Единый строитель иерархии и стилизованного визуала диалогового окна,
    /// используемый как в рантайме (DialogueUI.EnsureUIBuilt), так и в Editor-скрипте.
    /// </summary>
    public static class DialogueUIBuilder
    {
        public struct BuiltRefs
        {
            public CanvasGroup MainCanvasGroup;
            public RectTransform WindowRect;
            public DialoguePanelGraphic WindowGraphic;
            public DialogueFrameVfxGraphic WindowVfx;

            public GameObject NamePlateGo;
            public RectTransform NamePlateRect;
            public DialoguePanelGraphic NamePlateGraphic;
            public DialogueFrameVfxGraphic NamePlateVfx;
            public Graphic SpeakerDiamond;
            public Text SpeakerNameText;


            public Text DialogueText;
            public RectTransform DialogueTextRect;

            public GameObject ContinuePrompt;
            public RectTransform ContinuePromptRect;
            public CanvasGroup ContinuePromptGroup;
            public DialoguePanelGraphic KeycapGraphic;
            public Graphic ContinueArrowGraphic;
            public RectTransform ContinueArrowRect;
            public Text KeyHintText;
        }

        public static Font ResolveDefaultFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
                catch { font = null; }
            }
            if (font == null)
            {
                font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Verdana" }, 24);
            }
            return font;
        }

        public static Canvas CreateDialogueCanvas(string canvasName = "DialogueCanvas", int sortingOrder = 520)
        {
            var canvasGo = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        public static BuiltRefs BuildHierarchy(Transform dialogueUIRoot, Font customFont = null)
        {
            Font font = customFont != null ? customFont : ResolveDefaultFont();
            Shader frameShader = Shader.Find("UI/DialogueFrame");
            Shader vfxShader = Shader.Find("UI/DialogueVfx");
#if UNITY_EDITOR
            if (frameShader == null)
            {
                frameShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/UI/UIDialogueFrame.shader");
            }
            if (vfxShader == null)
            {
                vfxShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/UI/UIDialogueVfx.shader");
            }
#endif

            for (int i = dialogueUIRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = dialogueUIRoot.GetChild(i);
                if (Application.isPlaying) Object.Destroy(child.gameObject);
                else Object.DestroyImmediate(child.gameObject);
            }

            var rootRt = dialogueUIRoot as RectTransform ?? dialogueUIRoot.gameObject.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            var mainCg = dialogueUIRoot.GetComponent<CanvasGroup>() ?? dialogueUIRoot.gameObject.AddComponent<CanvasGroup>();

            // 1. Основное окно диалога (снизу по центру)
            var winGo = new GameObject("DialogueWindow", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialoguePanelGraphic));
            winGo.transform.SetParent(rootRt, false);

            var winRt = winGo.GetComponent<RectTransform>();
            winRt.anchorMin = new Vector2(0.5f, 0f);
            winRt.anchorMax = new Vector2(0.5f, 0f);
            winRt.pivot = new Vector2(0.5f, 0f);
            winRt.anchoredPosition = new Vector2(0f, 48f);
            winRt.sizeDelta = new Vector2(960f, 198f);

            var winGraphic = winGo.GetComponent<DialoguePanelGraphic>();
            winGraphic.Configure(compact: false, bleedPx: 24f, pxSize: 3f, explicitShader: frameShader);
            winGraphic.SetTheme(DialogueFrameStyle.Dungeon, new Color(0.65f, 0.88f, 1f, 1f));
            winGraphic.raycastTarget = true;

            // VFX-слой вокруг основного окна (дым, молнии, нити Архе) — лежит ДО текста
            var winVfxGo = new GameObject("WindowVfx", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialogueFrameVfxGraphic));
            winVfxGo.transform.SetParent(winRt, false);
            var winVfxRt = winVfxGo.GetComponent<RectTransform>();
            winVfxRt.anchorMin = Vector2.zero;
            winVfxRt.anchorMax = Vector2.one;
            winVfxRt.offsetMin = Vector2.zero;
            winVfxRt.offsetMax = Vector2.zero;
            var winVfx = winVfxGo.GetComponent<DialogueFrameVfxGraphic>();
            winVfx.Configure(compact: false, pxSize: 3f, explicitShader: vfxShader);
            winVfx.raycastTarget = false;

            // 2. Текст реплики (поверх подложки и VFX, чтобы оставался максимально чётким)
            var bodyGo = new GameObject("DialogueText", typeof(RectTransform), typeof(Text), typeof(Shadow));
            bodyGo.transform.SetParent(winRt, false);
            var bodyRt = bodyGo.GetComponent<RectTransform>();
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(46f, 44f);
            bodyRt.offsetMax = new Vector2(-46f, -38f);
            var bodyText = bodyGo.GetComponent<Text>();
            bodyText.font = font;
            bodyText.fontSize = 26;
            bodyText.fontStyle = FontStyle.Normal;
            bodyText.lineSpacing = 1.24f;
            bodyText.color = new Color(0.95f, 0.96f, 0.99f, 1f);
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.supportRichText = true;
            bodyText.raycastTarget = false;
            AddTextShadow(bodyGo.GetComponent<Shadow>());

            // 3. Индикатор продолжения ([ПРОБЕЛ / ЛКМ] ◆ ▸)
            var promptGo = new GameObject("ContinuePrompt", typeof(RectTransform), typeof(CanvasGroup));
            promptGo.transform.SetParent(winRt, false);
            var promptRt = promptGo.GetComponent<RectTransform>();
            promptRt.anchorMin = new Vector2(1f, 0f);
            promptRt.anchorMax = new Vector2(1f, 0f);
            promptRt.pivot = new Vector2(1f, 0f);
            promptRt.anchoredPosition = new Vector2(-34f, 16f);
            promptRt.sizeDelta = new Vector2(216f, 28f);
            var promptCg = promptGo.GetComponent<CanvasGroup>();

            var badgeGo = new GameObject("KeycapBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialoguePanelGraphic));
            badgeGo.transform.SetParent(promptRt, false);
            var badgeRt = badgeGo.GetComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(0f, 0.5f);
            badgeRt.anchorMax = new Vector2(0f, 0.5f);
            badgeRt.pivot = new Vector2(0f, 0.5f);
            badgeRt.anchoredPosition = Vector2.zero;
            badgeRt.sizeDelta = new Vector2(166f, 30f);
            var keycapGraphic = badgeGo.GetComponent<DialoguePanelGraphic>();
            keycapGraphic.Configure(compact: true, bleedPx: 8f, pxSize: 2.5f, explicitShader: frameShader);
            keycapGraphic.SetTheme(DialogueFrameStyle.Dungeon, new Color(0.65f, 0.88f, 1f, 1f));
            keycapGraphic.raycastTarget = false;

            var keyTextGo = new GameObject("KeyHintText", typeof(RectTransform), typeof(Text));
            keyTextGo.transform.SetParent(badgeRt, false);
            var keyTextRt = keyTextGo.GetComponent<RectTransform>();
            keyTextRt.anchorMin = Vector2.zero;
            keyTextRt.anchorMax = Vector2.one;
            keyTextRt.offsetMin = new Vector2(8f, 0f);
            keyTextRt.offsetMax = new Vector2(-8f, 0f);
            var keyText = keyTextGo.GetComponent<Text>();
            keyText.font = font;
            keyText.fontSize = 13;
            keyText.fontStyle = FontStyle.Bold;
            keyText.color = new Color(0.92f, 0.95f, 1f, 0.95f);
            keyText.alignment = TextAnchor.MiddleCenter;
            keyText.text = "ПРОБЕЛ / ЛКМ";
            keyText.raycastTarget = false;

            var arrowGo = new GameObject("ContinueArrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialogueGlyphGraphic));
            arrowGo.transform.SetParent(promptRt, false);
            var arrowRt = arrowGo.GetComponent<RectTransform>();
            arrowRt.anchorMin = new Vector2(1f, 0.5f);
            arrowRt.anchorMax = new Vector2(1f, 0.5f);
            arrowRt.pivot = new Vector2(1f, 0.5f);
            arrowRt.anchoredPosition = Vector2.zero;
            arrowRt.sizeDelta = new Vector2(46f, 24f);
            var arrowGraphic = arrowGo.GetComponent<DialogueGlyphGraphic>();
            arrowGraphic.GlyphKind = DialogueGlyphKind.DiamondChevron;
            arrowGraphic.color = new Color(0.65f, 0.88f, 1f, 1f);
            arrowGraphic.raycastTarget = false;

            // 4. Плашка имени говорящего (в едином стиле с основным окном)
            var nameGo = new GameObject("SpeakerNamePlate", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialoguePanelGraphic));
            nameGo.transform.SetParent(winRt, false);
            var nameRt = nameGo.GetComponent<RectTransform>();
            nameRt.anchorMin = new Vector2(0f, 1f);
            nameRt.anchorMax = new Vector2(0f, 1f);
            nameRt.pivot = new Vector2(0f, 0.5f);
            nameRt.anchoredPosition = new Vector2(32f, 0f);
            nameRt.sizeDelta = new Vector2(240f, 44f);

            var nameGraphic = nameGo.GetComponent<DialoguePanelGraphic>();
            nameGraphic.Configure(compact: true, bleedPx: 14f, pxSize: 3f, explicitShader: frameShader);
            nameGraphic.SetTheme(DialogueFrameStyle.Dungeon, new Color(0.65f, 0.88f, 1f, 1f));
            nameGraphic.raycastTarget = false;

            var nameVfxGo = new GameObject("NamePlateVfx", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialogueFrameVfxGraphic));
            nameVfxGo.transform.SetParent(nameRt, false);
            var nameVfxRt = nameVfxGo.GetComponent<RectTransform>();
            nameVfxRt.anchorMin = Vector2.zero;
            nameVfxRt.anchorMax = Vector2.one;
            nameVfxRt.offsetMin = Vector2.zero;
            nameVfxRt.offsetMax = Vector2.zero;
            var nameVfx = nameVfxGo.GetComponent<DialogueFrameVfxGraphic>();
            nameVfx.Configure(compact: true, pxSize: 3f, explicitShader: vfxShader);
            nameVfx.raycastTarget = false;

            var diamondGo = new GameObject("SpeakerDiamond", typeof(RectTransform), typeof(CanvasRenderer), typeof(DialogueGlyphGraphic));
            diamondGo.transform.SetParent(nameRt, false);
            var diamondRt = diamondGo.GetComponent<RectTransform>();
            diamondRt.anchorMin = new Vector2(0f, 0.5f);
            diamondRt.anchorMax = new Vector2(0f, 0.5f);
            diamondRt.pivot = new Vector2(0.5f, 0.5f);
            diamondRt.anchoredPosition = new Vector2(26f, 0f);
            diamondRt.sizeDelta = new Vector2(13f, 13f);
            var diamondImg = diamondGo.GetComponent<DialogueGlyphGraphic>();
            diamondImg.GlyphKind = DialogueGlyphKind.Diamond;
            diamondImg.color = new Color(0.65f, 0.88f, 1f, 1f);
            diamondImg.raycastTarget = false;

            var nameTextGo = new GameObject("SpeakerNameText", typeof(RectTransform), typeof(Text), typeof(Shadow));
            nameTextGo.transform.SetParent(nameRt, false);
            var nameTextRt = nameTextGo.GetComponent<RectTransform>();
            nameTextRt.anchorMin = Vector2.zero;
            nameTextRt.anchorMax = Vector2.one;
            nameTextRt.offsetMin = new Vector2(44f, 0f);
            nameTextRt.offsetMax = new Vector2(-18f, 0f);
            var speakerText = nameTextGo.GetComponent<Text>();
            speakerText.font = font;
            speakerText.fontSize = 22;
            speakerText.fontStyle = FontStyle.Bold;
            speakerText.color = new Color(0.85f, 0.94f, 1f, 1f);
            speakerText.alignment = TextAnchor.MiddleLeft;
            speakerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            speakerText.verticalOverflow = VerticalWrapMode.Overflow;
            speakerText.supportRichText = false;
            speakerText.text = "Вова";
            speakerText.raycastTarget = false;
            AddTextShadow(nameTextGo.GetComponent<Shadow>());

            return new BuiltRefs
            {
                MainCanvasGroup = mainCg,
                WindowRect = winRt,
                WindowGraphic = winGraphic,
                WindowVfx = winVfx,
                NamePlateGo = nameGo,
                NamePlateRect = nameRt,
                NamePlateGraphic = nameGraphic,
                NamePlateVfx = nameVfx,
                SpeakerDiamond = diamondImg,
                SpeakerNameText = speakerText,
                DialogueText = bodyText,
                DialogueTextRect = bodyRt,
                ContinuePrompt = promptGo,
                ContinuePromptRect = promptRt,
                ContinuePromptGroup = promptCg,
                KeycapGraphic = keycapGraphic,
                ContinueArrowGraphic = arrowGraphic,
                ContinueArrowRect = arrowRt,
                KeyHintText = keyText
            };
        }

        private static void AddTextShadow(Shadow shadow)
        {
            if (shadow == null) return;
            shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }
    }
}
