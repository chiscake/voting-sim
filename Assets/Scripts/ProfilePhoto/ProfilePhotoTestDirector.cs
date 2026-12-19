using UnityEngine;

/// <summary>
/// Test-only scene driver: photograph two candidate prefabs and show each
/// model beside its captured sprite. Does not write CandidateData or the feed.
/// </summary>
public class ProfilePhotoTestDirector : MonoBehaviour
{
    [SerializeField] private GameObject candidateAPrefab;
    [SerializeField] private GameObject candidateBPrefab;
    [SerializeField] private RuntimeAnimatorController idleController;
    [SerializeField] private Transform candidateAAnchor;
    [SerializeField] private Transform candidateBAnchor;
    [SerializeField] private Transform portraitAAnchor;
    [SerializeField] private Transform portraitBAnchor;

    public bool Ready { get; private set; }
    public ProfilePhoto CandidateAPhoto { get; private set; }
    public ProfilePhoto CandidateBPhoto { get; private set; }
    public GameObject CandidateAInstance { get; private set; }
    public GameObject CandidateBInstance { get; private set; }

    private System.Collections.IEnumerator Start()
    {
        ProfilePhotoSession session = ProfilePhotoSession.Ensure();
        if (idleController != null)
            session.SetIdleController(idleController);

        CandidateAInstance = SpawnDisplayModel(candidateAPrefab, candidateAAnchor, "CandidateA");
        CandidateBInstance = SpawnDisplayModel(candidateBPrefab, candidateBAnchor, "CandidateB");

        // Let URP initialize lighting before the first off-screen booth render.
        yield return null;
        yield return null;

        CandidateAPhoto = session.Capture(candidateAPrefab);
        CandidateBPhoto = session.Capture(candidateBPrefab);

        ShowPortrait(CandidateAPhoto, portraitAAnchor, "CandidateAPortrait");
        ShowPortrait(CandidateBPhoto, portraitBAnchor, "CandidateBPortrait");

        Ready = CandidateAPhoto != null && CandidateAPhoto.IsValid
                && CandidateBPhoto != null && CandidateBPhoto.IsValid;
        if (!Ready)
            Debug.LogError("ProfilePhotoTestDirector: candidate capture failed.");
        else
            Debug.Log("ProfilePhotoTestDirector: captured two candidate portraits.");
    }

    private void OnDestroy()
    {
        if (CandidateAPhoto != null)
            CandidateAPhoto.Release();
        if (CandidateBPhoto != null)
            CandidateBPhoto.Release();
        CandidateAPhoto = null;
        CandidateBPhoto = null;
    }

    private GameObject SpawnDisplayModel(GameObject prefab, Transform anchor, string name)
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

        Animator animator = instance.GetComponentInChildren<Animator>();
        if (animator != null)
        {
            if (idleController != null)
                animator.runtimeAnimatorController = idleController;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            animator.Update(0.45f);
        }

        SnapFeet(instance);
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
