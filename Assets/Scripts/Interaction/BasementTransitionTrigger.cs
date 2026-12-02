using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CyclesHell.Player;
using CyclesHell.Camcorder;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Compuerta metálica / trigger al fondo de las escaleras secretas del Estudio.
    /// Al interactuar con [E] o cruzar el trigger final:
    /// - Reproduce sonido pesado de compuerta metálica cerrándose.
    /// - Hace fundido a negro con texto breve VHS ("DESCENDIENDO AL SUBSUELO... LABORATORIO OCULTO").
    /// - Asegura Time.timeScale = 1f y cursor bloqueado antes de cargar "Nivel_PruebaCamara".
    /// </summary>
    public class BasementTransitionTrigger : MonoBehaviour, IInteractable
    {
        [Header("Destino")]
        [SerializeField] private string targetSceneName = "Nivel_PruebaCamara";
        [SerializeField] private string promptText = "[E] Bajar al Laboratorio Subterráneo";
        [SerializeField] private string transitionTitle = "DESCENDIENDO AL SUBSUELO... LABORATORIO OCULTO";
        [SerializeField] private string transitionSubtitle = "CASO #04 — GRABACIÓN DEL DETECTIVE  |  NOV. 08. 2004";
        [SerializeField] private float transitionDuration = 2.4f;
        [SerializeField] private bool triggerOnEnter = true;

        private bool isTransitioning;
        private AudioSource sfxSource;
        private AudioClip heavyMetalDoorClip;
        private BoxCollider triggerBox;
        private CharacterController cachedPlayerCC;

        private void Awake()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            heavyMetalDoorClip = CreateHeavyMetalDoorCloseClip();

            foreach (BoxCollider bc in GetComponents<BoxCollider>())
            {
                if (bc != null && bc.isTrigger)
                {
                    triggerBox = bc;
                    break;
                }
            }
        }

        private void Update()
        {
            if (!triggerOnEnter || isTransitioning || triggerBox == null || !triggerBox.enabled) return;

            if (cachedPlayerCC == null)
            {
                cachedPlayerCC = FindAnyObjectByType<CharacterController>();
            }

            if (cachedPlayerCC != null && cachedPlayerCC.enabled && triggerBox.bounds.Intersects(cachedPlayerCC.bounds))
            {
                StartTransition();
            }
        }

        private void OnDestroy()
        {
            if (heavyMetalDoorClip != null) Destroy(heavyMetalDoorClip);
        }

        public string GetInteractionPrompt(PlayerInteraction interactor) => promptText;

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isTransitioning;

        public void Interact(PlayerInteraction interactor)
        {
            if (isTransitioning) return;
            StartTransition();
        }

        private void OnTriggerEnter(Collider other)
        {
            TryTriggerForCollider(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryTriggerForCollider(other);
        }

        private void TryTriggerForCollider(Collider other)
        {
            if (!triggerOnEnter || isTransitioning || other == null) return;
            bool isPlayer = other.GetComponent<CharacterController>() != null ||
                            other.GetComponentInParent<CharacterController>() != null ||
                            other.CompareTag("Player") ||
                            (other.transform.root != null && other.transform.root.CompareTag("Player"));
            if (isPlayer)
            {
                StartTransition();
            }
        }

        public void StartTransition()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            Time.timeScale = 1f;
            AudioListener.pause = false;

            if (isActiveAndEnabled)
            {
                StartCoroutine(TransitionRoutine());
            }
            else
            {
                LoadTargetSceneSafe();
            }
        }

        private IEnumerator TransitionRoutine()
        {
            // Bloquear pausa y controles durante el fundido
            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.SetExternalIntroActive(true);
            }

            FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
            if (fpc != null) fpc.SetControlPaused(true, true, true);

            CamcorderController cam = FindAnyObjectByType<CamcorderController>();
            if (cam != null) cam.InputEnabled = false;

            if (CameraShake.Instance != null)
            {
                CameraShake.Instance.Shake(0.16f, 0.55f);
            }

            if (sfxSource != null && heavyMetalDoorClip != null)
            {
                sfxSource.PlayOneShot(heavyMetalDoorClip, 0.92f);
            }

            // Crear Canvas dedicado ScreenSpaceOverlay de máxima prioridad para el fundido oscuro VHS
            GameObject canvasGo = new GameObject("BasementTransitionCanvas", typeof(Canvas), typeof(CanvasScaler));
            Canvas overlayCanvas = canvasGo.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 9999;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject overlayGo = new GameObject("BasementTransitionOverlay", typeof(RectTransform), typeof(Image));
            overlayGo.transform.SetParent(canvasGo.transform, false);
            RectTransform rt = overlayGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Image bg = overlayGo.GetComponent<Image>();
            bg.color = new Color(0.01f, 0.012f, 0.01f, 0f);
            bg.raycastTarget = true;

            GameObject titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(overlayGo.transform, false);
            RectTransform tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.08f, 0.48f);
            tRt.anchorMax = new Vector2(0.92f, 0.62f);
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;
            var tTmp = titleGo.GetComponent<TextMeshProUGUI>();
            tTmp.text = transitionTitle;
            tTmp.fontSize = 34f;
            tTmp.fontStyle = FontStyles.Bold;
            tTmp.alignment = TextAlignmentOptions.Center;
            tTmp.color = new Color(0.92f, 0.96f, 0.90f, 0f);

            GameObject subGo = new GameObject("Sub", typeof(RectTransform), typeof(TextMeshProUGUI));
            subGo.transform.SetParent(overlayGo.transform, false);
            RectTransform sRt = subGo.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.10f, 0.38f);
            sRt.anchorMax = new Vector2(0.90f, 0.48f);
            sRt.offsetMin = Vector2.zero;
            sRt.offsetMax = Vector2.zero;
            var sTmp = subGo.GetComponent<TextMeshProUGUI>();
            sTmp.text = transitionSubtitle;
            sTmp.fontSize = 20f;
            sTmp.alignment = TextAlignmentOptions.Center;
            sTmp.color = new Color(0.68f, 0.78f, 0.70f, 0f);

            float duration = Mathf.Max(0.4f, transitionDuration);
            float elapsed = 0f;
            float fadeTime = Mathf.Min(0.75f, duration * 0.5f);
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, fadeTime));
                if (bg != null) bg.color = new Color(0.01f, 0.012f, 0.01f, alpha);
                float txtAlpha = Mathf.Clamp01((elapsed - 0.25f) / 0.55f);
                float flicker = 0.86f + 0.14f * Mathf.PerlinNoise(elapsed * 20f, 1.3f);
                if (tTmp != null) tTmp.color = new Color(0.92f, 0.96f, 0.90f, txtAlpha * flicker);
                if (sTmp != null) sTmp.color = new Color(0.68f, 0.78f, 0.70f, txtAlpha * 0.85f);
                yield return null;
            }

            LoadTargetSceneSafe();
        }

        private void LoadTargetSceneSafe()
        {
            // Garantizar estado limpio al cargar Nivel_PruebaCamara
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            string sceneToLoad = string.IsNullOrWhiteSpace(targetSceneName) ? "Nivel_PruebaCamara" : targetSceneName.Trim();
            if (Application.CanStreamedLevelBeLoaded(sceneToLoad))
            {
                SceneManager.LoadScene(sceneToLoad);
            }
            else
            {
                Debug.LogError($"[BasementTransitionTrigger] La escena '{sceneToLoad}' no está en Build Settings.");
            }
        }

        private static AudioClip CreateHeavyMetalDoorCloseClip()
        {
            const int sr = 22050;
            const float dur = 1.65f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 607080u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.85f + w * 0.15f;

                // Chirrido metálico inicial (0..0.45s) + golpe brutal de compuerta sellándose (0.45s) + eco resonante
                float creak = (t < 0.48f)
                    ? (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(210f, 130f, t / 0.48f) * t) * 0.22f + lp * 0.25f) * Mathf.Sin((t / 0.48f) * Mathf.PI)
                    : 0f;

                float ts = t - 0.45f;
                float slam = 0f;
                if (ts >= 0f)
                {
                    float impact = Mathf.Exp(-ts * 10.5f) * (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(92f, 34f, Mathf.Min(1f, ts * 2.5f)) * ts) * 0.90f + w * 0.55f);
                    float metalRing = Mathf.Exp(-ts * 3.4f) * (Mathf.Sin(2f * Mathf.PI * 168f * ts) * 0.24f + Mathf.Sin(2f * Mathf.PI * 246f * ts) * 0.14f);
                    float bolt = (ts > 0.35f) ? Mathf.Exp(-(ts - 0.35f) * 32f) * (w * 0.5f + Mathf.Sin(2f * Mathf.PI * 410f * ts) * 0.3f) : 0f;
                    slam = impact + metalRing + bolt;
                }

                data[i] = Mathf.Clamp(creak + slam, -0.96f, 0.96f);
            }
            AudioClip c = AudioClip.Create("SFX_HeavyMetalHatchClose", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
