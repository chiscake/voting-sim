using UnityEngine;

/// <summary>
/// Shows the studio RT on a runtime planar display mesh parented to the TV
/// <c>Screen</c> child (AABB UVs), matching <see cref="PhoneScreenPresenter"/>.
/// The authored Screen mesh/renderer is disabled — FBX UVs never drive the feed.
/// </summary>
[DisallowMultipleComponent]
public class TvScreenPresenter : MonoBehaviour
{
    public const string ScreenObjectName = "Screen";
    public const string ScreenOffMaterialName = "M_ScreenOff";

    [SerializeField] private Transform screenRoot;
    [SerializeField] private Renderer screenRenderer;
    [SerializeField] private MeshFilter screenMeshFilter;
    [SerializeField] private float displayMeshOffset = 0.0025f;

    private Material _runtimeMaterial;
    private GameObject _displayQuad;
    private MeshFilter _quadFilter;
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    public Transform ScreenRoot => screenRoot;
    public Renderer ScreenRenderer => screenRenderer;
    public Transform DisplayTransform => _displayQuad != null ? _displayQuad.transform : (screenRoot != null ? screenRoot : transform);
    public Bounds DisplayLocalBounds { get; private set; }

    /// <summary>
    /// World-space AABB of the authored screen mesh (preferred look-at / zoom target).
    /// Falls back to the active display renderer when mesh bounds are unavailable.
    /// </summary>
    public bool TryGetWorldDisplayBounds(out Bounds worldBounds)
    {
        EnsureDisplayReady();

        if (screenRoot != null && DisplayLocalBounds.size.sqrMagnitude > 0.0001f)
        {
            worldBounds = TransformLocalBounds(screenRoot, DisplayLocalBounds);
            return true;
        }

        if (_displayQuad != null)
        {
            var r = _displayQuad.GetComponent<Renderer>();
            if (r != null)
            {
                worldBounds = r.bounds;
                return true;
            }
        }

        if (screenRenderer != null)
        {
            worldBounds = screenRenderer.bounds;
            return true;
        }

        worldBounds = new Bounds(transform.position, Vector3.zero);
        return false;
    }

    /// <summary>Center of the screen panel in world space (not the TV wrapper pivot).</summary>
    public Vector3 GetAimPoint()
    {
        if (TryGetWorldDisplayBounds(out Bounds b) && b.size.sqrMagnitude > 0.0001f)
            return b.center;

        if (DisplayTransform != null)
            return DisplayTransform.position;

        return transform.position;
    }

    private static Bounds TransformLocalBounds(Transform t, Bounds local)
    {
        Vector3 c = local.center;
        Vector3 e = local.extents;
        Bounds world = new Bounds(t.TransformPoint(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + new Vector3(
                (i & 1) == 0 ? -e.x : e.x,
                (i & 2) == 0 ? -e.y : e.y,
                (i & 4) == 0 ? -e.z : e.z);
            world.Encapsulate(t.TransformPoint(corner));
        }

        return world;
    }

    private void Awake()
    {
        EnsureDisplayReady();
    }

    private void OnDestroy()
    {
        if (_runtimeMaterial != null)
            Destroy(_runtimeMaterial);
        if (_displayQuad != null)
            Destroy(_displayQuad);
    }

    /// <summary>
    /// Resolves the Screen child, builds the planar display mesh, disables authored Screen rendering.
    /// </summary>
    public void EnsureDisplayReady()
    {
        ResolveScreenRefs();
        if (screenRoot == null || screenMeshFilter == null || screenMeshFilter.sharedMesh == null)
            return;

        CacheDisplayBoundsFromSource();

        if (_displayQuad == null)
            BuildDisplayMesh();

        HideAuthoredScreen();
    }

    public void SetRenderTexture(RenderTexture texture)
    {
        EnsureDisplayReady();
        if (_runtimeMaterial == null || texture == null)
            return;

        BindTexture(_runtimeMaterial, texture);
    }

    /// <summary>
    /// Editor preview: ensures display mesh exists. No material swap needed (Screen renderer disabled).
    /// </summary>
    public Material BeginEditorScreenStub(out Renderer renderer, out Material[] originalMats)
    {
        EnsureDisplayReady();
        renderer = screenRenderer;
        originalMats = screenRenderer != null ? screenRenderer.sharedMaterials : null;
        return null;
    }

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
        }

        if (_runtimeMaterial != null)
        {
            DestroyImmediate(_runtimeMaterial);
            _runtimeMaterial = null;
        }

        if (screenRenderer != null)
            screenRenderer.enabled = true;
    }

    private void ResolveScreenRefs()
    {
        if (screenRoot == null)
        {
            var found = transform.Find(ScreenObjectName);
            if (found == null)
            {
                foreach (Transform child in transform)
                {
                    if (child.name == ScreenObjectName || child.name.StartsWith(ScreenObjectName))
                    {
                        found = child;
                        break;
                    }
                }
            }

            if (found == null)
            {
                // Presenter may sit on TV or Room; search children recursively.
                var transforms = GetComponentsInChildren<Transform>(true);
                foreach (var t in transforms)
                {
                    if (t != transform && (t.name == ScreenObjectName || t.name.StartsWith(ScreenObjectName + "_")))
                    {
                        found = t;
                        break;
                    }
                }
            }

            screenRoot = found;
        }

        if (screenRoot == null)
            return;

        if (screenRenderer == null)
            screenRenderer = screenRoot.GetComponent<Renderer>();
        if (screenMeshFilter == null)
            screenMeshFilter = screenRoot.GetComponent<MeshFilter>();
    }

    private static void BindTexture(Material mat, RenderTexture texture)
    {
        if (mat.HasProperty(BaseColorId))
            mat.SetColor(BaseColorId, Color.white);
        if (mat.HasProperty(ColorId))
            mat.SetColor(ColorId, Color.white);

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

    private void CacheDisplayBoundsFromSource()
    {
        if (screenMeshFilter == null || screenMeshFilter.sharedMesh == null)
            return;

        DisplayLocalBounds = screenMeshFilter.sharedMesh.bounds;
    }

    private void BuildDisplayMesh()
    {
        CacheDisplayBoundsFromSource();
        Bounds b = DisplayLocalBounds;

        // Screen panel is YZ-facing in local space (thin on X, normal toward -X / room).
        Mesh mesh = CreatePlanarDisplayMesh(b, displayMeshOffset);

        if (_displayQuad != null)
            Destroy(_displayQuad);

        _displayQuad = new GameObject("TvScreenDisplayMesh");
        _displayQuad.transform.SetParent(screenRoot, false);
        _displayQuad.layer = screenRoot.gameObject.layer;
        if (!Application.isPlaying)
            _displayQuad.hideFlags = HideFlags.DontSave;

        _quadFilter = _displayQuad.AddComponent<MeshFilter>();
        _quadFilter.sharedMesh = mesh;

        var quadRenderer = _displayQuad.AddComponent<MeshRenderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Texture");
        _runtimeMaterial = new Material(shader) { name = "TvScreenRT_Runtime" };
        if (_runtimeMaterial.HasProperty(BaseColorId))
            _runtimeMaterial.SetColor(BaseColorId, Color.white);
        quadRenderer.sharedMaterial = _runtimeMaterial;
    }

    /// <summary>
    /// YZ planar quad in Screen local space. Viewer looks along +X at a -X-facing panel:
    /// screen-right = -Z, screen-up = +Y. UV origin bottom-left.
    /// </summary>
    private static Mesh CreatePlanarDisplayMesh(Bounds b, float forward)
    {
        float x = b.min.x - forward;
        Vector3 v0 = new Vector3(x, b.min.y, b.max.z); // U0 V0 — bottom-left
        Vector3 v1 = new Vector3(x, b.min.y, b.min.z); // U1 V0 — bottom-right
        Vector3 v2 = new Vector3(x, b.max.y, b.min.z); // U1 V1 — top-right
        Vector3 v3 = new Vector3(x, b.max.y, b.max.z); // U0 V1 — top-left

        var mesh = new Mesh { name = "TvScreenDisplayMesh" };
        mesh.vertices = new[] { v0, v1, v2, v3 };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        // Winding yields normal -X so the front faces the room.
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void HideAuthoredScreen()
    {
        // Edit Mode: keep the authored Screen visible (no DontSave overlay in the scene).
        // Play Mode: hide FBX mesh; RT draws on the runtime planar overlay only.
        if (!Application.isPlaying)
            return;

        if (screenRenderer != null)
            screenRenderer.enabled = false;

        var col = screenRoot != null ? screenRoot.GetComponent<Collider>() : null;
        if (col != null)
            col.enabled = false;
    }
}
