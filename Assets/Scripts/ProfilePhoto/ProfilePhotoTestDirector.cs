using UnityEngine;

/// <summary>
/// Test-only scene driver. Shows the two character-choice casual models with
/// passport crops, and two candidate models with their captured sprites.
/// Does not write CandidateData or the feed.
/// </summary>
public class ProfilePhotoTestDirector : MonoBehaviour
{
    [SerializeField] private GameObject playerMalePrefab;
    [SerializeField] private GameObject playerFemalePrefab;
    [SerializeField] private GameObject candidateAPrefab;
    [SerializeField] private GameObject candidateBPrefab;
    [SerializeField] private RuntimeAnimatorController idleController;
    [SerializeField] private RuntimeAnimatorController previewIdleController;
    [SerializeField] private Transform playerMaleAnchor;
    [SerializeField] private Transform playerFemaleAnchor;
    [SerializeField] private Transform candidateAAnchor;
    [SerializeField] private Transform candidateBAnchor;
    [SerializeField] private Transform playerMalePortraitAnchor;
    [SerializeField] private Transform playerFemalePortraitAnchor;
    [SerializeField] private Transform portraitAAnchor;
    [SerializeField] private Transform portraitBAnchor;

    public bool Ready { get; private set; }
    public ProfilePhoto PlayerMalePhoto { get; private set; }
    public ProfilePhoto PlayerFemalePhoto { get; private set; }
    public ProfilePhoto CandidateAPhoto { get; private set; }
    public ProfilePhoto CandidateBPhoto { get; private set; }
    public GameObject PlayerMaleInstance { get; private set; }
    public GameObject PlayerFemaleInstance { get; private set; }
    public GameObject CandidateAInstance { get; private set; }
    public GameObject CandidateBInstance { get; private set; }

    private System.Collections.IEnumerator Start()
    {
        ProfilePhotoSession session = ProfilePhotoSession.Ensure();
        if (idleController != null)
            session.SetIdleController(idleController);

        PlayerMaleInstance = SpawnPlayerModel(playerMalePrefab, playerMaleAnchor, "PlayerMale");
        PlayerFemaleInstance = SpawnPlayerModel(playerFemalePrefab, playerFemaleAnchor, "PlayerFemale");
        CandidateAInstance = SpawnCandidateModel(candidateAPrefab, candidateAAnchor, "CandidateA");
        CandidateBInstance = SpawnCandidateModel(candidateBPrefab, candidateBAnchor, "CandidateB");

        // Let URP initialize lighting before the first off-screen booth render.
        yield return null;
        yield return null;

        // Passport crop for the player models. Capture() keeps the session player
        // photo untouched so this test scene does not replace gameplay data.
        PlayerMalePhoto = session.Capture(playerMalePrefab, passportStyle: true);
        PlayerFemalePhoto = session.Capture(playerFemalePrefab, passportStyle: true);
        CandidateAPhoto = session.Capture(candidateAPrefab, passportStyle: false, variantIndex: 0);
        CandidateBPhoto = session.Capture(candidateBPrefab, passportStyle: false, variantIndex: 1);

        ShowPortrait(PlayerMalePhoto, playerMalePortraitAnchor, "PlayerMalePortrait");
        ShowPortrait(PlayerFemalePhoto, playerFemalePortraitAnchor, "PlayerFemalePortrait");
        ShowPortrait(CandidateAPhoto, portraitAAnchor, "CandidateAPortrait");
        ShowPortrait(CandidateBPhoto, portraitBAnchor, "CandidateBPortrait");

        Ready = IsValid(PlayerMalePhoto) && IsValid(PlayerFemalePhoto)
                && IsValid(CandidateAPhoto) && IsValid(CandidateBPhoto);
        if (!Ready)
            Debug.LogError("ProfilePhotoTestDirector: profile photo capture failed.");
        else
            Debug.Log("ProfilePhotoTestDirector: captured player passport photos and two candidate portraits.");
    }

    private void OnDestroy()
    {
        ReleasePhoto(PlayerMalePhoto);
        ReleasePhoto(PlayerFemalePhoto);
        ReleasePhoto(CandidateAPhoto);
        ReleasePhoto(CandidateBPhoto);
        PlayerMalePhoto = null;
        PlayerFemalePhoto = null;
        CandidateAPhoto = null;
        CandidateBPhoto = null;
    }

    private static void ReleasePhoto(ProfilePhoto photo)
    {
        if (photo != null)
            photo.Release();
    }

    private static bool IsValid(ProfilePhoto photo)
    {
        return photo != null && photo.IsValid;
    }

    private GameObject SpawnPlayerModel(GameObject prefab, Transform anchor, string name)
    {
        GameObject instance = SpawnAtAnchor(prefab, anchor, name);
        if (instance == null)
            return null;

        ApplyStraightPose(instance, prefab, previewIdleController != null ? previewIdleController : idleController);
        SnapFeet(instance);
        return instance;
    }

    private GameObject SpawnCandidateModel(GameObject prefab, Transform anchor, string name)
    {
        GameObject instance = SpawnAtAnchor(prefab, anchor, name);
        if (instance == null)
            return null;

        ApplyStraightPose(instance, prefab, idleController);
        SnapFeet(instance);
        return instance;
    }

    private static void ApplyStraightPose(GameObject instance, GameObject prefab, RuntimeAnimatorController controller)
    {
        var pose = instance.AddComponent<CharacterPreviewPose>();
        bool female = IsFemalePrefab(prefab);
        pose.Apply(controller, female);
    }

    private static bool IsFemalePrefab(GameObject prefab)
    {
        if (prefab == null)
            return false;

        string prefabName = prefab.name;
        return prefabName.IndexOf("_F_", System.StringComparison.OrdinalIgnoreCase) >= 0
            || prefabName.IndexOf("woman", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static GameObject SpawnAtAnchor(GameObject prefab, Transform anchor, string name)
    {
        if (prefab == null)
        {
            Debug.LogError("ProfilePhotoTestDirector: missing prefab for " + name);
            return null;
        }

        Vector3 pos = anchor != null ? anchor.position : Vector3.zero;
        Quaternion rot = anchor != null ? anchor.rotation : Quaternion.Euler(0f, 180f, 0f);
        GameObject instance = Instantiate(prefab, pos, rot);
        instance.name = name;
        return instance;
    }

    private static void ShowPortrait(ProfilePhoto photo, Transform anchor, string name)
    {
        if (photo == null || !photo.IsValid || anchor == null)
            return;

        var go = new GameObject(name);
        go.transform.SetParent(anchor, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = photo.Sprite;
        renderer.sortingOrder = 10;

        float spriteHeight = photo.Sprite.rect.height / photo.Sprite.pixelsPerUnit;
        float targetHeight = 1.05f;
        float scale = spriteHeight > 0.001f ? targetHeight / spriteHeight : 1f;
        go.transform.localScale = new Vector3(scale, scale, scale);
    }

    private static void SnapFeet(GameObject go)
    {
        Bounds bounds = ProfilePhotoStudio.ComputeBounds(go);
        if (bounds.size.sqrMagnitude < 0.0001f)
            return;
        Vector3 pos = go.transform.position;
        pos.y -= bounds.min.y;
        go.transform.position = pos;
    }
}
