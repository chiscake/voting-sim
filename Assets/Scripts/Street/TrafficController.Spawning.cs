using System.Collections.Generic;
using UnityEngine;

public partial class TrafficController
{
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

    private void UpdateSpawning(int laneIndex, float deltaTime)
    {
        Lane lane = lanes[laneIndex];
        lane.nextSpawnTime -= deltaTime;

        if (lane.nextSpawnTime > 0f || CountCarsInLane(laneIndex) >= lane.maxCars)
            return;

        if (TrySpawnCar(laneIndex))
        {
            lane.nextSpawnTime = Random.Range(SpawnIntervalMin, SpawnIntervalMax);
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

        float cruiseSpeed = isBus ? Mathf.Max(1f, configuredSpeed) : Random.Range(SpeedMin, SpeedMax);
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
            carEngine = isBus ? null : AttachCarEngine(instance, prefill && cruiseSpeed > CarEngineMovingThreshold),
            destroyed = false
        };

        cars.Add(vehicle);
        return true;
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

        float minX = GetCrosswalkNearEdge(-1f) - StopMargin - 1f;
        float maxX = GetCrosswalkNearEdge(1f) + StopMargin + 1f;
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

            float required = (newCarLength + other.length) * 0.5f + FollowDistance + 1f;
            if (Mathf.Abs(offset) < required)
                return false;
        }

        return true;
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
}
