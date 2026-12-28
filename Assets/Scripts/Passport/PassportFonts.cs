using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Runtime TMP fonts for the in-world passport. Nunito carries Cyrillic labels;
/// Liberation Mono approximates the machine-readable zone.
/// </summary>
public static class PassportFonts
{
    private static TMP_FontAsset _sans;
    private static TMP_FontAsset _sansBold;
    private static TMP_FontAsset _mrz;

    public static TMP_FontAsset Sans => _sans != null ? _sans : (_sans = Load("Fonts/Liberation/LiberationSans-Regular", false));
    public static TMP_FontAsset SansBold => _sansBold != null ? _sansBold : (_sansBold = Load("Fonts/Liberation/LiberationSans-Bold", true));
    public static TMP_FontAsset Mrz => _mrz != null ? _mrz : (_mrz = Load("Fonts/Liberation/LiberationMono-Regular", false));

    private static TMP_FontAsset Load(string resourcesPath, bool boldFallback)
    {
        Font source = Resources.Load<Font>(resourcesPath);
        if (source == null)
        {
            // Fonts live under Assets/Fonts, not Resources. Fall back to the built-in TMP font
            // only if a serialized font is missing; PassportDataPage assigns Assets fonts directly.
            TMP_FontAsset builtin = TMP_Settings.defaultFontAsset;
            if (builtin != null)
                return builtin;
        }

        if (source == null)
            return TMP_Settings.defaultFontAsset;

        var asset = TMP_FontAsset.CreateFontAsset(
            source,
            90,
            9,
            GlyphRenderMode.SDFAA,
            2048,
            2048,
            AtlasPopulationMode.Dynamic,
            true);

        if (asset != null)
        {
            asset.name = source.name + " Passport SDF";
            TryAddPassportGlyphs(asset);
        }

        return asset;
    }

    // One runtime SDF asset per source font, shared by every passport instance (world and hand).
    private static readonly System.Collections.Generic.Dictionary<Font, TMP_FontAsset> _created =
        new System.Collections.Generic.Dictionary<Font, TMP_FontAsset>();

    public static TMP_FontAsset CreateFrom(Font source)
    {
        if (source == null)
            return Sans;

        if (_created.TryGetValue(source, out TMP_FontAsset cached) && cached != null)
            return cached;

        var asset = TMP_FontAsset.CreateFontAsset(
            source,
            90,
            9,
            GlyphRenderMode.SDFAA,
            2048,
            2048,
            AtlasPopulationMode.Dynamic,
            true);
        if (asset != null)
        {
            asset.name = source.name + " Passport SDF";
            TryAddPassportGlyphs(asset);
        }

        if (asset != null)
            _created[source] = asset;

        return asset;
    }

    private static void TryAddPassportGlyphs(TMP_FontAsset asset)
    {
        const string chars =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789<" +
            "abcdefghijklmnopqrstuvwxyz.,/-:' " +
            "АБВГДЕЁЖЗІЙКЛМНОПРСТУЎФХЦЧШЫЬЭЮЯ" +
            "абвгдеёжзійклмнопрстуўфхцчшыьэюя" +
            "ІіЎў";
        asset.TryAddCharacters(chars);
    }
}
