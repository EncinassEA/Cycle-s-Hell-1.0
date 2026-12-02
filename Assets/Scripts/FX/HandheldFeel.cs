using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using CyclesHell.Camcorder;
using CyclesHell.Player;
using CyclesHell.Survival;

namespace CyclesHell.FX
{
    /// <summary>
    /// Cámara en mano found-footage 2004 y tensión fisiológica por vida baja (< 40%).
    /// - Suma balanceo sutil de cámara al respirar, caminar y correr a través de CameraShake.SetHandheldOffset
    ///   (sin pelearse con FirstPersonController ni sobrescribir sacudidas de CameraShake).
    /// - Por debajo de 40% de vida: pulsa Vignette oscuro/rojizo en el URP Global Volume (clon de runtime),
    ///   reproduce latido + respiración agitada 2D procedural y agrega ligera interferencia VHS hasta curarse con [H].
    /// </summary>
    public class HandheldFeel : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private FirstPersonController playerController;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private Volume baseVolume;
        [SerializeField] private UnityEngine.UI.Image vhsGlitchBar;

        [Header("Balanceo Cámara en Mano")]
        [SerializeField] private float idleSwayAmplitude = 0.005f;
        [SerializeField] private float idleRollDegrees = 0.25f;
        [SerializeField] private float walkSwayPos = 0.014f;
        [SerializeField] private float walkRollDegrees = 0.85f;
        [SerializeField] private float sprintSwayPos = 0.028f;
        [SerializeField] private float sprintRollDegrees = 1.85f;

        [Header("Tensión por Vida Baja (< 40%)")]
        [SerializeField] private float lowHealthThreshold = 0.40f;
        [SerializeField] private float maxExtraVignette = 0.24f;
        [SerializeField] private Color lowHealthVignetteColor = new Color(0.32f, 0.03f, 0.03f, 1f);
        [SerializeField] private float maxHeartbeatVolume = 0.42f;

        private Vignette runtimeVignette;
        private float baseVignetteIntensity = 0.30f;
        private Color baseVignetteColor = Color.black;

        private AudioSource lowHealthAudio;
        private AudioClip heartbeatBreathClip;
        private float moveBlend;
        private float sprintBlend;
        private float lowHealthBlend;

        private void Awake()
        {
            if (playerController == null) playerController = GetComponent<FirstPersonController>();
            if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();

            lowHealthAudio = gameObject.AddComponent<AudioSource>();
            lowHealthAudio.loop = true;
            lowHealthAudio.playOnAwake = false;
            lowHealthAudio.spatialBlend = 0f;
            lowHealthAudio.volume = 0f;
            heartbeatBreathClip = CreateHeartbeatAndBreathClip();
            lowHealthAudio.clip = heartbeatBreathClip;
        }

        private void Start()
        {
            if (baseVolume == null)
            {
                GameObject v = GameObject.Find("Base_GlobalVolume");
                if (v != null) baseVolume = v.GetComponent<Volume>();
            }
            if (vhsGlitchBar == null)
            {
                GameObject g = GameObject.Find("VHS_GlitchBar");
                if (g != null) vhsGlitchBar = g.GetComponent<UnityEngine.UI.Image>();
            }

            // Modificar .profile (instancia de runtime) con overrideState = true según urp-postprocessing
            if (baseVolume != null && baseVolume.profile != null)
            {
                if (!baseVolume.profile.TryGet(out runtimeVignette))
                {
                    runtimeVignette = baseVolume.profile.Add<Vignette>(true);
                    runtimeVignette.intensity.value = 0.28f;
                    runtimeVignette.smoothness.value = 0.42f;
                    runtimeVignette.color.value = Color.black;
                }
                runtimeVignette.intensity.overrideState = true;
                runtimeVignette.color.overrideState = true;
                baseVignetteIntensity = runtimeVignette.intensity.value;
                baseVignetteColor = runtimeVignette.color.value;
            }
        }

        private void OnDestroy()
        {
            if (heartbeatBreathClip != null) Destroy(heartbeatBreathClip);
            if (CameraShake.Instance != null) CameraShake.Instance.SetHandheldOffset(Vector3.zero, Vector3.zero);
        }

        private void Update()
        {
            bool pausedOrDead = Time.timeScale <= 0.001f || (playerHealth != null && playerHealth.IsDead);
            float dt = Time.deltaTime;

            UpdateHandheldCamera(pausedOrDead, dt);
            UpdateLowHealthTension(pausedOrDead, dt);
        }

        private void UpdateHandheldCamera(bool pausedOrDead, float dt)
        {
            if (CameraShake.Instance == null) return;

            if (pausedOrDead || (playerController != null && playerController.IsInputPaused))
            {
                CameraShake.Instance.SetHandheldOffset(Vector3.zero, Vector3.zero);
                return;
            }

            bool isMoving = playerController != null && playerController.IsMoving;
            bool isSprinting = playerController != null && playerController.IsSprinting;

            moveBlend = Mathf.Lerp(moveBlend, isMoving ? 1f : 0f, 1f - Mathf.Exp(-8f * dt));
            sprintBlend = Mathf.Lerp(sprintBlend, isSprinting ? 1f : 0f, 1f - Mathf.Exp(-7f * dt));

            float t = Time.time;
            float freq = Mathf.Lerp(1.6f, Mathf.Lerp(6.2f, 9.8f, sprintBlend), moveBlend);
            float posAmp = Mathf.Lerp(idleSwayAmplitude, Mathf.Lerp(walkSwayPos, sprintSwayPos, sprintBlend), moveBlend);
            float rollAmp = Mathf.Lerp(idleRollDegrees, Mathf.Lerp(walkRollDegrees, sprintRollDegrees, sprintBlend), moveBlend);

            // Micro-inestabilidad orgánica de cámara en mano VHS
            float ox = Mathf.Sin(t * freq * 0.5f) * posAmp + (Mathf.PerlinNoise(t * 1.9f, 0.3f) - 0.5f) * 0.008f;
            float oy = Mathf.Abs(Mathf.Cos(t * freq * 0.5f)) * (posAmp * 0.75f) + (Mathf.PerlinNoise(0.7f, t * 1.6f) - 0.5f) * 0.008f;
            float roll = Mathf.Sin(t * freq * 0.5f + 0.6f) * rollAmp;
            float pitch = Mathf.Cos(t * freq) * (rollAmp * 0.32f);

            CameraShake.Instance.SetHandheldOffset(new Vector3(ox, oy, 0f), new Vector3(pitch, 0f, roll));
        }

        private void UpdateLowHealthTension(bool pausedOrDead, float dt)
        {
            float targetSeverity = 0f;
            if (!pausedOrDead && playerHealth != null && playerHealth.HealthNormalized < lowHealthThreshold)
            {
                targetSeverity = 1f - Mathf.Clamp01(playerHealth.HealthNormalized / Mathf.Max(0.01f, lowHealthThreshold));
                targetSeverity = Mathf.Lerp(0.30f, 1.0f, targetSeverity);
            }

            lowHealthBlend = Mathf.Lerp(lowHealthBlend, targetSeverity, 1f - Mathf.Exp(-4.5f * dt));
            if (lowHealthBlend < 0.005f && targetSeverity <= 0f) lowHealthBlend = 0f;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(4.2f, 7.6f, lowHealthBlend));

            // 1. Vignette oscuro/rojizo pulsante en URP
            if (runtimeVignette != null)
            {
                runtimeVignette.intensity.value = Mathf.Clamp01(
                    baseVignetteIntensity + lowHealthBlend * maxExtraVignette * (0.65f + 0.35f * pulse));
                runtimeVignette.color.value = Color.Lerp(baseVignetteColor, lowHealthVignetteColor, lowHealthBlend * 0.85f);
            }

            // 2. Audio 2D sutil de latido + respiración agitada
            if (lowHealthAudio != null)
            {
                if (pausedOrDead || lowHealthBlend <= 0.01f)
                {
                    lowHealthAudio.volume = 0f;
                    if (lowHealthAudio.isPlaying && pausedOrDead) lowHealthAudio.Pause();
                }
                else
                {
                    if (!lowHealthAudio.isPlaying) lowHealthAudio.Play();
                    lowHealthAudio.volume = lowHealthBlend * maxHeartbeatVolume;
                    lowHealthAudio.pitch = Mathf.Lerp(0.95f, 1.28f, lowHealthBlend);
                }
            }

            // 3. Ligero pulso de interferencia VHS cuando vida < 40%
            if (vhsGlitchBar != null && !pausedOrDead && lowHealthBlend > 0.15f)
            {
                float n = Mathf.PerlinNoise(Time.time * 14f, 3.1f);
                if (n > 0.78f && !vhsGlitchBar.enabled)
                {
                    vhsGlitchBar.enabled = true;
                    RectTransform rt = vhsGlitchBar.rectTransform;
                    float y = Mathf.PerlinNoise(Time.time * 8f, 4.7f);
                    rt.anchorMin = new Vector2(0f, y);
                    rt.anchorMax = new Vector2(1f, y);
                    rt.sizeDelta = new Vector2(0f, Mathf.Lerp(3f, 10f, lowHealthBlend));
                    Color c = vhsGlitchBar.color;
                    c.a = Mathf.Lerp(0.05f, 0.16f, lowHealthBlend);
                    vhsGlitchBar.color = c;
                }
            }
        }

        private static AudioClip CreateHeartbeatAndBreathClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 718293u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float beat = t % 1.0f;

                float lub = Mathf.Sin(2f * Mathf.PI * 50f * t) * Mathf.Exp(-Mathf.Pow((beat - 0.10f) / 0.042f, 2f)) * 0.72f;
                float dub = Mathf.Sin(2f * Mathf.PI * 40f * t) * Mathf.Exp(-Mathf.Pow((beat - 0.27f) / 0.050f, 2f)) * 0.50f;

                // Respiración agitada filtrada (inhalación/exhalación suave cada 1.0s)
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.88f + w * 0.12f;
                float breathEnv = Mathf.Exp(-Mathf.Pow((beat - 0.62f) / 0.18f, 2f));
                float breath = lp * breathEnv * 0.36f;

                data[i] = Mathf.Clamp(lub + dub + breath, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("Procedural_LowHealthHeartbeatBreath", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
