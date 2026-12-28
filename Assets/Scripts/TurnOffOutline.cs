using UnityEngine;

public class TurnOffOutline : MonoBehaviour
{
    private Outline currentOutline;

    void Start()
    {
        currentOutline = GetComponent<Outline>();
        if (currentOutline != null && !QuestTarget.IsQuestHighlightedOutline(currentOutline))
            currentOutline.enabled = false;
    }
}
