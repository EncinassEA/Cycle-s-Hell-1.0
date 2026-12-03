using UnityEngine;
using UnityEngine.AI;

namespace CyclesHell.AI
{
    /// <summary>
    /// Controlador de animación para "Sujeto_04":
    /// - Sincroniza un Animator real (Speed, IsFleeing, Attack, Flee) con NavMeshAgent.velocity.magnitude.
    /// - Añade espasmos sutiles de torso/cabeza, retroceso al Flash Morado y embestida al atacar.
    /// - Respaldo procedural automático si no hay Animator asignado (nunca se desliza estático).
    /// </summary>
    public class EnemyProceduralAnimator : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private Animator modelAnimator;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;

        [Header("Ajustes")]
        [SerializeField] private float speedDampTime = 0.12f;
        [SerializeField] private float swayAmplitude = 0.035f;
        [SerializeField] private bool aggressiveClownStyle = false;
        [SerializeField] private float baseHunchPitch = 0f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsFleeingHash = Animator.StringToHash("IsFleeing");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int FleeHash = Animator.StringToHash("Flee");

        private Vector3 defaultVisualLocalPos;
        private Quaternion defaultVisualLocalRot;
        private Quaternion defaultHeadLocalRot;

        private float lungeTimer;
        private float recoilTimer;
        private float smoothedSpeed;
        private float walkCycle;

        private void Awake()
        {
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (modelAnimator == null) modelAnimator = GetComponentInChildren<Animator>();

            if (modelAnimator != null)
            {
                // El NavMeshAgent controla el desplazamiento; el Animator reproduce el ciclo real de caminar/correr/atacar
                modelAnimator.applyRootMotion = false;
            }

            if (visualRoot != null)
            {
                defaultVisualLocalPos = visualRoot.localPosition;
                defaultVisualLocalRot = visualRoot.localRotation;
            }

            if (headPivot != null)
            {
                defaultHeadLocalRot = headPivot.localRotation;
            }
        }

        public void SetAnimationState(float horizontalSpeed, bool isChasing, bool isFleeing)
        {
            float dt = Time.deltaTime;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, horizontalSpeed, 1f - Mathf.Exp(-(1f / Mathf.Max(0.02f, speedDampTime)) * dt));

            if (modelAnimator != null && modelAnimator.isActiveAndEnabled && modelAnimator.runtimeAnimatorController != null)
            {
                modelAnimator.SetFloat(SpeedHash, smoothedSpeed);
                modelAnimator.SetBool(IsFleeingHash, isFleeing);
            }

            UpdateProceduralMotion(smoothedSpeed, isChasing, isFleeing);
        }

        public void TriggerAttack()
        {
            lungeTimer = 0.32f;
            if (modelAnimator != null && modelAnimator.isActiveAndEnabled && modelAnimator.runtimeAnimatorController != null)
            {
                modelAnimator.ResetTrigger(AttackHash);
                modelAnimator.SetTrigger(AttackHash);
            }
        }

        public void TriggerFleeRecoil()
        {
            recoilTimer = 0.60f;
            if (modelAnimator != null && modelAnimator.isActiveAndEnabled && modelAnimator.runtimeAnimatorController != null)
            {
                modelAnimator.ResetTrigger(FleeHash);
                modelAnimator.SetTrigger(FleeHash);
            }
        }

        private void UpdateProceduralMotion(float speed, bool isChasing, bool isFleeing)
        {
            float dt = Time.deltaTime;
            float t = Time.time;
            float cycleRate = speed > 0.1f ? Mathf.Lerp(4.2f, 10.5f, Mathf.Clamp01(speed / 4.5f)) : 1.5f;
            walkCycle += dt * cycleRate;

            if (visualRoot != null)
            {
                float moveFactor = Mathf.Clamp01(speed / 2.0f);
                float bobAmp = aggressiveClownStyle ? swayAmplitude * 1.45f : swayAmplitude;
                float bobY = Mathf.Abs(Mathf.Sin(walkCycle)) * bobAmp * (0.25f + moveFactor);
                float tiltZ = Mathf.Sin(walkCycle * 0.5f) * (isChasing ? (aggressiveClownStyle ? 6.2f : 3.8f) : (aggressiveClownStyle ? 3.2f : 1.8f)) * moveFactor;
                float yawTwist = aggressiveClownStyle ? Mathf.Sin(walkCycle) * (isChasing ? 7.5f : 4.2f) * moveFactor : 0f;

                float lungeZ = 0f;
                float lungePitch = 0f;
                if (lungeTimer > 0f)
                {
                    lungeTimer -= dt;
                    float lSin = Mathf.Sin(Mathf.Clamp01(lungeTimer / 0.32f) * Mathf.PI);
                    lungeZ = lSin * (aggressiveClownStyle ? 0.44f : 0.36f);
                    lungePitch = aggressiveClownStyle ? lSin * 14f : 0f;
                }

                float recoilPitch = 0f;
                float recoilShakeX = 0f;
                if (recoilTimer > 0f)
                {
                    recoilTimer -= dt;
                    float rNorm = Mathf.Clamp01(recoilTimer / 0.60f);
                    recoilPitch = -22f * Mathf.Sin(rNorm * Mathf.PI);
                    recoilShakeX = Mathf.Sin(t * 52f) * 0.09f * rNorm;
                }

                float leanPitch = baseHunchPitch + (isFleeing ? 12f : (isChasing ? (aggressiveClownStyle ? 13f : 8f) : (aggressiveClownStyle ? 6f : 2f)));
                visualRoot.localPosition = defaultVisualLocalPos + new Vector3(recoilShakeX, bobY, lungeZ);
                visualRoot.localRotation = defaultVisualLocalRot * Quaternion.Euler(leanPitch + lungePitch + recoilPitch, yawTwist, tiltZ);
            }

            // Respaldo de extremidades si no existe un Animator activo con huesos
            bool useFallbackLimbs = modelAnimator == null || modelAnimator.runtimeAnimatorController == null;
            if (useFallbackLimbs)
            {
                float strideMag = aggressiveClownStyle ? 36f : 28f;
                float swing = Mathf.Sin(walkCycle) * strideMag * Mathf.Clamp01(speed / 2.2f);
                if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                if (leftArmPivot != null)
                {
                    float leftPitch = aggressiveClownStyle
                        ? (isChasing ? -34f - swing * 0.65f : -12f - swing * 0.75f)
                        : (-swing * 0.8f);
                    leftArmPivot.localRotation = Quaternion.Euler(leftPitch, 0f, aggressiveClownStyle ? 11f : 5f);
                }
                if (rightArmPivot != null && (!aggressiveClownStyle || !isChasing))
                {
                    float rightBase = aggressiveClownStyle ? -18f : 0f;
                    rightArmPivot.localRotation = Quaternion.Euler(rightBase + swing * 0.55f, 0f, -7f);
                }
            }

            if (headPivot != null)
            {
                float spasmThresh = aggressiveClownStyle ? (isChasing ? 0.62f : 0.72f) : 0.78f;
                float spasmAmp = aggressiveClownStyle ? (isChasing ? 26f : 18f) : 16f;
                float roll = Mathf.PerlinNoise(t * (isChasing ? 9.5f : 3.4f), 0.71f) > spasmThresh
                    ? (Mathf.PerlinNoise(t * 34f, 3.1f) * 2f - 1f) * spasmAmp
                    : Mathf.Sin(t * (aggressiveClownStyle ? 2.1f : 1.4f)) * (aggressiveClownStyle ? 9f : 5f);
                float yaw = aggressiveClownStyle
                    ? (Mathf.PerlinNoise(t * 22f, 7.3f) > 0.76f ? (Mathf.PerlinNoise(t * 41f, 1.9f) * 2f - 1f) * 18f : Mathf.Sin(t * 1.1f) * 4f)
                    : 0f;
                float pitch = aggressiveClownStyle ? (isChasing ? -8f : -4f) : 0f;
                headPivot.localRotation = defaultHeadLocalRot * Quaternion.Euler(pitch, yaw, roll);
            }
        }
    }
}
