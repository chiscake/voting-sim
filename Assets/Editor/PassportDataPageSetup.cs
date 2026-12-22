using UnityEditor;
using UnityEngine;

/// <summary>
/// Assigns passport data-page fonts on the Shared prefab without rebuilding the FBX wrapper.
/// Batch: -executeMethod PassportDataPageSetup.EnsureBatch
/// </summary>
public static class PassportDataPageSetup
{
    private const string PrefabPath = "Assets/Art/Shared/Prefabs/Passport.prefab";
    private const string SansPath = "Assets/Fonts/Nunito/Nunito-Regular.ttf";
    private const string BoldPath = "Assets/Fonts/Nunito/Nunito-Bold.ttf";
    private const string MrzPath = "Assets/Fonts/Liberation/LiberationMono-Regular.ttf";
    private const string CoverPath = "Assets/Art/Shared/Textures/T_PassportCover.png";

    [MenuItem("Voting Sim/Setup Passport Data Page")]
    public static void EnsureMenu()
    {
        Debug.Log(Ensure());
    }

    public static void EnsureBatch()
    {
        string result = Ensure();
        Debug.Log("[PASSPORT] " + result);
        EditorApplication.Exit(result.StartsWith("OK") ? 0 : 1);
    }

    public static string Ensure()
    {
        AssetDatabase.ImportAsset(CoverPath, ImportAssetOptions.ForceUpdate);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            return "FAIL missing " + PrefabPath;

        string prefabRoot = PrefabPath;
        var root = PrefabUtility.LoadPrefabContents(prefabRoot);
        try
        {
            var page = root.GetComponent<PassportDataPage>();
            if (page == null)
                page = root.AddComponent<PassportDataPage>();

            var sans = AssetDatabase.LoadAssetAtPath<Font>(SansPath);
            var bold = AssetDatabase.LoadAssetAtPath<Font>(BoldPath);
            var mrz = AssetDatabase.LoadAssetAtPath<Font>(MrzPath);
            if (sans == null || bold == null || mrz == null)
                return "FAIL missing passport fonts";

            page.ConfigureFonts(sans, bold, mrz);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        return "OK passport data page";
    }
}
