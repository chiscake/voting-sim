/// <summary>
/// Optional secondary action on F (pickAction) for world objects, e.g. opening/closing the passport
/// while E picks it up. Prompts use the "[F] ..." prefix, same style as IInteractable prompts.
/// </summary>
public interface ISecondaryInteractable
{
    string GetSecondaryPrompt();
    bool CanSecondaryInteract(PlayerController player);
    void SecondaryInteract(PlayerController player);
}
