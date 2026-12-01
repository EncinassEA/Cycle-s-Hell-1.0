using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CyclesHell.Dialogue
{
    [Serializable]
    public struct DialogueLine
    {
        public string speaker;
        [TextArea(2, 4)]
        public string text;
        public float duration;

        public DialogueLine(string speaker, string text, float duration = 4.5f)
        {
            this.speaker = speaker;
            this.text = text;
            this.duration = duration;
        }
    }

    /// <summary>
    /// Sistema de diálogos ligero estilo subtítulo VHS integrado al HUD_Core.
    /// - Muestra nombre del hablante + línea de diálogo en la parte inferior.
    /// - Avanza con [E] o automáticamente tras unos segundos.
    /// - Nunca congela ni bloquea la cámara ni el movimiento del jugador.
    /// Usa exclusivamente UnityEngine.InputSystem.
    /// </summary>
    public class DialogueSystem : MonoBehaviour
    {
        public static DialogueSystem Instance { get; private set; }

        [Header("Referencias UI (HUD_Core)")]
        [SerializeField] private GameObject subtitlePanelRoot;
        [SerializeField] private TMP_Text speakerNameText;
        [SerializeField] private TMP_Text dialogueBodyText;
        [SerializeField] private TMP_Text continueHintText;

        [Header("Ajustes")]
        [SerializeField] private float defaultLineDuration = 4.6f;

        private readonly Queue<DialogueLine> lineQueue = new Queue<DialogueLine>();
        private Action pendingOnComplete;
        private InputAction advanceAction;
        private AudioSource uiAudioSource;
        private AudioClip blipClip;

        private bool isShowing;
        private float lineTimer;
        private int lineShownFrame = -1;

        public bool IsDialogueActive => isShowing;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            advanceAction = new InputAction("AdvanceDialogue", InputActionType.Button, "<Keyboard>/e");

            uiAudioSource = gameObject.AddComponent<AudioSource>();
            uiAudioSource.playOnAwake = false;
            uiAudioSource.loop = false;
            uiAudioSource.spatialBlend = 0f;
            blipClip = CreateSubtleCueClip();

            if (subtitlePanelRoot != null)
            {
                subtitlePanelRoot.SetActive(false);
            }
        }

        private void OnEnable()
        {
            advanceAction?.Enable();
        }

        private void OnDisable()
        {
            advanceAction?.Disable();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            advanceAction?.Dispose();
            if (blipClip != null) Destroy(blipClip);
        }

        private void Update()
        {
            if (!isShowing || Time.timeScale <= 0.001f) return;

            lineTimer -= Time.deltaTime;
            bool pressedAdvance = Time.frameCount > lineShownFrame + 2 && advanceAction.WasPressedThisFrame();

            if (lineTimer <= 0f || pressedAdvance)
            {
                ShowNextLine();
            }
        }

        public void StartDialogue(DialogueLine[] lines, Action onComplete = null)
        {
            if (lines == null || lines.Length == 0)
            {
                onComplete?.Invoke();
                return;
            }

            lineQueue.Clear();
            for (int i = 0; i < lines.Length; i++)
            {
                lineQueue.Enqueue(lines[i]);
            }

            pendingOnComplete = onComplete;
            ShowNextLine();
        }

        public void ShowQuickLine(string speaker, string text, float duration = 4.2f)
        {
            StartDialogue(new[] { new DialogueLine(speaker, text, duration) });
        }

        public void CloseDialogue()
        {
            lineQueue.Clear();
            isShowing = false;
            if (subtitlePanelRoot != null)
            {
                subtitlePanelRoot.SetActive(false);
            }
            Action cb = pendingOnComplete;
            pendingOnComplete = null;
            cb?.Invoke();
        }

        private void ShowNextLine()
        {
            if (lineQueue.Count == 0)
            {
                CloseDialogue();
                return;
            }

            DialogueLine current = lineQueue.Dequeue();
            isShowing = true;
            lineShownFrame = Time.frameCount;
            lineTimer = current.duration > 0.4f ? current.duration : defaultLineDuration;

            if (subtitlePanelRoot != null && !subtitlePanelRoot.activeSelf)
            {
                subtitlePanelRoot.SetActive(true);
            }

            if (speakerNameText != null)
            {
                speakerNameText.text = string.IsNullOrWhiteSpace(current.speaker) ? "" : current.speaker.ToUpperInvariant();
            }

            if (dialogueBodyText != null)
            {
                dialogueBodyText.text = current.text ?? "";
            }

            if (continueHintText != null)
            {
                continueHintText.text = lineQueue.Count > 0 ? "[E] Siguiente" : "[E] Cerrar";
            }

            if (uiAudioSource != null && blipClip != null)
            {
                uiAudioSource.PlayOneShot(blipClip, 0.24f);
            }
        }

        private static AudioClip CreateSubtleCueClip()
        {
            const int sr = 22050;
            const float dur = 0.08f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 36f);
                data[i] = Mathf.Sin(2f * Mathf.PI * 640f * t) * env * 0.45f;
            }
            AudioClip c = AudioClip.Create("SFX_DialogueCue", n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
