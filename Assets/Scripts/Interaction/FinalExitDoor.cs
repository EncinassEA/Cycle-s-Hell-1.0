using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CyclesHell.Camcorder;
using CyclesHell.Player;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Puerta de salida final del escenario.
    /// Se desbloquea automáticamente al reunir todos los expedientes.
    /// Si nextSceneName está vacío, muestra la pantalla de "CINTA RECUPERADA - NIVEL COMPLETADO";
    /// si contiene el nombre de una escena siguiente (ej. "Nivel_03_Tuneles"), reproduce una transición
    /// oscura VHS breve y carga ese escenario automáticamente.
    /// </summary>
    public class FinalExitDoor : MonoBehaviour, IInteractable
    {
        [Header("Progresión Modular de Niveles")]
        [Tooltip("Déjalo vacío para mostrar la pantalla de nivel completado. Escribe el nombre de la siguiente escena (ej. 'Nivel_03_Tuneles') para cargarla automáticamente.")]
        [SerializeField] private string nextSceneName = "";

        [Header("Transición Oscura VHS (cuando hay siguiente nivel)")]
        [SerializeField] private bool useVhsTransition = true;
        [SerializeField] private string transitionTitle = "ACCEDIENDO AL NIVEL -2: TÚNELES DE CONTENCIÓN";
        [SerializeField] private string transitionSubtitle = "CASO #04 — GRABACIÓN DEL DETECTIVE  |  NOV. 08. 2004";
        [SerializeField] private float transitionDuration = 2.4f;

        [Header("Indicador Visual")]
        [SerializeField] private Renderer statusLedRenderer;
        [SerializeField] private Color lockedColor = new Color(1.2f, 0.12f, 0.12f, 1f);
        [SerializeField] private Color unlockedColor = new Color(0.18f, 1.4f, 0.35f, 1f);

        private bool isTransitioning;
        private AudioSource sfxSource;
        private AudioClip transitionDoorClip;

        private void Awake()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            transitionDoorClip = CreateBulkheadDoorClip();
        }

        private void OnDestroy()
        {
            if (transitionDoorClip != null) Destroy(transitionDoorClip);
        }

        private void OnEnable()
        {
            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.OnAllCluesCollected += RefreshLed;
            }
        }

        private void OnDisable()
        {
            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.OnAllCluesCollected -= RefreshLed;
            }
        }

        private void Start()
        {
            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.OnAllCluesCollected -= RefreshLed;
                StoryObjectiveManager.Instance.OnAllCluesCollected += RefreshLed;
            }
            RefreshLed();
        }

        private bool IsUnlocked => StoryObjectiveManager.Instance != null && StoryObjectiveManager.Instance.HasAllClues;

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            if (IsUnlocked)
            {
                return string.IsNullOrWhiteSpace(nextSceneName)
                    ? "[E] Escapar del Laboratorio"
                    : "[E] Acceder a los Túneles de Contención (Nivel -2)";
            }

            int found = StoryObjectiveManager.Instance != null ? StoryObjectiveManager.Instance.CluesFound : 0;
            int total = StoryObjectiveManager.Instance != null ? StoryObjectiveManager.Instance.RequiredClues : 5;
            return $"[E] Salida Bloqueada ({found}/{total} expedientes)";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isTransitioning;

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null || isTransitioning) return;

            if (!IsUnlocked)
            {
                int found = StoryObjectiveManager.Instance != null ? StoryObjectiveManager.Instance.CluesFound : 0;
                int total = StoryObjectiveManager.Instance != null ? StoryObjectiveManager.Instance.RequiredClues : 5;
                interactor.ShowStatusMessage($"Necesitas investigar qué pasó con tus amigos ({found}/{total} expedientes).");
                return;
            }

            if (!string.IsNullOrWhiteSpace(nextSceneName))
            {
                if (Application.CanStreamedLevelBeLoaded(nextSceneName))
                {
                    if (useVhsTransition)
                    {
                        isTransitioning = true;
                        StartCoroutine(VhsTransitionAndLoadRoutine(nextSceneName));
                    }
                    else
                    {
                        Time.timeScale = 1f;
                        SceneManager.LoadScene(nextSceneName);
                    }
                    return;
                }
                else
                {
                    Debug.LogWarning($"[FinalExitDoor] La escena '{nextSceneName}' no está en Build Settings; mostrando pantalla de nivel completado.");
                }
            }

            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.TriggerVictory();
            }
        }

        private IEnumerator VhsTransitionAndLoadRoutine(string sceneToLoad)
        {
            Time.timeScale = 1f;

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
                CameraShake.Instance.Shake(0.14f, 0.50f);
            }

            if (sfxSource != null && transitionDoorClip != null)
            {
                sfxSource.PlayOneShot(transitionDoorClip, 0.90f);
            }

            Canvas canvas = FindAnyObjectByType<Canvas>();
            GameObject overlayGo = new GameObject("LevelTransitionOverlay", typeof(RectTransform), typeof(Image));
            if (canvas != null)
            {
                overlayGo.transform.SetParent(canvas.transform, false);
                overlayGo.transform.SetAsLastSibling();
            }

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
            TextMeshProUGUI tTmp = titleGo.GetComponent<TextMeshProUGUI>();
            tTmp.text = string.IsNullOrWhiteSpace(transitionTitle)
                ? "ACCEDIENDO AL NIVEL -2: TÚNELES DE CONTENCIÓN"
                : transitionTitle;
            tTmp.fontSize = 32f;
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
            TextMeshProUGUI sTmp = subGo.GetComponent<TextMeshProUGUI>();
            sTmp.text = transitionSubtitle;
            sTmp.fontSize = 19f;
            sTmp.alignment = TextAlignmentOptions.Center;
            sTmp.color = new Color(0.68f, 0.78f, 0.70f, 0f);

            float elapsed = 0f;
            float fadeTime = 0.70f;
            while (elapsed < transitionDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Clamp01(elapsed / fadeTime);
                bg.color = new Color(0.01f, 0.012f, 0.01f, alpha);
                float txtAlpha = Mathf.Clamp01((elapsed - 0.25f) / 0.50f);
                float flicker = 0.86f + 0.14f * Mathf.PerlinNoise(elapsed * 20f, 1.7f);
                tTmp.color = new Color(0.92f, 0.96f, 0.90f, txtAlpha * flicker);
                sTmp.color = new Color(0.68f, 0.78f, 0.70f, txtAlpha * 0.85f);
                yield return null;
            }

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SceneManager.LoadScene(sceneToLoad);
        }

        private void RefreshLed()
        {
            if (statusLedRenderer == null) return;
            Color c = IsUnlocked ? unlockedColor : lockedColor;
            Material mat = statusLedRenderer.material;
            if (mat != null)
            {
                mat.SetColor("_BaseColor", c);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * 1.5f);
            }
        }

        private static AudioClip CreateBulkheadDoorClip()
        {
            const int sr = 22050;
            const float dur = 1.5f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 551122u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.84f + w * 0.16f;
                float hiss = Mathf.Exp(-t * 2.8f) * lp * 0.45f;
                float ts = t - 0.35f;
                float slam = ts >= 0f
                    ? Mathf.Exp(-ts * 9.5f) * (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(88f, 36f, Mathf.Min(1f, ts * 2.5f)) * ts) * 0.85f + w * 0.45f)
                    : 0f;
                data[i] = Mathf.Clamp(hiss + slam, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_BulkheadTransition", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
