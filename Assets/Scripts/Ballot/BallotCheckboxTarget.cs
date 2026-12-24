using UnityEngine;

/// <summary>
/// Attached to each checkbox BoxCollider on <see cref="BallotSheetView"/> so booth raycasts
/// can identify which row (0..candidates-1 or against-all) is hovered or clicked.
/// </summary>
public class BallotCheckboxTarget : MonoBehaviour
{
    public int RowIndex { get; private set; }
    public BallotSheetView Sheet { get; private set; }

    public void Initialize(BallotSheetView sheet, int rowIndex)
    {
        Sheet = sheet;
        RowIndex = rowIndex;
    }
}
