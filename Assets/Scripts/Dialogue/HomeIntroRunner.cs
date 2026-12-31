using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Home intro scenario: TV news → thoughts → wait until the player reads the phone feed → thoughts.
/// Steps live in code on purpose; extract data-driven sequences once there are 2–3 scenarios.
/// Plays once per playthrough and never after voting.
/// </summary>
public class HomeIntroRunner : MonoBehaviour
{
    private const string PlayedKey = "home_intro";

    [SerializeField] private DialogueDefinition newsDialogue;
    [SerializeField] private DialogueDefinition thoughtsAfterNews;
    [SerializeField] private DialogueDefinition thoughtsGoOut;
    [SerializeField, Min(0f)] private float startDelay = 1f;
    [SerializeField] private UnityEvent onFinished;

    private IEnumerator Start()
    {
        DialogueService service = DialogueService.Ensure();
        if (ElectionPhaseUtility.IsAfterVoting || service.HasPlayedBark(PlayedKey))
            yield break;

        yield return new WaitForSeconds(startDelay);
        yield return PlayToEnd(service, newsDialogue);
        yield return PlayToEnd(service, thoughtsAfterNews);
        service.MarkBarkPlayed(PlayedKey);

        PlayerController player = PlayerFocusGate.ResolvePlayer();
        PhoneUIController phone = player != null ? player.GetComponent<PhoneUIController>() : null;
        if (phone != null)
        {
            yield return new WaitUntil(() => IsReadingFeed(phone));
            yield return new WaitWhile(() => IsReadingFeed(phone));
        }

        service.PlayNonBlocking(thoughtsGoOut);
        onFinished?.Invoke();
    }

    private static bool IsReadingFeed(PhoneUIController phone) =>
        phone.IsVisible && phone.ActiveScreen == PhoneScreenId.BrowserFeed;

    private static IEnumerator PlayToEnd(DialogueService service, DialogueDefinition definition)
    {
        // Play is rejected while the player is paused; retry until it actually runs.
        while (definition != null)
        {
            DialoguePlayHandle handle = service.Play(definition);
            yield return handle;
            if (!handle.WasCancelled)
                yield break;
            yield return null;
        }
    }
}
