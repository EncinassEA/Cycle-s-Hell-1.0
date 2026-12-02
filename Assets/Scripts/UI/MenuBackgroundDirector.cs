using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Video;

namespace CyclesHell.UI
{
    /// <summary>
    /// Director del fondo 3D vivo del Menú Principal ("SampleScene.unity"):
    /// - Evento principal del PAYASO CON MOTOSIERRA cada 12-18s:
    ///   1) Aparece inmóvil bajo la luz del porche mirando directo a la cámara (~2.2s).
    ///   2) La luz del porche/escena parpadea rápido y sufre un APAGÓN TOTAL (~0.75-1.05s) con golpe grave + chasquido eléctrico/estática VHS.
    ///   3) La luz vuelve de golpe y el Payaso desapareció sin dejar rastro.
    /// - Mantiene el evento sutil de silueta en la ventana del segundo piso sin solaparse con el Payaso.
    /// - Soporta video de fondo opcional y actualiza el reloj VHS + punto rojo REC.
    /// </summary>
    public class MenuBackgroundDirector : MonoBehaviour
    {
        [Header("Video de Fondo Opcional (dejar vacío para usar el Diorama 3D en tiempo real)")]
        public VideoClip optionalBackgroundVideo;

        [Header("Referencias del Diorama 3D")]
        [SerializeField] private GameObject diorama3DRoot;
        [SerializeField] private Light porchLight;
        [SerializeField] private Light windowBacklight;
        [SerializeField] private Transform silhouetteTransform;
        [SerializeField] private Vector3 silhouetteStartLocalPos = new Vector3(-0.65f, 0f, 0f);
        [SerializeField] private Vector3 silhouetteEndLocalPos = new Vector3(0.65f, 0f, 0f);

        [Header("Evento Principal — Payaso con Apagón de Luz")]
        [SerializeField] private Transform clownScareTransform;
        [SerializeField] private Light[] blackoutLights;
        [SerializeField] private float minClownInterval = 12f;
        [SerializeField] private float maxClownInterval = 18f;
        [SerializeField] private float clownVisibleDuration = 2.2f;
        [SerializeField] private float blackoutMinDuration = 0.72f;
        [SerializeField] private float blackoutMaxDuration = 1.08f;

        [Header("Temporización de Silueta Sutil en Ventana")]
        [SerializeField] private float minSilhouetteInterval = 18f;
        [SerializeField] private float maxSilhouetteInterval = 28f;
        [SerializeField] private float silhouetteVisibleDuration = 1.55f;

        [Header("Overlay VHS")]
        [SerializeField] private UnityEngine.UI.RawImage optionalVideoRawImage;
        [SerializeField] private UnityEngine.UI.Image vhsGlitchBar;
        [SerializeField] private UnityEngine.UI.Image recDotImage;
        [SerializeField] private TMP_Text vhsClockText;

        private float basePorchIntensity = 9.0f;
        private float baseWindowIntensity = 1.65f;
        private float[] baseBlackoutIntensities;

        private float nextSilhouetteTime;
        private float nextClownTime;
        private bool silhouetteActive;
        private bool clownEventActive;
        private float glitchBurstTimer;
        private float elapsedClockSeconds;

        private AudioSource scareAudioSource;
        private AudioClip sfxBlackoutThud;
        private AudioClip sfxPowerRestore;

        private VideoPlayer videoPlayer;
        private RenderTexture videoRT;

        private void Awake()
        {
            scareAudioSource = gameObject.AddComponent<AudioSource>();
            scareAudioSource.playOnAwake = false;
            scareAudioSource.loop = false;
            scareAudioSource.spatialBlend = 0f;

            sfxBlackoutThud = CreateBlackoutThudAndSnapClip();
            sfxPowerRestore = CreatePowerRestoreClickClip();
        }

        private void Start()
        {
            if (porchLight != null) basePorchIntensity = porchLight.intensity;
            if (silhouetteTransform != null) silhouetteTransform.gameObject.SetActive(false);
            if (clownScareTransform != null) clownScareTransform.gameObject.SetActive(false);

            if (windowBacklight != null)
            {
                baseWindowIntensity = Mathf.Max(1.2f, windowBacklight.intensity);
                windowBacklight.intensity = baseWindowIntensity;
            }

            if (blackoutLights != null && blackoutLights.Length > 0)
            {
                baseBlackoutIntensities = new float[blackoutLights.Length];
                for (int i = 0; i < blackoutLights.Length; i++)
                {
                    baseBlackoutIntensities[i] = blackoutLights[i] != null ? blackoutLights[i].intensity : 0f;
                }
            }

            if (vhsGlitchBar != null) vhsGlitchBar.enabled = false;

            SetupOptionalBackgroundVideo();

            // Primera aparición del Payaso ~9-12s tras abrir el menú, luego cada 12-18s
            nextClownTime = Time.unscaledTime + UnityEngine.Random.Range(9.0f, 12.0f);
            nextSilhouetteTime = Time.unscaledTime + UnityEngine.Random.Range(minSilhouetteInterval, maxSilhouetteInterval);
        }

        private void OnDestroy()
        {
            if (sfxBlackoutThud != null) Destroy(sfxBlackoutThud);
            if (sfxPowerRestore != null) Destroy(sfxPowerRestore);
            if (videoPlayer != null) videoPlayer.Stop();
            if (videoRT != null)
            {
                videoRT.Release();
                Destroy(videoRT);
            }
        }

        private void SetupOptionalBackgroundVideo()
        {
            bool useVideo = optionalBackgroundVideo != null && optionalVideoRawImage != null;
            if (optionalVideoRawImage != null)
            {
                optionalVideoRawImage.gameObject.SetActive(useVideo);
            }
            if (!useVideo) return;

            if (diorama3DRoot != null) diorama3DRoot.SetActive(false);

            videoRT = new RenderTexture(1920, 1080, 0);
            optionalVideoRawImage.texture = videoRT;
            optionalVideoRawImage.color = Color.white;

            videoPlayer = gameObject.AddComponent<VideoPlayer>();
            videoPlayer.clip = optionalBackgroundVideo;
            videoPlayer.isLooping = true;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.targetTexture = videoRT;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            videoPlayer.Play();
        }

        private void Update()
        {
            float t = Time.unscaledTime;

            // 1. Parpadeo irregular natural del foco del porche cuando no hay evento activo
            if (porchLight != null && !silhouetteActive && !clownEventActive)
            {
                float n = Mathf.PerlinNoise(t * 9.5f, 0.7f);
                float sputter = n < 0.22f ? 0.35f : Mathf.Lerp(0.84f, 1.06f, n);
                porchLight.intensity = basePorchIntensity * sputter;
            }

            // 2. Evento principal: Payaso mirando a cámara -> apagón total -> desaparece
            if (!clownEventActive && !silhouetteActive && clownScareTransform != null && t >= nextClownTime)
            {
                StartCoroutine(ClownBlackoutScareRoutine());
            }

            // 3. Evento secundario: silueta sutil en ventana superior
            if (!silhouetteActive && !clownEventActive && silhouetteTransform != null && t >= nextSilhouetteTime)
            {
                StartCoroutine(SilhouettePeekRoutine());
            }

            // 4. Micro-glitch VHS en pantalla
            UpdateGlitchBar(t);

            // 5. Reloj VHS vivo (NOV. 08. 2004  23:05:XX) + parpadeo punto REC
            UpdateVhsClockAndRec(t);
        }

        private IEnumerator ClownBlackoutScareRoutine()
        {
            clownEventActive = true;
            glitchBurstTimer = 0.28f;

            // FASE A (~2.2s): Payaso aparece inmóvil bajo la luz del porche mirando fijo a la cámara
            if (clownScareTransform != null)
            {
                clownScareTransform.gameObject.SetActive(true);
                if (Camera.main != null)
                {
                    Vector3 toCam = Camera.main.transform.position - clownScareTransform.position;
                    toCam.y = 0f;
                    if (toCam.sqrMagnitude > 0.05f)
                    {
                        clownScareTransform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                    }
                }
            }

            float elapsed = 0f;
            float visibleDur = Mathf.Max(1.2f, clownVisibleDuration);
            while (elapsed < visibleDur)
            {
                elapsed += Time.unscaledDeltaTime;
                if (porchLight != null)
                {
                    // Iluminación firme pero ligeramente tensa para que el Payaso se vea clarísimo
                    float tense = Mathf.Lerp(0.95f, 1.15f, Mathf.PerlinNoise(Time.unscaledTime * 16f, 0.4f));
                    porchLight.intensity = basePorchIntensity * tense;
                }
                yield return null;
            }

            // FASE B (~0.28s): Parpadeo eléctrico rápido antes del apagón
            float flickerDur = 0.28f;
            elapsed = 0f;
            glitchBurstTimer = 0.45f;
            while (elapsed < flickerDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float mult = Mathf.Sin(elapsed * 95f) > 0f ? 1.1f : 0.08f;
                SetAllBlackoutLights(mult);
                yield return null;
            }

            // FASE C (~0.75-1.05s): APAGÓN TOTAL + golpe grave seco + chasquido eléctrico/estática VHS
            SetAllBlackoutLights(0f);
            if (scareAudioSource != null && sfxBlackoutThud != null)
            {
                scareAudioSource.PlayOneShot(sfxBlackoutThud, 0.88f);
            }
            glitchBurstTimer = 0.65f;

            // Durante la oscuridad total, el Payaso desaparece sin dejar rastro
            float blackoutDur = UnityEngine.Random.Range(blackoutMinDuration, blackoutMaxDuration);
            yield return new WaitForSecondsRealtime(blackoutDur * 0.45f);
            if (clownScareTransform != null)
            {
                clownScareTransform.gameObject.SetActive(false);
            }
            yield return new WaitForSecondsRealtime(blackoutDur * 0.55f);

            // FASE D: La luz vuelve de golpe y el porche está completamente vacío
            SetAllBlackoutLights(1f);
            if (scareAudioSource != null && sfxPowerRestore != null)
            {
                scareAudioSource.PlayOneShot(sfxPowerRestore, 0.65f);
            }
            glitchBurstTimer = 0.22f;

            clownEventActive = false;
            nextClownTime = Time.unscaledTime + UnityEngine.Random.Range(minClownInterval, maxClownInterval);
            // Evitar que la silueta salga pegada al susto del Payaso
            nextSilhouetteTime = Mathf.Max(nextSilhouetteTime, Time.unscaledTime + 6.5f);
        }

        private void SetAllBlackoutLights(float mult)
        {
            if (porchLight != null) porchLight.intensity = basePorchIntensity * mult;
            if (windowBacklight != null) windowBacklight.intensity = baseWindowIntensity * mult;

            if (blackoutLights != null && baseBlackoutIntensities != null)
            {
                for (int i = 0; i < blackoutLights.Length; i++)
                {
                    if (blackoutLights[i] != null && blackoutLights[i] != porchLight && blackoutLights[i] != windowBacklight)
                    {
                        blackoutLights[i].intensity = baseBlackoutIntensities[i] * mult;
                    }
                }
            }
        }

        private IEnumerator SilhouettePeekRoutine()
        {
            silhouetteActive = true;
            glitchBurstTimer = 0.40f;

            if (silhouetteTransform != null)
            {
                silhouetteTransform.gameObject.SetActive(true);
                silhouetteTransform.localPosition = silhouetteStartLocalPos;
            }

            float elapsed = 0f;
            while (elapsed < silhouetteVisibleDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, silhouetteVisibleDuration));

                if (silhouetteTransform != null)
                {
                    float smoothU = u * u * (3f - 2f * u);
                    silhouetteTransform.localPosition = Vector3.Lerp(silhouetteStartLocalPos, silhouetteEndLocalPos, smoothU);
                }

                if (windowBacklight != null)
                {
                    float wEnv = Mathf.Sin(u * Mathf.PI);
                    windowBacklight.intensity = Mathf.Lerp(baseWindowIntensity, baseWindowIntensity * 2.1f, wEnv);
                }
                if (porchLight != null)
                {
                    float dip = Mathf.PerlinNoise(Time.unscaledTime * 32f, 2.1f) > 0.55f ? 0.30f : 0.78f;
                    porchLight.intensity = basePorchIntensity * dip;
                }

                yield return null;
            }

            if (silhouetteTransform != null) silhouetteTransform.gameObject.SetActive(false);
            if (windowBacklight != null) windowBacklight.intensity = baseWindowIntensity;
            glitchBurstTimer = 0.22f;

            silhouetteActive = false;
            nextSilhouetteTime = Time.unscaledTime + UnityEngine.Random.Range(minSilhouetteInterval, maxSilhouetteInterval);
        }

        private void UpdateGlitchBar(float t)
        {
            if (vhsGlitchBar == null) return;

            if (glitchBurstTimer > 0f)
            {
                glitchBurstTimer -= Time.unscaledDeltaTime;
            }

            bool randomMicro = Mathf.PerlinNoise(t * 7.5f, 3.8f) > 0.88f;
            bool show = glitchBurstTimer > 0f || randomMicro;
            if (vhsGlitchBar.enabled != show) vhsGlitchBar.enabled = show;

            if (show)
            {
                RectTransform rt = vhsGlitchBar.rectTransform;
                float y = Mathf.PerlinNoise(t * 14f, 1.1f);
                rt.anchorMin = new Vector2(0f, y);
                rt.anchorMax = new Vector2(1f, y);
                rt.sizeDelta = new Vector2(0f, glitchBurstTimer > 0f ? 18f : 5f);
                Color c = vhsGlitchBar.color;
                c.a = glitchBurstTimer > 0f ? 0.20f : 0.07f;
                vhsGlitchBar.color = c;
            }
        }

        private void UpdateVhsClockAndRec(float t)
        {
            if (recDotImage != null)
            {
                float blink = (Mathf.Sin(t * 4.2f) > -0.15f) ? 0.95f : 0.15f;
                Color c = recDotImage.color;
                c.a = blink;
                recDotImage.color = c;
            }

            if (vhsClockText != null)
            {
                elapsedClockSeconds += Time.unscaledDeltaTime;
                int totalSec = 23 * 3600 + 5 * 60 + 12 + Mathf.FloorToInt(elapsedClockSeconds);
                int hh = (totalSec / 3600) % 24;
                int mm = (totalSec / 60) % 60;
                int ss = totalSec % 60;
                vhsClockText.text = $"NOV. 08. 2004   {hh:D2}:{mm:D2}:{ss:D2}";
            }
        }

        private static AudioClip CreateBlackoutThudAndSnapClip()
        {
            const int sr = 22050;
            const float dur = 0.85f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 661024u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.72f + w * 0.28f;

                // Chasquido seco de disyuntor eléctrico + golpe sub-grave + ráfaga corta de estática VHS
                float snap = t < 0.045f ? Mathf.Exp(-t * 90f) * (w * 0.85f + Mathf.Sin(2f * Mathf.PI * 1680f * t) * 0.45f) : 0f;
                float thud = Mathf.Exp(-t * 4.8f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(62f, 26f, Mathf.Min(1f, t * 2.5f)) * t) * 0.90f;
                float vhsStatic = (t > 0.03f && t < 0.48f) ? Mathf.Exp(-(t - 0.03f) * 5.5f) * (w * 0.25f + lp * 0.35f) : 0f;
                data[i] = Mathf.Clamp(snap + thud + vhsStatic, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("SFX_MenuBlackoutThudSnap", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip CreatePowerRestoreClickClip()
        {
            const int sr = 22050;
            const float dur = 0.28f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 33991u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float click = Mathf.Exp(-t * 68f) * (w * 0.58f + Mathf.Sin(2f * Mathf.PI * 1120f * t) * 0.42f);
                float buzz = Mathf.Exp(-t * 10f) * Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.24f;
                data[i] = Mathf.Clamp(click + buzz, -0.92f, 0.92f);
            }
            AudioClip c = AudioClip.Create("SFX_MenuPowerRestore", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
