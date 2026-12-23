using UnityEngine;
using UnityEngine.Events;

public class HandItemAction : MonoBehaviour
{
    [Header("Prompt")]
    [SerializeField] protected string usePrompt = "[ЛКМ] Осмотреть";

    [Header("Action")]
    [SerializeField] private UnityEvent onUseItem;

    public virtual string GetUsePrompt() => usePrompt;

    public virtual void Use(PlayerController player)
    {
        onUseItem?.Invoke();
    }
}
