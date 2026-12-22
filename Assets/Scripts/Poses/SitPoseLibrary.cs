using UnityEngine;

/// <summary>
/// Runtime library of sit poses baked from PoseTest.
/// Loaded from Resources/Poses/SitPoseLibrary.
/// The class name matches the asset file so Unity can bind the ScriptableObject.
/// </summary>
public class SitPoseLibrary : ScriptableObject
{
    public const string ResourcePath = "Poses/SitPoseLibrary";

    public RuntimeAnimatorController sitController;
    public SitPoseBake maleSofa;
    public SitPoseBake femaleSofa;
    public SitPoseBake maleChair;
    public SitPoseBake femaleChair;

    public SitPoseBake GetSofa(bool female)
    {
        return female ? femaleSofa : maleSofa;
    }

    public SitPoseBake GetChair(bool female)
    {
        return female ? femaleChair : maleChair;
    }

    public SitPoseBake Get(BakedSitPoseId poseId, bool female)
    {
        if (poseId == BakedSitPoseId.Sofa)
            return GetSofa(female);
        if (poseId == BakedSitPoseId.OfficeChair)
            return GetChair(female);
        return null;
    }

    public static SitPoseLibrary Load()
    {
        return Resources.Load<SitPoseLibrary>(ResourcePath);
    }
}
