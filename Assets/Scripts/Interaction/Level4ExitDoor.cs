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
    /// Puerta blindada de salida de "Nivel_04_Celdas.unity" hacia "Nivel_05_Escape.unity".
    /// Se desbloquea una vez liberado el Compañero 1 (Osvaldo).
    /// </summary>
    public class Level4ExitDoor : MonoBehaviour, IInteractable
    {
        [Header("Destino")]
        [SerializeField] private string nextSceneName = "Nivel_05_Escape";
        [SerializeField] private string transitionTitle = "ACCEDIENDO AL SECTOR FINAL — SALIDA A LA SUPERFICIE";
        [SerializeField] private string transitionSubtitle = "CASO #04 — GRABACIÓN DEL DETECTIVE  |  NOV. 09. 2004";
        [SerializeField] private float transitionDuration = 2.4f;

        [Header("Indicador Visual")]
        [SerializeField] private Renderer statusLedRenderer;

        private bool isTransitioning;
        private AudioSource sfxSource;
        private AudioClip doorSlamClip;

        private bool IsUnlocked => Level4CellsManager.Instance != null && Level4CellsManager.Instance.IsCompanion1Freed;

        private void Awake()
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            doorSlamClip = CreateDoorClip();
        }

        private void OnDestroy()
        {
            if (doorSlamClip != null) Destroy(doorSlamClip);
        }

        private void Update()
        {
            if (statusLedRenderer != null)
            {
                Color c = IsUnlocked ? new Color(0.18f, 1.5f, 0.38f, 1f) : new Color(1.3f, 0.14f, 0.10f, 1f);
                Material mat = statusLedRenderer.material;
                if (mat != null)
                {
                    mat.SetColor("_BaseColor", c);
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", c * 1.4f);
                }
            }
        }

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            return IsUnlocked
                ? "[E] Escapar con Osvaldo al Sector Final"
                : "[E] Salida Bloqueada — Libera primero a Osvaldo en Celda 01";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !isTransitioning;

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null || isTransitioning) return;

            if (!IsUnlocked)
            {
                interactor.ShowStatusMessage("No puedo dejar a Osvaldo atrás. Consigue la Llave Maestra y abre la Celda 01.");
                return;
            }

            if (Application.CanStreamedLevelBeLoaded(nextSceneName))
            {
                isTransitioning = true;
                StartCoroutine(TransitionRoutine());
            }
            else
            {
                Debug.LogError($"[Level4ExitDoor] La escena '{nextSceneName}' no está en Build Settings.");
            }
        }

        private IEnumerator TransitionRoutine()
        {
            Time.timeScale = 1f;
            if (StoryObjectiveManager.Instance != null) StoryObjectiveManager.Instance.SetExternalIntroActive(true);
            FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
            if (fpc != null) fpc.SetControlPaused(true, true, true);
            CamcorderController cam = FindAnyObjectByType<CamcorderController>();
            if (cam != null) cam.InputEnabled = false;

            if (sfxSource != null && doorSlamClip != null) sfxSource.PlayOneShot(doorSlamClip, 0.9f);
            if (CameraShake.Instance != null) CameraShake.Instance.Shake(0.14f, 0.45f);

            Canvas canvas = FindAnyObjectByType<Canvas>();
            GameObject overlayGo = new GameObject("Level4TransitionOverlay", typeof(RectTransform), typeof(Image));
            if (canvas != null)
            {
                overlayGo.transform.SetParent(canvas.transform, false);
                overlayGo.transform.SetAsLastSibling();
            }
            RectTransform rt = overlayGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            Image bg = overlayGo.GetComponent<Image>();
            bg.color = new Color(0.01f, 0.012f, 0.01f, 0f);

            TextMeshProUGUI tTmp = CreateCenteredText(overlayGo.transform, "Title", transitionTitle, 31f, FontStyles.Bold, new Vector2(0.08f, 0.48f), new Vector2(0.92f, 0.62f));
            TextMeshProUGUI sTmp = CreateCenteredText(overlayGo.transform, "Sub", transitionSubtitle, 19f, FontStyles.Normal, new Vector2(0.10f, 0.38f), new Vector2(0.90f, 0.48f));

            float elapsed = 0f;
            while (elapsed < transitionDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Clamp01(elapsed / 0.72f);
                bg.color = new Color(0.01f, 0.012f, 0.01f, alpha);
                float txtAlpha = Mathf.Clamp01((elapsed - 0.25f) / 0.50f);
                float flick = 0.86f + 0.14f * Mathf.PerlinNoise(elapsed * 20f, 1.5f);
                tTmp.color = new Color(0.92f, 0.95f, 0.88f, txtAlpha * flick);
                sTmp.color = new Color(0.68f, 0.75f, 0.68f, txtAlpha * 0.85f);
                yield return null;
            }

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SceneManager.LoadScene(nextSceneName);
        }

        private static TextMeshProUGUI CreateCenteredText(Transform parent, string name, string text, float size, FontStyles style, Vector2 minA, Vector2 maxA)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = minA; rt.anchorMax = maxA;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.92f, 0.95f, 0.88f, 0f);
            return tmp;
        }

        private static AudioClip CreateDoorClip()
        {
            const int sr = 22050;
            const float dur = 1.2f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 901234u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                float impact = Mathf.Exp(-t * 10f) * (Mathf.Sin(2f * Mathf.PI * 74f * t) * 0.85f + w * 0.50f);
                data[i] = Mathf.Clamp(impact, -0.95f, 0.95f);
            }
            AudioClip c = AudioClip.Create("SFX_Level4BulkheadExit", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
