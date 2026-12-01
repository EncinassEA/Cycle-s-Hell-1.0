using UnityEngine;
using UnityEngine.AI;

namespace CyclesHell.AI
{
    public enum AllyState
    {
        WaitingInCell,
        FollowingPlayer
    }

    /// <summary>
    /// Compañero rescatable con NavMeshAgent y animación procedural de caminata.
    /// - En WaitingInCell permanece encerrado mirando al detective al acercarse.
    /// - Al liberarse pasa a FollowingPlayer siguiendo al detective a ~2.5m sin empujarlo ni bloquear puertas.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class AllyFollower : MonoBehaviour
    {
        [Header("Identidad y Estado Inicial")]
        [SerializeField] private string allyName = "Osvaldo";
        [SerializeField] private bool startFollowingImmediately = false;
        [SerializeField] private Transform playerTransform;

        [Header("Seguimiento")]
        [SerializeField] private float followStopDistance = 2.45f;
        [SerializeField] private float resumeFollowDistance = 3.15f;
        [SerializeField] private float walkSpeed = 3.35f;
        [SerializeField] private float catchUpSpeed = 4.60f;
        [SerializeField] private float catchUpThreshold = 7.5f;
        [SerializeField] private float repathInterval = 0.22f;

        [Header("Animación Procedural")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;

        private NavMeshAgent agent;
        private AllyState currentState = AllyState.WaitingInCell;
        private float repathTimer;
        private float walkCycle;
        private Vector3 defaultVisualPos;
        private Quaternion defaultHeadRot;

        public string AllyName => allyName;
        public AllyState CurrentState => currentState;
        public bool IsFollowing => currentState == AllyState.FollowingPlayer;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            if (visualRoot != null) defaultVisualPos = visualRoot.localPosition;
            if (headPivot != null) defaultHeadRot = headPivot.localRotation;

            // Prioridad menor que jugador/enemigo para no estorbar en pasillos ni puertas
            if (agent != null)
            {
                agent.avoidancePriority = 72;
                agent.stoppingDistance = followStopDistance;
                agent.autoBraking = true;
            }
        }

        private void Start()
        {
            if (agent != null && !agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
            }

            if (startFollowingImmediately)
            {
                ReleaseAndFollow(playerTransform);
            }
            else
            {
                currentState = AllyState.WaitingInCell;
                if (agent != null && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                }
            }
        }

        public void ReleaseAndFollow(Transform target = null)
        {
            if (target != null) playerTransform = target;
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            currentState = AllyState.FollowingPlayer;
            if (agent != null)
            {
                if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
                if (agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                }
            }
            repathTimer = 0f;
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            if (currentState == AllyState.WaitingInCell)
            {
                LookGentlyAtPlayer(maxDist: 9f);
                UpdateProceduralAnimation(0f);
                return;
            }

            if (agent != null && agent.isOnNavMesh && playerTransform != null)
            {
                float dist = Vector3.Distance(transform.position, playerTransform.position);

                if (dist <= followStopDistance)
                {
                    agent.isStopped = true;
                    LookGentlyAtPlayer(maxDist: 10f);
                }
                else if (dist >= resumeFollowDistance || !agent.isStopped)
                {
                    agent.isStopped = false;
                    agent.speed = dist > catchUpThreshold ? catchUpSpeed : walkSpeed;

                    repathTimer -= Time.deltaTime;
                    if (repathTimer <= 0f)
                    {
                        repathTimer = repathInterval;
                        Vector3 offset = (transform.position - playerTransform.position);
                        offset.y = 0f;
                        Vector3 desired = playerTransform.position + (offset.sqrMagnitude > 0.05f ? offset.normalized * 1.9f : -playerTransform.forward * 2.0f);
                        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                        {
                            agent.SetDestination(hit.position);
                        }
                        else if (NavMesh.SamplePosition(playerTransform.position, out NavMeshHit hit2, 2.5f, NavMesh.AllAreas))
                        {
                            agent.SetDestination(hit2.position);
                        }
                    }
                }

                Vector3 vel = agent.velocity;
                vel.y = 0f;
                UpdateProceduralAnimation(vel.magnitude);
            }
            else
            {
                UpdateProceduralAnimation(0f);
            }
        }

        private void LookGentlyAtPlayer(float maxDist)
        {
            if (playerTransform == null) return;
            Vector3 toPlayer = playerTransform.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.05f && toPlayer.sqrMagnitude < maxDist * maxDist)
            {
                Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-5f * Time.deltaTime));
            }
        }

        private void UpdateProceduralAnimation(float horizontalSpeed)
        {
            float dt = Time.deltaTime;
            float t = Time.time;
            float moveNorm = Mathf.Clamp01(horizontalSpeed / 2.8f);
            float cycleRate = horizontalSpeed > 0.15f ? Mathf.Lerp(5.5f, 10.5f, moveNorm) : 1.6f;
            walkCycle += dt * cycleRate;

            if (visualRoot != null)
            {
                float bob = horizontalSpeed > 0.15f
                    ? Mathf.Abs(Mathf.Sin(walkCycle)) * 0.045f * moveNorm
                    : Mathf.Sin(t * 1.9f) * 0.012f;
                visualRoot.localPosition = defaultVisualPos + new Vector3(0f, bob, 0f);
            }

            float legSwing = Mathf.Sin(walkCycle) * 30f * moveNorm;
            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(legSwing, 0f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(-legSwing, 0f, 0f);

            float armSwing = Mathf.Sin(walkCycle) * 24f * moveNorm;
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(-armSwing, 0f, 5f);
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(armSwing, 0f, -5f);

            if (headPivot != null)
            {
                float breathPitch = Mathf.Sin(t * 1.8f) * 2.5f;
                float glanceYaw = currentState == AllyState.WaitingInCell ? Mathf.Sin(t * 0.85f) * 8f : 0f;
                headPivot.localRotation = defaultHeadRot * Quaternion.Euler(breathPitch, glanceYaw, 0f);
            }
        }
    }
}
