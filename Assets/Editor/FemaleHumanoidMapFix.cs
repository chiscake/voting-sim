using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Quaternius women auto-map Humanoid Hips to Root and shift the spine chain.
/// That idle pose still looks upright, but retargeted sitting clips fold the legs
/// the wrong way. Remap Hips/Spine/Chest/UpperChest to the same bones the men use.
/// </summary>
public static class FemaleHumanoidMapFix
{
    private const string ModelsDir = "Assets/Art/Quaternius/Characters/Models";

    [MenuItem("Voting Sim/Fix Female Humanoid Maps")]
    public static void FixMenu()
    {
        Debug.Log(FixAll());
    }

    public static string FixAll()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsDir });
        int changed = 0;
        int checkedCount = 0;
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            string file = System.IO.Path.GetFileNameWithoutExtension(path);
            if (file.IndexOf("_F_", System.StringComparison.Ordinal) < 0
                && !file.StartsWith("woman_", System.StringComparison.Ordinal))
                continue;

            checkedCount++;
            if (FixOne(path))
                changed++;
        }

        return "OK female humanoid maps checked=" + checkedCount + " changed=" + changed;
    }

    public static bool FixOne(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null)
            return false;

        if (importer.animationType != ModelImporterAnimationType.Human)
            importer.animationType = ModelImporterAnimationType.Human;

        // Drop the cached skeleton so a reparented leg chain is rebuilt.
        HumanDescription desc = importer.humanDescription;
        desc.human = new HumanBone[0];
        desc.skeleton = new SkeletonBone[0];
        importer.humanDescription = desc;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.SaveAndReimport();

        importer = AssetImporter.GetAtPath(path) as ModelImporter;
        desc = importer.humanDescription;
        HumanBone[] human = desc.human;
        if (human == null || human.Length == 0)
            return false;

        if (HasBone(human, "Hips", "Hips") && HasBone(human, "Spine", "Abdomen"))
            return true;

        var map = new Dictionary<string, string>
        {
            { "Hips", "Hips" },
            { "Spine", "Abdomen" },
            { "Chest", "Torso" },
            { "UpperChest", "Chest" }
        };

        for (int i = 0; i < human.Length; i++)
        {
            string bone;
            if (map.TryGetValue(human[i].humanName, out bone))
                human[i].boneName = bone;
        }

        desc.human = human;
        importer.humanDescription = desc;
        importer.SaveAndReimport();
        return true;
    }

    private static bool HasBone(HumanBone[] human, string humanName, string boneName)
    {
        for (int i = 0; i < human.Length; i++)
        {
            if (human[i].humanName == humanName)
                return human[i].boneName == boneName;
        }

        return false;
    }
}
