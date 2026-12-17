using UnityEngine;

/// <summary>
/// Binds the studio RenderTexture to the Room TV <c>M_ScreenOff</c> material slot only
/// (runtime Unlit instance — same RT bind pattern as <see cref="PhoneScreenPresenter"/>).
/// No overlay mesh: the authored TV panel UVs carry the feed.
/// </summary>
[DisallowMultipleComponent]
public class TvScreenPresenter : MonoBehaviour
{
    public const string ScreenOffMaterialName = "M_ScreenOff";

    [SerializeField] private Renderer screenRenderer;
    [SerializeField] private int screenMaterialIndex = -1;

    private Material _runtimeMaterial;
    private Material[] _runtimeMaterials;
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
    }

    /// <summary>
    /// Resolves the TV renderer and M_ScreenOff slot.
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

        if (screenMaterialIndex >= _runtimeMaterials.Length)
            return;

        _runtimeMaterials[screenMaterialIndex] = _runtimeMaterial;
        screenRenderer.materials = _runtimeMaterials;
    }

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
