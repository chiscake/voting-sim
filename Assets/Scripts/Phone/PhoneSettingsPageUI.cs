using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Settings page of the phone, shared by the main menu and the in-game pause.
/// </summary>
public class PhoneSettingsPageUI : MonoBehaviour
{
    [SerializeField] private Selectable firstSelected;

    /// <summary>Host-specific "back". Without a host the phone returns to the pause page.</summary>
    public Action BackHandler { get; set; }

    public void Back()
    {
        if (BackHandler != null)
        {
            BackHandler();
            return;
        }

        var phone = FindAnyObjectByType<PhoneUIController>();
        if (phone != null)
            phone.Show(PhoneScreenId.Pause);
    }

    public void SelectFirst()
    {
        if (firstSelected != null && firstSelected.isActiveAndEnabled && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(firstSelected.gameObject);
    }
}
