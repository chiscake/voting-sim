using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Copies tuned PoseTest sit handles into Resources/Poses/SitPoseLibrary.
/// DeskPair_X0 is ignored. Menu: Voting Sim → Bake Sit Poses From Pose Test
/// </summary>
public static class SitPoseBaker
{
    public const string ScenePath = "Assets/Scenes/Tests/PoseTest.unity";
    public const string LibraryPath = "Assets/Resources/Poses/SitPoseLibrary.asset";
    private const string SitControllerPath = "Assets/Art/Quaternius/Characters/Prefabs/CharacterSit.controller";
    private const string IgnoredRoot = "DeskPair_X0";

    [MenuItem("Voting Sim/Bake Sit Poses From Pose Test")]
    public static void BakeMenu()
    {
        Debug.Log(Bake());
    }

    public static string Bake()
    {
        Scene poseScene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = false;
        if (!poseScene.IsValid() || !poseScene.isLoaded)
        {
            poseScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            opened = true;
        }

        try
        {
            SitPoseBake male = BakeSofa(poseScene, "Sofa_Male", "MaleCasual_Sofa", "MaleCasual_Sofa_Pose");
            if (male == null)
                return "FAIL male sofa pose missing on PoseTest";

            SitPoseBake female = BakeSofa(poseScene, "Sofa_Female", "FemaleCasual_Sofa", "FemaleCasual_Sofa_Pose");
            if (female == null)
                return "FAIL female sofa pose missing on PoseTest";

            SitPoseBake maleChair = BakeSeat(poseScene, "Chair_Male", "MaleCasual_Chair", "MaleCasual_Chair_Pose");
            if (maleChair == null)
                return "FAIL male office chair pose missing on PoseTest";

            SitPoseBake femaleChair = BakeSeat(poseScene, "Chair_Female", "FemaleCasual_Chair", "FemaleCasual_Chair_Pose");
            if (femaleChair == null)
                return "FAIL female office chair pose missing on PoseTest";

            RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SitControllerPath);
            if (controller == null)
                return "FAIL sit controller missing";

            EnsureFolder("Assets/Resources");
            EnsureFolder("Assets/Resources/Poses");

            SitPoseLibrary library = AssetDatabase.LoadAssetAtPath<SitPoseLibrary>(LibraryPath);
            if (library == null)
            {
                // A previous bake can leave an asset whose script reference is missing.
                if (AssetDatabase.LoadMainAssetAtPath(LibraryPath) != null)
                    AssetDatabase.DeleteAsset(LibraryPath);

                library = ScriptableObject.CreateInstance<SitPoseLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            library.sitController = controller;
            library.maleSofa = male;
            library.femaleSofa = female;
            library.maleChair = maleChair;
            library.femaleChair = femaleChair;
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return "OK " + LibraryPath;
        }
        finally
        {
            if (opened && poseScene.IsValid())
                EditorSceneManager.CloseScene(poseScene, true);
        }
    }

    private static SitPoseBake BakeSofa(Scene scene, string sofaName, string characterName, string poseName)
    {
        return BakeSeat(scene, sofaName, characterName, poseName);
    }

    private static SitPoseBake BakeSeat(Scene scene, string furnitureName, string characterName, string poseName)
    {
        Transform furniture = FindInScene(scene, furnitureName);
        Transform character = FindInScene(scene, characterName);
        Transform pose = FindInScene(scene, poseName);
        if (furniture == null || character == null || pose == null)
            return null;
        if (IsIgnored(furniture) || IsIgnored(character) || IsIgnored(pose))
            return null;

        var bake = new SitPoseBake();
        bake.pose = CharacterPoseId.SitRelaxed;
        bake.characterLocalPosition = furniture.InverseTransformPoint(character.position);
        bake.characterLocalRotation = Quaternion.Inverse(furniture.rotation) * character.rotation;
        bake.leftHand = BakeHandle(furniture, pose, "LeftHand");
        bake.rightHand = BakeHandle(furniture, pose, "RightHand");
        bake.leftLowerArm = BakeHandle(furniture, pose, "LeftLowerArm");
        bake.rightLowerArm = BakeHandle(furniture, pose, "RightLowerArm");
        bake.hips = BakeHandle(furniture, pose, "Hips");
        bake.chest = BakeHandle(furniture, pose, "Chest");
        if (bake.leftHand == null || bake.rightHand == null || bake.leftLowerArm == null
            || bake.rightLowerArm == null || bake.hips == null || bake.chest == null)
            return null;

        // Knee handles are optional: poses without them bake exactly as before.
        bake.leftLowerLeg = BakeOptionalHandle(furniture, pose, "LeftLowerLeg");
        bake.rightLowerLeg = BakeOptionalHandle(furniture, pose, "RightLowerLeg");

        return bake;
    }

    private static SitPoseHandleBake BakeHandle(Transform sofa, Transform pose, string handleName)
    {
        Transform handle = pose.Find(handleName);
        if (handle == null || IsIgnored(handle))
            return null;

        return new SitPoseHandleBake
        {
            localPosition = sofa.InverseTransformPoint(handle.position),
            localRotation = Quaternion.Inverse(sofa.rotation) * handle.rotation
        };
    }

    private static SitPoseHandleBake BakeOptionalHandle(Transform furniture, Transform pose, string handleName)
    {
        SitPoseHandleBake handle = BakeHandle(furniture, pose, handleName);
        if (handle == null)
            return new SitPoseHandleBake();

        handle.assigned = true;
        return handle;
    }

    private static bool IsIgnored(Transform target)
    {
        Transform current = target;
        while (current != null)
        {
            if (current.name == IgnoredRoot)
                return true;
            current = current.parent;
        }

        return false;
    }

    private static Transform FindInScene(Scene scene, string objectName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform found = FindChild(roots[i].transform, objectName);
            if (found != null)
                return found;
        }

        return null;
    }

    private static Transform FindChild(Transform root, string objectName)
    {
        if (root.name == objectName)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChild(root.GetChild(i), objectName);
            if (found != null)
                return found;
        }

        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        int slash = path.LastIndexOf('/');
        string parent = path.Substring(0, slash);
        string name = path.Substring(slash + 1);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
