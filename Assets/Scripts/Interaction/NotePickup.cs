using UnityEngine;

namespace CyclesHell.Interaction
{
    /// <summary>
    /// Expediente / Nota del laboratorio (Nov. 2004). Al presionar E abre el panel de lectura en pantalla.
    /// </summary>
    public class NotePickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string promptText = "[E] Leer Expediente";
        [SerializeField] private string noteTitle = "EXPEDIENTE #04-B — PROYECTO CICLO";
        [SerializeField] private string noteDate = "06 DE NOVIEMBRE DE 2004 — ANEXO DE LA CABAÑA";

        [TextArea(8, 20)]
        [SerializeField] private string noteContent =
            "EXPEDIENTE INTERNO — ACCESO RESTRINGIDO\n\n" +
            "Han pasado setenta y dos horas desde los últimos avistamientos de la aparición en la cabaña superior. " +
            "Las cintas MiniDV recuperadas muestran interferencias severas exactamente a las 23:14, " +
            "seguidas de pasos que no corresponden a ningún civil.\n\n" +
            "La entidad de la Fase III (Sujeto 04) reacciona violentamente ante la luz blanca directa, pero el espectro infrarrojo " +
            "de las cámaras portátiles permite rastrear su movimiento en la oscuridad.\n\n" +
            "Sellamos el acceso central al Sector B. La llave de respaldo quedó guardada en el Cuarto de Mantenimiento. " +
            "Si un investigador encuentra este informe: NO apague su cámara y revise su batería antes de avanzar.";

        public string GetInteractionPrompt(PlayerInteraction interactor) => promptText;

        public bool CanInteract(PlayerInteraction interactor) => interactor != null;

        public void Interact(PlayerInteraction interactor)
        {
            if (interactor == null) return;
            interactor.OpenNote(noteTitle, noteDate, noteContent);
        }
    }
}
