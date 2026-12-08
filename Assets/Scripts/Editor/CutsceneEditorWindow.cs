// Assets/Scripts/Editor/CutsceneEditorWindow.cs
#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Combat.Cutscene;

namespace TestFight.Editor
{
    /// <summary>
    /// Визуальный редактор кат-сцен (триггерные зоны, камера, диалоги, движение и анимация персонажей).
    /// Доступен через меню Tools/Cutscene/Cutscene Editor.
    /// </summary>
    public class CutsceneEditorWindow : EditorWindow
    {
        private CutsceneTrigger2D _targetCutscene;
        private SerializedObject _serializedCutscene;
        private Vector2 _scrollPos;
        private string _newCutsceneName = "IntroTrigger";
        private readonly Dictionary<int, bool> _stepFoldouts = new Dictionary<int, bool>();

        [MenuItem("Tools/Cutscene/Cutscene Editor", priority = 30)]
        public static void OpenWindow()
        {
            var win = GetWindow<CutsceneEditorWindow>();
            win.titleContent = new GUIContent("Cutscene Editor");
            win.minSize = new Vector2(430f, 560f);
            win.Show();
        }

        private void OnEnable()
        {
            Selection.selectionChanged += OnSelectionChanged;
            TryPickFromSelectionOrScene();
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= OnSelectionChanged;
        }

        private void OnSelectionChanged()
        {
            if (Selection.activeGameObject != null)
            {
                var found = Selection.activeGameObject.GetComponentInParent<CutsceneTrigger2D>();
                if (found != null && found != _targetCutscene)
                {
                    SetTargetCutscene(found);
                    Repaint();
                }
            }
        }

        private void TryPickFromSelectionOrScene()
        {
            if (Selection.activeGameObject != null)
            {
                var sel = Selection.activeGameObject.GetComponentInParent<CutsceneTrigger2D>();
                if (sel != null)
                {
                    SetTargetCutscene(sel);
                    return;
                }
            }
            var first = FindFirstObjectByType<CutsceneTrigger2D>();
            if (first != null) SetTargetCutscene(first);
        }

        private void SetTargetCutscene(CutsceneTrigger2D trigger)
        {
            _targetCutscene = trigger;
            _serializedCutscene = trigger != null ? new SerializedObject(trigger) : null;
        }

        private void OnGUI()
        {
            DrawTopBar();

            if (_targetCutscene == null)
            {
                EditorGUILayout.HelpBox(
                    "Выберите объект с CutsceneTrigger2D на сцене или нажмите «Создать триггер» выше.",
                    MessageType.Info);
                return;
            }

            if (_serializedCutscene == null || _serializedCutscene.targetObject != _targetCutscene)
            {
                _serializedCutscene = new SerializedObject(_targetCutscene);
            }

            _serializedCutscene.Update();
            _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);

            DrawTriggerSettings();
            EditorGUILayout.Space(6);
            DrawQuickAddButtons();
            EditorGUILayout.Space(6);
            DrawStepsList();
            EditorGUILayout.Space(6);
            DrawEventsSection();

            EditorGUILayout.EndScrollView();
            _serializedCutscene.ApplyModifiedProperties();
        }

        private void DrawTopBar()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Редактор кат-сцен (2D)", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            var picked = (CutsceneTrigger2D)EditorGUILayout.ObjectField("Триггер", _targetCutscene, typeof(CutsceneTrigger2D), true);
            if (picked != _targetCutscene)
            {
                SetTargetCutscene(picked);
            }

            if (GUILayout.Button("Найти на сцене", GUILayout.Width(115)))
            {
                ShowSceneCutscenesMenu();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _newCutsceneName = EditorGUILayout.TextField("Имя новой зоны", _newCutsceneName);
            if (GUILayout.Button("Создать триггер", GUILayout.Width(130)))
            {
                CreateNewCutsceneInScene(_newCutsceneName);
            }
            EditorGUILayout.EndHorizontal();

            if (_targetCutscene != null)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Выделить триггер на сцене"))
                {
                    Selection.activeGameObject = _targetCutscene.gameObject;
                    SceneView.lastActiveSceneView?.FrameSelected();
                }

                EditorGUI.BeginDisabledGroup(!Application.isPlaying);
                if (GUILayout.Button("Запустить сейчас (Play)", GUILayout.Width(165)))
                {
                    _targetCutscene.PlayCutscene();
                }
                EditorGUI.EndDisabledGroup();
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
        }

        private void ShowSceneCutscenesMenu()
        {
            var all = FindObjectsByType<CutsceneTrigger2D>(FindObjectsSortMode.None);
            var menu = new GenericMenu();
            if (all.Length == 0)
            {
                menu.AddDisabledItem(new GUIContent("На сцене нет CutsceneTrigger2D"));
            }
            else
            {
                foreach (var c in all)
                {
                    var captured = c;
                    string title = string.IsNullOrEmpty(c.cutsceneName) ? c.name : $"{c.cutsceneName} ({c.name})";
                    menu.AddItem(new GUIContent(title), c == _targetCutscene, () =>
                    {
                        SetTargetCutscene(captured);
                        Selection.activeGameObject = captured.gameObject;
                        Repaint();
                    });
                }
            }
            menu.ShowAsContext();
        }

        private void CreateNewCutsceneInScene(string rawName)
        {
            string cleanName = string.IsNullOrWhiteSpace(rawName) ? "NewCutscene" : rawName.Trim();
            Vector3 spawnPos = Vector3.zero;
            if (SceneView.lastActiveSceneView != null)
            {
                Vector3 pivot = SceneView.lastActiveSceneView.pivot;
                spawnPos = new Vector3(pivot.x, pivot.y, 0f);
            }

            var go = new GameObject($"Cutscene_{cleanName}");
            Undo.RegisterCreatedObjectUndo(go, "Create Cutscene Trigger");
            go.transform.position = spawnPos;

            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(4f, 5f);

            var trigger = go.AddComponent<CutsceneTrigger2D>();
            trigger.cutsceneName = cleanName;

            var camPoints = new GameObject("CameraPoints");
            camPoints.transform.SetParent(go.transform, false);
            var waypoints = new GameObject("Waypoints");
            waypoints.transform.SetParent(go.transform, false);

            Selection.activeGameObject = go;
            SetTargetCutscene(trigger);
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        private void DrawTriggerSettings()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Параметры триггерной зоны", EditorStyles.boldLabel);

            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("cutsceneName"), new GUIContent("Название"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("playOnce"), new GUIContent("Срабатывать 1 раз"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("playOnStart"), new GUIContent("Запуск при старте"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("lockPlayerControl"), new GUIContent("Блокировать управление"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("showLetterboxBars"), new GUIContent("Чёрные полосы (кино)"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("allowSkipWithEscape"), new GUIContent("Пропуск по Escape"));

            var box = _targetCutscene.GetComponent<BoxCollider2D>();
            if (box != null)
            {
                EditorGUI.BeginChangeCheck();
                Vector2 size = EditorGUILayout.Vector2Field("Размер триггера", box.size);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(box, "Resize Cutscene Trigger");
                    box.size = new Vector2(Mathf.Max(0.2f, size.x), Mathf.Max(0.2f, size.y));
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawQuickAddButtons()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Добавить шаг в сценарий", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Камера")) AddStep(CutsceneStepType.CameraMove);
            if (GUILayout.Button("+ Вернуть камеру")) AddStep(CutsceneStepType.CameraReturnToPlayer);
            if (GUILayout.Button("+ Тряска")) AddStep(CutsceneStepType.CameraShake);
            if (GUILayout.Button("+ Диалог")) AddStep(CutsceneStepType.Dialogue);
            if (GUILayout.Button("+ Движение")) AddStep(CutsceneStepType.MoveActor);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Поворот")) AddStep(CutsceneStepType.FaceDirection);
            if (GUILayout.Button("+ Анимация")) AddStep(CutsceneStepType.PlayAnimation);
            if (GUILayout.Button("+ Пауза")) AddStep(CutsceneStepType.Wait);
            if (GUILayout.Button("+ Объект Вкл/Выкл")) AddStep(CutsceneStepType.SetObjectActive);
            if (GUILayout.Button("+ Событие")) AddStep(CutsceneStepType.UnityEventAction);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Переворот камеры")) AddStep(CutsceneStepType.CameraRotate);
            if (GUILayout.Button("+ Эффект/Взрыв")) AddStep(CutsceneStepType.SpawnPrefab);
            if (GUILayout.Button("+ JoJo эффект")) AddStep(CutsceneStepType.JoJoOverlay);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void AddStep(CutsceneStepType type)
        {
            SerializedProperty stepsProp = _serializedCutscene.FindProperty("steps");
            int idx = stepsProp.arraySize;
            stepsProp.InsertArrayElementAtIndex(idx);
            SerializedProperty item = stepsProp.GetArrayElementAtIndex(idx);

            item.FindPropertyRelative("stepType").enumValueIndex = (int)type;
            item.FindPropertyRelative("stepLabel").stringValue = "";
            item.FindPropertyRelative("waitForCompletion").boolValue = true;
            item.FindPropertyRelative("duration").floatValue = type == CutsceneStepType.CameraShake ? 0.35f : (type == CutsceneStepType.CameraRotate ? 2.6f : 1.0f);
            item.FindPropertyRelative("changeOrthoSize").boolValue = true;
            item.FindPropertyRelative("targetOrthoSize").floatValue = 5.5f;
            item.FindPropertyRelative("targetRotationZ").floatValue = 180f;
            item.FindPropertyRelative("zoomPulseAmount").floatValue = 1.1f;
            item.FindPropertyRelative("spawnDestroyAfter").floatValue = 3f;
            item.FindPropertyRelative("showJoJoOverlay").boolValue = true;
            item.FindPropertyRelative("joJoText").stringValue = "ゴ  ゴ  ゴ  ゴ";
            item.FindPropertyRelative("shakeIntensity").floatValue = 0.25f;
            item.FindPropertyRelative("moveSpeed").floatValue = 4.5f;
            item.FindPropertyRelative("autoFlipX").boolValue = true;
            item.FindPropertyRelative("animatorMoveParam").stringValue = "Speed";
            item.FindPropertyRelative("animatorMoveValue").floatValue = 1f;
            item.FindPropertyRelative("faceRight").boolValue = true;
            item.FindPropertyRelative("setActive").boolValue = true;
            item.FindPropertyRelative("dialogueLines").ClearArray();

            if (type == CutsceneStepType.Dialogue)
            {
                SerializedProperty lines = item.FindPropertyRelative("dialogueLines");
                lines.InsertArrayElementAtIndex(0);
                SerializedProperty l0 = lines.GetArrayElementAtIndex(0);
                l0.FindPropertyRelative("speakerName").stringValue = "Персонаж";
                l0.FindPropertyRelative("speakerColor").colorValue = new Color(1f, 0.85f, 0.35f, 1f);
                l0.FindPropertyRelative("text").stringValue = "Текст реплики...";
                l0.FindPropertyRelative("typingSpeed").floatValue = 38f;
                l0.FindPropertyRelative("portraitScale").vector2Value = Vector2.one;
            }

            _stepFoldouts[idx] = true;
        }

        private void DrawStepsList()
        {
            SerializedProperty stepsProp = _serializedCutscene.FindProperty("steps");
            EditorGUILayout.LabelField($"Сценарий: {stepsProp.arraySize} шаг(ов)", EditorStyles.boldLabel);

            for (int i = 0; i < stepsProp.arraySize; i++)
            {
                SerializedProperty stepProp = stepsProp.GetArrayElementAtIndex(i);
                var type = (CutsceneStepType)stepProp.FindPropertyRelative("stepType").enumValueIndex;
                string customLabel = stepProp.FindPropertyRelative("stepLabel").stringValue;
                string header = string.IsNullOrEmpty(customLabel)
                    ? $"{i + 1}. {GetStepDisplayName(type)}"
                    : $"{i + 1}. {GetStepDisplayName(type)} — {customLabel}";

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                // Заголовок карточки шага с кнопками управления
                EditorGUILayout.BeginHorizontal();
                bool expanded = !_stepFoldouts.TryGetValue(i, out bool val) || val;
                expanded = EditorGUILayout.Foldout(expanded, header, true, EditorStyles.foldoutHeader);
                _stepFoldouts[i] = expanded;

                EditorGUI.BeginDisabledGroup(i == 0);
                if (GUILayout.Button("▲", GUILayout.Width(24)))
                {
                    stepsProp.MoveArrayElement(i, i - 1);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    return;
                }
                EditorGUI.EndDisabledGroup();

                EditorGUI.BeginDisabledGroup(i >= stepsProp.arraySize - 1);
                if (GUILayout.Button("▼", GUILayout.Width(24)))
                {
                    stepsProp.MoveArrayElement(i, i + 1);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    return;
                }
                EditorGUI.EndDisabledGroup();

                if (GUILayout.Button("Дубль", GUILayout.Width(48)))
                {
                    stepsProp.InsertArrayElementAtIndex(i);
                    _stepFoldouts[i + 1] = true;
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    return;
                }

                if (GUILayout.Button("✕", GUILayout.Width(24)))
                {
                    stepsProp.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    return;
                }
                EditorGUILayout.EndHorizontal();

                if (expanded)
                {
                    EditorGUI.indentLevel++;
                    DrawStepBody(stepProp, type, i);
                    EditorGUI.indentLevel--;
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawStepBody(SerializedProperty stepProp, CutsceneStepType type, int index)
        {
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("stepType"), new GUIContent("Тип шага"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("stepLabel"), new GUIContent("Заметка"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("waitForCompletion"), new GUIContent("Ждать завершения (иначе параллельно)"));

            switch (type)
            {
                case CutsceneStepType.Wait:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Длительность (сек)"));
                    break;

                case CutsceneStepType.CameraMove:
                    DrawCameraMoveFields(stepProp, index);
                    break;

                case CutsceneStepType.CameraReturnToPlayer:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Время возврата (сек)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("easeCurve"), new GUIContent("Кривая"));
                    break;

                case CutsceneStepType.CameraShake:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("shakeIntensity"), new GUIContent("Сила тряски"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Длительность (сек)"));
                    break;

                case CutsceneStepType.Dialogue:
                    DrawDialogueFields(stepProp);
                    break;

                case CutsceneStepType.MoveActor:
                    DrawMoveActorFields(stepProp, index);
                    break;

                case CutsceneStepType.FaceDirection:
                    DrawActorSelector(stepProp);
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("lookAtTarget"), new GUIContent("Смотреть на объект (опц.)"));
                    if (stepProp.FindPropertyRelative("lookAtTarget").objectReferenceValue == null)
                    {
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("faceRight"), new GUIContent("Смотреть вправо"));
                    }
                    break;

                case CutsceneStepType.PlayAnimation:
                    DrawActorSelector(stepProp);
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("animatorTrigger"), new GUIContent("Animator Trigger"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("animatorStateName"), new GUIContent("Или State Name"));
                    break;

                case CutsceneStepType.SetObjectActive:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("targetObject"), new GUIContent("Объект"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("setActive"), new GUIContent("Активен"));
                    break;

                case CutsceneStepType.UnityEventAction:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("onExecute"), new GUIContent("Событие"));
                    break;

                case CutsceneStepType.CameraRotate:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("targetRotationZ"), new GUIContent("Целевой угол Z (°)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Длительность (сек)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("shakeIntensity"), new GUIContent("Сила тряски при перевороте"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("zoomPulseAmount"), new GUIContent("Пульс зума"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("easeCurve"), new GUIContent("Кривая"));
                    break;

                case CutsceneStepType.SpawnPrefab:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("prefabToSpawn"), new GUIContent("Префаб (взрыв/эффект)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("spawnPoint"), new GUIContent("Точка спавна"));
                    if (stepProp.FindPropertyRelative("spawnPoint").objectReferenceValue == null)
                    {
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("spawnFallbackPos"), new GUIContent("Координаты XY"));
                    }
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("spawnDestroyAfter"), new GUIContent("Удалить через (сек, 0=нет)"));
                    break;

                case CutsceneStepType.JoJoOverlay:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("showJoJoOverlay"), new GUIContent("Показать JoJo эффект"));
                    if (stepProp.FindPropertyRelative("showJoJoOverlay").boolValue)
                    {
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("joJoText"), new GUIContent("Текст символов"));
                    }
                    break;
            }
        }

        private void DrawCameraMoveFields(SerializedProperty stepProp, int index)
        {
            SerializedProperty pointProp = stepProp.FindPropertyRelative("cameraTargetPoint");
            EditorGUILayout.PropertyField(pointProp, new GUIContent("Точка камеры"));

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Записать из Scene View"))
            {
                CaptureCameraFromSceneView(stepProp, index);
            }
            EditorGUI.BeginDisabledGroup(pointProp.objectReferenceValue == null);
            if (GUILayout.Button("Показать в Scene View", GUILayout.Width(160)))
            {
                var pt = (Transform)pointProp.objectReferenceValue;
                if (pt != null && SceneView.lastActiveSceneView != null)
                {
                    float ortho = stepProp.FindPropertyRelative("changeOrthoSize").boolValue
                        ? stepProp.FindPropertyRelative("targetOrthoSize").floatValue
                        : 5.5f;
                    SceneView.lastActiveSceneView.LookAt(pt.position, Quaternion.identity, ortho * 2f);
                }
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();

            if (pointProp.objectReferenceValue == null)
            {
                EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("cameraFallbackPos"), new GUIContent("Координаты XY"));
            }

            SerializedProperty changeOrtho = stepProp.FindPropertyRelative("changeOrthoSize");
            EditorGUILayout.PropertyField(changeOrtho, new GUIContent("Менять приближение (OrthoSize)"));
            if (changeOrtho.boolValue)
            {
                EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("targetOrthoSize"), new GUIContent("Целевой OrthoSize"));
            }
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Время перелёта (сек)"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("easeCurve"), new GUIContent("Кривая"));
        }

        private void CaptureCameraFromSceneView(SerializedProperty stepProp, int index)
        {
            SceneView sv = SceneView.lastActiveSceneView;
            Vector3 pos = sv != null ? new Vector3(sv.pivot.x, sv.pivot.y, 0f) : _targetCutscene.transform.position;
            float ortho = sv != null ? Mathf.Clamp(sv.size * 0.5f, 2f, 20f) : 5.5f;

            SerializedProperty pointProp = stepProp.FindPropertyRelative("cameraTargetPoint");
            Transform pt = (Transform)pointProp.objectReferenceValue;

            if (pt == null)
            {
                Transform group = EnsureChildGroup(_targetCutscene.transform, "CameraPoints");
                var ptGo = new GameObject($"CamPoint_Step{index + 1}");
                Undo.RegisterCreatedObjectUndo(ptGo, "Create Camera Point");
                ptGo.transform.SetParent(group, false);
                pt = ptGo.transform;
                pointProp.objectReferenceValue = pt;
            }

            Undo.RecordObject(pt, "Update Camera Point");
            pt.position = pos;
            stepProp.FindPropertyRelative("changeOrthoSize").boolValue = true;
            stepProp.FindPropertyRelative("targetOrthoSize").floatValue = Mathf.Round(ortho * 10f) / 10f;
            EditorSceneManager.MarkSceneDirty(_targetCutscene.gameObject.scene);
        }

        private void DrawActorSelector(SerializedProperty stepProp)
        {
            SerializedProperty usePlayerProp = stepProp.FindPropertyRelative("usePlayerAsActor");
            EditorGUILayout.PropertyField(usePlayerProp, new GUIContent("Персонаж = Игрок"));
            if (!usePlayerProp.boolValue)
            {
                EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("actor"), new GUIContent("Персонаж (Transform)"));
            }
        }

        private void DrawMoveActorFields(SerializedProperty stepProp, int index)
        {
            DrawActorSelector(stepProp);

            SerializedProperty targetProp = stepProp.FindPropertyRelative("moveTargetPoint");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(targetProp, new GUIContent("Точка назначения"));
            if (GUILayout.Button("+ Точка", GUILayout.Width(68)))
            {
                Transform group = EnsureChildGroup(_targetCutscene.transform, "Waypoints");
                var wp = new GameObject($"Waypoint_Step{index + 1}");
                Undo.RegisterCreatedObjectUndo(wp, "Create Waypoint");
                wp.transform.SetParent(group, false);
                wp.transform.position = SceneView.lastActiveSceneView != null
                    ? new Vector3(SceneView.lastActiveSceneView.pivot.x, SceneView.lastActiveSceneView.pivot.y, 0f)
                    : _targetCutscene.transform.position;
                targetProp.objectReferenceValue = wp.transform;
                Selection.activeGameObject = wp;
            }
            EditorGUILayout.EndHorizontal();

            if (targetProp.objectReferenceValue == null)
            {
                EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("moveFallbackPos"), new GUIContent("Координаты XY"));
            }

            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("moveSpeed"), new GUIContent("Скорость"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("autoFlipX"), new GUIContent("Авторазворот по X"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("animatorMoveParam"), new GUIContent("Animator параметр (опц.)"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("animatorMoveValue"), new GUIContent("Значение параметра"));
        }

        private void DrawDialogueFields(SerializedProperty stepProp)
        {
            SerializedProperty linesProp = stepProp.FindPropertyRelative("dialogueLines");

            for (int i = 0; i < linesProp.arraySize; i++)
            {
                SerializedProperty line = linesProp.GetArrayElementAtIndex(i);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"Реплика {i + 1}", EditorStyles.boldLabel);
                if (GUILayout.Button("✕", GUILayout.Width(22)))
                {
                    linesProp.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    return;
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(line.FindPropertyRelative("speakerName"), new GUIContent("Имя"));
                EditorGUILayout.PropertyField(line.FindPropertyRelative("speakerColor"), GUIContent.none, GUILayout.Width(55));
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.PropertyField(line.FindPropertyRelative("text"), new GUIContent("Текст"));
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(line.FindPropertyRelative("portrait"), new GUIContent("Портрет"));
                EditorGUILayout.PropertyField(line.FindPropertyRelative("portraitOnRight"), new GUIContent("Справа"), GUILayout.Width(130));
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.PropertyField(line.FindPropertyRelative("autoAdvanceDelay"), new GUIContent("Автопереход (0 = клик)"));
                EditorGUILayout.EndVertical();
            }

            if (GUILayout.Button("+ Добавить реплику"))
            {
                int idx = linesProp.arraySize;
                linesProp.InsertArrayElementAtIndex(idx);
                SerializedProperty nl = linesProp.GetArrayElementAtIndex(idx);
                nl.FindPropertyRelative("speakerName").stringValue = "Персонаж";
                nl.FindPropertyRelative("speakerColor").colorValue = new Color(1f, 0.85f, 0.35f, 1f);
                nl.FindPropertyRelative("text").stringValue = "";
                nl.FindPropertyRelative("typingSpeed").floatValue = 38f;
                nl.FindPropertyRelative("portraitScale").vector2Value = Vector2.one;
            }
        }

        private void DrawEventsSection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("События начала / конца кат-сцены", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("onCutsceneStarted"), new GUIContent("On Started"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("onCutsceneFinished"), new GUIContent("On Finished"));
            EditorGUILayout.EndVertical();
        }

        private static Transform EnsureChildGroup(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null) return child;
            var go = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(go, $"Create {childName}");
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static string GetStepDisplayName(CutsceneStepType type) => type switch
        {
            CutsceneStepType.Wait => "Пауза",
            CutsceneStepType.CameraMove => "Камера → Точка",
            CutsceneStepType.CameraReturnToPlayer => "Камера → Игрок",
            CutsceneStepType.CameraShake => "Тряска камеры",
            CutsceneStepType.Dialogue => "Диалог",
            CutsceneStepType.MoveActor => "Движение персонажа",
            CutsceneStepType.FaceDirection => "Поворот персонажа",
            CutsceneStepType.PlayAnimation => "Анимация",
            CutsceneStepType.SetObjectActive => "Вкл/Выкл объект",
            CutsceneStepType.UnityEventAction => "Событие",
            CutsceneStepType.CameraRotate => "Переворот камеры",
            CutsceneStepType.SpawnPrefab => "Эффект / Взрыв",
            CutsceneStepType.JoJoOverlay => "JoJo эффект",
            _ => type.ToString()
        };
    }
}
#endif
