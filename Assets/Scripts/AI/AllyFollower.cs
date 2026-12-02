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
    /// Compañero aliado con NavMeshAgent calibrado, anti-bloqueo garantizado y animación procedural humana:
    /// - Ignora colisión física directa con el CharacterController del jugador para JAMÁS empujarlo ni bloquear puertas/escaleras.
    /// - Sigue al jugador a ~2.6m - 3.5m y se aparta suavemente si el jugador se acerca demasiado (< 1.65m).
    /// - Si se queda atorado o a >18m fuera de la vista, se reposiciona de forma segura sobre el NavMesh detrás del jugador.
    /// - Animación procedural fluida: caminata alternada de brazos/piernas/antebrazos, balanceo de torso, respiración en reposo,
    ///   brazo estable de linterna (opcional en Romario) y giro suave de cabeza hacia el jugador al hablar o hacia peligros cercanos.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class AllyFollower : MonoBehaviour
    {
        [Header("Identidad y Estado Inicial")]
        [SerializeField] private string allyName = "Romario";
        [SerializeField] private bool startFollowingImmediately = false;
        [SerializeField] private Transform playerTransform;

        [Header("Seguimiento Calibrado y Anti-Bloqueo")]
        [SerializeField] private float followStopDistance = 2.65f;
        [SerializeField] private float resumeFollowDistance = 3.45f;
        [SerializeField] private float personalSpaceRadius = 1.65f;
        [SerializeField] private float walkSpeed = 3.45f;
        [SerializeField] private float catchUpSpeed = 4.95f;
        [SerializeField] private float catchUpThreshold = 7.5f;
        [SerializeField] private float repathInterval = 0.22f;
        [SerializeField] private float safeWarpDistance = 18.0f;

        [Header("Animación Procedural Humana")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform torsoPivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftForearmPivot;
        [SerializeField] private Transform rightForearmPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private bool rightArmHoldsFlashlight = false;

        private NavMeshAgent agent;
        private AllyState currentState = AllyState.WaitingInCell;
        private float repathTimer;
        private float walkCycle;
        private float stuckTimer;
        private float speechLookTimer;
        private Transform threatLookTarget;
        private float threatCheckTimer;
        private Vector3 lastSamplePos;
        private Vector3 defaultVisualPos;
        private Quaternion defaultTorsoRot = Quaternion.identity;
        private Quaternion defaultHeadRot = Quaternion.identity;
        private bool playerCollisionIgnored;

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
            if (torsoPivot != null) defaultTorsoRot = torsoPivot.localRotation;
            if (headPivot != null) defaultHeadRot = headPivot.localRotation;

            if (agent != null)
            {
                agent.radius = 0.28f;
                agent.height = 1.72f;
                agent.avoidancePriority = 85;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
                agent.stoppingDistance = Mathf.Max(0.4f, followStopDistance - 0.6f);
                agent.autoBraking = true;
            }

            IgnorePlayerCollisions();
        }

        private void Start()
        {
            IgnorePlayerCollisions();
            lastSamplePos = transform.position;

            if (agent != null && !agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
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

        private void IgnorePlayerCollisions()
        {
            if (playerCollisionIgnored) return;
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
            if (playerTransform == null) return;

            Collider[] playerCols = playerTransform.GetComponentsInChildren<Collider>(true);
            Collider[] myCols = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < myCols.Length; i++)
            {
                if (myCols[i] == null) continue;
                for (int j = 0; j < playerCols.Length; j++)
                {
                    if (playerCols[j] != null)
                    {
                        Physics.IgnoreCollision(myCols[i], playerCols[j], true);
                    }
                }
            }
            playerCollisionIgnored = true;
        }

        public void LookAtPlayerForSpeech(float duration = 4.5f)
        {
            speechLookTimer = Mathf.Max(speechLookTimer, duration);
        }

        public void ReleaseAndFollow(Transform target = null)
        {
            if (target != null) playerTransform = target;
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            IgnorePlayerCollisions();
            currentState = AllyState.FollowingPlayer;

            if (agent != null)
            {
                if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 4.0f, NavMesh.AllAreas))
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
                if (p != null)
                {
                    playerTransform = p.transform;
                    IgnorePlayerCollisions();
                }
            }

            if (speechLookTimer > 0f) speechLookTimer = Mathf.Max(0f, speechLookTimer - Time.deltaTime);
            UpdateThreatSense();

            if (currentState == AllyState.WaitingInCell)
            {
                LookGentlyAtPlayer(maxDist: 10f);
                UpdateProceduralAnimation(0f);
                return;
            }

            if (agent != null && playerTransform != null)
            {
                if (!agent.isOnNavMesh)
                {
                    TrySafeCatchUpWarp(forceIfOffMesh: true);
                    UpdateProceduralAnimation(0f);
                    return;
                }

                float dist = Vector3.Distance(transform.position, playerTransform.position);

                // 1. Reposicionamiento seguro en NavMesh si quedó >18m atrás o atorado fuera de vista
                if (dist > safeWarpDistance)
                {
                    if (TrySafeCatchUpWarp(forceIfOffMesh: false))
                    {
                        UpdateProceduralAnimation(0f);
                        return;
                    }
                }

                // 2. Apartarse suavemente si el jugador se acerca demasiado (jamás bloquear puertas ni escaleras)
                if (dist < personalSpaceRadius)
                {
                    repathTimer -= Time.deltaTime;
                    if (repathTimer <= 0f)
                    {
                        repathTimer = 0.25f;
                        Vector3 away = transform.position - playerTransform.position;
                        away.y = 0f;
                        if (away.sqrMagnitude < 0.01f) away = playerTransform.right;
                        Vector3 sideStep = playerTransform.position + (away.normalized * 2.15f) + (playerTransform.right * 0.65f);
                        if (NavMesh.SamplePosition(sideStep, out NavMeshHit stepHit, 2.2f, NavMesh.AllAreas))
                        {
                            agent.isStopped = false;
                            agent.speed = walkSpeed * 0.85f;
                            agent.SetDestination(stepHit.position);
                        }
                    }
                }
                else if (dist <= followStopDistance)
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
                        Vector3 behindOffset = (-playerTransform.forward * 2.5f) + (playerTransform.right * 0.85f);
                        Vector3 desired = playerTransform.position + behindOffset;
                        if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 2.8f, NavMesh.AllAreas))
                        {
                            agent.SetDestination(hit.position);
                        }
                        else if (NavMesh.SamplePosition(playerTransform.position, out NavMeshHit hit2, 3.0f, NavMesh.AllAreas))
                        {
                            agent.SetDestination(hit2.position);
                        }
                    }

                    // Detección de atoro en esquina
                    float moved = Vector3.Distance(transform.position, lastSamplePos);
                    if (moved < 0.04f && dist > resumeFollowDistance + 2.5f)
                    {
                        stuckTimer += Time.deltaTime;
                        if (stuckTimer > 4.5f)
                        {
                            TrySafeCatchUpWarp(forceIfOffMesh: false);
                            stuckTimer = 0f;
                        }
                    }
                    else
                    {
                        stuckTimer = 0f;
                    }
                    lastSamplePos = transform.position;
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

        private bool TrySafeCatchUpWarp(bool forceIfOffMesh)
        {
            if (playerTransform == null || agent == null) return false;

            // Solo teletransportar si está fuera de la vista directa del jugador (o fuera del NavMesh)
            if (!forceIfOffMesh && Camera.main != null)
            {
                Vector3 toMe = (transform.position + Vector3.up * 1.2f) - Camera.main.transform.position;
                float dot = Vector3.Dot(Camera.main.transform.forward, toMe.normalized);
                if (dot > 0.55f && toMe.magnitude < 24f)
                {
                    return false;
                }
            }

            Vector3[] candidates =
            {
                playerTransform.position - playerTransform.forward * 3.1f + playerTransform.right * 0.8f,
                playerTransform.position - playerTransform.forward * 3.1f - playerTransform.right * 0.8f,
                playerTransform.position - playerTransform.forward * 2.2f,
                playerTransform.position + playerTransform.right * 2.5f
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (NavMesh.SamplePosition(candidates[i], out NavMeshHit hit, 3.2f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                    agent.ResetPath();
                    return true;
                }
            }
            return false;
        }

        private void UpdateThreatSense()
        {
            threatCheckTimer -= Time.deltaTime;
            if (threatCheckTimer > 0f) return;
            threatCheckTimer = 0.65f;

            threatLookTarget = null;
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsInactive.Exclude);
            float bestDist = 14f;
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] == null || enemies[i].IsDormant) continue;
                float d = Vector3.Distance(transform.position, enemies[i].transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    threatLookTarget = enemies[i].transform;
                }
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
            float moveNorm = Mathf.Clamp01(horizontalSpeed / 3.0f);
            float cycleRate = horizontalSpeed > 0.12f ? Mathf.Lerp(5.8f, 11.2f, moveNorm) : 1.7f;
            walkCycle += dt * cycleRate;

            if (visualRoot != null)
            {
                float bob = horizontalSpeed > 0.12f
                    ? Mathf.Abs(Mathf.Sin(walkCycle)) * 0.052f * moveNorm
                    : Mathf.Sin(t * 2.0f) * 0.014f;
                float swayX = horizontalSpeed > 0.12f
                    ? Mathf.Cos(walkCycle) * 0.022f * moveNorm
                    : Mathf.Sin(t * 0.9f) * 0.008f;
                visualRoot.localPosition = defaultVisualPos + new Vector3(swayX, bob, 0f);
            }

            if (torsoPivot != null)
            {
                float torsoTwist = Mathf.Sin(walkCycle) * 6.5f * moveNorm;
                float forwardLean = 4.5f * moveNorm + Mathf.Sin(t * 2.0f) * 1.1f;
                float torsoRoll = Mathf.Cos(walkCycle) * 2.5f * moveNorm;
                torsoPivot.localRotation = defaultTorsoRot * Quaternion.Euler(forwardLean, torsoTwist, torsoRoll);
            }

            float legSwing = Mathf.Sin(walkCycle) * 32f * moveNorm;
            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(legSwing, 0f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(-legSwing, 0f, 0f);

            float armSwing = Mathf.Sin(walkCycle) * 26f * moveNorm;
            if (leftArmPivot != null)
            {
                leftArmPivot.localRotation = Quaternion.Euler(-armSwing, 0f, 6f);
                if (leftForearmPivot != null)
                {
                    float bend = -12f - Mathf.Max(0f, -armSwing) * 0.55f;
                    leftForearmPivot.localRotation = Quaternion.Euler(bend, 0f, 0f);
                }
            }

            if (rightArmPivot != null)
            {
                if (rightArmHoldsFlashlight)
                {
                    // Brazo derecho sostiene la linterna firme hacia adelante con ligero vaivén humano
                    float lampPitch = -36f + Mathf.Sin(walkCycle) * 4.5f * moveNorm + Mathf.Sin(t * 1.6f) * 1.5f;
                    float lampYaw = -4f + Mathf.Cos(walkCycle) * 2.5f * moveNorm;
                    rightArmPivot.localRotation = Quaternion.Euler(lampPitch, lampYaw, -4f);
                    if (rightForearmPivot != null) rightForearmPivot.localRotation = Quaternion.Euler(-22f, 0f, 0f);
                }
                else
                {
                    rightArmPivot.localRotation = Quaternion.Euler(armSwing, 0f, -6f);
                    if (rightForearmPivot != null)
                    {
                        float bend = -12f - Mathf.Max(0f, armSwing) * 0.55f;
                        rightForearmPivot.localRotation = Quaternion.Euler(bend, 0f, 0f);
                    }
                }
            }

            if (headPivot != null)
            {
                Quaternion targetHead = defaultHeadRot;
                Transform lookTarget = speechLookTimer > 0f ? playerTransform : (threatLookTarget != null ? threatLookTarget : null);

                if (lookTarget != null)
                {
                    Vector3 localDir = transform.InverseTransformDirection((lookTarget.position + Vector3.up * 1.45f) - headPivot.position);
                    float yaw = Mathf.Clamp(Mathf.Atan2(localDir.x, Mathf.Max(0.25f, localDir.z)) * Mathf.Rad2Deg, -48f, 48f);
                    float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localDir.normalized.y, -0.7f, 0.7f)) * Mathf.Rad2Deg, -22f, 22f);
                    targetHead = defaultHeadRot * Quaternion.Euler(pitch, yaw, 0f);
                }
                else
                {
                    float breathPitch = Mathf.Sin(t * 1.9f) * 2.4f;
                    float lookScanYaw = Mathf.Sin(t * 0.72f) * (currentState == AllyState.WaitingInCell ? 12f : 9f);
                    targetHead = defaultHeadRot * Quaternion.Euler(breathPitch, lookScanYaw, 0f);
                }

                headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, targetHead, 1f - Mathf.Exp(-7f * dt));
            }
        }
    }
}
