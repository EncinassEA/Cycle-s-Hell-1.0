using System;
using TMPro;
using UnityEngine;
using CyclesHell.Audio;
using CyclesHell.Camcorder;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Gestor de progresión del Nivel 3 ("Nivel_03_Tuneles.unity"):
    /// Controla la recolección e instalación de 3 fusibles industriales en los tableros eléctricos,
    /// actualiza el objetivo principal en el HUD (vía StoryObjectiveManager) y activa el Elevador de Carga
    /// al completar 3/3 fusibles.
    /// </summary>
    public class TunnelPowerManager : MonoBehaviour
    {
        public static TunnelPowerManager Instance { get; private set; }

        [Header("Progresión de Fusibles")]
        [SerializeField] private int requiredFuses = 3;
        [SerializeField] private string objectiveFormat = "Objetivo: Restaura la energía del Elevador: busca e instala los fusibles ({0}/{1})";
        [SerializeField] private string objectiveWithHeldFormat = "Objetivo: Restaura la energía del Elevador: busca e instala los fusibles ({0}/{1}) — [Fusibles en mano: {2}]";
        [SerializeField] private string powerRestoredObjective = "Objetivo: Energía restaurada. Escapa por el Elevador de Carga";

        [Header("Textos de Victoria (si nextSceneName está vacío)")]
        [SerializeField] private string victoryTitle = "NIVEL 3 COMPLETADO — CONTINUARÁ";
        [SerializeField] private string victorySubtitle = "CINTA #03 GUARDADA — EL ELEVADOR DE CARGA HA RESTAURADO ENERGÍA. ESCAPASTE DE LOS TÚNELES DE CONTENCIÓN.";

        [Header("Luces y Audio al Restaurar Energía")]
        [SerializeField] private Light[] elevatorPowerLights;
        [SerializeField] private Renderer[] elevatorIndicatorRenderers;
        [SerializeField] private Color elevatorOnlineColor = new Color(0.18f, 1.5f, 0.40f, 1f);

        private int fusesCarried;
        private int fusesInstalled;
        private AudioSource sfxSource;
        private AudioClip fusePickupClip;
        private AudioClip powerRestoredAlarmClip;

        public int RequiredFuses => requiredFuses;
        public int FusesCarried => fusesCarried;
        public int FusesInstalled => fusesInstalled;
        public bool IsPowerRestored => fusesInstalled >= requiredFuses;

        public event Action<int, int> OnPowerProgressChanged;
        public event Action OnPowerRestored;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;

            fusePickupClip = CreateFusePickupClip();
            powerRestoredAlarmClip = CreatePowerRestoredAlarmClip();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (fusePickupClip != null) Destroy(fusePickupClip);
            if (powerRestoredAlarmClip != null) Destroy(powerRestoredAlarmClip);
        }

        private void Start()
        {
            ConfigureVictoryScreenText();
            SetElevatorLightsState(false);
            RefreshObjectiveHud();
        }

        public void CollectFuse()
        {
            fusesCarried++;
            if (sfxSource != null && fusePickupClip != null)
            {
                sfxSource.PlayOneShot(fusePickupClip, 0.72f);
            }
            RefreshObjectiveHud();
            OnPowerProgressChanged?.Invoke(fusesInstalled, requiredFuses);
        }

        public bool TryConsumeCarriedFuse()
        {
            if (fusesCarried <= 0) return false;
            fusesCarried--;
            fusesInstalled++;

            RefreshObjectiveHud();
            OnPowerProgressChanged?.Invoke(fusesInstalled, requiredFuses);

            if (IsPowerRestored)
            {
                HandleAllFusesInstalled();
            }

            return true;
        }

        private void HandleAllFusesInstalled()
        {
            SetElevatorLightsState(true);

            if (sfxSource != null && powerRestoredAlarmClip != null)
            {
                sfxSource.PlayOneShot(powerRestoredAlarmClip, 0.85f);
            }

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(0.14f, 0.45f);
            }

            RefreshObjectiveHud();
            OnPowerRestored?.Invoke();
        }

        private void SetElevatorLightsState(bool online)
        {
            if (elevatorPowerLights != null)
            {
                for (int i = 0; i < elevatorPowerLights.Length; i++)
                {
                    if (elevatorPowerLights[i] != null)
                    {
                        elevatorPowerLights[i].enabled = online;
                    }
                }
            }

            if (elevatorIndicatorRenderers != null)
            {
                Color c = online ? elevatorOnlineColor : new Color(1.25f, 0.14f, 0.12f, 1f);
                for (int i = 0; i < elevatorIndicatorRenderers.Length; i++)
                {
                    Renderer r = elevatorIndicatorRenderers[i];
                    if (r == null) continue;
                    Material mat = r.material;
                    if (mat != null)
                    {
                        mat.SetColor("_BaseColor", c);
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", c * 1.6f);
                    }
                }
            }
        }

        public void ConfigureVictoryScreenText()
        {
            GameObject titleGo = GameObject.Find("VictoryTitleText");
            if (titleGo != null)
            {
                TMP_Text t = titleGo.GetComponent<TMP_Text>();
                if (t != null) t.text = victoryTitle;
            }

            GameObject subGo = GameObject.Find("VictorySubText");
            if (subGo != null)
            {
                TMP_Text s = subGo.GetComponent<TMP_Text>();
                if (s != null) s.text = victorySubtitle;
            }
        }

        private void RefreshObjectiveHud()
        {
            if (StoryObjectiveManager.Instance == null) return;

            if (IsPowerRestored)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    powerRestoredObjective,
                    new Color(0.42f, 1.0f, 0.56f, 0.96f));
            }
            else if (fusesCarried > 0)
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    string.Format(objectiveWithHeldFormat, fusesInstalled, requiredFuses, fusesCarried),
                    new Color(1.0f, 0.86f, 0.42f, 0.96f));
            }
            else
            {
                StoryObjectiveManager.Instance.SetCustomObjectiveOverride(
                    string.Format(objectiveFormat, fusesInstalled, requiredFuses),
                    new Color(0.92f, 0.95f, 0.90f, 0.90f));
            }
        }

        private static AudioClip CreateFusePickupClip()
        {
            const int sr = 22050;
            const float dur = 0.35f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 334455u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float clink = Mathf.Exp(-t * 28f) * (Mathf.Sin(2f * Mathf.PI * 860f * t) * 0.45f + w * 0.35f);
                float chime = Mathf.Exp(-t * 9f) * Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.30f;
                data[i] = Mathf.Clamp(clink + chime, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("SFX_FusePickup", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreatePowerRestoredAlarmClip()
        {
            const int sr = 22050;
            const float dur = 2.4f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                // Subida de turbina + 3 pitidos industriales de energía restaurada
                float spinFreq = Mathf.Lerp(55f, 185f, Mathf.Clamp01(t / 1.4f));
                float turbine = Mathf.Sin(2f * Mathf.PI * spinFreq * t) * 0.32f * Mathf.Exp(-t * 0.65f);
                float beepCycle = t % 0.55f;
                float beepEnv = (t > 0.35f && t < 2.1f && beepCycle < 0.24f) ? 1f : 0f;
                float alarm = (Mathf.Sin(2f * Mathf.PI * 660f * t) * 0.34f + Mathf.Sin(2f * Mathf.PI * 990f * t) * 0.16f) * beepEnv;
                data[i] = Mathf.Clamp(turbine + alarm, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("SFX_ElevatorPowerRestored", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
