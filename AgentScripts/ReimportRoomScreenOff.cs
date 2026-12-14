using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Force-reimport Room.fbx so SharedMaterialRemapper picks up M_ScreenOff on TV.
/// </summary>
public static class ReimportRoomScreenOff
{
    public static string Run()
    {
        var sb = new StringBuilder();
        const string fbxPath = "Assets/Art/Interior/Home/Models/Room.fbx";
        const string phonePath = "Assets/Art/Shared/Models/Phone.fbx";

        AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(phonePath, ImportAssetOptions.ForceUpdate);

        Material screenOff = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_ScreenOff.mat");
        if (screenOff == null)
            return "FAIL missing M_ScreenOff.mat";

        foreach (string path in new[] { fbxPath, phonePath })
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                sb.AppendLine("NO_IMPORTER " + path);
                continue;
            }

            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_ScreenOff"), screenOff);
            EditorUtility.SetDirty(importer);
            AssetDatabase.WriteImportSettingsIfDirty(path);
            importer.SaveAndReimport();
            sb.AppendLine("REIMPORTED " + path);

            foreach (var kv in importer.GetExternalObjectMap())
            {
                if (kv.Key.name == "M_ScreenOff" || kv.Key.name.Contains("Screen"))
                {
                    Material mat = kv.Value as Material;
                    sb.AppendLine("  " + kv.Key.name + " -> " + (mat != null ? mat.name : "null"));
                }
            }
        }

        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
