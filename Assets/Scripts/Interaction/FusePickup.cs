using UnityEngine;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Fusible industrial recolectable para restaurar energía en "Nivel_03_Tuneles.unity".
    /// Emite una pequeña luz LED ámbar/verde para distinguirse en zonas de oscuridad total
    /// y opcionalmente dispara un JumpscareTrigger vinculado al tomarlo.
    /// </summary>
    public class FusePickup : MonoBehaviour, IInteractable
    {
        [Header("Identidad")]
        [SerializeField] private string fuseLabel = "Fusible Industrial";
        [SerializeField] private string pickupMessage = "Fusible industrial recogido — Instálalo en un Tablero Eléctrico.";

        [Header("Efecto Visual LED")]
        [SerializeField] private Light ledLight;
        [SerializeField] private float pulseSpeed = 2.6f;

        [Header("Evento Opcional al Recoger")]
        [SerializeField] private JumpscareTrigger linkedJumpscare;

        private bool collected;
        private float baseLightIntensity = 1.1f;

        private void Awake()
        {
            if (ledLight == null)
            {
                ledLight = GetComponentInChildren<Light>();
            }
            if (ledLight != null)
            {
                baseLightIntensity = ledLight.intensity;
            }
        }

        private void Update()
        {
            if (collected || ledLight == null) return;
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * pulseSpeed);
            ledLight.intensity = baseLightIntensity * pulse;
        }

        public string GetInteractionPrompt(PlayerInteraction interactor) => $"[E] Recoger {fuseLabel}";

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !collected;

        public void Interact(PlayerInteraction interactor)
        {
            if (collected || interactor == null) return;
            collected = true;

            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.CollectFuse();
            }

            interactor.ShowStatusMessage(pickupMessage);

            if (linkedJumpscare != null)
            {
                linkedJumpscare.TriggerScare();
            }

            gameObject.SetActive(false);
        }
    }
}
