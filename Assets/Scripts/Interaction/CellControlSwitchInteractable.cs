using UnityEngine;
using CyclesHell.AI;
using CyclesHell.Camcorder;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Interruptor de liberación remota en el Cuarto de Control de "Nivel_05_Escape.unity".
    /// Al activarlo con [E]:
    /// - Abre la celda de Ricardo (Compañero 2) remotamente.
    /// - Avisa a Level5EscapeManager para desbloquear la Salida Final.
    /// - Emite un ruido industrial que atrae al Payaso con Motosierra.
    /// </summary>
    public class CellControlSwitchInteractable : MonoBehaviour, IInteractable
    {
        [Header("Referencias")]
        [SerializeField] private CellGateInteractable targetCellGate;
        [SerializeField] private Transform leverHandlePivot;
        [SerializeField] private Renderer statusLedRenderer;
        [SerializeField] private Light statusLight;
        [SerializeField] private EnemyAI enemyToAlert;

        private bool isActivated;
        private AudioSource sfxSource;
        private AudioClip switchAlarmClip;

        private void Awake()
        {
            if (enemyToAlert == null) enemyToAlert = FindAnyObjectByType<EnemyAI>();
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0.35f;
            switchAlarmClip = CreateSwitchReleaseClip();
        }

        private void OnDestroy()
        {
            if (switchAlarmClip != null) Destroy(switchAlarmClip);
        }

        private void Start()
        {
            ApplyLed(false);
        }

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            return isActivated
                ? "Interruptor Activado — Celda Abierta"
                : "[E] Activar Interruptor de Liberación de Celda";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isActivated;

        public void Interact(PlayerInteraction interactor)
        {
            if (isActivated || interactor == null) return;
            isActivated = true;

            if (leverHandlePivot != null)
            {
                leverHandlePivot.localRotation = Quaternion.Euler(45f, 0f, 0f);
            }
            ApplyLed(true);

            if (sfxSource != null && switchAlarmClip != null)
            {
                sfxSource.PlayOneShot(switchAlarmClip, 0.90f);
            }

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(0.14f, 0.38f);
            }

            if (targetCellGate != null)
            {
                targetCellGate.OpenGate(showDialogue: true);
            }

            Level5EscapeManager.Instance?.NotifySwitchActivated();

            if (enemyToAlert == null) enemyToAlert = FindAnyObjectByType<EnemyAI>();
            if (enemyToAlert != null)
            {
                enemyToAlert.InvestigateNoise(transform.position, 60f);
            }

            interactor.ShowStatusMessage("¡Celda abierta y Salida Final desbloqueada! ¡El ruido atrajo al Payaso — corran juntos a la salida!");
        }

        private void ApplyLed(bool active)
        {
            Color c = active ? new Color(0.18f, 1.55f, 0.40f, 1f) : new Color(1.35f, 0.16f, 0.10f, 1f);
            if (statusLedRenderer != null)
            {
                Material mat = statusLedRenderer.material;
                if (mat != null)
                {
                    mat.SetColor("_BaseColor", c);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * 1.6f);
                }
            }
            if (statusLight != null)
            {
                statusLight.color = active ? new Color(0.25f, 1.0f, 0.42f) : new Color(1.0f, 0.22f, 0.12f);
                statusLight.intensity = active ? 2.2f : 1.1f;
            }
        }

        private static AudioClip CreateSwitchReleaseClip()
        {
            const int sr = 22050;
            const float dur = 1.6f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 556611u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float clunk = Mathf.Exp(-t * 20f) * (Mathf.Sin(2f * Mathf.PI * 130f * t) * 0.8f + w * 0.5f);
                float beep = (t > 0.2f && ((t % 0.42f) < 0.18f)) ? Mathf.Sin(2f * Mathf.PI * 720f * t) * 0.35f : 0f;
                data[i] = Mathf.Clamp(clunk + beep, -0.94f, 0.94f);
            }
            AudioClip c = AudioClip.Create("SFX_CellReleaseAlarm", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
