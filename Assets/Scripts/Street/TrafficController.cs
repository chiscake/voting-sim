using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime traffic for the Street scene.
/// Four lanes (two per direction) run along the world X axis, centred between the lane markings.
/// Right-hand traffic: southern lanes drive +X (east), northern lanes drive -X (west).
/// Cars accelerate and brake smoothly, keep a safe bumper-to-bumper distance, merge into the
/// neighbouring lane to drive around stationary obstacles (parked bus) and return afterwards.
/// While the player is inside any crossing zone (carriageway between the curbs + both sidewalk
/// waiting areas at the crosswalk ends) cars stop before the crosswalk and wait until the player
/// has finished crossing. Cars also brake behind the player when the player is on the roadway
/// ahead of them outside the marked crossing.
///
/// This is a transform-driven traffic controller: car prefabs should be visual/static props
/// (or use kinematic rigidbodies), not independently driven physics vehicles.
/// </summary>
[DisallowMultipleComponent]
public class TrafficController : MonoBehaviour
{
    private const float SpawnRetryDelay = 0.25f;
    private const float DefaultCarLength = 4f;
    private const float DefaultCarWidth = 2f;
    private const float MinCarLength = 0.5f;
    private const float MinCarWidth = 0.5f;
    private const float BoundsEpsilon = 0.0001f;
    private const float PlayerRadius = 0.4f;
    private const float LateralMargin = 0.3f;
    private const float ObstacleMargin = 2f;
    private const float ObstacleLateralReach = 1.5f;
    private const float LateralClearanceGap = 0.2f;
    private const float TargetLaneObstacleLookahead = 12f;
    // Lane changes follow a smootherstep S-curve over a forward distance instead of a constant
    // lateral slide. The forward distance is speed * duration, with a minimum long enough to keep
    // the body angle shallow when a car pulls away from low speed (about 29 degrees peak for a
    // 3.5 m lane shift at the minimum distance).
    private const float MinLaneChangeDistance = 12f;
    private const float LaneChangeDurationMin = 2.8f;
    private const float LaneChangeDurationMax = 4.2f;
    private const float LaneChangeObstacleClearance = 0.3f;
    private const float LaneChangeClearanceTolerance = 0.03f;
    private const float ObstacleHoldBuffer = 0.15f;
    private const float BusFollowGapBuffer = 0.2f;
    private const float LaneChangeMinStartSpeed = 1f;
    private const float LaneChangeAbortAheadGap = 2f;
    private const float LaneChangeAbortBehindGap = 3f;
    private const float TargetLaneConflictHalfWidth = 2.5f;
    private const float StopPlanningFactor = 0.85f;
    private const float StopSpeedEpsilon = 0.01f;
    private const float ExitEpsilon = 0.05f;
    private const int TurnCurveSamples = 64;
    private const float TurnStartLaneTolerance = 1.25f;
    private const float TurnDestinationLaneTolerance = 1.25f;
    // Vehicles already exiting along End Point.forward beyond this distance from End Point are
    // moving away and never block the start of a new turn.
    private const float TurnExitDecisionClearance = 10f;
    private const float TurnMinimumSafetyMargin = 0.05f;
    private const float TurnYieldMargin = 0.4f;
    private const float TurnApproachBuffer = 1.5f;

    [Header("Lanes")]
    [Tooltip("Spawn point GameObjects — one per lane (4 for this road). Place each spawn point on the lane centre line at the road start/end; its Z position defines the lane centre, its rotation defines the driving direction (sign of forward.x). Right-hand traffic: southern lanes +X, northern lanes -X.")]
    [SerializeField] private GameObject[] spawnPoints = new GameObject[4];

    [Header("Crosswalk")]
    [Tooltip("Crosswalk GameObject. Its Renderer bounds (or Collider bounds if there are no Renderers) define the near edge where cars stop.")]
    [SerializeField] private GameObject crosswalk;

    [Header("Crossing zones (player)")]
    [Tooltip("Trigger BoxColliders covering the whole pedestrian crossing: the carriageway between the curbs (CrossingZone_Road) and the sidewalk waiting areas at both ends (SidewalkZone_North / SidewalkZone_South). While the player is inside any of them, cars stop before the crosswalk and wait.")]
    [SerializeField] private BoxCollider[] crossingZoneColliders = new BoxCollider[3];

    [Header("Road geometry")]
    [Tooltip("Half of the carriageway width: distance from the road centre line (Z = 0) to each curb. Used to detect when the player is standing on the roadway outside the crossing zones.")]
    [Min(1f)]
    [SerializeField] private float roadHalfWidth = 7f;
    [Tooltip("World X coordinate of the road start. Cars driving -X leave the road beyond this coordinate.")]
    [SerializeField] private float roadStartX = -115f;
    [Tooltip("World X coordinate of the road end. Cars driving +X leave the road beyond this coordinate.")]
    [SerializeField] private float roadEndX = 215f;
    [Tooltip("Distance beyond the road end where cars are destroyed.")]
    [Min(0f)]
    [SerializeField] private float exitDistance = 10f;

    [Header("Lane obstacles")]
    [Tooltip("Colliders of stationary objects standing in a traffic lane (e.g. the parked Bus). Cars in that lane merge into the neighbouring lane of the same direction before reaching the obstacle and return to their lane after passing it.")]
    [SerializeField] private Collider[] laneObstacles = new Collider[0];

    [Header("Cars")]
    [Tooltip("Car prefabs to spawn from (randomly chosen). Null entries are ignored.")]
    [SerializeField] private GameObject[] carPrefabs = new GameObject[7];

    [Header("Buses")]
    [Tooltip("Each route spawns buses on the selected Spawn Points array index. Configure one route for each travel direction.")]
    [SerializeField] private BusRouteSettings[] busRoutes =
    {
        new BusRouteSettings { routeName = "Eastbound Bus", spawnPointIndex = 0 },
        new BusRouteSettings { routeName = "Westbound Bus", spawnPointIndex = 1 }
    };

    [Header("Bus engine sound")]
    [Tooltip("Looping engine clip played continuously by every bus.")]
    [SerializeField] private AudioClip busEngineClip;
    [Tooltip("Engine volume while the bus is moving.")]
    [Range(0f, 1f)] [SerializeField] private float busEngineMovingVolume = 0.7f;
    [Tooltip("Engine volume while the bus is standing still (slightly quieter than moving).")]
    [Range(0f, 1f)] [SerializeField] private float busEngineStoppedVolume = 0.5f;
    [Tooltip("Seconds the engine volume takes to blend between stopped and moving.")]
    [Min(0f)] [SerializeField] private float busEngineTransitionSeconds = 0.45f;
    [Tooltip("Speed above which the bus counts as moving, m/s.")]
    [Min(0f)] [SerializeField] private float busEngineMovingThreshold = 0.25f;
    [Tooltip("3D sound distance where the engine is at full volume.")]
    [Min(0f)] [SerializeField] private float busEngineMinDistance = 4f;
    [Tooltip("3D sound distance where the engine fades out completely.")]
    [Min(0f)] [SerializeField] private float busEngineMaxDistance = 55f;

    [Header("Bus door sounds")]
    [Tooltip("Doors opening sound played when a bus arrives at its stop and starts dwelling.")]
    [SerializeField] private AudioClip busDoorOpenClip;
    [Tooltip("Doors closing sound played near the end of the dwell before the bus leaves its stop.")]
    [SerializeField] private AudioClip busDoorCloseClip;
    [Range(0f, 1f)] [SerializeField] private float busDoorVolume = 1f;
    [Tooltip("3D sound distance where the bus doors are at full volume.")]
    [Min(0f)] [SerializeField] private float busDoorMinDistance = 4f;
    [Tooltip("3D sound distance where the bus doors fade out completely.")]
    [Min(0f)] [SerializeField] private float busDoorMaxDistance = 45f;

    [Header("Car engine sounds")]
    [Tooltip("Looping engine sound played by every regular car while driving.")]
    [SerializeField] private AudioClip carEngineMoveClip;
    [Tooltip("Looping engine sounds played by regular cars while standing still. Each car picks one at random.")]
    [SerializeField] private AudioClip[] carEngineIdleClips = new AudioClip[0];
    [Tooltip("Volume of a regular car's move loop while driving.")]
    [Range(0f, 1f)] [SerializeField] private float carEngineMoveVolume = 0.2f;
    [Tooltip("Volume of a regular car's idle loop while standing still.")]
    [Range(0f, 1f)] [SerializeField] private float carEngineIdleVolume = 0.18f;
    [Tooltip("Seconds the move and idle loops take to crossfade when a car stops or pulls away.")]
    [Min(0f)] [SerializeField] private float carEngineFadeSeconds = 0.45f;
    [Tooltip("Speed above which a regular car counts as moving, m/s.")]
    [Min(0f)] [SerializeField] private float carEngineMovingThreshold = 0.25f;
    [Tooltip("3D sound distance where the move loop is at full volume.")]
    [Min(0f)] [SerializeField] private float carEngineMoveMinDistance = 2f;
    [Tooltip("3D sound distance where the move loop fades out completely.")]
    [Min(0f)] [SerializeField] private float carEngineMoveMaxDistance = 18f;
    [Tooltip("3D sound distance where the idle loop is at full volume.")]
    [Min(0f)] [SerializeField] private float carEngineIdleMinDistance = 2f;
    [Tooltip("3D sound distance where the idle loop fades out completely.")]
    [Min(0f)] [SerializeField] private float carEngineIdleMaxDistance = 18f;

    [Header("Turns")]
    [Tooltip("Optional turning paths for regular cars. Start Point must be on a lane and face the incoming traffic direction. End Point faces the direction the car should travel after the turn.")]
    [SerializeField] private TurnRouteSettings[] turnRoutes = new TurnRouteSettings[0];
    [Tooltip("How far a car continues along End Point.forward when its turn ends outside the lanes managed by this controller, before it is removed.")]
    [Min(1f)]
    [SerializeField] private float turnExitDistance = 40f;
    [Tooltip("Relative length of the Bezier handles as a fraction of the straight distance between Start Point and End Point. Larger values make turns wider near the Start and End points.")]
    [Range(0.2f, 0.8f)]
    [SerializeField] private float turnCurveHandleFactor = 0.55f;
    [Tooltip("Extra clearance kept around the swept turning path when checking for vehicles, the player and obstacles before a car commits to a turn, and before straight traffic yields to a turning car.")]
    [Min(0f)]
    [SerializeField] private float turnSafetyMargin = 0.4f;

    [Header("Traffic density (min/max)")]
    [Tooltip("Maximum number of cars per lane (randomized between min and max). Also the number of cars placed on the road when the scene starts.")]
    [Min(1)]
    [SerializeField] private int carsPerLaneMin = 3;
    [Min(1)]
    [SerializeField] private int carsPerLaneMax = 5;

    [Tooltip("Spawn interval in seconds. A new random interval is chosen after each successful spawn.")]
    [Min(0.5f)]
    [SerializeField] private float spawnIntervalMin = 1.8f;
    [Min(0.5f)]
    [SerializeField] private float spawnIntervalMax = 4.5f;

    [Header("Speed")]
    [Tooltip("Each spawned car receives its own random cruising speed in m/s.")]
    [Min(1f)]
    [SerializeField] private float speedMin = 9f;
    [Min(1f)]
    [SerializeField] private float speedMax = 15f;
    [Tooltip("Acceleration in m/s² when a car speeds up after yielding or changing lanes.")]
    [Min(0.1f)]
    [SerializeField] private float acceleration = 4.5f;
    [Tooltip("Braking deceleration in m/s² when a car slows down for a leader, the crosswalk, an obstacle or the player.")]
    [Min(0.1f)]
    [SerializeField] private float braking = 14f;

    [Header("Behavior")]
    [Tooltip("Minimum distance between the front bumper of one car and the rear bumper of the car ahead.")]
    [Min(1f)]
    [SerializeField] private float followDistance = 4.5f;
    [Tooltip("Extra distance between a stopped car's front bumper and the near edge of the crosswalk.")]
    [Min(0f)]
    [SerializeField] private float stopMargin = 2.5f;

    [Header("Lane changes")]
    [Tooltip("Distance before a lane obstacle at which cars start looking for a gap in the neighbouring lane.")]
    [Min(1f)]
    [SerializeField] private float mergeLookahead = 18f;
    [Tooltip("Safety gap kept to cars ahead and behind in the target lane when changing lanes.")]
    [Min(1f)]
    [SerializeField] private float mergeGap = 6f;
    [Tooltip("Average lateral speed (m/s) of a lane change. Lower values stretch the S-curve manoeuvre over a longer forward distance.")]
    [Min(0.5f)]
    [SerializeField] private float lateralSpeed = 1.5f;
    [Tooltip("Distance after passing a lane obstacle at which cars try to return to their original lane.")]
    [Min(0f)]
    [SerializeField] private float returnDelay = 6f;

    private readonly List<Lane> lanes = new List<Lane>();
    private readonly List<Car> cars = new List<Car>();
    private readonly List<BusRouteRuntime> busRouteRuntimes = new List<BusRouteRuntime>();
    private readonly List<TurnRouteRuntime> turnRouteRuntimes = new List<TurnRouteRuntime>();
    private readonly List<Car> sortedCars = new List<Car>();
    private PlayerController player;
    private bool playerInCrossingZone;
    private bool playerOnRoad;
    private Vector3 playerPosition;
    private bool hasCrosswalkBounds;
    private Bounds crosswalkBounds;
    private float nextPlayerSearchTime;

    [System.Serializable]
    private sealed class BusRouteSettings
    {
        [Tooltip("Name shown in the Inspector to identify this bus route.")]
        public string routeName = "Bus Route";
        [Tooltip("Bus prefab used by this route.")]
        public GameObject busPrefab;
        [Tooltip("Index in the Spawn Points array (not the compacted runtime lane list).")]
        [Min(0)]
        public int spawnPointIndex;
        [Tooltip("Place this Transform at the desired centre position of the bus when it is stopped at the bus stop. Only its X coordinate is used; lane height and Z are taken from the selected lane.")]
        public Transform busStopPoint;
        [Tooltip("Fixed time in seconds between successful bus spawns.")]
        [Min(1f)]
        public float spawnInterval = 60f;
        [Tooltip("Bus cruising speed in metres per second.")]
        [Min(1f)]
        public float speed = 9f;
        [Tooltip("How long the bus remains stopped at the bus stop.")]
        [Min(0f)]
        public float stopDuration = 15f;
        [Tooltip("Maximum number of simultaneously active buses on this route. Keep at 1 for a single bus per direction.")]
        [Min(1)]
        public int maxActiveBuses = 1;
        [Tooltip("When the scene starts, a bus of this route is already standing at its bus stop and departs after a short dwell (e.g. the bus the player just arrived on).")]
        public bool startAtStop = false;
        [Tooltip("How long the bus waits at the bus stop before leaving when it starts there (seconds). Never shorter than the closing doors clip.")]
        [Min(0f)]
        public float startAtStopDwell = 2.2f;
        [Tooltip("Closing doors sound played before the bus that started at the stop drives away. Empty — silent departure.")]
        public AudioClip startAtStopDoorCloseClip;
        [Range(0f, 1f)]
        [Tooltip("Volume of the closing doors sound.")]
        public float startAtStopDoorVolume = 1f;
    }

    [System.Serializable]
    private sealed class TurnRouteSettings
    {
        [Tooltip("Name shown in the Inspector to identify this turn.")]
        public string routeName = "Turn";
        [Tooltip("Place this point on the incoming lane. Its forward axis must point in the direction cars approach from.")]
        public Transform startPoint;
        [Tooltip("Place this point where the turn ends. Its forward axis defines the outgoing driving direction.")]
        public Transform endPoint;
        [Range(0f, 100f)]
        [Tooltip("Chance, in percent, that a regular car takes this turn when it reaches the Start Point. 100 means every car turns.")]
        public float turnChancePercent = 50f;
    }

    private sealed class TurnRouteRuntime
    {
        public TurnRouteSettings settings;
        public Vector3 p0;
        public Vector3 p1;
        public Vector3 p2;
        public Vector3 p3;
        public readonly float[] cumulativeLengths = new float[TurnCurveSamples + 1];
        public Vector3[] samplePositions;
        public Vector3[] sampleForwards;
        public float length;
        public int destinationLaneIndex = -1;
    }

    // Oriented rectangle on the XZ plane used to test swept turn paths and predicted vehicle
    // stop positions for overlaps.
    private struct TurnFootprint
    {
        public Vector2 center;
        public Vector2 forward;
        public Vector2 right;
        public float halfLength;
        public float halfWidth;
    }

    private sealed class BusRouteRuntime
    {
        public BusRouteSettings settings;
        public int laneIndex;
        public float nextSpawnTime;
    }

    private sealed class ObstacleSpan
    {
        public float minX;
        public float maxX;
        public float minZ;
        public float maxZ;
        public Car sourceBus;
    }

    private sealed class Lane
    {
        public Transform spawnPoint;
        public int spawnPointArrayIndex;
        public float laneY;
        public float laneZ;
        public float direction; // +1 = +X (east), -1 = -X (west)
        public int maxCars;
        public float spawnX;
        public float exitX;
        public float nextSpawnTime;
        public int neighborLane = -1; // closest lane with the same direction, -1 if none
        public readonly List<ObstacleSpan> obstacles = new List<ObstacleSpan>();
        public readonly List<ObstacleSpan> dynamicBusObstacles = new List<ObstacleSpan>();
    }

    private sealed class Car
    {
        public GameObject instance;
        public int laneIndex;      // lane the car is currently registered in (or finishing a merge into)
        public int homeLaneIndex;  // lane it was spawned in; it returns here after bypassing an obstacle
        public float x;
        public float y;
        public float z;
        public float cruiseSpeed;
        public float speed;
        public float length;
        public float width;
        public bool isBus;
        public int busRouteIndex = -1;
        public float busStopX;
        public float busStopDuration;
        public float busDwellRemaining;
        public bool busIsDwelling;
        public bool busStopServed;
        public bool busDoorClosing;
        public BusEngineSound engine;
        public CarEngineSound carEngine;

        // Runtime-only turn state. Cars follow a sampled Bezier path, then either join a matching
        // managed lane or continue along End Point.forward before leaving this traffic section.
        public readonly HashSet<int> checkedTurnRoutes = new HashSet<int>();
        public bool isTurning;
        public bool isTurnExiting;
        public bool turnStartedThisFrame;
        public bool turnWaitingForLane;
        public int turnRouteIndex = -1;
        public float turnDistance;
        public Vector3 turnExitDirection;
        public float turnExitRemaining;

        // Runtime-only lane-change state. While a manoeuvre is active laneIndex is the reserved
        // destination lane; laneChangeFromLane is the lane the car is steering away from.
        public int laneChangeFromLane = -1;
        public float laneChangeFromZ;
        public float laneChangeToZ;
        public float laneChangeDistance;
        public float laneChangeDuration;
        public float laneChangeProgress;
        public bool laneChangeAborting;
        public float lastStep;

        public bool IsChangingLane => laneChangeFromLane >= 0;
        public bool destroyed;
    }

    private void OnValidate()
    {
        carsPerLaneMin = Mathf.Max(1, carsPerLaneMin);
        carsPerLaneMax = Mathf.Max(carsPerLaneMin, carsPerLaneMax);

        spawnIntervalMin = Mathf.Max(0.5f, spawnIntervalMin);
        spawnIntervalMax = Mathf.Max(spawnIntervalMin, spawnIntervalMax);

        speedMin = Mathf.Max(1f, speedMin);
        speedMax = Mathf.Max(speedMin, speedMax);
        acceleration = Mathf.Max(0.1f, acceleration);
        braking = Mathf.Max(0.1f, braking);

        followDistance = Mathf.Max(1f, followDistance);
        stopMargin = Mathf.Max(0f, stopMargin);
        exitDistance = Mathf.Max(0f, exitDistance);

        roadHalfWidth = Mathf.Max(1f, roadHalfWidth);

        mergeLookahead = Mathf.Max(1f, mergeLookahead);
        mergeGap = Mathf.Max(1f, mergeGap);
        lateralSpeed = Mathf.Max(0.5f, lateralSpeed);
        returnDelay = Mathf.Max(0f, returnDelay);

        if (busRoutes != null)
        {
            for (int i = 0; i < busRoutes.Length; i++)
            {
                BusRouteSettings route = busRoutes[i];
                if (route == null)
                    continue;

                route.spawnPointIndex = Mathf.Max(0, route.spawnPointIndex);
                route.spawnInterval = Mathf.Max(1f, route.spawnInterval);
                route.speed = Mathf.Max(1f, route.speed);
                route.stopDuration = Mathf.Max(0f, route.stopDuration);
                route.maxActiveBuses = Mathf.Max(1, route.maxActiveBuses);
                route.startAtStopDwell = Mathf.Max(0f, route.startAtStopDwell);
                route.startAtStopDoorVolume = Mathf.Clamp01(route.startAtStopDoorVolume);
            }
        }

        turnExitDistance = Mathf.Max(1f, turnExitDistance);
        turnCurveHandleFactor = Mathf.Clamp(turnCurveHandleFactor, 0.2f, 0.8f);
        turnSafetyMargin = Mathf.Max(0f, turnSafetyMargin);
        if (turnRoutes != null)
        {
            for (int i = 0; i < turnRoutes.Length; i++)
            {
                if (turnRoutes[i] != null)
                    turnRoutes[i].turnChancePercent = Mathf.Clamp(turnRoutes[i].turnChancePercent, 0f, 100f);
            }
        }

        busEngineMovingVolume = Mathf.Clamp01(busEngineMovingVolume);
        busEngineStoppedVolume = Mathf.Clamp01(busEngineStoppedVolume);
        busEngineTransitionSeconds = Mathf.Max(0f, busEngineTransitionSeconds);
        busEngineMovingThreshold = Mathf.Max(0f, busEngineMovingThreshold);
        busEngineMinDistance = Mathf.Max(0f, busEngineMinDistance);
        busEngineMaxDistance = Mathf.Max(busEngineMinDistance, busEngineMaxDistance);

        busDoorVolume = Mathf.Clamp01(busDoorVolume);
        busDoorMinDistance = Mathf.Max(0f, busDoorMinDistance);
        busDoorMaxDistance = Mathf.Max(busDoorMinDistance, busDoorMaxDistance);

        carEngineMoveVolume = Mathf.Clamp01(carEngineMoveVolume);
        carEngineIdleVolume = Mathf.Clamp01(carEngineIdleVolume);
        carEngineFadeSeconds = Mathf.Max(0f, carEngineFadeSeconds);
        carEngineMovingThreshold = Mathf.Max(0f, carEngineMovingThreshold);
        carEngineMoveMinDistance = Mathf.Max(0f, carEngineMoveMinDistance);
        carEngineMoveMaxDistance = Mathf.Max(carEngineMoveMinDistance, carEngineMoveMaxDistance);
        carEngineIdleMinDistance = Mathf.Max(0f, carEngineIdleMinDistance);
        carEngineIdleMaxDistance = Mathf.Max(carEngineIdleMinDistance, carEngineIdleMaxDistance);
    }

    private void OnEnable()
    {
        // Do not initialize runtime traffic while inspecting a scene or prefab in Edit Mode.
        if (!Application.isPlaying || IsPrefabAsset())
            return;

        InitializeTraffic();
    }

    private void Start()
    {
        // The player may be created by another scene/bootstrap object after this component's OnEnable.
        TryFindPlayer();
    }

    private void OnDisable()
    {
        if (!Application.isPlaying)
            return;

        ClearSpawnedCars();
        lanes.Clear();
        busRouteRuntimes.Clear();
        turnRouteRuntimes.Clear();
    }

    private void InitializeTraffic()
    {
        ClearSpawnedCars();
        lanes.Clear();
        CacheCrosswalkBounds();
        TryFindPlayer();

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogError("[TrafficController] No spawn points assigned. Add one spawn point for each traffic lane.", this);
            return;
        }

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            GameObject spawnObject = spawnPoints[i];
            if (spawnObject == null)
            {
                Debug.LogWarning($"[TrafficController] Spawn point at index {i} is not assigned. This lane will be skipped.", this);
                continue;
            }

            Transform spawnTransform = spawnObject.transform;
            float direction = spawnTransform.forward.x >= 0f ? 1f : -1f;
            Lane lane = new Lane
            {
                spawnPoint = spawnTransform,
                spawnPointArrayIndex = i,
                laneY = spawnTransform.position.y,
                laneZ = spawnTransform.position.z,
                direction = direction,
                maxCars = Random.Range(carsPerLaneMin, carsPerLaneMax + 1),
                spawnX = spawnTransform.position.x,
                exitX = direction > 0f ? roadEndX + exitDistance : roadStartX - exitDistance,
                nextSpawnTime = Random.Range(0.5f, spawnIntervalMax)
            };

            lanes.Add(lane);
        }

        if (lanes.Count == 0)
        {
            Debug.LogError("[TrafficController] No valid spawn points assigned. Traffic will not run.", this);
            return;
        }

        for (int i = 0; i < lanes.Count; i++)
            lanes[i].neighborLane = FindNeighborLane(i);

        CacheLaneObstacles();
        InitializeBusRoutes();
        InitializeTurnRoutes();

        if (GetValidPrefabCount() == 0)
            Debug.LogError("[TrafficController] No valid car prefabs assigned. Add at least one car prefab.", this);

        if (crosswalk == null)
            Debug.LogWarning("[TrafficController] Crosswalk is not assigned. Traffic will run, but cars will not stop for the player.", this);
        else if (!hasCrosswalkBounds)
            Debug.LogWarning("[TrafficController] Crosswalk has no Renderer or Collider bounds. Its Transform X position will be used as the stop reference.", this);

        PrefillLanes();
    }

    private void Update()
    {
        if (!Application.isPlaying || lanes.Count == 0)
            return;

        if (player == null && Time.time >= nextPlayerSearchTime)
            TryFindPlayer();

        UpdatePlayerState();

        float deltaTime = Time.deltaTime;

        // 1. Spawn buses on their configured lanes. Buses share the traffic list so every
        //    vehicle uses the same spacing, braking and collision-avoidance calculations.
        UpdateBusSpawning(deltaTime);
        UpdateDynamicBusObstacles();
        // 2. Decide lane changes from the current positions (including buses currently dwelling at stops).
        UpdateLaneChanges();
        // 3. Spawn regular cars.
        for (int i = 0; i < lanes.Count; i++)
            UpdateSpawning(i, deltaTime);
        // 4. Move merging cars sideways towards their lane centre.
        UpdateCarLateralMovement(deltaTime);
        // 5. Move all vehicles along the road, front-most first in each driving direction.
        UpdateCarsInDirection(1f, deltaTime);
        UpdateCarsInDirection(-1f, deltaTime);
        UpdateTurningCars(deltaTime);
        // 6. Blend each regular car's engine loops according to its actual speed this frame.
        UpdateCarEngines();

        cars.RemoveAll(car => car == null || car.destroyed || car.instance == null);
        UpdateDynamicBusObstacles();
    }

    private void TryFindPlayer()
    {
        player = FindAnyObjectByType<PlayerController>();
        nextPlayerSearchTime = Time.time + 1f;
    }

    private void UpdatePlayerState()
    {
        playerInCrossingZone = false;
        playerOnRoad = false;

        if (player == null)
            return;

        playerPosition = player.transform.position;
        playerOnRoad = Mathf.Abs(playerPosition.z) <= roadHalfWidth;

        if (crossingZoneColliders == null)
            return;

        for (int i = 0; i < crossingZoneColliders.Length; i++)
        {
            BoxCollider zone = crossingZoneColliders[i];
            if (zone == null || !zone.enabled || !zone.gameObject.activeInHierarchy)
                continue;

            // ClosestPoint works with rotated BoxColliders too; a point inside the collider
            // is returned unchanged. Bounds.Contains would test only the collider's world AABB.
            Vector3 closestPoint = zone.ClosestPoint(playerPosition);
            if ((closestPoint - playerPosition).sqrMagnitude <= BoundsEpsilon)
            {
                playerInCrossingZone = true;
                break;
            }
        }
    }

    private int FindNeighborLane(int laneIndex)
    {
        Lane lane = lanes[laneIndex];
        int best = -1;
        float bestDistance = float.PositiveInfinity;

        for (int i = 0; i < lanes.Count; i++)
        {
            if (i == laneIndex)
                continue;

            Lane other = lanes[i];
            if (other.direction != lane.direction)
                continue;

            float distance = Mathf.Abs(other.laneZ - lane.laneZ);
            if (distance > 0.05f && distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    private void CacheLaneObstacles()
    {
        for (int i = 0; i < lanes.Count; i++)
        {
            lanes[i].obstacles.Clear();
            lanes[i].dynamicBusObstacles.Clear();
        }

        if (laneObstacles == null)
            return;

        for (int o = 0; o < laneObstacles.Length; o++)
        {
            Collider obstacle = laneObstacles[o];
            if (obstacle == null || !obstacle.enabled || !obstacle.gameObject.activeInHierarchy)
                continue;

            Bounds bounds = obstacle.bounds;
            if (bounds.size.x <= 0.01f || bounds.size.z <= 0.01f)
                continue;

            for (int i = 0; i < lanes.Count; i++)
            {
                Lane lane = lanes[i];
                bool overlapsLane = lane.laneZ + ObstacleLateralReach >= bounds.min.z
                    && lane.laneZ - ObstacleLateralReach <= bounds.max.z;
                if (!overlapsLane)
                    continue;

                lanes[i].obstacles.Add(new ObstacleSpan
                {
                    minX = bounds.min.x,
                    maxX = bounds.max.x,
                    minZ = bounds.min.z,
                    maxZ = bounds.max.z
                });
            }
        }
    }

    private void PrefillLanes()
    {
        if (GetValidPrefabCount() == 0)
            return;

        float roadLength = Mathf.Max(1f, roadEndX - roadStartX);
        float usableLength = Mathf.Max(20f, roadLength - 30f);

        for (int i = 0; i < lanes.Count; i++)
        {
            Lane lane = lanes[i];
            if (lane.spawnPoint == null)
                continue;

            int targetCount = lane.maxCars;
            float firstOffset = Random.Range(12f, 20f);
            float spacing = targetCount > 1
                ? Mathf.Max(25f, (usableLength - firstOffset) / (targetCount - 1))
                : 0f;

            for (int c = 0; c < targetCount; c++)
            {
                float offset = firstOffset + spacing * c;
                if (offset > roadLength - 10f)
                    break;

                float x = lane.direction > 0f ? roadStartX + offset : roadEndX - offset;
                SpawnCar(i, x, true);
            }
        }
    }

    private void UpdateLaneChanges()
    {
        // Do not start new lane changes while a car is turning through the junction: the turning
        // car's path takes priority and the S-curve would otherwise sweep into it.
        bool turnInProgress = HasActiveTurningCars();

        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car == null || car.destroyed || car.instance == null)
                continue;

            // Buses never change lanes, and an unfinished manoeuvre must complete or abort first.
            if (car.isBus || car.IsChangingLane || car.isTurning || car.isTurnExiting || turnInProgress)
                continue;

            if (!IsReadyToStartLaneChange(car, lanes[car.laneIndex]))
                continue;

            int newLane = FindLaneChangeTarget(car);
            if (newLane >= 0 && newLane != car.laneIndex)
                BeginLaneChange(car, newLane);
        }
    }

    /// <summary>
    /// A manoeuvre may start while the car is driving, or from a standstill when the car is
    /// waiting for a dwelling bus / static obstacle itself (with enough room to pull out on the
    /// S-curve). Cars held by the crosswalk stop line or queued behind another vehicle keep their
    /// lane until they are actually moving; otherwise they would begin and abort on every frame.
    /// </summary>
    private bool IsReadyToStartLaneChange(Car car, Lane lane)
    {
        if (car.speed >= LaneChangeMinStartSpeed)
            return true;

        float direction = lane.direction;
        float halfLength = car.length * 0.5f;

        if (playerInCrossingZone && crosswalk != null)
        {
            float stopX = GetCrosswalkNearEdge(direction) - direction * (stopMargin + halfLength);
            if ((stopX - car.x) * direction >= -0.1f)
                return false;
        }

        Car ahead = FindNearestCarAhead(car, direction);
        if (ahead != null)
        {
            float centerDistance = (ahead.x - car.x) * direction;
            float required = (car.length + ahead.length) * 0.5f + followDistance + 0.5f;
            if (centerDistance <= required)
                return false;
        }

        return true;
    }

    private int FindLaneChangeTarget(Car car)
    {
        // Buses stay on their Inspector-assigned lane. Only regular cars merge around them.
        if (car.isBus)
            return -1;

        Lane currentLane = lanes[car.laneIndex];
        if (currentLane.neighborLane < 0)
            return -1;

        float halfLength = car.length * 0.5f;
        bool mustLeave = IsLaneObstructedFor(currentLane, car.x, halfLength, mergeLookahead, 0f);

        int targetLane;
        if (mustLeave)
        {
            targetLane = currentLane.neighborLane;
            // Only start the manoeuvre when the S-curve clears the obstacle before the front bumper
            // reaches it. Otherwise the car keeps braking towards the obstacle and pulls out later
            // once the neighbouring lane has a gap.
            if (targetLane >= 0
                && lanes[targetLane].direction == currentLane.direction
                && !CanClearObstacleSafely(car, currentLane, lanes[targetLane]))
            {
                return -1;
            }
        }
        else if (car.laneIndex != car.homeLaneIndex)
        {
            // Returning home: wait until the bypassed obstacle is well behind and no next obstacle is close.
            Lane homeLane = lanes[car.homeLaneIndex];
            if (IsLaneObstructedFor(homeLane, car.x, halfLength, mergeLookahead + returnDelay, returnDelay))
                return -1;

            targetLane = car.homeLaneIndex;
        }
        else
        {
            return -1;
        }

        if (targetLane == car.laneIndex || lanes[targetLane].direction != currentLane.direction)
            return -1;

        // The destination lane must stay clear for the whole manoeuvre distance, not just a fixed
        // lookahead, otherwise a longer S-curve could end inside a stopped bus or static obstacle.
        float manoeuvreDistance = GetLaneChangeDistance(car, Mathf.Abs(lanes[targetLane].laneZ - car.z));
        float remainingRoad = (currentLane.exitX - car.x) * currentLane.direction;
        if (remainingRoad < manoeuvreDistance + 1f)
            return -1; // Too close to the road exit: do not start a manoeuvre that would be cut off.

        float targetLookahead = Mathf.Max(TargetLaneObstacleLookahead, manoeuvreDistance + ObstacleMargin);
        if (IsLaneObstructedFor(lanes[targetLane], car.x, halfLength, targetLookahead, 0f))
            return -1;

        return CanChangeLane(car, targetLane) ? targetLane : -1;
    }

    /// <summary>
    /// Forward distance a lane change covers: forward speed multiplied by the S-curve duration
    /// derived from the average lateral speed, with a short minimum for low-speed pull-outs.
    /// </summary>
    private float GetLaneChangeDuration(float lateralDistance)
    {
        return Mathf.Clamp(
            lateralDistance / Mathf.Max(0.5f, lateralSpeed),
            LaneChangeDurationMin,
            LaneChangeDurationMax);
    }

    private float GetLaneChangeDistance(Car car, float lateralDistance)
    {
        return Mathf.Max(MinLaneChangeDistance, Mathf.Max(0f, car.speed) * GetLaneChangeDuration(lateralDistance));
    }

    private void BeginLaneChange(Car car, int targetLaneIndex)
    {
        Lane targetLane = lanes[targetLaneIndex];
        float lateralDistance = Mathf.Abs(targetLane.laneZ - car.z);
        float distance = GetLaneChangeDistance(car, lateralDistance);

        car.laneChangeFromLane = car.laneIndex;
        car.laneChangeFromZ = car.z;
        car.laneChangeToZ = targetLane.laneZ;
        car.laneChangeDistance = Mathf.Max(0.5f, distance);
        car.laneChangeDuration = GetLaneChangeDuration(lateralDistance);
        car.laneChangeProgress = 0f;
        car.laneChangeAborting = false;
        car.lastStep = 0f;

        // Reserve the destination lane immediately so other traffic treats the manoeuvre as
        // occupying it while the car is still moving across.
        car.laneIndex = targetLaneIndex;
    }

    /// <summary>
    /// Curve parameter (progress at which the car has moved far enough sideways to clear the
    /// obstacle when travelling from <paramref name="fromZ"/> to <paramref name="targetZ"/>).
    /// Returns 0 when the lanes are already clear of the obstacle. <paramref name="feasible"/> is
    /// false when even the target lane centre would not clear it sideways.
    /// </summary>
    private static float GetCurvePositionToClearObstacle(
        Car car, float fromZ, ObstacleSpan span, float targetZ, out bool feasible)
    {
        feasible = true;
        float totalShift = Mathf.Abs(targetZ - fromZ);
        if (totalShift <= 0.01f)
            return 0f;

        float clearanceZ = car.width * 0.5f + LateralClearanceGap;
        float lateralNeeded = targetZ > fromZ
            ? Mathf.Max(0f, span.maxZ + clearanceZ - fromZ)
            : Mathf.Max(0f, fromZ - (span.minZ - clearanceZ));

        if (lateralNeeded <= 0f)
            return 0f;
        if (lateralNeeded > totalShift)
        {
            feasible = false;
            return 1f;
        }

        return InverseSmootherstep(Mathf.Clamp01(lateralNeeded / totalShift));
    }

    /// <summary>
    /// True when the car's S-curve reaches full lateral clearance from every obstacle still ahead
    /// in its lane before the front bumper reaches that obstacle. Progress along the S-curve is
    /// tied to forward distance, so the check is purely geometric: if the car slows or stops, the
    /// lateral clearance is achieved no later than planned, never after driving into the obstacle.
    /// </summary>
    private bool CanClearObstacleSafely(Car car, Lane currentLane, Lane targetLane)
    {
        float direction = currentLane.direction;
        float halfLength = car.length * 0.5f;
        float front = car.x + direction * halfLength;
        float totalShift = Mathf.Abs(targetLane.laneZ - currentLane.laneZ);
        float manoeuvreDistance = GetLaneChangeDistance(car, totalShift);

        for (int pass = 0; pass < 2; pass++)
        {
            List<ObstacleSpan> spans = pass == 0 ? currentLane.obstacles : currentLane.dynamicBusObstacles;
            for (int i = 0; i < spans.Count; i++)
            {
                ObstacleSpan span = spans[i];
                // A moving bus is never a static obstacle for the S-curve check: the car keeps
                // following it at a safe gap while steering out and only passes once laterally clear.
                if (span.sourceBus != null && !span.sourceBus.busIsDwelling)
                    continue;

                float exit = direction > 0f ? span.maxX + ObstacleMargin : span.minX - ObstacleMargin;
                if ((front - exit) * direction >= 0f)
                    continue; // Already fully past this obstacle.

                float nearFace = direction > 0f ? span.minX : span.maxX;
                float distance = (nearFace - front) * direction;
                if (distance <= 0f)
                    return false; // Already alongside the obstacle: hold position instead of swerving into it.

                float curvePosition = GetCurvePositionToClearObstacle(
                    car, currentLane.laneZ, span, targetLane.laneZ, out bool feasible);
                if (!feasible)
                    return false;

                float distanceToClear = manoeuvreDistance * curvePosition;
                if (distanceToClear + LaneChangeObstacleClearance > distance + LaneChangeClearanceTolerance)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Distance from the obstacle's near face at which a car still in the obstacle lane should
    /// hold when it cannot merge yet. At least <see cref="ObstacleMargin"/>; larger when the car
    /// needs room behind the obstacle to pull out on a realistic S-curve once the neighbouring
    /// lane opens up. This prevents cars from creeping up to the obstacle and then having to
    /// swerve out within a couple of metres.
    /// </summary>
    private float GetObstacleStopMargin(Car car, Lane lane, ObstacleSpan span)
    {
        if (car.isBus || car.IsChangingLane || lane.neighborLane < 0)
            return ObstacleMargin;

        Lane targetLane = lanes[lane.neighborLane];
        if (targetLane.direction != lane.direction)
            return ObstacleMargin;

        float curvePosition = GetCurvePositionToClearObstacle(
            car, lane.laneZ, span, targetLane.laneZ, out bool feasible);
        if (!feasible)
            return ObstacleMargin;

        // The small buffer keeps a car that stopped exactly on the hold mark from failing the
        // clearance check by a few float ulps (it cannot move closer to the obstacle to recover).
        float pullOutClearance = MinLaneChangeDistance * curvePosition
            + LaneChangeObstacleClearance + ObstacleHoldBuffer;
        return Mathf.Max(ObstacleMargin, pullOutClearance);
    }

    private bool CanChangeLane(Car car, int targetLaneIndex)
    {
        Lane targetLane = lanes[targetLaneIndex];
        float direction = targetLane.direction;
        float targetZ = targetLane.laneZ;

        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other == car || other.destroyed || other.instance == null || other.isTurnExiting)
                continue;

            if (lanes[other.laneIndex].direction != direction)
                continue;

            bool occupiesTargetLane = other.laneIndex == targetLaneIndex
                || Mathf.Abs(other.z - targetZ) < TargetLaneConflictHalfWidth;
            if (!occupiesTargetLane)
                continue;

            float offset = (other.x - car.x) * direction;
            float required = (car.length + other.length) * 0.5f + mergeGap;

            if (offset >= 0f)
            {
                // Car ahead in the target lane: keep the normal merge gap plus a small margin.
                if (offset < required + 2f)
                    return false;
            }
            else
            {
                // Car behind in the target lane: leave a larger gap so it does not have to brake.
                if (-offset < required + 4f)
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// True when the car at <paramref name="x"/> would meet a stationary obstacle in the given lane:
    /// either the obstacle is within <paramref name="lookahead"/> ahead of the front bumper, or the
    /// obstacle has been passed by less than <paramref name="trailingClearance"/>.
    /// </summary>
    private bool IsLaneObstructedFor(Lane lane, float x, float halfLength, float lookahead, float trailingClearance)
    {
        float direction = lane.direction;
        float front = x + direction * halfLength;

        for (int pass = 0; pass < 2; pass++)
        {
            List<ObstacleSpan> spans = pass == 0 ? lane.obstacles : lane.dynamicBusObstacles;
            for (int i = 0; i < spans.Count; i++)
            {
                ObstacleSpan span = spans[i];
                float entry = direction > 0f ? span.minX - ObstacleMargin : span.maxX + ObstacleMargin;
                float exit = direction > 0f ? span.maxX + ObstacleMargin : span.minX - ObstacleMargin;

                float passed = (front - exit) * direction;
                if (passed >= trailingClearance)
                    continue;

                float distanceToEntry = (entry - front) * direction;
                if (distanceToEntry > lookahead)
                    continue;

                return true;
            }
        }

        return false;
    }

    private void InitializeBusRoutes()
    {
        busRouteRuntimes.Clear();
        if (busRoutes == null || busRoutes.Length == 0)
            return;

        for (int i = 0; i < busRoutes.Length; i++)
        {
            BusRouteSettings settings = busRoutes[i];
            if (settings == null || settings.busPrefab == null)
                continue;

            int laneIndex = FindLaneIndexBySpawnPointIndex(settings.spawnPointIndex);
            if (laneIndex < 0)
            {
                Debug.LogError($"[TrafficController] Bus route '{settings.routeName}' references Spawn Points index {settings.spawnPointIndex}, but no lane was created for that index.", this);
                continue;
            }

            if (settings.busStopPoint == null)
            {
                Debug.LogError($"[TrafficController] Bus route '{settings.routeName}' has no Bus Stop Point assigned.", this);
                continue;
            }

            Lane lane = lanes[laneIndex];
            float distanceToStop = (settings.busStopPoint.position.x - lane.spawnX) * lane.direction;
            float distanceToExit = (lane.exitX - settings.busStopPoint.position.x) * lane.direction;
            if (distanceToStop <= 1f || distanceToExit <= 1f)
            {
                Debug.LogError($"[TrafficController] Bus stop for route '{settings.routeName}' must be ahead of its spawn point and before the road exit.", settings.busStopPoint);
                continue;
            }

            busRouteRuntimes.Add(new BusRouteRuntime
            {
                settings = settings,
                laneIndex = laneIndex,
                nextSpawnTime = settings.spawnInterval
            });
        }

        for (int i = 0; i < busRouteRuntimes.Count; i++)
        {
            for (int j = i + 1; j < busRouteRuntimes.Count; j++)
            {
                Lane a = lanes[busRouteRuntimes[i].laneIndex];
                Lane b = lanes[busRouteRuntimes[j].laneIndex];
                if (a.direction == b.direction)
                {
                    Debug.LogWarning($"[TrafficController] Bus routes '{busRouteRuntimes[i].settings.routeName}' and '{busRouteRuntimes[j].settings.routeName}' use the same travel direction. Check their Spawn Points indices.", this);
                }
            }
        }

        // Routes configured to start with a bus at the stop (e.g. the bus that just brought the
        // player to this stop in the previous scene). Spawn before PrefillLanes so regular cars
        // leave the spot free, play the closing-doors sound and leave after the dwell expires.
        for (int i = 0; i < busRouteRuntimes.Count; i++)
        {
            if (busRouteRuntimes[i].settings.startAtStop)
                SpawnBusAtStop(i);
        }
    }

    private bool SpawnBusAtStop(int routeIndex)
    {
        BusRouteRuntime route = busRouteRuntimes[routeIndex];
        BusRouteSettings settings = route.settings;
        Lane lane = lanes[route.laneIndex];
        if (settings.busPrefab == null || lane.spawnPoint == null)
            return false;

        float stopX = settings.busStopPoint.position.x;
        Vector3 position = new Vector3(stopX, lane.laneY, lane.laneZ);
        GameObject instance = Instantiate(settings.busPrefab, position, lane.spawnPoint.rotation);
        if (instance == null)
            return false;

        GetCarDimensions(instance, out float carLength, out float carWidth);

        Rigidbody[] bodies = instance.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            bodies[i].isKinematic = true;
            bodies[i].useGravity = false;
        }

        AudioClip startCloseClip = settings.startAtStopDoorCloseClip != null
            ? settings.startAtStopDoorCloseClip
            : busDoorCloseClip;
        float startCloseVolume = settings.startAtStopDoorCloseClip != null
            ? settings.startAtStopDoorVolume
            : busDoorVolume;

        float dwell = Mathf.Max(0f, settings.startAtStopDwell);
        if (startCloseClip != null)
            dwell = Mathf.Max(dwell, startCloseClip.length);

        Car vehicle = new Car
        {
            instance = instance,
            laneIndex = route.laneIndex,
            homeLaneIndex = route.laneIndex,
            x = stopX,
            y = lane.laneY,
            z = lane.laneZ,
            cruiseSpeed = Mathf.Max(1f, settings.speed),
            speed = 0f,
            length = carLength,
            width = carWidth,
            isBus = true,
            busRouteIndex = routeIndex,
            busStopX = stopX,
            busStopDuration = dwell,
            busDwellRemaining = dwell,
            busIsDwelling = dwell > 0f,
            busStopServed = dwell <= 0f,
            busDoorClosing = startCloseClip != null,
            destroyed = false
        };

        cars.Add(vehicle);
        instance.transform.position = position;
        instance.transform.rotation = lane.spawnPoint.rotation;
        if (startCloseClip != null)
            PlayBusDoorSound(instance, startCloseClip, startCloseVolume, busDoorMinDistance, busDoorMaxDistance);
        vehicle.engine = AttachBusEngine(instance);
        return true;
    }

    private BusEngineSound AttachBusEngine(GameObject busInstance)
    {
        if (busInstance == null || busEngineClip == null)
            return null;

        // Engine lives on its own child source so it loops independently of the bus door sounds.
        var audioObject = new GameObject("EngineAudio");
        audioObject.transform.SetParent(busInstance.transform, false);
        AudioSource source = audioObject.AddComponent<AudioSource>();
        BusEngineSound engine = busInstance.AddComponent<BusEngineSound>();
        engine.Configure(
            source,
            busEngineClip,
            busEngineMovingVolume,
            busEngineStoppedVolume,
            busEngineTransitionSeconds,
            1f,
            busEngineMinDistance,
            busEngineMaxDistance);
        engine.Play(false);
        return engine;
    }

    private static void PlayBusDoorSound(GameObject busInstance, AudioClip clip, float volume, float minDistance, float maxDistance)
    {
        if (busInstance == null || clip == null)
            return;

        AudioSource source = busInstance.GetComponent<AudioSource>();
        if (source == null)
            source = busInstance.AddComponent<AudioSource>();

        source.playOnAwake = false;
        source.loop = false;
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = Mathf.Max(0f, minDistance);
        source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
        source.dopplerLevel = 0f;
        source.Play();
    }

    private int FindLaneIndexBySpawnPointIndex(int spawnPointIndex)
    {
        for (int i = 0; i < lanes.Count; i++)
        {
            if (lanes[i].spawnPointArrayIndex == spawnPointIndex)
                return i;
        }
        return -1;
    }

    private void UpdateBusSpawning(float deltaTime)
    {
        for (int routeIndex = 0; routeIndex < busRouteRuntimes.Count; routeIndex++)
        {
            BusRouteRuntime route = busRouteRuntimes[routeIndex];
            route.nextSpawnTime -= deltaTime;
            if (route.nextSpawnTime > 0f)
                continue;

            if (CountActiveBuses(routeIndex) >= route.settings.maxActiveBuses)
            {
                route.nextSpawnTime = SpawnRetryDelay;
                continue;
            }

            if (SpawnBus(routeIndex))
                route.nextSpawnTime = route.settings.spawnInterval;
            else
                route.nextSpawnTime = SpawnRetryDelay;
        }
    }

    private int CountActiveBuses(int routeIndex)
    {
        int count = 0;
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car != null && !car.destroyed && car.instance != null && car.isBus && car.busRouteIndex == routeIndex)
                count++;
        }
        return count;
    }

    private void UpdateDynamicBusObstacles()
    {
        for (int i = 0; i < lanes.Count; i++)
            lanes[i].dynamicBusObstacles.Clear();

        for (int i = 0; i < cars.Count; i++)
        {
            Car bus = cars[i];
            if (bus == null || bus.destroyed || bus.instance == null || !bus.isBus)
                continue;
            if (bus.laneIndex < 0 || bus.laneIndex >= lanes.Count)
                continue;

            // Every bus is registered as a dynamic obstacle: cars close behind a bus (driving or
            // stopped) immediately try to move to the neighbouring lane of the same direction.
            // Only a dwelling bus acts as a hard obstacle; a moving bus is followed longitudinally
            // while the car steers out.
            lanes[bus.laneIndex].dynamicBusObstacles.Add(new ObstacleSpan
            {
                minX = bus.x - bus.length * 0.5f,
                maxX = bus.x + bus.length * 0.5f,
                minZ = bus.z - bus.width * 0.5f,
                maxZ = bus.z + bus.width * 0.5f,
                sourceBus = bus
            });
        }
    }

    private void UpdateSpawning(int laneIndex, float deltaTime)
    {
        Lane lane = lanes[laneIndex];
        lane.nextSpawnTime -= deltaTime;

        if (lane.nextSpawnTime > 0f || CountCarsInLane(laneIndex) >= lane.maxCars)
            return;

        if (TrySpawnCar(laneIndex))
        {
            lane.nextSpawnTime = Random.Range(spawnIntervalMin, spawnIntervalMax);
        }
        else
        {
            // Do not spawn a new car on top of a car that is still near the lane entrance.
            lane.nextSpawnTime = SpawnRetryDelay;
        }
    }

    private int CountCarsInLane(int laneIndex)
    {
        int count = 0;
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car == null || car.destroyed || car.instance == null || car.isBus || car.isTurnExiting)
                continue;
            if (car.laneIndex == laneIndex)
                count++;
        }
        return count;
    }

    private bool TrySpawnCar(int laneIndex)
    {
        Lane lane = lanes[laneIndex];
        if (lane.spawnPoint == null)
            return false;

        return SpawnCar(laneIndex, lane.spawnX, false);
    }

    private bool SpawnCar(int laneIndex, float spawnX, bool prefill)
    {
        GameObject prefab = GetRandomCarPrefab();
        return SpawnVehicle(laneIndex, spawnX, prefab, prefill, false, -1, 0f, 0f, 0f, false);
    }

    private bool SpawnBus(int routeIndex)
    {
        BusRouteRuntime route = busRouteRuntimes[routeIndex];
        Lane lane = lanes[route.laneIndex];
        BusRouteSettings settings = route.settings;

        return SpawnVehicle(
            route.laneIndex,
            lane.spawnX,
            settings.busPrefab,
            false,
            true,
            routeIndex,
            settings.busStopPoint.position.x,
            settings.stopDuration,
            settings.speed,
            true);
    }

    private bool SpawnVehicle(
        int laneIndex,
        float spawnX,
        GameObject prefab,
        bool prefill,
        bool isBus,
        int busRouteIndex,
        float busStopX,
        float busStopDuration,
        float configuredSpeed,
        bool checkSpawnBehind)
    {
        if (laneIndex < 0 || laneIndex >= lanes.Count)
            return false;

        Lane lane = lanes[laneIndex];
        if (prefab == null || lane.spawnPoint == null)
            return false;

        Vector3 spawnPosition = new Vector3(spawnX, lane.laneY, lane.laneZ);
        GameObject instance = Instantiate(prefab, spawnPosition, lane.spawnPoint.rotation);
        if (instance == null)
            return false;

        GetCarDimensions(instance, out float carLength, out float carWidth);

        bool positionValid = IsCarBodyClearOfObstacles(lane, spawnX, carLength * 0.5f)
            && IsSpawnPositionClear(laneIndex, lane, spawnX, carLength, prefill || checkSpawnBehind);

        if (positionValid && prefill)
            positionValid = !IsBodyInCrosswalkClearance(spawnX, carLength * 0.5f);

        if (!positionValid)
        {
            Destroy(instance);
            return false;
        }

        // This controller moves vehicles directly with Transform. A dynamic Rigidbody would fight
        // that movement, so make every Rigidbody in the spawned hierarchy kinematic.
        Rigidbody[] bodies = instance.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            bodies[i].isKinematic = true;
            bodies[i].useGravity = false;
        }

        float cruiseSpeed = isBus ? Mathf.Max(1f, configuredSpeed) : Random.Range(speedMin, speedMax);
        Car vehicle = new Car
        {
            instance = instance,
            laneIndex = laneIndex,
            homeLaneIndex = laneIndex,
            x = spawnX,
            y = lane.laneY,
            z = lane.laneZ,
            cruiseSpeed = cruiseSpeed,
            speed = prefill ? cruiseSpeed : 0f,
            length = carLength,
            width = carWidth,
            isBus = isBus,
            busRouteIndex = busRouteIndex,
            busStopX = busStopX,
            busStopDuration = busStopDuration,
            busDwellRemaining = 0f,
            busIsDwelling = false,
            busStopServed = false,
            engine = isBus ? AttachBusEngine(instance) : null,
            carEngine = isBus ? null : AttachCarEngine(instance, prefill && cruiseSpeed > carEngineMovingThreshold),
            destroyed = false
        };

        cars.Add(vehicle);
        return true;
    }

    private CarEngineSound AttachCarEngine(GameObject carInstance, bool startMoving)
    {
        if (carInstance == null || carEngineMoveClip == null)
            return null;

        AudioClip idleClip = PickRandomIdleClip();
        if (idleClip == null)
            return null;

        // Two looping sources on dedicated children so they never clash with other audio on the car.
        var audioRoot = new GameObject("CarEngineAudio");
        audioRoot.transform.SetParent(carInstance.transform, false);
        AudioSource moveSource = CreateCarEngineSource(audioRoot.transform, "Move");
        AudioSource idleSource = CreateCarEngineSource(audioRoot.transform, "Idle");
        CarEngineSound engine = audioRoot.AddComponent<CarEngineSound>();
        engine.Configure(
            moveSource,
            idleSource,
            carEngineMoveClip,
            idleClip,
            carEngineMoveVolume,
            carEngineIdleVolume,
            carEngineFadeSeconds,
            carEngineMoveMinDistance,
            carEngineMoveMaxDistance,
            carEngineIdleMinDistance,
            carEngineIdleMaxDistance);
        engine.Play(startMoving);
        return engine;
    }

    private AudioClip PickRandomIdleClip()
    {
        if (carEngineIdleClips == null || carEngineIdleClips.Length == 0)
            return null;

        int count = carEngineIdleClips.Length;
        int startIndex = Random.Range(0, count);
        for (int i = 0; i < count; i++)
        {
            AudioClip clip = carEngineIdleClips[(startIndex + i) % count];
            if (clip != null)
                return clip;
        }
        return null;
    }

    private static AudioSource CreateCarEngineSource(Transform parent, string sourceName)
    {
        var sourceObject = new GameObject(sourceName);
        sourceObject.transform.SetParent(parent, false);
        return sourceObject.AddComponent<AudioSource>();
    }

    private void UpdateCarEngines()
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car == null || car.carEngine == null || car.destroyed || car.instance == null)
                continue;

            car.carEngine.SetMoving(car.speed > carEngineMovingThreshold);
        }
    }

    private static bool IsCarBodyClearOfObstacles(Lane lane, float x, float halfLength)
    {
        for (int i = 0; i < lane.obstacles.Count; i++)
        {
            ObstacleSpan span = lane.obstacles[i];
            if (x + halfLength + ObstacleMargin >= span.minX && x - halfLength - ObstacleMargin <= span.maxX)
                return false;
        }
        return true;
    }

    private bool IsBodyInCrosswalkClearance(float x, float halfLength)
    {
        if (crosswalk == null)
            return false;

        float minX = GetCrosswalkNearEdge(-1f) - stopMargin - 1f;
        float maxX = GetCrosswalkNearEdge(1f) + stopMargin + 1f;
        return x + halfLength >= minX && x - halfLength <= maxX;
    }

    private bool IsSpawnPositionClear(int laneIndex, Lane lane, float spawnX, float newCarLength, bool checkBehind)
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other.destroyed || other.instance == null || other.isTurnExiting)
                continue;

            if (lanes[other.laneIndex].direction != lane.direction)
                continue;

            bool sameLane = other.laneIndex == laneIndex
                || Mathf.Abs(other.z - lane.laneZ) < TargetLaneConflictHalfWidth;
            if (!sameLane)
                continue;

            float offset = (other.x - spawnX) * lane.direction;
            if (!checkBehind && offset < 0f)
                continue;

            float required = (newCarLength + other.length) * 0.5f + followDistance + 1f;
            if (Mathf.Abs(offset) < required)
                return false;
        }

        return true;
    }

    private static float Smootherstep(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }

    private static float SmootherstepDerivative(float t)
    {
        t = Mathf.Clamp01(t);
        float oneMinus = 1f - t;
        return 30f * t * t * oneMinus * oneMinus;
    }

    private static float InverseSmootherstep(float value)
    {
        value = Mathf.Clamp01(value);
        float low = 0f;
        float high = 1f;
        for (int i = 0; i < 24; i++)
        {
            float mid = (low + high) * 0.5f;
            if (Smootherstep(mid) < value)
                low = mid;
            else
                high = mid;
        }
        return (low + high) * 0.5f;
    }

    /// <summary>
    /// Smooth S-curve lateral movement for cars with an active manoeuvre. Z follows a smootherstep
    /// over the distance travelled along the road, so the world X/Z path is an S-curve regardless
    /// of acceleration or braking. The body yaw follows the path tangent and straightens on the
    /// destination lane. If the destination gap becomes occupied mid-manoeuvre the car aborts and
    /// steers back to the lane it came from (or holds its lateral position until a gap opens).
    /// </summary>
    private void UpdateCarLateralMovement(float deltaTime)
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car == null || car.destroyed || car.instance == null || !car.IsChangingLane)
                continue;

            if (!car.laneChangeAborting)
            {
                if (!IsLaneChangeGapSafe(car, car.laneIndex))
                {
                    if (IsLaneChangeGapSafe(car, car.laneChangeFromLane))
                    {
                        // Destination gap closed: abort and steer back to the original lane.
                        car.laneChangeAborting = true;
                        car.laneIndex = car.laneChangeFromLane;
                    }
                    else
                    {
                        // Both lanes are occupied: stop making lateral progress until one opens.
                        ApplyLaneChangePose(car);
                        continue;
                    }
                }
            }
            else if (!IsLaneChangeGapSafe(car, car.laneChangeFromLane))
            {
                ApplyLaneChangePose(car);
                continue;
            }

            float stepFraction = car.lastStep / Mathf.Max(0.01f, car.laneChangeDistance);
            // Merging follows the distance travelled, but never takes longer than the configured
            // manoeuvre duration: if the car slows or stops (e.g. queued behind a stalled car in
            // its old lane), it still steers fully into the neighbouring lane instead of freezing
            // diagonally between lanes and blocking everyone behind it. Lateral clearance is
            // therefore reached no later than the distance-based plan, so the S-curve stays safe.
            float timeFraction = deltaTime / Mathf.Max(0.5f, car.laneChangeDuration);
            float progressStep = Mathf.Max(stepFraction, timeFraction);
            float progressDirection = car.laneChangeAborting ? -1f : 1f;
            car.laneChangeProgress = Mathf.Clamp01(car.laneChangeProgress + progressDirection * progressStep);

            ApplyLaneChangePose(car);

            bool finished = car.laneChangeAborting
                ? car.laneChangeProgress <= 0f
                : car.laneChangeProgress >= 1f;
            if (finished)
                FinishLaneChange(car);
        }
    }

    private void ApplyLaneChangePose(Car car)
    {
        float progress = Mathf.Clamp01(car.laneChangeProgress);
        car.z = Mathf.Lerp(car.laneChangeFromZ, car.laneChangeToZ, Smootherstep(progress));

        Lane currentLane = lanes[car.laneIndex];
        float direction = currentLane.direction;
        float verticalDelta = car.laneChangeToZ - car.laneChangeFromZ;
        float progressDirection = car.laneChangeAborting ? -1f : 1f;
        float slope = progressDirection * verticalDelta * SmootherstepDerivative(progress)
            / Mathf.Max(0.01f, car.laneChangeDistance);

        // The prefabs face +Z locally and are spawned with the lane rotation (yaw 90 for +X,
        // yaw 270 for -X), so the tangent direction maps directly to a world yaw angle.
        float yaw = Mathf.Atan2(direction, slope) * Mathf.Rad2Deg;
        car.instance.transform.position = new Vector3(car.x, car.y, car.z);
        car.instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void FinishLaneChange(Car car)
    {
        Lane lane = lanes[car.laneIndex];
        car.z = lane.laneZ;
        car.laneChangeFromLane = -1;
        car.laneChangeAborting = false;
        car.laneChangeProgress = 0f;
        car.laneChangeFromZ = lane.laneZ;
        car.laneChangeToZ = lane.laneZ;
        car.lastStep = 0f;

        if (car.instance != null)
        {
            car.instance.transform.position = new Vector3(car.x, car.y, car.z);
            car.instance.transform.rotation = lane.spawnPoint != null
                ? lane.spawnPoint.rotation
                : Quaternion.Euler(0f, lane.direction * 90f, 0f);
        }
    }

    /// <summary>
    /// True while no other vehicle occupies the safety zone directly ahead or behind the car in
    /// the given lane. Used to validate the destination gap for the whole manoeuvre and to decide
    /// whether the original lane is still free for an abort.
    /// </summary>
    private bool IsLaneChangeGapSafe(Car car, int laneIndex)
    {
        if (laneIndex < 0 || laneIndex >= lanes.Count)
            return false;

        Lane lane = lanes[laneIndex];
        float targetZ = lane.laneZ;

        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other == car || other.destroyed || other.instance == null || other.isTurnExiting)
                continue;

            if (lanes[other.laneIndex].direction != lane.direction)
                continue;

            bool occupiesLane = other.laneIndex == laneIndex
                || Mathf.Abs(other.z - targetZ) < TargetLaneConflictHalfWidth;
            if (!occupiesLane)
                continue;

            float offset = (other.x - car.x) * lane.direction;
            float halfSum = (car.length + other.length) * 0.5f;
            if (offset >= 0f)
            {
                if (offset < halfSum + LaneChangeAbortAheadGap)
                    return false;
            }
            else
            {
                if (-offset < halfSum + LaneChangeAbortBehindGap)
                    return false;
            }
        }

        return true;
    }

    private void InitializeTurnRoutes()
    {
        turnRouteRuntimes.Clear();
        if (turnRoutes == null)
            return;

        for (int i = 0; i < turnRoutes.Length; i++)
        {
            TurnRouteSettings settings = turnRoutes[i];
            if (settings == null || settings.startPoint == null || settings.endPoint == null)
            {
                if (settings != null)
                    Debug.LogWarning($"[TrafficController] Turn route '{settings.routeName}' needs both Start Point and End Point assigned.", this);
                continue;
            }

            Vector3 start = settings.startPoint.position;
            Vector3 end = settings.endPoint.position;
            float chordLength = Vector3.Distance(start, end);
            if (chordLength <= 0.5f)
            {
                Debug.LogWarning($"[TrafficController] Turn route '{settings.routeName}' has Start Point and End Point too close together.", this);
                continue;
            }

            Vector3 startForward = GetHorizontalForward(settings.startPoint.forward);
            Vector3 endForward = GetHorizontalForward(settings.endPoint.forward);
            float handleFactor = Mathf.Clamp(turnCurveHandleFactor, 0.2f, 0.8f);
            float handleLength = Mathf.Max(1f, chordLength * handleFactor);

            TurnRouteRuntime runtime = new TurnRouteRuntime
            {
                settings = settings,
                p0 = start,
                p1 = start + startForward * handleLength,
                p2 = end - endForward * handleLength,
                p3 = end,
                samplePositions = new Vector3[TurnCurveSamples + 1],
                sampleForwards = new Vector3[TurnCurveSamples + 1]
            };

            runtime.cumulativeLengths[0] = 0f;
            Vector3 previous = runtime.p0;
            for (int sample = 0; sample <= TurnCurveSamples; sample++)
            {
                float t = sample / (float)TurnCurveSamples;
                Vector3 point = EvaluateTurnBezier(runtime, t);
                runtime.samplePositions[sample] = point;
                runtime.sampleForwards[sample] = EvaluateTurnBezierTangent(runtime, t);
                if (sample > 0)
                {
                    // The polyline length over the sampled curve approximates the true arc length
                    // closely and is used to keep the car speed uniform along the path.
                    runtime.cumulativeLengths[sample] = runtime.cumulativeLengths[sample - 1]
                        + Vector3.Distance(previous, point);
                }
                previous = point;
            }

            runtime.length = runtime.cumulativeLengths[TurnCurveSamples];
            if (runtime.length <= 0.5f)
            {
                Debug.LogWarning($"[TrafficController] Turn route '{settings.routeName}' produced an invalid curve and was ignored.", this);
                continue;
            }

            runtime.destinationLaneIndex = FindTurnDestinationLane(runtime);
            turnRouteRuntimes.Add(runtime);
        }
    }

    private int FindNextTurnRoute(Car car, Lane lane, float direction, out float distanceToStart)
    {
        distanceToStart = float.PositiveInfinity;
        if (car.isBus || car.IsChangingLane || turnRouteRuntimes.Count == 0)
            return -1;

        int bestRoute = -1;
        Vector3 laneForward = direction > 0f ? Vector3.right : Vector3.left;

        for (int i = 0; i < turnRouteRuntimes.Count; i++)
        {
            if (car.checkedTurnRoutes.Contains(i))
                continue;

            TurnRouteRuntime route = turnRouteRuntimes[i];
            Transform start = route.settings.startPoint;
            if (start == null)
                continue;

            if (Vector3.Dot(GetHorizontalForward(start.forward), laneForward) < 0.8f)
                continue;
            if (Mathf.Abs(start.position.z - lane.laneZ) > TurnStartLaneTolerance
                || Mathf.Abs(start.position.y - lane.laneY) > 2f)
                continue;

            float distance = (start.position.x - car.x) * direction;
            if (distance < -ExitEpsilon)
            {
                // A vehicle spawned beyond this point must not turn back to reach it.
                car.checkedTurnRoutes.Add(i);
                continue;
            }

            if (distance < distanceToStart)
            {
                distanceToStart = Mathf.Max(0f, distance);
                bestRoute = i;
            }
        }

        return bestRoute;
    }

    private static bool ShouldTakeTurn(float chancePercent)
    {
        if (chancePercent >= 100f)
            return true;
        if (chancePercent <= 0f)
            return false;
        return Random.Range(0f, 100f) < chancePercent;
    }

    private void BeginTurn(Car car, int routeIndex, float overshoot)
    {
        TurnRouteRuntime route = turnRouteRuntimes[routeIndex];
        car.isTurning = true;
        car.isTurnExiting = false;
        car.turnWaitingForLane = false;
        car.turnRouteIndex = routeIndex;
        car.turnDistance = Mathf.Clamp(overshoot, 0f, route.length);
        car.turnStartedThisFrame = true;
        car.lastStep = 0f;
        ApplyTurnPose(car, route, car.turnDistance);
    }

    private void UpdateTurningCars(float deltaTime)
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car == null || car.destroyed || car.instance == null)
                continue;

            if (car.isTurning)
            {
                if (car.turnRouteIndex < 0 || car.turnRouteIndex >= turnRouteRuntimes.Count)
                {
                    car.isTurning = false;
                    car.turnWaitingForLane = false;
                    car.turnRouteIndex = -1;
                    continue;
                }

                TurnRouteRuntime route = turnRouteRuntimes[car.turnRouteIndex];

                if (car.turnWaitingForLane)
                {
                    if (IsLaneChangeGapSafe(car, car.laneIndex))
                    {
                        CompleteTurnLaneJoin(car, car.laneIndex);
                    }
                    else
                    {
                        car.speed = 0f;
                        ApplyTurnPose(car, route, route.length);
                    }
                    continue;
                }

                if (car.turnStartedThisFrame)
                {
                    car.turnStartedThisFrame = false;
                    continue;
                }

                car.speed = Mathf.MoveTowards(car.speed, car.cruiseSpeed, acceleration * deltaTime);
                float remaining = Mathf.Max(0f, route.length - car.turnDistance);
                float step = Mathf.Min(car.speed * deltaTime, remaining);

                if (remaining - step <= ExitEpsilon)
                {
                    if (route.destinationLaneIndex < 0 && route.settings.endPoint != null)
                    {
                        // The turn ends outside the managed lanes and the car will continue along
                        // End Point.forward. Wait on the curve while the exit lane ahead is occupied.
                        Vector3 endPosition = route.settings.endPoint.position;
                        Vector3 endForward = GetHorizontalForward(route.settings.endPoint.forward);
                        float exitGap = GetTurnExitGap(car, endPosition, endForward);
                        if (exitGap < followDistance)
                        {
                            car.speed = 0f;
                            ApplyTurnPose(car, route, car.turnDistance);
                            continue;
                        }
                    }

                    car.turnDistance = route.length;
                    ApplyTurnPose(car, route, route.length);
                    FinishTurn(car, route);
                    continue;
                }

                car.turnDistance += step;
                ApplyTurnPose(car, route, car.turnDistance);
            }
            else if (car.isTurnExiting)
            {
                Vector3 exitDirection = GetHorizontalForward(car.turnExitDirection);
                car.turnExitDirection = exitDirection;

                float availableDistance = Mathf.Max(0f, car.turnExitRemaining);
                float exitGap = GetTurnExitGap(car, new Vector3(car.x, car.y, car.z), exitDirection);
                if (!float.IsPositiveInfinity(exitGap))
                    availableDistance = Mathf.Min(availableDistance, Mathf.Max(0f, exitGap - followDistance));

                float allowedSpeed = availableDistance > StopSpeedEpsilon
                    ? Mathf.Min(car.cruiseSpeed, Mathf.Sqrt(2f * braking * StopPlanningFactor * availableDistance))
                    : 0f;
                if (car.speed > allowedSpeed)
                    car.speed = Mathf.MoveTowards(car.speed, allowedSpeed, braking * deltaTime);
                else
                    car.speed = Mathf.MoveTowards(car.speed, allowedSpeed, acceleration * deltaTime);

                float step = Mathf.Min(car.speed * deltaTime, availableDistance);
                if (step > 0f)
                {
                    Vector3 position = car.instance.transform.position + exitDirection * step;
                    car.instance.transform.position = position;
                    car.x = position.x;
                    car.y = position.y;
                    car.z = position.z;
                    car.turnExitRemaining -= step;
                    car.instance.transform.rotation = Quaternion.LookRotation(exitDirection, Vector3.up);

                    if (car.turnExitRemaining <= ExitEpsilon)
                        DestroyCar(car);
                }
                else
                {
                    car.speed = 0f;
                }
            }
        }
    }

    private void FinishTurn(Car car, TurnRouteRuntime route)
    {
        ApplyTurnPose(car, route, route.length);

        int targetLaneIndex = route.destinationLaneIndex;
        if (targetLaneIndex >= 0)
        {
            car.laneIndex = targetLaneIndex;
            car.homeLaneIndex = targetLaneIndex;
            car.turnWaitingForLane = true;

            if (IsLaneChangeGapSafe(car, targetLaneIndex))
                CompleteTurnLaneJoin(car, targetLaneIndex);
            else
                car.speed = 0f;

            return;
        }

        // The destination is outside the straight lanes managed by this controller.
        // Keep driving along End Point.forward, then remove the vehicle from this traffic section.
        car.isTurning = false;
        car.turnRouteIndex = -1;
        car.isTurnExiting = true;
        car.turnExitDirection = GetHorizontalForward(route.settings.endPoint.forward);
        car.turnExitRemaining = turnExitDistance;
        car.turnWaitingForLane = false;
        if (car.turnExitDirection.sqrMagnitude > 0.0001f)
            car.instance.transform.rotation = Quaternion.LookRotation(car.turnExitDirection, Vector3.up);
    }

    /// <summary>
    /// Free bumper-to-bumper gap ahead of <paramref name="origin"/> along the exit direction, or
    /// positive infinity when no vehicle is in that corridor. A negative value means a vehicle
    /// already overlaps the requested position.
    /// </summary>
    private float GetTurnExitGap(Car car, Vector3 origin, Vector3 exitDirection)
    {
        Vector3 direction = GetHorizontalForward(exitDirection);
        Vector3 right = new Vector3(direction.z, 0f, -direction.x);
        float gap = float.PositiveInfinity;

        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other == car || other.destroyed || other.instance == null)
                continue;

            Vector3 delta = new Vector3(other.x - origin.x, 0f, other.z - origin.z);
            float forwardDistance = Vector3.Dot(delta, direction);
            if (forwardDistance <= 0f)
                continue;

            float lateralDistance = Mathf.Abs(Vector3.Dot(delta, right));
            float lateralLimit = (car.width + other.width) * 0.5f + TurnYieldMargin;
            if (lateralDistance >= lateralLimit)
                continue;

            float centerGap = forwardDistance - (car.length + other.length) * 0.5f;
            if (centerGap < gap)
                gap = centerGap;
        }

        return gap;
    }

    private bool HasActiveTurningCars()
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car != null && !car.destroyed && car.instance != null && car.isTurning)
                return true;
        }
        return false;
    }

    /// <summary>
    /// True when the whole swept path of the turn (the Bezier curve plus the straight exit along
    /// End Point.forward when the end lies outside the managed lanes) is free of other vehicles,
    /// the player and stationary lane obstacles, including the distance approaching vehicles need
    /// to stop. A car never starts a turn while another turning car's remaining path conflicts.
    /// </summary>
    private bool IsTurnPathClear(Car car, TurnRouteRuntime route)
    {
        float margin = Mathf.Max(TurnMinimumSafetyMargin, turnSafetyMargin);
        float halfLength = car.length * 0.5f + margin;
        float halfWidth = car.width * 0.5f + margin;
        float startDirection = lanes[car.laneIndex].direction;
        bool usesExitPath = route.destinationLaneIndex < 0 && route.settings.endPoint != null;

        // Swept curve.
        for (int i = 0; i <= TurnCurveSamples; i++)
        {
            Vector3 pos = route.samplePositions[i];
            Vector3 fwd = route.sampleForwards[i];
            if (IsTurnPoseBlockedByWorld(pos.x, pos.z, fwd.x, fwd.z, halfLength, halfWidth))
                return false;

            TurnFootprint mine = CreateTurnFootprint(pos.x, pos.z, fwd.x, fwd.z, halfLength, halfWidth);
            if (IsTurnFootprintBlockedByTraffic(mine, car, startDirection, margin, true))
                return false;
        }

        // Straight exit after the curve.
        if (usesExitPath)
        {
            Vector3 endPos = route.settings.endPoint.position;
            Vector3 endFwd = GetHorizontalForward(route.settings.endPoint.forward);
            float exitDistance = Mathf.Max(0f, turnExitDistance);
            float stepSize = 1f;
            int steps = Mathf.CeilToInt(exitDistance / stepSize);
            float exitingCheckLimit = TurnExitDecisionClearance + car.length;

            for (int i = 1; i <= steps; i++)
            {
                float distance = Mathf.Min(exitDistance, i * stepSize);
                float px = endPos.x + endFwd.x * distance;
                float pz = endPos.z + endFwd.z * distance;
                if (IsTurnPoseBlockedByWorld(px, pz, endFwd.x, endFwd.z, halfLength, halfWidth))
                    return false;

                TurnFootprint mine = CreateTurnFootprint(px, pz, endFwd.x, endFwd.z, halfLength, halfWidth);
                if (IsTurnFootprintBlockedByTraffic(mine, car, startDirection, margin, distance <= exitingCheckLimit))
                    return false;
            }
        }

        return true;
    }

    private TurnFootprint CreateTurnFootprint(
        float x, float z, float forwardX, float forwardZ, float halfLength, float halfWidth)
    {
        Vector2 forward = new Vector2(forwardX, forwardZ);
        if (forward.sqrMagnitude <= 0.000001f)
            forward = Vector2.up;
        forward.Normalize();
        return new TurnFootprint
        {
            center = new Vector2(x, z),
            forward = forward,
            right = new Vector2(forward.y, -forward.x),
            halfLength = halfLength,
            halfWidth = halfWidth
        };
    }

    private bool IsTurnPoseBlockedByWorld(
        float x, float z, float forwardX, float forwardZ, float halfLength, float halfWidth)
    {
        TurnFootprint footprint = CreateTurnFootprint(x, z, forwardX, forwardZ, halfLength, halfWidth);

        for (int l = 0; l < lanes.Count; l++)
        {
            List<ObstacleSpan> spans = lanes[l].obstacles;
            for (int s = 0; s < spans.Count; s++)
            {
                if (TurnFootprintOverlapsSpan(footprint, spans[s]))
                    return true;
            }
        }

        if (player != null && IsPointInsideTurnFootprint(footprint, playerPosition.x, playerPosition.z, PlayerRadius))
            return true;

        return false;
    }

    private bool IsTurnFootprintBlockedByTraffic(
        TurnFootprint mine, Car car, float startDirection, float margin, bool includeExitingVehicles)
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other == car || other.destroyed || other.instance == null)
                continue;

            if (other.isTurning)
            {
                if (TurnFootprintOverlapsTurningCar(mine, other, margin))
                    return true;
                continue;
            }

            if (other.isTurnExiting)
            {
                if (!includeExitingVehicles)
                    continue;

                Vector3 exitDir = GetHorizontalForward(other.turnExitDirection);
                TurnFootprint otherFootprint = CreateTurnFootprint(
                    other.x, other.z, exitDir.x, exitDir.z,
                    other.length * 0.5f + margin, other.width * 0.5f + margin);
                if (TurnFootprintsOverlap(mine, otherFootprint))
                    return true;
                continue;
            }

            // A vehicle directly behind the turning car in the same incoming lane is already held
            // by ordinary car-following and by the straight-traffic yield rule once the turn starts.
            if (other.laneIndex == car.laneIndex && (other.x - car.x) * startDirection < 0f)
                continue;

            // Approaching vehicles include the distance they need to stop, so the turn is not
            // started when another car is already committed to entering the swept area.
            TurnFootprint stopBox = CreateVehicleStopFootprint(other, margin);
            if (TurnFootprintsOverlap(mine, stopBox))
                return true;
        }

        return false;
    }

    private TurnFootprint CreateVehicleStopFootprint(Car other, float margin)
    {
        float direction = lanes[other.laneIndex].direction;
        float stopDistance = 0f;
        if (other.speed > 0f)
            stopDistance = other.speed * other.speed / (2f * Mathf.Max(0.1f, braking)) + TurnApproachBuffer;

        float centerX = other.x + direction * stopDistance * 0.5f;
        float centerZ = other.z;
        float halfWidth = other.width * 0.5f + margin;

        if (other.IsChangingLane)
        {
            float minZ = Mathf.Min(other.laneChangeFromZ, other.laneChangeToZ);
            float maxZ = Mathf.Max(other.laneChangeFromZ, other.laneChangeToZ);
            centerZ = (minZ + maxZ) * 0.5f;
            halfWidth = (maxZ - minZ) * 0.5f + other.width * 0.5f + margin;
        }

        return CreateTurnFootprint(
            centerX, centerZ, direction, 0f,
            other.length * 0.5f + stopDistance * 0.5f + margin, halfWidth);
    }

    private bool TurnFootprintOverlapsTurningCar(TurnFootprint mine, Car other, float margin)
    {
        if (!other.isTurning || other.turnRouteIndex < 0 || other.turnRouteIndex >= turnRouteRuntimes.Count)
            return false;

        TurnRouteRuntime route = turnRouteRuntimes[other.turnRouteIndex];
        float otherHalfLength = other.length * 0.5f + margin;
        float otherHalfWidth = other.width * 0.5f + margin;
        float from = Mathf.Max(0f, other.turnDistance - other.length * 0.5f);

        for (int i = 0; i <= TurnCurveSamples; i++)
        {
            float d = Mathf.Lerp(from, route.length, i / (float)TurnCurveSamples);
            EvaluateTurnPath(route, d, out Vector3 pos, out Vector3 tangent);
            TurnFootprint footprint = CreateTurnFootprint(
                pos.x, pos.z, tangent.x, tangent.z, otherHalfLength, otherHalfWidth);
            if (TurnFootprintsOverlap(mine, footprint))
                return true;
        }

        if (route.destinationLaneIndex < 0 && route.settings.endPoint != null)
        {
            Vector3 endPos = route.settings.endPoint.position;
            Vector3 endFwd = GetHorizontalForward(route.settings.endPoint.forward);
            float exitLimit = Mathf.Min(turnExitDistance, TurnExitDecisionClearance + other.length);
            int steps = Mathf.CeilToInt(exitLimit);
            for (int i = 1; i <= steps; i++)
            {
                float distance = i;
                TurnFootprint footprint = CreateTurnFootprint(
                    endPos.x + endFwd.x * distance, endPos.z + endFwd.z * distance,
                    endFwd.x, endFwd.z, otherHalfLength, otherHalfWidth);
                if (TurnFootprintsOverlap(mine, footprint))
                    return true;
            }
        }

        return false;
    }

    private static bool TurnFootprintsOverlap(TurnFootprint a, TurnFootprint b)
    {
        Vector2 delta = b.center - a.center;

        float radiusA = Mathf.Abs(Vector2.Dot(a.forward, a.forward)) * a.halfLength
            + Mathf.Abs(Vector2.Dot(a.right, a.forward)) * a.halfWidth;
        float radiusB = Mathf.Abs(Vector2.Dot(b.forward, a.forward)) * b.halfLength
            + Mathf.Abs(Vector2.Dot(b.right, a.forward)) * b.halfWidth;
        if (Mathf.Abs(Vector2.Dot(delta, a.forward)) > radiusA + radiusB)
            return false;

        radiusA = Mathf.Abs(Vector2.Dot(a.forward, a.right)) * a.halfLength
            + Mathf.Abs(Vector2.Dot(a.right, a.right)) * a.halfWidth;
        radiusB = Mathf.Abs(Vector2.Dot(b.forward, a.right)) * b.halfLength
            + Mathf.Abs(Vector2.Dot(b.right, a.right)) * b.halfWidth;
        if (Mathf.Abs(Vector2.Dot(delta, a.right)) > radiusA + radiusB)
            return false;

        radiusA = Mathf.Abs(Vector2.Dot(a.forward, b.forward)) * a.halfLength
            + Mathf.Abs(Vector2.Dot(a.right, b.forward)) * a.halfWidth;
        radiusB = Mathf.Abs(Vector2.Dot(b.forward, b.forward)) * b.halfLength
            + Mathf.Abs(Vector2.Dot(b.right, b.forward)) * b.halfWidth;
        if (Mathf.Abs(Vector2.Dot(delta, b.forward)) > radiusA + radiusB)
            return false;

        radiusA = Mathf.Abs(Vector2.Dot(a.forward, b.right)) * a.halfLength
            + Mathf.Abs(Vector2.Dot(a.right, b.right)) * a.halfWidth;
        radiusB = Mathf.Abs(Vector2.Dot(b.forward, b.right)) * b.halfLength
            + Mathf.Abs(Vector2.Dot(b.right, b.right)) * b.halfWidth;
        if (Mathf.Abs(Vector2.Dot(delta, b.right)) > radiusA + radiusB)
            return false;

        return true;
    }

    private static bool TurnFootprintOverlapsSpan(TurnFootprint footprint, ObstacleSpan span)
    {
        Vector2 center = new Vector2((span.minX + span.maxX) * 0.5f, (span.minZ + span.maxZ) * 0.5f);
        Vector2 half = new Vector2((span.maxX - span.minX) * 0.5f, (span.maxZ - span.minZ) * 0.5f);
        Vector2 delta = center - footprint.center;

        if (Mathf.Abs(delta.x) > half.x + Mathf.Abs(footprint.forward.x) * footprint.halfLength
            + Mathf.Abs(footprint.right.x) * footprint.halfWidth)
            return false;
        if (Mathf.Abs(delta.y) > half.y + Mathf.Abs(footprint.forward.y) * footprint.halfLength
            + Mathf.Abs(footprint.right.y) * footprint.halfWidth)
            return false;

        float projection = Mathf.Abs(Vector2.Dot(delta, footprint.forward));
        float extent = footprint.halfLength
            + half.x * Mathf.Abs(footprint.forward.x) + half.y * Mathf.Abs(footprint.forward.y);
        if (projection > extent)
            return false;

        projection = Mathf.Abs(Vector2.Dot(delta, footprint.right));
        extent = footprint.halfWidth
            + half.x * Mathf.Abs(footprint.right.x) + half.y * Mathf.Abs(footprint.right.y);
        return projection <= extent;
    }

    private static bool IsPointInsideTurnFootprint(TurnFootprint footprint, float x, float z, float radius)
    {
        Vector2 delta = new Vector2(x, z) - footprint.center;
        float alongForward = Mathf.Abs(Vector2.Dot(delta, footprint.forward));
        float alongRight = Mathf.Abs(Vector2.Dot(delta, footprint.right));
        return alongForward <= footprint.halfLength + radius && alongRight <= footprint.halfWidth + radius;
    }

    /// <summary>
    /// Distance the straight-driving <paramref name="car"/> may still travel before it has to
    /// stop for a vehicle that is already turning (or exiting after a turn) across its lane.
    /// </summary>
    private bool TryGetTurnYieldDistance(
        Car car, Lane lane, float direction, float halfLength, out float yieldDistance)
    {
        yieldDistance = 0f;
        bool found = false;
        float nearest = float.PositiveInfinity;

        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other == car || other.destroyed || other.instance == null)
                continue;
            if (!other.isTurning && !other.isTurnExiting)
                continue;

            if (!TryGetTurnConflictInterval(other, car, lane, out float minX, out float maxX))
                continue;

            float candidate;
            if (direction > 0f)
            {
                if (car.x - halfLength > maxX + TurnYieldMargin)
                    continue; // Already completely past the conflict zone.
                candidate = (minX - TurnYieldMargin - halfLength) - car.x;
            }
            else
            {
                if (car.x + halfLength < minX - TurnYieldMargin)
                    continue;
                candidate = car.x - (maxX + TurnYieldMargin + halfLength);
            }

            candidate = Mathf.Max(0f, candidate);
            if (candidate < nearest)
            {
                nearest = candidate;
                found = true;
            }
        }

        if (found)
            yieldDistance = nearest;
        return found;
    }

    private bool TryGetTurnConflictInterval(
        Car turningCar, Car straightCar, Lane lane, out float minX, out float maxX)
    {
        minX = float.PositiveInfinity;
        maxX = float.NegativeInfinity;

        float margin = Mathf.Max(TurnMinimumSafetyMargin, turnSafetyMargin);
        float laneZ = lane.laneZ;
        float lateralCheck = straightCar.width * 0.5f + margin;
        float halfLength = turningCar.length * 0.5f;
        float halfWidth = turningCar.width * 0.5f;

        if (turningCar.isTurning)
        {
            if (turningCar.turnRouteIndex < 0 || turningCar.turnRouteIndex >= turnRouteRuntimes.Count)
                return false;

            TurnRouteRuntime route = turnRouteRuntimes[turningCar.turnRouteIndex];
            float from = Mathf.Max(0f, turningCar.turnDistance - halfLength);
            for (int i = 0; i <= TurnCurveSamples; i++)
            {
                float d = Mathf.Lerp(from, route.length, i / (float)TurnCurveSamples);
                EvaluateTurnPath(route, d, out Vector3 pos, out Vector3 tangent);
                AddTurnConflictSample(
                    pos.x, pos.z, tangent.x, tangent.z, halfLength, halfWidth,
                    laneZ, lateralCheck, ref minX, ref maxX);
            }

            if (route.destinationLaneIndex < 0 && route.settings.endPoint != null)
            {
                Vector3 endPos = route.settings.endPoint.position;
                Vector3 endFwd = GetHorizontalForward(route.settings.endPoint.forward);
                AddTurnExitConflictSamples(
                    endPos.x, endPos.z, endFwd.x, endFwd.z, turnExitDistance, 1f,
                    halfLength, halfWidth, laneZ, lateralCheck, ref minX, ref maxX);
            }
        }
        else if (turningCar.isTurnExiting)
        {
            Vector3 exitDir = GetHorizontalForward(turningCar.turnExitDirection);
            AddTurnExitConflictSamples(
                turningCar.x, turningCar.z, exitDir.x, exitDir.z, Mathf.Max(0f, turningCar.turnExitRemaining), 1f,
                halfLength, halfWidth, laneZ, lateralCheck, ref minX, ref maxX);
        }

        return maxX >= minX;
    }

    private static void AddTurnExitConflictSamples(
        float startX, float startZ, float forwardX, float forwardZ, float distance, float stepSize,
        float halfLength, float halfWidth, float laneZ, float lateralCheck, ref float minX, ref float maxX)
    {
        if (distance <= 0f || stepSize <= 0f)
            return;

        int steps = Mathf.CeilToInt(distance / stepSize);
        for (int i = 1; i <= steps; i++)
        {
            float along = Mathf.Min(distance, i * stepSize);
            AddTurnConflictSample(
                startX + forwardX * along, startZ + forwardZ * along, forwardX, forwardZ,
                halfLength, halfWidth, laneZ, lateralCheck, ref minX, ref maxX);
        }
    }

    private static void AddTurnConflictSample(
        float x, float z, float forwardX, float forwardZ, float halfLength, float halfWidth,
        float laneZ, float lateralCheck, ref float minX, ref float maxX)
    {
        float length = Mathf.Sqrt(forwardX * forwardX + forwardZ * forwardZ);
        if (length <= 0.0001f)
            return;

        forwardX /= length;
        forwardZ /= length;
        float absX = Mathf.Abs(forwardX);
        float absZ = Mathf.Abs(forwardZ);

        float extentZ = absZ * halfLength + absX * halfWidth;
        if (z + extentZ < laneZ - lateralCheck || z - extentZ > laneZ + lateralCheck)
            return;

        float extentX = absX * halfLength + absZ * halfWidth;
        minX = Mathf.Min(minX, x - extentX - TurnYieldMargin);
        maxX = Mathf.Max(maxX, x + extentX + TurnYieldMargin);
    }

    private int FindTurnDestinationLane(TurnRouteRuntime route)
    {
        if (route.settings.endPoint == null)
            return -1;

        Vector3 endPosition = route.settings.endPoint.position;
        Vector3 endForward = GetHorizontalForward(route.settings.endPoint.forward);
        int bestLane = -1;
        float bestLateralDistance = float.PositiveInfinity;

        for (int i = 0; i < lanes.Count; i++)
        {
            Lane lane = lanes[i];
            Vector3 laneForward = lane.direction > 0f ? Vector3.right : Vector3.left;
            if (Vector3.Dot(endForward, laneForward) < 0.9f)
                continue;

            float lateralDistance = Mathf.Abs(endPosition.z - lane.laneZ);
            if (lateralDistance > TurnDestinationLaneTolerance
                || Mathf.Abs(endPosition.y - lane.laneY) > 2f)
                continue;

            if (lateralDistance < bestLateralDistance)
            {
                bestLateralDistance = lateralDistance;
                bestLane = i;
            }
        }

        return bestLane;
    }

    private void CompleteTurnLaneJoin(Car car, int laneIndex)
    {
        Lane lane = lanes[laneIndex];
        car.laneIndex = laneIndex;
        car.homeLaneIndex = laneIndex;
        car.isTurning = false;
        car.isTurnExiting = false;
        car.turnWaitingForLane = false;
        car.turnRouteIndex = -1;
        car.turnDistance = 0f;
        car.turnStartedThisFrame = false;
        car.y = lane.laneY;
        car.z = lane.laneZ;
        car.instance.transform.position = new Vector3(car.x, car.y, car.z);
        car.instance.transform.rotation = lane.spawnPoint != null
            ? lane.spawnPoint.rotation
            : Quaternion.Euler(0f, lane.direction * 90f, 0f);
    }

    private void ApplyTurnPose(Car car, TurnRouteRuntime route, float distance)
    {
        EvaluateTurnPath(route, distance, out Vector3 position, out Vector3 tangent);
        car.x = position.x;
        car.y = position.y;
        car.z = position.z;
        car.instance.transform.position = position;

        if (tangent.sqrMagnitude > 0.0001f)
            car.instance.transform.rotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
    }

    private static void EvaluateTurnPath(
        TurnRouteRuntime route, float distance, out Vector3 position, out Vector3 tangent)
    {
        float clampedDistance = Mathf.Clamp(distance, 0f, route.length);
        int low = 0;
        int high = TurnCurveSamples;

        while (low < high)
        {
            int middle = (low + high) / 2;
            if (route.cumulativeLengths[middle] < clampedDistance)
                low = middle + 1;
            else
                high = middle;
        }

        int upper = Mathf.Clamp(low, 1, TurnCurveSamples);
        int lower = upper - 1;
        float segmentLength = route.cumulativeLengths[upper] - route.cumulativeLengths[lower];
        float segmentProgress = segmentLength > 0.0001f
            ? (clampedDistance - route.cumulativeLengths[lower]) / segmentLength
            : 0f;
        float t = (lower + Mathf.Clamp01(segmentProgress)) / TurnCurveSamples;

        position = EvaluateTurnBezier(route, t);
        tangent = EvaluateTurnBezierTangent(route, t);
    }

    private static Vector3 EvaluateTurnBezier(TurnRouteRuntime route, float t)
    {
        float oneMinusT = 1f - t;
        return oneMinusT * oneMinusT * oneMinusT * route.p0
            + 3f * oneMinusT * oneMinusT * t * route.p1
            + 3f * oneMinusT * t * t * route.p2
            + t * t * t * route.p3;
    }

    private static Vector3 EvaluateTurnBezierTangent(TurnRouteRuntime route, float t)
    {
        float oneMinusT = 1f - t;
        Vector3 tangent = 3f * oneMinusT * oneMinusT * (route.p1 - route.p0)
            + 6f * oneMinusT * t * (route.p2 - route.p1)
            + 3f * t * t * (route.p3 - route.p2);
        if (tangent.sqrMagnitude <= 0.0001f)
            tangent = route.p3 - route.p0;
        return tangent;
    }

    private static Vector3 GetHorizontalForward(Vector3 forward)
    {
        forward = Vector3.ProjectOnPlane(forward, Vector3.up);
        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }
    private void UpdateCarsInDirection(float direction, float deltaTime)
    {
        // Process the front-most car first. Followers then use the leader's already-updated position,
        // so their gap remains stable regardless of the order in which cars were spawned.
        sortedCars.Clear();
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car == null || car.destroyed || car.instance == null || car.isTurning || car.isTurnExiting)
                continue;
            if (lanes[car.laneIndex].direction != direction)
                continue;
            sortedCars.Add(car);
        }

        sortedCars.Sort((a, b) => direction > 0f ? b.x.CompareTo(a.x) : a.x.CompareTo(b.x));

        for (int i = 0; i < sortedCars.Count; i++)
        {
            Car car = sortedCars[i];
            if (car.destroyed || car.instance == null || car.isTurning || car.isTurnExiting)
                continue;

            Lane lane = lanes[car.laneIndex];
            float halfLength = car.length * 0.5f;
            float availableDistance = Mathf.Max(0f, (lane.exitX - car.x) * direction);

            // A bus brakes to its configured stop point, waits there, then completes this stop once.
            // Near the end of the dwell its doors close so the bus pulls away right after the sound.
            if (car.isBus && car.busIsDwelling)
            {
                float doorCloseLead = busDoorCloseClip != null ? busDoorCloseClip.length : 0f;
                if (!car.busDoorClosing && doorCloseLead > 0f && car.busDwellRemaining <= doorCloseLead + 0.0001f)
                {
                    car.busDoorClosing = true;
                    PlayBusDoorSound(car.instance, busDoorCloseClip, busDoorVolume, busDoorMinDistance, busDoorMaxDistance);
                }

                car.busDwellRemaining -= deltaTime;
                if (car.busDwellRemaining <= 0f)
                {
                    car.busDwellRemaining = 0f;
                    car.busIsDwelling = false;
                    car.busStopServed = true;
                    car.busDoorClosing = false;
                }
                else
                {
                    availableDistance = 0f;
                }
            }

            if (car.isBus && !car.busStopServed && !car.busIsDwelling)
            {
                float distanceToBusStop = (car.busStopX - car.x) * direction;
                availableDistance = Mathf.Min(availableDistance, Mathf.Max(0f, distanceToBusStop));
            }

            // Keep the car behind the closest vehicle ahead that shares its lateral space.
            Car ahead = FindNearestCarAhead(car, direction);
            if (ahead != null)
            {
                float centerDistance = Mathf.Max(0f, (ahead.x - car.x) * direction);
                float gap = followDistance;
                if (ahead.isBus && !car.isBus)
                    gap = Mathf.Max(gap, GetBusFollowGap(car, lane, ahead));
                float requiredCenterDistance = halfLength + ahead.length * 0.5f + gap;
                availableDistance = Mathf.Min(availableDistance, Mathf.Max(0f, centerDistance - requiredCenterDistance));
            }

            // Stop before the near edge of the crosswalk while the player is inside a crossing zone.
            if (playerInCrossingZone && crosswalk != null)
            {
                float crosswalkNearEdge = GetCrosswalkNearEdge(direction);
                float stopX = crosswalkNearEdge - direction * (stopMargin + halfLength);
                float distanceToStopLine = (stopX - car.x) * direction;

                // Do not reverse a car that has already passed the stop line.
                if (distanceToStopLine >= 0f)
                    availableDistance = Mathf.Min(availableDistance, distanceToStopLine);
            }

            // Hard stop before a stationary obstacle until the car has merged out of this lane.
            // The constraint is clamped at zero instead of being skipped once the stop position is
            // reached: otherwise tiny float overshoot would let a car in the obstacle lane drive
            // straight through the obstacle.
            float frontX = car.x + direction * halfLength;
            for (int pass = 0; pass < 2; pass++)
            {
                if (car.isBus && pass == 1)
                    continue; // A bus must not treat itself (or another dynamic bus marker) as a static obstacle.

                List<ObstacleSpan> spans = pass == 0 ? lane.obstacles : lane.dynamicBusObstacles;
                for (int o = 0; o < spans.Count; o++)
                {
                    ObstacleSpan span = spans[o];
                    if (span.sourceBus == car)
                        continue;
                    // A moving bus is followed through the regular leader constraint above; only a
                    // dwelling bus becomes a hard stop. This keeps traffic flowing behind a driving
                    // bus while still preventing anyone from driving through a stopped one.
                    if (span.sourceBus != null && !span.sourceBus.busIsDwelling)
                        continue;

                    float nearFace = direction > 0f ? span.minX : span.maxX;
                    float exitX = direction > 0f ? span.maxX + ObstacleMargin : span.minX - ObstacleMargin;
                    if ((frontX - exitX) * direction >= 0f)
                        continue; // Already fully past this obstacle.

                    // Cars that may still need to merge around this obstacle wait further back so
                    // they can pull out on the S-curve once the neighbouring lane has a gap.
                    float stopMarginForObstacle = GetObstacleStopMargin(car, lane, span);
                    float stopX = nearFace - direction * (halfLength + stopMarginForObstacle);
                    float distanceToObstacle = (stopX - car.x) * direction;
                    availableDistance = Mathf.Min(availableDistance, Mathf.Max(0f, distanceToObstacle));
                }
            }

            // Yield to the player when they are standing on the roadway in this car's path
            // (e.g. outside the marked crossing or when a car had already passed the stop line).
            if (playerOnRoad && player != null)
            {
                float lateralLimit = car.width * 0.5f + PlayerRadius + 0.35f;
                if (Mathf.Abs(playerPosition.z - car.z) <= lateralLimit)
                {
                    float playerAhead = (playerPosition.x - car.x) * direction;
                    if (playerAhead > 0f)
                    {
                        float playerStopX = playerPosition.x - direction * (PlayerRadius + stopMargin + halfLength);
                        float distanceToPlayer = (playerStopX - car.x) * direction;
                        availableDistance = distanceToPlayer >= 0f
                            ? Mathf.Min(availableDistance, distanceToPlayer)
                            : 0f;
                    }
                }
            }

            // Straight-driving vehicles give way to any vehicle that has already started turning:
            // stop before the part of the turning path (current curve and its exit) crossing this lane.
            if (TryGetTurnYieldDistance(car, lane, direction, halfLength, out float turnYieldDistance))
                availableDistance = Mathf.Min(availableDistance, turnYieldDistance);

            availableDistance = Mathf.Max(0f, availableDistance);

            // Check the next configured turn before moving. The decision is made only when the
            // vehicle actually reaches the Start Point, not while it is still approaching it.
            int nextTurnRouteIndex = FindNextTurnRoute(car, lane, direction, out float distanceToNextTurn);

            // Speed allowed by the remaining distance so that the car can always stop in time.
            float allowedSpeed = availableDistance > StopSpeedEpsilon
                ? Mathf.Min(car.cruiseSpeed, Mathf.Sqrt(2f * braking * StopPlanningFactor * availableDistance))
                : 0f;

            if (car.speed > allowedSpeed)
                car.speed = Mathf.MoveTowards(car.speed, allowedSpeed, braking * deltaTime);
            else
                car.speed = Mathf.MoveTowards(car.speed, allowedSpeed, acceleration * deltaTime);

            float step = Mathf.Min(car.speed * deltaTime, availableDistance);
            if (step > 0f)
                car.x += direction * step;
            else
                car.speed = 0f;

            // Remember the real forward distance so the lane-change curve advances in step with X.
            car.lastStep = step;

            if (nextTurnRouteIndex >= 0 && step > 0f && distanceToNextTurn <= step + ExitEpsilon)
            {
                TurnRouteRuntime route = turnRouteRuntimes[nextTurnRouteIndex];
                float overshoot = Mathf.Max(0f, step - Mathf.Max(0f, distanceToNextTurn));
                car.checkedTurnRoutes.Add(nextTurnRouteIndex);

                // The chance is rolled once per Start Point. The turn only starts when the whole
                // swept path is free of obstacles; otherwise the car declines and drives straight,
                // exactly like a failed chance roll, without checking this route again.
                if (ShouldTakeTurn(route.settings.turnChancePercent) && IsTurnPathClear(car, route))
                {
                    BeginTurn(car, nextTurnRouteIndex, overshoot);
                    continue;
                }

                // The car declined this turn. Continue from the same point without evaluating it again.
                car.x = route.p0.x + direction * overshoot;
                car.y = lane.laneY;
                car.z = lane.laneZ;
            }

            car.instance.transform.position = new Vector3(car.x, car.y, car.z);

            if (car.isBus && !car.busStopServed && !car.busIsDwelling
                && Mathf.Abs(car.busStopX - car.x) <= ExitEpsilon
                && car.speed <= StopSpeedEpsilon)
            {
                car.x = car.busStopX;
                car.speed = 0f;

                if (car.busStopDuration > 0f)
                {
                    float doorOpenLength = busDoorOpenClip != null ? busDoorOpenClip.length : 0f;
                    float doorCloseLength = busDoorCloseClip != null ? busDoorCloseClip.length : 0f;
                    float dwell = Mathf.Max(car.busStopDuration, doorOpenLength + doorCloseLength);
                    car.busIsDwelling = true;
                    car.busDwellRemaining = dwell;
                    car.busDoorClosing = false;
                    if (busDoorOpenClip != null)
                        PlayBusDoorSound(car.instance, busDoorOpenClip, busDoorVolume, busDoorMinDistance, busDoorMaxDistance);
                }
                else
                {
                    car.busIsDwelling = false;
                    car.busDwellRemaining = 0f;
                    car.busStopServed = true;
                }

                car.instance.transform.position = new Vector3(car.x, car.y, car.z);

                // Refresh next frame; cars begin treating the stopped bus as a lane obstacle.
            }

            // Engine is always audible; it gets louder while driving and slightly quieter at rest.
            if (car.engine != null)
                car.engine.SetMoving(!car.busIsDwelling && car.speed > busEngineMovingThreshold);

            // Destroy the car once its centre has reached the configured road exit. The small tolerance
            // avoids a car stopping a few millimetres short of exitX due to float rounding and blocking the lane.
            if ((lane.exitX - car.x) * direction <= ExitEpsilon)
                DestroyCar(car);
        }

        sortedCars.Clear();
    }

    private Car FindNearestCarAhead(Car car, float direction)
    {
        Car nearest = null;
        float nearestDistance = float.PositiveInfinity;

        for (int i = 0; i < cars.Count; i++)
        {
            Car other = cars[i];
            if (other == null || other == car || other.destroyed || other.instance == null || other.isTurnExiting)
                continue;

            if (lanes[other.laneIndex].direction != direction)
                continue;

            // A bus dwelling at its stop is the obstacle a merging car is steering around: once the
            // car has committed to the neighbouring lane it must be able to pull out and accelerate
            // past the bus instead of being held forever at the queue gap while still at lane centre.
            // It is ignored as a leader only while its S-curve is guaranteed to clear the bus before
            // the front bumper reaches it (see CanIgnoreDwellingBusAsLeader).
            if (other.isBus && other.busIsDwelling && other.laneIndex == car.laneChangeFromLane
                && CanIgnoreDwellingBusAsLeader(car, other))
                continue;

            float lateralRequired = (car.width + other.width) * 0.5f + LateralMargin;
            if (Mathf.Abs(other.z - car.z) >= lateralRequired)
                continue;

            float distance = (other.x - car.x) * direction;
            if (distance >= 0f && distance < nearestDistance)
            {
                nearest = other;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    /// <summary>
    /// Following gap kept behind a bus: large enough to hold at <see cref="GetObstacleStopMargin"/>
    /// so the follower still has room to pull out on its S-curve when the bus stops.
    /// </summary>
    private float GetBusFollowGap(Car car, Lane lane, Car bus)
    {
        float holdMargin = GetObstacleStopMargin(car, lane, BuildBusObstacleSpan(bus));
        return Mathf.Max(followDistance, holdMargin + BusFollowGapBuffer);
    }

    private static ObstacleSpan BuildBusObstacleSpan(Car bus)
    {
        return new ObstacleSpan
        {
            minX = bus.x - bus.length * 0.5f,
            maxX = bus.x + bus.length * 0.5f,
            minZ = bus.z - bus.width * 0.5f,
            maxZ = bus.z + bus.width * 0.5f,
            sourceBus = bus
        };
    }

    /// <summary>
    /// True while a car steering around a dwelling bus may ignore that bus in its leader check.
    /// Lateral progress advances at least at the time-based rate, so the remaining S-curve reaches
    /// full lateral clearance within <c>remainingProgress * duration</c> seconds. If even full
    /// acceleration during that time cannot carry the front bumper to the bus, the car can safely
    /// accelerate past it. Otherwise the bus keeps acting as the leader and the car waits behind it
    /// until it has steered far enough sideways.
    /// </summary>
    private bool CanIgnoreDwellingBusAsLeader(Car car, Car bus)
    {
        if (!car.IsChangingLane || car.laneChangeAborting)
            return false;

        // If both lanes are blocked the car holds its lateral position, so it must still stay
        // behind the stopped bus instead of accelerating into it.
        if (!IsLaneChangeGapSafe(car, car.laneIndex))
            return false;

        float direction = lanes[car.laneChangeFromLane].direction;
        float front = car.x + direction * car.length * 0.5f;
        ObstacleSpan span = BuildBusObstacleSpan(bus);
        float nearFace = direction > 0f ? span.minX : span.maxX;
        float distance = (nearFace - front) * direction;
        if (distance <= 0f)
            return false;

        float curvePosition = GetCurvePositionToClearObstacle(
            car, car.laneChangeFromZ, span, car.laneChangeToZ, out bool feasible);
        if (!feasible)
            return false;

        float remainingProgress = curvePosition - car.laneChangeProgress;
        if (remainingProgress <= 0f)
            return true;

        float clearanceTime = remainingProgress * Mathf.Max(0.5f, car.laneChangeDuration);
        float maxTravel = car.speed * clearanceTime
            + 0.5f * acceleration * clearanceTime * clearanceTime;
        return distance - maxTravel >= LaneChangeObstacleClearance - LaneChangeClearanceTolerance;
    }

    private float GetCrosswalkNearEdge(float direction)
    {
        if (!hasCrosswalkBounds)
            return crosswalk.transform.position.x;

        return direction > 0f ? crosswalkBounds.min.x : crosswalkBounds.max.x;
    }

    private void CacheCrosswalkBounds()
    {
        hasCrosswalkBounds = false;
        crosswalkBounds = new Bounds();

        if (crosswalk == null)
            return;

        Renderer[] renderers = crosswalk.GetComponentsInChildren<Renderer>(true);
        bool foundBounds = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled)
                continue;

            if (!foundBounds)
            {
                crosswalkBounds = renderer.bounds;
                foundBounds = true;
            }
            else
            {
                crosswalkBounds.Encapsulate(renderer.bounds);
            }
        }

        if (!foundBounds)
        {
            Collider[] colliders = crosswalk.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null || !collider.enabled)
                    continue;

                if (!foundBounds)
                {
                    crosswalkBounds = collider.bounds;
                    foundBounds = true;
                }
                else
                {
                    crosswalkBounds.Encapsulate(collider.bounds);
                }
            }
        }

        hasCrosswalkBounds = foundBounds;
    }

    private GameObject GetRandomCarPrefab()
    {
        if (carPrefabs == null || carPrefabs.Length == 0)
            return null;

        int validCount = GetValidPrefabCount();
        if (validCount == 0)
            return null;

        int selected = Random.Range(0, validCount);
        for (int i = 0; i < carPrefabs.Length; i++)
        {
            if (carPrefabs[i] == null)
                continue;

            if (selected == 0)
                return carPrefabs[i];
            selected--;
        }

        return null;
    }

    private int GetValidPrefabCount()
    {
        if (carPrefabs == null)
            return 0;

        int count = 0;
        for (int i = 0; i < carPrefabs.Length; i++)
        {
            if (carPrefabs[i] != null)
                count++;
        }
        return count;
    }

    private static void GetCarDimensions(GameObject instance, out float length, out float width)
    {
        length = DefaultCarLength;
        width = DefaultCarWidth;

        if (instance == null)
            return;

        bool foundBounds = false;
        Bounds bounds = new Bounds();

        Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null || !collider.enabled || collider.isTrigger)
                continue;

            if (!foundBounds)
            {
                bounds = collider.bounds;
                foundBounds = true;
            }
            else
            {
                bounds.Encapsulate(collider.bounds);
            }
        }

        if (!foundBounds)
        {
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;

                if (!foundBounds)
                {
                    bounds = renderer.bounds;
                    foundBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
        }

        if (!foundBounds)
            return;

        // Cars are spawned facing along world X, so the combined bounds give length (X) and width (Z).
        length = Mathf.Max(MinCarLength, bounds.size.x);
        width = Mathf.Max(MinCarWidth, bounds.size.z);
    }

    private void DestroyCar(Car car)
    {
        if (car == null || car.destroyed)
            return;

        car.destroyed = true;
        if (car.instance != null)
            Destroy(car.instance);
        car.instance = null;
    }

    private void ClearSpawnedCars()
    {
        for (int i = 0; i < cars.Count; i++)
        {
            Car car = cars[i];
            if (car != null && car.instance != null)
                Destroy(car.instance);
        }

        cars.Clear();
        sortedCars.Clear();
    }

    /// <summary>
    /// True when this component lives inside a Prefab Asset on disk (Project window selection,
    /// reimport, domain reload) rather than in a scene. Runtime setup must never touch scene objects there.
    /// </summary>
    private bool IsPrefabAsset()
    {
#if UNITY_EDITOR
        if (UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.EditorUtility.IsPersistent(gameObject))
            return true;
#endif
        return !gameObject.scene.IsValid();
    }
}
