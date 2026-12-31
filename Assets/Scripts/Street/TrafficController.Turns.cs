using System.Collections.Generic;
using UnityEngine;

public partial class TrafficController
{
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
            float handleFactor = Mathf.Clamp(TurnCurveHandleFactor, 0.2f, 0.8f);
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

                car.speed = Mathf.MoveTowards(car.speed, car.cruiseSpeed, Acceleration * deltaTime);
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
                        if (exitGap < FollowDistance)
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
                    availableDistance = Mathf.Min(availableDistance, Mathf.Max(0f, exitGap - FollowDistance));

                float allowedSpeed = availableDistance > StopSpeedEpsilon
                    ? Mathf.Min(car.cruiseSpeed, Mathf.Sqrt(2f * Braking * StopPlanningFactor * availableDistance))
                    : 0f;
                if (car.speed > allowedSpeed)
                    car.speed = Mathf.MoveTowards(car.speed, allowedSpeed, Braking * deltaTime);
                else
                    car.speed = Mathf.MoveTowards(car.speed, allowedSpeed, Acceleration * deltaTime);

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
        car.turnExitRemaining = TurnExitDistance;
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
        float margin = Mathf.Max(TurnMinimumSafetyMargin, TurnSafetyMargin);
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
            float exitDistance = Mathf.Max(0f, TurnExitDistance);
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
            stopDistance = other.speed * other.speed / (2f * Mathf.Max(0.1f, Braking)) + TurnApproachBuffer;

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
            float exitLimit = Mathf.Min(TurnExitDistance, TurnExitDecisionClearance + other.length);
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

        float margin = Mathf.Max(TurnMinimumSafetyMargin, TurnSafetyMargin);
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
                    endPos.x, endPos.z, endFwd.x, endFwd.z, TurnExitDistance, 1f,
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
}
