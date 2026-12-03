using UnityEngine;

namespace CyclesHell.FX
{
    /// <summary>
    /// Balanceo lentísimo e inquietante para la figura/maniquí sombrío colgando de una cuerda en el ático.
    /// </summary>
    public class SlowHangingSway : MonoBehaviour
    {
        [SerializeField] private float swingAngleX = 2.6f;
        [SerializeField] private float swingAngleZ = 3.4f;
        [SerializeField] private float twistAngleY = 9.5f;
        [SerializeField] private float swingSpeed = 0.26f;
        [SerializeField] private float twistSpeed = 0.14f;

        private Quaternion baseLocalRot;

        private void Awake()
        {
            baseLocalRot = transform.localRotation;
        }

        private void Update()
        {
            float t = Time.time;
            float rx = Mathf.Sin(t * swingSpeed * Mathf.PI * 2f) * swingAngleX;
            float rz = Mathf.Cos(t * swingSpeed * 0.83f * Mathf.PI * 2f) * swingAngleZ;
            float ry = Mathf.Sin(t * twistSpeed * Mathf.PI * 2f) * twistAngleY;
            transform.localRotation = baseLocalRot * Quaternion.Euler(rx, ry, rz);
        }
    }
}
