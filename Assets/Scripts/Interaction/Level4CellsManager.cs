using UnityEngine;
using CyclesHell.AI;
using CyclesHell.Camcorder;
using CyclesHell.Survival;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Controlador de progresión del Escenario 4 ("Nivel_04_Celdas.unity"):
    /// 1) Hablar con tus compañeros encerrados en el bloque de celdas.
    /// 2) Encontrar la Llave Maestra en la Oficina del Guardia.
    /// 3) Liberar a Osvaldo (Compañero 1), despertando al Payaso con Motosierra.
    /// 4) Escapar juntos por la puerta blindada hacia Nivel_05_Escape.
    /// </summary>
    public class Level4CellsManager : MonoBehaviour
    {
        public static Level4CellsManager Instance { get; private set; }

        [Header("Referencias de Escena")]
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private CellGateInteractable companion1Gate;
        [SerializeField] private EnemyAI chainsawClownAI;
        [SerializeField] private string masterKeyId = "MasterCellKey";

        private bool spokeToCompanion;
        private bool hasMasterKey;
        private bool companion1Freed;

        public bool IsCompanion1Freed => companion1Freed;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInventory>();
            if (chainsawClownAI == null) chainsawClownAI = FindAnyObjectByType<EnemyAI>();
        }

        private void OnEnable()
        {
            if (playerInventory != null)
            {
                playerInventory.OnInventoryChanged += CheckInventory;
            }
            if (companion1Gate != null)
            {
                companion1Gate.OnGateOpened += HandleCompanion1Freed;
            }
        }

        private void OnDisable()
        {
            if (playerInventory != null)
            {
                playerInventory.OnInventoryChanged -= CheckInventory;
            }
            if (companion1Gate != null)
            {
                companion1Gate.OnGateOpened -= HandleCompanion1Freed;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            RefreshObjective();
        }

        public void NotifySpokeToCompanion()
        {
            if (spokeToCompanion) return;
            spokeToCompanion = true;
            RefreshObjective();
        }

        private void CheckInventory()
        {
            if (!hasMasterKey && playerInventory != null && playerInventory.HasKey(masterKeyId))
            {
                hasMasterKey = true;
                RefreshObjective();
            }
        }

        private void HandleCompanion1Freed()
        {
            if (companion1Freed) return;
            companion1Freed = true;

            // Despertar al Payaso con Motosierra para cazar por el bloque de celdas
            if (chainsawClownAI == null) chainsawClownAI = FindAnyObjectByType<EnemyAI>();
            if (chainsawClownAI != null)
            {
                Vector3 alertPos = companion1Gate != null ? companion1Gate.transform.position : Vector3.zero;
                chainsawClownAI.WakeUpAndHunt(alertPos);
            }

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(0.14f, 0.45f);
            }

            RefreshObjective();
        }

        private void RefreshObjective()
        {
            if (StoryObjectiveManager.Instance == null) return;

            if (companion1Freed)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Libera a tu compañero y escapen al Sector Final (Puerta Blindada Norte)",
                    new Color(0.48f, 1.0f, 0.58f, 0.96f));
            }
            else if (hasMasterKey)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Libera a Osvaldo (Celda 01) con la Llave Maestra y escapen al Sector Final",
                    new Color(1.0f, 0.86f, 0.42f, 0.96f));
            }
            else if (spokeToCompanion)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Encuentra la Llave Maestra de las Celdas (Oficina del Guardia)",
                    new Color(0.95f, 0.88f, 0.55f, 0.95f));
            }
            else
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    "Objetivo: Explora el bloque de celdas y habla con tus compañeros",
                    new Color(0.92f, 0.94f, 0.88f, 0.90f));
            }
        }
    }
}
