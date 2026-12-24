using UnityEngine;

/// <summary>
/// Marks a runtime instance of an inventory item shown in the player's hand (added by PlayerInventoryHandler).
/// Keeps the item and all its children, including World Space UI canvases created at runtime by
/// BallotSheetView / PassportDataPage, on the HeldItem layer. The "HeldItemStencil" renderer features draw that
/// layer into stencil bit 1 before transparent objects, so QuickOutline of world interactables is not drawn
/// over held items. Only the layer changes: physics, raycasts and camera culling are unaffected.
/// </summary>
[DisallowMultipleComponent]
public class HeldItemLayer : MonoBehaviour
{
    public const string LayerName = "HeldItem";

    private int heldLayer = -1;
    private bool missingLayerReported;

    private void OnEnable()
    {
        heldLayer = LayerMask.NameToLayer(LayerName);
        ApplyLayer();
    }

    // Canvases and rows of the ballot / passport pages are built at runtime, so keep re-applying the layer.
    private void LateUpdate()
    {
        ApplyLayer();
    }

    private void ApplyLayer()
    {
        if (heldLayer < 0)
        {
            if (!missingLayerReported)
            {
                missingLayerReported = true;
                Debug.LogWarning($"HeldItemLayer: layer '{LayerName}' is not defined in Tags and Layers.", this);
            }
            return;
        }

        SetLayerRecursive(transform);
    }

    private void SetLayerRecursive(Transform current)
    {
        if (current.gameObject.layer != heldLayer)
            current.gameObject.layer = heldLayer;

        for (int i = 0; i < current.childCount; i++)
            SetLayerRecursive(current.GetChild(i));
    }
}
