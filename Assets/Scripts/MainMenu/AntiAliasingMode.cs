/// <summary>
/// Player-facing anti-aliasing modes. Kept separate from URP's <c>AntialiasingMode</c>
/// because MSAA is a pipeline setting here, while FXAA/SMAA are per-camera URP modes.
/// </summary>
public enum AntiAliasingMode
{
    Off = 0,
    FXAA = 1,
    SMAA = 2,
    MSAA2x = 3,
    MSAA4x = 4,
    MSAA8x = 5
}

public static class AntiAliasingModeInfo
{
    public static readonly AntiAliasingMode[] All =
    {
        AntiAliasingMode.Off,
        AntiAliasingMode.FXAA,
        AntiAliasingMode.SMAA,
        AntiAliasingMode.MSAA2x,
        AntiAliasingMode.MSAA4x,
        AntiAliasingMode.MSAA8x
    };

    public static bool IsValid(AntiAliasingMode mode)
    {
        return (int)mode >= 0 && (int)mode < All.Length;
    }

    public static string Label(AntiAliasingMode mode)
    {
        switch (mode)
        {
            case AntiAliasingMode.Off:
                return "Выкл";
            case AntiAliasingMode.FXAA:
                return "FXAA";
            case AntiAliasingMode.SMAA:
                return "SMAA";
            case AntiAliasingMode.MSAA2x:
                return "MSAA 2x";
            case AntiAliasingMode.MSAA4x:
                return "MSAA 4x";
            case AntiAliasingMode.MSAA8x:
                return "MSAA 8x";
            default:
                return mode.ToString();
        }
    }
}
