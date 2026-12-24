using UnityEngine;

/// <summary>
/// Legacy world-passport interaction. The old 2D inspection overlay (PassportInspectUI) was removed;
/// the Shared passport opens with F (PassportOpenable) and is picked up with E.
/// </summary>
public class PassportInteractable : MonoBehaviour, IInteractable
{
    [SerializeField] private string promptText = "[E] Осмотреть паспорт";

    public string GetInteractPrompt()
    {
        return promptText;
    }

    public void Interact(PlayerController player)
    {
        var openable = GetComponent<PassportOpenable>();
        if (openable == null)
            openable = GetComponentInParent<PassportOpenable>();
        if (openable != null)
            openable.Toggle();
    }
}