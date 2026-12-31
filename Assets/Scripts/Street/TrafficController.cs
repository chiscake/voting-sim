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
public partial class TrafficController : MonoBehaviour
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

    [Header("Settings Asset")]
    [Tooltip("Optional ScriptableObject overriding speeds, density, lane changes, turns, and audio settings.")]
    [SerializeField] private TrafficSettings settings;

    private float SpeedMin => settings != null ? settings.speedMin : speedMin;
    private float SpeedMax => settings != null ? settings.speedMax : speedMax;
    private float Acceleration => settings != null ? settings.acceleration : acceleration;
    private float Braking => settings != null ? settings.braking : braking;
    private int CarsPerLaneMin => settings != null ? settings.carsPerLaneMin : carsPerLaneMin;
    private int CarsPerLaneMax => settings != null ? settings.carsPerLaneMax : carsPerLaneMax;
    private float SpawnIntervalMin => settings != null ? settings.spawnIntervalMin : spawnIntervalMin;
    private float SpawnIntervalMax => settings != null ? settings.spawnIntervalMax : spawnIntervalMax;
    private float FollowDistance => settings != null ? settings.followDistance : followDistance;
    private float StopMargin => settings != null ? settings.stopMargin : stopMargin;
    private float MergeLookahead => settings != null ? settings.mergeLookahead : mergeLookahead;
    private float MergeGap => settings != null ? settings.mergeGap : mergeGap;
    private float LateralSpeed => settings != null ? settings.lateralSpeed : lateralSpeed;
    private float ReturnDelay => settings != null ? settings.returnDelay : returnDelay;
    private float TurnExitDistance => settings != null ? settings.turnExitDistance : turnExitDistance;
    private float TurnCurveHandleFactor => settings != null ? settings.turnCurveHandleFactor : turnCurveHandleFactor;
    private float TurnSafetyMargin => settings != null ? settings.turnSafetyMargin : turnSafetyMargin;
    private AudioClip BusEngineClip => settings != null ? settings.busEngineClip : busEngineClip;
    private float BusEngineMovingVolume => settings != null ? settings.busEngineMovingVolume : busEngineMovingVolume;
    private float BusEngineStoppedVolume => settings != null ? settings.busEngineStoppedVolume : busEngineStoppedVolume;
    private float BusEngineTransitionSeconds => settings != null ? settings.busEngineTransitionSeconds : busEngineTransitionSeconds;
    private float BusEngineMovingThreshold => settings != null ? settings.busEngineMovingThreshold : busEngineMovingThreshold;
    private float BusEngineMinDistance => settings != null ? settings.busEngineMinDistance : busEngineMinDistance;
    private float BusEngineMaxDistance => settings != null ? settings.busEngineMaxDistance : busEngineMaxDistance;
    private AudioClip BusDoorOpenClip => settings != null ? settings.busDoorOpenClip : busDoorOpenClip;
    private AudioClip BusDoorCloseClip => settings != null ? settings.busDoorCloseClip : busDoorCloseClip;
    private float BusDoorVolume => settings != null ? settings.busDoorVolume : busDoorVolume;
    private float BusDoorMinDistance => settings != null ? settings.busDoorMinDistance : busDoorMinDistance;
    private float BusDoorMaxDistance => settings != null ? settings.busDoorMaxDistance : busDoorMaxDistance;
    private AudioClip CarEngineMoveClip => settings != null ? settings.carEngineMoveClip : carEngineMoveClip;
    private AudioClip[] CarEngineIdleClips => settings != null ? settings.carEngineIdleClips : carEngineIdleClips;
    private float CarEngineMoveVolume => settings != null ? settings.carEngineMoveVolume : carEngineMoveVolume;
    private float CarEngineIdleVolume => settings != null ? settings.carEngineIdleVolume : carEngineIdleVolume;
    private float CarEngineFadeSeconds => settings != null ? settings.carEngineFadeSeconds : carEngineFadeSeconds;
    private float CarEngineMovingThreshold => settings != null ? settings.carEngineMovingThreshold : carEngineMovingThreshold;
    private float CarEngineMoveMinDistance => settings != null ? settings.carEngineMoveMinDistance : carEngineMoveMinDistance;
    private float CarEngineMoveMaxDistance => settings != null ? settings.carEngineMoveMaxDistance : carEngineMoveMaxDistance;
    private float CarEngineIdleMinDistance => settings != null ? settings.carEngineIdleMinDistance : carEngineIdleMinDistance;
    private float CarEngineIdleMaxDistance => settings != null ? settings.carEngineIdleMaxDistance : carEngineIdleMaxDistance;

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
                maxCars = Random.Range(CarsPerLaneMin, CarsPerLaneMax + 1),
                spawnX = spawnTransform.position.x,
                exitX = direction > 0f ? roadEndX + exitDistance : roadStartX - exitDistance,
                nextSpawnTime = Random.Range(0.5f, SpawnIntervalMax)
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
        //    vehicle uses the same spacing, Braking and collision-avoidance calculations.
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
