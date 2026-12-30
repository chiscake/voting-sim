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

    /// <summary>
    /// Picks the prefab at <paramref name="modelIndex"/> for the given sex, clamped to the
    /// catalog bounds so a stale or out-of-range index still resolves to a valid model.
    /// </summary>
    public GameObject GetPrefab(bool male, int modelIndex)
    {
        GameObject[] prefabs = GetPrefabs(male);
        if (prefabs == null || prefabs.Length == 0)
            return null;

        int clamped = Mathf.Clamp(modelIndex, 0, prefabs.Length - 1);
        return prefabs[clamped];
    }
}
