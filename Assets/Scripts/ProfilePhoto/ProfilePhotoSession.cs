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

    public ProfilePhoto PlayerPhoto => _playerPhoto;
    public Texture2D PlayerTexture => _playerPhoto != null ? _playerPhoto.Texture : null;
    public Sprite PlayerSprite => _playerPhoto != null ? _playerPhoto.Sprite : null;
    public ProfilePhotoStudio Studio => _studio;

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
