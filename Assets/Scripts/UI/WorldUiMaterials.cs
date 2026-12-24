using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared lit material for World Space uGUI printed on 3D paper (passport photo, ballot checkboxes and rules).
/// Uses <c>VotingSim/WorldUI URP Lit</c> so <see cref="Image"/> graphics receive scene lighting and shadows
/// instead of glowing unlit in the dark. The material asset lives in Resources so it is never stripped from builds.
/// </summary>
public static class WorldUiMaterials
{
    public const string ShaderName = "VotingSim/WorldUI URP Lit";
    public const string ShaderNameAA = "VotingSim/WorldUI URP Lit AA";
    private const string ResourcePath = "Materials/M_WorldUI_URPLit";
    private const string ResourcePathAA = "Materials/M_WorldUI_URPLitAA";
    private const string ResourcePathFrameAA = "Materials/M_WorldUI_URPLitFrameAA";

    /// <summary>Checkbox frame thickness in canvas units; must match the fill inset in BallotSheetView.</summary>
    private const float CheckboxFrameThickness = 2.0f;

    private static Material _litImage;
    private static Material _litAA;
    private static Material _litFrameAA;
    private static bool _warnedMissing;

    /// <summary>Shared lit UI material, or <c>null</c> if neither the Resources material nor the shader is available.</summary>
    public static Material LitImage
    {
        get
        {
            if (_litImage != null)
                return _litImage;

            _litImage = Resources.Load<Material>(ResourcePath);
            if (_litImage != null && _litImage.shader != null && _litImage.shader.name == ShaderName)
                return _litImage;

            Shader shader = Shader.Find(ShaderName);
            if (shader != null)
            {
                _litImage = new Material(shader)
                {
                    name = "M_WorldUI_URPLit (Runtime)",
                    hideFlags = HideFlags.HideAndDontSave
                };
                return _litImage;
            }

            if (_litImage == null && !_warnedMissing)
            {
                _warnedMissing = true;
                Debug.LogWarning($"WorldUiMaterials: '{ResourcePath}' and shader '{ShaderName}' not found; World Space UI stays unlit.");
            }

            return _litImage;
        }
    }

    /// <summary>Shared lit material with analytic anti-aliasing for filled rectangles (ballot rules, checkbox fills).</summary>
    public static Material LitAA => _litAA != null ? _litAA : (_litAA = LoadOrCreate(ResourcePathAA, 0f));

    /// <summary>Shared lit material with analytic anti-aliasing for rectangular frames (ballot checkboxes).</summary>
    public static Material LitFrameAA =>
        _litFrameAA != null ? _litFrameAA : (_litFrameAA = LoadOrCreate(ResourcePathFrameAA, CheckboxFrameThickness));

    private static Material LoadOrCreate(string resourcePath, float frameWidth)
    {
        Material mat = Resources.Load<Material>(resourcePath);
        if (mat != null && mat.shader != null && mat.shader.name == ShaderNameAA)
            return mat;

        Shader shader = Shader.Find(ShaderNameAA);
        if (shader == null)
        {
            Debug.LogWarning($"WorldUiMaterials: '{resourcePath}' and shader '{ShaderNameAA}' not found; thin World Space UI shapes stay aliased.");
            return LitImage;
        }

        mat = new Material(shader)
        {
            name = resourcePath + " (Runtime)",
            hideFlags = HideFlags.HideAndDontSave
        };
        // _FrameWidth > 0 turns the rectangle into a frame of that thickness.
        mat.SetFloat("_FrameWidth", frameWidth);
        return mat;
    }

    /// <summary>Assigns the shared lit material to a World Space UI graphic. No-op if the material is unavailable.</summary>
    public static void ApplyLit(Graphic graphic)
    {
        Assign(graphic, LitImage);
    }

    /// <summary>
    /// Assigns the anti-aliased lit material to a thin rectangular World Space UI shape: a filled rect
    /// (rule, checkbox fill) or, if <paramref name="frame"/> is true, a rectangular frame (checkbox border).
    /// Adds <see cref="WorldUiShapeAA"/>, which supplies the rect geometry to the shader.
    /// </summary>
    public static void ApplyLitAA(Graphic graphic, bool frame = false)
    {
        if (graphic == null)
            return;

        Material mat = frame ? LitFrameAA : LitAA;
        if (mat == null || mat.shader == null || mat.shader.name != ShaderNameAA)
        {
            Assign(graphic, LitImage);
            return;
        }

        if (graphic.GetComponent<WorldUiShapeAA>() == null)
            graphic.gameObject.AddComponent<WorldUiShapeAA>();
        Assign(graphic, mat);
    }

    private static void Assign(Graphic graphic, Material mat)
    {
        if (graphic == null)
            return;

        if (mat != null && graphic.material != mat)
            graphic.material = mat;
    }
}
