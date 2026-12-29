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
    }

    public string gameTitle = "Симулятор выборов";

    public CreditsRow[] credits =
    {
        new CreditsRow { role = "Председатель комиссии", name = "Команда voting-sim" },
        new CreditsRow { role = "Секретарь комиссии", name = "—" },
        new CreditsRow { role = "Член комиссии", name = "—" },
        new CreditsRow { role = "Художник по 3D-моделям", name = "Quaternius" }
    };

    [TextArea(2, 4)]
    public string attribution = "3D-модели: Quaternius (CC0)\nhttps://quaternius.com/";
}
