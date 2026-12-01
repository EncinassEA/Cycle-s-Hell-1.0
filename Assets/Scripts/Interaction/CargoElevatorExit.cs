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
    /// Panel interactuable del Elevador de Carga en "Nivel_03_Tuneles.unity".
    /// Sin energía hasta que se instalen los 3 fusibles en los tableros eléctricos.
    /// Cuando hay energía:
    /// - Si nextSceneName está asignado y en Build Settings, reproduce transición oscura VHS y carga la siguiente escena.
    /// - Si está vacío, muestra la pantalla VHS "NIVEL 3 COMPLETADO — CONTINUARÁ" con botón "Volver al Menú".
    /// </summary>
    public class CargoElevatorExit : MonoBehaviour, IInteractable
    {
        [Header("Progresión")]
        [Tooltip("Escribe 'Nivel_04_Celdas' para continuar la campaña, o déjalo vacío para pantalla de fin de nivel.")]
        [SerializeField] private string nextSceneName = "Nivel_04_Celdas";

        [Header("Transición Oscura VHS")]
        [SerializeField] private bool useVhsTransition = true;
        [SerializeField] private string transitionTitle = "DESCENDIENDO AL NIVEL -3: BLOQUE DE CELDAS";
        [SerializeField] private string transitionSubtitle = "CASO #04 — GRABACIÓN DEL DETECTIVE  |  NOV. 08. 2004";
        [SerializeField] private float transitionDuration = 2.4f;

        [Header("Indicador Visual")]
        [SerializeField] private Renderer panelLedRenderer;
        [SerializeField] private Color offlineColor = new Color(1.3f, 0.14f, 0.12f, 1f);
        [SerializeField] private Color onlineColor = new Color(0.18f, 1.55f, 0.40f, 1f);

        private bool isTransitioning;
        private AudioSource sfxSource;
        private AudioClip elevatorDescendClip;

        private bool IsOnline => TunnelPowerManager.Instance != null && TunnelPowerManager.Instance.IsPowerRestored;

        private void Awake()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            elevatorDescendClip = CreateElevatorDescendClip();
        }

        private void OnDestroy()
        {
            if (elevatorDescendClip != null) Destroy(elevatorDescendClip);
        }

        private void OnEnable()
        {
            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.OnPowerRestored += RefreshLed;
            }
        }

        private void OnDisable()
        {
            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.OnPowerRestored -= RefreshLed;
            }
        }

        private void Start()
        {
            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.OnPowerRestored -= RefreshLed;
                TunnelPowerManager.Instance.OnPowerRestored += RefreshLed;
            }
            RefreshLed();
        }

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            if (IsOnline)
            {
                return string.IsNullOrWhiteSpace(nextSceneName)
                    ? "[E] Activar Elevador de Carga y Escapar"
                    : "[E] Descender por el Elevador de Carga (Nivel -3)";
            }

            int installed = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.FusesInstalled : 0;
            int total = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.RequiredFuses : 3;
            return $"[E] Elevador de Carga sin energía ({installed}/{total} fusibles)";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isTransitioning;

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null || isTransitioning) return;

            if (!IsOnline)
            {
                int installed = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.FusesInstalled : 0;
                int total = TunnelPowerManager.Instance != null ? TunnelPowerManager.Instance.RequiredFuses : 3;
                interactor.ShowStatusMessage($"Sin energía eléctrica. Instala los fusibles en los tableros ({installed}/{total}).");
                return;
            }

            if (!string.IsNullOrWhiteSpace(nextSceneName) && Application.CanStreamedLevelBeLoaded(nextSceneName))
            {
                if (useVhsTransition)
                {
                    isTransitioning = true;
                    StartCoroutine(VhsTransitionRoutine(nextSceneName));
                }
                else
                {
                    Time.timeScale = 1f;
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    SceneManager.LoadScene(nextSceneName);
                }
                return;
            }

            if (TunnelPowerManager.Instance != null)
            {
                TunnelPowerManager.Instance.ConfigureVictoryScreenText();
            }

            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.TriggerVictory();
            }
        }

        private IEnumerator VhsTransitionRoutine(string sceneToLoad)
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
                CameraShake.Instance.Shake(0.15f, 0.70f);
            }

            if (sfxSource != null && elevatorDescendClip != null)
            {
                sfxSource.PlayOneShot(elevatorDescendClip, 0.90f);
            }

            Canvas canvas = FindAnyObjectByType<Canvas>();
            GameObject overlayGo = new GameObject("ElevatorTransitionOverlay", typeof(RectTransform), typeof(Image));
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
                ? "DESCENDIENDO AL NIVEL -3: BLOQUE DE CELDAS"
                : transitionTitle;
            tTmp.fontSize = 32f;
            tTmp.fontStyle = FontStyles.Bold;
            tTmp.alignment = TextAlignmentOptions.Center;
            tTmp.color = new Color(0.92f, 0.95f, 0.88f, 0f);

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
            sTmp.color = new Color(0.68f, 0.76f, 0.68f, 0f);

            float elapsed = 0f;
            float fadeTime = 0.75f;
            while (elapsed < transitionDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Clamp01(elapsed / fadeTime);
                bg.color = new Color(0.01f, 0.012f, 0.01f, alpha);
                float txtAlpha = Mathf.Clamp01((elapsed - 0.25f) / 0.50f);
                float flicker = 0.86f + 0.14f * Mathf.PerlinNoise(elapsed * 20f, 2.1f);
                tTmp.color = new Color(0.92f, 0.95f, 0.88f, txtAlpha * flicker);
                sTmp.color = new Color(0.68f, 0.76f, 0.68f, txtAlpha * 0.85f);
                yield return null;
            }

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SceneManager.LoadScene(sceneToLoad);
        }

        private void RefreshLed()
        {
            if (panelLedRenderer == null) return;
            Color c = IsOnline ? onlineColor : offlineColor;
            Material mat = panelLedRenderer.material;
            if (mat != null)
            {
                mat.SetColor("_BaseColor", c);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", c * 1.6f);
            }
        }

        private static AudioClip CreateElevatorDescendClip()
        {
            const int sr = 22050;
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 662288u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.88f + w * 0.12f;
                float clunk = Mathf.Exp(-t * 14f) * (Mathf.Sin(2f * Mathf.PI * 82f * t) * 0.85f + w * 0.45f);
                float rumble = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(58f, 38f, t / dur) * t) * 0.38f + lp * 0.40f;
                data[i] = Mathf.Clamp(clunk + rumble * Mathf.Clamp01(t * 2.5f), -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_CargoElevatorDescend", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
