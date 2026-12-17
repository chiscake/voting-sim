using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// On Art model import, remaps material slots to assets in
/// <c>Assets/Art/Shared/Materials</c> when names match exactly (Blender ↔ Unity).
/// Only touches slots present on the imported model — never the whole Shared library.
/// </summary>
public class SharedMaterialRemapper : AssetPostprocessor
{
    const string SharedMaterialsFolder = "Assets/Art/Shared/Materials";
    const string ArtRoot = "Assets/Art/";

    Dictionary<string, Material> _sharedByName;

    /// <summary>
    /// Legacy ImportStandard path: return a Shared material instead of creating one.
    /// </summary>
    Material OnAssignMaterialModel(Material material, Renderer renderer)
    {
        if (material == null || !IsArtModel())
            return null;

        Material shared = FindShared(material.name);
        if (shared == null)
            return null;

        string sharedPath = AssetDatabase.GetAssetPath(shared);
        if (!string.IsNullOrEmpty(sharedPath))
            context.DependsOnSourceAsset(sharedPath);

        return shared;
    }

    void OnPostprocessModel(GameObject root)
    {
        if (!IsArtModel() || assetImporter is not ModelImporter importer)
            return;

        Dictionary<string, Material> shared = SharedByName();
        if (shared.Count == 0)
            return;

        Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> existing =
            importer.GetExternalObjectMap();

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = renderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < mats.Length; i++)
            {
                Material mat = mats[i];
                if (mat == null)
                    continue;

                if (!shared.TryGetValue(mat.name, out Material replacement))
                    continue;

                string sharedPath = AssetDatabase.GetAssetPath(replacement);
                if (!string.IsNullOrEmpty(sharedPath))
                    context.DependsOnSourceAsset(sharedPath);

                var identifier = new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name);
                if (!existing.TryGetValue(identifier, out UnityEngine.Object mapped) || mapped != replacement)
                {
                    importer.AddRemap(identifier, replacement);
                    existing[identifier] = replacement;
                }

                if (mats[i] != replacement)
                {
                    mats[i] = replacement;
                    changed = true;
                }
            }

            if (changed)
                renderer.sharedMaterials = mats;
        }
    }

    bool IsArtModel() =>
        assetPath.StartsWith(ArtRoot, StringComparison.Ordinal);

    Material FindShared(string materialName)
    {
        SharedByName().TryGetValue(materialName, out Material mat);
        return mat;
    }

    Dictionary<string, Material> SharedByName()
    {
        if (_sharedByName != null)
            return _sharedByName;

        _sharedByName = LoadSharedMaterialsByName();
        return _sharedByName;
    }

    static Dictionary<string, Material> LoadSharedMaterialsByName()
    {
        var result = new Dictionary<string, Material>(StringComparer.Ordinal);
        if (!AssetDatabase.IsValidFolder(SharedMaterialsFolder))
            return result;

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { SharedMaterialsFolder });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
                continue;

            result[mat.name] = mat;
        }

        return result;
    }
}
