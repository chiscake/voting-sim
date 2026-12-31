using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Installs the Figma HUD layout at runtime on every loaded player HUD:
/// inventory bar styling (<see cref="VsHudInventoryBar"/>) and the bottom-right hotkey list
/// (<see cref="VsHudHotkeys"/>). Keeps the HUD prefab untouched; safe to run repeatedly.
/// </summary>
public static class VsHudBootstrap
{
    public const string HotkeysName = "HudHotkeys";
    private const string InventoryPanelName = "InventoryPanel";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        InstallAll();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        InstallAll();
    }

    public static void InstallAll()
    {
        var panels = Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include);
        for (int i = 0; i < panels.Length; i++)
        {
            RectTransform panel = panels[i];
            if (panel == null || panel.name != InventoryPanelName)
                continue;
            if (panel.GetComponent<VsHotbarSlot>() != null)
                continue;
            if (!HasSlotChild(panel))
                continue;
            Install(panel);
        }
    }

    private static bool HasSlotChild(Transform panel)
    {
        for (int i = 0; i < panel.childCount; i++)
        {
            if (panel.GetChild(i).GetComponent<VsHotbarSlot>() != null)
                return true;
        }
        return false;
    }

    private static void Install(RectTransform panel)
    {
        if (panel.GetComponent<VsHudInventoryBar>() == null)
            panel.gameObject.AddComponent<VsHudInventoryBar>();

        Transform hud = panel.parent;
        if (hud == null)
            return;

        RemoveDuplicateHotkeys(hud);
        Transform existing = hud.Find(HotkeysName);
        VsHudHotkeys hotkeys;
        if (existing != null)
        {
            hotkeys = existing.GetComponent<VsHudHotkeys>() ?? existing.gameObject.AddComponent<VsHudHotkeys>();
        }
        else
        {
            var go = new GameObject(HotkeysName, typeof(RectTransform));
            go.transform.SetParent(hud, false);
            go.layer = hud.gameObject.layer;
            hotkeys = go.AddComponent<VsHudHotkeys>();
        }

        var player = hud.GetComponentInParent<PlayerController>(true);
        hotkeys.Configure(null, BuildDefaultEntries(player));
        player?.RefreshHudHotkeys();
    }

    /// <summary>Keeps a single HudHotkeys list under the HUD; extra copies would draw the rows twice.</summary>
    private static void RemoveDuplicateHotkeys(Transform hud)
    {
        bool kept = false;
        for (int i = 0; i < hud.childCount; i++)
        {
            Transform child = hud.GetChild(i);
            if (child.name != HotkeysName)
                continue;
            if (!kept)
            {
                kept = true;
                continue;
            }
            child.name = HotkeysName + "_Duplicate";
            child.gameObject.SetActive(false);
            Object.Destroy(child.gameObject);
        }
    }

    private static VsHudHotkeys.Entry[] BuildDefaultEntries(PlayerController player)
    {
        return new[]
        {
            new VsHudHotkeys.Entry(VsHudHotkeys.HudHotkeyRowId.StandUp, "Встать", player != null ? player.jumpAction : null, "Space"),
            new VsHudHotkeys.Entry(VsHudHotkeys.HudHotkeyRowId.HandUse, "Осмотреть", player != null ? player.useAction : null, "LMB"),
            new VsHudHotkeys.Entry(VsHudHotkeys.HudHotkeyRowId.Drop, "Выбросить предмет", player != null ? player.dropAction : null, "G"),
            new VsHudHotkeys.Entry(VsHudHotkeys.HudHotkeyRowId.FreeHands, "Освободить руки", player != null ? player.freeHandsAction : null, "X"),
        };
    }
}
