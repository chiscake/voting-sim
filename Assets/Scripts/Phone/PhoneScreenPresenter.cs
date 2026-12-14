using UnityEngine;

/// <summary>
/// Shows the phone RT on a runtime display mesh with planar 0..1 UVs over the Screen AABB.
/// Geometry is built from <see cref="Mesh.bounds"/> only — never reads imported mesh vertices
/// (Phone.fbx Screen keeps Read/Write off).
/// UV space is shared with PhoneScreenInputBridge (origin bottom-left, V up).
/// </summary>
[DisallowMultipleComponent]
public class PhoneScreenPresenter : MonoBehaviour
{
    [SerializeField] private Renderer screenRenderer;
    [SerializeField] private MeshFilter screenMeshFilter;

    private Material _runtimeMaterial;
    private GameObject _displayQuad;
    private MeshCollider _quadCollider;
    private MeshFilter _quadFilter;
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    public Collider DisplayCollider => _quadCollider;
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

        // Bounds come from the imported mesh AABB (no CPU vertex access required).
        CacheDisplayBoundsFromSource();

        if (_displayQuad == null)
            BuildDisplayMesh();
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

        if (_runtimeMaterial.HasProperty(BaseColorId))
            _runtimeMaterial.SetColor(BaseColorId, Color.white);
        if (_runtimeMaterial.HasProperty(ColorId))
            _runtimeMaterial.SetColor(ColorId, Color.white);

        // No scale/offset flips — RT orientation must already be correct.
        if (_runtimeMaterial.HasProperty(BaseMapId))
        {
            _runtimeMaterial.SetTexture(BaseMapId, texture);
            _runtimeMaterial.SetTextureScale(BaseMapId, Vector2.one);
            _runtimeMaterial.SetTextureOffset(BaseMapId, Vector2.zero);
        }

        if (_runtimeMaterial.HasProperty(MainTexId))
        {
            _runtimeMaterial.SetTexture(MainTexId, texture);
            _runtimeMaterial.SetTextureScale(MainTexId, Vector2.one);
            _runtimeMaterial.SetTextureOffset(MainTexId, Vector2.zero);
        }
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

        uv = new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
        return true;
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

        CacheDisplayBoundsFromSource();
        Bounds b = DisplayLocalBounds;

        // Runtime mesh from AABB only — imported Screen is non-readable (isReadable false).
        Mesh mesh = CreatePlanarDisplayMesh(b);

        if (_displayQuad != null)
            Destroy(_displayQuad);

        _displayQuad = new GameObject("PhoneScreenDisplayMesh");
        _displayQuad.transform.SetParent(transform, false);
        _displayQuad.layer = gameObject.layer;

        _quadFilter = _displayQuad.AddComponent<MeshFilter>();
        _quadFilter.sharedMesh = mesh;

        var quadRenderer = _displayQuad.AddComponent<MeshRenderer>();
        // Clone shared off-screen mat (or a fresh Unlit) so RT binds never touch the asset.
        if (screenRenderer != null && screenRenderer.sharedMaterial != null)
        {
            _runtimeMaterial = new Material(screenRenderer.sharedMaterial)
            {
                name = "PhoneScreenRT_Runtime"
            };
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Texture");
            _runtimeMaterial = new Material(shader) { name = "PhoneScreenRT_Runtime" };
        }

        if (_runtimeMaterial.HasProperty(BaseColorId))
            _runtimeMaterial.SetColor(BaseColorId, Color.white);
        quadRenderer.sharedMaterial = _runtimeMaterial;

        _quadCollider = _displayQuad.AddComponent<MeshCollider>();
        _quadCollider.sharedMesh = mesh;

        if (screenRenderer != null)
            screenRenderer.enabled = false;

        var originalCol = GetComponent<MeshCollider>();
        if (originalCol != null)
            originalCol.enabled = false;
    }

    /// <summary>
    /// Builds a readable runtime quad matching the Screen AABB with planar 0..1 UVs.
    /// Default plane is XZ (phone Screen); thin-in-Z meshes fall back to XY — same as UV mapping.
    /// </summary>
    private static Mesh CreatePlanarDisplayMesh(Bounds b)
    {
        // Slight forward bias avoids z-fighting with the disabled original Screen renderer.
        float forward = Mathf.Max(b.extents.y, 0.0005f) * 0.05f + 0.0005f;
        bool useXy = b.size.z < 1e-5f;

        Vector3 v0, v1, v2, v3;
        if (useXy)
        {
            // Thin-in-Z: span XY; bias along +Z (matches TryWorldPointToUv Y→V mapping).
            Vector3 bias = new Vector3(0f, 0f, forward);
            v0 = new Vector3(b.min.x, b.min.y, b.center.z) + bias;
            v1 = new Vector3(b.max.x, b.min.y, b.center.z) + bias;
            v2 = new Vector3(b.max.x, b.max.y, b.center.z) + bias;
            v3 = new Vector3(b.min.x, b.max.y, b.center.z) + bias;
        }
        else
        {
            // XZ plane with small Y thickness; bias along +Y (same as previous vertex copy path).
            float y = b.center.y + forward;
            v0 = new Vector3(b.min.x, y, b.min.z);
            v1 = new Vector3(b.max.x, y, b.min.z);
            v2 = new Vector3(b.max.x, y, b.max.z);
            v3 = new Vector3(b.min.x, y, b.max.z);
        }

        var mesh = new Mesh { name = "PhoneScreenDisplayMesh" };
        mesh.vertices = new[] { v0, v1, v2, v3 };
        // UVs: origin bottom-left (U←X, V←Z or Y).
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        // Winding so normals face the bias / “front” side of the display.
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
