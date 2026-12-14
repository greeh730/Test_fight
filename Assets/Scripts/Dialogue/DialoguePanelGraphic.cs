using UnityEngine;
using UnityEngine.UI;

namespace Combat.Dialogue
{
    /// <summary>
    /// Пиксель-арт рендерер диалоговой рамки на базе шейдера UI/DialogueFrame.
    /// Поддерживает 3 единых стиля:
    /// - Dungeon: каменная кладка с трещинами;
    /// - DarkArche: живая дымящаяся мембрана тёмной Архе;
    /// - RobertAnomaly: "лагающая" магическая аномалия с переливающимися контурами.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(CanvasRenderer))]
    public class DialoguePanelGraphic : MaskableGraphic
    {
        [Header("--- Тема и размеры пикселя ---")]
        [SerializeField] private DialogueFrameStyle frameStyle = DialogueFrameStyle.Dungeon;
        [SerializeField] private bool isCompactPlate = false;
        [SerializeField, Min(1f)] private float pixelSize = 3f;
        [SerializeField, Min(0f)] private float bleedPadding = 22f;
        [SerializeField] private Color speakerColor = new Color(0.65f, 0.88f, 1f, 1f);

        [Header("--- Цвета аномалии Роберта (4 Архе) ---")]
        [SerializeField] private Color robertGold = new Color(0.86f, 0.68f, 0.24f, 1f);
        [SerializeField] private Color robertGreen = new Color(0.28f, 0.74f, 0.45f, 1f);
        [SerializeField] private Color robertViolet = new Color(0.58f, 0.34f, 0.90f, 1f);
        [SerializeField] private Color robertRed = new Color(0.82f, 0.26f, 0.32f, 1f);

        [Header("--- Шейдер ---")]
        [SerializeField] private Shader frameShader;

        private Material _runtimeMaterial;
        private float _animTime;
        private Vector2 _lastRectSize;

        private static readonly int ThemeModeId = Shader.PropertyToID("_ThemeMode");
        private static readonly int RectSizeId = Shader.PropertyToID("_RectSize");
        private static readonly int AnimTimeId = Shader.PropertyToID("_AnimTime");
        private static readonly int IsNamePlateId = Shader.PropertyToID("_IsNamePlate");
        private static readonly int SpeakerColorId = Shader.PropertyToID("_SpeakerColor");
        private static readonly int ColorGoldId = Shader.PropertyToID("_ColorGold");
        private static readonly int ColorGreenId = Shader.PropertyToID("_ColorGreen");
        private static readonly int ColorVioletId = Shader.PropertyToID("_ColorViolet");
        private static readonly int ColorRedId = Shader.PropertyToID("_ColorRed");

        public DialogueFrameStyle FrameStyle => frameStyle;

        public Color AccentColor
        {
            get => speakerColor;
            set
            {
                if (speakerColor == value) return;
                speakerColor = value;
                SyncMaterialProperties();
            }
        }

        public void Configure(bool compact, float bleedPx, float pxSize = 3f, Shader explicitShader = null)
        {
            isCompactPlate = compact;
            bleedPadding = Mathf.Max(0f, bleedPx);
            pixelSize = Mathf.Max(1f, pxSize);
            if (explicitShader != null) frameShader = explicitShader;
            EnsureMaterial();
            SyncMaterialProperties();
            SetVerticesDirty();
        }

        public void SetTheme(DialogueFrameStyle style, Color accent)
        {
            frameStyle = style == DialogueFrameStyle.Auto ? DialogueFrameStyle.Dungeon : style;
            speakerColor = accent;
            EnsureMaterial();
            SyncMaterialProperties();
        }

        public void SetAnimTime(float unscaledTime)
        {
            _animTime = unscaledTime;
            if (_runtimeMaterial != null)
            {
                _runtimeMaterial.SetFloat(AnimTimeId, _animTime);
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            EnsureMaterial();
            SyncMaterialProperties();
            SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_runtimeMaterial != null)
            {
                if (Application.isPlaying) Destroy(_runtimeMaterial);
                else DestroyImmediate(_runtimeMaterial);
                _runtimeMaterial = null;
            }
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            SyncMaterialProperties();
            SetVerticesDirty();
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            EnsureMaterial();
            SyncMaterialProperties();
            SetVerticesDirty();
        }
#endif

        public override Material materialForRendering
        {
            get
            {
                EnsureMaterial();
                if (_runtimeMaterial == null) return base.materialForRendering;
                return GetModifiedMaterial(_runtimeMaterial);
            }
        }

        private void EnsureMaterial()
        {
            if (frameShader == null)
            {
                frameShader = Shader.Find("UI/DialogueFrame");
#if UNITY_EDITOR
                if (frameShader == null)
                {
                    frameShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/UI/UIDialogueFrame.shader");
                }
#endif
            }
            if (frameShader == null) return;

            if (_runtimeMaterial == null || _runtimeMaterial.shader != frameShader)
            {
                if (_runtimeMaterial != null)
                {
                    if (Application.isPlaying) Destroy(_runtimeMaterial);
                    else DestroyImmediate(_runtimeMaterial);
                }

                _runtimeMaterial = new Material(frameShader)
                {
                    name = "DialogueFrame_RuntimeMat",
                    hideFlags = HideFlags.DontSave
                };
                SetMaterialDirty();
            }
        }

        private void SyncMaterialProperties()
        {
            if (_runtimeMaterial == null) return;

            Rect r = GetPixelAdjustedRect();
            _lastRectSize = new Vector2(Mathf.Max(8f, r.width), Mathf.Max(8f, r.height));

            float mode = 0f;
            if (frameStyle == DialogueFrameStyle.DarkArche) mode = 1f;
            else if (frameStyle == DialogueFrameStyle.RobertAnomaly) mode = 2f;

            _runtimeMaterial.SetFloat(ThemeModeId, mode);
            _runtimeMaterial.SetVector(RectSizeId, new Vector4(_lastRectSize.x, _lastRectSize.y, bleedPadding, pixelSize));
            _runtimeMaterial.SetFloat(AnimTimeId, _animTime);
            _runtimeMaterial.SetFloat(IsNamePlateId, isCompactPlate ? 1f : 0f);
            _runtimeMaterial.SetColor(SpeakerColorId, speakerColor);
            _runtimeMaterial.SetColor(ColorGoldId, robertGold);
            _runtimeMaterial.SetColor(ColorGreenId, robertGreen);
            _runtimeMaterial.SetColor(ColorVioletId, robertViolet);
            _runtimeMaterial.SetColor(ColorRedId, robertRed);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 2f || rect.height <= 2f) return;

            if ((_lastRectSize - rect.size).sqrMagnitude > 0.01f)
            {
                SyncMaterialProperties();
            }

            float b = bleedPadding;
            float x0 = rect.xMin - b;
            float y0 = rect.yMin - b;
            float x1 = rect.xMax + b;
            float y1 = rect.yMax + b;

            float u0 = -b;
            float v0 = -b;
            float u1 = rect.width + b;
            float v1 = rect.height + b;

            Color c = color;
            vh.AddVert(new Vector3(x0, y0, 0f), c, new Vector4(u0, v0, 0f, 0f));
            vh.AddVert(new Vector3(x0, y1, 0f), c, new Vector4(u0, v1, 0f, 0f));
            vh.AddVert(new Vector3(x1, y1, 0f), c, new Vector4(u1, v1, 0f, 0f));
            vh.AddVert(new Vector3(x1, y0, 0f), c, new Vector4(u1, v0, 0f, 0f));

            vh.AddTriangle(0, 1, 2);
            vh.AddTriangle(0, 2, 3);
        }
    }
}
