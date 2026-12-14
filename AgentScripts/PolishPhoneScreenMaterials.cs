using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-shot: remap Phone models to M_ScreenOff / M_BlackPlastic and delete legacy mats.
/// </summary>
public static class PolishPhoneScreenMaterials
{
    public static string Run()
    {
        var sb = new StringBuilder();
        const string screenOffPath = "Assets/Art/Shared/Materials/M_ScreenOff.mat";
        const string blackPlasticPath = "Assets/Art/Shared/Materials/M_BlackPlastic.mat";
        const string phoneScreenPath = "Assets/Art/Shared/Materials/PhoneScreen.mat";
        const string plasticBlackPath = "Assets/Art/Shared/Materials/PlasticBlack.mat";

        Material screenOff = AssetDatabase.LoadAssetAtPath<Material>(screenOffPath);
        Material blackPlastic = AssetDatabase.LoadAssetAtPath<Material>(blackPlasticPath);
        sb.AppendLine($"M_ScreenOff={(screenOff != null)} guid={AssetDatabase.AssetPathToGUID(screenOffPath)}");
        sb.AppendLine($"M_BlackPlastic={(blackPlastic != null)} guid={AssetDatabase.AssetPathToGUID(blackPlasticPath)}");

        if (screenOff != null)
        {
            if (screenOff.HasProperty("_BaseColor"))
                screenOff.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.025f, 1f));
            if (screenOff.HasProperty("_Color"))
                screenOff.SetColor("_Color", new Color(0.02f, 0.02f, 0.025f, 1f));
            if (screenOff.HasProperty("_BaseMap"))
                screenOff.SetTexture("_BaseMap", null);
            if (screenOff.HasProperty("_MainTex"))
                screenOff.SetTexture("_MainTex", null);
            EditorUtility.SetDirty(screenOff);
        }

        string[] modelPaths =
        {
            "Assets/Art/Shared/Models/Phone.fbx",
            "Assets/Art/Shared/Models/Phone.blend"
        };

        foreach (string modelPath in modelPaths)
        {
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
            {
                sb.AppendLine($"NO_IMPORTER {modelPath}");
                continue;
            }

            if (screenOff != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "PhoneScreen"), screenOff);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_ScreenOff"), screenOff);
            }

            if (blackPlastic != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "PlasticBlack"), blackPlastic);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_BlackPlastic"), blackPlastic);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "BlackPlastic"), blackPlastic);
            }

            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
            sb.AppendLine($"REMAPPED {modelPath}");
        }

        AssetDatabase.SaveAssets();

        string phoneScreenGuid = AssetDatabase.AssetPathToGUID(phoneScreenPath);
        string plasticBlackGuid = AssetDatabase.AssetPathToGUID(plasticBlackPath);
        sb.AppendLine($"PhoneScreen.guid={phoneScreenGuid}");
        sb.AppendLine($"PlasticBlack.guid={plasticBlackGuid}");

        string[] phoneDeps = AssetDatabase.GetDependencies("Assets/Art/Shared/Prefabs/Phone.prefab", true);
        foreach (string d in phoneDeps)
        {
            if (d.Contains("PhoneScreen") || d.Contains("PlasticBlack") ||
                d.Contains("M_ScreenOff") || d.Contains("M_BlackPlastic"))
                sb.AppendLine($"Phone.prefab dep {d}");
        }

        string[] playerDeps = AssetDatabase.GetDependencies("Assets/Prefabs/Player.prefab", true);
        foreach (string d in playerDeps)
        {
            if (d.Contains("PhoneScreen") || d.Contains("PlasticBlack") ||
                d.Contains("M_ScreenOff") || d.Contains("M_BlackPlastic"))
                sb.AppendLine($"Player.prefab dep {d}");
        }

        // Delete legacy mats after remaps
        if (AssetDatabase.LoadAssetAtPath<Material>(phoneScreenPath) != null)
        {
            bool ok = AssetDatabase.DeleteAsset(phoneScreenPath);
            sb.AppendLine($"DELETE PhoneScreen.mat ok={ok}");
        }

        if (AssetDatabase.LoadAssetAtPath<Material>(plasticBlackPath) != null)
        {
            bool ok = AssetDatabase.DeleteAsset(plasticBlackPath);
            sb.AppendLine($"DELETE PlasticBlack.mat ok={ok}");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return sb.ToString();
    }
}
