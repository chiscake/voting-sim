using System.Collections.Generic;
using UnityEngine;

public partial class TrafficController
{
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
}
