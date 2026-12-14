using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// After Blender renames phone slots to M_ScreenOff / M_BlackPlastic: reimport + clean remaps.
/// </summary>
public static class ReimportPhoneMStarSlots
{
    public static string Run()
    {
        var sb = new StringBuilder();
        const string fbxPath = "Assets/Art/Shared/Models/Phone.fbx";
        AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);

        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        Material screenOff = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_ScreenOff.mat");
        Material blackPlastic = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_BlackPlastic.mat");
        if (importer == null || screenOff == null || blackPlastic == null)
            return "FAIL missing importer or materials";

        var keys = new List<AssetImporter.SourceAssetIdentifier>(importer.GetExternalObjectMap().Keys);
        foreach (AssetImporter.SourceAssetIdentifier key in keys)
        {
            string n = key.name;
            if (n == "PhoneScreen" || n == "PlasticBlack" || n == "BlackPlastic" || n == "Blackout")
            {
                importer.RemoveRemap(key);
                sb.AppendLine("REMOVED " + n);
            }
        }

        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_ScreenOff"), screenOff);
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_BlackPlastic"), blackPlastic);
        EditorUtility.SetDirty(importer);
        AssetDatabase.WriteImportSettingsIfDirty(fbxPath);
        importer.SaveAndReimport();

        foreach (KeyValuePair<AssetImporter.SourceAssetIdentifier, Object> kv in importer.GetExternalObjectMap())
        {
            if (kv.Key.name.Contains("Screen") || kv.Key.name.Contains("Plastic") || kv.Key.name.Contains("Black"))
            {
                Material mat = kv.Value as Material;
                sb.AppendLine(kv.Key.name + " -> " + (mat != null ? mat.name : "null"));
            }
        }

        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
