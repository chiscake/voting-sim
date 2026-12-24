using System;
using UnityEngine;

/// <summary>
/// Bridge between the candidate assembly (VotingSim.Candidates) and the runtime photo
/// system in Assembly-CSharp. ProfilePhotoSession registers the resolver and listens to
/// <see cref="CaptureRequested"/>; candidate UI reads sprites through <see cref="GetSprite"/>.
/// </summary>
public static class CandidatePortraitProvider
{
    /// <summary>Returns the runtime sprite for a candidate, or null to use the fallback portrait.</summary>
    public static Func<CandidateData, Sprite> SpriteResolver { get; set; }

    /// <summary>Raised by ElectionSession whenever a new set of candidates has been selected.</summary>
    public static event Action<System.Collections.Generic.IReadOnlyList<CandidateData>> CaptureRequested;

    /// <summary>Raised after runtime candidate photos were (re)generated or released.</summary>
    public static event Action PortraitsChanged;

    public static Sprite GetSprite(CandidateData candidate)
    {
        if (candidate == null)
            return null;

        Sprite runtime = null;
        Func<CandidateData, Sprite> resolver = SpriteResolver;
        if (resolver != null)
        {
            try
            {
                runtime = resolver(candidate);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        return runtime != null ? runtime : candidate.Portrait;
    }

    public static void RequestCapture(System.Collections.Generic.IReadOnlyList<CandidateData> candidates)
    {
        CaptureRequested?.Invoke(candidates);
    }

    public static void NotifyPortraitsChanged()
    {
        PortraitsChanged?.Invoke();
    }
}
