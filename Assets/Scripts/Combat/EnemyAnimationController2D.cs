using System;
using UnityEngine;

namespace Combat
{
    /// <summary>
    /// Контроллер спрайтовой анимации врага (Вова) для Abyss of Emotions.
    /// Синхронизирует все анимации врага с его действиями и поведением ИИ:
    /// - Idle (покой на земле)
    /// - Walk (преследование / перемещение с динамической скоростью под бег)
    /// - Jump (нахождение в воздухе / прыжки между платформами)
    /// - Mid_attack (прямой средний удар)
    /// - High_attack (удар вверх / Anti-Air)
    /// - Low_Attack (нижняя подсечка по ногам)
    /// - Hit (реакция на получение урона)
    /// - Stun (оглушение после парирования / истощения стамины)
    /// 
    /// Скорость фазы замаха (Windup) точно синхронизирована с реальной длительностью
    /// телеграфа (telegraphDuration), а активная фаза удара — с длительностью удара и восстановления.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public class EnemyAnimationController2D : MonoBehaviour
    {
        [Header("--- Animator Settings ---")]
        [SerializeField] private Animator animator;
        [SerializeField] private RuntimeAnimatorController animatorControllerAsset;

        [Header("--- Animation Playback Speeds ---")]
        [Tooltip("Общий множитель скорости всех анимаций врага (без верхнего ограничения)")]
        [Min(0.01f)]
        [SerializeField] private float globalAnimationSpeed = 1.0f;

        [Tooltip("Скорость анимации покоя (Idle)")]
        [Min(0.01f)]
        [SerializeField] private float idleAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости анимации ходьбы (Walk)")]
        [Min(0.01f)]
        [SerializeField] private float walkAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости анимации бега (Run)")]
        [Min(0.01f)]
        [SerializeField] private float runAnimationSpeed = 1.0f;

        [Tooltip("Скорость анимации прыжка (Jump)")]
        [Min(0.01f)]
        [SerializeField] private float jumpAnimationSpeed = 1.0f;

        [Tooltip("Скорость анимации получения урона (Hit)")]
        [Min(0.01f)]
        [SerializeField] private float hitAnimationSpeed = 1.35f;

        [Tooltip("Скорость анимации оглушения (Stun)")]
        [Min(0.01f)]
        [SerializeField] private float stunAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости средней атаки врага (Mid, без верхнего ограничения)")]
        [UnityEngine.Serialization.FormerlySerializedAs("attackAnimationSpeed")]
        [Min(0.01f)]
        [SerializeField] private float midAttackAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости верхней атаки врага (High, без верхнего ограничения)")]
        [Min(0.01f)]
        [SerializeField] private float highAttackAnimationSpeed = 1.0f;

        [Tooltip("Множитель скорости нижней атаки врага (Low, без верхнего ограничения)")]
        [Min(0.01f)]
        [SerializeField] private float lowAttackAnimationSpeed = 1.0f;

        [Header("--- References ---")]
        [SerializeField] private EnemyAIController2D enemyAI;
        [SerializeField] private Rigidbody2D rb;
        [SerializeField] private SpriteRenderer sr;

        [Header("--- Attack Timing Proportions (Normalized 0..1) ---")]
        [Tooltip("Нормализованное время начала активного удара/выстрела в клипе Mid_attack (для Вовы 48/61, для Лучника 21/38)")]
        [Range(0.05f, 0.95f)]
        [SerializeField] private float midStrikeStartNorm = 48f / 61f;

        [Tooltip("Нормализованное время конца активной фазы в клипе Mid_attack (для Вовы 52/61, для Лучника 26/38)")]
        [Range(0.1f, 0.98f)]
        [SerializeField] private float midStrikeEndNorm = 52f / 61f;

        // Эталонные временные метки для прочих клипов (fallback):
        private const float MidDefaultLength = 61f / 35f;

        // High_attack.anim: 39 кадров @ 30 fps = 1.3000s; удар на 16 кадре (0.5333s), активные кадры 16..18 (0.1000s), возврат 19..38 (0.6667s)
        private const float HighStrikeStartNorm = 16f / 39f;
        private const float HighStrikeEndNorm = 19f / 39f;
        private const float HighDefaultLength = 39f / 30f;

        // Low_Attack.anim: 37 кадров @ 30 fps = 1.2333s; удар на 15 кадре (0.5000s), активные кадры 15..18 (0.1333s), возврат 19..36 (0.6000s)
        private const float LowStrikeStartNorm = 15f / 37f;
        private const float LowStrikeEndNorm = 19f / 37f;
        private const float LowDefaultLength = 37f / 30f;

        // Внутреннее состояние
        private string _currentState = "";
        private bool _isAttacking = false;
        private bool _isHitReaction = false;
        private float _hitReactionTimer = 0f;

        private float _currentAttackStrikeTime = MidDefaultLength * (48f / 61f);
        private float _currentAttackClipLength = MidDefaultLength;
        private string _currentAttackClipName = "Mid_attack";
        private bool _useUniformAttackSpeed = true;
        private float _uniformAttackSpeed = 1.0f;

        public bool IsAttacking => _isAttacking;
        public string CurrentAnimationState => _currentState;

        private void OnValidate()
        {
            EnsureComponents();
        }

        private void Reset()
        {
            EnsureComponents();
        }

        public void EnsureComponents()
        {
            if (sr == null) sr = GetComponent<SpriteRenderer>();
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (enemyAI == null) enemyAI = GetComponent<EnemyAIController2D>();

            if (animator == null)
            {
                animator = GetComponent<Animator>();
                if (animator == null) animator = gameObject.AddComponent<Animator>();
            }

            if (animatorControllerAsset == null && animator != null && animator.runtimeAnimatorController != null)
            {
                animatorControllerAsset = animator.runtimeAnimatorController;
            }
            if (animatorControllerAsset == null)
            {
#if UNITY_EDITOR
                animatorControllerAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Prefabs/Enemies/Vova/Art/Animations/Enemy_AnimatorController.controller");
#endif
            }

            if (animator != null && animatorControllerAsset != null && (animator.runtimeAnimatorController == null || animator.runtimeAnimatorController != animatorControllerAsset))
            {
                animator.runtimeAnimatorController = animatorControllerAsset;
            }

            // Отключаем старый маркер лица Face, так как новый детальный спрайт персонажа уже содержит лицо
            var face = transform.Find("Face");
            if (face != null)
            {
                var faceSr = face.GetComponent<SpriteRenderer>();
                if (faceSr != null) faceSr.enabled = false;
                face.gameObject.SetActive(false);
            }

            // Сбрасываем цвет на чисто белый, чтобы детальные спрайты не красились в старый темно-красный цвет кубика
            if (sr != null)
            {
                sr.color = Color.white;
            }
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void Start()
        {
            if (enemyAI == null) enemyAI = GetComponent<EnemyAIController2D>();
            if (rb == null) rb = GetComponent<Rigidbody2D>();

            if (!_isAttacking && !_isHitReaction && string.IsNullOrEmpty(_currentState))
            {
                PlayState("Idle", idleAnimationSpeed * globalAnimationSpeed, force: true);
            }
        }

        private void Update()
        {
            if (animator == null || enemyAI == null || enemyAI.IsAIStopped) return;

            // 1. Таймер реакции на получение урона (Hit)
            if (_isHitReaction)
            {
                _hitReactionTimer -= Time.deltaTime;
                if (_hitReactionTimer <= 0f)
                {
                    _isHitReaction = false;
                }
                else
                {
                    if (animator != null) animator.speed = hitAnimationSpeed * globalAnimationSpeed;
                    return; // Не перебиваем анимацию получения урона обычной ходьбой
                }
            }

            // 2. Во время атаки анимация управляется напрямую методами StartAttackAnimation / TriggerActiveStrike
            if (_isAttacking)
            {
                return;
            }

            // 3. Состояния передвижения и реакции ИИ
            if (enemyAI.CurrentState == EnemyState.Dead)
            {
                // Повержен
                if (_currentState != "Hit")
                {
                    PlayState("Hit", 0f);
                }
                return;
            }

            if (enemyAI.CurrentState == EnemyState.Stunned)
            {
                PlayState("Stun", stunAnimationSpeed * globalAnimationSpeed);
                return;
            }

            // В воздухе (прыжок вверх или падение вниз)
            if (!enemyAI.IsGrounded)
            {
                bool isFalling = rb != null && rb.linearVelocity.y < -0.6f;
                if (isFalling && HasAnimatorState("Air_Evade"))
                {
                    PlayState("Air_Evade", jumpAnimationSpeed * globalAnimationSpeed);
                }
                else
                {
                    PlayState("Jump", jumpAnimationSpeed * globalAnimationSpeed);
                }
                return;
            }

            // На земле: движение (отступление, патруль, бег, ходьба) или покой (Aim_Hold / Idle)
            float speedX = rb != null ? Mathf.Abs(rb.linearVelocity.x) : 0f;
            if (speedX > 0.18f && (enemyAI.CurrentState == EnemyState.Chasing || enemyAI.CurrentState == EnemyState.Patrolling))
            {
                if (enemyAI.IsRetreating && HasAnimatorState("Crouch_Run"))
                {
                    float crouchSpeed = Mathf.Clamp(speedX / 3.4f, 0.85f, 1.45f) * runAnimationSpeed * globalAnimationSpeed;
                    PlayState("Crouch_Run", crouchSpeed);
                }
                else if (enemyAI.CurrentState == EnemyState.Patrolling && HasAnimatorState("Sheathe_Walk"))
                {
                    float patrolWalkSpeed = Mathf.Clamp(speedX / 2.2f, 0.75f, 1.45f) * walkAnimationSpeed * globalAnimationSpeed;
                    PlayState("Sheathe_Walk", patrolWalkSpeed);
                }
                else
                {
                    bool shouldRun = (enemyAI.CurrentState == EnemyState.Chasing && speedX > 2.4f && HasAnimatorState("Run"));
                    if (shouldRun)
                    {
                        float runSpeed = Mathf.Clamp(speedX / 3.8f, 0.85f, 1.45f) * runAnimationSpeed * globalAnimationSpeed;
                        PlayState("Run", runSpeed);
                    }
                    else
                    {
                        // Скорость воспроизведения анимации шагов пропорциональна скорости движения бота
                        float walkSpeed = Mathf.Clamp(speedX / 2.2f, 0.75f, 1.45f) * walkAnimationSpeed * globalAnimationSpeed;
                        PlayState("Walk", walkSpeed);
                    }
                }
            }
            else
            {
                if (enemyAI.CurrentState == EnemyState.Chasing && HasAnimatorState("Aim_Hold"))
                {
                    PlayState("Aim_Hold", idleAnimationSpeed * globalAnimationSpeed);
                }
                else
                {
                    PlayState("Idle", idleAnimationSpeed * globalAnimationSpeed);
                }
            }
        }

        private bool HasAnimatorState(string stateName)
        {
            if (animator == null) return false;
            return animator.HasState(0, Animator.StringToHash(stateName));
        }

        private float GetClipLength(string clipName, float fallbackLength)
        {
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                var clips = animator.runtimeAnimatorController.animationClips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null && clips[i].name == clipName && clips[i].length > 0.01f)
                    {
                        return clips[i].length;
                    }
                }
            }
            return fallbackLength;
        }

        private void GetAttackClipSpecs(CombatZone zone, out string clipName, out float clipLength, out float strikeStartNorm, out float strikeEndNorm)
        {
            switch (zone)
            {
                case CombatZone.High:
                    clipName = "High_attack";
                    clipLength = GetClipLength(clipName, HighDefaultLength);
                    strikeStartNorm = HighStrikeStartNorm;
                    strikeEndNorm = HighStrikeEndNorm;
                    break;

                case CombatZone.Low:
                    clipName = "Low_Attack";
                    clipLength = GetClipLength(clipName, LowDefaultLength);
                    strikeStartNorm = LowStrikeStartNorm;
                    strikeEndNorm = LowStrikeEndNorm;
                    break;

                case CombatZone.Mid:
                default:
                    clipName = "Mid_attack";
                    clipLength = GetClipLength(clipName, MidDefaultLength);
                    strikeStartNorm = Mathf.Clamp(midStrikeStartNorm, 0.05f, 0.95f);
                    strikeEndNorm = Mathf.Clamp(midStrikeEndNorm, strikeStartNorm + 0.02f, 0.98f);
                    break;
            }
        }

        public float GetAttackSpeedMultiplier(CombatZone zone)
        {
            switch (zone)
            {
                case CombatZone.High: return highAttackAnimationSpeed;
                case CombatZone.Low:  return lowAttackAnimationSpeed;
                case CombatZone.Mid:
                default:              return midAttackAnimationSpeed;
            }
        }

        /// <summary>
        /// Вычисляет реальные длительности фаз атаки (Замах / Активный удар / Восстановление)
        /// напрямую по ключевым кадрам анимационного клипа при заданной скорости воспроизведения.
        /// </summary>
        public void GetAttackPhaseDurations(CombatZone zone, float animSpeedMultiplier, out float windupDuration, out float activeDuration, out float recoveryDuration)
        {
            EnsureComponents();
            GetAttackClipSpecs(zone, out _, out float clipLength, out float strikeStartNorm, out float strikeEndNorm);

            float safeSpeed = Mathf.Max(0.01f, animSpeedMultiplier * GetAttackSpeedMultiplier(zone) * globalAnimationSpeed);
            float totalDur = clipLength / safeSpeed;

            windupDuration = Mathf.Max(0.01f, totalDur * strikeStartNorm);
            activeDuration = Mathf.Max(0.01f, totalDur * (strikeEndNorm - strikeStartNorm));
            recoveryDuration = Mathf.Max(0.01f, totalDur * (1f - strikeEndNorm));
        }

        /// <summary>
        /// Запускает анимацию замаха атаки с синхронизацией скорости под длительность телеграфа.
        /// Если uniformSpeed == true, вся анимация проигрывается с равномерной скоростью до самого конца.
        /// </summary>
        public void StartAttackAnimation(CombatZone zone, float telegraphDuration, float activeStrikeDuration, float recoveryDuration, bool uniformSpeed = false)
        {
            EnsureComponents();
            _isHitReaction = false;
            _isAttacking = true;
            _useUniformAttackSpeed = uniformSpeed;

            GetAttackClipSpecs(zone, out _currentAttackClipName, out _currentAttackClipLength, out float strikeStartNorm, out _);
            _currentAttackStrikeTime = _currentAttackClipLength * strikeStartNorm;

            if (animator == null) return;

            if (uniformSpeed)
            {
                float totalRealDuration = Mathf.Max(0.15f, telegraphDuration + activeStrikeDuration + recoveryDuration);
                _uniformAttackSpeed = _currentAttackClipLength / totalRealDuration;
                animator.speed = _uniformAttackSpeed;
            }
            else
            {
                // Вычисляем скорость воспроизведения замаха:
                // Анимация должна дойти от кадра 0 до кадра удара ровно за telegraphDuration!
                float safeTelegraph = Mathf.Max(0.08f, telegraphDuration);
                float windupSpeed = _currentAttackStrikeTime / safeTelegraph;
                animator.speed = windupSpeed;
            }

            animator.Play(_currentAttackClipName, 0, 0f);
            _currentState = _currentAttackClipName;
        }

        /// <summary>
        /// Переключает анимацию в активную фазу удара и последующего восстановления.
        /// </summary>
        public void TriggerActiveStrike(CombatZone zone, float activeStrikeDuration, float recoveryDuration)
        {
            EnsureComponents();
            if (!_isAttacking || animator == null) return;

            if (_useUniformAttackSpeed)
            {
                animator.speed = _uniformAttackSpeed;
                return;
            }

            float remainingClipTime = Mathf.Max(0.05f, _currentAttackClipLength - _currentAttackStrikeTime);
            float realRemainingDuration = Mathf.Max(0.08f, activeStrikeDuration + recoveryDuration);

            // Скорость воспроизведения второй половины клипа (удар + возврат оружия):
            float strikeSpeed = remainingClipTime / realRemainingDuration;

            animator.speed = strikeSpeed;
        }

        /// <summary>
        /// Завершает атаку после окончания восстановления.
        /// </summary>
        public void EndAttack()
        {
            _isAttacking = false;
        }

        /// <summary>
        /// Прерывает атаку (например, при парировании, сбивании с ног или получении урона).
        /// </summary>
        public void CancelAttack()
        {
            _isAttacking = false;
        }

        /// <summary>
        /// Воспроизводит анимацию получения урона.
        /// </summary>
        public void PlayHit(float duration = 0.25f)
        {
            EnsureComponents();
            _isAttacking = false;
            _isHitReaction = true;
            _hitReactionTimer = duration;

            if (animator == null) return;
            animator.speed = hitAnimationSpeed * globalAnimationSpeed;
            animator.Play("Hit", 0, 0f);
            _currentState = "Hit";
        }

        /// <summary>
        /// Воспроизводит анимацию оглушения.
        /// </summary>
        public void PlayStun()
        {
            EnsureComponents();
            _isAttacking = false;
            _isHitReaction = false;

            PlayState("Stun", stunAnimationSpeed * globalAnimationSpeed, force: true);
        }

        /// <summary>
        /// Воспроизводит анимацию гибели / поражения.
        /// </summary>
        public void PlayDeath()
        {
            EnsureComponents();
            _isAttacking = false;
            _isHitReaction = false;

            if (animator == null) return;
            animator.speed = 0.9f * globalAnimationSpeed;
            animator.Play("Hit", 0, 0.4f);
            _currentState = "Dead";
        }

        /// <summary>
        /// Возвращает врага в состояние покоя Idle.
        /// </summary>
        public void PlayIdle()
        {
            EnsureComponents();
            _isAttacking = false;
            _isHitReaction = false;
            PlayState("Idle", idleAnimationSpeed * globalAnimationSpeed, force: true);
        }

        private void PlayState(string newState, float speed = 1.0f, bool force = false)
        {
            EnsureComponents();
            if (animator == null) return;

            if (_currentState == newState && !force)
            {
                animator.speed = speed;
                return;
            }

            _currentState = newState;
            animator.speed = speed;
            animator.Play(newState, 0, 0f);
        }
    }
}
