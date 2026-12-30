using System;
using UnityEngine;

/// <summary>
/// Editable texts of the main menu "passport desk": game title and the credits protocol.
/// </summary>
[CreateAssetMenu(fileName = "MenuConfig", menuName = "Voting Sim/Menu Config", order = 20)]
public class MenuConfig : ScriptableObject
{
    [Serializable]
    public struct CreditsRow
    {
        public string role;
        public string name;
        [Tooltip("Optional link (e.g. a GitHub profile). Shown as a clickable GitHub icon in the last column.")]
        public string linkUrl;
    }

    [Serializable]
    public struct CreditsAttribution
    {
        [Tooltip("Text before the link, e.g. \"3D-модели: \".")]
        public string prefix;
        [Tooltip("Clickable part, e.g. \"Quaternius\".")]
        public string linkText;
        [Tooltip("Text after the link, e.g. \" (CC0)\".")]
        public string suffix;
        public string url;
        [Tooltip("Small second line, e.g. \"персонажи, растительность, автомобили\".")]
        public string details;
    }

    public string gameTitle = "Симулятор выборов";

    public CreditsRow[] credits =
    {
        new CreditsRow { role = "Разработчик", name = "Олешкевич К.В.", linkUrl = "https://github.com/chiscake" },
        new CreditsRow { role = "Разработчик", name = "Соловьев А.В.", linkUrl = "https://github.com/ALTRONNICK" },
        new CreditsRow { role = "Руководитель", name = "Шапович Е.Г.", linkUrl = "" }
    };

    [Tooltip("Third-party credits printed under the table; free slots on the sheet are reserved for more entries.")]
    public CreditsAttribution[] attributions =
    {
        new CreditsAttribution
        {
            prefix = "3D-модели: ",
            linkText = "Quaternius",
            suffix = " (CC0)",
            url = "https://quaternius.com",
            details = "персонажи, растительность, автомобили"
        }
    };
}
