using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the player's runtime profile photo for the current play session.
/// Survives scene loads; textures are destroyed on quit / play-mode exit.
/// </summary>
public class ProfilePhotoSession : MonoBehaviour
{
    public static ProfilePhotoSession Instance { get; private set; }

    [SerializeField] private RuntimeAnimatorController idleController;

    private ProfilePhotoStudio _studio;
    private ProfilePhoto _playerPhoto;
    private readonly Dictionary<string, ProfilePhoto> _candidatePhotos = new Dictionary<string, ProfilePhoto>();

    public ProfilePhoto PlayerPhoto => _playerPhoto;
    public Texture2D PlayerTexture => _playerPhoto != null ? _playerPhoto.Texture : null;
    public Sprite PlayerSprite => _playerPhoto != null ? _playerPhoto.Sprite : null;
    public ProfilePhotoStudio Studio => _studio;
    public int CandidatePhotoCount => _candidatePhotos.Count;

    /// <summary>
    /// Connects the candidate assembly to this photo session: ElectionSession asks for captures
    /// through <see cref="CandidatePortraitProvider"/>, and candidate UI reads sprites from it.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCandidateBridge()
    {
        CandidatePortraitProvider.CaptureRequested -= HandleCaptureRequested;
        CandidatePortraitProvider.SpriteResolver = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterCandidateBridge()
    {
        CandidatePortraitProvider.CaptureRequested -= HandleCaptureRequested;
        CandidatePortraitProvider.CaptureRequested += HandleCaptureRequested;
        CandidatePortraitProvider.SpriteResolver = ResolveCandidateSprite;
    }

    private static void HandleCaptureRequested(IReadOnlyList<CandidateData> candidates)
    {
        Ensure().CaptureCandidates(candidates);
    }

    private static Sprite ResolveCandidateSprite(CandidateData candidate)
    {
        if (candidate == null || Instance == null || string.IsNullOrEmpty(candidate.Id))
            return null;
        ProfilePhoto photo = Instance.GetCandidatePhoto(candidate.Id);
        return photo != null && photo.IsValid ? photo.Sprite : null;
    }

    public static ProfilePhotoSession Ensure()
    {
        if (Instance != null)
            return Instance;

        var existing = FindAnyObjectByType<ProfilePhotoSession>(FindObjectsInactive.Include);
        if (existing != null)
            return existing;

        var go = new GameObject("ProfilePhotoSession");
        return go.AddComponent<ProfilePhotoSession>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureStudio();
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.quitting += ReleaseAll;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.quitting -= ReleaseAll;
        if (Instance == this)
        {
            ReleaseAll();
            Instance = null;
        }
    }

    public void SetIdleController(RuntimeAnimatorController controller)
    {
        idleController = controller;
        if (_studio != null)
            _studio.IdleController = controller;
    }

    public ProfilePhoto Capture(GameObject prefab)
    {
        return Capture(prefab, passportStyle: false);
    }

    public ProfilePhoto Capture(GameObject prefab, bool passportStyle)
    {
        EnsureStudio();
        if (_studio == null)
            return null;
        _studio.HideFromGameplayCameras();
        return _studio.Capture(prefab, passportStyle);
    }

    public ProfilePhoto Capture(GameObject prefab, bool passportStyle, int variantIndex)
    {
        EnsureStudio();
        if (_studio == null)
            return null;
        _studio.HideFromGameplayCameras();
        return _studio.Capture(prefab, passportStyle, variantIndex);
    }

    /// <summary>
    /// Releases photos of the previous game and captures relaxed (non-passport) photos for the
    /// selected candidates, each with its own pose/camera variant.
    /// </summary>
    public void CaptureCandidates(IReadOnlyList<CandidateData> candidates)
    {
        ReleaseCandidatePhotos(notify: false);
        if (candidates == null)
        {
            CandidatePortraitProvider.NotifyPortraitsChanged();
            return;
        }

        int captured = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            CandidateData candidate = candidates[i];
            if (candidate == null || string.IsNullOrEmpty(candidate.Id) || candidate.ModelPrefab == null)
                continue;

            ProfilePhoto photo = Capture(candidate.ModelPrefab, passportStyle: false, variantIndex: i);
            if (photo == null || !photo.IsValid)
            {
                Debug.LogWarning("ProfilePhotoSession: candidate photo capture failed for " + candidate.Id);
                continue;
            }

            if (_candidatePhotos.TryGetValue(candidate.Id, out ProfilePhoto previous) && previous != null)
                previous.Release();
            photo.Texture.name = candidate.Id + "_CandidatePhoto";
            photo.Sprite.name = candidate.Id + "_CandidateSprite";
            _candidatePhotos[candidate.Id] = photo;
            captured++;
        }

        Debug.Log("ProfilePhotoSession: captured " + captured + " candidate photo(s).");
        CandidatePortraitProvider.NotifyPortraitsChanged();
    }

    public ProfilePhoto GetCandidatePhoto(string candidateId)
    {
        if (string.IsNullOrEmpty(candidateId))
            return null;
        return _candidatePhotos.TryGetValue(candidateId, out ProfilePhoto photo) ? photo : null;
    }

    /// <summary>Runtime candidate sprite, or the candidate's fallback portrait.</summary>
    public Sprite GetCandidateSprite(CandidateData candidate)
    {
        if (candidate == null)
            return null;
        ProfilePhoto photo = GetCandidatePhoto(candidate.Id);
        return photo != null && photo.IsValid ? photo.Sprite : candidate.Portrait;
    }

    public void ReleaseCandidatePhotos()
    {
        ReleaseCandidatePhotos(notify: true);
    }

    private void ReleaseCandidatePhotos(bool notify)
    {
        bool hadAny = _candidatePhotos.Count > 0;
        foreach (var pair in _candidatePhotos)
        {
            if (pair.Value != null)
                pair.Value.Release();
        }
        _candidatePhotos.Clear();
        if (notify && hadAny)
            CandidatePortraitProvider.NotifyPortraitsChanged();
    }

    public void CapturePlayer(GameObject prefab)
    {
        ProfilePhoto photo = Capture(prefab, passportStyle: true);
        ReplacePlayerPhoto(photo);
        if (photo != null && photo.IsValid)
            Debug.Log("ProfilePhotoSession: captured player photo " + photo.Texture.width + "x" + photo.Texture.height);
        else
            Debug.LogError("ProfilePhotoSession: player photo capture failed.");
    }

    public void ReplacePlayerPhoto(ProfilePhoto photo)
    {
        if (_playerPhoto != null)
            _playerPhoto.Release();
        _playerPhoto = photo;
    }

    public void ReleaseAll()
    {
        if (_playerPhoto != null)
        {
            _playerPhoto.Release();
            _playerPhoto = null;
        }
        ReleaseCandidatePhotos(notify: false);
    }

    private void EnsureStudio()
    {
        if (_studio != null)
            return;

        var studioGo = new GameObject("ProfilePhotoStudio");
        studioGo.transform.SetParent(transform, false);
        _studio = studioGo.AddComponent<ProfilePhotoStudio>();
        _studio.IdleController = idleController;
        _studio.EnsureBuilt();
        _studio.HideFromGameplayCameras();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_studio != null)
            _studio.HideFromGameplayCameras();
    }
}
