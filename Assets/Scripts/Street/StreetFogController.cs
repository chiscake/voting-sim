using UnityEngine;

/// <summary>
/// Scene fog for Street: drives the built-in RenderSettings fog so the far ends of the street
/// dissolve into the skybox horizon. Edit the fields in the Inspector; the fog updates
/// immediately in the Scene and Game views (ExecuteAlways), also outside Play Mode.
///
/// Linear mode uses both knobs:
///   Start Distance - where fog begins (meters from the camera);
///   Density        - how fast it thickens: full fog is reached at
///                    Start Distance + Reference Fade Distance / Density.
/// Exponential / Exponential Squared are the built-in curves; they have no start distance
/// (fog grows from the camera) and use Density * Exponential Density Scale.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class StreetFogController : MonoBehaviour
{
    public enum FogModeOption
    {
        Linear,
        Exponential,
        ExponentialSquared
    }

    [Header("Fog")]
    [Tooltip("Turns the scene fog on or off.")]
    [SerializeField] private bool fogEnabled = true;

    [Tooltip("Linear: clear start distance, Density sets how fast fog becomes opaque. Exponential modes: built-in curves that start at the camera (Start Distance is ignored).")]
    [SerializeField] private FogModeOption mode = FogModeOption.Linear;

    [Header("Distance")]
    [Tooltip("Distance from the camera (meters) where fog starts to appear. Linear mode only.")]
    [Min(0f)]
    [SerializeField] private float startDistance = 60f;

    [Tooltip("How quickly fog thickens. 1 = full fog after the Reference Fade Distance; 2 = twice as fast (half the distance); 0.5 = twice as slow.")]
    [Min(0.05f)]
    [SerializeField] private float density = 1f;

    [Tooltip("Linear mode: meters from Start Distance to full (100%) fog when Density is 1.")]
    [Min(1f)]
    [SerializeField] private float referenceFadeDistance = 90f;

    [Tooltip("Exponential modes: built-in fog density = Density x this scale (Unity default density is 0.01).")]
    [Min(0.0001f)]
    [SerializeField] private float exponentialDensityScale = 0.01f;

    [Header("Color")]
    [Tooltip("Fog color. Keep it close to the skybox color at the horizon so the street edge dissolves into the sky instead of ending in a hard line.")]
    [SerializeField] private Color fogColor = new Color(0.76f, 0.86f, 0.90f, 1f);

    [Header("Computed (read-only)")]
    [Tooltip("Linear mode: distance from the camera where fog becomes fully opaque.")]
    [SerializeField] private float fullFogDistance;

    [Tooltip("Linear mode: meters between Start Distance and full fog at the current Density.")]
    [SerializeField] private float fadeDistance;

    /// <summary>Distance at which Linear fog becomes fully opaque.</summary>
    public float FullFogDistance => startDistance + referenceFadeDistance / Mathf.Max(0.05f, density);

    private void OnEnable()
    {
        Apply();
    }

    private void OnValidate()
    {
        startDistance = Mathf.Max(0f, startDistance);
        density = Mathf.Max(0.05f, density);
        referenceFadeDistance = Mathf.Max(1f, referenceFadeDistance);
        exponentialDensityScale = Mathf.Max(0.0001f, exponentialDensityScale);
        Apply();
    }

    private void Update()
    {
        // Keeps the fog in sync if RenderSettings were changed elsewhere (e.g. Lighting window).
        Apply();
    }

    private void OnDisable()
    {
        if (IsPrefabAsset())
            return;

        // Disabling the object or component turns the fog off, so it can be compared easily.
        if (RenderSettings.fog)
            RenderSettings.fog = false;
    }

    private void Apply()
    {
        if (IsPrefabAsset())
            return;

        float fade = referenceFadeDistance / Mathf.Max(0.05f, density);
        float end = startDistance + fade;
        if (!Mathf.Approximately(fadeDistance, fade))
            fadeDistance = fade;
        if (!Mathf.Approximately(fullFogDistance, end))
            fullFogDistance = end;

        if (RenderSettings.fog != fogEnabled)
            RenderSettings.fog = fogEnabled;

        if (!fogEnabled)
            return;

        FogMode targetMode = FogMode.Linear;
        if (mode == FogModeOption.Exponential)
            targetMode = FogMode.Exponential;
        else if (mode == FogModeOption.ExponentialSquared)
            targetMode = FogMode.ExponentialSquared;

        if (RenderSettings.fogMode != targetMode)
            RenderSettings.fogMode = targetMode;

        if (RenderSettings.fogColor != fogColor)
            RenderSettings.fogColor = fogColor;

        if (targetMode == FogMode.Linear)
        {
            if (!Mathf.Approximately(RenderSettings.fogStartDistance, startDistance))
                RenderSettings.fogStartDistance = startDistance;
            if (!Mathf.Approximately(RenderSettings.fogEndDistance, end))
                RenderSettings.fogEndDistance = end;
        }
        else
        {
            float expDensity = density * exponentialDensityScale;
            if (!Mathf.Approximately(RenderSettings.fogDensity, expDensity))
                RenderSettings.fogDensity = expDensity;
        }
    }

    /// <summary>
    /// True when this component lives inside a Prefab Asset on disk (Project window selection,
    /// reimport, domain reload) rather than in a scene. Must never touch scene RenderSettings there.
    /// </summary>
    private bool IsPrefabAsset()
    {
#if UNITY_EDITOR
        if (UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.EditorUtility.IsPersistent(gameObject))
            return true;
#endif
        return !gameObject.scene.IsValid();
    }
}
