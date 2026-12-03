using System.Collections;
using UnityEngine;
using CyclesHell.Audio;
using CyclesHell.AI;
using CyclesHell.Camcorder;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Evento de susto (Jumpscare) de un solo uso:
    /// Dispara stinger fuerte, apagón/parpadeo breve de luces cercanas, sacudida brusca de cámara,
    /// interferencia VHS en el HUD y aparición fugaz (~0.5s) de una sombra que desaparece al instante.
    /// </summary>
    public class JumpscareTrigger : MonoBehaviour
    {
        [Header("Configuración")]
        [SerializeField] private bool triggerOnEnter = true;
        [SerializeField] private float apparitionDuration = 0.50f;
        [SerializeField] private float lightBlackoutDuration = 0.65f;
        [SerializeField] private float shakeIntensity = 0.30f;
        [SerializeField] private float shakeDuration = 0.55f;
        [SerializeField] private float vhsGlitchDuration = 0.70f;

        [Header("Efectos Adicionales Opcionales")]
        [SerializeField] private bool moveApparitionAcross = false;
        [SerializeField] private Vector3 apparitionMoveOffset = Vector3.zero;
        [SerializeField] private bool playMetalSlamSound = false;

        [Header("Referencias de Escena")]
        [SerializeField] private GameObject apparitionVisual;
        [SerializeField] private Light[] nearbyLights;
        [SerializeField] private EnemyProximityFX proximityFX;

        private bool hasTriggered;
        private AudioSource localAudioSource;
        private AudioClip metalSlamClip;

        private void Awake()
        {
            if (apparitionVisual != null)
            {
                apparitionVisual.SetActive(false);
            }

            if (proximityFX == null)
            {
                proximityFX = FindAnyObjectByType<EnemyProximityFX>();
            }

            if (playMetalSlamSound)
            {
                localAudioSource = gameObject.AddComponent<AudioSource>();
                localAudioSource.playOnAwake = false;
                localAudioSource.loop = false;
                localAudioSource.spatialBlend = 0.35f;
                metalSlamClip = CreateMetalGrateSlamClip();
            }
        }

        private void OnDestroy()
        {
            if (metalSlamClip != null) Destroy(metalSlamClip);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!triggerOnEnter || hasTriggered) return;
            if (other.CompareTag("Player"))
            {
                TriggerScare();
            }
        }

        public void TriggerScare()
        {
            if (hasTriggered) return;
            hasTriggered = true;
            StartCoroutine(ScareRoutine());
        }

        private IEnumerator ScareRoutine()
        {
            if (HorrorAudioManager.Instance != null)
            {
                HorrorAudioManager.Instance.PlayJumpscareStinger();
            }

            if (DynamicHorrorAudio.Instance != null)
            {
                DynamicHorrorAudio.Instance.PlayIntenseScream(0.95f);
            }

            if (playMetalSlamSound && localAudioSource != null && metalSlamClip != null)
            {
                localAudioSource.PlayOneShot(metalSlamClip, 0.95f);
            }

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(shakeIntensity, shakeDuration);
            }

            if (proximityFX == null) proximityFX = FindAnyObjectByType<EnemyProximityFX>();
            if (proximityFX != null)
            {
                proximityFX.TriggerJumpscareGlitch(vhsGlitchDuration);
            }

            // Mostrar aparición fugaz (estática hacia el jugador o cruzando el túnel)
            Vector3 appStartPos = Vector3.zero;
            if (apparitionVisual != null)
            {
                appStartPos = apparitionVisual.transform.position;
                if (moveApparitionAcross && apparitionMoveOffset.sqrMagnitude > 0.01f)
                {
                    apparitionVisual.transform.rotation = Quaternion.LookRotation(apparitionMoveOffset.normalized, Vector3.up);
                }
                else
                {
                    GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
                    if (playerGo != null)
                    {
                        Vector3 lookPos = playerGo.transform.position;
                        lookPos.y = apparitionVisual.transform.position.y;
                        apparitionVisual.transform.LookAt(lookPos);
                    }
                }
                apparitionVisual.SetActive(true);
            }

            // Apagón breve de luces cercanas
            bool[] prevStates = null;
            if (nearbyLights != null && nearbyLights.Length > 0)
            {
                prevStates = new bool[nearbyLights.Length];
                for (int i = 0; i < nearbyLights.Length; i++)
                {
                    if (nearbyLights[i] != null)
                    {
                        prevStates[i] = nearbyLights[i].enabled;
                        nearbyLights[i].enabled = false;
                    }
                }
            }

            if (apparitionVisual != null && moveApparitionAcross && apparitionMoveOffset.sqrMagnitude > 0.01f)
            {
                float t = 0f;
                while (t < apparitionDuration)
                {
                    t += Time.deltaTime;
                    float norm = Mathf.Clamp01(t / Mathf.Max(0.05f, apparitionDuration));
                    Vector3 pos = Vector3.Lerp(appStartPos, appStartPos + apparitionMoveOffset, norm);
                    pos.y += Mathf.Abs(Mathf.Sin(norm * Mathf.PI * 5f)) * 0.06f;
                    apparitionVisual.transform.position = pos;
                    yield return null;
                }
            }
            else
            {
                yield return new WaitForSeconds(apparitionDuration);
            }

            if (apparitionVisual != null)
            {
                apparitionVisual.SetActive(false);
            }

            float remainingLightTime = Mathf.Max(0f, lightBlackoutDuration - apparitionDuration);
            if (remainingLightTime > 0f)
            {
                yield return new WaitForSeconds(remainingLightTime);
            }

            if (nearbyLights != null && prevStates != null)
            {
                for (int i = 0; i < nearbyLights.Length; i++)
                {
                    if (nearbyLights[i] != null)
                    {
                        nearbyLights[i].enabled = prevStates[i];
                    }
                }
            }
        }

        private static AudioClip CreateMetalGrateSlamClip()
        {
            const int sr = 22050;
            const float dur = 1.05f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 718293u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float impact = Mathf.Exp(-t * 15f) * (Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.85f + w * 0.65f);
                float clang = Mathf.Exp(-t * 4.5f) * (
                    Mathf.Sin(2f * Mathf.PI * 312f * t) * 0.35f +
                    Mathf.Sin(2f * Mathf.PI * 468f * t) * 0.28f +
                    Mathf.Sin(2f * Mathf.PI * 742f * t) * 0.18f);
                data[i] = Mathf.Clamp(impact + clang, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("SFX_MetalGrateSlam", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
