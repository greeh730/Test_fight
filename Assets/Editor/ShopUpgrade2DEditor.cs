using System.Collections.Generic;
using Combat.Props;
using Combat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(ShopUpgrade2D))]
public sealed class ShopUpgrade2DEditor : Editor
{
    private static readonly HashSet<ShopUpgrade2D> KnownInstances = new();
    private static bool hasPlacementBaseline;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var kind = serializedObject.FindProperty("kind");
        var bonuses = serializedObject.FindProperty("bonuses");
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(kind, new GUIContent("Тип улучшения"));

        EditorGUILayout.PropertyField(serializedObject.FindProperty("price"), new GUIContent("Цена в частицах Архе"));
        var upgrade = (ShopUpgrade2D)target;
        using (new EditorGUI.DisabledScope(!CanPriceSceneObject(upgrade)))
        {
            if (GUILayout.Button(new GUIContent("Автоцена", "Сумма Архе со всех врагов сцены, делённая на три с округлением вниз.")))
            {
                serializedObject.ApplyModifiedProperties();
                SetAutoPrice(upgrade, CalculateScenePrice(upgrade.gameObject.scene));
                serializedObject.Update();
            }
        }
        EditorGUILayout.PropertyField(serializedObject.FindProperty("interactionRadius"), new GUIContent("Радиус взаимодействия"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("panelOffset"), new GUIContent("Смещение карточки"));
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Баффы за покупку", EditorStyles.boldLabel);

        var labels = (ShopUpgrade2D.UpgradeKind)kind.enumValueIndex switch
        {
            ShopUpgrade2D.UpgradeKind.Damage => new[] { "Урон обычных атак (%)", "Урон разреза из стойки (%)", "Накопление оглушения (%)" },
            ShopUpgrade2D.UpgradeKind.Speed => new[] { "Скорость передвижения (%)", "Скорость атак (%)", "Высота прыжка (%)" },
            _ => new[] { "Запас здоровья (HP)", "Усиление лечения (%)", "Сопротивление урону (п. п.)" }
        };
        DrawBonus(bonuses.FindPropertyRelative("first"), labels[0]);
        DrawBonus(bonuses.FindPropertyRelative("second"), labels[1]);
        DrawBonus(bonuses.FindPropertyRelative("third"), labels[2]);
        serializedObject.ApplyModifiedProperties();
    }

    private static void DrawBonus(SerializedProperty property, string label)
    {
        EditorGUILayout.PropertyField(property, new GUIContent(label, "Введите 0, чтобы отключить этот бафф."));
        if (property.floatValue < 0f) property.floatValue = 0f;
    }

    private static bool CanPriceSceneObject(ShopUpgrade2D upgrade) =>
        upgrade && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorUtility.IsPersistent(upgrade) &&
        upgrade.gameObject.scene.IsValid() && upgrade.gameObject.scene.isLoaded &&
        !EditorSceneManager.IsPreviewScene(upgrade.gameObject.scene);

    private static int CalculateScenePrice(Scene scene)
    {
        long total = 0;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var enemy in root.GetComponentsInChildren<EnemyAIController2D>(true))
                total += enemy.GetArcheDropValue();
        return (int)System.Math.Min(int.MaxValue, System.Math.Max(0, total / 3));
    }

    private static void SetAutoPrice(ShopUpgrade2D upgrade, int price)
    {
        var settings = new SerializedObject(upgrade);
        settings.FindProperty("price").intValue = price;
        settings.ApplyModifiedProperties();
    }

    [InitializeOnLoadMethod]
    private static void WatchPrefabPlacement()
    {
        EditorApplication.delayCall += RememberLoadedInstances;
        EditorApplication.hierarchyChanged += PriceNewInstances;
        EditorSceneManager.sceneOpened += RememberOpenedScene;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) RememberLoadedInstances();
        };
    }

    private static void RememberLoadedInstances()
    {
        KnownInstances.Clear();
        foreach (var upgrade in FindSceneUpgrades())
            KnownInstances.Add(upgrade);
        hasPlacementBaseline = true;
    }

    private static void RememberOpenedScene(Scene scene, OpenSceneMode mode)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var upgrade in root.GetComponentsInChildren<ShopUpgrade2D>(true))
                KnownInstances.Add(upgrade);
    }

    private static ShopUpgrade2D[] FindSceneUpgrades() =>
        FindObjectsByType<ShopUpgrade2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    private static void PriceNewInstances()
    {
        if (!hasPlacementBaseline || EditorApplication.isPlayingOrWillChangePlaymode) return;
        KnownInstances.RemoveWhere(upgrade => !upgrade);
        var prices = new Dictionary<Scene, int>();
        foreach (var upgrade in FindSceneUpgrades())
        {
            if (!KnownInstances.Add(upgrade) || !CanPriceSceneObject(upgrade) ||
                !PrefabUtility.IsPartOfPrefabInstance(upgrade)) continue;
            var priceProperty = new SerializedObject(upgrade).FindProperty("price");
            if (priceProperty.prefabOverride) continue;
            var scene = upgrade.gameObject.scene;
            if (!prices.TryGetValue(scene, out int price))
            {
                price = CalculateScenePrice(scene);
                prices.Add(scene, price);
            }
            SetAutoPrice(upgrade, price);
        }
    }
}
