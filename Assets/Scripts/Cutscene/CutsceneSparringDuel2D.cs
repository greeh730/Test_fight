// Assets/Scripts/Cutscene/CutsceneSparringDuel2D.cs
using UnityEngine;
using Combat;

namespace Combat.Cutscene
{
    /// <summary>
    /// Управляет спарринг-дуэлью между первой и второй частями кат-сцены:
    /// держит скелета бессмертным (canDie = false) и при падении его HP до порога
    /// останавливает бой и запускает финальную кат-сцену («Ладно, ты победил...»).
    /// </summary>
    [DisallowMultipleComponent]
    public class CutsceneSparringDuel2D : MonoBehaviour
    {
        [Header("--- Ссылки ---")]
        [SerializeField] private EnemyAIController2D skeletonEnemy;
        [SerializeField] private CutsceneTrigger2D outroCutscene;

        [Header("--- Настройки дуэли ---")]
        [Range(0.05f, 0.95f)]
        [SerializeField] private float surrenderHealthRatio = 0.45f;
        [SerializeField] private bool disableEnemyBeforeDuel = true;

        private bool _duelActive;
        private bool _duelCompleted;
        private Rigidbody2D _rb;
        private UnityEngine.AI.NavMeshAgent _agent;

        private void Awake()
        {
            if (skeletonEnemy == null) skeletonEnemy = GetComponent<EnemyAIController2D>();
            if (skeletonEnemy != null)
            {
                _rb = skeletonEnemy.GetComponent<Rigidbody2D>();
                _agent = skeletonEnemy.GetComponent<UnityEngine.AI.NavMeshAgent>();
            }
        }

        private void Start()
        {
            if (skeletonEnemy == null) return;
            skeletonEnemy.CanDie = false;
            if (disableEnemyBeforeDuel && !_duelActive && !_duelCompleted)
            {
                skeletonEnemy.enabled = false;
                if (_agent != null) _agent.enabled = false;
                if (_rb != null) _rb.linearVelocity = Vector2.zero;
            }
        }

        public void BeginDuel()
        {
            if (_duelCompleted || skeletonEnemy == null) return;
            skeletonEnemy.CanDie = false;
            if (_agent != null) _agent.enabled = true;
            skeletonEnemy.enabled = true;
            _duelActive = true;
        }

        private void Update()
        {
            if (!_duelActive || _duelCompleted || skeletonEnemy == null) return;

            float threshold = Mathf.Max(2f, skeletonEnemy.MaxHealth * surrenderHealthRatio);
            if (skeletonEnemy.CurrentHealth <= threshold)
            {
                FinishDuelAndTriggerOutro();
            }
        }

        private void FinishDuelAndTriggerOutro()
        {
            _duelActive = false;
            _duelCompleted = true;

            if (skeletonEnemy != null)
            {
                skeletonEnemy.StopAllCoroutines();
                skeletonEnemy.enabled = false;
                if (_agent != null) _agent.enabled = false;
                var sr = skeletonEnemy.GetComponentInChildren<SpriteRenderer>();
                if (sr != null) sr.color = Color.white;
            }
            if (_rb != null)
            {
                _rb.linearVelocity = new Vector2(0f, _rb.linearVelocity.y);
            }

            if (outroCutscene != null)
            {
                outroCutscene.PlayCutscene();
            }
        }
    }
}
