using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Marks a scene object as a target for one quest step. Multiple objects may share
/// the same ID; interacting with any matching object can complete the current step.
///
/// Waypoint children are authored on the floor/surface. The manager raises those
/// points by its configured waist-height offset before building the curved route.
/// Navigation Point is the exact end point of the line and should be placed near
/// the object at the desired visual height. If omitted, the target root position
/// plus the manager's fallback target-height offset is used.
/// </summary>
[DisallowMultipleComponent]
public sealed class QuestTarget : MonoBehaviour
{
    [Header("Quest")]
    [SerializeField, Min(1)] private int questId = 1;
    [SerializeField] private QuestInteractionTrigger completionTriggers =
        QuestInteractionTrigger.Primary | QuestInteractionTrigger.Pickup;

    [Header("Navigation")]
    [SerializeField] private Transform navigationPoint;
    [SerializeField] private Transform waypointsRoot;

    [Header("Highlight")]
    [Tooltip("Optional visual root to outline when the target has no Renderer under this object (e.g. a collider-only door).")]
    [SerializeField] private Transform highlightRoot;

    private Outline[] _outlines;
    private bool _isQuestHighlighted;
    private bool _waypointsLookupPerformed;

    private static readonly HashSet<Outline> HighlightedOutlines = new HashSet<Outline>();

    public int QuestId => questId;
    public Transform NavigationPoint => navigationPoint;
    public bool IsQuestHighlighted => _isQuestHighlighted;

    /// <summary>Configures a QuestTarget that was added at runtime, before it is enabled.</summary>
    public void ConfigureRuntime(
        int id,
        QuestInteractionTrigger triggers,
        Transform navigation,
        Transform waypoints = null)
    {
        questId = Mathf.Max(1, id);
        completionTriggers = triggers;
        navigationPoint = navigation;
        waypointsRoot = waypoints;
        _waypointsLookupPerformed = waypointsRoot != null;
    }

    /// <summary>Assigns a separate visual root whose renderers represent this target for outlining.</summary>
    public void SetHighlightRoot(Transform root)
    {
        highlightRoot = root;
        if (_outlines != null)
        {
            for (int i = 0; i < _outlines.Length; i++)
            {
                if (_outlines[i] != null)
                    HighlightedOutlines.Remove(_outlines[i]);
            }
        }
        _outlines = null;
    }

    public bool ShouldCompleteOn(QuestInteractionTrigger trigger)
    {
        return (completionTriggers & trigger) != 0;
    }

    /// <summary>Returns the exact world-space endpoint for the navigation line.</summary>
    public Vector3 GetNavigationEndPoint(float fallbackHeightOffset)
    {
        return navigationPoint != null
            ? navigationPoint.position
            : transform.position + Vector3.up * fallbackHeightOffset;
    }

    /// <summary>
    /// Adds waypoint positions in their authored order. Waypoints are surface-level
    /// anchors and are raised by heightOffset to keep the route around waist height.
    /// </summary>
    public void AppendWaypoints(List<Vector3> destination, float heightOffset)
    {
        AppendWaypoints(destination, heightOffset, false, Vector3.zero, Vector3.zero);
    }

    /// <summary>
    /// Adds only the waypoints that are still ahead of the player on the route. A waypoint farther
    /// from the goal than the player is treated as passed and dropped; if the player retreats behind
    /// that waypoint, it is included again automatically.
    /// </summary>
    public void AppendWaypoints(List<Vector3> destination, float heightOffset, Vector3 playerPosition, Vector3 goal)
    {
        AppendWaypoints(destination, heightOffset, true, playerPosition, goal);
    }

    private void AppendWaypoints(
        List<Vector3> destination,
        float heightOffset,
        bool skipPassed,
        Vector3 playerPosition,
        Vector3 goal)
    {
        if (destination == null)
            return;

        Transform root = ResolveWaypointsRoot();
        if (root == null)
            return;

        float playerDistanceToGoalSq = skipPassed ? (playerPosition - goal).sqrMagnitude : 0f;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform waypoint = root.GetChild(i);
            if (waypoint == null || !waypoint.gameObject.activeInHierarchy)
                continue;

            Vector3 point = waypoint.position + Vector3.up * heightOffset;
            if (skipPassed && (point - goal).sqrMagnitude >= playerDistanceToGoalSq)
                continue;

            destination.Add(point);
        }
    }

    /// <summary>Enables or disables persistent quest highlighting for this target.</summary>
    public void SetQuestHighlighted(bool highlighted)
    {
        EnsureOutlines(highlighted);
        _isQuestHighlighted = highlighted;

        if (_outlines == null)
            return;

        for (int i = 0; i < _outlines.Length; i++)
        {
            Outline outline = _outlines[i];
            if (outline == null)
                continue;

            // Keep the persistent quest contour depth-tested so walls and other objects hide it.
            if (outline.OutlineMode != Outline.Mode.OutlineVisible)
                outline.OutlineMode = Outline.Mode.OutlineVisible;
            outline.SetDepthOccluded(true);

            if (highlighted)
            {
                HighlightedOutlines.Add(outline);
                outline.enabled = true;
            }
            else
            {
                HighlightedOutlines.Remove(outline);
                outline.enabled = false;
            }
        }
    }

    /// <summary>
    /// PlayerInteractionHandler uses this to avoid turning off an outline that is
    /// currently being kept visible by the quest guide.
    /// </summary>
    public static bool IsQuestHighlightedOutline(Outline outline)
    {
        return outline != null && HighlightedOutlines.Contains(outline);
    }

    private void OnEnable()
    {
        QuestGuideManager.RegisterSceneTarget(this);
    }

    private Transform ResolveWaypointsRoot()
    {
        if (waypointsRoot != null || _waypointsLookupPerformed)
            return waypointsRoot;

        _waypointsLookupPerformed = true;
        Transform[] descendants = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            if (descendants[i] != transform && descendants[i].name == "Waypoints")
            {
                waypointsRoot = descendants[i];
                break;
            }
        }

        return waypointsRoot;
    }

    private void EnsureOutlines(bool createIfMissing)
    {
        if (_outlines != null && _outlines.Length > 0)
            return;

        var outlines = new List<Outline>();
        CollectOutlines(transform, outlines);
        if (highlightRoot != null && highlightRoot != transform && !highlightRoot.IsChildOf(transform))
            CollectOutlines(highlightRoot, outlines);

        if (outlines.Count == 0 && createIfMissing)
        {
            Transform visualRoot = ResolveVisualRoot();
            if (visualRoot != null)
            {
                // The project's QuickOutline component is reused. Adding it to the visual root
                // makes one outline cover all renderers below that object.
                Outline outline = visualRoot.GetComponent<Outline>();
                if (outline == null)
                    outline = visualRoot.gameObject.AddComponent<Outline>();
                if (outline != null)
                    outlines.Add(outline);
            }
        }

        if (outlines.Count > 0)
        {
            _outlines = outlines.ToArray();
            return;
        }

        if (createIfMissing)
            Debug.LogWarning($"QuestTarget '{name}' has no Renderer and cannot be highlighted.", this);
    }

    private static void CollectOutlines(Transform root, List<Outline> destination)
    {
        Outline[] found = root.GetComponentsInChildren<Outline>(true);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null && !destination.Contains(found[i]))
                destination.Add(found[i]);
        }
    }

    private Transform ResolveVisualRoot()
    {
        if (highlightRoot != null)
            return highlightRoot;

        if (GetComponentsInChildren<Renderer>(true).Length > 0)
            return transform;

        return null;
    }

    private void OnDisable()
    {
        QuestGuideManager.UnregisterSceneTarget(this);
        if (_isQuestHighlighted)
            SetQuestHighlighted(false);
    }

    private void OnDestroy()
    {
        if (_outlines == null)
            return;

        for (int i = 0; i < _outlines.Length; i++)
            HighlightedOutlines.Remove(_outlines[i]);
    }
}

/// <summary>Which successful player action is allowed to complete a QuestTarget.</summary>
[System.Flags]
public enum QuestInteractionTrigger
{
    None = 0,
    Primary = 1 << 0,
    Secondary = 1 << 1,
    Pickup = 1 << 2
}
