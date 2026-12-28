using TMPro;
using UnityEngine;

/// <summary>
/// Marks the current-task text field placed on the player's HUD canvas.
/// QuestGuideManager binds to it in every gameplay scene and hides it when there is no task text.
/// </summary>
[DisallowMultipleComponent]
public sealed class QuestGuideTaskTextView : MonoBehaviour
{
    [SerializeField] private TMP_Text taskText;

    public TMP_Text TaskText => taskText;
    public GameObject TaskPanel => gameObject;
}
