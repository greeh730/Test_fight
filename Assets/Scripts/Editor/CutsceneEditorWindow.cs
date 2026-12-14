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
        private int _cameraFrameStep = -1;
        private int _sceneActionStep = -1;
        private double _sceneActionStart;
        private double _sceneActionEnd;

        private static readonly string[] DialogueTemplateOptions =
            { "Выбрать шаблон…", "Роберт", "Драматург", "Вова" };

        // Акценты из готовых реплик пролога.
        private static readonly Color[] DialogueTemplateColors =
        {
            new Color32(11, 152, 30, 255),
            new Color32(171, 12, 241, 255),
            new Color(1f, 0.85f, 0.35f, 1f)
        };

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
            SceneView.duringSceneGui += DrawCameraFrame;
            SceneView.duringSceneGui += DrawSceneAction;
            EditorApplication.update += RepaintSceneAction;
            TryPickFromSelectionOrScene();
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            SceneView.duringSceneGui -= DrawCameraFrame;
            SceneView.duringSceneGui -= DrawSceneAction;
            EditorApplication.update -= RepaintSceneAction;
            SceneView.RepaintAll();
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
            _cameraFrameStep = -1;
            _sceneActionStep = -1;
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
            if (_serializedCutscene.ApplyModifiedProperties()) SceneView.RepaintAll();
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

            var selected = Selection.activeGameObject;
            if (selected != null && selected.scene.IsValid() &&
                selected.TryGetComponent(out BoxCollider2D existingZone) && existingZone.isTrigger &&
                !selected.TryGetComponent<CutsceneTrigger2D>(out _) &&
                GUILayout.Button("Добавить катсцену на выбранный триггер"))
            {
                Vector2 size = existingZone.size;
                var added = Undo.AddComponent<CutsceneTrigger2D>(selected);
                existingZone.size = size;
                added.cutsceneName = selected.name;
                SetTargetCutscene(added);
            }

            if (_targetCutscene != null)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Выделить триггер на сцене"))
                {
                    Selection.activeGameObject = _targetCutscene.gameObject;
                    SceneView.lastActiveSceneView?.FrameSelected();
                }

                if (CutscenePreview.IsActive && Application.isPlaying)
                {
                    if (GUILayout.Button("Выйти из предпросмотра"))
                        EditorApplication.isPlaying = false;
                }
                else
                {
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode && !Application.isPlaying))
                    {
                        if (GUILayout.Button(Application.isPlaying ? "Запустить сейчас" : "Предпросмотр с начала"))
                        {
                            if (Application.isPlaying) _targetCutscene.PlayCutscene();
                            else CutscenePreview.Start(_targetCutscene);
                        }
                    }
                }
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
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("waitingEnemies"),
                new GUIContent("Враги, ожидающие катсцену", "Перетащи врагов из Hierarchy. Выжившие получат ИИ после катсцены."), true);
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("lockPlayerControl"), new GUIContent("Блокировать управление"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("teachFocusAfterDialogue"), new GUIContent("Практика фокуса после диалога"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("showLetterboxBars"), new GUIContent("Чёрные полосы (кино)"));
            EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("allowSkipWithEscape"), new GUIContent("Пропуск по Escape"));
            var returnCamera = _serializedCutscene.FindProperty("returnCameraAtEnd");
            EditorGUILayout.PropertyField(returnCamera, new GUIContent("Вернуть камеру в конце"));
            if (returnCamera.boolValue)
                EditorGUILayout.PropertyField(_serializedCutscene.FindProperty("cameraReturnDuration"), new GUIContent("Время возврата"));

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

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Появление")) AddStep(CutsceneStepType.ShowActor);
            if (GUILayout.Button("+ Исчезновение")) AddStep(CutsceneStepType.HideActor);
            if (GUILayout.Button("+ Гибель")) AddStep(CutsceneStepType.KillActor);
            if (GUILayout.Button("+ Молнии Роберта")) AddStep(CutsceneStepType.RobertLightning);
            EditorGUILayout.EndHorizontal();
            if (GUILayout.Button("+ Драматург бьёт Вову")) AddStep(CutsceneStepType.DramaturgLightning);

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("+ Роберт"))
                    AddActorPreset("Assets/Prefabs/EasterEggs/Robert_Guardian.prefab", "Роберт");
                if (GUILayout.Button("+ Драматург"))
                    AddActorPreset("Assets/Prefabs/Characters/Dramaturg_DarkArche.prefab", "Драматург");
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
        }

        private void AddActorPreset(string prefabPath, string actorName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;

            var actors = EnsureChildGroup(_targetCutscene.transform, "Actors");
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab, actors);
            Undo.RegisterCreatedObjectUndo(actor, $"Добавить персонажа — {actorName}");
            actor.name = actorName;
            actor.transform.position = _targetCutscene.transform.position;
            actor.SetActive(false);

            // Use the prefab's artwork while the sequence drives the actor.
            var robert = actor.GetComponent<EasterEggs.RobertGuardian2D>();
            if (robert != null)
            {
                var settings = new SerializedObject(robert);
                actor.transform.localScale = Vector3.one * settings.FindProperty("scaleMultiplier").floatValue;
                settings.FindProperty("cutsceneActor").boolValue = true;
                settings.ApplyModifiedProperties();
            }
            var speech = actor.GetComponent<Combat.Characters.DramaturgSpeechController>();
            if (speech != null) Undo.DestroyObjectImmediate(speech);
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor);
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor.transform);

            var step = AddStep(CutsceneStepType.ShowActor);
            step.FindPropertyRelative("actor").objectReferenceValue = actor.transform;
            step.FindPropertyRelative("stepLabel").stringValue = actorName;
        }

        private SerializedProperty AddStep(CutsceneStepType type)
        {
            SerializedProperty stepsProp = _serializedCutscene.FindProperty("steps");
            int idx = stepsProp.arraySize;
            stepsProp.InsertArrayElementAtIndex(idx);
            SerializedProperty item = stepsProp.GetArrayElementAtIndex(idx);

            item.FindPropertyRelative("stepType").enumValueIndex = (int)type;
            item.FindPropertyRelative("lightningCaster").objectReferenceValue = null;
            item.FindPropertyRelative("dramaturgLightningTarget").objectReferenceValue = null;
            item.FindPropertyRelative("lightningTargets").ClearArray();
            item.FindPropertyRelative("stepLabel").stringValue = "";
            item.FindPropertyRelative("waitForCompletion").boolValue = true;
            item.FindPropertyRelative("duration").floatValue = type == CutsceneStepType.CameraShake ? 0.35f : (type == CutsceneStepType.CameraRotate ? 2.6f : 1.0f);
            item.FindPropertyRelative("changeOrthoSize").boolValue = true;
            item.FindPropertyRelative("targetOrthoSize").floatValue = 5.5f;
            item.FindPropertyRelative("minimumCameraWidth").floatValue = 0f;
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
            item.FindPropertyRelative("actor").objectReferenceValue = null;
            item.FindPropertyRelative("usePlayerAsActor").boolValue = false;
            item.FindPropertyRelative("placeActorOnShow").boolValue = false;
            item.FindPropertyRelative("appearancePoint").objectReferenceValue = null;
            item.FindPropertyRelative("dialogueLines").ClearArray();

            if (type == CutsceneStepType.Dialogue)
            {
                SerializedProperty lines = item.FindPropertyRelative("dialogueLines");
                AppendDialogueLine(lines).FindPropertyRelative("text").stringValue = "Текст реплики...";
            }

            _stepFoldouts[idx] = true;
            return item;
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
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    {
                        if (type == CutsceneStepType.MoveActor || type == CutsceneStepType.FaceDirection ||
                            type == CutsceneStepType.ShowActor || type == CutsceneStepType.HideActor ||
                            type == CutsceneStepType.KillActor || type == CutsceneStepType.PlayAnimation)
                        {
                            if (GUILayout.Button("Показать персонажа в Scene"))
                            {
                                _sceneActionStep = i;
                                _sceneActionStart = EditorApplication.timeSinceStartup;
                                _sceneActionEnd = _sceneActionStart + 1;
                                SceneView.RepaintAll();
                            }
                        }
                        if (GUILayout.Button("Предпросмотр только этого шага"))
                        {
                            _serializedCutscene.ApplyModifiedProperties();
                            CutscenePreview.Start(_targetCutscene, i);
                        }
                    }
                    EditorGUI.indentLevel--;
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawStepBody(SerializedProperty stepProp, CutsceneStepType type, int index)
        {
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("stepType"), new GUIContent("Тип шага"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("stepLabel"), new GUIContent("Заметка"));
            if (type != CutsceneStepType.Dialogue)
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

                case CutsceneStepType.RobertLightning:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("lightningCaster"), new GUIContent("Роберт (из Hierarchy)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("lightningTargets"), new GUIContent("Враги-цели"), true);
                    break;

                case CutsceneStepType.DramaturgLightning:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("lightningCaster"), new GUIContent("Драматург (из Hierarchy)"));
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("dramaturgLightningTarget"), new GUIContent("Вова (из Hierarchy)"));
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

                case CutsceneStepType.HideActor:
                    DrawDisappearanceActor(stepProp.FindPropertyRelative("actor"));
                    break;

                case CutsceneStepType.ShowActor:
                case CutsceneStepType.KillActor:
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("actor"), new GUIContent("Персонаж"));
                    if (type == CutsceneStepType.ShowActor)
                    {
                        var place = stepProp.FindPropertyRelative("placeActorOnShow");
                        EditorGUILayout.PropertyField(place, new GUIContent("Появиться в заданной точке"));
                        if (place.boolValue)
                            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("appearancePoint"), new GUIContent("Точка появления"));
                    }
                    else if (type == CutsceneStepType.KillActor)
                    {
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("animatorTrigger"), new GUIContent("Триггер анимации (NPC)"));
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("animatorStateName"), new GUIContent("Или состояние Animator"));
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Пауза до скрытия"));
                    }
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
                    EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("spawnFlightDuration"), new GUIContent("Время полёта"));
                    if (stepProp.FindPropertyRelative("spawnFlightDuration").floatValue > 0f)
                    {
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("spawnFlightOffset"), new GUIContent("Смещение после полёта"));
                        EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("spawnFlightArcHeight"), new GUIContent("Высота дуги"));
                    }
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
            if (GUILayout.Button(_cameraFrameStep == index ? "Скрыть рамку" : "Показать рамку камеры"))
            {
                _cameraFrameStep = _cameraFrameStep == index ? -1 : index;
                if (_cameraFrameStep >= 0 && SceneView.lastActiveSceneView &&
                    TryGetCameraFrame(index, out var center, out var size, out var rotation))
                {
                    var corners = FrameCorners(center, size, rotation);
                    var bounds = new Bounds(center, Vector3.zero);
                    foreach (var corner in corners) bounds.Encapsulate(corner);
                    SceneView.lastActiveSceneView.Frame(bounds, false);
                }
                SceneView.RepaintAll();
            }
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
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("minimumCameraWidth"),
                new GUIContent("Мин. ширина кадра", "В единицах сцены. 0 использует обычное кадрирование."));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("duration"), new GUIContent("Время перелёта (сек)"));
            EditorGUILayout.PropertyField(stepProp.FindPropertyRelative("easeCurve"), new GUIContent("Кривая"));
        }

        private bool TryGetCameraFrame(int index, out Vector3 center, out Vector2 size, out Quaternion rotation)
        {
            center = Vector3.zero;
            size = Vector2.zero;
            rotation = Quaternion.identity;
            if (!_targetCutscene || index < 0 || index >= _targetCutscene.steps.Count) return false;
            var step = _targetCutscene.steps[index];
            if (step == null || step.stepType != CutsceneStepType.CameraMove) return false;

            var camera = Camera.main;
            float aspect = camera ? camera.aspect : 16f / 9f;
            float defaultSize = camera ? camera.orthographicSize : 5.5f;
            float ortho = defaultSize;
            for (int i = 0; i <= index; i++)
            {
                var prior = _targetCutscene.steps[i];
                if (prior == null) continue;
                if (prior.stepType == CutsceneStepType.CameraReturnToPlayer) ortho = defaultSize;
                else if (prior.stepType == CutsceneStepType.CameraMove)
                {
                    if (prior.changeOrthoSize) ortho = Mathf.Max(1f, prior.targetOrthoSize);
                    ortho = Mathf.Max(ortho, prior.minimumCameraWidth / (2f * aspect));
                }
            }
            center = step.cameraTargetPoint ? (Vector2)step.cameraTargetPoint.position : step.cameraFallbackPos;
            size = 2f * ortho * new Vector2(aspect, 1f);
            rotation = camera ? camera.transform.rotation : Quaternion.identity;
            return true;
        }

        private static Vector3[] FrameCorners(Vector3 center, Vector2 size, Quaternion rotation)
        {
            float x = size.x * 0.5f;
            float y = size.y * 0.5f;
            return new[] {
                center + rotation * new Vector3(-x, -y), center + rotation * new Vector3(-x, y),
                center + rotation * new Vector3(x, y), center + rotation * new Vector3(x, -y)
            };
        }

        private void DrawCameraFrame(SceneView view)
        {
            if (Event.current.type != EventType.Repaint ||
                !TryGetCameraFrame(_cameraFrameStep, out var center, out var size, out var rotation)) return;
            var corners = FrameCorners(center, size, rotation);
            var outline = new Color(1f, 0.78f, 0.2f);
            Handles.DrawSolidRectangleWithOutline(corners, new Color(1f, 0.78f, 0.2f, 0.055f), outline);
            Handles.Label(corners[1], $"Кадр {_cameraFrameStep + 1} · {size.x:0.##} × {size.y:0.##}");
        }

        private void RepaintSceneAction()
        {
            if (_sceneActionStep >= 0 && EditorApplication.timeSinceStartup < _sceneActionEnd &&
                !EditorApplication.isPlayingOrWillChangePlaymode)
                SceneView.RepaintAll();
        }

        private void DrawSceneAction(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || EditorApplication.isPlayingOrWillChangePlaymode ||
                !_targetCutscene || _sceneActionStep < 0 || _sceneActionStep >= _targetCutscene.steps.Count) return;
            var step = _targetCutscene.steps[_sceneActionStep];
            if (step == null) return;
            Transform actor = step.actor;
            if (step.usePlayerAsActor)
            {
                foreach (var root in _targetCutscene.gameObject.scene.GetRootGameObjects())
                {
                    var player = root.GetComponentInChildren<Combat.Player.PlayerController2D>(true);
                    if (!player) continue;
                    actor = player.transform;
                    break;
                }
            }
            if (!actor) return;
            var spriteRenderer = actor.GetComponentInChildren<SpriteRenderer>(true);
            if (!spriteRenderer || !spriteRenderer.sprite) return;
            Vector3 start = step.usePlayerAsActor ? _targetCutscene.transform.position : actor.position;
            for (int i = 0; i < _sceneActionStep; i++)
            {
                var prior = _targetCutscene.steps[i];
                if (prior == null || (step.usePlayerAsActor ? !prior.usePlayerAsActor && prior.actor != actor :
                    prior.usePlayerAsActor || prior.actor != actor)) continue;
                if (prior.stepType == CutsceneStepType.MoveActor)
                    start = prior.moveTargetPoint ? prior.moveTargetPoint.position : (Vector3)prior.moveFallbackPos;
                if (prior.stepType == CutsceneStepType.ShowActor && prior.placeActorOnShow && prior.appearancePoint)
                    start = prior.appearancePoint.position;
            }
            Vector3 destination = start;
            bool flip = spriteRenderer.flipX ^ (actor.lossyScale.x < 0);
            if (step.stepType == CutsceneStepType.MoveActor)
            {
                destination = step.moveTargetPoint ? step.moveTargetPoint.position : (Vector3)step.moveFallbackPos;
                if (step.autoFlipX && !Mathf.Approximately(destination.x, start.x)) flip = destination.x < start.x;
                _sceneActionEnd = _sceneActionStart + Vector3.Distance(start, destination) / Mathf.Max(0.1f, step.moveSpeed) + 0.1;
                using (new Handles.DrawingScope(new Color(0.25f, 1f, 0.65f)))
                    Handles.DrawDottedLine(start, destination, 4f);
                DrawActorSprite(spriteRenderer, actor, destination, flip, 0.35f);
            }
            else if (step.stepType == CutsceneStepType.ShowActor && step.placeActorOnShow && step.appearancePoint)
                destination = start = step.appearancePoint.position;
            else if (step.stepType == CutsceneStepType.FaceDirection)
                flip = step.lookAtTarget ? step.lookAtTarget.position.x < start.x : !step.faceRight;

            float distance = Mathf.Max(0.1f, step.moveSpeed) * (float)(EditorApplication.timeSinceStartup - _sceneActionStart);
            DrawActorSprite(spriteRenderer, actor, Vector3.MoveTowards(start, destination, distance), flip, 0.85f);
        }

        private static void DrawActorSprite(SpriteRenderer renderer, Transform actor, Vector3 point, bool flip, float alpha)
        {
            var sprite = renderer.sprite;
            Vector3 center = point + renderer.transform.TransformPoint(sprite.bounds.center) - actor.position;
            Vector3 scale = renderer.transform.lossyScale;
            float x = sprite.bounds.extents.x * Mathf.Abs(scale.x);
            float y = sprite.bounds.extents.y * Mathf.Abs(scale.y);
            var a = HandleUtility.WorldToGUIPoint(center + new Vector3(-x, y));
            var b = HandleUtility.WorldToGUIPoint(center + new Vector3(x, -y));
            var source = sprite.rect;
            var texture = sprite.texture;
            var uv = new Rect((flip ? source.xMax : source.xMin) / texture.width, source.yMin / texture.height,
                (flip ? -source.width : source.width) / texture.width, source.height / texture.height);
            Handles.BeginGUI();
            Color original = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTextureWithTexCoords(Rect.MinMaxRect(a.x, a.y, b.x, b.y), texture, uv);
            GUI.color = original;
            Handles.EndGUI();
        }

        private void CaptureCameraFromSceneView(SerializedProperty stepProp, int index)
        {
            SceneView sv = SceneView.lastActiveSceneView;
            if (!sv || !sv.camera || !TryReadSceneFrame(sv.camera, Camera.main, out var pos, out var ortho))
            {
                ShowNotification(new GUIContent("Открой вид уровня в Scene и повтори запись."));
                return;
            }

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
            stepProp.FindPropertyRelative("targetOrthoSize").floatValue = ortho;
            _cameraFrameStep = index;
            EditorSceneManager.MarkSceneDirty(_targetCutscene.gameObject.scene);
            SceneView.RepaintAll();
        }

        private static bool TryReadSceneFrame(Camera sceneCamera, Camera gameCamera, out Vector3 center, out float ortho)
        {
            center = Vector3.zero;
            ortho = 0f;
            var levelPlane = new Plane(Vector3.forward, Vector3.zero);
            Vector3 right = gameCamera ? gameCamera.transform.right : Vector3.right;
            Vector3 up = gameCamera ? gameCamera.transform.up : Vector3.up;
            float aspect = gameCamera ? gameCamera.aspect : 16f / 9f;
            var centerRay = sceneCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            if (!levelPlane.Raycast(centerRay, out float centerDistance)) return false;
            center = centerRay.GetPoint(centerDistance);
            float halfWidth = 0f;
            float halfHeight = 0f;
            for (int y = 0; y <= 1; y++)
            for (int x = 0; x <= 1; x++)
            {
                var ray = sceneCamera.ViewportPointToRay(new Vector3(x, y));
                if (!levelPlane.Raycast(ray, out float distance)) return false;
                Vector3 offset = ray.GetPoint(distance) - center;
                halfWidth = Mathf.Max(halfWidth, Mathf.Abs(Vector3.Dot(offset, right)));
                halfHeight = Mathf.Max(halfHeight, Mathf.Abs(Vector3.Dot(offset, up)));
            }
            ortho = Mathf.Max(1f, Mathf.Max(halfHeight, halfWidth / aspect));
            return true;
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

        private void DrawDisappearanceActor(SerializedProperty actorProp)
        {
            var actors = new List<Transform> { null };
            var names = new List<string> { "—" };
            foreach (var root in _targetCutscene.gameObject.scene.GetRootGameObjects())
            foreach (var actor in root.GetComponentsInChildren<Transform>(true))
            {
                if (!Combat.Characters.ActorDisappearance.TryGetAccent(actor, out _)) continue;
                actors.Add(actor);
                names.Add(actor.parent ? actor.parent.name + " / " + actor.name : actor.name);
            }

            int current = actors.IndexOf(actorProp.objectReferenceValue as Transform);
            int selected = EditorGUILayout.Popup("Персонаж (Hierarchy)", current, names.ToArray());
            if (selected >= 0 && selected != current) actorProp.objectReferenceValue = actors[selected];
            EditorGUILayout.LabelField("Дрожь и схлопывание", "≈ 1 сек.");
        }

        private void DrawDialogueFields(SerializedProperty stepProp)
        {
            SerializedProperty linesProp = stepProp.FindPropertyRelative("dialogueLines");
            var actors = new List<Transform> { null };
            var actorNames = new List<string> { "—" };
            foreach (var root in _targetCutscene.gameObject.scene.GetRootGameObjects())
            foreach (var actor in root.GetComponentsInChildren<Transform>(true))
            {
                bool dramaturg = actor.GetComponent<Combat.Characters.DramaturgEntityVisual>();
                bool robert = actor.GetComponent<EasterEggs.RobertGuardian2D>() ||
                    PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(actor.gameObject)
                        .EndsWith("/Robert_Guardian.prefab", System.StringComparison.OrdinalIgnoreCase) &&
                    PrefabUtility.IsAnyPrefabInstanceRoot(actor.gameObject) ||
                    actor.name == "Роберт" && actor.GetComponent<SpriteRenderer>();
                if (!dramaturg && !robert) continue;
                actors.Add(actor);
                actorNames.Add((dramaturg ? "Драматург" : "Роберт") + " · " +
                    (actor.parent ? actor.parent.name + " / " : "") + actor.name);
            }
            string[] actorOptions = actorNames.ToArray();

            for (int i = 0; i < linesProp.arraySize; i++)
            {
                SerializedProperty line = linesProp.GetArrayElementAtIndex(i);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"Реплика {i + 1}", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(i == 0))
                {
                    if (GUILayout.Button("↑", GUILayout.Width(23)))
                    {
                        linesProp.MoveArrayElement(i, i - 1);
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.EndVertical();
                        return;
                    }
                }
                using (new EditorGUI.DisabledScope(i == linesProp.arraySize - 1))
                {
                    if (GUILayout.Button("↓", GUILayout.Width(23)))
                    {
                        linesProp.MoveArrayElement(i, i + 1);
                        EditorGUILayout.EndHorizontal();
                        EditorGUILayout.EndVertical();
                        return;
                    }
                }
                if (GUILayout.Button("✕", GUILayout.Width(22)))
                {
                    linesProp.DeleteArrayElementAtIndex(i);
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.EndVertical();
                    return;
                }
                EditorGUILayout.EndHorizontal();

                int template = EditorGUILayout.Popup("Шаблон", 0, DialogueTemplateOptions);
                if (template > 0) ApplyDialogueTemplate(line, template);

                var speaker = line.FindPropertyRelative("speakerActor");
                int current = actors.IndexOf(speaker.objectReferenceValue as Transform);
                int selected = EditorGUILayout.Popup("Кто говорит (Hierarchy)", current, actorOptions);
                if (selected >= 0 && selected != current) speaker.objectReferenceValue = actors[selected];

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PropertyField(line.FindPropertyRelative("speakerName"), new GUIContent("Имя"));
                EditorGUILayout.PropertyField(line.FindPropertyRelative("speakerColor"), GUIContent.none, GUILayout.Width(55));
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.PropertyField(line.FindPropertyRelative("text"), new GUIContent("Текст"));
                EditorGUILayout.PropertyField(line.FindPropertyRelative("textColor"), new GUIContent("Цвет текста"));

                EditorGUILayout.PropertyField(line.FindPropertyRelative("autoAdvanceDelay"), new GUIContent("Автопереход (0 = клик)"));
                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Добавить реплику")) AppendDialogueLine(linesProp);
            for (int template = 1; template < DialogueTemplateOptions.Length; template++)
            {
                if (GUILayout.Button("+ " + DialogueTemplateOptions[template]))
                    ApplyDialogueTemplate(AppendDialogueLine(linesProp), template);
            }
            EditorGUILayout.EndHorizontal();
        }

        private static SerializedProperty AppendDialogueLine(SerializedProperty lines)
        {
            int index = lines.arraySize;
            lines.InsertArrayElementAtIndex(index);
            var line = lines.GetArrayElementAtIndex(index);
            line.FindPropertyRelative("speakerName").stringValue = "Персонаж";
            line.FindPropertyRelative("speakerColor").colorValue = new Color(1f, 0.85f, 0.35f, 1f);
            line.FindPropertyRelative("textColor").colorValue = Color.clear;
            line.FindPropertyRelative("text").stringValue = "";
            line.FindPropertyRelative("speakerActor").objectReferenceValue = null;
            line.FindPropertyRelative("frameStyle").enumValueIndex = 0;
            line.FindPropertyRelative("typingSpeed").floatValue = 38f;
            line.FindPropertyRelative("autoAdvanceDelay").floatValue = 0f;
            line.FindPropertyRelative("eventTag").stringValue = "";
            line.FindPropertyRelative("portrait").objectReferenceValue = null;
            line.FindPropertyRelative("portraitOnRight").boolValue = true;
            line.FindPropertyRelative("portraitScale").vector2Value = Vector2.one;
            line.FindPropertyRelative("portraitOffset").vector2Value = Vector2.zero;
            return line;
        }

        private static void ApplyDialogueTemplate(SerializedProperty line, int template)
        {
            Color accent = DialogueTemplateColors[template - 1];
            line.FindPropertyRelative("speakerName").stringValue = DialogueTemplateOptions[template];
            line.FindPropertyRelative("speakerColor").colorValue = accent;
            line.FindPropertyRelative("textColor").colorValue = Color.Lerp(accent, Color.white, 0.4f);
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
            CutsceneStepType.ShowActor => "Появление персонажа",
            CutsceneStepType.HideActor => "Исчезновение персонажа",
            CutsceneStepType.KillActor => "Гибель персонажа",
            CutsceneStepType.RobertLightning => "Уничтожение врагов Робертом",
            CutsceneStepType.DramaturgLightning => "Драматург бьёт Вову",
            _ => type.ToString()
        };
    }
}
#endif
