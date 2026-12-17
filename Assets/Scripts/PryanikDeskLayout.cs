using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Edit-mode layout for wrapped prize packs on the PollingStation desks.
/// Change spacing in the Inspector and use Rebuild — works before Play.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class PryanikDeskLayout : MonoBehaviour
{
    [Header("Prefab")]
    [SerializeField] private GameObject wrappedPrefab;

    [Header("Spacing (meters, center-to-center)")]
    [Tooltip("Distance between pack centers along the desk (short axis of the pack).")]
    [SerializeField] private float spacingAlongDesk = 0.0694f;

    [Tooltip("Distance between pack centers between rows (long axis / front↔back).")]
    [SerializeField] private float spacingBetweenRows = 0.138f;

    [Header("Grid")]
    [SerializeField] private int rows = 3;
    [SerializeField] private int columns = 15;
    [SerializeField] private float depthCenterX = 0.02f;
    [SerializeField] private float surfaceY = 0.76f;
    [SerializeField] private float yawDegrees = 0f;
    [SerializeField] private float yawJitterDegrees = 0.4f;

    [Tooltip("Local Z of each desk center under Prize (two school desks).")]
    [SerializeField] private float[] deskCentersZ = { 0f, 1.21f };

    [Tooltip("Missing column indices on the front row only (taken prizes), one list per desk.")]
    [SerializeField] private FrontRowGaps[] frontGapsPerDesk =
    {
        new FrontRowGaps { columns = new[] { 2, 7, 11 } },
        new FrontRowGaps { columns = new[] { 1, 5, 10, 13 } },
    };

    [Serializable]
    public class FrontRowGaps
    {
        public int[] columns;
    }

    public float SpacingAlongDesk
    {
        get => spacingAlongDesk;
        set => spacingAlongDesk = Mathf.Max(0.01f, value);
    }

    public float SpacingBetweenRows
    {
        get => spacingBetweenRows;
        set => spacingBetweenRows = Mathf.Max(0.01f, value);
    }

    public GameObject WrappedPrefab
    {
        get => wrappedPrefab;
        set => wrappedPrefab = value;
    }

#if UNITY_EDITOR
    private bool _rebuildQueued;

    private void OnValidate()
    {
        spacingAlongDesk = Mathf.Max(0.01f, spacingAlongDesk);
        spacingBetweenRows = Mathf.Max(0.01f, spacingBetweenRows);
        rows = Mathf.Max(1, rows);
        columns = Mathf.Max(1, columns);

        if (!isActiveAndEnabled || wrappedPrefab == null)
            return;
        if (!gameObject.scene.IsValid())
            return;

        // OnValidate must not destroy/create immediately — defer.
        if (_rebuildQueued)
            return;
        _rebuildQueued = true;
        EditorApplication.delayCall += () =>
        {
            _rebuildQueued = false;
            if (this == null || !gameObject.scene.IsValid())
                return;
            if (wrappedPrefab == null)
                return;
            RebuildLayout();
        };
    }
#endif

    [ContextMenu("Rebuild Pryanik Layout")]
    public void RebuildLayout()
    {
        if (wrappedPrefab == null)
        {
            Debug.LogWarning("PryanikDeskLayout: assign Wrapped Prefab first.", this);
            return;
        }

        spacingAlongDesk = Mathf.Max(0.01f, spacingAlongDesk);
        spacingBetweenRows = Mathf.Max(0.01f, spacingBetweenRows);
        rows = Mathf.Max(1, rows);
        columns = Mathf.Max(1, columns);

        ClearChildren();

        float x0 = depthCenterX - 0.5f * (rows - 1) * spacingBetweenRows;
        int index = 0;
        int deskCount = deskCentersZ != null ? deskCentersZ.Length : 0;

        for (int d = 0; d < deskCount; d++)
        {
            float deskZ = deskCentersZ[d];
            float z0 = deskZ - 0.5f * (columns - 1) * spacingAlongDesk;
            int[] gaps = null;
            if (frontGapsPerDesk != null && d < frontGapsPerDesk.Length && frontGapsPerDesk[d] != null)
                gaps = frontGapsPerDesk[d].columns;

            for (int r = 0; r < rows; r++)
            {
                bool front = r == 0;
                float x = x0 + r * spacingBetweenRows;
                for (int c = 0; c < columns; c++)
                {
                    if (front && gaps != null && Array.IndexOf(gaps, c) >= 0)
                        continue;

                    float yaw = yawDegrees + ((c + r) % 3 - 1) * yawJitterDegrees;
                    float z = z0 + c * spacingAlongDesk;
                    SpawnOne(index++, new Vector3(x, surfaceY, z), yaw);
                }
            }
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
        Debug.Log(
            $"PryanikDeskLayout: rebuilt {index} packs " +
            $"(spacing along desk={spacingAlongDesk:F3}, between rows={spacingBetweenRows:F3})",
            this);
    }

    private void SpawnOne(int index, Vector3 localPos, float yaw)
    {
        GameObject inst;
#if UNITY_EDITOR
        if (!Application.isPlaying)
            inst = PrefabUtility.InstantiatePrefab(wrappedPrefab, transform) as GameObject;
        else
            inst = Instantiate(wrappedPrefab, transform);
#else
        inst = Instantiate(wrappedPrefab, transform);
#endif
        if (inst == null)
            return;

        inst.name = "PryanikWrapped_" + index;
        inst.transform.localPosition = localPos;
        inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one;
    }

    private void ClearChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                DestroyImmediate(child);
            else
                Destroy(child);
#else
            Destroy(child);
#endif
        }
    }
}
