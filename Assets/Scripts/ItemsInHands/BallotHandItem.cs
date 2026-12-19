using UnityEngine;

public class BallotHandItem : HandItemAction
{
    private BallotUI ballotUI;

    private void Awake()
    {
        ballotUI = GetComponentInChildren<BallotUI>(true);
    }

    public override void Use(PlayerController player)
    {
        if (ballotUI == null)
        {
            ballotUI = GetComponentInChildren<BallotUI>(true);
        }

        if (ballotUI != null)
        {
            ballotUI.OpenInspection();
        }
        else
        {
            Debug.LogWarning("Внутри префаба бюллетеня не найден компонент BallotUI!");
        }
    }
}
