using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CyclesHell.Player;
using CyclesHell.Camcorder;
using CyclesHell.Gameplay;
using CyclesHell.Survival;
using CyclesHell.Interaction;

namespace CyclesHell.UI
{
    /// <summary>
    /// Menú de Pausa estilo VHS 2004 (tecla Esc) sincronizado con la paleta del Menú Principal:
    /// - Controles en vivo de VOLUMEN GENERAL (0%-100%) y BRILLO (PostExposure URP en vivo).
    /// - Botones: REANUDAR, REINICIAR NIVEL y VOLVER AL MENÚ PRINCIPAL.
    /// - 100% compatible con Time.timeScale = 0f y UnityEngine.InputSystem.
    /// </summary>
    public class PauseMenuController : MonoBehaviour
    {
        [Header("UI de Pausa (VHS 2004)")]
        [SerializeField] private GameObject pausePanelRoot;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button restartLevelButton;
        [SerializeField] private Button mainMenuButton;
        [SerializeField] private string mainMenuSceneName = "SampleScene";

        [Header("Controles en Vivo de Brillo y Sonido")]
        [SerializeField] private Slider volumeSlider;
        [SerializeField] private TMP_Text volumeValueText;
        [SerializeField] private Slider brightnessSlider;
        [SerializeField] private TMP_Text brightnessValueText;

        [Header("Referencias del Jugador")]
        [SerializeField] private FirstPersonController firstPersonController;
        [SerializeField] private CamcorderController camcorderController;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private PlayerInteraction playerInteraction;

        private InputAction pauseAction;
        private bool isPaused;
        private bool suppressSliderCallbacks;

        public bool IsPaused => isPaused;

        private void Awake()
        {
            if (firstPersonController == null) firstPersonController = FindAnyObjectByType<FirstPersonController>();
            if (camcorderController == null) camcorderController = FindAnyObjectByType<CamcorderController>();
            if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInventory>();
            if (playerInteraction == null) playerInteraction = FindAnyObjectByType<PlayerInteraction>();

            pauseAction = new InputAction("PauseToggle", InputActionType.Button, "<Keyboard>/escape");
        }

        private void OnEnable()
        {
            pauseAction?.Enable();

            if (resumeButton != null) resumeButton.onClick.AddListener(ResumeGame);
            if (restartLevelButton != null) restartLevelButton.onClick.AddListener(RestartCurrentLevel);
            if (mainMenuButton != null) mainMenuButton.onClick.AddListener(ReturnToMainMenu);
            if (volumeSlider != null) volumeSlider.onValueChanged.AddListener(OnVolumeSliderChanged);
            if (brightnessSlider != null) brightnessSlider.onValueChanged.AddListener(OnBrightnessSliderChanged);
        }

        private void OnDisable()
        {
            pauseAction?.Disable();

            if (resumeButton != null) resumeButton.onClick.RemoveListener(ResumeGame);
            if (restartLevelButton != null) restartLevelButton.onClick.RemoveListener(RestartCurrentLevel);
            if (mainMenuButton != null) mainMenuButton.onClick.RemoveListener(ReturnToMainMenu);
            if (volumeSlider != null) volumeSlider.onValueChanged.RemoveListener(OnVolumeSliderChanged);
            if (brightnessSlider != null) brightnessSlider.onValueChanged.RemoveListener(OnBrightnessSliderChanged);
        }

        private void OnDestroy()
        {
            pauseAction?.Dispose();
            if (isPaused)
            {
                Time.timeScale = 1f;
            }
        }

        private void Start()
        {
            isPaused = false;
            Time.timeScale = 1f;
            GameSettingsManager.ApplySavedSettings();
            SyncSlidersFromSettings();

            if (pausePanelRoot != null)
            {
                pausePanelRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (!pauseAction.WasPressedThisFrame())
            {
                return;
            }

            // No abrir pausa durante cinemática final, muerte, intro/victoria o lectura de notas
            if (FinalEscapeCutscene.IsPlayingCutscene)
            {
                return;
            }

            if (playerHealth != null && playerHealth.IsDead)
            {
                return;
            }

            if (StoryObjectiveManager.Instance != null &&
                (StoryObjectiveManager.Instance.IsIntroActive ||
                 StoryObjectiveManager.Instance.IsVictoryActive ||
                 Time.frameCount <= StoryObjectiveManager.Instance.LastIntroClosedFrame))
            {
                return;
            }

            if (playerInteraction != null &&
                (playerInteraction.IsReadingNote || Time.frameCount <= playerInteraction.LastNoteClosedFrame))
            {
                return;
            }

            if (isPaused)
            {
                ResumeGame();
            }
            else
            {
                PauseGame();
            }
        }

        public void PauseGame()
        {
            if (isPaused) return;
            isPaused = true;

            Time.timeScale = 0f;

            if (firstPersonController != null)
            {
                firstPersonController.SetControlPaused(pauseMovement: true, pauseLook: true, pauseAutoCursor: true);
                firstPersonController.SetCursorLocked(false);
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (camcorderController != null) camcorderController.InputEnabled = false;
            if (playerInventory != null) playerInventory.InputBlocked = true;
            if (playerHealth != null) playerHealth.HealInputBlocked = true;
            if (playerInteraction != null) playerInteraction.InputBlocked = true;

            SyncSlidersFromSettings();

            if (pausePanelRoot != null)
            {
                pausePanelRoot.SetActive(true);
                pausePanelRoot.transform.SetAsLastSibling();
            }

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        public void ResumeGame()
        {
            if (!isPaused) return;
            isPaused = false;

            Time.timeScale = 1f;

            if (pausePanelRoot != null)
            {
                pausePanelRoot.SetActive(false);
            }

            if (playerHealth != null && playerHealth.IsDead)
            {
                return;
            }

            if (firstPersonController != null)
            {
                firstPersonController.SetControlPaused(pauseMovement: false, pauseLook: false, pauseAutoCursor: false);
                firstPersonController.SetCursorLocked(true);
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (camcorderController != null) camcorderController.InputEnabled = true;
            if (playerInventory != null) playerInventory.InputBlocked = false;
            if (playerHealth != null) playerHealth.HealInputBlocked = false;
            if (playerInteraction != null) playerInteraction.InputBlocked = false;
        }

        public void RestartCurrentLevel()
        {
            isPaused = false;
            StopAllCoroutines();
            if (pausePanelRoot != null) pausePanelRoot.SetActive(false);
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            Scene current = SceneManager.GetActiveScene();
            SceneManager.LoadScene(current.buildIndex);
        }

        public void ReturnToMainMenu()
        {
            isPaused = false;
            StopAllCoroutines();
            if (pausePanelRoot != null) pausePanelRoot.SetActive(false);
            Time.timeScale = 1f;
            AudioListener.pause = false;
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

        private void SyncSlidersFromSettings()
        {
            suppressSliderCallbacks = true;

            if (volumeSlider != null)
            {
                volumeSlider.minValue = 0f;
                volumeSlider.maxValue = 1f;
                volumeSlider.SetValueWithoutNotify(GameSettingsManager.MasterVolume);
            }

            if (brightnessSlider != null)
            {
                brightnessSlider.minValue = GameSettingsManager.MinBrightness;
                brightnessSlider.maxValue = GameSettingsManager.MaxBrightness;
                brightnessSlider.SetValueWithoutNotify(GameSettingsManager.Brightness);
            }

            suppressSliderCallbacks = false;
            RefreshSliderLabels();
        }

        private void OnVolumeSliderChanged(float val)
        {
            if (suppressSliderCallbacks) return;
            GameSettingsManager.SetMasterVolume(val);
            RefreshSliderLabels();
        }

        private void OnBrightnessSliderChanged(float val)
        {
            if (suppressSliderCallbacks) return;
            GameSettingsManager.SetBrightness(val);
            RefreshSliderLabels();
        }

        private void RefreshSliderLabels()
        {
            if (volumeValueText != null)
            {
                volumeValueText.text = $"{Mathf.RoundToInt(GameSettingsManager.MasterVolume * 100f)}%";
            }

            if (brightnessValueText != null)
            {
                float b = GameSettingsManager.Brightness;
                string sign = b >= 0f ? "+" : "";
                brightnessValueText.text = string.Format(CultureInfo.InvariantCulture, "{0}{1:0.00} EV", sign, b);
            }
        }
    }
}
