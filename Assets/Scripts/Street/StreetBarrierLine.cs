using System;
using System.Collections.Generic;
using UnityEngine;

namespace VotingSim.Street
{
    public enum BarrierMode
    {
        Fence = 0,
        TrafficCones = 1
    }

    public enum FenceSpanType
    {
        Section = 0,
        Wicket = 1,
        Gate = 2
    }

    public enum FenceHeightMode
    {
        Stepped = 0,
        Flat = 1
    }

    public enum ConePlacementMode
    {
        BySpacing = 0,
        ByCount = 1
    }

    [Serializable]
    public sealed class FenceSegmentData
    {
        public List<FenceSpanType> spans = new List<FenceSpanType> { FenceSpanType.Section };
        public int coneCountOverride;
        public bool coneGap;
    }

    /// <summary>
    /// Authoring component for modular street fences and traffic cone lines.
    /// Editing, snapping, and prefab instantiation are handled by StreetBarrierLineEditor.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StreetBarrierLine : MonoBehaviour
    {
        public const string GeneratedRootName = "__Generated";

        [Header("Mode")]
        [SerializeField] private BarrierMode mode = BarrierMode.Fence;
        [SerializeField] private bool autoRebuild = true;

        [Header("Path Points (Local Space)")]
        [SerializeField] private List<Vector3> points = new List<Vector3>
        {
            Vector3.zero,
            new Vector3(4.80f, 0f, 0f)
        };

        [Header("Prefabs (Auto-assigned from Street/Models if empty)")]
        [SerializeField] private GameObject fencePostPrefab;
        [SerializeField] private GameObject fenceSectionPrefab;
        [SerializeField] private GameObject fenceWicketPrefab;
        [SerializeField] private GameObject fenceGatePrefab;
        [SerializeField] private GameObject trafficConePrefab;

        [Header("Fence Dimensions (Post-to-Post)")]
        [SerializeField, Min(0.2f)] private float sectionWidth = 2.40f;
        [SerializeField, Min(0.2f)] private float wicketWidth = 1.10f;
        [SerializeField, Min(0.2f)] private float gateWidth = 3.60f;

        [Header("Fence Snapping & Layout")]
        [SerializeField, Min(0f)] private float postSnapRadius = 0.75f;
        [SerializeField] private bool snapAngle;
        [SerializeField, Range(5f, 90f)] private float snapAngleStep = 45f;
        [SerializeField] private FenceHeightMode heightMode = FenceHeightMode.Stepped;
        [SerializeField] private List<FenceSegmentData> segments = new List<FenceSegmentData>
        {
            new FenceSegmentData
            {
                spans = new List<FenceSpanType> { FenceSpanType.Section, FenceSpanType.Section }
            }
        };

        [Header("Ground Alignment")]
        [SerializeField] private bool snapToGround = true;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField, Min(0.5f)] private float groundRaycastHeight = 10f;
        [SerializeField, Min(1f)] private float groundRaycastDistance = 40f;

        [Header("Fence Colliders")]
        [SerializeField] private bool addFenceColliders = true;
        [SerializeField] private bool addWicketCollider;

        [Header("Traffic Cones")]
        [SerializeField] private ConePlacementMode conePlacementMode = ConePlacementMode.BySpacing;
        [SerializeField, Min(0.35f)] private float coneSpacing = 1.50f;
        [SerializeField, Min(1)] private int coneCount = 6;
        [SerializeField] private bool randomYaw = true;
        [SerializeField, Range(0f, 0.25f)] private float randomOffset = 0.03f;
        [SerializeField] private int randomSeed = 1337;
        [SerializeField] private bool addConeColliders = true;

        public BarrierMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public bool AutoRebuild
        {
            get => autoRebuild;
            set => autoRebuild = value;
        }

        public List<Vector3> Points => points;
        public List<FenceSegmentData> Segments => segments;

        public GameObject FencePostPrefab
        {
            get => fencePostPrefab;
            set => fencePostPrefab = value;
        }

        public GameObject FenceSectionPrefab
        {
            get => fenceSectionPrefab;
            set => fenceSectionPrefab = value;
        }

        public GameObject FenceWicketPrefab
        {
            get => fenceWicketPrefab;
            set => fenceWicketPrefab = value;
        }

        public GameObject FenceGatePrefab
        {
            get => fenceGatePrefab;
            set => fenceGatePrefab = value;
        }

        public GameObject TrafficConePrefab
        {
            get => trafficConePrefab;
            set => trafficConePrefab = value;
        }

        public float SectionWidth => Mathf.Max(0.2f, sectionWidth);
        public float WicketWidth => Mathf.Max(0.2f, wicketWidth);
        public float GateWidth => Mathf.Max(0.2f, gateWidth);
        public float PostSnapRadius => Mathf.Max(0f, postSnapRadius);
        public bool SnapAngle => snapAngle;
        public float SnapAngleStep => Mathf.Clamp(snapAngleStep, 5f, 90f);
        public FenceHeightMode HeightMode => heightMode;
        public bool SnapToGround => snapToGround;
        public LayerMask GroundLayers => groundLayers;
        public float GroundRaycastHeight => Mathf.Max(0.5f, groundRaycastHeight);
        public float GroundRaycastDistance => Mathf.Max(1f, groundRaycastDistance);
        public bool AddFenceColliders => addFenceColliders;
        public bool AddWicketCollider => addWicketCollider;

        public ConePlacementMode ConePlacementMode => conePlacementMode;
        public float ConeSpacing => Mathf.Max(0.35f, coneSpacing);
        public int ConeCount => Mathf.Max(1, coneCount);
        public bool RandomYaw => randomYaw;
        public float RandomOffset => Mathf.Clamp(randomOffset, 0f, 0.25f);
        public int RandomSeed
        {
            get => randomSeed;
            set => randomSeed = value;
        }

        public bool AddConeColliders => addConeColliders;

        public float GetSpanWidth(FenceSpanType spanType)
        {
            switch (spanType)
            {
                case FenceSpanType.Wicket:
                    return WicketWidth;
                case FenceSpanType.Gate:
                    return GateWidth;
                default:
                    return SectionWidth;
            }
        }

        public float GetSegmentTotalWidth(int segmentIndex)
        {
            EnsureSegmentsMatchPoints();
            if (segmentIndex < 0 || segmentIndex >= segments.Count)
                return 0f;

            float total = 0f;
            List<FenceSpanType> spans = segments[segmentIndex].spans;
            for (int i = 0; i < spans.Count; i++)
                total += GetSpanWidth(spans[i]);
            return total;
        }

        public float GetSegmentHorizontalLength(int segmentIndex)
        {
            if (points == null || segmentIndex < 0 || segmentIndex >= points.Count - 1)
                return 0f;

            Vector3 a = GetWorldPoint(segmentIndex);
            Vector3 b = GetWorldPoint(segmentIndex + 1);
            Vector3 delta = b - a;
            delta.y = 0f;
            return delta.magnitude;
        }

        public int GetEffectiveSegmentConeCount(int segmentIndex)
        {
            if (points == null || segmentIndex < 0 || segmentIndex >= points.Count - 1)
                return 0;

            EnsureSegmentsMatchPoints();
            FenceSegmentData seg = segments[segmentIndex];
            if (seg.coneGap)
                return 0;

            if (seg.coneCountOverride > 0)
                return seg.coneCountOverride;

            float segLen = GetSegmentHorizontalLength(segmentIndex);
            if (segLen < 0.001f)
                return 1;

            if (conePlacementMode == ConePlacementMode.ByCount)
                return ConeCount;

            return Mathf.Max(2, Mathf.FloorToInt((segLen + 0.001f) / ConeSpacing) + 1);
        }

        public float GetTotalPathLength()
        {
            if (points == null || points.Count < 2)
                return 0f;

            float length = 0f;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector3 a = GetWorldPoint(i);
                Vector3 b = GetWorldPoint(i + 1);
                Vector3 delta = b - a;
                delta.y = 0f;
                length += delta.magnitude;
            }
            return length;
        }

        public Vector3 GetWorldPoint(int index)
        {
            return transform.TransformPoint(points[index]);
        }

        public void SetWorldPoint(int index, Vector3 worldPos)
        {
            points[index] = transform.InverseTransformPoint(worldPos);
        }

        public void EnsureValidPoints()
        {
            if (points == null)
                points = new List<Vector3>();

            if (points.Count == 0)
                points.Add(Vector3.zero);

            if (points.Count == 1)
                points.Add(points[0] + new Vector3(SectionWidth, 0f, 0f));

            EnsureSegmentsMatchPoints();
        }

        public void EnsureSegmentsMatchPoints()
        {
            if (segments == null)
                segments = new List<FenceSegmentData>();

            int required = Mathf.Max(0, (points != null ? points.Count : 0) - 1);
            while (segments.Count < required)
            {
                segments.Add(new FenceSegmentData
                {
                    spans = new List<FenceSpanType> { FenceSpanType.Section }
                });
            }

            while (segments.Count > required)
                segments.RemoveAt(segments.Count - 1);

            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i] == null)
                    segments[i] = new FenceSegmentData();
                if (segments[i].spans == null)
                    segments[i].spans = new List<FenceSpanType>();
                if (segments[i].spans.Count == 0)
                    segments[i].spans.Add(FenceSpanType.Section);
            }
        }

        /// <summary>
        /// True when this component lives inside a Prefab Asset on disk rather than a scene.
        /// </summary>
        public bool IsPrefabAsset()
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(this) || UnityEditor.EditorUtility.IsPersistent(gameObject))
                return true;
#endif
            return !gameObject.scene.IsValid();
        }
    }
}
