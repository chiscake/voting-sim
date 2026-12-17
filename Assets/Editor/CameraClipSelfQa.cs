using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Offline captures for FPS camera wall/door clipping Self-QA.
/// Places the capsule flush against Home Room geometry (no forced penetration),
/// runs the collision handler, and renders the gameplay camera.
/// Menu: Voting Sim → QA → Capture Camera Clip After Shots
/// Batch: -executeMethod CameraClipSelfQa.CaptureAfterShots
/// </summary>
public static class CameraClipSelfQa
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string OutputDir = "/cursor/stores/self/media/camera-clip";

    // Home Room wrapper floor is 4.5 x 6.2 centered near origin.
    private static readonly Vector3 HomeRoomCenter = Vector3.zero;
    private static readonly Vector3 HomeCornerWall = new Vector3(-2.25f, 1.5f, -3.1f);
    private static readonly Vector3 HomeDoorFallback = new Vector3(2.027f, 1.005f, -1.9f);

    [MenuItem("Voting Sim/QA/Capture Camera Clip After Shots")]
    public static void CaptureAfterShots()
    {
        if (!Directory.Exists(OutputDir))
            Directory.CreateDirectory(OutputDir);

        EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);

        PlayerController player = Object.FindAnyObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogError("CameraClipSelfQa: PlayerController not found in Home scene.");
            QuitIfBatch(1);
            return;
        }

        CharacterController cc = player.GetComponent<CharacterController>();
        Camera cam = player.GetComponentInChildren<Camera>();
        if (cc == null || cam == null)
        {
            Debug.LogError("CameraClipSelfQa: missing CharacterController or Camera.");
            QuitIfBatch(1);
            return;
        }

        player.mainCamera = cam;
        player.characterController = cc;
        cam.transform.localPosition = new Vector3(0f, 1.5f, 0f);

        var collision = new PlayerCameraCollisionHandler(player);
        collision.ApplyNearClip();

        Vector3 doorCenter = FindDoorCenter(HomeDoorFallback);

        PlaceFlush(cc, player.transform, HomeCornerWall, lookAt: HomeCornerWall);
        NudgeToward(cc, player.transform, HomeCornerWall);
        cam.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        collision.LateUpdate();
        LogClearance(player, cam, "corner");
        CaptureCamera(cam, Path.Combine(OutputDir, "after-corner.png"));

        PlaceFlush(cc, player.transform, doorCenter, lookAt: doorCenter);
        NudgeToward(cc, player.transform, doorCenter);
        cam.transform.localPosition = new Vector3(0f, 1.5f, 0f);
        collision.LateUpdate();
        LogClearance(player, cam, "door");
        CaptureCamera(cam, Path.Combine(OutputDir, "after-door.png"));

        Debug.Log($"CameraClipSelfQa: wrote after shots to {OutputDir}");
        QuitIfBatch(0);
    }

    private static void NudgeToward(CharacterController cc, Transform player, Vector3 wallPoint)
    {
        Vector3 flat = new Vector3(wallPoint.x, 0f, wallPoint.z);
        Vector3 dir = (flat - player.position);
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-6f) return;
        cc.Move(dir.normalized * (cc.skinWidth * 0.5f));
        Physics.SyncTransforms();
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

    private static void PlaceFlush(
        CharacterController cc,
        Transform player,
        Vector3 wallPoint,
        Vector3 lookAt)
    {
        Vector3 flatWall = new Vector3(wallPoint.x, 0f, wallPoint.z);
        Vector3 inward = (HomeRoomCenter - flatWall);
        inward.y = 0f;
        if (inward.sqrMagnitude < 1e-4f)
            inward = Vector3.back;
        else
            inward.Normalize();

        // Stand just clear of the wall by capsule radius (realistic flush).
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

    private static void CaptureCamera(Camera cam, string path)
    {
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
        Debug.Log($"CameraClipSelfQa: saved {path}");

        cam.targetTexture = prev;
        RenderTexture.active = prevActive;
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rt);
    }

    private static void QuitIfBatch(int code)
    {
        if (Application.isBatchMode)
            EditorApplication.Exit(code);
    }
}
