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
    private Light _faceLight;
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
        return Capture(prefab, passportStyle: false);
    }

    public ProfilePhoto Capture(GameObject prefab, bool passportStyle)
    {
        return Capture(prefab, passportStyle, 0);
    }

    /// <summary>
    /// Captures a photo. Passport shots (<paramref name="passportStyle"/>) always use the strict
    /// frontal crop; candidate shots use one of the relaxed <see cref="CandidatePhotoVariant"/> presets
    /// selected by <paramref name="variantIndex"/> (wrapped by the preset count).
    /// </summary>
    public ProfilePhoto Capture(GameObject prefab, bool passportStyle, int variantIndex)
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
        CharacterPreviewPose.StraightenTorsoFromBindPose(subject);
        if (passportStyle)
        {
            FreezeAnimator(subject);
            AlignPassportHead(subject);
        }
        else
        {
            FreezeAnimator(subject);
        }
        SnapFeetToStudio(subject);

        CandidatePhotoVariant variant = !passportStyle ? GetCandidateVariant(variantIndex) : null;

        // Frame first: the framing aligns the camera with subject.forward, so the relaxed
        // body turn must be applied after it, otherwise the camera would follow the turn.
        FrameHeadAndShoulders(subject, passportStyle);
        if (variant != null)
            ApplyCandidateBodyTurn(subject, variant);
        if (variant != null)
            ApplyCandidateCameraVariant(subject, variant);
        PlaceBackdrop(subject);
        if (variant != null)
            SetBackdropColor(variant.Backdrop);
        ConfigureCaptureLights();

        IsolateSceneLights(true);
        // First URP off-screen submit in a session can return an unlit frame.
        RenderReadableTexture(applyPixels: false);
        Texture2D texture = RenderReadableTexture(applyPixels: true);
        IsolateSceneLights(false);
        RestoreCandidateLights();
        if (variant != null)
            SetBackdropColor(BackdropColor);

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
        _faceLight = CreateBoothLight("ProfilePhotoFaceLight", new Color(1f, 0.97f, 0.93f), 0f, Quaternion.identity);
        _faceLight.enabled = false;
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

    private static void FreezeAnimator(GameObject subject)
    {
        Animator animator = subject.GetComponentInChildren<Animator>();
        if (animator != null)
            animator.enabled = false;
    }

    private static void AlignPassportHead(GameObject subject)
    {
        Animator animator = subject.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head == null)
            return;

        Vector3 desired = subject.transform.forward;
        desired.y = 0f;
        if (desired.sqrMagnitude < 0.0001f)
            desired = Vector3.back;
        desired.Normalize();

        Vector3 current = head.forward.normalized;
        // Idle already faces the booth camera. Only correct a small residual turn.
        if (Vector3.Dot(current, desired) < 0.55f)
            return;

        Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        Transform pivot = neck != null ? neck : head;
        pivot.rotation = Quaternion.FromToRotation(current, desired) * pivot.rotation;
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

    private void ConfigureCaptureLights()
    {
        // Same key, fill, and face lights for player passport shots and candidate shots.
        Vector3 lookAt = _photoCamera.transform.position + _photoCamera.transform.forward * 1.2f;
        Vector3 keyPos = _photoCamera.transform.position
                         + _photoCamera.transform.up * 0.22f
                         + _photoCamera.transform.right * 0.28f;
        Vector3 fillPos = _photoCamera.transform.position
                          - _photoCamera.transform.up * 0.06f
                          - _photoCamera.transform.right * 0.30f;

        _keyLight.transform.position = keyPos;
        _keyLight.transform.LookAt(lookAt);
        _keyLight.intensity = 0.58f;
        _keyLight.color = new Color(1f, 0.96f, 0.92f);

        _fillLight.transform.position = fillPos;
        _fillLight.transform.LookAt(lookAt);
        _fillLight.intensity = 0.50f;
        _fillLight.color = new Color(0.88f, 0.92f, 1f);

        _faceLight.enabled = true;
        _faceLight.transform.position = _photoCamera.transform.position + _photoCamera.transform.up * 0.04f;
        _faceLight.transform.LookAt(lookAt);
        _faceLight.intensity = 0.36f;
        _faceLight.color = new Color(1f, 0.98f, 0.95f);
    }

    private void RestoreCandidateLights()
    {
        _keyLight.transform.localPosition = Vector3.zero;
        _keyLight.transform.rotation = Quaternion.Euler(16f, 188f, 0f);
        _keyLight.intensity = 1.85f;
        _keyLight.color = new Color(1f, 0.98f, 0.95f);

        _fillLight.transform.localPosition = Vector3.zero;
        _fillLight.transform.rotation = Quaternion.Euler(10f, 150f, 0f);
        _fillLight.intensity = 0.95f;
        _fillLight.color = new Color(0.86f, 0.90f, 1f);

        if (_faceLight != null)
        {
            _faceLight.enabled = false;
            _faceLight.intensity = 0f;
        }
    }

    private void FrameHeadAndShoulders(GameObject subject, bool passportStyle)
    {
        if (passportStyle)
        {
            FramePassportCrop(subject);
            return;
        }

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

    private void FramePassportCrop(GameObject subject)
    {
        Bounds bounds = ComputeBounds(subject);
        Animator animator = subject.GetComponentInChildren<Animator>();

        float crownY = bounds.max.y;
        float chinY = EstimateChinY(animator, bounds);
        float faceHeight = Mathf.Max(0.08f, crownY - chinY);

        // 35x45 mm passport: chin-to-crown about 34 mm, margin above the hair,
        // neck and upper shoulders at the bottom. Chest stays out of frame.
        const float faceOfFrame = 34f / 45f;
        // Chin estimate sits a little high on this rig, so open the frame slightly
        // to land chin-to-crown inside the 32-36 mm band.
        float frameHeight = faceHeight / faceOfFrame * 1.04f;
        float topMargin = frameHeight * (6.5f / 45f);
        float frameTop = crownY + topMargin;
        float frameCenterY = frameTop - frameHeight * 0.5f;

        Vector3 aim = new Vector3(bounds.center.x, frameCenterY, bounds.center.z);
        if (animator != null && animator.isHuman)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                aim.x = head.position.x;
                aim.z = head.position.z;
            }
        }

        float halfFovRad = _photoCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float distance = (frameHeight * 0.5f) / Mathf.Tan(halfFovRad);
        distance = Mathf.Max(distance, 0.35f);

        Vector3 faceForward = subject.transform.forward;
        if (faceForward.sqrMagnitude < 0.001f)
            faceForward = Vector3.back;
        faceForward.y = 0f;
        faceForward.Normalize();

        _photoCamera.transform.position = aim + faceForward * distance;
        _photoCamera.transform.LookAt(aim);
        _photoCamera.aspect = (float)PhotoWidth / PhotoHeight;
    }

    private static float EstimateChinY(Animator animator, Bounds bounds)
    {
        if (animator != null && animator.isHuman)
        {
            Transform jaw = animator.GetBoneTransform(HumanBodyBones.Jaw);
            if (jaw != null)
                return jaw.position.y;

            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            if (head != null && neck != null)
                return Mathf.Lerp(neck.position.y, head.position.y, 0.28f);
            if (neck != null)
                return neck.position.y;
        }

        return bounds.max.y - bounds.size.y * 0.14f;
    }

    /// <summary>Relaxed framing preset for candidate photos (not used for passport shots).</summary>
    private sealed class CandidatePhotoVariant
    {
        /// <summary>Body turn around the vertical axis, degrees (positive = turns to the subject's left).</summary>
        public readonly float BodyYaw;
        /// <summary>Camera orbit around the subject, degrees.</summary>
        public readonly float CameraYaw;
        /// <summary>Camera shift to its right, metres.</summary>
        public readonly float CameraSide;
        /// <summary>Camera shift up, metres.</summary>
        public readonly float CameraHeight;
        /// <summary>Multiplier for the camera distance (below 1 = closer crop).</summary>
        public readonly float DistanceScale;
        public readonly Color Backdrop;

        public CandidatePhotoVariant(float bodyYaw, float cameraYaw, float cameraSide, float cameraHeight, float distanceScale, Color backdrop)
        {
            BodyYaw = bodyYaw;
            CameraYaw = cameraYaw;
            CameraSide = cameraSide;
            CameraHeight = cameraHeight;
            DistanceScale = distanceScale;
            Backdrop = backdrop;
        }
    }

    private static readonly Color BackdropWarm = new Color(0.90f, 0.88f, 0.84f, 1f);
    private static readonly Color BackdropCool = new Color(0.83f, 0.87f, 0.92f, 1f);
    private static readonly Color BackdropSage = new Color(0.85f, 0.89f, 0.86f, 1f);
    private static readonly Color BackdropRose = new Color(0.90f, 0.86f, 0.87f, 1f);

    private static readonly CandidatePhotoVariant[] CandidateVariants =
    {
        new CandidatePhotoVariant( 18f,  -6f,  0.02f,  0.00f, 1.00f, BackdropColor),
        new CandidatePhotoVariant(-16f,   8f, -0.02f,  0.02f, 1.04f, BackdropWarm),
        new CandidatePhotoVariant( 24f,   4f,  0.03f, -0.02f, 0.96f, BackdropCool),
        new CandidatePhotoVariant(-22f,  -5f, -0.03f,  0.00f, 1.00f, BackdropSage),
        new CandidatePhotoVariant( 14f,  10f,  0.00f,  0.03f, 1.06f, BackdropRose),
    };

    public static int CandidateVariantCount => CandidateVariants.Length;

    private static CandidatePhotoVariant GetCandidateVariant(int variantIndex)
    {
        int count = CandidateVariants.Length;
        int index = ((variantIndex % count) + count) % count;
        return CandidateVariants[index];
    }

    private static void ApplyCandidateBodyTurn(GameObject subject, CandidatePhotoVariant variant)
    {
        if (Mathf.Approximately(variant.BodyYaw, 0f))
            return;

        // Turn around the vertical axis through the head so the face stays near the frame centre.
        Vector3 pivot = subject.transform.position;
        Bounds bounds = ComputeBounds(subject);
        pivot.x = bounds.center.x;
        pivot.z = bounds.center.z;

        Animator animator = subject.GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
            {
                pivot.x = head.position.x;
                pivot.z = head.position.z;
            }
        }

        subject.transform.RotateAround(pivot, Vector3.up, variant.BodyYaw);
    }

    private void ApplyCandidateCameraVariant(GameObject subject, CandidatePhotoVariant variant)
    {
        Transform cam = _photoCamera.transform;
        Vector3 forward = cam.forward;
        Vector3 aim = GetCandidateAimPoint(subject, cam);

        Vector3 offset = cam.position - aim;
        offset = Quaternion.AngleAxis(variant.CameraYaw, Vector3.up) * offset;
        offset *= Mathf.Max(0.5f, variant.DistanceScale);

        cam.position = aim + offset;
        cam.rotation = Quaternion.LookRotation(aim - cam.position, Vector3.up);
        cam.position += cam.right * variant.CameraSide + Vector3.up * variant.CameraHeight;
        cam.rotation = Quaternion.LookRotation(aim - cam.position, Vector3.up);
    }

    private static Vector3 GetCandidateAimPoint(GameObject subject, Transform cam)
    {
        // Intersect the camera forward ray with the vertical plane through the head.
        Bounds bounds = ComputeBounds(subject);
        Vector3 headPoint = bounds.center;
        Animator animator = subject.GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null)
                headPoint = head.position;
        }

        Vector3 origin = cam.position;
        Vector3 dir = cam.forward;
        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        Vector3 toHead = headPoint - origin;
        float denom = flat.sqrMagnitude;
        if (denom < 0.0001f)
            return origin + dir;

        float t = (toHead.x * flat.x + toHead.z * flat.z) / denom;
        if (t <= 0.01f)
            return origin + dir;
        return origin + dir * t;
    }

    private void SetBackdropColor(Color color)
    {
        if (_photoCamera != null)
            _photoCamera.backgroundColor = color;
        if (_backdrop == null)
            return;

        Material mat = _backdrop.GetComponent<MeshRenderer>().sharedMaterial;
        if (mat == null)
            return;
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        mat.color = color;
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
                if (light == null || light == _keyLight || light == _fillLight || light == _faceLight)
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
