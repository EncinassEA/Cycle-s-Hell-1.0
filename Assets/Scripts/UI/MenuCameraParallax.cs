using UnityEngine;
using UnityEngine.InputSystem;

namespace CyclesHell.UI
{
    /// <summary>
    /// Cámara en mano sutil (respiración lenta) + paralaje suave con el ratón (máx. ±2°)
    /// usando exclusivamente UnityEngine.InputSystem.Mouse.current.
    /// </summary>
    public class MenuCameraParallax : MonoBehaviour
    {
        [Header("Paralaje con Ratón")]
        [SerializeField] private float maxYawDegrees = 2.0f;
        [SerializeField] private float maxPitchDegrees = 1.6f;
        [SerializeField] private float maxPosOffsetX = 0.12f;
        [SerializeField] private float maxPosOffsetY = 0.06f;
        [SerializeField] private float smoothSpeed = 4.2f;

        [Header("Respiración / Cámara en Mano")]
        [SerializeField] private float breathPosAmpY = 0.022f;
        [SerializeField] private float breathPosAmpX = 0.014f;
        [SerializeField] private float breathRollDeg = 0.35f;
        [SerializeField] private float breathFrequency = 0.55f;

        private Vector3 baseLocalPos;
        private Quaternion baseLocalRot;
        private Vector2 smoothedMouseNorm;

        private void Awake()
        {
            baseLocalPos = transform.localPosition;
            baseLocalRot = transform.localRotation;
        }

        private void Update()
        {
            Vector2 targetNorm = Vector2.zero;
            if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 mPos = Mouse.current.position.ReadValue();
                float nx = Mathf.Clamp((mPos.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((mPos.y / Screen.height) * 2f - 1f, -1f, 1f);
                targetNorm = new Vector2(nx, ny);
            }

            float dt = Time.unscaledDeltaTime;
            float smooth = 1f - Mathf.Exp(-smoothSpeed * dt);
            smoothedMouseNorm = Vector2.Lerp(smoothedMouseNorm, targetNorm, smooth);

            float t = Time.unscaledTime;
            float bY = Mathf.Sin(t * breathFrequency * Mathf.PI * 2f) * breathPosAmpY;
            float bX = Mathf.Cos(t * breathFrequency * 0.65f * Mathf.PI * 2f) * breathPosAmpX;
            float bRoll = Mathf.Sin(t * breathFrequency * 0.8f * Mathf.PI * 2f + 0.5f) * breathRollDeg;

            Vector3 posOff = new Vector3(
                smoothedMouseNorm.x * maxPosOffsetX + bX,
                smoothedMouseNorm.y * maxPosOffsetY + bY,
                0f);

            float pitch = -smoothedMouseNorm.y * maxPitchDegrees;
            float yaw = smoothedMouseNorm.x * maxYawDegrees;

            transform.localPosition = baseLocalPos + posOff;
            transform.localRotation = baseLocalRot * Quaternion.Euler(pitch, yaw, bRoll);
        }
    }
}
