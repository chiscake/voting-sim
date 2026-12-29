using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Prints <see cref="MenuConfig"/> texts onto the desk sheets and the wall poster.
/// </summary>
[DisallowMultipleComponent]
public class MenuConfigBinder : MonoBehaviour
{
    [SerializeField] private MenuConfig config;
    [SerializeField] private TMP_Text[] titles;
    [SerializeField] private TMP_Text creditsRoles;
    [SerializeField] private TMP_Text creditsNames;
    [SerializeField] private TMP_Text creditsSignatures;
    [SerializeField] private TMP_Text creditsAttribution;

    private void Awake()
    {
        Apply();
    }

    public void Apply()
    {
        if (config == null)
            return;

        for (int i = 0; titles != null && i < titles.Length; i++)
        {
            if (titles[i] != null)
                titles[i].text = config.gameTitle;
        }

        var roles = new StringBuilder();
        var names = new StringBuilder();
        var signatures = new StringBuilder();
        for (int i = 0; config.credits != null && i < config.credits.Length; i++)
        {
            roles.Append(config.credits[i].role).Append('\n');
            names.Append(config.credits[i].name).Append('\n');
            signatures.Append("__________\n");
        }

        if (creditsRoles != null)
            creditsRoles.text = roles.ToString();
        if (creditsNames != null)
            creditsNames.text = names.ToString();
        if (creditsSignatures != null)
            creditsSignatures.text = signatures.ToString();
        if (creditsAttribution != null)
            creditsAttribution.text = config.attribution;
    }
}
