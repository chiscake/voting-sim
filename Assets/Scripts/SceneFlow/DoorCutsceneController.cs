using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Standalone cutscene scene controller for leaving the apartment.
/// Spawns a lightweight animated copy of the player's chosen character model, plays three static
/// camera shots (leaving the house, approaching the bus stop, the bus pulling up and covering the
/// stop), then fades out and loads the target scene with the requested spawn point.
/// </summary>
[DisallowMultipleComponent]
public class DoorCutsceneController : MonoBehaviour
{
    [Serializable]
    public class WalkRoute
    {
        [Tooltip("Мировые точки маршрута. Персонаж появляется в первой точке и идёт по остальным.")]
        public Transform[] points = Array.Empty<Transform>();

        [Tooltip("Куда персонаж поворачивается лицом после последней точки (градусы вокруг Y). -1 — не поворачивать.")]
        public float endYaw = -1f;
    }

    private const float ArriveRadius = 0.1f;
    private const float StuckTimeout = 0.45f;
    private const float GroundedStickSpeed = 2f;
    private const string LocomotionControllerResourcePath = "Animations/PlayerLocomotion";
    private const float IdleThresholdSpeed = 0.1f;
    private const float BlendChangeSpeed = 5f;

    // Matches Player.prefab CharacterController dimensions so step climbing behaves identically.
    private const float ActorControllerRadius = 0.32f;
    private const float ActorControllerHeight = 1.68f;
    private static readonly Vector3 ActorControllerCenter = new Vector3(0f, 0.86f, 0f);
    private const float ActorControllerStepOffset = 0.25f;
    private const float ActorControllerSlopeLimit = 45f;
    private const float ActorControllerSkinWidth = 0.02f;
    private const float ActorControllerMinMoveDistance = 0.001f;

    private static readonly int SpeedParameterHash = Animator.StringToHash("Speed");
    private static readonly int IsGroundedParameterHash = Animator.StringToHash("IsGrounded");

    [Header("Запуск")]
    [Tooltip("Автоматически запускать катсцену при старте сцены.")]
    [SerializeField] private bool playOnStart = true;

    [Header("Переход в сцену (фоллбэк для прямого запуска)")]
    [SerializeField] private string targetSceneName = "Street";
    [Tooltip("ID точки появления игрока (SceneSpawnPoint) в целевой сцене. Пусто — точка по умолчанию.")]
    [SerializeField] private string targetSpawnPointId = "BusStopArrival";

    [Header("Персонаж")]
    [SerializeField] private PlayerCharacterCatalog characterCatalog;
    [SerializeField] private GameObject fallbackMalePrefab;
    [SerializeField] private GameObject fallbackFemalePrefab;
    [Min(0.1f)] [SerializeField] private float modelScale = 0.93f;
    [SerializeField] private Vector3 bodyLocalOffset = new Vector3(0f, 0f, -0.08f);
    [Tooltip("Скорость шага. 1.05 совпадает со скоростью анимации ходьбы.")]
    [Min(0.1f)] [SerializeField] private float walkSpeed = 1.05f;
    [Tooltip("Скорость доворота корпуса по маршруту, градусов в секунду.")]
    [Min(30f)] [SerializeField] private float turnSpeedDegrees = 360f;
    [SerializeField] private float gravity = 20f;

    [Header("Кадр 1 — выход из дома")]
    [SerializeField] private Camera shot1Camera;
    [Min(0f)] [SerializeField] private float shot1Duration = 5.7f;
    [SerializeField] private WalkRoute shot1Route = new WalkRoute();

    [Header("Кадр 2 — подход к остановке")]
    [SerializeField] private Camera shot2Camera;
    [Min(0f)] [SerializeField] private float shot2Duration = 5.3f;
    [SerializeField] private WalkRoute shot2Route = new WalkRoute();

    [Header("Кадр 3 — автобус на остановке")]
    [SerializeField] private Camera shot3Camera;
    [SerializeField] private WalkRoute shot3Route = new WalkRoute();
    [Tooltip("Автобус. Стартовые позиция и поворот запоминаются при запуске катсцены.")]
    [SerializeField] private Transform bus;
    [Tooltip("Точка остановки автобуса: берётся только координата X, Y и Z остаются стартовыми.")]
    [SerializeField] private Transform busStopPoint;
    [Tooltip("Пауза перед началом движения автобуса, секунды.")]
    [Min(0f)] [SerializeField] private float busStartDelay = 0.4f;
    [Tooltip("Время движения автобуса до остановки, секунды.")]
    [Min(0.01f)] [SerializeField] private float busTravelSeconds = 3f;
    [Tooltip("Сколько автобус стоит на остановке до начала затемнения, секунды.")]
    [Min(0f)] [SerializeField] private float busHoldAfterStopSeconds = 0.5f;
    [Tooltip("Кривая хода автобуса: 0 — старт, 1 — остановка.")]
    [SerializeField] private AnimationCurve busEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Звук автобуса")]
    [Tooltip("AudioSource, на котором играет звук открытия дверей. Если пусто — берётся с объекта Bus или добавляется ему.")]
    [SerializeField] private AudioSource busDoorSource;
    [Tooltip("Звук открытия дверей: играет, когда автобус останавливается у остановки, и затихает вместе с затемнением экрана.")]
    [SerializeField] private AudioClip busDoorOpenClip;
    [Range(0f, 1f)] [SerializeField] private float busDoorOpenVolume = 1f;
    [Tooltip("Постоянный звук мотора (зацикленный). Играет во время кадра с автобусом, становится тише на остановке и затихает вместе с затемнением экрана.")]
    [SerializeField] private BusEngineSound busEngine;

    [Header("Затемнение")]
    [Tooltip("Плавное проявление первого кадра из черноты. 0 — мгновенный показ.")]
    [Min(0f)] [SerializeField] private float revealFirstShotSeconds = 0.3f;
    [Min(0f)] [SerializeField] private float fadeOutSeconds = 0.8f;
    [Tooltip("Пауза на чёрном экране перед загрузкой целевой сцены.")]
    [Min(0f)] [SerializeField] private float loadHoldSeconds = 0.1f;
    [Tooltip("Плавное проявление загруженной сцены из черноты.")]
    [Min(0f)] [SerializeField] private float revealSceneSeconds = 0.6f;

    private SceneFadeOverlay fade;
    private Coroutine sequenceCoroutine;
    private Coroutine revealCoroutine;
    private Coroutine busSoundFadeCoroutine;
    private bool busDoorOpened;
    private bool isPlaying;
    private bool isLoadingScene;

    // Spawned cutscene actor state.
    private GameObject actorRoot;
    private CharacterController characterController;
    private Animator actorAnimator;
    private bool hasAnimatorParameters;
    private float currentAnimBlend;

    // Walk state.
    private Vector3[] walkPoints = Array.Empty<Vector3>();
    private int walkIndex;
    private float walkEndYaw = -1f;
    private float walkYaw;
    private float walkStuckTimer;
    private float verticalVelocity;

    // Bus state.
    private Vector3 busStartPosition;
    private Quaternion busStartRotation = Quaternion.identity;
    private Vector3 busEndPosition;
    private bool busStartCaptured;

    // Resolved destination for this run.
    private string resolvedTargetSceneName;
    private string resolvedTargetSpawnPointId;

    public bool IsPlaying => isPlaying;

    private void Start()
    {
        if (playOnStart)
            Play();
    }

    /// <summary>Starts the cutscene. Returns false if configuration is invalid.</summary>
    public bool Play()
    {
        if (isPlaying)
            return true;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (SceneTransitionManager.ConsumePendingCutsceneTarget(out string pendingScene, out string pendingSpawn))
        {
            resolvedTargetSceneName = pendingScene;
            resolvedTargetSpawnPointId = pendingSpawn;
        }
        else
        {
            resolvedTargetSceneName = string.IsNullOrWhiteSpace(targetSceneName) ? string.Empty : targetSceneName.Trim();
            resolvedTargetSpawnPointId = string.IsNullOrWhiteSpace(targetSpawnPointId) ? null : targetSpawnPointId.Trim();
        }

        if (shot1Camera == null || shot2Camera == null || shot3Camera == null)
        {
            Debug.LogError("DoorCutsceneController: не назначены все три камеры кадров.", this);
            FallbackLoadTarget();
            return false;
        }

        if (!ValidateRoute("Кадр 1", shot1Route) ||
            !ValidateRoute("Кадр 2", shot2Route) ||
            !ValidateRoute("Кадр 3", shot3Route))
        {
            FallbackLoadTarget();
            return false;
        }

        if (string.IsNullOrEmpty(resolvedTargetSceneName) || !Application.CanStreamedLevelBeLoaded(resolvedTargetSceneName))
        {
            Debug.LogError(
                "DoorCutsceneController: сцена '" + resolvedTargetSceneName +
                "' не может быть загружена. Проверьте имя и список сцен в Build Settings.",
                this);
            return false;
        }

        SpawnCutsceneActor();
        if (characterController == null)
        {
            Debug.LogError("DoorCutsceneController: не удалось создать актёра катсцены.", this);
            FallbackLoadTarget();
            return false;
        }

        busStartCaptured = false;
        if (bus != null)
        {
            busStartCaptured = true;
            busStartPosition = bus.position;
            busStartRotation = bus.rotation;
            float stopX = busStopPoint != null ? busStopPoint.position.x : busStartPosition.x;
            busEndPosition = new Vector3(stopX, busStartPosition.y, busStartPosition.z);
        }
        else
        {
            Debug.LogWarning("DoorCutsceneController: автобус не назначен — кадр 3 будет без автобуса.", this);
        }

        EnsureBusAudioSource();
        if (busEngine == null && bus != null)
            busEngine = bus.GetComponent<BusEngineSound>();
        if (busEngine != null)
            busEngine.StopImmediate();

        fade = SceneFadeOverlay.EnsureExists();
        if (fade.Alpha < 0.99f)
            fade.SetAlpha(1f);

        busDoorOpened = false;
        isPlaying = true;
        isLoadingScene = false;
        sequenceCoroutine = StartCoroutine(RunSequence());
        return true;
    }

    private void FallbackLoadTarget()
    {
        if (string.IsNullOrEmpty(resolvedTargetSceneName) || !Application.CanStreamedLevelBeLoaded(resolvedTargetSceneName))
            return;

        if (SceneFadeOverlay.Instance != null)
            SceneFadeOverlay.Instance.FadeToBlackAndLoadScene(resolvedTargetSceneName, resolvedTargetSpawnPointId, 0f, 0f, revealSceneSeconds);
        else
            SceneTransitionManager.LoadScene(resolvedTargetSceneName, resolvedTargetSpawnPointId);
    }

    private void SpawnCutsceneActor()
    {
        if (actorRoot != null)
            Destroy(actorRoot);

        actorRoot = new GameObject("CutsceneActor");
        characterController = actorRoot.AddComponent<CharacterController>();
        characterController.radius = ActorControllerRadius;
        characterController.height = ActorControllerHeight;
        characterController.center = ActorControllerCenter;
        characterController.stepOffset = ActorControllerStepOffset;
        characterController.slopeLimit = ActorControllerSlopeLimit;
        characterController.skinWidth = ActorControllerSkinWidth;
        characterController.minMoveDistance = ActorControllerMinMoveDistance;

        actorAnimator = null;
        hasAnimatorParameters = false;
        currentAnimBlend = 0f;

        GameObject prefab = ResolveChosenPrefab();
        if (prefab == null)
        {
            Debug.LogWarning("DoorCutsceneController: не найден префаб персонажа для катсцены.", this);
            return;
        }

        GameObject model = Instantiate(prefab, actorRoot.transform);
        model.name = prefab.name;
        model.transform.localPosition = bodyLocalOffset;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one * Mathf.Max(0.1f, modelScale);

        DisableModelColliders(model);
        KeepSkinnedBoundsCurrent(model);
        InitializeActorAnimator(model);
    }

    private GameObject ResolveChosenPrefab()
    {
        string sex = PlayerData.Instance != null ? PlayerData.Instance.sex : "M";
        bool female = !string.IsNullOrEmpty(sex) && sex.Trim().ToUpperInvariant().StartsWith("F");
        int modelIndex = PlayerData.Instance != null ? PlayerData.Instance.selectedModelIndex : 0;

        if (characterCatalog != null)
        {
            GameObject catalogPrefab = characterCatalog.GetPrefab(!female, modelIndex);
            if (catalogPrefab != null)
                return catalogPrefab;
        }

        return female ? fallbackFemalePrefab : fallbackMalePrefab;
    }

    private void InitializeActorAnimator(GameObject model)
    {
        Animator anim = model.GetComponentInChildren<Animator>(true);
        if (anim == null || !anim.isHuman)
            return;

        RuntimeAnimatorController controller = Resources.Load<RuntimeAnimatorController>(LocomotionControllerResourcePath);
        if (controller == null)
            return;

        anim.runtimeAnimatorController = controller;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        bool hasSpeed = HasAnimatorParameter(anim, SpeedParameterHash, AnimatorControllerParameterType.Float);
        bool hasGrounded = HasAnimatorParameter(anim, IsGroundedParameterHash, AnimatorControllerParameterType.Bool);
        hasAnimatorParameters = hasSpeed && hasGrounded;
        actorAnimator = anim;

        if (hasAnimatorParameters)
        {
            actorAnimator.SetFloat(SpeedParameterHash, 0f);
            actorAnimator.SetBool(IsGroundedParameterHash, true);
        }
    }

    private static bool HasAnimatorParameter(Animator anim, int hash, AnimatorControllerParameterType type)
    {
        AnimatorControllerParameter[] parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == hash && parameters[i].type == type)
                return true;
        }
        return false;
    }

    private static void DisableModelColliders(GameObject model)
    {
        Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            colliders[i].enabled = false;
    }

    private static void KeepSkinnedBoundsCurrent(GameObject model)
    {
        SkinnedMeshRenderer[] skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skinned.Length; i++)
            skinned[i].updateWhenOffscreen = true;
    }

    private static void SetShotCameraActive(Camera cam, bool active)
    {
        if (cam == null)
            return;

        cam.enabled = active;
        AudioListener listener = cam.GetComponent<AudioListener>();
        if (listener != null)
            listener.enabled = active;
    }

    private IEnumerator RunSequence()
    {
        SetShotCameraActive(shot1Camera, false);
        SetShotCameraActive(shot2Camera, false);
        SetShotCameraActive(shot3Camera, false);
        ResetBus();

        // Shot 1: character leaves the house and walks to the right.
        PlaceActorForShot(shot1Route);
        SetShotCameraActive(shot1Camera, true);
        if (revealFirstShotSeconds > 0f)
            revealCoroutine = StartCoroutine(fade.FadeTo(0f, revealFirstShotSeconds));
        else
            fade.SetAlpha(0f);
        yield return WalkShot(shot1Duration);
        revealCoroutine = null;
        SetShotCameraActive(shot1Camera, false);

        // Shot 2: character walks up to the bus stop.
        PlaceActorForShot(shot2Route);
        SetShotCameraActive(shot2Camera, true);
        yield return WalkShot(shot2Duration);
        SetShotCameraActive(shot2Camera, false);

        // Shot 3: character waits inside the stop while the bus pulls up and covers the stop.
        PlaceActorForShot(shot3Route);
        ResetBus();
        if (busEngine != null)
            busEngine.Play(false);
        SetShotCameraActive(shot3Camera, true);
        yield return ArrivalShot();
        // Keep the last shot camera enabled while the screen fades to black so Unity does not
        // flash "No cameras rendering". It is unloaded with this scene once the next one activates.

        // Fade out together with the bus engine and doors sounds; the persistent overlay loads
        // the next scene and reveals it there.
        sequenceCoroutine = null;
        isLoadingScene = true;
        if (busEngine != null)
            busEngine.FadeOut(fadeOutSeconds);
        if (busDoorSource != null && busDoorSource.isPlaying)
            busSoundFadeCoroutine = StartCoroutine(FadeOutBusDoorSound(fadeOutSeconds));
        fade.FadeToBlackAndLoadScene(
            resolvedTargetSceneName,
            resolvedTargetSpawnPointId,
            fadeOutSeconds,
            loadHoldSeconds,
            revealSceneSeconds);
    }

    private IEnumerator FadeOutBusDoorSound(float seconds)
    {
        if (busDoorSource == null)
            yield break;

        float startVolume = busDoorSource.volume;
        if (seconds <= 0f)
        {
            busDoorSource.volume = 0f;
            busDoorSource.Stop();
            busSoundFadeCoroutine = null;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < seconds && busDoorSource != null)
        {
            elapsed += Time.unscaledDeltaTime;
            busDoorSource.volume = Mathf.Lerp(startVolume, 0f, Mathf.Clamp01(elapsed / seconds));
            yield return null;
        }

        if (busDoorSource != null)
        {
            busDoorSource.volume = 0f;
            busDoorSource.Stop();
        }
        busSoundFadeCoroutine = null;
    }

    private IEnumerator WalkShot(float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            StepWalk(dt);
            yield return null;
        }
    }

    private IEnumerator ArrivalShot()
    {
        float total = Mathf.Max(0f, busStartDelay) + Mathf.Max(0.01f, busTravelSeconds) + Mathf.Max(0f, busHoldAfterStopSeconds);
        float elapsed = 0f;
        while (elapsed < total)
        {
            float dt = Time.unscaledDeltaTime;
            elapsed += dt;
            StepWalk(dt);
            UpdateBus(elapsed);
            yield return null;
        }

        UpdateBus(total);
    }

    private void UpdateBus(float shotTime)
    {
        if (!busStartCaptured || bus == null)
            return;

        float travel = Mathf.Max(0.01f, busTravelSeconds);
        float delay = Mathf.Max(0f, busStartDelay);
        float k = Mathf.Clamp01((shotTime - delay) / travel);
        float eased = busEase != null && busEase.length > 0
            ? busEase.Evaluate(k)
            : Mathf.SmoothStep(0f, 1f, k);
        bus.position = Vector3.LerpUnclamped(busStartPosition, busEndPosition, eased);

        bool arrived = shotTime >= delay + travel - 0.0001f;
        if (busEngine != null)
            busEngine.SetMoving(shotTime >= delay - 0.0001f && !arrived);

        if (!busDoorOpened && arrived)
        {
            busDoorOpened = true;
            PlayBusDoorOpenSound();
        }
    }

    private void EnsureBusAudioSource()
    {
        if (busDoorSource == null && bus != null)
        {
            busDoorSource = bus.GetComponent<AudioSource>();
            if (busDoorSource == null)
            {
                busDoorSource = bus.gameObject.AddComponent<AudioSource>();
                busDoorSource.playOnAwake = false;
                busDoorSource.loop = false;
                busDoorSource.spatialBlend = 0f;
            }
        }

        if (busDoorSource == null)
            return;

        busDoorSource.playOnAwake = false;
        busDoorSource.loop = false;
        busDoorSource.Stop();
        busDoorSource.clip = busDoorOpenClip;
        busDoorSource.volume = Mathf.Clamp01(busDoorOpenVolume);
    }

    private void PlayBusDoorOpenSound()
    {
        if (busDoorSource == null || busDoorOpenClip == null)
            return;

        busDoorSource.Stop();
        busDoorSource.clip = busDoorOpenClip;
        busDoorSource.loop = false;
        busDoorSource.volume = Mathf.Clamp01(busDoorOpenVolume);
        busDoorSource.Play();
    }

    private void ResetBus()
    {
        if (bus != null && busStartCaptured)
            bus.SetPositionAndRotation(busStartPosition, busStartRotation);
    }

    private void PlaceActorForShot(WalkRoute route)
    {
        Vector3[] points = GetRoutePoints(route);
        walkPoints = points;
        walkEndYaw = route.endYaw;
        walkStuckTimer = 0f;

        Vector3 start = points[0];
        float yaw;
        if (points.Length >= 2)
        {
            Vector3 dir = points[1] - start;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
            {
                yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                walkIndex = 1;
            }
            else
            {
                yaw = route.endYaw >= 0f ? route.endYaw : actorRoot.transform.eulerAngles.y;
                walkIndex = 2;
            }
        }
        else
        {
            yaw = route.endYaw >= 0f ? route.endYaw : actorRoot.transform.eulerAngles.y;
            walkIndex = points.Length;
        }

        walkYaw = yaw;
        TeleportActor(start, yaw);
        UpdateActorAnimation(0f, 0f);
    }

    private void TeleportActor(Vector3 position, float yaw)
    {
        bool wasEnabled = characterController.enabled;
        characterController.enabled = false;
        actorRoot.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        characterController.enabled = wasEnabled;
        verticalVelocity = -GroundedStickSpeed;
    }

    private void StepWalk(float dt)
    {
        if (dt <= 0f || actorRoot == null || characterController == null)
            return;

        Vector3 pos = actorRoot.transform.position;
        float yaw = walkYaw;

        while (walkIndex < walkPoints.Length && FlatDistance(pos, walkPoints[walkIndex]) <= ArriveRadius)
        {
            walkIndex++;
            walkStuckTimer = 0f;
        }

        Vector3 horizontal = Vector3.zero;
        bool hasTarget = walkIndex < walkPoints.Length;
        Vector3 target = hasTarget ? walkPoints[walkIndex] : pos;

        if (hasTarget)
        {
            Vector3 to = target - pos;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist > 0.0001f)
            {
                Vector3 dir = to / dist;
                float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, turnSpeedDegrees * dt);
                horizontal = dir * Mathf.Min(walkSpeed * dt, dist);
            }
        }
        else if (walkEndYaw >= 0f)
        {
            yaw = Mathf.MoveTowardsAngle(yaw, walkEndYaw, turnSpeedDegrees * dt);
        }

        if (characterController.isGrounded)
            verticalVelocity = -GroundedStickSpeed;
        else
            verticalVelocity -= Mathf.Max(0f, gravity) * dt;

        characterController.Move(new Vector3(horizontal.x, verticalVelocity * dt, horizontal.z));
        actorRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        walkYaw = yaw;

        float movedHorizontal = FlatDistance(pos, actorRoot.transform.position);
        float horizontalSpeed = movedHorizontal / dt;
        UpdateActorAnimation(horizontalSpeed, dt);

        if (hasTarget)
        {
            float newDist = FlatDistance(actorRoot.transform.position, walkPoints[walkIndex]);
            if (newDist < FlatDistance(pos, walkPoints[walkIndex]) - 0.0005f || newDist <= ArriveRadius)
                walkStuckTimer = 0f;
            else
                walkStuckTimer += dt;

            if (walkStuckTimer >= StuckTimeout)
            {
                walkIndex++;
                walkStuckTimer = 0f;
            }
        }
    }

    private void UpdateActorAnimation(float horizontalSpeed, float dt)
    {
        if (!hasAnimatorParameters || actorAnimator == null)
            return;

        float targetBlend = horizontalSpeed >= IdleThresholdSpeed ? 1f : 0f;
        currentAnimBlend = dt > 0f
            ? Mathf.MoveTowards(currentAnimBlend, targetBlend, BlendChangeSpeed * dt)
            : targetBlend;

        actorAnimator.SetFloat(SpeedParameterHash, currentAnimBlend);
        actorAnimator.SetBool(IsGroundedParameterHash, characterController == null || characterController.isGrounded);
    }

    private void OnDisable()
    {
        if (!isPlaying || isLoadingScene)
            return;

        if (sequenceCoroutine != null)
        {
            StopCoroutine(sequenceCoroutine);
            sequenceCoroutine = null;
        }

        if (revealCoroutine != null)
        {
            StopCoroutine(revealCoroutine);
            revealCoroutine = null;
        }

        if (busSoundFadeCoroutine != null)
        {
            StopCoroutine(busSoundFadeCoroutine);
            busSoundFadeCoroutine = null;
        }

        if (fade != null)
        {
            Destroy(fade.gameObject);
            fade = null;
        }

        if (busDoorSource != null)
        {
            busDoorSource.Stop();
            busDoorSource.volume = Mathf.Clamp01(busDoorOpenVolume);
        }

        if (busEngine != null)
            busEngine.StopImmediate();

        busDoorOpened = false;
        ResetBus();

        if (actorRoot != null)
        {
            Destroy(actorRoot);
            actorRoot = null;
            characterController = null;
            actorAnimator = null;
        }

        isPlaying = false;
    }

    private bool ValidateRoute(string label, WalkRoute route)
    {
        if (route == null || route.points == null || route.points.Length == 0 || route.points[0] == null)
        {
            Debug.LogError("DoorCutsceneController: " + label + " — не назначены точки маршрута.", this);
            return false;
        }

        for (int i = 0; i < route.points.Length; i++)
        {
            if (route.points[i] == null)
            {
                Debug.LogError("DoorCutsceneController: " + label + " — точка " + i + " не назначена.", this);
                return false;
            }
        }

        return true;
    }

    private static Vector3[] GetRoutePoints(WalkRoute route)
    {
        var points = new Vector3[route.points.Length];
        for (int i = 0; i < points.Length; i++)
            points[i] = route.points[i].position;
        return points;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}
