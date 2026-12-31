using UnityEngine;

/// <summary>
/// Selects which header and stop-name text meshes are visible on a BusStop model
/// (supports Belarusian as primary and Russian as fallback).
/// </summary>
[DisallowMultipleComponent]
public class BusStopSign : MonoBehaviour
{
    public enum SignLanguage
    {
        Belarusian = 0,
        Russian = 1
    }

    public enum StopName
    {
        DDT = 0,
        Parkovaya = 1
    }

    private const string HeaderBy = "BusStop_Header_BY";
    private const string HeaderRu = "BusStop_Header_RU";
    private const string NameDdtBy = "BusStop_Name_DDT_BY";
    private const string NameDdtRu = "BusStop_Name_DDT_RU";
    private const string NameParkovayaBy = "BusStop_Name_Parkovaya_BY";
    private const string NameParkovayaRu = "BusStop_Name_Parkovaya_RU";

    [SerializeField] private SignLanguage language = SignLanguage.Belarusian;
    [SerializeField] private StopName stopName = StopName.DDT;

    public SignLanguage Language => language;
    public StopName CurrentStopName => stopName;

    private void Awake()
    {
        Apply();
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        if (UnityEditor.EditorUtility.IsPersistent(this))
            return;
#endif
        Apply();
    }

    /// <summary>Applies the chosen language and stop name by toggling the child sign meshes.</summary>
    [ContextMenu("Apply Sign")]
    public void Apply()
    {
        bool isBy = language == SignLanguage.Belarusian;
        bool isDdt = stopName == StopName.DDT;

        Transform[] children = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform child = children[i];
            if (child == transform)
                continue;

            switch (child.name)
            {
                case HeaderBy:
                    SetActiveIfChanged(child.gameObject, isBy);
                    break;
                case HeaderRu:
                    SetActiveIfChanged(child.gameObject, !isBy);
                    break;
                case NameDdtBy:
                    SetActiveIfChanged(child.gameObject, isBy && isDdt);
                    break;
                case NameDdtRu:
                    SetActiveIfChanged(child.gameObject, !isBy && isDdt);
                    break;
                case NameParkovayaBy:
                    SetActiveIfChanged(child.gameObject, isBy && !isDdt);
                    break;
                case NameParkovayaRu:
                    SetActiveIfChanged(child.gameObject, !isBy && !isDdt);
                    break;
            }
        }
    }

    public void Configure(SignLanguage targetLanguage, StopName targetStopName)
    {
        language = targetLanguage;
        stopName = targetStopName;
        Apply();
    }

    private static void SetActiveIfChanged(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }
}
