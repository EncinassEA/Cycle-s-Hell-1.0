using UnityEngine;
using UnityEngine.AI;
using CyclesHell.Player;
using CyclesHell.Camcorder;
using CyclesHell.Survival;
using CyclesHell.Audio;
using CyclesHell.UI;
using CyclesHell.Interaction;
using CyclesHell.FX;

namespace CyclesHell.AI
{
    public enum EnemyState
    {
        Patrol,
        Investigate,
        Chase,
        Attack,
        Flee
    }

    /// <summary>
    /// IA de "Sujeto_04" sobre NavMesh (Unity 6) con máquina de estados:
    /// PATROL -> INVESTIGATE -> CHASE -> ATTACK y FLEE (al recibir Flash Morado UV).
    /// Conectada a EnemyProceduralAnimator (Animator real + respaldo procedural), CameraShake y HorrorAudioManager.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyAI : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private FirstPersonController playerController;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private CamcorderController playerCamcorder;
        [SerializeField] private EnemyProceduralAnimator enemyAnimator;
        [SerializeField] private Transform[] patrolWaypoints;

        [Header("Percepción (Visión y Sonido)")]
        [SerializeField] private float eyeHeight = 1.85f;
        [SerializeField] private float baseSightRange = 11.5f;
        [SerializeField] private float nightVisionSightBonus = 5.5f;
        [SerializeField] private float sprintSightBonus = 3.5f;
        [SerializeField] private float visionHalfAngle = 54f;
        [SerializeField] private float hearingSprintRange = 11.0f;
        [SerializeField] private float hearingWalkRange = 3.2f;
        [SerializeField] private float awarenessToChaseTime = 0.45f;
        [SerializeField] private float loseSightDuration = 5.0f;
        [SerializeField] private LayerMask visionObstacleMask = ~0;

        [Header("Velocidades")]
        [SerializeField] private float patrolSpeed = 1.65f;
        [SerializeField] private float investigateSpeed = 2.45f;
        [SerializeField] private float chaseSpeed = 4.35f;
        [SerializeField] private float fleeSpeed = 5.45f;

        [Header("Patrulla, Investigación y Huida (Flash Morado)")]
        [SerializeField] private float waypointArrivalDistance = 0.70f;
        [SerializeField] private float waypointPauseTime = 1.0f;
        [SerializeField] private float investigateWaitTime = 3.0f;
        [SerializeField] private float fleeRecoilDuration = 0.60f;
        [SerializeField] private float fleeDuration = 8.0f;

        [Header("Combate")]
        [SerializeField] private float attackRange = 1.85f;
        [SerializeField] private float attackCooldown = 1.5f;
        [SerializeField] private float attackDamage = 35f;
        [SerializeField] private float attackShakeIntensity = 0.22f;
        [SerializeField] private float attackShakeDuration = 0.34f;

        [Header("Activación")]
        [SerializeField] private bool startDormant = false;

        [Header("VFX Reacción Flash UV")]
        [SerializeField] private ParticleSystem uvHitSmokeVfx;
        [SerializeField] private ParticleSystem uvHitSparksVfx;

        private NavMeshAgent agent;
        private EnemyState currentState = EnemyState.Patrol;
        private bool isDormant;

        private int currentWaypointIndex;
        private float waypointWaitTimer;
        private float investigateTimer;
        private float awarenessTimer;
        private float timeSinceLastSeen;
        private float attackCooldownTimer;
        private float fleeRecoilTimer;
        private float fleeTimer;

        private Vector3 lastKnownPlayerPos;
        private Vector3 fleeDestination;
        private DoorInteractable[] sceneDoors;
        private float doorCheckTimer;

        public EnemyState CurrentState => currentState;
        public bool IsChasing => !isDormant && (currentState == EnemyState.Chase || currentState == EnemyState.Attack);
        public bool IsFleeing => !isDormant && currentState == EnemyState.Flee;
        public bool IsDormant => isDormant;
        public float DistanceToPlayer => playerTransform != null
            ? Vector3.Distance(transform.position, playerTransform.position)
            : float.MaxValue;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (enemyAnimator == null) enemyAnimator = GetComponent<EnemyProceduralAnimator>();

            if (playerTransform == null)
            {
                GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
                if (playerGo != null) playerTransform = playerGo.transform;
            }

            if (playerTransform != null)
            {
                if (playerController == null) playerController = playerTransform.GetComponent<FirstPersonController>();
                if (playerHealth == null) playerHealth = playerTransform.GetComponent<PlayerHealth>();
                if (playerCamcorder == null) playerCamcorder = playerTransform.GetComponentInChildren<CamcorderController>();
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

            sceneDoors = FindObjectsByType<DoorInteractable>();
            isDormant = startDormant;
            if (isDormant)
            {
                if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            }
            else
            {
                EnterState(EnemyState.Patrol);
            }
        }

        public void WakeUpAndHunt(Vector3? initialInvestigatePos = null)
        {
            isDormant = false;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (agent != null && !agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
            }

            if (initialInvestigatePos.HasValue)
            {
                lastKnownPlayerPos = initialInvestigatePos.Value;
                EnterState(EnemyState.Investigate);
            }
            else
            {
                EnterState(EnemyState.Patrol);
            }
        }

        private void Update()
        {
            if (isDormant || agent == null || !agent.isOnNavMesh) return;

            if (attackCooldownTimer > 0f)
            {
                attackCooldownTimer -= Time.deltaTime;
            }

            // Durante la intro VHS o victoria, patrulla calmadamente sin atacar al jugador
            bool storyBlocksCombat = StoryObjectiveManager.Instance != null &&
                                     (StoryObjectiveManager.Instance.IsIntroActive || StoryObjectiveManager.Instance.IsVictoryActive);

            bool playerAlive = !storyBlocksCombat && playerTransform != null && (playerHealth == null || !playerHealth.IsDead);
            bool canSeePlayer = false;
            bool heardPlayer = false;

            if (playerAlive && currentState != EnemyState.Flee)
            {
                canSeePlayer = EvaluateVision(out bool isCloseOrClear);
                heardPlayer = EvaluateHearing();

                if (canSeePlayer)
                {
                    lastKnownPlayerPos = playerTransform.position;
                    timeSinceLastSeen = 0f;

                    if (currentState == EnemyState.Patrol || currentState == EnemyState.Investigate)
                    {
                        awarenessTimer += Time.deltaTime * (isCloseOrClear ? 2.2f : 1.0f);
                        if (awarenessTimer >= awarenessToChaseTime)
                        {
                            EnterState(EnemyState.Chase);
                        }
                        else if (currentState == EnemyState.Patrol && awarenessTimer > 0.12f)
                        {
                            EnterState(EnemyState.Investigate);
                        }
                    }
                }
                else
                {
                    awarenessTimer = Mathf.Max(0f, awarenessTimer - Time.deltaTime * 0.6f);

                    if (heardPlayer && (currentState == EnemyState.Patrol || currentState == EnemyState.Investigate))
                    {
                        lastKnownPlayerPos = playerTransform.position;
                        EnterState(EnemyState.Investigate);
                    }
                }
            }
            else if (!playerAlive && (currentState == EnemyState.Chase || currentState == EnemyState.Attack))
            {
                EnterState(EnemyState.Patrol);
            }

            switch (currentState)
            {
                case EnemyState.Patrol:
                    UpdatePatrol();
                    break;
                case EnemyState.Investigate:
                    UpdateInvestigate();
                    break;
                case EnemyState.Chase:
                    UpdateChase(canSeePlayer);
                    break;
                case EnemyState.Attack:
                    UpdateAttack(playerAlive);
                    break;
                case EnemyState.Flee:
                    UpdateFlee();
                    break;
            }

            if (enemyAnimator != null)
            {
                Vector3 vel = agent.velocity;
                vel.y = 0f;
                enemyAnimator.SetAnimationState(vel.magnitude, IsChasing, IsFleeing);
            }

            UpdateNearbyUnlockedDoors();
        }

        private void UpdateNearbyUnlockedDoors()
        {
            doorCheckTimer -= Time.deltaTime;
            if (doorCheckTimer > 0f) return;
            doorCheckTimer = 0.18f;

            if (sceneDoors == null || sceneDoors.Length == 0) return;

            Vector3 pos = transform.position;
            const float openRadiusSqr = 2.05f * 2.05f;
            for (int i = 0; i < sceneDoors.Length; i++)
            {
                DoorInteractable door = sceneDoors[i];
                if (door == null || door.IsLocked || door.IsOpen || !door.AllowEnemyAutoOpen) continue;

                Vector3 diff = door.transform.position - pos;
                diff.y = 0f;
                if (diff.sqrMagnitude <= openRadiusSqr)
                {
                    door.OpenByEnemy();
                }
            }
        }

        /// <summary>
        /// Atrae a la entidad hacia una fuente de ruido (ej. tablero eléctrico al instalar un fusible).
        /// Ignora el ruido si está huyendo del Flash UV o en combate directo.
        /// </summary>
        public void InvestigateNoise(Vector3 noisePosition, float maxHearingRadius = -1f)
        {
            if (agent == null || !agent.isOnNavMesh) return;
            if (currentState == EnemyState.Flee || currentState == EnemyState.Attack || currentState == EnemyState.Chase) return;

            bool storyBlocksCombat = StoryObjectiveManager.Instance != null &&
                                     (StoryObjectiveManager.Instance.IsIntroActive || StoryObjectiveManager.Instance.IsVictoryActive);
            if (storyBlocksCombat) return;

            if (maxHearingRadius > 0f && Vector3.Distance(transform.position, noisePosition) > maxHearingRadius)
            {
                return;
            }

            lastKnownPlayerPos = noisePosition;
            investigateTimer = 0f;
            EnterState(EnemyState.Investigate);
        }

        /// <summary>
        /// Llamado por CamcorderController cuando el Flash Morado (UV) impacta a Sujeto_04 con línea de visión.
        /// </summary>
        public void TriggerUvFlashFlee(Vector3 flashOrigin)
        {
            fleeDestination = FindFarthestWaypointPosition(flashOrigin);
            fleeRecoilTimer = fleeRecoilDuration;
            fleeTimer = fleeDuration;
            awarenessTimer = 0f;

            if (enemyAnimator != null)
            {
                enemyAnimator.TriggerFleeRecoil();
            }

            if (HorrorAudioManager.Instance != null)
            {
                HorrorAudioManager.Instance.PlayEnemyFleeScreech();
            }

            PlayUvHitReactionVfx();
            EnterState(EnemyState.Flee);
        }

        private void PlayUvHitReactionVfx()
        {
            if (uvHitSmokeVfx == null)
            {
                GameObject smokeGo = new GameObject("UV_HitDarkSmoke");
                smokeGo.transform.SetParent(transform, false);
                smokeGo.transform.localPosition = new Vector3(0f, 1.35f, 0f);
                uvHitSmokeVfx = smokeGo.AddComponent<ParticleSystem>();
                uvHitSmokeVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = uvHitSmokeVfx.main;
                main.duration = 0.65f;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
                main.maxParticles = 28;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.10f, 0.06f, 0.14f, 0.78f),
                    new Color(0.22f, 0.12f, 0.28f, 0.58f));
                var em = uvHitSmokeVfx.emission;
                em.rateOverTime = 0f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });
                var sh = uvHitSmokeVfx.shape;
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = 0.35f;
                var col = uvHitSmokeVfx.colorOverLifetime;
                col.enabled = true;
                Gradient g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.black, 1f) },
                    new[] { new GradientAlphaKey(0.82f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                smokeGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = VfxMaterialLibrary.GetSmokeTransparentMaterial();
            }

            if (uvHitSparksVfx == null)
            {
                GameObject spkGo = new GameObject("UV_HitVioletSparks");
                spkGo.transform.SetParent(transform, false);
                spkGo.transform.localPosition = new Vector3(0f, 1.35f, 0f);
                uvHitSparksVfx = spkGo.AddComponent<ParticleSystem>();
                uvHitSparksVfx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = uvHitSparksVfx.main;
                main.duration = 0.45f;
                main.loop = false;
                main.playOnAwake = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.72f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
                main.gravityModifier = 0.65f;
                main.maxParticles = 36;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.92f, 0.58f, 1.0f, 1f),
                    new Color(0.55f, 0.12f, 1.0f, 1f));
                var em = uvHitSparksVfx.emission;
                em.rateOverTime = 0f;
                em.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
                var sh = uvHitSparksVfx.shape;
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = 0.30f;
                var pr = spkGo.GetComponent<ParticleSystemRenderer>();
                pr.renderMode = ParticleSystemRenderMode.Stretch;
                pr.velocityScale = 0.04f;
                pr.lengthScale = 1.8f;
                pr.sharedMaterial = VfxMaterialLibrary.GetUvAdditiveMaterial();
            }

            if (uvHitSmokeVfx != null) uvHitSmokeVfx.Play(true);
            if (uvHitSparksVfx != null) uvHitSparksVfx.Play(true);
        }

        private void EnterState(EnemyState nextState)
        {
            EnemyState prevState = currentState;
            currentState = nextState;

            switch (currentState)
            {
                case EnemyState.Patrol:
                    agent.isStopped = false;
                    agent.speed = patrolSpeed;
                    agent.autoBraking = false;
                    waypointWaitTimer = 0f;
                    awarenessTimer = 0f;
                    MoveToCurrentWaypoint();
                    break;

                case EnemyState.Investigate:
                    agent.isStopped = false;
                    agent.speed = investigateSpeed;
                    agent.autoBraking = true;
                    investigateTimer = 0f;
                    SetDestinationOnNavMesh(lastKnownPlayerPos);
                    break;

                case EnemyState.Chase:
                    agent.isStopped = false;
                    agent.speed = chaseSpeed;
                    agent.autoBraking = false;
                    timeSinceLastSeen = 0f;
                    if (prevState == EnemyState.Patrol || prevState == EnemyState.Investigate)
                    {
                        if (DynamicHorrorAudio.Instance != null)
                        {
                            DynamicHorrorAudio.Instance.PlayIntenseScream(0.88f);
                        }
                    }
                    if (playerTransform != null)
                    {
                        lastKnownPlayerPos = playerTransform.position;
                        SetDestinationOnNavMesh(lastKnownPlayerPos);
                    }
                    break;

                case EnemyState.Attack:
                    agent.isStopped = true;
                    break;

                case EnemyState.Flee:
                    agent.isStopped = true;
                    agent.speed = fleeSpeed;
                    agent.autoBraking = false;
                    break;
            }
        }

        private void UpdatePatrol()
        {
            if (patrolWaypoints == null || patrolWaypoints.Length == 0) return;

            if (!agent.pathPending && agent.remainingDistance <= waypointArrivalDistance)
            {
                waypointWaitTimer += Time.deltaTime;
                if (waypointWaitTimer >= waypointPauseTime)
                {
                    waypointWaitTimer = 0f;
                    currentWaypointIndex = (currentWaypointIndex + 1) % patrolWaypoints.Length;
                    MoveToCurrentWaypoint();
                }
            }
        }

        private void UpdateInvestigate()
        {
            if (!agent.pathPending && agent.remainingDistance <= waypointArrivalDistance + 0.25f)
            {
                investigateTimer += Time.deltaTime;
                transform.Rotate(Vector3.up, Mathf.Sin(investigateTimer * 2.4f) * 55f * Time.deltaTime);

                if (investigateTimer >= investigateWaitTime)
                {
                    SelectNearestWaypoint();
                    EnterState(EnemyState.Patrol);
                }
            }
        }

        private void UpdateChase(bool canSeePlayer)
        {
            if (playerTransform == null)
            {
                EnterState(EnemyState.Patrol);
                return;
            }

            float dist = Vector3.Distance(transform.position, playerTransform.position);

            if (canSeePlayer)
            {
                lastKnownPlayerPos = playerTransform.position;
                SetDestinationOnNavMesh(lastKnownPlayerPos);

                if (dist <= attackRange)
                {
                    EnterState(EnemyState.Attack);
                    return;
                }
            }
            else
            {
                timeSinceLastSeen += Time.deltaTime;
                SetDestinationOnNavMesh(lastKnownPlayerPos);

                if (timeSinceLastSeen >= loseSightDuration)
                {
                    EnterState(EnemyState.Investigate);
                }
            }
        }

        private void UpdateAttack(bool playerAlive)
        {
            if (!playerAlive || playerTransform == null)
            {
                EnterState(EnemyState.Patrol);
                return;
            }

            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-10f * Time.deltaTime));
            }

            float dist = Vector3.Distance(transform.position, playerTransform.position);
            bool clearLine = HasLineOfSightToPlayer(attackRange + 0.8f);

            if (dist > attackRange + 0.45f || !clearLine)
            {
                EnterState(EnemyState.Chase);
                return;
            }

            if (attackCooldownTimer <= 0f)
            {
                PerformAttack();
            }
        }

        private void UpdateFlee()
        {
            if (fleeRecoilTimer > 0f)
            {
                fleeRecoilTimer -= Time.deltaTime;
                if (fleeRecoilTimer <= 0f)
                {
                    agent.isStopped = false;
                    agent.speed = fleeSpeed;
                    SetDestinationOnNavMesh(fleeDestination);
                }
                return;
            }

            fleeTimer -= Time.deltaTime;
            if (fleeTimer <= 0f)
            {
                SelectNearestWaypoint();
                EnterState(EnemyState.Patrol);
                return;
            }

            if (!agent.pathPending && agent.remainingDistance <= waypointArrivalDistance + 0.4f && playerTransform != null)
            {
                // Si llegó al waypoint lejano pero aún queda tiempo de huida, mantente alejado
                fleeDestination = FindFarthestWaypointPosition(playerTransform.position);
                SetDestinationOnNavMesh(fleeDestination);
            }
        }

        private void PerformAttack()
        {
            attackCooldownTimer = attackCooldown;

            if (enemyAnimator != null)
            {
                enemyAnimator.TriggerAttack();
            }

            if (DynamicHorrorAudio.Instance != null)
            {
                DynamicHorrorAudio.Instance.PlayIntenseScream(1.0f);
            }

            if (playerHealth != null)
            {
                bool wasAlive = !playerHealth.IsDead;
                playerHealth.TakeDamage(attackDamage);

                if (wasAlive && playerHealth.IsDead)
                {
                    // Susto dramático al morir por Sujeto_04
                    if (HorrorAudioManager.Instance != null) HorrorAudioManager.Instance.PlayJumpscareStinger();
                    if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.36f, 0.55f);
                    return;
                }
            }

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(attackShakeIntensity, attackShakeDuration);
            }
            else if (playerController != null)
            {
                playerController.TriggerCameraShake(attackShakeIntensity, attackShakeDuration);
            }
        }

        private bool EvaluateVision(out bool isCloseOrClear)
        {
            isCloseOrClear = false;
            if (playerTransform == null) return false;

            float effectiveRange = baseSightRange;
            float effectiveHalfAngle = visionHalfAngle;

            if (playerCamcorder != null && playerCamcorder.IsNightVisionOn)
            {
                effectiveRange += nightVisionSightBonus;
                effectiveHalfAngle += 10f;
            }
            else if (playerCamcorder != null && playerCamcorder.IsLampOn)
            {
                effectiveRange += nightVisionSightBonus * 0.85f;
                effectiveHalfAngle += 8f;
            }

            if (playerController != null && playerController.IsSprinting)
            {
                effectiveRange += sprintSightBonus;
            }

            Vector3 eyePos = transform.position + Vector3.up * eyeHeight;
            Vector3 targetPos = playerTransform.position + Vector3.up * 1.40f;
            Vector3 toPlayer = targetPos - eyePos;
            float dist = toPlayer.magnitude;

            if (dist > effectiveRange) return false;

            float angle = Vector3.Angle(transform.forward, toPlayer.normalized);
            if (angle > effectiveHalfAngle && dist > 2.2f) return false;

            if (!HasLineOfSightToPlayer(effectiveRange)) return false;

            isCloseOrClear = dist < 7.5f || angle < 26f;
            return true;
        }

        private bool HasLineOfSightToPlayer(float maxDist)
        {
            if (playerTransform == null) return false;

            Vector3 eyePos = transform.position + Vector3.up * eyeHeight;
            Vector3 targetPos = playerTransform.position + Vector3.up * 1.40f;
            Vector3 dir = (targetPos - eyePos).normalized;
            float dist = Mathf.Min(Vector3.Distance(eyePos, targetPos), maxDist);

            Vector3 rayOrigin = eyePos + dir * 0.45f;
            float rayLength = Mathf.Max(0.1f, dist - 0.45f);

            if (Physics.Raycast(rayOrigin, dir, out RaycastHit hit, rayLength, visionObstacleMask, QueryTriggerInteraction.Ignore))
            {
                return hit.transform == playerTransform || hit.transform.IsChildOf(playerTransform);
            }

            return true;
        }

        private bool EvaluateHearing()
        {
            if (playerTransform == null || playerController == null) return false;
            float dist = Vector3.Distance(transform.position, playerTransform.position);
            if (playerController.IsSprinting && dist <= hearingSprintRange) return true;
            if (playerController.IsMoving && dist <= hearingWalkRange) return true;
            return false;
        }

        private Vector3 FindFarthestWaypointPosition(Vector3 awayFromPos)
        {
            if (patrolWaypoints == null || patrolWaypoints.Length == 0)
            {
                Vector3 dirAway = (transform.position - awayFromPos).normalized;
                return transform.position + dirAway * 12f;
            }

            Transform bestWp = patrolWaypoints[0];
            float bestDistSqr = -1f;
            for (int i = 0; i < patrolWaypoints.Length; i++)
            {
                if (patrolWaypoints[i] == null) continue;
                float d = (patrolWaypoints[i].position - awayFromPos).sqrMagnitude;
                if (d > bestDistSqr)
                {
                    bestDistSqr = d;
                    bestWp = patrolWaypoints[i];
                }
            }

            return bestWp != null ? bestWp.position : transform.position;
        }

        private void MoveToCurrentWaypoint()
        {
            if (patrolWaypoints == null || patrolWaypoints.Length == 0 || !agent.isOnNavMesh) return;

            NavMeshPath testPath = new NavMeshPath();
            for (int tries = 0; tries < patrolWaypoints.Length; tries++)
            {
                int idx = (currentWaypointIndex + tries) % patrolWaypoints.Length;
                Transform wp = patrolWaypoints[idx];
                if (wp == null) continue;

                if (NavMesh.SamplePosition(wp.position, out NavMeshHit hit, 2.0f, NavMesh.AllAreas) &&
                    agent.CalculatePath(hit.position, testPath) &&
                    testPath.status == NavMeshPathStatus.PathComplete)
                {
                    currentWaypointIndex = idx;
                    agent.SetDestination(hit.position);
                    return;
                }
            }

            Transform fallback = patrolWaypoints[currentWaypointIndex];
            if (fallback != null) SetDestinationOnNavMesh(fallback.position);
        }

        private void SelectNearestWaypoint()
        {
            if (patrolWaypoints == null || patrolWaypoints.Length == 0) return;

            float bestDist = float.MaxValue;
            int bestIdx = 0;
            for (int i = 0; i < patrolWaypoints.Length; i++)
            {
                if (patrolWaypoints[i] == null) continue;
                float d = Vector3.SqrMagnitude(patrolWaypoints[i].position - transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            currentWaypointIndex = bestIdx;
        }

        private void SetDestinationOnNavMesh(Vector3 targetPos)
        {
            if (!agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
            }
            else
            {
                agent.SetDestination(targetPos);
            }
        }
    }
}
