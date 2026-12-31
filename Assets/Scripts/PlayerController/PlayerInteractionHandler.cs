using UnityEngine;

public class PlayerInteractionHandler
{
    private PlayerController owner;
    private Outline currentOutline;
    private LayerMask interactLayerMask; // Маска слоев для луча
    private VsKeyHint secondaryKeyHint;  // Вторая плашка подсказки (для второстепенного действия на F)

    private const string PickUpPrompt = "[E] Подобрать в инвентарь";
    private const float SecondaryHintGap = 8f;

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
        // Scripted locks (voting booth, cutscenes) and the phone modal suspend interactions as well
        // as movement/look.
        if (owner.isDrawingMode || owner.isPaused)
        {
            ClearOutline();
            return;
        }

        HandleInteractions();
        CheckLookAtObject();
    }

    /// <summary>Removes the hover highlight while interaction scanning is suspended (e.g. phone modal open).</summary>
    public void ClearOutline()
    {
        DisableCurrentOutline();
    }

    /// <summary>Drops the hover highlight and both key hints (blocking dialogue).</summary>
    public void ClearPrompts()
    {
        DisableCurrentOutline();
        SetPromptText("", "");
    }

    private void HandleInteractions()
    {
        // Основное действие по клавише E (interactAction): взаимодействие с объектом или подбор предмета.
        if (owner.interactAction != null && owner.interactAction.action.WasPressedThisFrame())
        {
            if (TryGetInteractionHit(out RaycastHit hit))
            {
                IInteractable interactable = GetPrimaryInteractable(hit.collider);
                if (interactable != null)
                {
                    QuestTarget questTarget = hit.collider.GetComponentInParent<QuestTarget>();
                    int questId = questTarget != null ? questTarget.QuestId : 0;
                    bool isActionAvailable = interactable is not IQuestInteractionGate gate ||
                        gate.CanCompleteQuestInteraction(QuestInteractionTrigger.Primary);
                    bool shouldCompleteQuest = questId > 0 &&
                        questTarget.ShouldCompleteOn(QuestInteractionTrigger.Primary) &&
                        isActionAvailable &&
                        !string.IsNullOrWhiteSpace(interactable.GetInteractPrompt());

                    // Complete before Interact: a door may immediately start loading another scene.
                    if (shouldCompleteQuest)
                        QuestGuideManager.NotifyTargetInteraction(questId);

                    interactable.Interact(owner);
                }
                else
                {
                    WorldItem worldItem = hit.collider.GetComponentInParent<WorldItem>();
                    QuestTarget questTarget = hit.collider.GetComponentInParent<QuestTarget>();
                    int questId = questTarget != null ? questTarget.QuestId : 0;
                    bool shouldCompleteQuest = questId > 0 &&
                        questTarget.ShouldCompleteOn(QuestInteractionTrigger.Pickup);

                    if (worldItem != null && owner.InventoryHandler != null &&
                        owner.InventoryHandler.TryPickUp(worldItem) && shouldCompleteQuest)
                    {
                        QuestGuideManager.NotifyTargetInteraction(questId);
                    }
                }
            }
        }

        // Второстепенное действие по клавише F (pickAction), например открыть/закрыть паспорт.
        if (owner.pickAction != null && owner.pickAction.action.WasPressedThisFrame())
        {
            if (TryGetInteractionHit(out RaycastHit hit))
            {
                ISecondaryInteractable secondary = GetSecondaryInteractable(hit.collider);
                if (secondary != null && secondary.CanSecondaryInteract(owner))
                {
                    QuestTarget questTarget = hit.collider.GetComponentInParent<QuestTarget>();
                    int questId = questTarget != null ? questTarget.QuestId : 0;
                    bool shouldCompleteQuest = questId > 0 &&
                        questTarget.ShouldCompleteOn(QuestInteractionTrigger.Secondary);

                    secondary.SecondaryInteract(owner);
                    if (shouldCompleteQuest)
                        QuestGuideManager.NotifyTargetInteraction(questId);
                }
            }
        }
    }

    /// <summary>
    /// Closest hit along the camera ray within pickUpRange, skipping the player's own colliders.
    /// Shared by hover prompts, the primary action (E) and the secondary action (F).
    /// </summary>
    public bool TryGetInteractionHit(out RaycastHit hit)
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

    /// <summary>Primary (E) interactable on the hit, or null when there is none or it is unavailable right now.</summary>
    private IInteractable GetPrimaryInteractable(Collider collider)
    {
        // Visual+Colliders wrappers keep IInteractable on the root, collider on Body.
        IInteractable interactable = collider.GetComponentInParent<IInteractable>();
        if (interactable is SitInteractable seat && IsSeatUnavailable(seat))
            return null;
        return interactable;
    }

    private ISecondaryInteractable GetSecondaryInteractable(Collider collider)
    {
        return collider.GetComponentInParent<ISecondaryInteractable>();
    }

    /// <summary>
    /// A seat cannot be used again while the player is seated (stand up with Space), and a seat
    /// occupied by another player is unavailable as well.
    /// </summary>
    private bool IsSeatUnavailable(SitInteractable seat)
    {
        PlayerSitHandler sitHandler = owner.SitHandler;
        if (sitHandler != null && sitHandler.IsSitting)
            return true;
        return PlayerSitHandler.IsAnyPlayerSittingOn(seat);
    }

    private void CheckLookAtObject()
    {
        if (owner.mainCamera == null) return;

        if (!TryGetInteractionHit(out RaycastHit hit))
        {
            DisableCurrentOutline();
            SetPromptText("", "");
            return;
        }

        IInteractable interactable = GetPrimaryInteractable(hit.collider);
        WorldItem worldItem = hit.collider.GetComponentInParent<WorldItem>();
        ISecondaryInteractable secondary = GetSecondaryInteractable(hit.collider);

        string primaryPrompt = "";
        if (interactable != null)
        {
            primaryPrompt = interactable.GetInteractPrompt();
        }
        else if (worldItem != null && worldItem.itemData != null)
        {
            primaryPrompt = PickUpPrompt;
        }

        string secondaryPrompt = "";
        if (secondary != null && secondary.CanSecondaryInteract(owner))
            secondaryPrompt = secondary.GetSecondaryPrompt();

        SetPromptText(primaryPrompt, secondaryPrompt);

        bool hasAction = !string.IsNullOrWhiteSpace(primaryPrompt) || !string.IsNullOrWhiteSpace(secondaryPrompt);
        bool isPickup = interactable == null && worldItem != null;
        if (!hasAction && !isPickup)
        {
            DisableCurrentOutline();
            return;
        }

        // Prefer the Outline on the IInteractable root (Visual+Colliders wrappers). Falling back to the
        // collider parent chain still supports single-mesh props that keep Outline on the same object.
        Outline hitOutline = null;
        if (interactable is Component interactableComponent)
            hitOutline = interactableComponent.GetComponent<Outline>();
        if (hitOutline == null && secondary is Component secondaryComponent)
            hitOutline = secondaryComponent.GetComponent<Outline>();
        if (hitOutline == null && worldItem != null)
            hitOutline = worldItem.GetComponent<Outline>();
        if (hitOutline == null)
            hitOutline = hit.collider.GetComponentInParent<Outline>();
        if (hitOutline != currentOutline)
        {
            DisableCurrentOutline();
            currentOutline = hitOutline;
            if (currentOutline != null) currentOutline.enabled = true;
        }
    }

    private void DisableCurrentOutline()
    {
        if (currentOutline != null)
        {
            if (!QuestTarget.IsQuestHighlightedOutline(currentOutline))
                currentOutline.enabled = false;
            currentOutline = null;
        }
    }

    /// <summary>Shows the primary prompt and, below it, the secondary (F) prompt when there is one.</summary>
    private void SetPromptText(string primary, string secondary)
    {
        bool hasPrimary = !string.IsNullOrWhiteSpace(primary);
        bool hasSecondary = !string.IsNullOrWhiteSpace(secondary);

        VsKeyHint hint = owner.InteractionKeyHint;
        if (hint != null)
        {
            if (hasPrimary)
                hint.SetPrompt(primary, InferDefaultKey(primary));
            else
                hint.Clear();

            VsKeyHint second = GetSecondaryKeyHint(hasSecondary);
            if (second != null)
            {
                if (hasSecondary)
                {
                    second.SetPrompt(secondary, InferDefaultKey(secondary));
                    PlaceSecondaryKeyHint(hint, second);
                }
                else
                {
                    second.Clear();
                }
            }

            if (owner.interactionPromptText != null)
                owner.interactionPromptText.text = string.Empty;
            return;
        }

        if (owner.interactionPromptText != null)
        {
            if (hasPrimary && hasSecondary)
                owner.interactionPromptText.text = primary + "\n" + secondary;
            else if (hasPrimary)
                owner.interactionPromptText.text = primary;
            else
                owner.interactionPromptText.text = hasSecondary ? secondary : "";
        }
    }

    /// <summary>Lazily clones the primary KeyHint pill so the secondary prompt uses the same style.</summary>
    private VsKeyHint GetSecondaryKeyHint(bool create)
    {
        if (secondaryKeyHint != null || !create)
            return secondaryKeyHint;

        VsKeyHint primary = owner.InteractionKeyHint;
        GameObject clone = Object.Instantiate(primary.gameObject, primary.transform.parent);
        clone.name = primary.gameObject.name + "_Secondary";
        secondaryKeyHint = clone.GetComponent<VsKeyHint>();
        if (secondaryKeyHint != null)
            secondaryKeyHint.Clear();
        return secondaryKeyHint;
    }

    private static void PlaceSecondaryKeyHint(VsKeyHint primary, VsKeyHint secondary)
    {
        RectTransform primaryRect = primary.transform as RectTransform;
        RectTransform secondaryRect = secondary.transform as RectTransform;
        if (primaryRect == null || secondaryRect == null)
            return;

        // Make sure ContentSizeFitter widths are up to date before aligning the pills.
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(primaryRect);
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(secondaryRect);

        secondaryRect.anchorMin = primaryRect.anchorMin;
        secondaryRect.anchorMax = primaryRect.anchorMax;
        secondaryRect.pivot = primaryRect.pivot;

        float height = Mathf.Max(primaryRect.rect.height, secondaryRect.rect.height);
        // Line the left edges up (the pills grow to the right with their content).
        float primaryLeft = primaryRect.anchoredPosition.x - primaryRect.pivot.x * primaryRect.rect.width;
        float x = primaryLeft + secondaryRect.pivot.x * secondaryRect.rect.width;
        float y = primaryRect.anchoredPosition.y - height - SecondaryHintGap;
        secondaryRect.anchoredPosition = new Vector2(x, y);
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
