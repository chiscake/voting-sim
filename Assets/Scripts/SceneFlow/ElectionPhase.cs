/// <summary>Фаза прохождения, в которой объект/переход активен.</summary>
public enum ElectionPhase
{
    Any = 0,
    OnlyBeforeVoting = 1,
    OnlyAfterVoting = 2
}

public static class ElectionPhaseUtility
{
    /// <summary>True, если бюллетень уже опущен в урну.</summary>
    public static bool IsAfterVoting =>
        ElectionSession.Instance != null && ElectionSession.Instance.IsBallotCastInUrn;

    public static bool IsSatisfied(ElectionPhase phase)
    {
        switch (phase)
        {
            case ElectionPhase.OnlyBeforeVoting:
                return !IsAfterVoting;
            case ElectionPhase.OnlyAfterVoting:
                return IsAfterVoting;
            default:
                return true;
        }
    }
}
