using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Off-screen photo booth: isolated layer, dedicated camera/lights, plain backdrop.
/// Gameplay cameras never see this rig.
/// </summary>
public class ProfilePhotoStudio : MonoBehaviour
{
    public const string LayerName = "ProfilePhoto";
    public const int PhotoWidth = 512;
    public const int PhotoHeight = 640;

    private static readonly Vector3 StudioOrigin = new Vector3(250f, -80f, 250f);
    private static readonly Color BackdropColor = new Color(0.86f, 0.88f, 0.91f, 1f);

    [SerializeField] private RuntimeAnimatorController idleController;

    private Camera _photoCamera;
    private Transform _subjectRoot;
    private GameObject _backdrop;
    private Light _keyLight;
    private Light _fillLight;
    private int _layer = -1;
    private bool _built;

    public RuntimeAnimatorController IdleController
    {
        get => idleController;
        set => idleController = value;
    }

    public int LayerIndex => _layer;

    public void EnsureBuilt()
    {
        if (_built)
            return;

        _layer = LayerMask.NameToLayer(LayerName);
        if (_layer < 0)
        {
            Debug.LogError("ProfilePhotoStudio: layer '" + LayerName + "' is missing.");
            return;
        }

        transform.position = StudioOrigin;
        BuildSubjectRoot();
        BuildCamera();
        BuildLights();
        BuildBackdrop();
        _built = true;
    }

    public ProfilePhoto Capture(GameObject prefab)
    {
        EnsureBuilt();
        if (!_built || prefab == null || _photoCamera == null)
            return null;

        GameObject subject = Instantiate(prefab, _subjectRoot);
        subject.name = prefab.name + "_PhotoSubject";
        subject.transform.localPosition = Vector3.zero;
        subject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        subject.transform.localScale = Vector3.one;

        PrepareSubject(subject);
        ApplyIdlePose(subject);
        SnapFeetToStudio(subject);
        FrameHeadAndShoulders(subject);
        PlaceBackdrop(subject);

        IsolateSceneLights(true);
        // First URP off-screen submit in a session can return an unlit frame.
        RenderReadableTexture(applyPixels: false);
        Texture2D texture = RenderReadableTexture(applyPixels: true);
        IsolateSceneLights(false);

        DestroyImmediate(subject);

        if (texture == null)
            return null;

        texture.name = prefab.name + "_ProfilePhoto";
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;

        Sprite sprite = Sprite.Create(
            texture,
            new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect);
        sprite.name = prefab.name + "_ProfileSprite";
        return new ProfilePhoto(texture, sprite);
    }

    public void HideFromGameplayCameras()
    {
        EnsureBuilt();
        if (_layer < 0)
            return;

        int mask = 1 << _layer;
        Camera[] cameras = Camera.allCameras;
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null || cam == _photoCamera)
                continue;
            cam.cullingMask &= ~mask;
        }
    }

    private void BuildSubjectRoot()
    {
        var root = new GameObject("PhotoSubjectRoot");
        root.transform.SetParent(transform, false);
        root.layer = _layer;
        _subjectRoot = root.transform;
    }

    private void BuildCamera()
    {
        var camGo = new GameObject("ProfilePhotoCamera");
        camGo.transform.SetParent(transform, false);
        camGo.layer = _layer;
        _photoCamera = camGo.AddComponent<Camera>();
        _photoCamera.enabled = false;
        _photoCamera.clearFlags = CameraClearFlags.SolidColor;
        _photoCamera.backgroundColor = BackdropColor;
        _photoCamera.cullingMask = 1 << _layer;
        _photoCamera.fieldOfView = 26f;
        _photoCamera.nearClipPlane = 0.05f;
        _photoCamera.farClipPlane = 12f;
        _photoCamera.allowHDR = false;
        _photoCamera.allowMSAA = true;
        _photoCamera.depth = -50f;
        _photoCamera.useOcclusionCulling = false;

        UniversalAdditionalCameraData urp = _photoCamera.GetUniversalAdditionalCameraData();
        if (urp != null)
        {
            urp.renderPostProcessing = false;
            urp.renderShadows = false;
            urp.requiresColorOption = CameraOverrideOption.Off;
            urp.requiresDepthOption = CameraOverrideOption.Off;
        }
    }

    private void BuildLights()
    {
        _keyLight = CreateBoothLight("ProfilePhotoKeyLight", new Color(1f, 0.98f, 0.95f), 1.85f, Quaternion.Euler(16f, 188f, 0f));
        _fillLight = CreateBoothLight("ProfilePhotoFillLight", new Color(0.86f, 0.90f, 1f), 0.95f, Quaternion.Euler(10f, 150f, 0f));
    }

    private Light CreateBoothLight(string name, Color color, float intensity, Quaternion rotation)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.rotation = rotation;
        go.layer = _layer;
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        light.cullingMask = 1 << _layer;
        return light;
    }

    private void BuildBackdrop()
    {
        _backdrop = GameObject.CreatePrimitive(PrimitiveType.Quad);
        _backdrop.name = "ProfilePhotoBackdrop";
        _backdrop.transform.SetParent(transform, false);
        _backdrop.layer = _layer;
        Collider col = _backdrop.GetComponent<Collider>();
        if (col != null)
            Destroy(col);

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", BackdropColor);
        mat.color = BackdropColor;
        _backdrop.GetComponent<MeshRenderer>().sharedMaterial = mat;
        _backdrop.transform.localScale = new Vector3(3.2f, 3.2f, 1f);
    }

    private void PrepareSubject(GameObject subject)
    {
        SetLayerRecursive(subject, _layer);

        var colliders = subject.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = false;

        var bodies = subject.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
            bodies[i].isKinematic = true;
    }

    private void ApplyIdlePose(GameObject subject)
    {
        Animator animator = subject.GetComponentInChildren<Animator>();
        if (animator == null)
            return;

        if (idleController != null)
            animator.runtimeAnimatorController = idleController;
        else if (animator.runtimeAnimatorController == null)
            Debug.LogWarning("ProfilePhotoStudio: no idle controller for " + subject.name + "; pose may stay T-pose.");

        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion = false;
        animator.Rebind();
        animator.Update(0f);
        animator.Update(0.45f);
    }

    private static void SnapFeetToStudio(GameObject subject)
    {
        Bounds bounds = ComputeBounds(subject);
        if (bounds.size.sqrMagnitude < 0.0001f)
            return;

        Vector3 pos = subject.transform.position;
        pos.y -= bounds.min.y - subject.transform.parent.position.y;
        subject.transform.position = pos;
    }

    private void FrameHeadAndShoulders(GameObject subject)
    {
        Bounds bounds = ComputeBounds(subject);
        // Passport crop: full head plus shoulders, looking at the face.
        float portraitHeight = Mathf.Clamp(bounds.size.y * 0.38f, 0.52f, 0.78f);
        Vector3 lookAt = new Vector3(bounds.center.x, bounds.max.y - portraitHeight * 0.42f, bounds.center.z);

        Animator animator = subject.GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                lookAt.x = head.position.x;
                lookAt.z = head.position.z;
                lookAt.y = Mathf.Max(lookAt.y, head.position.y - 0.08f);
            }
        }

        float halfFovRad = _photoCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float distance = (portraitHeight * 0.5f) / Mathf.Tan(halfFovRad);
        distance = Mathf.Max(distance, 1.15f);

        // CharacterCreation faces this model with yaw 180, so the face looks toward -Z.
        Vector3 faceForward = subject.transform.forward;
        if (faceForward.sqrMagnitude < 0.001f)
            faceForward = Vector3.back;
        faceForward.y = 0f;
        faceForward.Normalize();

        _photoCamera.transform.position = lookAt + faceForward * distance + Vector3.up * 0.03f;
        _photoCamera.transform.LookAt(lookAt);
        _photoCamera.aspect = (float)PhotoWidth / PhotoHeight;
    }

    private void PlaceBackdrop(GameObject subject)
    {
        Bounds bounds = ComputeBounds(subject);
        Vector3 camPos = _photoCamera.transform.position;
        Vector3 faceForward = subject.transform.forward;
        faceForward.y = 0f;
        if (faceForward.sqrMagnitude < 0.001f)
            faceForward = Vector3.back;
        faceForward.Normalize();
        Vector3 behind = bounds.center - faceForward * 0.55f;
        behind.y = camPos.y;
        _backdrop.transform.position = behind;
        _backdrop.transform.rotation = Quaternion.LookRotation(-faceForward, Vector3.up);
    }

    private Texture2D RenderReadableTexture(bool applyPixels)
    {
        var rt = new RenderTexture(PhotoWidth, PhotoHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        {
            antiAliasing = 4,
            filterMode = FilterMode.Bilinear
        };
        rt.Create();

        RenderTexture previousActive = RenderTexture.active;
        RenderTexture previousTarget = _photoCamera.targetTexture;
        _photoCamera.targetTexture = rt;

        var request = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(_photoCamera, request))
            RenderPipeline.SubmitRenderRequest(_photoCamera, request);
        else
            _photoCamera.Render();

        Texture2D texture = null;
        if (applyPixels)
        {
            RenderTexture.active = rt;
            texture = new Texture2D(PhotoWidth, PhotoHeight, TextureFormat.RGBA32, false, false);
            texture.ReadPixels(new Rect(0, 0, PhotoWidth, PhotoHeight), 0, 0, false);
            texture.Apply(false, false);
        }

        RenderTexture.active = previousActive;
        _photoCamera.targetTexture = previousTarget;
        rt.Release();
        Destroy(rt);
        return texture;
    }

    private readonly List<Light> _sceneLights = new List<Light>();
    private readonly List<int> _sceneLightMasks = new List<int>();

    private void IsolateSceneLights(bool isolate)
    {
        int photoBit = 1 << _layer;
        if (isolate)
        {
            _sceneLights.Clear();
            _sceneLightMasks.Clear();
            Light[] lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            for (int i = 0; i < lights.Length; i++)
            {
                Light light = lights[i];
                if (light == null || light == _keyLight || light == _fillLight)
                    continue;
                _sceneLights.Add(light);
                _sceneLightMasks.Add(light.cullingMask);
                light.cullingMask &= ~photoBit;
            }
        }
        else
        {
            for (int i = 0; i < _sceneLights.Count; i++)
            {
                if (_sceneLights[i] != null)
                    _sceneLights[i].cullingMask = _sceneLightMasks[i];
            }
            _sceneLights.Clear();
            _sceneLightMasks.Clear();
        }
    }

    public static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        Transform t = go.transform;
        for (int i = 0; i < t.childCount; i++)
            SetLayerRecursive(t.GetChild(i).gameObject, layer);
    }

    public static Bounds ComputeBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(go.transform.position, Vector3.one * 0.1f);

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }
}
