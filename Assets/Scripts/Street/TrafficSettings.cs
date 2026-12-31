using UnityEngine;

/// <summary>
/// Tunable traffic parameters for a street scene (speeds, density, lane changes, turns, and vehicle audio).
/// Assigned to <see cref="TrafficController"/> so designers can tune traffic without editing the scene.
/// </summary>
[CreateAssetMenu(menuName = "Voting Sim/Street/Traffic Settings", fileName = "TrafficSettings")]
public class TrafficSettings : ScriptableObject
{
    [Header("Speed")]
    [Tooltip("Minimum cruise speed (m/s) assigned randomly to each spawned car.")]
    [Min(0.5f)]
    public float speedMin = 9f;
    [Tooltip("Maximum cruise speed (m/s) assigned randomly to each spawned car.")]
    [Min(0.5f)]
    public float speedMax = 95f;
    [Tooltip("Rate (m/s^2) at which cars accelerate back up to their cruise speed.")]
    [Min(0.1f)]
    public float acceleration = 4.5f;
    [Tooltip("Rate (m/s^2) at which cars decelerate for the crosswalk or a slower car ahead.")]
    [Min(0.1f)]
    public float braking = 14f;

    [Header("Traffic density (min/max)")]
    [Tooltip("Minimum number of cars kept active in each lane.")]
    [Min(0)]
    public int carsPerLaneMin = 3;
    [Tooltip("Maximum number of cars allowed simultaneously in each lane.")]
    [Min(0)]
    public int carsPerLaneMax = 5;
    [Tooltip("Minimum delay (s) between spawning new cars in the same lane.")]
    [Min(0.1f)]
    public float spawnIntervalMin = 1.8f;
    [Tooltip("Maximum delay (s) between spawning new cars in the same lane.")]
    [Min(0.1f)]
    public float spawnIntervalMax = 4.5f;

    [Header("Behavior")]
    [Tooltip("Minimum distance between the front bumper of one car and the rear bumper of the car ahead.")]
    [Min(1f)]
    public float followDistance = 4.5f;
    [Tooltip("Extra distance between a stopped car's front bumper and the near edge of the crosswalk.")]
    [Min(0f)]
    public float stopMargin = 2.5f;

    [Header("Lane changes")]
    [Tooltip("Distance before a lane obstacle at which cars start looking for a gap in the neighbouring lane.")]
    [Min(1f)]
    public float mergeLookahead = 36f;
    [Tooltip("Safety gap kept to cars ahead and behind in the target lane when changing lanes.")]
    [Min(1f)]
    public float mergeGap = 6f;
    [Tooltip("Average lateral speed (m/s) of a lane change. Lower values stretch the S-curve manoeuvre over a longer forward distance.")]
    [Min(0.5f)]
    public float lateralSpeed = 1.5f;
    [Tooltip("Distance after passing a lane obstacle at which cars try to return to their original lane.")]
    [Min(0f)]
    public float returnDelay = 6f;

    [Header("Turns")]
    [Tooltip("How far a car continues along End Point.forward when its turn ends outside the lanes managed by this controller, before it is removed.")]
    [Min(1f)]
    public float turnExitDistance = 40f;
    [Tooltip("Bezier handle length as a fraction of the distance between Start Point and End Point.")]
    [Range(0.15f, 1.5f)]
    public float turnCurveHandleFactor = 0.55f;
    [Tooltip("Minimum clearance (m) kept between a turning car and nearby vehicles or world obstacles before starting a turn.")]
    [Min(0.05f)]
    public float turnSafetyMargin = 0.4f;

    [Header("Bus engine sound")]
    [Tooltip("Looping engine clip played continuously by every bus.")]
    public AudioClip busEngineClip;
    [Range(0f, 1f)]
    public float busEngineMovingVolume = 0.7f;
    [Range(0f, 1f)]
    public float busEngineStoppedVolume = 0.5f;
    [Min(0f)]
    public float busEngineTransitionSeconds = 0.45f;
    [Min(0f)]
    public float busEngineMovingThreshold = 0.25f;
    [Min(0f)]
    public float busEngineMinDistance = 4f;
    [Min(0f)]
    public float busEngineMaxDistance = 55f;

    [Header("Bus door sounds")]
    public AudioClip busDoorOpenClip;
    public AudioClip busDoorCloseClip;
    [Range(0f, 1f)]
    public float busDoorVolume = 1f;
    [Min(0f)]
    public float busDoorMinDistance = 4f;
    [Min(0f)]
    public float busDoorMaxDistance = 45f;

    [Header("Car engine sounds")]
    public AudioClip carEngineMoveClip;
    public AudioClip[] carEngineIdleClips = new AudioClip[0];
    [Range(0f, 1f)]
    public float carEngineMoveVolume = 0.2f;
    [Range(0f, 1f)]
    public float carEngineIdleVolume = 0.18f;
    [Min(0f)]
    public float carEngineFadeSeconds = 0.45f;
    [Min(0f)]
    public float carEngineMovingThreshold = 0.25f;
    [Min(0f)]
    public float carEngineMoveMinDistance = 2f;
    [Min(0f)]
    public float carEngineMoveMaxDistance = 18f;
    [Min(0f)]
    public float carEngineIdleMinDistance = 2f;
    [Min(0f)]
    public float carEngineIdleMaxDistance = 18f;

    private void OnValidate()
    {
        carsPerLaneMin = Mathf.Max(0, carsPerLaneMin);
        carsPerLaneMax = Mathf.Max(carsPerLaneMin, carsPerLaneMax);
        spawnIntervalMin = Mathf.Max(0.1f, spawnIntervalMin);
        spawnIntervalMax = Mathf.Max(spawnIntervalMin, spawnIntervalMax);
        speedMin = Mathf.Max(0.5f, speedMin);
        speedMax = Mathf.Max(speedMin, speedMax);
        acceleration = Mathf.Max(0.1f, acceleration);
        braking = Mathf.Max(0.1f, braking);
        followDistance = Mathf.Max(1f, followDistance);
        stopMargin = Mathf.Max(0f, stopMargin);
        mergeLookahead = Mathf.Max(1f, mergeLookahead);
        mergeGap = Mathf.Max(1f, mergeGap);
        lateralSpeed = Mathf.Max(0.5f, lateralSpeed);
        returnDelay = Mathf.Max(0f, returnDelay);
        turnExitDistance = Mathf.Max(1f, turnExitDistance);
        turnCurveHandleFactor = Mathf.Clamp(turnCurveHandleFactor, 0.15f, 1.5f);
        turnSafetyMargin = Mathf.Max(0.05f, turnSafetyMargin);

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
}
