using UnityEngine;

namespace CyclesHell.FX
{
    /// <summary>
    /// Detalles dinámicos del sedán 2004 sin alterar CarArrivalCutscene.cs:
    /// - Rota las 4 ruedas sobre su eje X de forma proporcional al desplazamiento real del vehículo.
    /// - Controla opcionalmente el parpadeo moribundo de luz interior/intermitente en autos abandonados,
    ///   o un ligero destello de cortesía en la luz interior del carro del detective al detenerse.
    /// </summary>
    public class CarDynamicDetails : MonoBehaviour
    {
        [Header("Ruedas")]
        [SerializeField] private Transform[] wheelPivots;
        [SerializeField] private float wheelRadius = 0.34f;

        [Header("Modo Auto Abandonado (Parpadeo Moribundo)")]
        [SerializeField] private bool abandonedFlickerMode = false;
        [SerializeField] private Light flickeringLight;
        [SerializeField] private float flickerBaseIntensity = 0.85f;

        [Header("Luz Interior de Cortesía (Carro Detective)")]
        [SerializeField] private Light courtesyLight;
        [SerializeField] private float courtesyIdleIntensity = 0.55f;
        [SerializeField] private float courtesyBoostIntensity = 1.65f;

        private Vector3 lastWorldPos;
        private bool wasMoving;
        private float courtesyBoostTimer;
        private float wheelAngle;
        private bool externalWheelControl;

        public void SetExternalWheelControl(bool active)
        {
            externalWheelControl = active;
        }

        private void Start()
        {
            lastWorldPos = transform.position;
            wheelAngle = 0f;
            ResetWheelsToRest();
            if (courtesyLight != null && !abandonedFlickerMode)
            {
                courtesyLight.intensity = courtesyIdleIntensity;
            }
        }

        private void ResetWheelsToRest()
        {
            if (wheelPivots == null) return;
            for (int i = 0; i < wheelPivots.Length; i++)
            {
                Transform p = wheelPivots[i];
                if (p == null || p.name == "Wheels") continue;
                p.localRotation = Quaternion.identity;
            }
        }

        private void Update()
        {
            UpdateWheelRotation();
            UpdateLights();
        }

        private void UpdateWheelRotation()
        {
            Vector3 currentPos = transform.position;
            Vector3 delta = currentPos - lastWorldPos;
            lastWorldPos = currentPos;

            if (externalWheelControl) return;

            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;

            // Ignorar teletransportes bruscos (ej. inicio de cinemática que coloca el carro 88m atrás)
            if (delta.sqrMagnitude > 25f) return;

            float forwardDist = Vector3.Dot(delta, transform.forward);
            float speed = Mathf.Abs(forwardDist) / dt;
            bool movingNow = speed > 0.01f;

            if (movingNow && wheelPivots != null && wheelRadius > 0.05f)
            {
                wheelAngle = (wheelAngle + (forwardDist / wheelRadius) * Mathf.Rad2Deg) % 360f;
                Quaternion spinRot = Quaternion.Euler(wheelAngle, 0f, 0f);
                for (int i = 0; i < wheelPivots.Length; i++)
                {
                    Transform p = wheelPivots[i];
                    if (p == null || p.name == "Wheels") continue;
                    // Solo rotar sobre el eje X local del pivote; jamás tocar localPosition ni RotateAround
                    p.localRotation = spinRot;
                }
            }

            // Al detenerse tras venir en movimiento, enciende brevemente la luz interior de cortesía
            if (wasMoving && !movingNow && !abandonedFlickerMode)
            {
                courtesyBoostTimer = 3.2f;
            }
            wasMoving = movingNow;
        }

        private void UpdateLights()
        {
            if (abandonedFlickerMode && flickeringLight != null)
            {
                // Parpadeo irregular de batería casi agotada
                float n1 = Mathf.PerlinNoise(Time.time * 7.5f, 1.3f);
                float n2 = Mathf.PerlinNoise(Time.time * 24f, 4.7f);
                bool sputter = n1 > 0.42f && n2 > 0.30f;
                flickeringLight.intensity = sputter
                    ? flickerBaseIntensity * Mathf.Lerp(0.35f, 1.15f, n2)
                    : flickerBaseIntensity * 0.04f;
                return;
            }

            if (courtesyLight != null)
            {
                if (courtesyBoostTimer > 0f)
                {
                    courtesyBoostTimer -= Time.deltaTime;
                    float target = courtesyBoostTimer > 0.6f ? courtesyBoostIntensity : courtesyIdleIntensity;
                    courtesyLight.intensity = Mathf.Lerp(courtesyLight.intensity, target, 1f - Mathf.Exp(-4f * Time.deltaTime));
                }
                else
                {
                    courtesyLight.intensity = Mathf.Lerp(courtesyLight.intensity, courtesyIdleIntensity, 1f - Mathf.Exp(-2.5f * Time.deltaTime));
                }
            }
        }
    }
}
