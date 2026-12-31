using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Scripted cutscene shown when the player uses the apartment exit door.
/// Fades gameplay to black, plays three static camera shots (leaving the house, approaching the
/// bus stop, the bus pulling up and covering the stop), then fades out and loads the target scene.
/// Cameras, character, bus and route waypoints are placed in the scene by hand; this component
/// only plays them and moves the player/bus along the authored routes.
/// </summary>
[DisallowMultipleComponent]
public class DoorCutsceneController : MonoBehaviour
{
    [Serializable]
    public class WalkRoute
    {
        [Tooltip("Мировые точки маршрута. Игрок появляется в первой точке и идёт по остальным.")]
        public Transform[] points = Array.Empty<Transform>();

        [Tooltip("Куда игрок поворачивается лицом после последней точки (градусы вокруг Y). -1 — не поворачивать.")]
        public float endYaw = -1f;
    }

    private struct CameraState
    {
        public Camera camera;
        public bool wasEnabled;
    }

    private const float ArriveRadius = 0.1f;
    private const float StuckTimeout = 0.45f;
    private const float GroundedStickSpeed = 2f;

    [Header("Переход в сцену")]
    [SerializeField] private string targetSceneName = "Street";
    [Tooltip("ID точки появления игрока (SceneSpawnPoint) в целевой сцене. Пусто — точка по умолчанию.")]
    [SerializeField] private string targetSpawnPointId = "BusStopArrival";

    [Header("Игрок")]
    [Tooltip("Если пусто — ищется в сцене.")]
    [SerializeField] private PlayerController player;
    [Tooltip("Скорость шага. 1.05 совпадает со скоростью анимации ходьбы.")]
    [Min(0.1f)] [SerializeField] private float walkSpeed = 1.05f;
    [Tooltip("Скорость доворота корпуса по маршруту, градусов в секунду.")]
    [Min(30f)] [SerializeField] private float turnSpeedDegrees = 360f;
    [SerializeField] private float gravity = 20f;
    [Tooltip("UI, скрываемый на время катсцены (HUD, телефон).")]
    [SerializeField] private GameObject[] hideDuringCutscene = Array.Empty<GameObject>();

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
    [Min(0f)] [SerializeField] private float fadeToBlackSeconds = 0.7f;
    [Min(0f)] [SerializeField] private float blackHoldSeconds = 0.15f;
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

    // Saved state for abort/restore.
    private readonly List<CameraState> cameraStates = new List<CameraState>();
    private Camera gameplayCamera;
    private bool[] hiddenObjectsWereActive = Array.Empty<bool>();
    private bool visualWasShown;
    private bool visualStateCaptured;

    // Player walk state.
    private CharacterController characterController;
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

    public bool IsPlaying => isPlaying;

    /// <summary>Starts the cutscene. Returns false if it cannot start (configuration problem).</summary>
    public bool Play()
    {
        return Play(null);
    }

    /// <summary>Starts the cutscene for the player that interacted with the door.</summary>
    public bool Play(PlayerController interactor)
    {
        if (isPlaying)
            return true;

        if (player == null)
            player = interactor != null ? interactor : FindAnyObjectByType<PlayerController>();

        if (player == null)
        {
            Debug.LogError("DoorCutsceneController: PlayerController не найден.", this);
            return false;
        }

        if (shot1Camera == null || shot2Camera == null || shot3Camera == null)
        {
            Debug.LogError("DoorCutsceneController: не назначены все три камеры кадров.", this);
            return false;
        }

        if (!ValidateRoute("Кадр 1", shot1Route) ||
            !ValidateRoute("Кадр 2", shot2Route) ||
            !ValidateRoute("Кадр 3", shot3Route))
        {
            return false;
        }

        string sceneName = string.IsNullOrWhiteSpace(targetSceneName) ? string.Empty : targetSceneName.Trim();
        if (string.IsNullOrEmpty(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError(
                "DoorCutsceneController: сцена '" + targetSceneName +
                "' не может быть загружена. Проверьте имя и список сцен в Build Settings.",
                this);
            return false;
        }

        characterController = player.characterController != null
            ? player.characterController
            : player.GetComponent<CharacterController>();

        if (characterController == null)
        {
            Debug.LogError("DoorCutsceneController: у игрока нет CharacterController.", this);
            return false;
        }

        gameplayCamera = player.mainCamera != null
            ? player.mainCamera
            : player.GetComponentInChildren<Camera>(true);

        RememberCameraStates();

        // The player must have empty hands before the cutscene starts: put the held item away first.
        player.FreeHands();

        // Lock the player and show the third-person character (with its head) for the shot cameras.
        player.BeginBodyControlLock();
        player.SetBodyModelPinnedToRoot(true);

        PlayerCharacterVisual visual = player.GetComponent<PlayerCharacterVisual>();
        if (visual != null)
        {
            visualWasShown = visual.ShowCharacterModel;
            visualStateCaptured = true;
            visual.ShowCharacterModel = true;
            visual.SetHeadVisible(true);
        }

        hiddenObjectsWereActive = new bool[hideDuringCutscene != null ? hideDuringCutscene.Length : 0];
        for (int i = 0; i < hiddenObjectsWereActive.Length; i++)
        {
            GameObject target = hideDuringCutscene[i];
            hiddenObjectsWereActive[i] = target != null && target.activeSelf;
            if (target != null)
                target.SetActive(false);
        }

        // Remember the bus start pose before anything moves it.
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
        fade.SetAlpha(0f);

        busDoorOpened = false;
        isPlaying = true;
        isLoadingScene = false;
        sequenceCoroutine = StartCoroutine(RunSequence(sceneName));
        return true;
    }

    private IEnumerator RunSequence(string sceneName)
    {
        // 1. Gameplay view fades to black.
        yield return fade.FadeTo(1f, fadeToBlackSeconds);
        if (blackHoldSeconds > 0f)
            yield return new WaitForSecondsRealtime(blackHoldSeconds);

        // 2. Everything below happens under the black frame.
        if (gameplayCamera != null)
            gameplayCamera.enabled = false;
        shot1Camera.enabled = false;
        shot2Camera.enabled = false;
        shot3Camera.enabled = false;
        ResetBus();

        // Shot 1: player leaves the house and walks to the right.
        PlacePlayerForShot(shot1Route);
        shot1Camera.enabled = true;
        if (revealFirstShotSeconds > 0f)
            revealCoroutine = StartCoroutine(fade.FadeTo(0f, revealFirstShotSeconds));
        else
            fade.SetAlpha(0f);
        yield return WalkShot(shot1Duration);
        revealCoroutine = null;
        shot1Camera.enabled = false;

        // Shot 2: player walks up to the bus stop.
        PlacePlayerForShot(shot2Route);
        shot2Camera.enabled = true;
        yield return WalkShot(shot2Duration);
        shot2Camera.enabled = false;

        // Shot 3: player waits inside the stop while the bus pulls up and covers the stop.
        PlacePlayerForShot(shot3Route);
        ResetBus();
        if (busEngine != null)
            busEngine.Play(false);
        shot3Camera.enabled = true;
        yield return ArrivalShot();
        // Keep the last shot camera enabled while the screen fades to black: disabling every
        // camera made the Game view flash the "No cameras rendering" message over the fade.
        // It is unloaded together with this scene once the next one activates.

        // 4. Fade out together with the bus engine and doors sounds; the persistent overlay loads
        //    the next scene and reveals it there.
        sequenceCoroutine = null;
        isLoadingScene = true;
        if (busEngine != null)
            busEngine.FadeOut(fadeOutSeconds);
        if (busDoorSource != null && busDoorSource.isPlaying)
            busSoundFadeCoroutine = StartCoroutine(FadeOutBusDoorSound(fadeOutSeconds));
        string spawnPointId = string.IsNullOrWhiteSpace(targetSpawnPointId) ? null : targetSpawnPointId.Trim();
        fade.FadeToBlackAndLoadScene(sceneName, spawnPointId, fadeOutSeconds, loadHoldSeconds, revealSceneSeconds);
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

    private void PlacePlayerForShot(WalkRoute route)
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
                yaw = route.endYaw >= 0f ? route.endYaw : player.transform.eulerAngles.y;
                walkIndex = 2;
            }
        }
        else
        {
            // Single point: stand still and only turn to the requested facing.
            yaw = route.endYaw >= 0f ? route.endYaw : player.transform.eulerAngles.y;
            walkIndex = points.Length;
        }

        walkYaw = yaw;
        TeleportPlayer(start, yaw);
    }

    private void TeleportPlayer(Vector3 position, float yaw)
    {
        bool wasEnabled = characterController.enabled;
        characterController.enabled = false;
        player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        characterController.enabled = wasEnabled;
        verticalVelocity = -GroundedStickSpeed;
    }

    private void StepWalk(float dt)
    {
        if (dt <= 0f)
            return;

        Vector3 pos = player.transform.position;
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
        player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        walkYaw = yaw;

        if (hasTarget)
        {
            float newDist = FlatDistance(player.transform.position, walkPoints[walkIndex]);
            if (newDist < FlatDistance(pos, walkPoints[walkIndex]) - 0.0005f || newDist <= ArriveRadius)
                walkStuckTimer = 0f;
            else
                walkStuckTimer += dt;

            // Blocked by geometry: treat the waypoint as reached so the walk never stalls forever.
            if (walkStuckTimer >= StuckTimeout)
            {
                walkIndex++;
                walkStuckTimer = 0f;
            }
        }
    }

    private void RememberCameraStates()
    {
        cameraStates.Clear();
        AddCameraState(gameplayCamera);
        AddCameraState(shot1Camera);
        AddCameraState(shot2Camera);
        AddCameraState(shot3Camera);
    }

    private void AddCameraState(Camera cam)
    {
        if (cam == null)
            return;

        for (int i = 0; i < cameraStates.Count; i++)
        {
            if (cameraStates[i].camera == cam)
                return;
        }

        cameraStates.Add(new CameraState { camera = cam, wasEnabled = cam.enabled });
    }

    private void OnDisable()
    {
        // Do not touch anything while the target scene is being loaded: the whole scene is going away.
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

        RestoreAfterAbort();
    }

    private void RestoreAfterAbort()
    {
        isPlaying = false;

        if (fade != null)
        {
            if (Application.isPlaying)
                Destroy(fade.gameObject);
            else
                DestroyImmediate(fade.gameObject);
            fade = null;
        }

        for (int i = 0; i < cameraStates.Count; i++)
        {
            if (cameraStates[i].camera != null)
                cameraStates[i].camera.enabled = cameraStates[i].wasEnabled;
        }
        cameraStates.Clear();

        if (player != null)
        {
            PlayerCharacterVisual visual = player.GetComponent<PlayerCharacterVisual>();
            if (visual != null)
            {
                visual.SetHeadVisible(false);
                if (visualStateCaptured)
                    visual.ShowCharacterModel = visualWasShown;
            }
            visualStateCaptured = false;

            player.SetBodyModelPinnedToRoot(false);
            player.EndBodyControlLock();
        }

        for (int i = 0; i < hiddenObjectsWereActive.Length; i++)
        {
            if (hideDuringCutscene != null && i < hideDuringCutscene.Length && hideDuringCutscene[i] != null)
                hideDuringCutscene[i].SetActive(hiddenObjectsWereActive[i]);
        }
        hiddenObjectsWereActive = Array.Empty<bool>();

        if (busDoorSource != null)
        {
            busDoorSource.Stop();
            busDoorSource.volume = Mathf.Clamp01(busDoorOpenVolume);
        }
        if (busEngine != null)
            busEngine.StopImmediate();
        busDoorOpened = false;

        ResetBus();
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
