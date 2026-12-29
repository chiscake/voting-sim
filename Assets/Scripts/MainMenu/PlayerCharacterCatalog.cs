using UnityEngine;

/// <summary>
/// Player models offered in character creation. The rest of the roster stays reserved for NPCs.
/// The index inside the array is what <see cref="PlayerData.selectedModelIndex"/> stores.
/// </summary>
[CreateAssetMenu(fileName = "PlayerCharacterCatalog", menuName = "Voting Sim/Player Character Catalog", order = 21)]
public class PlayerCharacterCatalog : ScriptableObject
{
    [SerializeField] private GameObject[] malePrefabs;
    [SerializeField] private GameObject[] femalePrefabs;

    public GameObject[] GetPrefabs(bool male) => male ? malePrefabs : femalePrefabs;
}
