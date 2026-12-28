using UnityEngine;

/// <summary>Отключает объект, если текущая фаза прохождения не совпадает с visibleInPhase.</summary>
public class ScenePhaseVisibility : MonoBehaviour
{
    [SerializeField] private ElectionPhase visibleInPhase = ElectionPhase.OnlyBeforeVoting;

    private void Awake()
    {
        if (!ElectionPhaseUtility.IsSatisfied(visibleInPhase))
            gameObject.SetActive(false);
    }
}
