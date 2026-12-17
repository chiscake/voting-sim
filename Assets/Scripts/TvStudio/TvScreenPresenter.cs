using UnityEngine;

/// <summary>
/// Shows the studio RT on the Room TV. Prefers swapping the <c>M_ScreenOff</c> material
/// slot (shared-asset safe via a runtime instance). Also builds a thin planar overlay on
/// the screen-facing AABB face so non-readable multi-mat UVs still show the feed
/// (same RT bind + Unlit pattern as <see cref="PhoneScreenPresenter"/>).
/// </summary>
[DisallowMultipleComponent]
public class TvScreenPresenter : MonoBehaviour
{
    public const string ScreenOffMaterialName = "M_ScreenOff";

    [SerializeField] private Renderer screenRenderer;
    [SerializeField] private int screenMaterialIndex = -1;
    [Tooltip("Local outward normal of the screen (Room TV faces the room on -X).")]
    [SerializeField] private Vector3 screenOutwardLocal = new Vector3(-1f, 0f, 0f);

    private Material _runtimeMaterial;
    private Material[] _runtimeMaterials;
    private GameObject _displayQuad;
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    public Renderer ScreenRenderer => screenRenderer;
    public int ScreenMaterialIndex => screenMaterialIndex;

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
    /// Resolves the TV renderer / M_ScreenOff slot and builds the overlay mesh.
    /// </summary>
    public void EnsureDisplayReady()
    {
        if (screenRenderer == null)
            screenRenderer = GetComponent<Renderer>();
        if (screenRenderer == null)
            screenRenderer = GetComponentInChildren<Renderer>(true);

        if (screenRenderer == null)
            return;

        if (screenMaterialIndex < 0)
            screenMaterialIndex = FindScreenMaterialIndex(screenRenderer);

        EnsureRuntimeMaterial();
        if (_displayQuad == null)
            BuildDisplayOverlay();
    }

    public void SetRenderTexture(RenderTexture texture)
    {
        EnsureDisplayReady();
        if (_runtimeMaterial == null || texture == null)
            return;

        BindTexture(_runtimeMaterial, texture);
        ApplyRuntimeSlot();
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

    private void EnsureRuntimeMaterial()
    {
        if (_runtimeMaterial != null)
            return;

        Material source = null;
        var shared = screenRenderer.sharedMaterials;
        if (screenMaterialIndex >= 0 && screenMaterialIndex < shared.Length)
            source = shared[screenMaterialIndex];

        if (source != null)
        {
            _runtimeMaterial = new Material(source)
            {
                name = "TvScreenRT_Runtime"
            };
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Texture");
            _runtimeMaterial = new Material(shader) { name = "TvScreenRT_Runtime" };
        }

        if (_runtimeMaterial.HasProperty(BaseColorId))
            _runtimeMaterial.SetColor(BaseColorId, Color.white);
    }

    private void ApplyRuntimeSlot()
    {
        if (!Application.isPlaying)
            return;
        if (screenRenderer == null || _runtimeMaterial == null || screenMaterialIndex < 0)
            return;

        if (_runtimeMaterials == null || _runtimeMaterials.Length != screenRenderer.sharedMaterials.Length)
            _runtimeMaterials = screenRenderer.materials;

        if (screenMaterialIndex < _runtimeMaterials.Length)
        {
            _runtimeMaterials[screenMaterialIndex] = _runtimeMaterial;
            screenRenderer.materials = _runtimeMaterials;
        }

        if (_displayQuad != null)
        {
            var quadRenderer = _displayQuad.GetComponent<MeshRenderer>();
            if (quadRenderer != null)
                quadRenderer.sharedMaterial = _runtimeMaterial;
        }
    }

    /// <summary>
    /// Planar quad on the thin screen face of the TV AABB (Room TV extent is smallest on X).
    /// </summary>
    private void BuildDisplayOverlay()
    {
        Bounds b = screenRenderer.localBounds;
        Vector3 outward = screenOutwardLocal.sqrMagnitude > 1e-6f
            ? screenOutwardLocal.normalized
            : new Vector3(-1f, 0f, 0f);

        float pad = 0.0015f;
        Vector3 center = b.center + outward * (Vector3.Dot(b.extents, Abs(outward)) + pad);

        Vector3 axisU;
        Vector3 axisV;
        if (Mathf.Abs(outward.x) > 0.5f)
        {
            axisU = new Vector3(0f, 0f, b.extents.z);
            axisV = new Vector3(0f, b.extents.y, 0f);
        }
        else if (Mathf.Abs(outward.z) > 0.5f)
        {
            axisU = new Vector3(b.extents.x, 0f, 0f);
            axisV = new Vector3(0f, b.extents.y, 0f);
        }
        else
        {
            axisU = new Vector3(b.extents.x, 0f, 0f);
            axisV = new Vector3(0f, 0f, b.extents.z);
        }

        // Inset slightly so the overlay sits inside the bezel.
        axisU *= 0.9f;
        axisV *= 0.86f;

        Vector3 v0 = center - axisU - axisV;
        Vector3 v1 = center + axisU - axisV;
        Vector3 v2 = center + axisU + axisV;
        Vector3 v3 = center - axisU + axisV;

        var mesh = new Mesh { name = "TvScreenDisplayMesh" };
        mesh.vertices = new[] { v0, v1, v2, v3 };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };

        // Build triangles so the geometric normal matches `outward`.
        Vector3 triN = Vector3.Cross(v1 - v0, v2 - v0);
        mesh.triangles = Vector3.Dot(triN, outward) >= 0f
            ? new[] { 0, 1, 2, 0, 2, 3 }
            : new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        if (_displayQuad != null)
        {
            if (Application.isPlaying)
                Destroy(_displayQuad);
            else
                DestroyImmediate(_displayQuad);
        }

        _displayQuad = new GameObject("TvScreenDisplayMesh");
        _displayQuad.transform.SetParent(transform, false);
        _displayQuad.layer = gameObject.layer;
        _displayQuad.hideFlags = HideFlags.DontSave;

        var filter = _displayQuad.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var quadRenderer = _displayQuad.AddComponent<MeshRenderer>();
        quadRenderer.sharedMaterial = _runtimeMaterial;
        quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        quadRenderer.receiveShadows = false;
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    private static int FindScreenMaterialIndex(Renderer renderer)
    {
        var shared = renderer.sharedMaterials;
        for (int i = 0; i < shared.Length; i++)
        {
            Material mat = shared[i];
            if (mat == null)
                continue;
            if (mat.name == ScreenOffMaterialName || mat.name.StartsWith(ScreenOffMaterialName + " "))
                return i;
        }

        return shared.Length > 0 ? 0 : -1;
    }
}
