using UnityEngine;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Controlador de progresión del Escenario Final ("Nivel_05_Escape.unity"):
    /// 1) El jugador inicia acompañado de Osvaldo (Compañero 1).
    /// 2) Encuentra a Ricardo (Compañero 2) tras la reja del área de retención.
    /// 3) Activa el interruptor del Cuarto de Control para abrir su celda y desbloquear la salida final.
    /// 4) Escapan juntos hacia el exterior nocturno.
    /// </summary>
    public class Level5EscapeManager : MonoBehaviour
    {
        public static Level5EscapeManager Instance { get; private set; }

        [Header("Luces de Salida Final al Desbloquearse")]
        [SerializeField] private Light[] exitOnlineLights;
        [SerializeField] private Renderer[] exitBeaconRenderers;

        private bool spokeToCompanion2;
        private bool companion2Freed;

        public bool IsCompanion2Freed => companion2Freed;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            SetExitLights(false);
            RefreshObjective();
        }

        public void NotifySpokeToCompanion2()
        {
            if (spokeToCompanion2) return;
            spokeToCompanion2 = true;
            RefreshObjective();
        }

        public void NotifySwitchActivated()
        {
            if (companion2Freed) return;
            companion2Freed = true;
            SetExitLights(true);
            RefreshObjective();
        }

        private void SetExitLights(bool unlocked)
        {
            if (exitOnlineLights != null)
            {
                for (int i = 0; i < exitOnlineLights.Length; i++)
                {
                    if (exitOnlineLights[i] != null) exitOnlineLights[i].enabled = unlocked;
                }
            }

            if (exitBeaconRenderers != null)
            {
                Color c = unlocked ? new Color(0.20f, 1.55f, 0.42f, 1f) : new Color(1.30f, 0.14f, 0.10f, 1f);
                for (int i = 0; i < exitBeaconRenderers.Length; i++)
                {
                    if (exitBeaconRenderers[i] == null) continue;
                    Material mat = exitBeaconRenderers[i].material;
                    if (mat != null)
                    {
                        mat.SetColor("_BaseColor", c);
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", c * 1.5f);
                    }
                }
            }
        }

        private void RefreshObjective()
        {
            if (StoryObjectiveManager.Instance == null) return;

            if (companion2Freed)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Escapen juntos por la salida final (Compuerta Norte hacia la noche)",
                    new Color(0.45f, 1.0f, 0.58f, 0.98f));
            }
            else if (spokeToCompanion2)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Activa el interruptor en el Cuarto de Control (Ala Oeste) para liberar a Ricardo",
                    new Color(1.0f, 0.86f, 0.44f, 0.96f));
            }
            else
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Encuentra a tu segundo compañero y abre su celda",
                    new Color(0.92f, 0.94f, 0.88f, 0.92f));
            }
        }
    }
}
