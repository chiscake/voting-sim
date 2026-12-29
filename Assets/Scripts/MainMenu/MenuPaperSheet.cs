using UnityEngine;

/// <summary>
/// A sheet of paper with selectable rows, listed top to bottom.
/// </summary>
[DisallowMultipleComponent]
public class MenuPaperSheet : MonoBehaviour
{
    [SerializeField] private MenuPaperRow[] rows;

    public MenuPaperRow[] Rows => rows;
}
