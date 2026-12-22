using UnityEngine;

public class PlayerInteractionHandler
{
    private PlayerController owner;
    private Outline currentOutline;
    private LayerMask interactLayerMask; // Маска слоев для луча

    public PlayerInteractionHandler(PlayerController owner)
    {
        this.owner = owner;

        // Создаем маску, которая исключает слой "Player". 
        // Все остальные слои будут проверяться.
        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer != -1)
        {
            interactLayerMask = ~(1 << playerLayer);
        }
        else
        {
            // Если слой Player еще не создан, проверяем всё по умолчанию
            interactLayerMask = Physics.DefaultRaycastLayers;
            Debug.LogWarning("Слой 'Player' не найден в проекте! Луч может попадать в коллайдеры игрока.");
        }
    }

    public void Update()
    {
        HandleInteractions();
        CheckLookAtObject();
    }

    /// <summary>Removes the hover highlight while interaction scanning is suspended (e.g. phone modal open).</summary>
    public void ClearOutline()
    {
        DisableCurrentOutline();
    }

    private void HandleInteractions()
    {
        // Взаимодействие по клавише E (interactAction)
        if (owner.interactAction != null && owner.interactAction.action.WasPressedThisFrame())
        {
            if (owner.mainCamera != null)
            {
                if (TryGetInteractionHit(out RaycastHit hit))
                {
                    // Visual+Colliders wrappers keep IInteractable on the root, collider on Body.
                    IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
                    if (interactable != null)
                    {
                        interactable.Interact(owner);
                    }
                }
            }
        }
    }

    private bool TryGetInteractionHit(out RaycastHit hit)
    {
        hit = new RaycastHit();
        if (owner.mainCamera == null)
            return false;

        Transform cameraTransform = owner.mainCamera.transform;
        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
        RaycastHit[] hits = Physics.RaycastAll(ray, owner.pickUpRange, interactLayerMask);

        float closest = float.PositiveInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            // Skip the player's own colliders (e.g. the capsule that contains the camera).
            if (hits[i].collider.transform.IsChildOf(owner.transform))
                continue;

            if (hits[i].distance < closest)
            {
                closest = hits[i].distance;
                hit = hits[i];
            }
        }

        return closest < float.PositiveInfinity;
    }

    private void CheckLookAtObject()
    {
        if (owner.mainCamera == null) return;

        if (TryGetInteractionHit(out RaycastHit hit))
        {
            // 1. Interactive object (may live on wrapper root above Colliders/Body)
            IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
            if (interactable != null)
            {
                SetPromptText(interactable.GetInteractPrompt());
            }
            else
            {
                // 2. Inventory pickup (F)
                WorldItem worldItem = hit.collider.GetComponentInParent<WorldItem>();
                if (worldItem != null)
                {
                    SetPromptText("[F] Подобрать в инвентарь");
                }
                else
                {
                    SetPromptText("");
                }
            }

            // Prefer the Outline on the IInteractable root (Visual+Colliders wrappers). Falling back to the
            // collider parent chain still supports single-mesh props that keep Outline on the same object.
            Outline hitOutline = null;
            if (interactable is Component interactableComponent)
                hitOutline = interactableComponent.GetComponent<Outline>();
            if (hitOutline == null)
                hitOutline = hit.collider.GetComponentInParent<Outline>();
            if (hitOutline != currentOutline)
            {
                DisableCurrentOutline();
                currentOutline = hitOutline;
                if (currentOutline != null) currentOutline.enabled = true;
            }
        }
        else
        {
            DisableCurrentOutline();
            SetPromptText("");
        }
    }

    private void DisableCurrentOutline()
    {
        if (currentOutline != null)
        {
            currentOutline.enabled = false;
            currentOutline = null;
        }
    }

    private void SetPromptText(string text)
    {
        VsKeyHint hint = owner.InteractionKeyHint;
        if (hint != null)
        {
            if (string.IsNullOrWhiteSpace(text))
                hint.Clear();
            else
                hint.SetPrompt(text, InferDefaultKey(text));

            if (owner.interactionPromptText != null)
                owner.interactionPromptText.text = string.Empty;
            return;
        }

        if (owner.interactionPromptText != null)
            owner.interactionPromptText.text = text;
    }

    private static string InferDefaultKey(string text)
    {
        if (string.IsNullOrEmpty(text))
            return "E";
        if (text.IndexOf("[F]", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return "F";
        if (text.IndexOf("[G]", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return "G";
        return "E";
    }
}
