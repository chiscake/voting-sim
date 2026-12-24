using UnityEngine;

/// <summary>
/// Passport in hand. The shared inspection (<see cref="InspectableHandItem"/>) moves it from the hand to the
/// centre in front of the camera; the passport adds its own part: it turns so the open spread faces the player
/// and opens (PassportOpenable on the passport root, the same opening as the world passport; PassportDataPage fills
/// the inner pages and shows them while open).
/// The component sits disabled on the shared world prefab (Assets/Art/Shared/Prefabs/Passport.prefab); the inventory
/// instantiates that prefab into the hand, disables its world parts and enables this component.
/// </summary>
public class PassportHandItem : InspectableHandItem
{
    [Header("Passport")]
    [Tooltip("Root of the 3D passport model. Leave empty on the shared Passport prefab (the root itself is the model); " +
             "otherwise found by child name \"PassportModel\", falling back to this transform.")]
    [SerializeField] private Transform passportModel;
    [Tooltip("Opens/closes the model. Found on the model root when empty.")]
    [SerializeField] private PassportOpenable openable;
    [Tooltip("Cover opening angle, degrees (PassportOpenable uses 180 for the world passport).")]
    [SerializeField] [Range(0f, 180f)] private float openAngleDegrees = 180f;

    private Transform _model;
    private bool _openStarted;

    // Centre of the open spread, in root space (root = the passport model itself).
    private Vector3 _spreadCenterLocal;
    // Root rotation (camera space) that puts the open spread face-on to the camera with upright text.
    private Quaternion _spreadFacingLocal = Quaternion.identity;
    private bool _spreadMeasured;

    protected override void Awake()
    {
        base.Awake();
        ResolveModel();
    }

    protected override Vector3 GetInspectPivotLocal() => _spreadCenterLocal;

    protected override Quaternion GetInspectBaseRotation() => _spreadFacingLocal;

    protected override void OnInspectStart()
    {
        ResolveModel();
        MeasureSpread();
        ApplyOpenAngle();
        _openStarted = false;
    }

    protected override void OnInspectProgressChanged(float progress, bool inspecting)
    {
        if (openable == null || !inspecting || _openStarted)
            return;

        // Start opening once the passport is mostly in front of the camera, or immediately if the move is instant.
        if (progress >= 0.5f || InspectTransitionSpeed <= 0.0001f)
        {
            openable.SetOpen(true, instant: false);
            _openStarted = true;
        }
    }

    protected override void OnInspectStop()
    {
        if (openable != null)
            openable.SetOpen(false, instant: false);
        _openStarted = false;
    }

    protected override void OnInspectReturned()
    {
        if (openable != null && (openable.IsOpen || openable.Progress > 0f))
            openable.SetOpen(false, instant: true);
    }

    private void ResolveModel()
    {
        if (_model == null)
            _model = passportModel != null ? passportModel : transform.Find("PassportModel");
        if (_model == null)
            _model = transform;

        if (openable == null)
            openable = _model.GetComponent<PassportOpenable>();
        if (openable == null)
            openable = GetComponentInChildren<PassportOpenable>(true);
    }

    private void ApplyOpenAngle()
    {
        if (openable == null)
            return;
        var field = typeof(PassportOpenable).GetField("openAngleDegrees",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (field != null)
            field.SetValue(openable, openAngleDegrees);
    }

    /// <summary>
    /// Measures the open spread on the model: its centre in root space and the root rotation (camera space)
    /// that turns the page normal toward the camera and the text top toward screen up.
    /// </summary>
    private void MeasureSpread()
    {
        if (_spreadMeasured || _model == null)
            return;

        Transform pageRight = FindDeep(_model, "PageRight");
        Transform coverBack = FindDeep(_model, "CoverBack");

        // Fallback values measured on the shared Passport prefab (root = model).
        _spreadCenterLocal = new Vector3(-0.044f, 0.0003f, -0.0478f);
        _spreadFacingLocal = Quaternion.Euler(90f, 180f, 0f);

        if (pageRight == null || coverBack == null || openable == null)
        {
            _spreadMeasured = true;
            return;
        }

        float saved = openable.Progress;
        openable.SetProgress(1f);

        Bounds b = new Bounds();
        bool has = false;
        foreach (var r in _model.GetComponentsInChildren<Renderer>())
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        if (has)
            _spreadCenterLocal = transform.InverseTransformPoint(b.center);

        // Printed side of the data page is PageRight's +Y; text top points along PageRight's +X
        // (see PassportDataPage.RightTextUp).
        Vector3 normalRoot = transform.InverseTransformDirection(pageRight.up).normalized;
        Vector3 textUpRoot = transform.InverseTransformDirection(pageRight.right).normalized;

        // Rotation that maps normalRoot -> camera back (0,0,-1) and textUpRoot -> camera up (0,1,0).
        Quaternion from = Quaternion.LookRotation(normalRoot, textUpRoot);
        Quaternion to = Quaternion.LookRotation(Vector3.back, Vector3.up);
        _spreadFacingLocal = to * Quaternion.Inverse(from);

        openable.SetProgress(saved);
        _spreadMeasured = true;
    }

    private static Transform FindDeep(Transform parent, string childName)
    {
        if (parent.name == childName)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), childName);
            if (found != null)
                return found;
        }
        return null;
    }
}
