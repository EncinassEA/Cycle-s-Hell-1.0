using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using CyclesHell.Audio;

namespace CyclesHell.UI
{
    /// <summary>
    /// Controlador principal de navegación y transición VHS del Menú Principal (SampleScene.unity).
    /// - JUGAR: transición breve (~0.9s) con fundido a negro, estática VHS, "CARGANDO CINTA #01..." -> Nivel_01_Cabana.
    /// - CONFIGURACIÓN -> Configuracion.
    /// - CRÉDITOS -> Creditos.
    /// - SALIR -> Cierra aplicación / detiene Play Mode en Editor.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Escenas Destino")]
        [SerializeField] private string playSceneName = "Nivel_01_Cabana";
        [SerializeField] private string settingsSceneName = "Configuracion";
        [SerializeField] private string creditsSceneName = "Creditos";

        [Header("Transición VHS al Pulsar JUGAR")]
        [SerializeField] private float playTransitionDuration = 0.90f;
        [SerializeField] private GameObject transitionOverlayRoot;
        [SerializeField] private UnityEngine.UI.Image transitionFadeImage;
        [SerializeField] private UnityEngine.UI.Image transitionStaticBar;
        [SerializeField] private TMP_Text transitionStatusText;

        [Header("Botones (Opcional para desactivar doble clic)")]
        [SerializeField] private UnityEngine.UI.Button playButton;
        [SerializeField] private UnityEngine.UI.Button settingsButton;
        [SerializeField] private UnityEngine.UI.Button creditsButton;
        [SerializeField] private UnityEngine.UI.Button quitButton;

        private bool isTransitioning;

        private void Awake()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameSettingsManager.ApplySavedSettings();

            if (transitionOverlayRoot != null)
            {
                transitionOverlayRoot.SetActive(false);
            }
        }

        public void OnPlayClicked()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            SetButtonsInteractable(false);
            StartCoroutine(PlayTransitionRoutine());
        }

        public void OnSettingsClicked()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            LoadSceneClean(settingsSceneName);
        }

        public void OnCreditsClicked()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            LoadSceneClean(creditsSceneName);
        }

        public void OnQuitClicked()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private IEnumerator PlayTransitionRoutine()
        {
            Time.timeScale = 1f;

            if (transitionOverlayRoot != null)
            {
                transitionOverlayRoot.SetActive(true);
                transitionOverlayRoot.transform.SetAsLastSibling();
            }

            if (transitionStatusText != null)
            {
                transitionStatusText.text = "CARGANDO CINTA #01...";
                Color tc = transitionStatusText.color;
                tc.a = 0f;
                transitionStatusText.color = tc;
            }

            float dur = Mathf.Max(0.45f, playTransitionDuration);
            float elapsed = 0f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / dur);

                if (transitionFadeImage != null)
                {
                    float alpha = Mathf.Clamp01(u * 1.35f);
                    transitionFadeImage.color = new Color(0.01f, 0.012f, 0.01f, alpha);
                }

                if (transitionStaticBar != null)
                {
                    RectTransform rt = transitionStaticBar.rectTransform;
                    float y = Mathf.Repeat(elapsed * 2.8f, 1f);
                    rt.anchorMin = new Vector2(0f, y);
                    rt.anchorMax = new Vector2(1f, y);
                    rt.sizeDelta = new Vector2(0f, Mathf.Lerp(24f, 6f, u));
                    float flick = 0.14f + 0.14f * Mathf.PerlinNoise(elapsed * 45f, 0.5f);
                    transitionStaticBar.color = new Color(0.88f, 0.90f, 0.86f, flick * (1f - u * 0.4f));
                }

                if (transitionStatusText != null)
                {
                    float ta = Mathf.Clamp01((u - 0.12f) * 2.4f);
                    float flick = 0.82f + 0.18f * Mathf.PerlinNoise(elapsed * 26f, 2.2f);
                    transitionStatusText.color = new Color(0.92f, 0.94f, 0.88f, ta * flick);
                }

                if (MenuAudioController.Instance != null)
                {
                    MenuAudioController.Instance.FadeOutAmbient(1f - u);
                }

                yield return null;
            }

            LoadSceneClean(playSceneName);
        }

        private void LoadSceneClean(string sceneName)
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (!string.IsNullOrWhiteSpace(sceneName) && Application.CanStreamedLevelBeLoaded(sceneName))
            {
                SceneManager.LoadScene(sceneName);
            }
            else
            {
                Debug.LogError($"[MainMenuController] Escena '{sceneName}' no encontrada en EditorBuildSettings.");
                isTransitioning = false;
                SetButtonsInteractable(true);
            }
        }

        private void SetButtonsInteractable(bool state)
        {
            if (playButton != null) playButton.interactable = state;
            if (settingsButton != null) settingsButton.interactable = state;
            if (creditsButton != null) creditsButton.interactable = state;
            if (quitButton != null) quitButton.interactable = state;
        }
    }
}
