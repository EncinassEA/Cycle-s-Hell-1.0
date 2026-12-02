using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Video;

namespace CyclesHell.UI
{
    /// <summary>
    /// Director del fondo 3D vivo del Menú Principal:
    /// - Gestiona el evento sutil de silueta en la ventana del segundo piso cada 14-22s (~1.5s de aparición)
    ///   sincronizado con un parpadeo del foco del porche y micro-glitch VHS (tensión psicológica, sin screamer).
    /// - Soporta video de fondo opcional (arrastrar .mp4 en optionalBackgroundVideo) detrás del filtro VHS y botones.
    /// - Actualiza el reloj VHS en vivo ("NOV. 08. 2004  23:05:XX") y el punto rojo REC parpadeante.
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

        [Header("Temporización de Silueta Sutil")]
        [SerializeField] private float minSilhouetteInterval = 14f;
        [SerializeField] private float maxSilhouetteInterval = 22f;
        [SerializeField] private float silhouetteVisibleDuration = 1.55f;

        [Header("Overlay VHS")]
        [SerializeField] private UnityEngine.UI.RawImage optionalVideoRawImage;
        [SerializeField] private UnityEngine.UI.Image vhsGlitchBar;
        [SerializeField] private UnityEngine.UI.Image recDotImage;
        [SerializeField] private TMP_Text vhsClockText;

        private float basePorchIntensity = 9.0f;
        private float baseWindowIntensity = 1.65f;
        private float nextSilhouetteTime;
        private bool silhouetteActive;
        private float glitchBurstTimer;
        private float elapsedClockSeconds;

        private VideoPlayer videoPlayer;
        private RenderTexture videoRT;

        private void Start()
        {
            if (porchLight != null) basePorchIntensity = porchLight.intensity;
            if (silhouetteTransform != null) silhouetteTransform.gameObject.SetActive(false);
            if (windowBacklight != null)
            {
                baseWindowIntensity = Mathf.Max(1.2f, windowBacklight.intensity);
                windowBacklight.intensity = baseWindowIntensity;
            }
            if (vhsGlitchBar != null) vhsGlitchBar.enabled = false;

            SetupOptionalBackgroundVideo();
            nextSilhouetteTime = Time.unscaledTime + UnityEngine.Random.Range(minSilhouetteInterval, maxSilhouetteInterval);
        }

        private void OnDestroy()
        {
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

            // 1. Parpadeo irregular natural del foco del porche
            if (porchLight != null && !silhouetteActive)
            {
                float n = Mathf.PerlinNoise(t * 9.5f, 0.7f);
                float sputter = n < 0.22f ? 0.32f : Mathf.Lerp(0.82f, 1.08f, n);
                porchLight.intensity = basePorchIntensity * sputter;
            }

            // 2. Disparar aparición sutil de la silueta en ventana cada 14-22s
            if (!silhouetteActive && silhouetteTransform != null && t >= nextSilhouetteTime)
            {
                StartCoroutine(SilhouettePeekRoutine());
            }

            // 3. Micro-glitch VHS en pantalla
            UpdateGlitchBar(t);

            // 4. Reloj VHS vivo (NOV. 08. 2004  23:05:XX) + parpadeo punto REC
            UpdateVhsClockAndRec(t);
        }

        private IEnumerator SilhouettePeekRoutine()
        {
            silhouetteActive = true;
            glitchBurstTimer = 0.45f;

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

                // Ventana se ilumina tenuemente detrás para recortar la silueta mientras el porche baja/parpadea
                if (windowBacklight != null)
                {
                    float wEnv = Mathf.Sin(u * Mathf.PI);
                    windowBacklight.intensity = Mathf.Lerp(baseWindowIntensity, baseWindowIntensity * 2.2f, wEnv);
                }
                if (porchLight != null)
                {
                    float dip = Mathf.PerlinNoise(Time.unscaledTime * 32f, 2.1f) > 0.55f ? 0.28f : 0.76f;
                    porchLight.intensity = basePorchIntensity * dip;
                }

                yield return null;
            }

            if (silhouetteTransform != null) silhouetteTransform.gameObject.SetActive(false);
            if (windowBacklight != null) windowBacklight.intensity = baseWindowIntensity;
            glitchBurstTimer = 0.25f;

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

            bool randomMicro = Mathf.PerlinNoise(t * 7.5f, 3.8f) > 0.87f;
            bool show = glitchBurstTimer > 0f || randomMicro;
            if (vhsGlitchBar.enabled != show) vhsGlitchBar.enabled = show;

            if (show)
            {
                RectTransform rt = vhsGlitchBar.rectTransform;
                float y = Mathf.PerlinNoise(t * 14f, 1.1f);
                rt.anchorMin = new Vector2(0f, y);
                rt.anchorMax = new Vector2(1f, y);
                rt.sizeDelta = new Vector2(0f, glitchBurstTimer > 0f ? 14f : 5f);
                Color c = vhsGlitchBar.color;
                c.a = glitchBurstTimer > 0f ? 0.16f : 0.07f;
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
    }
}
