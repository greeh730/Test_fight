// Assets/Scripts/Cutscene/CutsceneStep.cs
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Combat.Dialogue;

namespace Combat.Cutscene
{
    public enum CutsceneStepType
    {
        Wait = 0,
        CameraMove = 1,
        CameraReturnToPlayer = 2,
        CameraShake = 3,
        Dialogue = 4,
        MoveActor = 5,
        FaceDirection = 6,
        PlayAnimation = 7,
        SetObjectActive = 8,
        UnityEventAction = 9,
        CameraRotate = 10,
        SpawnPrefab = 11,
        JoJoOverlay = 12,
        ShowActor = 13,
        HideActor = 14,
        KillActor = 15,
        RobertLightning = 16,
        DramaturgLightning = 17,
        BarrelDrop = 18,
        SoulLink = 19,
        LevitateBarrelAttack = 20
    }

    /// <summary>
    /// Один шаг кат-сцены: движение камеры, диалог, движение персонажа, поворот, анимация, пауза или событие.
    /// </summary>
    [Serializable]
    public class CutsceneStep
    {
        public CutsceneStepType stepType = CutsceneStepType.Wait;
        public string stepLabel = "";
        public bool waitForCompletion = true;

        // Wait / Camera / Shake duration
        public float duration = 1.0f;

        // CameraMove / CameraReturnToPlayer
        public Transform cameraTargetPoint;
        public Vector2 cameraFallbackPos;
        public bool changeOrthoSize = true;
        public float targetOrthoSize = 5.5f;
        [Min(0f)] public float minimumCameraWidth;
        public AnimationCurve easeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        // CameraShake
        public float shakeIntensity = 0.25f;

        // Dialogue
        public List<DialogueLine> dialogueLines = new List<DialogueLine>();

        // Actor targeting (MoveActor / FaceDirection / PlayAnimation)
        public bool usePlayerAsActor = false;
        public Transform actor;
        public Transform lightningCaster;
        public List<EnemyAIController2D> lightningTargets = new List<EnemyAIController2D>();
        public EnemyAIController2D dramaturgLightningTarget;
        public bool placeActorOnShow;
        public Transform appearancePoint;

        // MoveActor
        public Transform moveTargetPoint;
        public Vector2 moveFallbackPos;
        public float moveSpeed = 4.5f;
        public bool autoFlipX = true;
        public string animatorMoveParam = "Speed";
        public float animatorMoveValue = 1f;

        // FaceDirection
        public bool faceRight = true;
        public Transform lookAtTarget;

        // PlayAnimation
        public string animatorTrigger = "";
        public string animatorStateName = "";

        // SetObjectActive
        public GameObject targetObject;
        public bool setActive = true;

        // UnityEventAction
        public UnityEvent onExecute;

        public Rigidbody2D fallingBarrel;
        public UnityEngine.Tilemaps.Tilemap breakableFloor;
        public Vector3Int[] breakableFloorCells;
        public float barrelPushSpeed = 2.6f;
        public EnemyAIController2D linkedEnemy;
        public EnemyAIController2D secondLinkedEnemy;

        // CameraRotate (переворот камеры/комнаты и игрока)
        public float targetRotationZ = 180f;
        public float zoomPulseAmount = 1.1f;
        public bool flipPlayerWithCamera = true;

        // SpawnPrefab (взрывы, эффекты)
        public GameObject prefabToSpawn;
        public Transform spawnPoint;
        public Vector2 spawnFallbackPos;
        public float spawnDestroyAfter = 3f;
        public Vector2 spawnFlightOffset;
        [Min(0f)] public float spawnFlightDuration;
        [Min(0f)] public float spawnFlightArcHeight;

        // JoJoOverlay (парящие символы)
        public bool showJoJoOverlay = true;
        public string joJoText = "ゴ  ゴ  ゴ  ゴ";
    }
}
