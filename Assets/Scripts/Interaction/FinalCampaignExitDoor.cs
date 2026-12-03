using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CyclesHell.Camcorder;
using CyclesHell.Gameplay;
using CyclesHell.Player;
using CyclesHell.Survival;
using CyclesHell.UI;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Compuerta de Salida Final hacia la noche en "Nivel_05_Escape.unity".
    /// Al activarse tras rescatar a ambos compañeros, presenta la pantalla final estilo VHS 2004:
    /// "CINTA RECUPERADA — ESCAPASTE CON TUS COMPAÑEROS" con botones funcionales:
    /// - "Ver Créditos" (carga "Creditos")
    /// - "Volver al Menú Principal" (carga "SampleScene", restaurando Time.timeScale = 1 y cursor visible).
    /// </summary>
    public class FinalCampaignExitDoor : MonoBehaviour, IInteractable
    {
        [Header("Escenas Destino")]
        [SerializeField] private string creditsSceneName = "Creditos";
        [SerializeField] private string mainMenuSceneName = "SampleScene";

        [Header("Textos de Pantalla Final VHS")]
        [SerializeField] private string endingTitle = "CINTA RECUPERADA — ESCAPASTE CON TUS COMPAÑEROS";
        [TextArea(4, 8)]
        [SerializeField] private string endingSummary =
            "NOV. 09. 2004 — 04:18  |  CASO CERRADO\n\n" +
            "Lograste salir a la noche junto a Osvaldo y Ricardo, escapando del Payaso con Motosierra y de los niveles subterráneos bajo la cabaña.\n\n" +
            "Las cintas MiniDV recuperadas documentan por fin el experimento oculto y las entidades atrapadas en el subsuelo... aunque algunos secretos de Cycle's Hell jamás descansan.";

        private bool hasEnded;

        private bool IsUnlocked => Level5EscapeManager.Instance != null && Level5EscapeManager.Instance.IsCompanion2Freed;

        public string GetInteractionPrompt(PlayerInteraction interactor)
        {
            return IsUnlocked
                ? "[E] Abrir Salida Final y Escapar con tus Compañeros"
                : "[E] Salida Bloqueada — Libera primero a Ricardo en el Ala de Retención";
        }

        public bool CanInteract(PlayerInteraction interactor) => interactor != null && !hasEnded;

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null || hasEnded) return;

            if (!IsUnlocked)
            {
                interactor.ShowStatusMessage("No puedo irme sin Ricardo. Activa el interruptor del Cuarto de Control para abrir su celda.");
                return;
            }

            FinalEscapeCutscene escapeCutscene = FindAnyObjectByType<FinalEscapeCutscene>();
            if (escapeCutscene != null)
            {
                hasEnded = true;
                escapeCutscene.StartCutscene();
                return;
            }

            ShowFinalCampaignEndingScreen();
        }

        private void ShowFinalCampaignEndingScreen()
        {
            hasEnded = true;

            // Bloquear controles y pausar simulación limpiamente
            if (StoryObjectiveManager.Instance != null)
            {
                StoryObjectiveManager.Instance.SetExternalIntroActive(true);
            }

            FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
            if (fpc != null)
            {
                fpc.SetControlPaused(true, true, true);
                fpc.SetCursorLocked(false);
            }

            CamcorderController cam = FindAnyObjectByType<CamcorderController>();
            if (cam != null) cam.InputEnabled = false;

            PlayerInventory inv = FindAnyObjectByType<PlayerInventory>();
            if (inv != null) inv.InputBlocked = true;

            PlayerHealth health = FindAnyObjectByType<PlayerHealth>();
            if (health != null) health.HealInputBlocked = true;

            PlayerInteraction inter = FindAnyObjectByType<PlayerInteraction>();
            if (inter != null) inter.InputBlocked = true;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 0f;

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            GameObject panel = new GameObject("CampaignFinalEndingPanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvas.transform, false);
            panel.transform.SetAsLastSibling();
            RectTransform rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image bg = panel.GetComponent<Image>();
            bg.color = new Color(0.02f, 0.024f, 0.022f, 0.96f);

            // Líneas decorativas estilo cinta VHS 2004
            CreateLine(panel.transform, "VHSLineTop", new Vector2(0.08f, 0.84f), new Vector2(0.92f, 0.844f), new Color(0.55f, 0.72f, 0.58f, 0.45f));
            CreateLine(panel.transform, "VHSLineBot", new Vector2(0.08f, 0.16f), new Vector2(0.92f, 0.164f), new Color(0.55f, 0.72f, 0.58f, 0.45f));

            CreateText(panel.transform, "HeaderTag", "■ STOP   |   MINI-DV ARCHIVE #05   |   CYCLE'S HELL", 18f, FontStyles.Normal,
                new Color(0.62f, 0.78f, 0.65f, 0.85f), new Vector2(0.10f, 0.85f), new Vector2(0.90f, 0.91f));

            CreateText(panel.transform, "EndingTitle", endingTitle, 34f, FontStyles.Bold,
                new Color(0.82f, 0.98f, 0.84f, 1f), new Vector2(0.08f, 0.67f), new Vector2(0.92f, 0.81f));

            CreateText(panel.transform, "EndingSummary", endingSummary, 21f, FontStyles.Normal,
                new Color(0.86f, 0.88f, 0.84f, 0.94f), new Vector2(0.12f, 0.36f), new Vector2(0.88f, 0.65f));

            // Botón 1: Ver Créditos
            Button creditsBtn = CreateVhsButton(panel.transform, "Btn_VerCreditos", "VER CRÉDITOS",
                new Vector2(0.24f, 0.21f), new Vector2(0.48f, 0.30f), new Color(0.16f, 0.26f, 0.19f, 0.95f));
            creditsBtn.onClick.AddListener(LoadCredits);

            // Botón 2: Volver al Menú Principal
            Button menuBtn = CreateVhsButton(panel.transform, "Btn_VolverMenu", "VOLVER AL MENÚ PRINCIPAL",
                new Vector2(0.52f, 0.21f), new Vector2(0.76f, 0.30f), new Color(0.20f, 0.20f, 0.22f, 0.95f));
            menuBtn.onClick.AddListener(LoadMainMenu);
        }

        private void LoadCredits()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (!string.IsNullOrWhiteSpace(creditsSceneName) && Application.CanStreamedLevelBeLoaded(creditsSceneName))
            {
                SceneManager.LoadScene(creditsSceneName);
            }
            else
            {
                LoadMainMenu();
            }
        }

        private void LoadMainMenu()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (!string.IsNullOrWhiteSpace(mainMenuSceneName) && Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            {
                SceneManager.LoadScene(mainMenuSceneName);
            }
            else
            {
                SceneManager.LoadScene(0);
            }
        }

        private static void CreateLine(Transform parent, string name, Vector2 minA, Vector2 maxA, Color col)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = minA; rt.anchorMax = maxA;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = col;
        }

        private static void CreateText(Transform parent, string name, string text, float size, FontStyles style, Color col, Vector2 minA, Vector2 maxA)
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
            tmp.color = col;
        }

        private static Button CreateVhsButton(Transform parent, string name, string label, Vector2 minA, Vector2 maxA, Color bgColor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = minA; rt.anchorMax = maxA;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

            Image img = go.GetComponent<Image>();
            img.color = bgColor;

            Button btn = go.GetComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.25f, 1.35f, 1.25f, 1f);
            cb.pressedColor = new Color(0.8f, 0.9f, 0.8f, 1f);
            btn.colors = cb;

            CreateText(go.transform, "Label", label, 21f, FontStyles.Bold, new Color(0.92f, 0.96f, 0.92f, 1f), Vector2.zero, Vector2.one);
            return btn;
        }
    }
}
