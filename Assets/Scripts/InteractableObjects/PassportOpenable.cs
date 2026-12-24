using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

/// <summary>
/// Open/close for the Shared passport (F toggles via <see cref="ISecondaryInteractable"/>; E picks it up).
/// CoverFront rides the spine arc: its edge moves along a curve of constant length (pi * d, d = half the
/// closed cover spacing) while it rotates, so the covers separate by the spine width when open instead of
/// pivoting on a single point. The Spine mesh is rebuilt from the same arc every frame, so it stays a
/// continuous strip from the CoverBack edge to the CoverFront edge (half round closed, flat open).
/// The same mesh carries a second (paper) submesh: two rectangles that share one edge on the spine arc and
/// reach the spine edges of PageRight and PageLeft, so the open spread shows only page-coloured surfaces.
/// Layout expected from Passport.fbx: book extends -X from the spine, thickness along Y, spine axis Z.
/// Start Open also previews the open pose in Edit Mode so Scene View matches Play.
/// </summary>
[ExecuteAlways]
public class PassportOpenable : MonoBehaviour, ISecondaryInteractable
{
    [SerializeField] private Transform hinge;
    [SerializeField] private Transform coverBack;
    [SerializeField] private MeshFilter spine;
    [SerializeField] private BoxCollider spineCollider;
    [SerializeField] [Range(0f, 180f)] private float openAngleDegrees = 180f;
    [SerializeField] private bool startOpen;
    [SerializeField] private string openPromptText = "[F] Открыть паспорт";
    [SerializeField] private string closePromptText = "[F] Закрыть паспорт";
    [SerializeField] [Min(0.05f)] private float openCloseDuration = 0.45f;
    [SerializeField] private AnimationCurve openCloseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] [Range(8, 64)] private int spineSegments = 28;

    private const float MinAlpha = 1e-3f;

    // Keeps the gutter rectangles clear of the spine's own inner skin so the two never z-fight.
    private const float GutterLift = 0.0003f;

    private bool _initialized;
    private Transform[] _posedRoots;
    private Vector3[] _posedRootInitialPositions;
    private Quaternion[] _posedRootInitialRotations;
    private Vector3 _closedCenterLocal;
    private Vector3 _closedHingePosition;
    private Quaternion _closedHingeRotation;
    private float _halfGap;
    private float _spineX;
    private float _spineBackY;
    private float _spineCenterZ;
    private float _spineHalfHeight;
    private float _spineThickness;
    private Mesh _spineMesh;
    private Mesh _authoredSpineMesh;
    private Transform _pageLeft;
    private Transform _pageRight;
    private Vector3 _pageRightEdge0;
    private Vector3 _pageRightEdge1;
    private Vector3 _pageLeftLocalEdge0;
    private Vector3 _pageLeftLocalEdge1;
    private bool _hasPages;
    private float _progress;
    private bool _isOpen;

    public bool IsOpen => _isOpen;
    public bool IsAnimating => !Mathf.Approximately(_progress, _isOpen ? 1f : 0f);
    public float Progress => _progress;
    public Transform Hinge => hinge;
    public Transform CoverBack => coverBack;

    private void Awake()
    {
        if (IsPrefabAsset())
            return;

        ApplyStartPose();
        if (GetComponent<PassportDataPage>() == null)
            gameObject.AddComponent<PassportDataPage>();
    }

    /// <summary>
    /// True when this component lives inside a Prefab Asset on disk (Project window selection, reimport,
    /// domain reload) rather than in a scene. Edit Mode preview must never create, move or destroy objects
    /// there: Unity refuses it ("Destroying assets is not permitted", "Setting the parent of a transform
    /// which resides in a Prefab Asset is disabled"). Scene instances and Prefab Mode contents (staging
    /// scene, not persistent) return false, so their preview keeps working.
    /// </summary>
    private bool IsPrefabAsset()
    {
#if UNITY_EDITOR
        if (UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.EditorUtility.IsPersistent(gameObject))
            return true;
#endif
        return !gameObject.scene.IsValid();
    }

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && !IsPrefabAsset())
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            EditorSceneManager.sceneSaved -= OnSceneSaved;
            EditorSceneManager.sceneSaved += OnSceneSaved;
            ApplyStartPose();
        }
#endif
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && !IsPrefabAsset())
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            EditorSceneManager.sceneSaved -= OnSceneSaved;
            RestoreClosedPreview();
        }
#endif
    }

    private void OnDestroy()
    {
        RestoreAuthoredSpineMesh();
        ReleaseSpineMesh();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying || IsPrefabAsset())
            return;

        EditorApplication.delayCall -= ApplyEditorPreviewDelayed;
        EditorApplication.delayCall += ApplyEditorPreviewDelayed;
    }

    private void ApplyEditorPreviewDelayed()
    {
        if (this == null || Application.isPlaying || IsPrefabAsset())
            return;

        ApplyStartPose();
        var page = GetComponent<PassportDataPage>();
        if (page != null)
            page.RefreshEditorPreview();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (IsPrefabAsset())
            return;

        if (state == PlayModeStateChange.ExitingEditMode)
            RestoreClosedPreview();
    }

    private void OnSceneSaving(Scene scene, string path)
    {
        if (!Application.isPlaying && !IsPrefabAsset())
            RestoreClosedPreview();
    }

    private void OnSceneSaved(Scene scene)
    {
        if (!Application.isPlaying && !IsPrefabAsset())
            ApplyStartPose();
    }
#endif

    private void ApplyStartPose()
    {
        if (!Application.isPlaying && IsPrefabAsset())
            return;

        EnsureInitialized();
        EnsureRuntimeSpineMesh();
        _isOpen = startOpen;
        _progress = startOpen ? 1f : 0f;
        ApplyPose(_progress);
    }

    private void EnsureRuntimeSpineMesh()
    {
        if (spine != null && _spineMesh != null)
            spine.sharedMesh = _spineMesh;
    }

    private void RestoreClosedPreview()
    {
        if (!_initialized || IsPrefabAsset())
            return;

        _isOpen = false;
        _progress = 0f;
        ApplyPose(0f);
        RestoreAuthoredSpineMesh();
    }

    private void RestoreAuthoredSpineMesh()
    {
        if (spine != null && _authoredSpineMesh != null)
            spine.sharedMesh = _authoredSpineMesh;
    }

    private void ReleaseSpineMesh()
    {
        if (_spineMesh == null)
            return;

        if (Application.isPlaying)
            Destroy(_spineMesh);
        else
            DestroyImmediate(_spineMesh);
        _spineMesh = null;
    }

    private void Update()
    {
        if (!Application.isPlaying || !IsAnimating)
            return;

        float target = _isOpen ? 1f : 0f;
        _progress = Mathf.MoveTowards(_progress, target, Time.deltaTime / Mathf.Max(0.05f, openCloseDuration));
        ApplyPose(_progress);
    }

    public string GetSecondaryPrompt()
    {
        return _isOpen ? closePromptText : openPromptText;
    }

    public bool CanSecondaryInteract(PlayerController player)
    {
        return isActiveAndEnabled;
    }

    public void SecondaryInteract(PlayerController player)
    {
        Toggle();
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
        {
            if (_posedRoots == null || _posedRootInitialPositions == null || _posedRootInitialRotations == null)
                CachePosedRoots();
            return;
        }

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

        _pageLeft = FindDeep(transform, "PageLeft");
        _pageRight = FindDeep(transform, "PageRight");

        if (spine != null)
        {
            spine.transform.localPosition = Vector3.zero;
            spine.transform.localRotation = Quaternion.identity;
            spine.transform.localScale = Vector3.one;
            if (_authoredSpineMesh == null)
                _authoredSpineMesh = spine.sharedMesh;
            _spineMesh = new Mesh { name = "PassportSpineRuntime", hideFlags = HideFlags.DontSave };
            _spineMesh.MarkDynamic();
            spine.sharedMesh = _spineMesh;
            CachePageEdges();
        }

        CachePosedRoots();

        _initialized = true;
    }

    /// <summary>
    /// The root Transform is the authored placement (where the passport lies closed) and is never moved by
    /// pose playback. The open preview offsets only the visual/collider children in root-local space, so a
    /// prefab instantiated at the origin (before the designer drags it) or reloaded while Start Open is on
    /// can never snap its root back to (0, 0, 0).
    /// </summary>
    private void CachePosedRoots()
    {
        Transform visual = transform.Find("Visual");
        Transform colliders = transform.Find("Colliders");

        if (visual == null && colliders == null)
        {
            var roots = new System.Collections.Generic.List<Transform>(transform.childCount);
            for (int i = 0; i < transform.childCount; i++)
                roots.Add(transform.GetChild(i));
            _posedRoots = roots.ToArray();
        }
        else
        {
            _posedRoots = visual != null && colliders != null
                ? new[] { visual, colliders }
                : new[] { visual != null ? visual : colliders };
        }

        _posedRootInitialPositions = new Vector3[_posedRoots.Length];
        _posedRootInitialRotations = new Quaternion[_posedRoots.Length];
        for (int i = 0; i < _posedRoots.Length; i++)
        {
            _posedRootInitialPositions[i] = _posedRoots[i].localPosition;
            _posedRootInitialRotations[i] = _posedRoots[i].localRotation;
        }

        _closedCenterLocal = transform.InverseTransformPoint(RendererCenter());
    }

    private Vector3 RendererCenter()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return transform.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds.center;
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

        // Closed, the spine stays on the side. Opening turns the book 90 degrees
        // so the reading pose shows one page above the other. The turn happens in
        // root-local space so the root Transform itself stays at its authored placement.
        Quaternion turn = Quaternion.AngleAxis(eased * 90f, Vector3.up);
        Vector3 turnOffset = _closedCenterLocal - turn * _closedCenterLocal;
        if (_posedRoots != null)
        {
            for (int i = 0; i < _posedRoots.Length; i++)
            {
                Transform posed = _posedRoots[i];
                if (posed == null)
                    continue;
                posed.localPosition = turnOffset + turn * _posedRootInitialPositions[i];
                posed.localRotation = turn * _posedRootInitialRotations[i];
            }
        }
    }

    /// <summary>End of an arc of fixed length that starts at the origin heading +X and turns left by alpha.</summary>
    private static Vector2 ArcEnd(float alpha, float arcLength)
    {
        if (alpha < MinAlpha)
            return new Vector2(arcLength, 0f);
        float r = arcLength / alpha;
        return new Vector2(r * Mathf.Sin(alpha), r * (1f - Mathf.Cos(alpha)));
    }

    /// <summary>
    /// Spine-side top edges of the two page surfaces that face up when the passport is open:
    /// PageRight's +Y face and PageLeft's -Y face (it hangs under CoverFront and flips with it).
    /// </summary>
    private void CachePageEdges()
    {
        _hasPages = false;
        if (_pageLeft == null || _pageRight == null)
            return;
        var left = _pageLeft.GetComponent<MeshFilter>();
        var right = _pageRight.GetComponent<MeshFilter>();
        if (left == null || right == null || left.sharedMesh == null || right.sharedMesh == null)
            return;

        Bounds rb = right.sharedMesh.bounds;
        Bounds lb = left.sharedMesh.bounds;
        Transform space = spine.transform;
        _pageRightEdge0 = space.InverseTransformPoint(_pageRight.TransformPoint(new Vector3(rb.max.x, rb.max.y, rb.min.z)));
        _pageRightEdge1 = space.InverseTransformPoint(_pageRight.TransformPoint(new Vector3(rb.max.x, rb.max.y, rb.max.z)));
        _pageLeftLocalEdge0 = new Vector3(lb.max.x, lb.min.y, lb.min.z);
        _pageLeftLocalEdge1 = new Vector3(lb.max.x, lb.min.y, lb.max.z);
        _hasPages = true;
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
            Vector2 p = ArcPoint(alpha, arcLength, arcLength * i / n, out Vector2 toCenter);
            toCenters[i] = new Vector3(toCenter.x, toCenter.y, 0f);
            Vector2 outer = p - toCenter * half;
            Vector2 inner = p + toCenter * half;
            verts[i * 4 + 0] = new Vector3(_spineX + outer.x, _spineBackY + outer.y, zMin);
            verts[i * 4 + 1] = new Vector3(_spineX + outer.x, _spineBackY + outer.y, zMax);
            verts[i * 4 + 2] = new Vector3(_spineX + inner.x, _spineBackY + inner.y, zMin);
            verts[i * 4 + 3] = new Vector3(_spineX + inner.x, _spineBackY + inner.y, zMax);
        }

        // Unique vertices per face keep the edges crisp. Submesh 0 = navy (outer + end caps), 1 = paper.
        var fv = new System.Collections.Generic.List<Vector3>(n * 16 + 16);
        var navy = new System.Collections.Generic.List<int>(n * 18 + 6);
        var paper = new System.Collections.Generic.List<int>(n * 6 + 12);
        var uvs = new System.Collections.Generic.List<Vector2>(n * 16 + 16);

        for (int i = 0; i < n; i++)
        {
            int a = i * 4, b = (i + 1) * 4;
            Vector3 inward = (toCenters[i] + toCenters[i + 1]).normalized;
            AddQuad(fv, navy, uvs, verts[a + 0], verts[b + 0], verts[b + 1], verts[a + 1], -inward);
            AddQuad(fv, paper, uvs, verts[a + 2], verts[b + 2], verts[b + 3], verts[a + 3], inward);
            AddQuad(fv, navy, uvs, verts[a + 0], verts[b + 0], verts[b + 2], verts[a + 2], Vector3.back);
            AddQuad(fv, navy, uvs, verts[a + 1], verts[b + 1], verts[b + 3], verts[a + 3], Vector3.forward);
        }

        // Collider must follow the thin spine shell only. The open-pose gutter rectangles ramp from the
        // thin PageRight up to the thick PageLeft and would inflate BodySpine into a wall that steals hover.
        Bounds shellBounds = Encapsulate(fv);

        int gutterStart = fv.Count;
        Vector3 gutterUp = Vector3.up;
        if (_hasPages)
            gutterUp = AddGutterRectangles(fv, paper, uvs, alpha, arcLength, half);

        _spineMesh.Clear();
        _spineMesh.subMeshCount = 2;
        _spineMesh.SetVertices(fv);
        _spineMesh.SetUVs(0, uvs);
        _spineMesh.SetTriangles(navy, 0);
        _spineMesh.SetTriangles(paper, 1);
        _spineMesh.RecalculateNormals();
        if (fv.Count > gutterStart)
        {
            // The gutter should shade like the flat pages it joins; its geometric tilt would otherwise read as a
            // dark, SSAO-noisy strip.
            var normals = _spineMesh.normals;
            for (int i = gutterStart; i < normals.Length; i++)
                normals[i] = gutterUp;
            _spineMesh.normals = normals;
        }

        _spineMesh.RecalculateBounds();

        if (spineCollider != null)
            FitSpineCollider(shellBounds);
    }

    private static Bounds Encapsulate(System.Collections.Generic.List<Vector3> verts)
    {
        var b = new Bounds(verts[0], Vector3.zero);
        for (int i = 1; i < verts.Count; i++)
            b.Encapsulate(verts[i]);
        return b;
    }

    /// <summary>
    /// Two rectangles sharing the edge at the middle of the spine arc (on its inner surface): one reaches the
    /// spine edge of PageRight, the other the spine edge of PageLeft. Closed, both edges coincide and the
    /// rectangles collapse; open, they form the page-coloured gutter between the two page surfaces.
    /// </summary>
    private Vector3 AddGutterRectangles(
        System.Collections.Generic.List<Vector3> fv,
        System.Collections.Generic.List<int> paper,
        System.Collections.Generic.List<Vector2> uvs,
        float alpha, float arcLength, float half)
    {
        Vector3 l0 = spine.transform.InverseTransformPoint(_pageLeft.TransformPoint(_pageLeftLocalEdge0));
        Vector3 l1 = spine.transform.InverseTransformPoint(_pageLeft.TransformPoint(_pageLeftLocalEdge1));

        Vector2 mid = ArcPoint(alpha, arcLength, arcLength * 0.5f, out Vector2 toCenter) + toCenter * (half + GutterLift);
        float z0 = 0.5f * (_pageRightEdge0.z + l0.z);
        float z1 = 0.5f * (_pageRightEdge1.z + l1.z);
        var m0 = new Vector3(_spineX + mid.x, _spineBackY + mid.y, z0);
        var m1 = new Vector3(_spineX + mid.x, _spineBackY + mid.y, z1);
        Vector3 up = new Vector3(toCenter.x, toCenter.y, 0f);

        AddFacingQuad(fv, paper, uvs, _pageRightEdge0, m0, m1, _pageRightEdge1, up);
        AddFacingQuad(fv, paper, uvs, m0, l0, l1, m1, up);
        return up;
    }

    private static void AddFacingQuad(
        System.Collections.Generic.List<Vector3> verts,
        System.Collections.Generic.List<int> tris,
        System.Collections.Generic.List<Vector2> uvs,
        Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 side)
    {
        Vector3 n = Vector3.Cross(p1 - p0, p3 - p0);
        if (n.sqrMagnitude < 1e-14f)
            return;
        // The face must point to the open side of the book (away from the spine's centre of curvature
        // when closed, i.e. along "up" when open).
        AddQuad(verts, tris, uvs, p0, p1, p2, p3, Vector3.Dot(n, side) >= 0f ? n : -n);
    }

    private static Vector2 ArcPoint(float alpha, float arcLength, float s, out Vector2 toCenter)
    {
        if (alpha < MinAlpha)
        {
            toCenter = Vector2.up;
            return new Vector2(s, 0f);
        }

        float r = arcLength / alpha;
        float phi = s / r;
        toCenter = new Vector2(-Mathf.Sin(phi), Mathf.Cos(phi));
        return new Vector2(r * Mathf.Sin(phi), r * (1f - Mathf.Cos(phi)));
    }

    /// <summary>Adds a quad whose front face (clockwise as seen from the front, Unity convention) points along desiredNormal.</summary>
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
        for (int k = 0; k < 4; k++)
            uvs.Add(new Vector2(0.25f, 0.5f));

        // For triangle (a, b, c) Unity's front-face normal is cross(b - a, c - a).
        Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
        if (Vector3.Dot(n, desiredNormal) >= 0f)
        {
            tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
            tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3);
        }
        else
        {
            tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
            tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2);
        }
    }

    private void FitSpineCollider(Bounds b)
    {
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
