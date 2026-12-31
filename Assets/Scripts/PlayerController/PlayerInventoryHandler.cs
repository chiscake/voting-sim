using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class PlayerInventoryHandler
{
    private PlayerController owner;
    private InventorySlot[] inventory;
    private int selectedSlotIndex = -1; // -1 означает, что руки пусты
    public int SelectedSlotIndex => selectedSlotIndex;

    private Transform inventorySlotsParent;
    private List<GameObject> spawnedSlots = new List<GameObject>();

    private GameObject currentHandItemModel;       // Текущая 3D модель в руке
    private HandItemAction currentHandItemAction;  // Компонент действия предмета в руке

    // Hand models are built once per slot and then only shown/hidden, so switching slots never
    // re-instantiates a prefab (the passport rebuilds its page canvases and TMP fonts on every Instantiate).
    private GameObject[] handModels;
    private ItemData[] handModelItems;

    // Mouse wheel slot cycling.
    private const float ScrollStepThreshold = 0.5f;
    private const float ScrollStepCooldown = 0.08f;
    private float scrollAccumulator;
    private float lastScrollStepTime = -1f;

    public class InventorySlot
    {
        public ItemData itemData;
        public bool IsEmpty => itemData == null;
    }

    public PlayerInventoryHandler(PlayerController owner)
    {
        this.owner = owner;

        Transform panel = FindOwnInventoryPanel();
        if (panel != null)
        {
            inventorySlotsParent = panel;
        }

        // Only hotbar slot children count (the panel may also hold decorative HUD children).
        var slotChildren = new List<GameObject>();
        if (inventorySlotsParent != null)
        {
            foreach (Transform child in inventorySlotsParent)
            {
                if (child.GetComponent<VsHotbarSlot>() != null || child.Find("ItemIcon") != null)
                    slotChildren.Add(child.gameObject);
            }
        }

        int slotCount = inventorySlotsParent != null ? slotChildren.Count : 3;
        owner.inventorySize = slotCount;

        inventory = new InventorySlot[slotCount];
        for (int i = 0; i < slotCount; i++)
        {
            inventory[i] = new InventorySlot();
        }

        spawnedSlots.Clear();
        spawnedSlots.AddRange(slotChildren);

        handModels = new GameObject[slotCount];
        handModelItems = new ItemData[slotCount];

        RestoreCarriedInventory();
        UpdateUI();
        UpdateHandItemVisual();
    }

    /// <summary>
    /// Finds the InventoryPanel that belongs to this player's own HUD (PlayerHUD is nested in Player.prefab).
    /// A global GameObject.Find("InventoryPanel") can return a stray duplicate HUD placed in the scene
    /// (PollingStation has a second PlayerHUD instance named "Canvas"), which left the visible slots stale.
    /// Stray duplicate HUD canvases are disabled so they cannot draw outdated slots over the real HUD.
    /// </summary>
    private Transform FindOwnInventoryPanel()
    {
        Transform own = null;
        foreach (Transform t in owner.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "InventoryPanel")
            {
                own = t;
                break;
            }
        }

        foreach (RectTransform rt in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include))
        {
            if (rt == null || rt.name != "InventoryPanel" || rt == own)
                continue;
            if (rt.GetComponentInParent<PlayerController>(true) != null)
                continue;

            Canvas canvas = rt.GetComponentInParent<Canvas>(true);
            GameObject stray = canvas != null ? canvas.gameObject : rt.gameObject;
            if (stray.activeSelf)
            {
                stray.SetActive(false);
                Debug.Log($"PlayerInventoryHandler: disabled duplicate HUD '{stray.name}' that is not part of the player.", stray);
            }
        }

        if (own != null)
            return own;

        GameObject fallback = GameObject.Find("InventoryPanel");
        return fallback != null ? fallback.transform : null;
    }

    private void RestoreCarriedInventory()
    {
        PlayerData data = PlayerData.Instance != null
            ? PlayerData.Instance
            : Object.FindAnyObjectByType<PlayerData>();
        if (data == null || !data.TryGetCarriedInventory(out ItemData[] items, out int selectedSlot))
            return;

        int count = Mathf.Min(inventory.Length, items.Length);
        for (int i = 0; i < count; i++)
            inventory[i].itemData = items[i];

        selectedSlotIndex = selectedSlot >= 0 && selectedSlot < inventory.Length && !inventory[selectedSlot].IsEmpty
            ? selectedSlot
            : -1;
    }

    private void SaveCarriedInventory()
    {
        if (inventory == null)
            return;

        PlayerData data = PlayerData.Instance != null
            ? PlayerData.Instance
            : PlayerData.EnsureExists();
        if (data == null)
            return;

        ItemData[] items = new ItemData[inventory.Length];
        for (int i = 0; i < inventory.Length; i++)
            items[i] = inventory[i].itemData;

        data.SetCarriedInventory(items, selectedSlotIndex);
    }

    /// <summary>Shows or hides the player's own inventory hotbar (e.g. while the phone/pause modal is open).</summary>
    public void SetHudVisible(bool visible)
    {
        if (inventorySlotsParent == null)
            return;

        GameObject panel = inventorySlotsParent.gameObject;
        if (panel.activeSelf != visible)
            panel.SetActive(visible);
    }

    public void Update()
    {
        // 1. Цифровые клавиши для выбора слотов (1-9)
        if (Keyboard.current != null)
        {
            for (int i = 0; i < Mathf.Min(inventory.Length, 9); i++)
            {
                Key digitKey = Key.Digit1 + i;
                if (Keyboard.current[digitKey].wasPressedThisFrame)
                {
                    ChangeSelectedSlot(i);
                    break;
                }
            }
        }

        // 1b. Колёсико мыши для переключения слотов
        HandleScrollSelection();

        // 2. Действие "Освободить руки" (FreeHands)
        if (owner.freeHandsAction != null && owner.freeHandsAction.action.WasPressedThisFrame())
        {
            FreeHands();
        }

        // 3. Клавиша F (pickAction) теперь второстепенное действие: её обрабатывает PlayerInteractionHandler.
        //    Подбор предметов выполняется по E (interactAction) там же.

        // 4. Выброс предмета из выбранного слота по G (dropAction)
        if (owner.dropAction != null && owner.dropAction.action.WasPressedThisFrame())
        {
            DropFromInventory();
        }

        // 5. Использование предмета в руке (useAction)
        if (owner.useAction != null && owner.useAction.action.WasPressedThisFrame())
        {
            if (currentHandItemAction != null)
            {
                currentHandItemAction.Use(owner);
            }
        }
    }

    /// <summary>
    /// Cycles the selected slot with the mouse wheel: wheel down selects the next slot, wheel up the previous,
    /// wrapping around. With empty hands (-1) wheel down selects the first slot and wheel up the last one.
    /// PlayerController.Update does not call this while paused or in a modal/drawing mode; additionally the
    /// wheel is ignored while the cursor is unlocked.
    /// </summary>
    private void HandleScrollSelection()
    {
        if (Mouse.current == null || inventory.Length == 0)
            return;
        if (Cursor.lockState != CursorLockMode.Locked)
            return;

        float delta = Mouse.current.scroll.ReadValue().y;
        if (Mathf.Approximately(delta, 0f))
            return;

        // Reverse direction starts a fresh accumulation (touchpads emit many small deltas).
        if (scrollAccumulator != 0f && Mathf.Sign(delta) != Mathf.Sign(scrollAccumulator))
            scrollAccumulator = 0f;
        scrollAccumulator += delta;

        if (Mathf.Abs(scrollAccumulator) < ScrollStepThreshold)
            return;

        float now = Time.unscaledTime;
        if (lastScrollStepTime >= 0f && now - lastScrollStepTime < ScrollStepCooldown)
        {
            scrollAccumulator = 0f;
            return;
        }

        int direction = scrollAccumulator < 0f ? 1 : -1; // wheel down -> next slot
        scrollAccumulator = 0f;
        lastScrollStepTime = now;

        int count = inventory.Length;
        int next;
        if (selectedSlotIndex < 0 || selectedSlotIndex >= count)
            next = direction > 0 ? 0 : count - 1;
        else
            next = (selectedSlotIndex + direction + count) % count;

        ChangeSelectedSlot(next);
    }

    public string GetHandItemPrompt()
    {
        return currentHandItemAction != null ? currentHandItemAction.GetUsePrompt() : "";
    }

    /// <summary>True when a slot is selected and holds an item.</summary>
    public bool HasSelectedOccupiedSlot()
    {
        return selectedSlotIndex >= 0
            && selectedSlotIndex < inventory.Length
            && !inventory[selectedSlotIndex].IsEmpty;
    }

    /// <summary>Inspectable action of the item in the hand, or null when the held item is not inspectable.</summary>
    public InspectableHandItem GetCurrentInspectableHandItem()
    {
        return currentHandItemAction as InspectableHandItem;
    }

    /// <summary>Item currently in the selected (held) slot, or null when the hands are empty.</summary>
    public ItemData GetSelectedItemData()
    {
        if (selectedSlotIndex < 0 || selectedSlotIndex >= inventory.Length)
            return null;
        return inventory[selectedSlotIndex].itemData;
    }

    /// <summary>True when at least one inventory slot is empty.</summary>
    public bool HasFreeSlot
    {
        get
        {
            for (int i = 0; i < inventory.Length; i++)
            {
                if (inventory[i].IsEmpty)
                    return true;
            }
            return false;
        }
    }

    /// <summary>True when the given item asset is stored in any inventory slot.</summary>
    public bool HasItem(ItemData item)
    {
        if (item == null)
            return false;

        for (int i = 0; i < inventory.Length; i++)
        {
            if (inventory[i].itemData == item)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Removes the first slot holding the given item asset. Keeps the selected slot index; when that
    /// slot becomes empty the hand model is cleared by UpdateHandItemVisual.
    /// </summary>
    public bool TryRemoveItem(ItemData item)
    {
        if (item == null)
            return false;

        for (int i = 0; i < inventory.Length; i++)
        {
            if (inventory[i].itemData != item)
                continue;

            inventory[i].itemData = null;
            UpdateUI();
            UpdateHandItemVisual();
            SaveCarriedInventory();
            owner.RefreshHudHotkeys();
            return true;
        }
        return false;
    }

    public bool TryAddItemAtSlot(ItemData item, int preferredSlot)
    {
        if (item == null)
            return false;

        if (preferredSlot >= 0 && preferredSlot < inventory.Length && inventory[preferredSlot].IsEmpty)
        {
            inventory[preferredSlot].itemData = item;
            UpdateUI();
            ChangeSelectedSlot(preferredSlot);
            return true;
        }

        return TryAddItem(item);
    }

    public bool TryAddItem(ItemData item)
    {
        int emptySlot = -1;
        for (int i = 0; i < inventory.Length; i++)
        {
            if (inventory[i].IsEmpty)
            {
                emptySlot = i;
                break;
            }
        }

        if (emptySlot != -1)
        {
            inventory[emptySlot].itemData = item;
            UpdateUI();

            // Автоматически выбираем этот слот — предмет сразу берется в руку
            ChangeSelectedSlot(emptySlot);
            return true;
        }

        Debug.Log("Инвентарь полон!");
        return false;
    }

    public void ChangeSelectedSlot(int index)
    {
        if (index < 0 || index >= inventory.Length) return;

        selectedSlotIndex = index;
        UpdateUI();
        UpdateHandItemVisual();
        SaveCarriedInventory();
        owner.RefreshHudHotkeys();
    }

    /// <summary>
    /// Сбрасывает выбор слота — руки становятся пустыми
    /// </summary>
    public void FreeHands()
    {
        selectedSlotIndex = -1;
        UpdateUI();
        UpdateHandItemVisual();
        SaveCarriedInventory();
        owner.RefreshHudHotkeys();
        Debug.Log("Руки освобождены.");
    }

    private void UpdateHandItemVisual()
    {
        currentHandItemModel = null;
        currentHandItemAction = null;

        SyncHandModelCache();

        // Show only the model of the selected slot; the others stay cached but inactive.
        for (int i = 0; i < handModels.Length; i++)
        {
            GameObject model = handModels[i];
            if (model == null)
                continue;

            bool show = i == selectedSlotIndex && !inventory[i].IsEmpty;
            if (model.activeSelf != show)
                model.SetActive(show);
        }

        if (selectedSlotIndex < 0 || selectedSlotIndex >= inventory.Length) return;
        if (inventory[selectedSlotIndex].IsEmpty) return;

        currentHandItemModel = handModels[selectedSlotIndex];
        if (currentHandItemModel != null)
            currentHandItemAction = currentHandItemModel.GetComponentInChildren<HandItemAction>(true);
    }

    /// <summary>
    /// Keeps one prepared hand model per occupied slot. Models are created when an item enters the slot
    /// (pick-up / scene restore) and destroyed only when the slot's item changes or is removed, so selecting
    /// a slot only toggles visibility. Heavy per-instance setup (passport page canvases, TMP font atlases,
    /// ballot sheet) therefore runs once per item instead of on every slot activation.
    /// </summary>
    private void SyncHandModelCache()
    {
        if (handModels == null || handModels.Length != inventory.Length)
        {
            handModels = new GameObject[inventory.Length];
            handModelItems = new ItemData[inventory.Length];
        }

        for (int i = 0; i < inventory.Length; i++)
        {
            ItemData item = inventory[i].IsEmpty ? null : inventory[i].itemData;
            if (handModels[i] != null && handModelItems[i] == item)
                continue;

            if (handModels[i] != null)
                Object.Destroy(handModels[i]);
            handModels[i] = null;
            handModelItems[i] = item;

            if (item != null)
                handModels[i] = CreateHandModel(item);
        }
    }

    private GameObject CreateHandModel(ItemData item)
    {
        if (owner.handSocket == null) return null;

        bool fromWorldPrefab = item.prefabInHand == null;
        GameObject handPrefab = fromWorldPrefab ? item.itemPrefab : item.prefabInHand;
        if (handPrefab == null) return null;

        // Instantiated active in the hand socket so Awake/OnEnable of the item scripts (passport page
        // canvases, TMP fonts, ballot sheet) run now, when the item enters the slot, not on slot selection.
        // UpdateHandItemVisual hides it right afterwards unless this slot is the selected one.
        GameObject model = Object.Instantiate(handPrefab, owner.handSocket);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        // Held items go to the HeldItem layer so QuickOutline of world interactables never draws over them.
        if (model.GetComponent<HeldItemLayer>() == null)
            model.AddComponent<HeldItemLayer>();

        if (fromWorldPrefab)
            PrepareWorldPrefabForHand(model);

        HandItemAction action = model.GetComponentInChildren<HandItemAction>(true);
        if (fromWorldPrefab && action != null && !action.enabled)
        {
            // На мировом префабе HandItemAction выключен; в руке включаем и сразу ставим позу руки.
            action.enabled = true;
            if (action is InspectableHandItem inspectable)
                inspectable.ApplyHandPoseForHand();
        }

        return model;
    }

    /// <summary>
    /// Turns an instance of a world item prefab (itemPrefab) into a hand model: disables its colliders, world
    /// interaction (WorldItem), hover outline (Outline / TurnOffOutline) and physics (Rigidbody), so the held
    /// item neither catches the interaction ray (E / F) nor falls or pushes anything.
    /// The HandItemAction is enabled by the caller afterwards.
    /// </summary>
    private static void PrepareWorldPrefabForHand(GameObject instance)
    {
        foreach (Collider c in instance.GetComponentsInChildren<Collider>(true))
            c.enabled = false;

        foreach (WorldItem worldItem in instance.GetComponentsInChildren<WorldItem>(true))
            worldItem.enabled = false;

        foreach (Outline outline in instance.GetComponentsInChildren<Outline>(true))
        {
            outline.enabled = false;
        }

        foreach (TurnOffOutline turnOff in instance.GetComponentsInChildren<TurnOffOutline>(true))
            turnOff.enabled = false;

        foreach (Rigidbody rb in instance.GetComponentsInChildren<Rigidbody>(true))
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
            rb.detectCollisions = false;
        }
    }

    /// <summary>
    /// Puts the given world item into the inventory and removes it from the world.
    /// The target comes from PlayerInteractionHandler's shared raycast (E), so the collider that was hit
    /// may be a child of the WorldItem root.
    /// </summary>
    public bool TryPickUp(WorldItem worldItem)
    {
        if (worldItem == null || worldItem.itemData == null)
            return false;

        if (!TryAddItem(worldItem.itemData))
            return false;

        Object.Destroy(worldItem.gameObject);
        return true;
    }

    private void DropFromInventory()
    {
        if (selectedSlotIndex < 0 || selectedSlotIndex >= inventory.Length) return;

        InventorySlot slot = inventory[selectedSlotIndex];
        if (!slot.IsEmpty)
        {
            Vector3 spawnPos = owner.itemDropPoint != null ? owner.itemDropPoint.position : owner.mainCamera.transform.position + owner.mainCamera.transform.forward * 1.5f;
            Quaternion spawnRot = owner.itemDropPoint != null ? owner.itemDropPoint.rotation : owner.mainCamera.transform.rotation;

            if (slot.itemData.itemPrefab != null)
            {
                GameObject droppedObj = Object.Instantiate(slot.itemData.itemPrefab, spawnPos, spawnRot);
                Rigidbody rb = droppedObj.GetComponent<Rigidbody>();
                if (rb == null && droppedObj.GetComponentInChildren<Collider>() != null)
                {
                    // Prefabs without a Rigidbody (e.g. the Shared passport) still need physics so the dropped item falls to the floor.
                    rb = droppedObj.AddComponent<Rigidbody>();
                }
                if (rb != null)
                {
                    rb.AddForce(spawnRot * Vector3.forward * 2f, ForceMode.Impulse);
                }
            }

            slot.itemData = null;
            UpdateUI();
            UpdateHandItemVisual(); // Модель из руки пропадет
            SaveCarriedInventory();
            owner.RefreshHudHotkeys();
        }
    }

    private void UpdateUI()
    {
        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            GameObject slotObj = spawnedSlots[i];
            bool isSelected = i == selectedSlotIndex;
            ItemData item = inventory[i].IsEmpty ? null : inventory[i].itemData;

            VsHotbarSlot hotbarSlot = slotObj.GetComponent<VsHotbarSlot>();
            if (hotbarSlot != null)
            {
                // Figma HUD slot: number top-left, item name at the bottom, light selected style.
                hotbarSlot.SetContent(i + 1, item, isSelected);
                continue;
            }

            Image slotBg = slotObj.GetComponent<Image>();

            Transform iconTransform = slotObj.transform.Find("ItemIcon");
            Image iconImg = iconTransform != null ? iconTransform.GetComponent<Image>() : null;

            if (slotBg != null)
            {
                // Подсвечиваем активный слот только если selectedSlotIndex совпадает
                slotBg.color = isSelected ? new Color(1f, 0.9f, 0.3f, 1f) : Color.white;
            }

            if (iconImg != null)
            {
                if (item != null && item.icon != null)
                {
                    iconImg.gameObject.SetActive(true);
                    iconImg.sprite = item.icon;
                }
                else
                {
                    iconImg.gameObject.SetActive(false);
                    iconImg.sprite = null;
                }
            }
        }
    }
}
