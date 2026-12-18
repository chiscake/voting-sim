using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Builds static Nunito TMP Font Assets with Latin + Cyrillic glyphs.
/// Menu: Voting Sim → UI Kit → Rebuild Nunito TMP Fonts
/// Batch: -executeMethod NunitoTmpFontBuilder.Build
/// </summary>
public static class NunitoTmpFontBuilder
{
    const string FontsDir = "Assets/Fonts/Nunito";
    const string OutDir = "Assets/TextMesh Pro/Resources/Fonts & Materials";

    const int SamplingPointSize = 90;
    const int AtlasPadding = 9;
    const int AtlasWidth = 2048;
    const int AtlasHeight = 2048;

    struct WeightDef
    {
        public string TtfName;
        public string AssetName;
    }

    static readonly WeightDef[] Weights =
    {
        new WeightDef { TtfName = "Nunito-ExtraBold.ttf", AssetName = "Nunito SDF ExtraBold" },
        new WeightDef { TtfName = "Nunito-Bold.ttf", AssetName = "Nunito SDF Bold" },
        new WeightDef { TtfName = "Nunito-SemiBold.ttf", AssetName = "Nunito SDF SemiBold" },
        new WeightDef { TtfName = "Nunito-Regular.ttf", AssetName = "Nunito SDF Regular" },
    };

    [MenuItem("Voting Sim/UI Kit/Rebuild Nunito TMP Fonts")]
    public static void BuildFromMenu()
    {
        string result = Build();
        Debug.Log(result);
    }

    public static void BuildBatch()
    {
        string result = Build();
        Debug.Log(result);
        EditorApplication.Exit(result.StartsWith("OK:") ? 0 : 1);
    }

    public static string Build()
    {
        if (TMP_Settings.instance == null)
            return "ERR: TMP Settings missing.";

        Directory.CreateDirectory(OutDir);
        AssetDatabase.Refresh();

        uint[] unicodes = BuildUnicodes();
        var built = new List<string>();

        foreach (var w in Weights)
        {
            string ttfPath = FontsDir + "/" + w.TtfName;
            var source = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (source == null)
                return "ERR: Missing font " + ttfPath;

            string outPath = OutDir + "/" + w.AssetName + ".asset";
            var fontAsset = TMP_FontAsset.CreateFontAsset(
                source,
                SamplingPointSize,
                AtlasPadding,
                GlyphRenderMode.SDFAA,
                AtlasWidth,
                AtlasHeight,
                AtlasPopulationMode.Dynamic,
                enableMultiAtlasSupport: true);

            if (fontAsset == null)
                return "ERR: CreateFontAsset failed for " + w.TtfName;

            fontAsset.name = w.AssetName;
            bool allAdded = fontAsset.TryAddCharacters(unicodes, out uint[] missing, includeFontFeatures: true);
            if (!allAdded && missing != null && missing.Length > 0)
            {
                Debug.LogWarning(
                    $"[NunitoTmpFontBuilder] {missing.Length} glyphs missing from {w.TtfName} " +
                    $"(first U+{missing[0]:X4}).");
            }

            fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;

            if (AssetDatabase.LoadAssetAtPath<Object>(outPath) != null)
                AssetDatabase.DeleteAsset(outPath);

            AssetDatabase.CreateAsset(fontAsset, outPath);
            AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            foreach (Texture2D atlas in fontAsset.atlasTextures)
            {
                if (atlas != null)
                    AssetDatabase.AddObjectToAsset(atlas, fontAsset);
            }

            EditorUtility.SetDirty(fontAsset);
            built.Add(outPath);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "OK: Nunito TMP fonts → " + string.Join(", ", built);
    }

    public static TMP_FontAsset Load(string assetName)
    {
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(OutDir + "/" + assetName + ".asset");
    }

    static uint[] BuildUnicodes()
    {
        var list = new List<uint>(0x400);
        // Basic Latin + Latin-1 Supplement
        for (uint c = 0x0020; c <= 0x007E; c++)
            list.Add(c);
        for (uint c = 0x00A0; c <= 0x00FF; c++)
            list.Add(c);
        // Cyrillic + Supplement
        for (uint c = 0x0400; c <= 0x04FF; c++)
            list.Add(c);
        for (uint c = 0x0500; c <= 0x052F; c++)
            list.Add(c);
        // Common punctuation / dashes / ellipsis / quotes
        uint[] extras = { 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026, 0x2116 };
        list.AddRange(extras);
        return list.ToArray();
    }
}
