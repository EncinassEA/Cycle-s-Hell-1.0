using System.Collections;
using UnityEngine;
using CyclesHell.AI;
using CyclesHell.Camcorder;
using CyclesHell.FX;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Tablero / Caja Eléctrica de sector en "Nivel_03_Tuneles.unity".
    /// Al instalar un fusible con [E]:
    /// - Enciende su LED verde y muestra el fusible colocado.
    /// - Enciende las luces industriales del sector.
    /// - Activa un zumbido eléctrico 3D continuo + chispazo inicial.
    /// - Genera ruido industrial que atrae a Entidad_09 a investigar la zona.
    /// </summary>
    public class ElectricalPanelInteractable : MonoBehaviour, IInteractable
    {
        [Header("Identidad del Sector")]
        [SerializeField] private string sectorName = "Sector";

        [Header("Visuales del Tablero")]
        [SerializeField] private Renderer statusLedRenderer;
        [SerializeField] private Light statusPointLight;
        [SerializeField] private GameObject installedFuseVisual;
        [SerializeField] private Color unpoweredColor = new Color(1.3f, 0.22f, 0.08f, 1f);
        [SerializeField] private Color poweredColor = new Color(0.18f, 1.45f, 0.38f, 1f);

        [Header("Luces del Sector que se Encienden")]
        [SerializeField] private Light[] sectorLights;
        [SerializeField] private Renderer[] sectorLampRenderers;
        [SerializeField] private Color sectorLampOnEmission = new Color(0.85f, 0.94f, 0.88f, 1f);

        [Header("Ruido e IA")]
        [SerializeField] private float noiseAlertRadius = 55f;
        [SerializeField] private EnemyAI enemyToAlert;

        [Header("VFX Chispas Físicas al Instalar Fusible")]
        [SerializeField] private ParticleSystem installSparksVfx;
        [SerializeField] private Light sparkFlashLight;
        [SerializeField] private float sparkFlashPeakIntensity = 7.5f;

        private bool isPowered;
        private AudioSource humAudioSource;
        private AudioSource burstAudioSource;
        private AudioClip humClip;
        private AudioClip breakerClunkClip;

        public bool IsPowered => isPowered;

        private void Awake()
        {
            if (enemyToAlert == null)
            {
                enemyToAlert = FindAnyObjectByType<EnemyAI>();
            }

            humAudioSource = gameObject.AddComponent<AudioSource>();
            humAudioSource.loop = true;
            humAudioSource.playOnAwake = false;
            humAudioSource.spatialBlend = 1f;
            humAudioSource.minDistance = 2.5f;
            humAudioSource.maxDistance = 22f;
            humAudioSource.volume = 0.48f;
            humClip = CreateElectricalHumClip();
            humAudioSource.clip = humClip;

            burstAudioSource = gameObject.AddComponent<AudioSource>();
            burstAudioSource.loop = false;
            burstAudioSource.playOnAwake = false;
            burstAudioSource.spatialBlend = 0.4f;
            burstAudioSource.minDistance = 4f;
            burstAudioSource.maxDistance = 35f;
            breakerClunkClip = CreateBreakerEngageClip();
        }

        private void OnDestroy()
        {
            if (humClip != null) Destroy(humClip);
            if (breakerClunkClip != null) Destroy(breakerClunkClip);
        }

        private void Start()
        {
            ApplyVisualState(powered: false);
        }

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            if (isPowered)
            {
                return $"Tablero {sectorName}: ENERGÍA ACTIVA";
            }

            bool hasFuse = TunnelPowerManager.Instance != null && TunnelPowerManager.Instance.FusesCarried > 0;
            return hasFuse
                ? $"[E] Instalar Fusible en Tablero ({sectorName})"
                : $"[E] Tablero {sectorName} — Falta Fusible Industrial";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isPowered;

        public void Interact(PlayerInteraction interactor)
        {
            if (isPowered || interactor == null) return;

            if (TunnelPowerManager.Instance == null || !TunnelPowerManager.Instance.TryConsumeCarriedFuse())
            {
                interactor.ShowStatusMessage($"Necesitas un Fusible Industrial para activar el tablero de {sectorName}.");
                return;
            }

            isPowered = true;
            ApplyVisualState(powered: true);

            if (burstAudioSource != null && breakerClunkClip != null)
            {
                burstAudioSource.PlayOneShot(breakerClunkClip, 0.92f);
            }

            if (humAudioSource != null && !humAudioSource.isPlaying)
            {
                humAudioSource.Play();
            }

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(0.10f, 0.28f);
            }

            TriggerInstallSparksAndFlash();

            // Atraer a Entidad_09 por el fuerte ruido del tablero eléctrico encendiéndose
            if (enemyToAlert == null) enemyToAlert = FindAnyObjectByType<EnemyAI>();
            if (enemyToAlert != null)
            {
                enemyToAlert.InvestigateNoise(transform.position, noiseAlertRadius);
            }

            int installed = TunnelPowerManager.Instance.FusesInstalled;
            int total = TunnelPowerManager.Instance.RequiredFuses;
            if (installed >= total)
            {
                interactor.ShowStatusMessage($"¡Energía restaurada ({installed}/{total})! ¡El estruendo atrajo algo — corre al Elevador de Carga!");
            }
            else
            {
                interactor.ShowStatusMessage($"Fusible instalado en {sectorName} ({installed}/{total}) — ¡El zumbido eléctrico atrajo a la entidad!");
            }
        }

        private void TriggerInstallSparksAndFlash()
        {
            if (installSparksVfx != null)
            {
                installSparksVfx.Play(true);
            }

            if (sparkFlashLight != null && gameObject.activeInHierarchy)
            {
                StartCoroutine(SparkFlashRoutine());
            }
        }

        private IEnumerator SparkFlashRoutine()
        {
            sparkFlashLight.enabled = true;
            float dur = 0.42f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = 1f - Mathf.Clamp01(t / dur);
                float flick = Mathf.PerlinNoise(Time.time * 55f, 0.4f) > 0.28f ? 1f : 0.25f;
                sparkFlashLight.intensity = sparkFlashPeakIntensity * u * u * flick;
                yield return null;
            }
            sparkFlashLight.intensity = 0f;
            sparkFlashLight.enabled = false;
        }

        private void ApplyVisualState(bool powered)
        {
            Color ledCol = powered ? poweredColor : unpoweredColor;

            if (statusLedRenderer != null)
            {
                Material mat = statusLedRenderer.material;
                if (mat != null)
                {
                    mat.SetColor("_BaseColor", ledCol);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", ledCol * 1.7f);
                }
            }

            if (statusPointLight != null)
            {
                statusPointLight.color = powered ? new Color(0.25f, 1.0f, 0.42f) : new Color(1.0f, 0.25f, 0.12f);
                statusPointLight.intensity = powered ? 2.1f : 1.0f;
            }

            if (installedFuseVisual != null)
            {
                installedFuseVisual.SetActive(powered);
            }

            if (sectorLights != null)
            {
                for (int i = 0; i < sectorLights.Length; i++)
                {
                    if (sectorLights[i] != null)
                    {
                        sectorLights[i].enabled = powered;
                    }
                }
            }

            if (sectorLampRenderers != null)
            {
                for (int i = 0; i < sectorLampRenderers.Length; i++)
                {
                    Renderer r = sectorLampRenderers[i];
                    if (r == null) continue;
                    Material mat = r.material;
                    if (mat != null)
                    {
                        if (powered)
                        {
                            mat.EnableKeyword("_EMISSION");
                            mat.SetColor("_EmissionColor", sectorLampOnEmission * 1.4f);
                        }
                        else
                        {
                            mat.SetColor("_EmissionColor", Color.black);
                        }
                    }
                }
            }
        }

        private static AudioClip CreateElectricalHumClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float val = Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.45f +
                            Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.28f +
                            Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.14f +
                            Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.06f;
                data[i] = Mathf.Clamp(val * 0.7f, -0.85f, 0.85f);
            }
            AudioClip c = AudioClip.Create("SFX_ElectricalPanelHum", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreateBreakerEngageClip()
        {
            const int sr = 22050;
            const float dur = 0.95f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 889977u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float clunk = Mathf.Exp(-t * 18f) * (Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.80f + w * 0.55f);
                float spark = (t > 0.06f && t < 0.45f) ? Mathf.Exp(-(t - 0.06f) * 9f) * w * 0.55f : 0f;
                float surge = Mathf.Exp(-t * 2.8f) * (Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.20f);
                data[i] = Mathf.Clamp(clunk + spark + surge, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("SFX_BreakerEngageNoise", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
