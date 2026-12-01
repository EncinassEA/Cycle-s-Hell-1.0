using UnityEngine;
using UnityEngine.SceneManagement;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Panel interactuable del Elevador de Carga en "Nivel_03_Tuneles.unity".
    /// Sin energía hasta que se instalen los 3 fusibles en los tableros eléctricos.
    /// Cuando hay energía:
    /// - Si nextSceneName está asignado y en Build Settings, carga la siguiente escena.
    /// - Si está vacío, muestra la pantalla VHS "NIVEL 3 COMPLETADO — CONTINUARÁ" con botón "Volver al Menú".
    /// </summary>
    public class CargoElevatorExit : MonoBehaviour, IInteractable
    {
        [Header("Progresión")]
        [Tooltip("Déjalo vacío para mostrar la pantalla VHS 'NIVEL 3 COMPLETADO — CONTINUARÁ'.")]
        [SerializeField] private string nextSceneName = "";

        [Header("Indicador Visual")]
        [SerializeField] private Renderer panelLedRenderer;
        [SerializeField] private Color offlineColor = new Color(1.3f, 0.14f, 0.12f, 1f);
        [SerializeField] private Color onlineColor = new Color(0.18f, 1.55f, 0.40f, 1f);

        private bool IsOnline => TunnelPowerManager.Instance != null && TunnelPowerManager.Instance.IsPowerRestored;

        private void OnEnable()
        {
            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.OnPowerRestored += RefreshLed;
            }
        }

        private void OnDisable()
        {
            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.OnPowerRestored -= RefreshLed;
            }
        }

        private void Start()
        {
            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.OnPowerRestored -= RefreshLed;
                TunnelPowerManager.Instance.OnPowerRestored += RefreshLed;
            }
            RefreshLed();
        }

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            if (IsOnline)
            {
                return "[E] Activar Elevador de Carga y Escapar";
            }

            int installed = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.FusesInstalled : 0;
            int total = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.RequiredFuses : 3;
            return $"[E] Elevador de Carga sin energía ({installed}/{total} fusibles)";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null;

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null) return;

            if (!IsOnline)
            {
                int installed = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.FusesInstalled : 0;
                int total = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.RequiredFuses : 3;
                interactor.ShowStatusMessage($"Sin energía eléctrica. Instala los fusibles en los tableros ({installed}/{total}).");
                return;
            }

            if (!string.IsNullOrWhiteSpace(nextSceneName) && Application.CanStreamedLevelBeLoaded(nextSceneName))
            {
                Time.timeScale = 1f;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                SceneManager.LoadScene(nextSceneName);
                return;
            }

            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.ConfigureVictoryScreenText();
            }

            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.TriggerVictory();
            }
        }

        private void RefreshLed()
        {
            if (panelLedRenderer == null) return;
            Color c = IsOnline ? onlineColor : offlineColor;
            Material mat = panelLedRenderer.material;
            if (mat != null)
            {
                mat.SetColor("_BaseColor", c);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * 1.6f);
            }
        }
    }
}
