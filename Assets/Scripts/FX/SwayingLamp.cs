using UnityEngine;

namespace CyclesHell.FX
{
    /// <summary>
    /// Balanceo pendular suave en dos ejes con fases distintas para lámparas colgantes.
    /// Mueve sutilmente la luz y las sombras de los pasillos sin consumir recursos.
    /// </summary>
    public class SwayingLamp : MonoBehaviour
    {
        [Header("Balanceo Pendular")]
        [SerializeField] private float swayAngleX = 4.2f;
        [SerializeField] private float swayAngleZ = 5.5f;
        [SerializeField] private float frequencyX = 0.62f;
        [SerializeField] private float frequencyZ = 0.47f;
        [SerializeField] private float phaseOffsetX = 0.4f;
        [SerializeField] private float phaseOffsetZ = 1.9f;

        private Quaternion baseLocalRotation;
        private Vector3 baseLocalPos;
        [SerializeField] private bool subtlePositionalArc = true;
        [SerializeField] private float cordLength = 0.45f;

        private void Awake()
        {
            baseLocalRotation = transform.localRotation;
            baseLocalPos = transform.localPosition;
        }

        private void Update()
        {
            float t = Time.time;
            float rx = Mathf.Sin(t * frequencyX * Mathf.PI * 2f + phaseOffsetX) * swayAngleX;
            float rz = Mathf.Sin(t * frequencyZ * Mathf.PI * 2f + phaseOffsetZ) * swayAngleZ;

            transform.localRotation = baseLocalRotation * Quaternion.Euler(rx, 0f, rz);

            if (subtlePositionalArc && cordLength > 0.01f)
            {
                float dx = Mathf.Sin(rz * Mathf.Deg2Rad) * cordLength;
                float dz = Mathf.Sin(rx * Mathf.Deg2Rad) * cordLength;
                transform.localPosition = baseLocalPos + new Vector3(dx, 0f, dz);
            }
        }
    }
}
