using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class PlayerInventoryHandler
{
    private PlayerController owner;
    private InventorySlot[] inventory;
    private int selectedSlotIndex = -1; // -1 означает, что руки пусты

    private Transform inventorySlotsParent;
    private List<GameObject> spawnedSlots = new List<GameObject>();

    private GameObject currentHandItemModel;       // Текущая 3D модель в руке
    private HandItemAction currentHandItemAction;  // Компонент действия предмета в руке

    public class InventorySlot
    {
        public ItemData itemData;
        public bool IsEmpty => itemData == null;
    }

    public PlayerInventoryHandler(PlayerController owner)
    {
        this.owner = owner;

        GameObject panelObj = GameObject.Find("InventoryPanel");
        if (panelObj != null)
        {
            inventorySlotsParent = panelObj.transform;
        }

        int slotCount = inventorySlotsParent != null ? inventorySlotsParent.childCount : 3;
        owner.inventorySize = slotCount;

        inventory = new InventorySlot[slotCount];
        for (int i = 0; i < slotCount; i++)
        {
            inventory[i] = new InventorySlot();
        }

        spawnedSlots.Clear();
        if (inventorySlotsParent != null)
        {
            foreach (Transform child in inventorySlotsParent)
            {
                spawnedSlots.Add(child.gameObject);
            }
        }

        UpdateUI();
        UpdateHandItemVisual();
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

    public string GetHandItemPrompt()
    {
        return currentHandItemAction != null ? currentHandItemAction.GetUsePrompt() : "";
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
            return true;
        }
        return false;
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
    }

    /// <summary>
    /// Сбрасывает выбор слота — руки становятся пустыми
    /// </summary>
    public void FreeHands()
    {
        selectedSlotIndex = -1;
        UpdateUI();
        UpdateHandItemVisual();
        Debug.Log("Руки освобождены.");
    }

    private void UpdateHandItemVisual()
    {
        // 1. Удаляем текущую модель из руки
        if (currentHandItemModel != null)
        {
            Object.Destroy(currentHandItemModel);
            currentHandItemModel = null;
        }
        currentHandItemAction = null;

        // 2. Если слот не выбран (-1) или он пустой — рука остается пустой
        if (selectedSlotIndex < 0 || selectedSlotIndex >= inventory.Length) return;

        InventorySlot slot = inventory[selectedSlotIndex];
        if (slot.IsEmpty) return;

        // 3. Если в слоте есть предмет и у него задан префаб для руки, спавним его в Hand Socket
        if (slot.itemData.prefabInHand != null && owner.handSocket != null)
        {
            currentHandItemModel = Object.Instantiate(slot.itemData.prefabInHand, owner.handSocket);
            currentHandItemModel.transform.localPosition = Vector3.zero;
            currentHandItemModel.transform.localRotation = Quaternion.identity;

            // Ищем компонент HandItemAction на заспавненной модели
            currentHandItemAction = currentHandItemModel.GetComponentInChildren<HandItemAction>();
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
        }
    }

    private void UpdateUI()
    {
        for (int i = 0; i < spawnedSlots.Count; i++)
        {
            GameObject slotObj = spawnedSlots[i];
            Image slotBg = slotObj.GetComponent<Image>();

            Transform iconTransform = slotObj.transform.Find("ItemIcon");
            Image iconImg = iconTransform != null ? iconTransform.GetComponent<Image>() : null;

            if (slotBg != null)
            {
                // Подсвечиваем активный слот только если selectedSlotIndex совпадает
                slotBg.color = (i == selectedSlotIndex) ? new Color(1f, 0.9f, 0.3f, 1f) : Color.white;
            }

            if (iconImg != null)
            {
                if (!inventory[i].IsEmpty && inventory[i].itemData.icon != null)
                {
                    iconImg.gameObject.SetActive(true);
                    iconImg.sprite = inventory[i].itemData.icon;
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
