using System.Collections.Generic;
using UnityEngine;

public partial class TrafficController
{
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
            : BusDoorCloseClip;
        float startCloseVolume = settings.startAtStopDoorCloseClip != null
            ? settings.startAtStopDoorVolume
            : BusDoorVolume;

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
            PlayBusDoorSound(instance, startCloseClip, startCloseVolume, BusDoorMinDistance, BusDoorMaxDistance);
        vehicle.engine = AttachBusEngine(instance);
        return true;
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

    /// <summary>
    /// Following gap kept behind a bus: large enough to hold at <see cref="GetObstacleStopMargin"/>
    /// so the follower still has room to pull out on its S-curve when the bus stops.
    /// </summary>
    private float GetBusFollowGap(Car car, Lane lane, Car bus)
    {
        float holdMargin = GetObstacleStopMargin(car, lane, BuildBusObstacleSpan(bus));
        return Mathf.Max(FollowDistance, holdMargin + BusFollowGapBuffer);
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
    /// Acceleration during that time cannot carry the front bumper to the bus, the car can safely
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
            + 0.5f * Acceleration * clearanceTime * clearanceTime;
        return distance - maxTravel >= LaneChangeObstacleClearance - LaneChangeClearanceTolerance;
    }
}
