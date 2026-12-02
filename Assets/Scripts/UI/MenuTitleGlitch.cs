using TMPro;
using UnityEngine;

namespace CyclesHell.UI
{
    /// <summary>
    /// Efecto sutil de cinta VHS desgastada en el título principal ("CYCLE'S HELL"):
    /// micro-parpadeos irregulares de opacidad y ligerísimo desplazamiento horizontal ocasional.
    /// </summary>
    public class MenuTitleGlitch : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private RectTransform ghostShadowRect;
        [SerializeField] private float maxJitterPx = 4.5f;
        [SerializeField] private float minAlpha = 0.78f;

        private RectTransform rectTransform;
        private Vector2 baseAnchoredPos;
        private Vector2 ghostBasePos;
        private Color baseColor = new Color(0.93f, 0.93f, 0.88f, 1f);

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            if (titleText == null) titleText = GetComponent<TMP_Text>();
            if (rectTransform != null) baseAnchoredPos = rectTransform.anchoredPosition;
            if (ghostShadowRect != null) ghostBasePos = ghostShadowRect.anchoredPosition;
            if (titleText != null) baseColor = titleText.color;
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            float n = Mathf.PerlinNoise(t * 11.5f, 1.7f);
            float spike = Mathf.PerlinNoise(t * 28f, 6.4f);

            bool glitchBurst = spike > 0.84f;
            float alpha = glitchBurst
                ? Mathf.Lerp(minAlpha, 0.92f, n)
                : Mathf.Lerp(0.90f, 1.0f, n);

            if (titleText != null)
            {
                Color c = baseColor;
                c.a = alpha;
                titleText.color = c;
            }

            if (rectTransform != null)
            {
                float dx = glitchBurst ? ((spike - 0.84f) / 0.16f) * (Mathf.Sin(t * 95f) * maxJitterPx) : 0f;
                rectTransform.anchoredPosition = baseAnchoredPos + new Vector2(dx, 0f);
            }

            if (ghostShadowRect != null)
            {
                float gx = glitchBurst ? Mathf.Cos(t * 80f) * (maxJitterPx * 1.4f) : Mathf.Sin(t * 3.1f) * 1.2f;
                ghostShadowRect.anchoredPosition = ghostBasePos + new Vector2(gx, 0f);
            }
        }
    }
}
