using UnityEngine;

public class BallotHandItem : HandItemAction
{
    [Header("UI Reference")]
    [SerializeField] private BallotInspectUI inspectUI; // overlay-панель осмотра бюллетеня (аналог PassportInspectUI)

    private void Awake()
    {
        if (string.IsNullOrWhiteSpace(GetUsePrompt()))
        {
            usePrompt = "[ЛКМ] Осмотреть";
        }
    }

    public override void Use(PlayerController player)
    {
        if (inspectUI == null)
        {
            inspectUI = GetComponentInChildren<BallotInspectUI>(true);
        }

        if (inspectUI != null)
        {
            inspectUI.OpenInspection();
        }
        else
        {
            Debug.LogWarning("Внутри префаба бюллетеня не найден компонент BallotInspectUI!", this);
        }
    }
}
