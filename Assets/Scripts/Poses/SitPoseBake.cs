using System;
using UnityEngine;


/// <summary>
/// One furniture-local handle copied from PoseTest.
/// Positions stay in the furniture root space so the same bake fits every instance.
/// </summary>
[Serializable]
public class SitPoseHandleBake
{
    public Vector3 localPosition;
    public Quaternion localRotation = Quaternion.identity;
}

/// <summary>
/// Baked sit pose for one character sex on one furniture type.
/// Character and handle transforms are stored relative to the furniture root.
/// </summary>
[Serializable]
public class SitPoseBake
{
    public CharacterPoseId pose = CharacterPoseId.SitRelaxed;
    public Vector3 characterLocalPosition;
    public Quaternion characterLocalRotation = Quaternion.identity;
    public SitPoseHandleBake leftHand = new SitPoseHandleBake();
    public SitPoseHandleBake rightHand = new SitPoseHandleBake();
    public SitPoseHandleBake leftLowerArm = new SitPoseHandleBake();
    public SitPoseHandleBake rightLowerArm = new SitPoseHandleBake();
    public SitPoseHandleBake hips = new SitPoseHandleBake();
    public SitPoseHandleBake chest = new SitPoseHandleBake();

    public bool IsValid =>
        leftHand != null && rightHand != null
        && leftLowerArm != null && rightLowerArm != null
        && hips != null && chest != null;
}
