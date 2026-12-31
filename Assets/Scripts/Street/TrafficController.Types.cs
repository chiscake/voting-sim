using System.Collections.Generic;
using UnityEngine;

public partial class TrafficController
{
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

}
