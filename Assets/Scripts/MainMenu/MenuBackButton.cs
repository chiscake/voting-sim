using UnityEngine;

/// <summary>
/// "Back" button printed on a menu form: returns the menu to the main sheet.
/// </summary>
public class MenuBackButton : MonoBehaviour
{
    public void Back()
    {
        var flow = FindAnyObjectByType<MenuFlowController>();
        if (flow != null)
            flow.ReturnToMainSheet();
    }
}
