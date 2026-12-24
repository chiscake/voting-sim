using UnityEngine;

/// <summary>
/// Ballot held in hand. Uses <see cref="InspectableHandItem"/> (same 3D camera-space inspection
/// mechanic as <see cref="PassportHandItem"/>) to smoothly bring the 3D A4 sheet in front of the
/// camera with its printed face (+Y) turned toward the player and its header (+Z) upright.
/// </summary>
public class BallotHandItem : InspectableHandItem
{
    private static readonly Quaternion PrintedFaceToCamera = Quaternion.Euler(-90f, 0f, 0f);

    private BallotSheetView _sheetView;

    protected override void Awake()
    {
        if (string.IsNullOrWhiteSpace(usePrompt))
            usePrompt = "[ЛКМ] Осмотреть";

        base.Awake();
        _sheetView = GetComponent<BallotSheetView>();
    }

    protected override Vector3 GetInspectPivotLocal() => Vector3.zero;

    protected override Quaternion GetInspectBaseRotation() => PrintedFaceToCamera;

    protected override void OnInspectStart()
    {
        if (_sheetView == null)
            _sheetView = GetComponent<BallotSheetView>();
        if (_sheetView != null)
            _sheetView.BindAndRefresh();
    }
}
