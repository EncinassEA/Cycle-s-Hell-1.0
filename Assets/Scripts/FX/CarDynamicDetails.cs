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

        private void Start()
        {
            lastWorldPos = transform.position;
            if (courtesyLight != null && !abandonedFlickerMode)
            {
                courtesyLight.intensity = courtesyIdleIntensity;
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

            float forwardDist = Vector3.Dot(delta, transform.forward);
            bool movingNow = Mathf.Abs(forwardDist) > 0.0015f;

            if (movingNow && wheelPivots != null && wheelRadius > 0.05f)
            {
                float degrees = (forwardDist / wheelRadius) * Mathf.Rad2Deg;
                for (int i = 0; i < wheelPivots.Length; i++)
                {
                    if (wheelPivots[i] != null)
                    {
                        wheelPivots[i].Rotate(degrees, 0f, 0f, Space.Self);
                    }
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
