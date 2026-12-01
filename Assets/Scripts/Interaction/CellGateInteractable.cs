using System;
using UnityEngine;
using UnityEngine.AI;
using CyclesHell.AI;
using CyclesHell.Dialogue;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Reja / puerta de celda pesada con NavMeshObstacle (carving) que se abre:
    /// - Con llave ([E] + requiredKeyId, ej. MasterCellKey en Nivel 4), o
    /// - De forma remota mediante OpenGate() (interruptor del Cuarto de Control en Nivel 5).
    /// Al abrirse libera automáticamente al AllyFollower asignado.
    /// </summary>
    public class CellGateInteractable : MonoBehaviour, IInteractable
    {
        [Header("Configuración de Cerradura")]
        [SerializeField] private bool remoteOnly = false;
        [SerializeField] private string requiredKeyId = "MasterCellKey";
        [SerializeField] private string lockedPrompt = "[E] Reja Cerrada (Necesitas la Llave Maestra)";
        [SerializeField] private string unlockPrompt = "[E] Abrir Celda con Llave Maestra";
        [SerializeField] private string remoteLockedPrompt = "[E] Reja con Seguro Eléctrico (Abrir desde Control)";
        [SerializeField] private string lockedToast = "La reja está cerrada con candado pesado. Busca la Llave Maestra en la oficina del guardia.";
        [SerializeField] private string remoteLockedToast = "Esta reja tiene cierre eléctrico remoto. Activa el interruptor en el Cuarto de Control.";

        [Header("Movimiento de Apertura")]
        [SerializeField] private Transform gatePivot;
        [SerializeField] private float openAngleY = 105f;
        [SerializeField] private float openSpeed = 3.2f;
        [SerializeField] private NavMeshObstacle navObstacle;

        [Header("Compañero Encerrado")]
        [SerializeField] private AllyFollower trappedAlly;
        [SerializeField] private string releaseSpeaker = "OSVALDO";
        [TextArea(2, 4)]
        [SerializeField] private string releaseDialogueText = "¡Gracias a Dios! ¡Salgamos de aquí antes de que vuelva esa cosa!";

        private Quaternion closedRot;
        private Quaternion openRot;
        private bool isOpen;
        private AudioSource sfxSource;
        private AudioClip gateOpenClip;

        public bool IsOpen => isOpen;
        public event Action OnGateOpened;

        private void Awake()
        {
            if (gatePivot == null) gatePivot = transform;
            if (navObstacle == null) navObstacle = GetComponentInChildren<NavMeshObstacle>(true);

            closedRot = gatePivot.localRotation;
            openRot = closedRot * Quaternion.Euler(0f, openAngleY, 0f);

            if (navObstacle != null)
            {
                navObstacle.carving = true;
                navObstacle.enabled = true;
            }

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0.5f;
            gateOpenClip = CreateIronGateOpenClip();
        }

        private void OnDestroy()
        {
            if (gateOpenClip != null) Destroy(gateOpenClip);
        }

        private void Update()
        {
            if (gatePivot == null) return;
            Quaternion target = isOpen ? openRot : closedRot;
            gatePivot.localRotation = Quaternion.Slerp(gatePivot.localRotation, target, 1f - Mathf.Exp(-openSpeed * Time.deltaTime));
        }

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            if (isOpen) return "";
            if (remoteOnly) return remoteLockedPrompt;

            bool hasKey = interactor != null && interactor.Inventory != null && interactor.Inventory.HasKey(requiredKeyId);
            return hasKey ? unlockPrompt : lockedPrompt;
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isOpen;

        public void Interact(PlayerInteraction interactor)
        {
            if (isOpen || interactor == null) return;

            if (remoteOnly)
            {
                interactor.ShowStatusMessage(remoteLockedToast);
                return;
            }

            bool hasKey = interactor.Inventory != null && interactor.Inventory.HasKey(requiredKeyId);
            if (!hasKey)
            {
                interactor.ShowStatusMessage(lockedToast);
                return;
            }

            OpenGate(showDialogue: true);
        }

        public void OpenGate(bool showDialogue = true)
        {
            if (isOpen) return;
            isOpen = true;

            if (navObstacle != null)
            {
                navObstacle.carving = false;
                navObstacle.enabled = false;
            }

            if (sfxSource != null && gateOpenClip != null)
            {
                sfxSource.PlayOneShot(gateOpenClip, 0.90f);
            }

            if (trappedAlly != null)
            {
                trappedAlly.ReleaseAndFollow();
            }

            if (showDialogue && DialogueSystem.Instance != null && !string.IsNullOrWhiteSpace(releaseDialogueText))
            {
                DialogueSystem.Instance.ShowQuickLine(releaseSpeaker, releaseDialogueText, 5.2f);
            }

            OnGateOpened?.Invoke();
        }

        private static AudioClip CreateIronGateOpenClip()
        {
            const int sr = 22050;
            const float dur = 1.15f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 447711u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float clank = Mathf.Exp(-t * 22f) * (Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.7f + w * 0.55f);
                float screech = (t > 0.12f)
                    ? Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(320f, 185f, t / dur) * t) * 0.25f * Mathf.Exp(-(t - 0.12f) * 2.5f)
                    : 0f;
                data[i] = Mathf.Clamp(clank + screech, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_IronCellGateOpen", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
