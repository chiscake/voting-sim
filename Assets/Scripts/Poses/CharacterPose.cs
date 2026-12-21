using UnityEngine;

/// <summary>
/// Callable entry point for player and NPC posing.
/// Adds <see cref="CharacterPoseDriver"/> when the character does not have one yet.
/// </summary>
public static class CharacterPose
{
    public static CharacterPoseDriver Bind(GameObject character, RuntimeAnimatorController sitController)
    {
        if (character == null)
            return null;

        CharacterPoseDriver driver = character.GetComponent<CharacterPoseDriver>();
        if (driver == null)
            driver = character.GetComponentInChildren<CharacterPoseDriver>();
        if (driver == null)
            driver = character.AddComponent<CharacterPoseDriver>();

        if (sitController != null)
            driver.SetSitController(sitController);

        return driver;
    }

    public static void SitRelaxed(GameObject character, RuntimeAnimatorController sitController)
    {
        SitRelaxed(character, sitController, null, null);
    }

    public static void SitRelaxed(
        GameObject character,
        RuntimeAnimatorController sitController,
        Transform leftHandTarget,
        Transform rightHandTarget)
    {
        CharacterPoseDriver driver = Bind(character, sitController);
        if (driver == null)
            return;

        driver.SetRestHandsOnLap(true);
        driver.Apply(CharacterPoseId.SitRelaxed, leftHandTarget, rightHandTarget);
    }

    public static void SitAtDesk(
        GameObject character,
        RuntimeAnimatorController sitController,
        Transform leftHandTarget,
        Transform rightHandTarget)
    {
        CharacterPoseDriver driver = Bind(character, sitController);
        if (driver != null)
            driver.Apply(CharacterPoseId.SitAtDesk, leftHandTarget, rightHandTarget);
    }

    public static void Clear(GameObject character)
    {
        if (character == null)
            return;

        CharacterPoseDriver driver = character.GetComponent<CharacterPoseDriver>();
        if (driver == null)
            driver = character.GetComponentInChildren<CharacterPoseDriver>();
        if (driver != null)
            driver.Clear();
    }
}
