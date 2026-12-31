using System.Collections.Generic;
using UnityEngine;

public partial class TrafficController
{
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


    private float GetCrosswalkNearEdge(float direction)
    {
        if (!hasCrosswalkBounds)
            return crosswalk.transform.position.x;

        return direction > 0f ? crosswalkBounds.min.x : crosswalkBounds.max.x;
    }

}
