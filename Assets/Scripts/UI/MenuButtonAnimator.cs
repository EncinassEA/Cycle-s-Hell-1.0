using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using CyclesHell.Audio;

namespace CyclesHell.UI
{
    /// <summary>
    /// Animación fluida de hover/clic para los botones grandes del Menú Principal (estilo cinta 2004):
    /// - Hover: desliza +14px a la derecha, escala a 1.05x, enciende el borde lateral izquierdo,
    ///   muestra el indicador "▶ " y reproduce sonido de hover.
    /// - Clic: destello/rebote breve + sonido mecánico.
    /// </summary>
    public class MenuButtonAnimator : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerClickHandler
    {
        [Header("Referencias Visuales")]
        [SerializeField] private RectTransform animatedContentRect;
        [SerializeField] private UnityEngine.UI.Image backgroundImage;
        [SerializeField] private UnityEngine.UI.Image leftAccentBar;
        [SerializeField] private TMP_Text labelText;
        [SerializeField] private string baseLabel = "JUGAR";
        [SerializeField] private bool isPlayStartButton = false;

        [Header("Animación")]
        [SerializeField] private float hoverSlideX = 14f;
        [SerializeField] private float hoverScale = 1.05f;
        [SerializeField] private float smoothSpeed = 14f;

        [Header("Colores (Estética 2004 Sombría)")]
        [SerializeField] private Color idleBgColor = new Color(0.05f, 0.055f, 0.06f, 0.68f);
        [SerializeField] private Color hoverBgColor = new Color(0.14f, 0.06f, 0.065f, 0.86f);
        [SerializeField] private Color clickFlashBgColor = new Color(0.38f, 0.14f, 0.14f, 0.95f);

        [SerializeField] private Color idleAccentColor = new Color(0.62f, 0.64f, 0.60f, 0.55f);
        [SerializeField] private Color hoverAccentColor = new Color(0.88f, 0.22f, 0.18f, 1.0f);

        [SerializeField] private Color idleTextColor = new Color(0.84f, 0.85f, 0.80f, 0.92f);
        [SerializeField] private Color hoverTextColor = new Color(0.98f, 0.97f, 0.92f, 1.0f);

        private bool isHovered;
        private float clickFlashTimer;
        private float pressBounceTimer;
        private Vector2 baseContentPos;
        private Vector3 baseScale = Vector3.one;

        private void Awake()
        {
            if (animatedContentRect == null) animatedContentRect = GetComponent<RectTransform>();
            if (backgroundImage == null) backgroundImage = GetComponent<UnityEngine.UI.Image>();
            if (animatedContentRect != null)
            {
                baseContentPos = animatedContentRect.anchoredPosition;
                baseScale = animatedContentRect.localScale;
            }
            ApplyLabel(false);
        }

        private void OnDisable()
        {
            isHovered = false;
            clickFlashTimer = 0f;
            pressBounceTimer = 0f;
            if (animatedContentRect != null)
            {
                animatedContentRect.anchoredPosition = baseContentPos;
                animatedContentRect.localScale = baseScale;
            }
            ApplyLabel(false);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (isHovered) return;
            isHovered = true;
            ApplyLabel(true);
            if (MenuAudioController.Instance != null)
            {
                MenuAudioController.Instance.PlayHoverSfx();
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isHovered = false;
            ApplyLabel(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pressBounceTimer = 0.14f;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            clickFlashTimer = 0.22f;
            if (MenuAudioController.Instance != null)
            {
                if (isPlayStartButton) MenuAudioController.Instance.PlayStartGameSfx();
                else MenuAudioController.Instance.PlayClickSfx();
            }
        }

        private void ApplyLabel(bool hovered)
        {
            if (labelText == null) return;
            labelText.text = hovered ? $">  {baseLabel}" : baseLabel;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float k = 1f - Mathf.Exp(-smoothSpeed * dt);

            if (clickFlashTimer > 0f) clickFlashTimer = Mathf.Max(0f, clickFlashTimer - dt);
            if (pressBounceTimer > 0f) pressBounceTimer = Mathf.Max(0f, pressBounceTimer - dt);

            if (animatedContentRect != null)
            {
                Vector2 targetPos = baseContentPos + new Vector2(isHovered ? hoverSlideX : 0f, 0f);
                animatedContentRect.anchoredPosition = Vector2.Lerp(animatedContentRect.anchoredPosition, targetPos, k);

                float scaleMult = pressBounceTimer > 0f ? 0.98f : (isHovered ? hoverScale : 1.0f);
                animatedContentRect.localScale = Vector3.Lerp(animatedContentRect.localScale, baseScale * scaleMult, k);
            }

            if (backgroundImage != null)
            {
                Color targetBg = clickFlashTimer > 0f ? clickFlashBgColor : (isHovered ? hoverBgColor : idleBgColor);
                backgroundImage.color = Color.Lerp(backgroundImage.color, targetBg, k);
            }

            if (leftAccentBar != null)
            {
                Color targetAcc = isHovered || clickFlashTimer > 0f ? hoverAccentColor : idleAccentColor;
                leftAccentBar.color = Color.Lerp(leftAccentBar.color, targetAcc, k);
            }

            if (labelText != null)
            {
                Color targetTxt = isHovered || clickFlashTimer > 0f ? hoverTextColor : idleTextColor;
                labelText.color = Color.Lerp(labelText.color, targetTxt, k);
            }
        }
    }
}
