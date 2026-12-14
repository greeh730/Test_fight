using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TestFight.Editor
{
    /// <summary>
    /// Управляет режимом «Без затемнения» для удобной сборки уровней в Scene View:
    /// отключает 2D-освещение сцены, пост-обработку/виньетку Volume, туман (DepthMist),
    /// затемнение краёв тайлов (TilemapSolidEdgeFade / SpriteLitEdgeFade) и краёв параллакса,
    /// не изменяя сериализованные объекты и настройки Play Mode.
    /// </summary>
    [InitializeOnLoad]
    public static class LevelDarkeningToggle
    {
        private const string EditorPrefKey = "Abyss.Editor.DisableAllDarkening";
        private const string SessionPrefix = "Abyss.LDT.";
        private static readonly int DisableDarkeningShaderId = Shader.PropertyToID("_AbyssDisableDarkening");
        private static readonly HashSet<EntityId> AppliedSceneViews = new HashSet<EntityId>();

        public static event Action<bool> StateChanged;

        public static bool IsDarkeningDisabled
        {
            get => EditorPrefs.GetBool(EditorPrefKey, false);
            set => SetDarkeningDisabled(value);
        }

        static LevelDarkeningToggle()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            SceneView.duringSceneGui += OnDuringSceneGui;
            EditorApplication.delayCall += ApplyCurrentState;
        }

        public static void Toggle()
        {
            SetDarkeningDisabled(!IsDarkeningDisabled);
        }

        public static void SetDarkeningDisabled(bool disabled)
        {
            bool changed = IsDarkeningDisabled != disabled;
            EditorPrefs.SetBool(EditorPrefKey, disabled);
            AppliedSceneViews.Clear();

            ApplyCurrentState();

            if (changed)
            {
                StateChanged?.Invoke(disabled);
            }
        }

        public static void ApplyCurrentState()
        {
            bool activeInEditMode = IsDarkeningDisabled && !EditorApplication.isPlayingOrWillChangePlaymode;
            Shader.SetGlobalFloat(DisableDarkeningShaderId, activeInEditMode ? 1f : 0f);

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            if (activeInEditMode)
            {
                foreach (SceneView sv in SceneView.sceneViews)
                {
                    ApplyToSceneView(sv);
                }
            }
            else
            {
                foreach (SceneView sv in SceneView.sceneViews)
                {
                    RestoreSceneView(sv);
                }
            }

            SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        /// <summary>
        /// Рисует общую кнопку переключения для окон редактора уровней.
        /// </summary>
        public static void DrawEditorToggleButton()
        {
            bool disabled = IsDarkeningDisabled;
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = disabled
                ? new Color(1.0f, 0.85f, 0.32f, 1f)
                : new Color(0.82f, 0.86f, 0.92f, 1f);

            string label = disabled
                ? "Затемнение на сцене: ВЫКЛ (нажмите, чтобы вернуть)"
                : "Отключить всё затемнение (для сборки уровней)";

            var tooltip = "Временное отключение затемнения в Edit Mode (Light2D, Edge Fade, туман, фильтры/виньетка Volume). Play Mode и сцена на диске не затрагиваются.";
            if (GUILayout.Button(new GUIContent(label, tooltip), GUILayout.Height(26f)))
            {
                Toggle();
            }

            GUI.backgroundColor = prevBg;
        }

        [MenuItem("Tools/Level/Без затемнения (Редактор уровней)", priority = 5)]
        private static void MenuToggleDarkening()
        {
            Toggle();
        }

        [MenuItem("Tools/Level/Без затемнения (Редактор уровней)", validate = true)]
        private static bool MenuToggleDarkeningValidate()
        {
            Menu.SetChecked("Tools/Level/Без затемнения (Редактор уровней)", IsDarkeningDisabled);
            return true;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.EnteredPlayMode)
            {
                Shader.SetGlobalFloat(DisableDarkeningShaderId, 0f);
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                AppliedSceneViews.Clear();
                ApplyCurrentState();
            }
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            AppliedSceneViews.Clear();
            EditorApplication.delayCall += ApplyCurrentState;
        }

        private static void OnDuringSceneGui(SceneView sv)
        {
            if (sv == null || EditorApplication.isPlayingOrWillChangePlaymode || !IsDarkeningDisabled)
            {
                return;
            }

            if (AppliedSceneViews.Add(sv.GetEntityId()))
            {
                ApplyToSceneView(sv);
            }
        }

        private static void ApplyToSceneView(SceneView sv)
        {
            if (sv == null) return;

            EntityId entityId = sv.GetEntityId();
            string id = EntityId.ToULong(entityId).ToString();
            string savedFlagKey = $"{SessionPrefix}{id}.Saved";
            if (!SessionState.GetBool(savedFlagKey, false))
            {
                SessionState.SetBool(savedFlagKey, true);
                SessionState.SetBool($"{SessionPrefix}{id}.Lighting", sv.sceneLighting);
                SessionState.SetBool($"{SessionPrefix}{id}.ImageEffects", sv.sceneViewState.showImageEffects);
                SessionState.SetBool($"{SessionPrefix}{id}.Fog", sv.sceneViewState.showFog);
            }

            sv.sceneLighting = false;
            sv.sceneViewState.showImageEffects = false;
            sv.sceneViewState.showFog = false;
            AppliedSceneViews.Add(entityId);
            sv.Repaint();
        }

        private static void RestoreSceneView(SceneView sv)
        {
            if (sv == null) return;

            string id = EntityId.ToULong(sv.GetEntityId()).ToString();
            string savedFlagKey = $"{SessionPrefix}{id}.Saved";
            if (!SessionState.GetBool(savedFlagKey, false))
            {
                return;
            }

            sv.sceneLighting = SessionState.GetBool($"{SessionPrefix}{id}.Lighting", true);
            sv.sceneViewState.showImageEffects = SessionState.GetBool($"{SessionPrefix}{id}.ImageEffects", true);
            sv.sceneViewState.showFog = SessionState.GetBool($"{SessionPrefix}{id}.Fog", true);

            SessionState.EraseBool(savedFlagKey);
            SessionState.EraseBool($"{SessionPrefix}{id}.Lighting");
            SessionState.EraseBool($"{SessionPrefix}{id}.ImageEffects");
            SessionState.EraseBool($"{SessionPrefix}{id}.Fog");
            sv.Repaint();
        }
    }

    [Overlay(
        typeof(SceneView),
        OverlayId,
        "Затемнение сцены",
        defaultDisplay = true,
        defaultDockZone = DockZone.RightColumn,
        defaultDockPosition = DockPosition.Top,
        defaultLayout = Layout.Panel)]
    public sealed class LevelDarkeningOverlay : Overlay
    {
        public const string OverlayId = "Abyss/LevelDarkeningPanel";

        private Button _toggleButton;
        private Image _iconImage;
        private Label _textLabel;
        private Texture2D _offIcon;
        private Texture2D _onIcon;

        public override void OnCreated()
        {
            base.OnCreated();
            var offContent = EditorGUIUtility.IconContent("d_SceneViewLighting");
            var onContent = EditorGUIUtility.IconContent("d_SceneViewLighting On");
            _offIcon = offContent != null ? offContent.image as Texture2D : null;
            _onIcon = onContent != null ? onContent.image as Texture2D : _offIcon;
            collapsedIcon = _offIcon;
        }

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement();
            root.style.paddingLeft = 2;
            root.style.paddingRight = 2;
            root.style.paddingTop = 2;
            root.style.paddingBottom = 2;

            _toggleButton = new Button(() =>
            {
                LevelDarkeningToggle.Toggle();
            });
            _toggleButton.tooltip = "Отключить всё затемнение в Scene View (Light2D, Edge Fade, туман DepthMist, фильтры/виньетку Volume) для сборки уровней. Не влияет на Play Mode.";
            _toggleButton.style.flexDirection = FlexDirection.Row;
            _toggleButton.style.alignItems = Align.Center;
            _toggleButton.style.justifyContent = Justify.Center;
            _toggleButton.style.paddingLeft = 8;
            _toggleButton.style.paddingRight = 8;
            _toggleButton.style.paddingTop = 4;
            _toggleButton.style.paddingBottom = 4;
            _toggleButton.style.marginLeft = 0;
            _toggleButton.style.marginRight = 0;
            _toggleButton.style.marginTop = 0;
            _toggleButton.style.marginBottom = 0;
            _toggleButton.style.borderTopWidth = 1;
            _toggleButton.style.borderBottomWidth = 1;
            _toggleButton.style.borderLeftWidth = 1;
            _toggleButton.style.borderRightWidth = 1;
            _toggleButton.style.borderTopLeftRadius = 4;
            _toggleButton.style.borderTopRightRadius = 4;
            _toggleButton.style.borderBottomLeftRadius = 4;
            _toggleButton.style.borderBottomRightRadius = 4;

            _iconImage = new Image();
            _iconImage.style.width = 16;
            _iconImage.style.height = 16;
            _iconImage.style.marginRight = 5;
            _iconImage.scaleMode = ScaleMode.ScaleToFit;

            _textLabel = new Label();
            _textLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _textLabel.style.fontSize = 11;
            _textLabel.style.marginLeft = 0;
            _textLabel.style.marginRight = 0;
            _textLabel.style.paddingLeft = 0;
            _textLabel.style.paddingRight = 0;

            _toggleButton.Add(_iconImage);
            _toggleButton.Add(_textLabel);
            root.Add(_toggleButton);

            root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                LevelDarkeningToggle.StateChanged += OnStateChanged;
                RefreshVisuals(LevelDarkeningToggle.IsDarkeningDisabled);
            });

            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                LevelDarkeningToggle.StateChanged -= OnStateChanged;
            });

            RefreshVisuals(LevelDarkeningToggle.IsDarkeningDisabled);
            return root;
        }

        private void OnStateChanged(bool disabled)
        {
            RefreshVisuals(disabled);
        }

        private void RefreshVisuals(bool disabled)
        {
            if (_toggleButton == null) return;

            if (_textLabel != null)
            {
                _textLabel.text = disabled ? "Затемнение: ВЫКЛ" : "Отключить затемнение";
                _textLabel.style.color = disabled
                    ? new Color(1.0f, 0.92f, 0.65f, 1f)
                    : new Color(0.90f, 0.92f, 0.96f, 1f);
            }

            if (_iconImage != null)
            {
                _iconImage.image = disabled ? _onIcon : _offIcon;
                _iconImage.style.display = _iconImage.image != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (disabled)
            {
                _toggleButton.style.backgroundColor = new Color(0.65f, 0.45f, 0.08f, 0.72f);
                var border = new Color(1.0f, 0.78f, 0.25f, 0.95f);
                _toggleButton.style.borderTopColor = border;
                _toggleButton.style.borderBottomColor = border;
                _toggleButton.style.borderLeftColor = border;
                _toggleButton.style.borderRightColor = border;
            }
            else
            {
                _toggleButton.style.backgroundColor = new Color(0.24f, 0.26f, 0.30f, 0.85f);
                var border = new Color(0.45f, 0.48f, 0.54f, 0.7f);
                _toggleButton.style.borderTopColor = border;
                _toggleButton.style.borderBottomColor = border;
                _toggleButton.style.borderLeftColor = border;
                _toggleButton.style.borderRightColor = border;
            }
        }
    }
}
