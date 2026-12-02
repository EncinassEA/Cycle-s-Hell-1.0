using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace CyclesHell.UI
{
    /// <summary>
    /// Controlador de créditos animados estilo Star Wars para "Creditos.unity":
    /// - Texto en Canvas World Space inclinado (~52° en X) subiendo hacia la profundidad hasta desvanecerse.
    /// - Mantener Espacio o Clic izquierdo acelera el desplazamiento (3.8x).
    /// - Botón siempre accesible "Volver al Menú" y tecla Esc.
    /// - Al finalizar el recorrido (~52s), regresa automáticamente a "SampleScene" con cursor libre y visible.
    /// 100% Unity 6, URP y exclusivamente UnityEngine.InputSystem.
    /// </summary>
    public class StarWarsCreditsController : MonoBehaviour
    {
        [Header("Navegación y Escena Destino")]
        [SerializeField] private string mainMenuSceneName = "SampleScene";
        [SerializeField] private UnityEngine.UI.Button backButton;
        [SerializeField] private TMP_Text speedStatusText;

        [Header("Scroll en Perspectiva (Estilo Star Wars)")]
        [SerializeField] private RectTransform crawlContentRect;
        [SerializeField] private float startLocalY = -12.5f;
        [SerializeField] private float endLocalY = 44.0f;
        [SerializeField] private float normalSpeedUnitsPerSec = 1.08f; // ~52 segundos completos
        [SerializeField] private float fastForwardMultiplier = 3.8f;

        [Header("Fade y Música Ambiental Oscura")]
        [SerializeField] private UnityEngine.UI.Image screenFadeImage;
        public AudioClip creditsMusicClip;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.45f;

        private InputAction backAction;
        private InputAction boostKeyAction;
        private InputAction boostMouseAction;

        private AudioSource musicSource;
        private AudioClip proceduralDarkClip;
        private float currentY;
        private float introFadeTimer;
        private float outroFadeTimer;
        private bool finishing;
        private bool returning;

        private void Awake()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameSettingsManager.ApplySavedSettings();

            backAction = new InputAction("CreditsEscape", InputActionType.Button, "<Keyboard>/escape");
            boostKeyAction = new InputAction("CreditsBoostKey", InputActionType.Button, "<Keyboard>/space");
            boostMouseAction = new InputAction("CreditsBoostMouse", InputActionType.Button, "<Mouse>/leftButton");

            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.playOnAwake = false;
            musicSource.loop = true;
            musicSource.spatialBlend = 0f;
            musicSource.volume = musicVolume;

            if (creditsMusicClip == null)
            {
                proceduralDarkClip = CreateDarkSpaceAmbientClip();
            }
            musicSource.clip = creditsMusicClip != null ? creditsMusicClip : proceduralDarkClip;
        }

        private void OnEnable()
        {
            backAction?.Enable();
            boostKeyAction?.Enable();
            boostMouseAction?.Enable();
            if (backButton != null) backButton.onClick.AddListener(ReturnToMainMenu);
        }

        private void OnDisable()
        {
            backAction?.Disable();
            boostKeyAction?.Disable();
            boostMouseAction?.Disable();
            if (backButton != null) backButton.onClick.RemoveListener(ReturnToMainMenu);
        }

        private void OnDestroy()
        {
            backAction?.Dispose();
            boostKeyAction?.Dispose();
            boostMouseAction?.Dispose();
            if (proceduralDarkClip != null) Destroy(proceduralDarkClip);
        }

        private void Start()
        {
            currentY = startLocalY;
            if (crawlContentRect != null)
            {
                Vector3 p = crawlContentRect.localPosition;
                p.y = currentY;
                crawlContentRect.localPosition = p;
            }

            if (musicSource != null && musicSource.clip != null && !musicSource.isPlaying)
            {
                musicSource.Play();
            }
        }

        private void Update()
        {
            if (returning) return;

            if (backAction != null && backAction.WasPressedThisFrame())
            {
                ReturnToMainMenu();
                return;
            }

            float dt = Time.unscaledDeltaTime;

            // Fade-in inicial (1.1s)
            if (!finishing && introFadeTimer < 1.1f)
            {
                introFadeTimer += dt;
                if (screenFadeImage != null)
                {
                    Color c = screenFadeImage.color;
                    c.a = Mathf.Clamp01(1f - (introFadeTimer / 1.1f));
                    screenFadeImage.color = c;
                }
            }

            bool boosting = (boostKeyAction != null && boostKeyAction.IsPressed())
                         || (boostMouseAction != null && boostMouseAction.IsPressed() && !IsPointerOverBackButton());

            if (speedStatusText != null)
            {
                speedStatusText.text = boosting
                    ? ">> ACELERANDO (x3.8)   |   [ESC] MENÚ PRINCIPAL"
                    : "MANTÉN [ESPACIO] O [CLIC] PARA ACELERAR   |   [ESC] MENÚ PRINCIPAL";
            }

            if (!finishing)
            {
                float speed = normalSpeedUnitsPerSec * (boosting ? fastForwardMultiplier : 1f);
                currentY += speed * dt;

                if (crawlContentRect != null)
                {
                    Vector3 p = crawlContentRect.localPosition;
                    p.y = currentY;
                    crawlContentRect.localPosition = p;
                }

                if (currentY >= endLocalY)
                {
                    finishing = true;
                    outroFadeTimer = 0f;
                }
            }
            else
            {
                outroFadeTimer += dt;
                float u = Mathf.Clamp01(outroFadeTimer / 1.4f);
                if (screenFadeImage != null)
                {
                    Color c = screenFadeImage.color;
                    c.a = u;
                    screenFadeImage.color = c;
                }
                if (musicSource != null)
                {
                    musicSource.volume = musicVolume * (1f - u);
                }
                if (u >= 1f)
                {
                    ReturnToMainMenu();
                }
            }
        }

        private bool IsPointerOverBackButton()
        {
            if (backButton == null || Mouse.current == null) return false;
            RectTransform rt = backButton.GetComponent<RectTransform>();
            if (rt == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, Mouse.current.position.ReadValue(), null);
        }

        public void ReturnToMainMenu()
        {
            if (returning) return;
            returning = true;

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

        private static AudioClip CreateDarkSpaceAmbientClip()
        {
            const int sr = 22050;
            const float dur = 14.0f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint rng = 20040404u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = t / dur;
                // Acorde oscuro lento en Re menor (D2, A2, F3) con respiración espacial
                float pad = Mathf.Sin(2f * Mathf.PI * 73.42f * t) * 0.24f
                          + Mathf.Sin(2f * Mathf.PI * 110.00f * t) * 0.16f
                          + Mathf.Sin(2f * Mathf.PI * 174.61f * t) * (0.08f + 0.05f * Mathf.Sin(2f * Mathf.PI * (1f / dur) * t))
                          + Mathf.Sin(2f * Mathf.PI * 36.71f * t) * 0.22f;
                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float w = ((rng & 0xFFFF) / 32768f) - 1f;
                lp = lp * 0.94f + w * 0.06f;
                float edge = Mathf.Clamp01(Mathf.Min(u * 30f, (1f - u) * 30f));
                data[i] = Mathf.Clamp((pad + lp * 0.55f) * (0.85f + 0.15f * edge), -0.88f, 0.88f);
            }
            AudioClip c = AudioClip.Create("Procedural_CreditsDarkAmbient", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
