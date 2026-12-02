using UnityEngine;
using CyclesHell.AI;
using CyclesHell.Interaction;

namespace CyclesHell.FX
{
    /// <summary>
    /// Puerta vieja frágil / barricada de tablas destructible por enemigos en CHASE/ATTACK (o forzada por el jugador con [E]).
    /// No utiliza NavMeshObstacle carving para que los NavMeshAgents embistan directamente y rompan las tablas sin atorarse.
    /// </summary>
    [RequireComponent(typeof(DestructibleProp))]
    public class DestructibleBarricade : MonoBehaviour, IInteractable
    {
        [Header("Detección de Enemigos")]
        [SerializeField] private float enemyBreakRadius = 2.25f;
        [SerializeField] private bool allowAnyEnemyStateBreak = false;
        [SerializeField] private float checkInterval = 0.10f;

        [Header("Interacción del Jugador (Anti-Softlock)")]
        [SerializeField] private bool allowPlayerBreakInteract = true;
        [SerializeField] private string playerPrompt = "[E] Romper Barricada Frágil";

        private DestructibleProp destructible;
        private EnemyAI[] cachedEnemies;
        private float checkTimer;

        private void Awake()
        {
            destructible = GetComponent<DestructibleProp>();
        }

        private void Start()
        {
            cachedEnemies = FindObjectsByType<EnemyAI>();
        }

        private void Update()
        {
            if (destructible == null || destructible.IsBroken) return;

            checkTimer -= Time.deltaTime;
            if (checkTimer > 0f) return;
            checkTimer = checkInterval;

            if (cachedEnemies == null || cachedEnemies.Length == 0)
            {
                cachedEnemies = FindObjectsByType<EnemyAI>();
            }
            if (cachedEnemies == null) return;

            Vector3 myPos = transform.position;
            float rSqr = enemyBreakRadius * enemyBreakRadius;

            for (int i = 0; i < cachedEnemies.Length; i++)
            {
                EnemyAI enemy = cachedEnemies[i];
                if (enemy == null || !enemy.gameObject.activeInHierarchy || enemy.IsDormant) continue;

                bool canSmash = allowAnyEnemyStateBreak ||
                                enemy.CurrentState == EnemyState.Chase ||
                                enemy.CurrentState == EnemyState.Attack ||
                                enemy.CurrentState == EnemyState.Flee;

                if (!canSmash) continue;

                Vector3 diff = myPos - enemy.transform.position;
                diff.y = 0f;
                if (diff.sqrMagnitude <= rSqr)
                {
                    bool hasChainsaw = enemy.GetComponent<ChainsawClownAudioAndVisual>() != null;
                    Vector3 pushDir = diff.sqrMagnitude > 0.001f ? diff.normalized : enemy.transform.forward;
                    destructible.Break(enemy.transform.position + Vector3.up * 1.1f, pushDir, extraSparks: hasChainsaw);
                    return;
                }
            }
        }

        public string GetInteractionPrompt(PlayerInteraction interactor) => playerPrompt;

        public bool CanInteract(PlayerInteraction interactor) =>
            allowPlayerBreakInteract && interactor != null && destructible != null && !destructible.IsBroken;

        public void Interact(PlayerInteraction interactor)
        {
            if (!CanInteract(interactor)) return;
            Vector3 origin = interactor.transform.position + Vector3.up * 1.1f;
            Vector3 dir = (transform.position - interactor.transform.position);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = interactor.transform.forward;
            destructible.Break(origin, dir.normalized, extraSparks: false);
        }
    }
}
