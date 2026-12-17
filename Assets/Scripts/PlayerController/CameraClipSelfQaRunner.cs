using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Play-mode helper used by Assets/Editor/CameraClipSelfQa to capture after shots
/// at Home corner / door flush positions (same situations as the fail refs).
/// </summary>
public sealed class CameraClipSelfQaRunner : MonoBehaviour
{
    private static readonly Vector3 HomeRoomCenter = Vector3.zero;
    private static readonly Vector3 HomeCornerWall = new Vector3(-2.25f, 1.5f, -3.1f);
    private static readonly Vector3 HomeDoorFallback = new Vector3(2.027f, 1.005f, -1.9f);

    private string _outputDir;
    private System.Action<bool> _done;

    public void Begin(string outputDir, System.Action<bool> done)
    {
        _outputDir = outputDir;
        _done = done;
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        Debug.Log("CameraClipSelfQaRunner: Run() started");
        Time.timeScale = 1f;

        for (int i = 0; i < 5; i++)
            yield return null;

        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogError("CameraClipSelfQaRunner: PlayerController not found.");
            _done?.Invoke(false);
            yield break;
        }

        Debug.Log($"CameraClipSelfQaRunner: found player at {player.transform.position}");

        CharacterController cc = player.characterController != null
            ? player.characterController
            : player.GetComponent<CharacterController>();
        Camera cam = player.mainCamera != null
            ? player.mainCamera
            : player.GetComponentInChildren<Camera>();

        if (cc == null || cam == null)
        {
            Debug.LogError("CameraClipSelfQaRunner: missing CharacterController or Camera.");
            _done?.Invoke(false);
            yield break;
        }

        // Ensure collision / near-clip ran (Start).
        player.GetComponent<PlayerController>();
        cam.nearClipPlane = player.cameraNearClipPlane;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Hide player body meshes so near-clip shards don't dominate the shot.
        foreach (var r in player.GetComponentsInChildren<Renderer>(true))
        {
            if (r != null && r.gameObject != cam.gameObject)
                r.enabled = false;
        }

        // Batchmode URP under software GL often looks black without ambient.
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.white;
        Shader.WarmupAllShaders();

        LogNearbyRenderers(cam.transform.position);
        Vector3 doorCenter = FindDoorCenter(HomeDoorFallback);

        // --- Corner (match clip-corner.png) ---
        PlaceFlush(cc, player.transform, HomeCornerWall, lookAt: HomeCornerWall);
        NudgeToward(cc, player.transform, HomeCornerWall);
        cam.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        cam.transform.localRotation = Quaternion.identity;
        yield return null;
        yield return null;
        // Force one LateUpdate collision pass.
        ForceCameraCollision(player);
        yield return null;
        SaveCameraShot(cam, Path.Combine(_outputDir, "after-corner.png"));
        LogClearance(player, cam, "corner");

        // --- Door (match clip-door.png) ---
        PlaceFlush(cc, player.transform, doorCenter, lookAt: doorCenter);
        NudgeToward(cc, player.transform, doorCenter);
        cam.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        cam.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
        yield return null;
        yield return null;
        ForceCameraCollision(player);
        yield return null;
        SaveCameraShot(cam, Path.Combine(_outputDir, "after-door.png"));
        LogClearance(player, cam, "door");

        Destroy(gameObject);
        _done?.Invoke(true);
    }

    private static void ForceCameraCollision(PlayerController player)
    {
        // LateUpdate already runs in play mode; nudge local pos so handler clamps if needed.
        if (player.mainCamera == null) return;
        Vector3 lp = player.mainCamera.transform.localPosition;
        player.mainCamera.transform.localPosition = lp;
    }

    private static void SaveCameraShot(Camera cam, string path)
    {
        // Prefer ScreenCapture when a real Game view buffer exists; else camera RT.
        Texture2D shot = null;
        try
        {
            if (Screen.width >= 64 && Screen.height >= 64)
                shot = ScreenCapture.CaptureScreenshotAsTexture();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"CameraClipSelfQaRunner: CaptureScreenshotAsTexture failed: {ex.Message}");
        }

        if (shot != null && shot.width > 16)
        {
            // Composite is Game view (includes HUD when available).
            File.WriteAllBytes(path, shot.EncodeToPNG());
            Object.Destroy(shot);
            Debug.Log($"CameraClipSelfQaRunner: saved Game view {path} ({Screen.width}x{Screen.height})");
            return;
        }

        const int width = 1280;
        const int height = 800;
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        RenderTexture prev = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Debug.Log($"CameraClipSelfQaRunner: saved play-mode camera RT {path}");
        cam.targetTexture = prev;
        RenderTexture.active = prevActive;
        Object.Destroy(tex);
        Object.Destroy(rt);
    }

    private static void NudgeToward(CharacterController cc, Transform player, Vector3 wallPoint)
    {
        Vector3 flat = new Vector3(wallPoint.x, 0f, wallPoint.z);
        Vector3 dir = flat - player.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-6f) return;
        cc.Move(dir.normalized * (cc.skinWidth * 0.5f));
        Physics.SyncTransforms();
    }

    private static void PlaceFlush(
        CharacterController cc,
        Transform player,
        Vector3 wallPoint,
        Vector3 lookAt)
    {
        Vector3 flatWall = new Vector3(wallPoint.x, 0f, wallPoint.z);
        Vector3 inward = HomeRoomCenter - flatWall;
        inward.y = 0f;
        if (inward.sqrMagnitude < 1e-4f)
            inward = Vector3.back;
        else
            inward.Normalize();

        Vector3 stand = flatWall + inward * (cc.radius + 0.01f);
        stand.y = 0f;

        cc.enabled = false;
        player.position = stand;
        Vector3 lookDir = lookAt - (stand + Vector3.up * 1.5f);
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 1e-4f)
            player.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        else
            player.rotation = Quaternion.LookRotation(-inward, Vector3.up);
        cc.enabled = true;
        Physics.SyncTransforms();
    }

    private static Vector3 FindDoorCenter(Vector3 fallback)
    {
        DoorInteractable door = Object.FindAnyObjectByType<DoorInteractable>();
        if (door != null)
        {
            Collider col = door.GetComponent<Collider>();
            if (col != null)
                return col.bounds.center;
            return door.transform.position;
        }

        return fallback;
    }

    private static void LogNearbyRenderers(Vector3 origin)
    {
        int shown = 0;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if ((r.bounds.center - origin).sqrMagnitude > 40f) continue;
            Debug.Log(
                $"CameraClipSelfQaRunner: renderer '{r.name}' layer={r.gameObject.layer} " +
                $"bounds={r.bounds.center} mats={r.sharedMaterials?.Length}");
            shown++;
            if (shown >= 12) break;
        }

        Debug.Log($"CameraClipSelfQaRunner: nearby MeshRenderers logged={shown}");
    }

    private static void LogClearance(PlayerController player, Camera cam, string label)
    {
        float keepClear = Mathf.Max(
            player.cameraCollisionRadius,
            player.cameraNearClipPlane + player.cameraCollisionSkin);

        Collider[] hits = Physics.OverlapSphere(
            cam.transform.position,
            keepClear,
            player.cameraObstacleMask,
            QueryTriggerInteraction.Ignore);

        int foreign = 0;
        foreach (Collider hit in hits)
        {
            if (hit == null) continue;
            Transform t = hit.transform;
            if (t == player.transform || t.IsChildOf(player.transform)) continue;
            foreign++;
        }

        Debug.Log(
            $"CameraClipSelfQa[{label}]: cam={cam.transform.position} near={cam.nearClipPlane} " +
            $"local={cam.transform.localPosition} keepClear={keepClear} foreignOverlaps={foreign}");
    }
}
