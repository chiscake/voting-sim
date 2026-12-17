using UnityEngine;

/// <summary>
/// Open/close for the Shared passport (E toggles via <see cref="IInteractable"/>).
/// CoverFront rides the spine arc: its edge moves along a curve of constant length (pi * d, d = half the
/// closed cover spacing) while it rotates, so the covers separate by the spine width when open instead of
/// pivoting on a single point. The Spine mesh is rebuilt from the same arc every frame, so it stays a
/// continuous strip from the CoverBack edge to the CoverFront edge (half round closed, flat open).
/// Layout expected from Passport.fbx: book extends -X from the spine, thickness along Y, spine axis Z.
/// </summary>
public class PassportOpenable : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform hinge;
    [SerializeField] private Transform coverBack;
    [SerializeField] private MeshFilter spine;
    [SerializeField] private BoxCollider spineCollider;
    [SerializeField] [Range(0f, 180f)] private float openAngleDegrees = 180f;
    [SerializeField] private bool startOpen;
    [SerializeField] private string openPromptText = "[E] Open passport";
    [SerializeField] private string closePromptText = "[E] Close passport";
    [SerializeField] [Min(0.05f)] private float openCloseDuration = 0.45f;
    [SerializeField] private AnimationCurve openCloseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] [Range(8, 64)] private int spineSegments = 28;

    private const float MinAlpha = 1e-3f;

    private bool _initialized;
    private Vector3 _closedHingePosition;
    private Quaternion _closedHingeRotation;
    private float _halfGap;
    private float _spineX;
    private float _spineBackY;
    private float _spineCenterZ;
    private float _spineHalfHeight;
    private float _spineThickness;
    private Mesh _spineMesh;
    private float _progress;
    private bool _isOpen;

    public bool IsOpen => _isOpen;
    public bool IsAnimating => !Mathf.Approximately(_progress, _isOpen ? 1f : 0f);
    public float Progress => _progress;
    public Transform Hinge => hinge;
    public Transform CoverBack => coverBack;

    private void Awake()
    {
        EnsureInitialized();
        _isOpen = startOpen;
        _progress = startOpen ? 1f : 0f;
        ApplyPose(_progress);
    }

    private void OnDestroy()
    {
        if (_spineMesh != null)
            Destroy(_spineMesh);
    }

    private void Update()
    {
        if (!IsAnimating)
            return;

        float target = _isOpen ? 1f : 0f;
        _progress = Mathf.MoveTowards(_progress, target, Time.deltaTime / Mathf.Max(0.05f, openCloseDuration));
        ApplyPose(_progress);
    }

    public string GetInteractPrompt()
    {
        return _isOpen ? closePromptText : openPromptText;
    }

    public void Interact(PlayerController player)
    {
        Toggle();
        if (player != null && player.interactionPromptText != null)
            player.interactionPromptText.text = GetInteractPrompt();
    }

    public void Toggle()
    {
        SetOpen(!_isOpen, instant: false);
    }

    public void SetOpen(bool open, bool instant = true)
    {
        EnsureInitialized();
        _isOpen = open;
        if (instant)
        {
            _progress = open ? 1f : 0f;
            ApplyPose(_progress);
        }
    }

    /// <summary>Forces a pose without changing the open/closed target (editor verification).</summary>
    public void SetProgress(float progress01)
    {
        EnsureInitialized();
        _progress = Mathf.Clamp01(progress01);
        ApplyPose(_progress);
    }

    public void EnsureInitialized()
    {
        if (_initialized)
            return;

        if (hinge == null)
            hinge = FindDeep(transform, "CoverFront");
        if (coverBack == null)
            coverBack = FindDeep(transform, "CoverBack");
        if (spine == null)
        {
            Transform s = FindDeep(transform, "Spine");
            if (s != null)
                spine = s.GetComponent<MeshFilter>();
        }

        if (hinge == null || coverBack == null)
        {
            Debug.LogError("PassportOpenable needs CoverFront and CoverBack", this);
            enabled = false;
            return;
        }

        _closedHingePosition = hinge.localPosition;
        _closedHingeRotation = hinge.localRotation;

        var backFilter = coverBack.GetComponent<MeshFilter>();
        Bounds back = backFilter != null && backFilter.sharedMesh != null
            ? backFilter.sharedMesh.bounds
            : new Bounds(new Vector3(-0.044f, 0f, 0f), new Vector3(0.088f, 0.0005f, 0.125f));
        if (back.center.x > 0f)
            Debug.LogWarning("PassportOpenable expects the book to extend toward -X from the spine", this);

        _halfGap = Mathf.Max(0.0005f, (_closedHingePosition.y - coverBack.localPosition.y) * 0.5f);
        _spineX = _closedHingePosition.x;
        _spineBackY = coverBack.localPosition.y;
        _spineCenterZ = coverBack.localPosition.z + back.center.z;
        _spineHalfHeight = back.extents.z;
        _spineThickness = Mathf.Max(0.0002f, back.size.y);

        if (spine != null)
        {
            spine.transform.localPosition = Vector3.zero;
            spine.transform.localRotation = Quaternion.identity;
            spine.transform.localScale = Vector3.one;
            _spineMesh = new Mesh { name = "PassportSpineRuntime", hideFlags = HideFlags.DontSave };
            _spineMesh.MarkDynamic();
            spine.sharedMesh = _spineMesh;
        }

        _initialized = true;
    }

    private void ApplyPose(float progress01)
    {
        if (!_initialized || hinge == null)
            return;

        float eased = openCloseCurve != null ? openCloseCurve.Evaluate(Mathf.Clamp01(progress01)) : progress01;
        float theta = eased * openAngleDegrees * Mathf.Deg2Rad;
        float alpha = Mathf.PI - theta;
        float arcLength = Mathf.PI * _halfGap;

        Vector2 edge = ArcEnd(alpha, arcLength);
        hinge.localPosition = new Vector3(_spineX + edge.x, _spineBackY + edge.y, _closedHingePosition.z);
        hinge.localRotation = _closedHingeRotation * Quaternion.AngleAxis(-theta * Mathf.Rad2Deg, Vector3.forward);

        RebuildSpine(alpha, arcLength);
    }

    /// <summary>End of an arc of fixed length that starts at the origin heading +X and turns left by alpha.</summary>
    private static Vector2 ArcEnd(float alpha, float arcLength)
    {
        if (alpha < MinAlpha)
            return new Vector2(arcLength, 0f);
        float r = arcLength / alpha;
        return new Vector2(r * Mathf.Sin(alpha), r * (1f - Mathf.Cos(alpha)));
    }

    private void RebuildSpine(float alpha, float arcLength)
    {
        if (spine == null || _spineMesh == null)
            return;

        int n = spineSegments;
        int rows = n + 1;
        var verts = new Vector3[rows * 4];
        var toCenters = new Vector3[rows];
        float zMin = _spineCenterZ - _spineHalfHeight;
        float zMax = _spineCenterZ + _spineHalfHeight;
        float half = _spineThickness * 0.5f;

        for (int i = 0; i < rows; i++)
        {
            float s = arcLength * i / n;
            Vector2 p;
            Vector2 toCenter;
            if (alpha < MinAlpha)
            {
                p = new Vector2(s, 0f);
                toCenter = Vector2.up;
            }
            else
            {
                float r = arcLength / alpha;
                float phi = s / r;
                p = new Vector2(r * Mathf.Sin(phi), r * (1f - Mathf.Cos(phi)));
                toCenter = new Vector2(-Mathf.Sin(phi), Mathf.Cos(phi));
            }

            toCenters[i] = new Vector3(toCenter.x, toCenter.y, 0f);
            Vector2 outer = p - toCenter * half;
            Vector2 inner = p + toCenter * half;
            verts[i * 4 + 0] = new Vector3(_spineX + outer.x, _spineBackY + outer.y, zMin);
            verts[i * 4 + 1] = new Vector3(_spineX + outer.x, _spineBackY + outer.y, zMax);
            verts[i * 4 + 2] = new Vector3(_spineX + inner.x, _spineBackY + inner.y, zMin);
            verts[i * 4 + 3] = new Vector3(_spineX + inner.x, _spineBackY + inner.y, zMax);
        }

        // Faces are flat-shaded per quad strip; emit unique vertices per face for crisp edges.
        var fv = new System.Collections.Generic.List<Vector3>(n * 16 + 8);
        var tris = new System.Collections.Generic.List<int>(n * 24 + 12);
        var uvs = new System.Collections.Generic.List<Vector2>(n * 16 + 8);

        for (int i = 0; i < n; i++)
        {
            int a = i * 4, b = (i + 1) * 4;
            // outer: o_z0, o_z1 ; inner: i_z0, i_z1
            Vector3 inward = (toCenters[i] + toCenters[i + 1]).normalized;
            AddQuad(fv, tris, uvs, verts[a + 0], verts[b + 0], verts[b + 1], verts[a + 1], -inward);
            AddQuad(fv, tris, uvs, verts[a + 2], verts[b + 2], verts[b + 3], verts[a + 3], inward);
            AddQuad(fv, tris, uvs, verts[a + 0], verts[b + 0], verts[b + 2], verts[a + 2], Vector3.back);
            AddQuad(fv, tris, uvs, verts[a + 1], verts[b + 1], verts[b + 3], verts[a + 3], Vector3.forward);
        }

        _spineMesh.Clear();
        _spineMesh.SetVertices(fv);
        _spineMesh.SetUVs(0, uvs);
        _spineMesh.SetTriangles(tris, 0);
        _spineMesh.RecalculateNormals();
        _spineMesh.RecalculateBounds();

        if (spineCollider != null)
            FitSpineCollider();
    }

    private static void AddQuad(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<int> tris,
        System.Collections.Generic.List<Vector2> uvs,
        Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 desiredNormal)
    {
        int i0 = verts.Count;
        verts.Add(p0);
        verts.Add(p1);
        verts.Add(p2);
        verts.Add(p3);
        uvs.Add(new Vector2(0.25f, 0.5f));
        uvs.Add(new Vector2(0.25f, 0.5f));
        uvs.Add(new Vector2(0.25f, 0.5f));
        uvs.Add(new Vector2(0.25f, 0.5f));

        Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
        bool flip = Vector3.Dot(n, desiredNormal) < 0f;
        if (!flip)
        {
            tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
            tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2);
        }
        else
        {
            tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3);
        }
    }

    private void FitSpineCollider()
    {
        Bounds b = _spineMesh.bounds;
        Transform src = spine.transform;
        Transform dst = spineCollider.transform;
        Vector3 min = Vector3.positiveInfinity;
        Vector3 max = Vector3.negativeInfinity;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sy = -1; sy <= 1; sy += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(sx, sy, sz));
            Vector3 local = dst.InverseTransformPoint(src.TransformPoint(corner));
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }

        spineCollider.center = (min + max) * 0.5f;
        spineCollider.size = Vector3.Max(max - min, new Vector3(0.002f, 0.002f, 0.002f));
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
