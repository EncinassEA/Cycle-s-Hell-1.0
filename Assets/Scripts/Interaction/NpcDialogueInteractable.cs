using UnityEngine;
using UnityEngine.Events;
using CyclesHell.AI;
using CyclesHell.Dialogue;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Permite hablar con un compañero tras las rejas con [E] sin congelar al jugador.
    /// Se desactiva automáticamente si el compañero vinculado ya fue liberado y está siguiendo al detective.
    /// </summary>
    public class NpcDialogueInteractable : MonoBehaviour, IInteractable
    {
        [Header("Interacción")]
        [SerializeField] private string promptText = "[E] Hablar con compañero";
        [SerializeField] private AllyFollower linkedAlly;
        [SerializeField] private bool disableOnceFollowing = true;

        [Header("Líneas de Diálogo")]
        [SerializeField] private DialogueLine[] firstDialogueLines;
        [SerializeField] private DialogueLine[] repeatDialogueLines;

        [Header("Evento al Hablar")]
        [SerializeField] private UnityEvent onFirstSpoken;

        private bool hasSpokenOnce;

        public string GetInteractionPrompt(PlayerInteraction interactor) => promptText;

        public bool CanInteract(PlayerInteraction interactor)
        {
            if (interactor == null) return false;
            if (disableOnceFollowing && linkedAlly != null && linkedAlly.IsFollowing) return false;
            return true;
        }

        public void Interact(PlayerInteraction interactor)
        {
            if (!CanInteract(interactor)) return;

            DialogueLine[] lines = (!hasSpokenOnce || repeatDialogueLines == null || repeatDialogueLines.Length == 0)
                ? firstDialogueLines
                : repeatDialogueLines;

            bool firstTime = !hasSpokenOnce;
            hasSpokenOnce = true;

            if (DialogueSystem.Instance != null && lines != null && lines.Length > 0)
            {
                DialogueSystem.Instance.StartDialogue(lines);
            }
            else if (lines != null && lines.Length > 0)
            {
                interactor.ShowStatusMessage($"{lines[0].speaker}: {lines[0].text}");
            }

            if (firstTime)
            {
                onFirstSpoken?.Invoke();
                Level4CellsManager.Instance?.NotifySpokeToCompanion();
                Level5EscapeManager.Instance?.NotifySpokeToCompanion2();
            }
        }
    }
}
