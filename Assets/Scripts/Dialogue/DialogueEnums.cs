/// <summary>Whether a dialogue owns the player's attention (blocking) or plays as a light subtitle.</summary>
public enum DialogueBlockMode
{
    Blocking = 0,
    NonBlocking = 1
}

/// <summary>How much player input a blocking dialogue takes away.</summary>
public enum DialogueInputPreset
{
    None = 0,
    /// <summary>Standing NPC conversation: no movement, look, interaction, inventory or stand-up.</summary>
    FullLock = 1,
    /// <summary>Seated conversation (sofa / TV): look stays free, no movement, stand-up, interaction or inventory.</summary>
    SeatedConversation = 2
}

/// <summary>Who is speaking; controls typography, speaker line, typewriter and blips.</summary>
public enum DialogueLineKind
{
    ExternalSpeech = 0,
    InternalMonologue = 1
}

/// <summary>How a blocking line moves on to the next one.</summary>
public enum DialogueAdvanceMode
{
    Manual = 0,
    Timed = 1
}
