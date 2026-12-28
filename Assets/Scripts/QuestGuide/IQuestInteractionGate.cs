/// <summary>
/// Optional guard for interactables that can show a non-empty prompt while the main
/// action would still be a no-op (for example "take the ballot in hand" prompts).
/// PlayerInteractionHandler checks this before completing a QuestTarget step.
/// </summary>
public interface IQuestInteractionGate
{
    bool CanCompleteQuestInteraction(QuestInteractionTrigger trigger);
}
