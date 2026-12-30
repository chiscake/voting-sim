using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shows the phone RT on a copy of the Screen mesh with planar 0..1 UVs over the AABB.
/// Prefers copying the imported Screen silhouette when the mesh is readable; otherwise
/// builds a planar AABB quad (no <c>get_vertices</c>) so scene loads never throw.
/// UV space is shared with PhoneScreenInputBridge (origin bottom-left, V up).
/// </summary>
[DisallowMultipleComponent]
public class PhoneScreenPresenter : MonoBehaviour
{
    private const float ScreenEmissionBoost = 1.15f;
    // Rendered right after PauseWorldDim (Transparent+900 = 3900) so the phone screen stays un-dimmed.
    public const int ScreenRenderQueue = 3910;

    [SerializeField] private Renderer screenRenderer;
    [SerializeField] private MeshFilter screenMeshFilter;
    [Tooltip("Local offset of the runtime PhoneScreenDisplayMesh along the screen normal (+Y) from the authored Screen mesh. Same role as TvScreenPresenter.displayMeshOffset.")]
    [SerializeField] private float displayMeshOffset = 0.0025f;

    private Material _runtimeMaterial;
    private GameObject _displayQuad;
    private BoxCollider _pickCollider;
    private MeshFilter _quadFilter;
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    /// <summary>AABB pick collider (not MeshCollider) — reliable vs walls / single-sided mesh misses.</summary>
    public Collider DisplayCollider => _pickCollider;
    public Transform DisplayTransform => _displayQuad != null ? _displayQuad.transform : transform;
    public Bounds DisplayLocalBounds { get; private set; }

    private void Awake()
    {
        EnsureDisplayReady();
    }

    /// <summary>
    /// Builds the display mesh if needed (safe to call before Awake order settles).
    /// </summary>
    public void EnsureDisplayReady()
    {
        if (screenRenderer == null)
            screenRenderer = GetComponent<Renderer>();
        if (screenMeshFilter == null)
            screenMeshFilter = GetComponent<MeshFilter>();

        CacheDisplayBoundsFromSource();

        if (_displayQuad == null)
            BuildDisplayMesh();

        HideAuthoredScreen();
    }

    private void OnDestroy()
    {
        if (_runtimeMaterial != null)
            Destroy(_runtimeMaterial);
        if (_displayQuad != null)
            Destroy(_displayQuad);
    }

    public void SetRenderTexture(RenderTexture texture)
    {
        EnsureDisplayReady();
        if (_runtimeMaterial == null || texture == null)
            return;

        BindTexture(_runtimeMaterial, texture);
    }

    public bool TryWorldPointToUv(Vector3 worldPoint, out Vector2 uv)
    {
        uv = default;
        Bounds b = DisplayLocalBounds;
        Vector3 local = DisplayTransform.InverseTransformPoint(worldPoint);

        float u = Mathf.InverseLerp(b.min.x, b.max.x, local.x);
        float v = Mathf.InverseLerp(b.min.z, b.max.z, local.z);
        if (b.size.z < 1e-5f)
            v = Mathf.InverseLerp(b.min.y, b.max.y, local.y);

        // Pose (90,180,0) mirrors the mesh relative to RT origin — flip U/V so UI reads
        // correctly and pointer UV stays locked to what the player sees.
        u = 1f - u;
        v = 1f - v;

        uv = new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
        return true;
    }

    /// <summary>
    /// Picks the display via Transform geometry (plane + AABB). Does not use PhysX —
    /// required while the phone modal runs at <c>timeScale=0</c>, when FixedUpdate never
    /// syncs the pose moved in <see cref="PhoneViewCameraAnchor"/> LateUpdate.
    /// </summary>
    public bool TryRaycastDisplay(Ray ray, float maxDistance, out Vector3 worldPoint, out Vector2 uv)
    {
        worldPoint = default;
        uv = default;

        Transform dt = DisplayTransform;
        Bounds b = DisplayLocalBounds;
        if (b.size.sqrMagnitude < 1e-12f)
            return false;

        // Display mesh is biased along local +Y (screen normal).
        Vector3 planePoint = dt.TransformPoint(b.center + new Vector3(0f, displayMeshOffset, 0f));
        var plane = new Plane(dt.up, planePoint);
        if (!plane.Raycast(ray, out float enter) || enter < 0f || enter > maxDistance)
            return false;

        worldPoint = ray.GetPoint(enter);
        Vector3 local = dt.InverseTransformPoint(worldPoint);

        // Slight pad so bezel / FOV edge clicks still register.
        float padX = Mathf.Max(0.001f, b.size.x * 0.03f);
        if (local.x < b.min.x - padX || local.x > b.max.x + padX)
            return false;

        bool useXy = b.size.z < 1e-5f;
        if (useXy)
        {
            float padY = Mathf.Max(0.001f, b.size.y * 0.03f);
            if (local.y < b.min.y - padY || local.y > b.max.y + padY)
                return false;
        }
        else
        {
            float padZ = Mathf.Max(0.001f, b.size.z * 0.03f);
            if (local.z < b.min.z - padZ || local.z > b.max.z + padZ)
                return false;
        }

        return TryWorldPointToUv(worldPoint, out uv);
    }

#if UNITY_EDITOR
    /// <summary>
    /// Drops edit-mode preview meshes/materials that must not be saved into the scene.
    /// </summary>
    public void CleanupEditorPreview()
    {
        if (Application.isPlaying)
            return;

        if (_displayQuad != null)
        {
            DestroyImmediate(_displayQuad);
            _displayQuad = null;
            _quadFilter = null;
            _pickCollider = null;
        }

        if (_runtimeMaterial != null)
        {
            DestroyImmediate(_runtimeMaterial);
            _runtimeMaterial = null;
        }

        if (screenRenderer != null)
            screenRenderer.enabled = true;

        var col = GetComponent<MeshCollider>();
        if (col != null)
            col.enabled = true;
    }
#endif

    private static void BindTexture(Material mat, RenderTexture texture)
    {
        ApplySelfLitColors(mat);

        if (mat.HasProperty(BaseMapId))
        {
            mat.SetTexture(BaseMapId, texture);
            mat.SetTextureScale(BaseMapId, Vector2.one);
            mat.SetTextureOffset(BaseMapId, Vector2.zero);
        }

        if (mat.HasProperty(MainTexId))
        {
            mat.SetTexture(MainTexId, texture);
            mat.SetTextureScale(MainTexId, Vector2.one);
            mat.SetTextureOffset(MainTexId, Vector2.zero);
        }
    }

    /// <summary>
    /// URP Unlit base + optional emission so the panel reads self-lit and ignores scene lights.
    /// </summary>
    private static void ApplySelfLitColors(Material mat)
    {
        Color glow = Color.white * ScreenEmissionBoost;

        if (mat.HasProperty(BaseColorId))
            mat.SetColor(BaseColorId, glow);
        if (mat.HasProperty(ColorId))
            mat.SetColor(ColorId, glow);

        if (mat.HasProperty(EmissionColorId))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor(EmissionColorId, glow);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
    }

    private void CacheDisplayBoundsFromSource()
    {
        if (screenMeshFilter == null || screenMeshFilter.sharedMesh == null)
            return;

        DisplayLocalBounds = screenMeshFilter.sharedMesh.bounds;
    }

    private void BuildDisplayMesh()
    {
        if (screenMeshFilter == null || screenMeshFilter.sharedMesh == null)
            return;

        Mesh source = screenMeshFilter.sharedMesh;
        CacheDisplayBoundsFromSource();
        Bounds b = DisplayLocalBounds;

        float forward = displayMeshOffset;
        Vector3 bias = new Vector3(0f, forward, 0f);

        Mesh mesh;
        if (source.isReadable)
            mesh = CreateDisplayMeshFromSource(source, b, bias);
        else
            mesh = CreatePlanarDisplayMesh(b, forward);

        if (_displayQuad != null)
            Destroy(_displayQuad);

        _displayQuad = new GameObject("PhoneScreenDisplayMesh");
        _displayQuad.transform.SetParent(transform, false);
        _displayQuad.layer = gameObject.layer;
        if (!Application.isPlaying)
            _displayQuad.hideFlags = HideFlags.DontSave;

        _quadFilter = _displayQuad.AddComponent<MeshFilter>();
        _quadFilter.sharedMesh = mesh;

        var quadRenderer = _displayQuad.AddComponent<MeshRenderer>();
        _runtimeMaterial = CreateUnlitScreenMaterial();
        quadRenderer.sharedMaterial = _runtimeMaterial;
        ConfigureDisplayRenderer(quadRenderer);

        // BoxCollider (not MeshCollider): world NonAlloc often returns Wall.* only when the
        // single-sided screen mesh is grazed/backfaced; AABB stays hittable and ignores order.
        Bounds meshBounds = mesh.bounds;
        Vector3 size = meshBounds.size;
        size.y = Mathf.Max(size.y, 0.006f);
        _pickCollider = _displayQuad.AddComponent<BoxCollider>();
        _pickCollider.center = meshBounds.center;
        _pickCollider.size = size;
    }

    private static Material CreateUnlitScreenMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Texture");

        var mat = new Material(shader) { name = "PhoneScreenRT_Runtime" };
        mat.renderQueue = ScreenRenderQueue;
        ApplySelfLitColors(mat);
        return mat;
    }

    private static void ConfigureDisplayRenderer(Renderer renderer)
    {
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    private void HideAuthoredScreen()
    {
        if (!Application.isPlaying)
            return;

        if (screenRenderer != null)
            screenRenderer.enabled = false;

        var originalCol = GetComponent<MeshCollider>();
        if (originalCol != null)
            originalCol.enabled = false;
    }

    private static Mesh CreateDisplayMeshFromSource(Mesh source, Bounds b, Vector3 bias)
    {
        Vector3[] srcVerts = source.vertices;
        Vector3[] verts = new Vector3[srcVerts.Length];
        Vector2[] uvs = new Vector2[srcVerts.Length];

        for (int i = 0; i < srcVerts.Length; i++)
        {
            Vector3 v = srcVerts[i] + bias;
            verts[i] = v;
            float u = Mathf.InverseLerp(b.min.x, b.max.x, srcVerts[i].x);
            float vv = Mathf.InverseLerp(b.min.z, b.max.z, srcVerts[i].z);
            if (b.size.z < 1e-5f)
                vv = Mathf.InverseLerp(b.min.y, b.max.y, srcVerts[i].y);
            // Match pose (90,180,0): RT U/V run opposite to authored mesh axes.
            uvs[i] = new Vector2(1f - u, 1f - vv);
        }

        var mesh = new Mesh { name = "PhoneScreenDisplayMesh" };
        mesh.vertices = verts;
        mesh.triangles = source.triangles;
        mesh.uv = uvs;
        if (source.normals != null && source.normals.Length == srcVerts.Length)
            mesh.normals = source.normals;
        else
            mesh.RecalculateNormals();

        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreatePlanarDisplayMesh(Bounds b, float forward)
    {
        bool useXy = b.size.z < 1e-5f;

        Vector3 v0, v1, v2, v3;
        if (useXy)
        {
            Vector3 bias = new Vector3(0f, 0f, forward);
            v0 = new Vector3(b.min.x, b.min.y, b.center.z) + bias;
            v1 = new Vector3(b.max.x, b.min.y, b.center.z) + bias;
            v2 = new Vector3(b.max.x, b.max.y, b.center.z) + bias;
            v3 = new Vector3(b.min.x, b.max.y, b.center.z) + bias;
        }
        else
        {
            float y = b.center.y + forward;
            v0 = new Vector3(b.min.x, y, b.min.z);
            v1 = new Vector3(b.max.x, y, b.min.z);
            v2 = new Vector3(b.max.x, y, b.max.z);
            v3 = new Vector3(b.min.x, y, b.max.z);
        }

        var mesh = new Mesh { name = "PhoneScreenDisplayMesh" };
        mesh.vertices = new[] { v0, v1, v2, v3 };
        // U/V flipped for pose (90,180,0) — same as CreateDisplayMeshFromSource.
        mesh.uv = new[]
        {
            new Vector2(1f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 0f),
            new Vector2(1f, 0f)
        };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}