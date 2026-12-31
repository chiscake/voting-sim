# Voting Sim UI Kit (uGUI + TMP)

Agent runbook for the Figma-backed UI kit. Stack is **uGUI + TextMesh Pro** (not UI Toolkit). Do not introduce USS/UXML for gameplay HUD/phone/character UI.

Figma (reference): [Voting Sim — UI Kit & Screens](https://www.figma.com/design/xdjpka4pOnA9zheulKEbm8/Voting-Sim-%E2%80%94-UI-Kit-%26-Screens)

## When to use the kit

| Use kit | Do **not** use kit (yet) |
| --- | --- |
| Legacy Character Creation sandbox (`Scenes/Tests/`) | Main menu sheets and character form (world **paper** UI, `MainMenuSceneBuilder`) |
| Phone screen UIs (pause, browser feed, settings/help on phone) | Ballot sheet (world **paper** UI later) |
| HUD: `VsKeyHint`, `VsHotbarSlot`, `VsPanelHudPill` | Ad-hoc one-off debug IMGUI |
| New modal/window chrome that matches app chrome | Passport page text layout (in-world document) |

If a screen is “paper in the world” (menu poster, ballot), keep it out of this kit until that paper system lands.

## Paths

| Path | Role |
| --- | --- |
| `Assets/UI/Theme/VsUiThemeLight.asset` | Token ScriptableObject (Light) |
| `Assets/Scripts/UI/` | Kit behaviours (`VsButton`, panels, `VsKeyHint`, …) |
| `Assets/Prefabs/UI/` | Kit prefabs |
| `Assets/Fonts/Nunito/` | Nunito TTFs + OFL (Cyrillic) |
| `Assets/TextMesh Pro/Resources/Fonts & Materials/Nunito SDF *.asset` | TMP atlases |
| `Assets/UI/Sprites/T_Ui*9Slice.png` | Rounded / key 9-slice sprites |
| `Assets/Editor/NunitoTmpFontBuilder.cs` | Rebuild Nunito TMP fonts |
| `Assets/Editor/UiKitBootstrap.cs` | Bootstrap theme/prefabs + migrate in-scope screens |

Menus: **Voting Sim → UI Kit → Rebuild Nunito TMP Fonts**, **Bootstrap And Migrate**.

Batch: `-executeMethod UiKitBootstrap.BootstrapBatch` (after a clean compile).

## Tokens (Light)

Prefer reading colors/spacing from `VsUiTheme` rather than hard-coding hex in new UI code.

**Backgrounds:** paper `#FFFDF7`, canvas `#F1F5F9`, surface `#FFFFFF`, muted `#E2E8F0`, hud `#1E293B`, primary `#2563EB` / hover `#3B82F6` / pressed `#1D4ED8`, secondary `#FFFDF7` / `#FEF3C7` / `#FDE68A`, accent `#F59E0B`, success `#10B981` / `#34D399` / `#059669`, danger `#EF4444` / `#F87171` / `#DC2626`, badge blue/amber/green `#DBEAFE` / `#FEF3C7` / `#D1FAE5`.

**Text:** primary `#1E293B`, secondary `#475569`, muted `#94A3B8`, on-dark `#FFFFFF`, brand `#2563EB`, success `#047857`, accent `#B45309`.

**Borders / lips:** default `#CBD5E1`, strong `#94A3B8`, primary lip `#1E40AF`, secondary lip `#CBD5E1`, success lip `#047857`, danger lip `#B91C1C`, accent `#F59E0B`. Pressed lip `rgba(30,41,59,0.28)`.

**Spacing:** xs 6 / sm 10 / md 16 / lg 24 / xl 32. **Radius:** sm 8 / md 14 / lg 20 / xl 28 / pill 999.

**Typography (Nunito, Cyrillic required):** Display ExtraBold 44/52 −0.5; H1 ExtraBold 32/40 −0.3; H2 Bold 22/28; Body SemiBold 16/24; Button ExtraBold 18/22 +0.2; Caption Bold 13/18 +0.2. Apply via `VsUiTextStyle` or theme font fields.

**Phone in-world RT:** canvas stays **1:1** with the RT (`CanvasScaler.scaleFactor = 1`, ortho sized to RT height — do not multiply ortho by scaleFactor). Copy uses `phoneFontScale` (**1.5** → H1 **48** / H2 **33**); `VsButton` labels use `phoneButtonFontScale` (**2.25** → Button **~40**). Phone line-height for text styles is **1.12**. Pause page: light `bgCanvas`, Display title in `textPrimary`.

**Effects:** card shadow `(0,−6)` blur vibe / `rgba(30,41,59,0.09)`; window shadow `(0,−16)` / `0.18` alpha. Button lip **y=4** (pressed **y=1**); face sinks **3px** when pressed (`VsButton`).

## Components

| Component | Prefab / type | Notes |
| --- | --- | --- |
| Button | `VsButton_*` + `VsButton` | Primary / Secondary / Success / Danger × Normal / Hover / Pressed; tactile lip sibling |
| PanelWindow | `VsPanelWindow` | Paper bg, xl radius, window shadow |
| PanelCard | `VsPanelCard` | Surface bg, md radius, card shadow |
| PanelHudPill | `VsPanelHudPill` | Dark HUD chrome |
| InputField | `VsInputField` + `VsInputFieldStyle` | Surface + border, Nunito body |
| Toggle | `VsToggle` | Track/thumb |
| Badge | `VsBadge` | Blue / Amber / Green |
| HotbarSlot | `VsHotbarSlot` | Inventory slot chrome |
| KeyHint | `VsKeyHint` | **Variant 1 only** (below) |

Wire new UI from these prefabs or add the matching behaviour and call `Configure(theme)`.

## KeyHint — Variant 1 (approved)

- Pill background `--vs-bg-hud` (`#1E293B`), `radius/pill` (999), height ~**53px** (Hug × Hug)
- Use `T_UiPill9Slice` (full circle, borders = half); **PPU = borderPx / (height/2)** so the fill matches the Rect (PPU=1 on a tall-border sprite clips the fill and the key looks outside the pill)
- Auto Layout: **padding 18 / 18 / 6 / 6**, **gap 12** — do not center-anchor the Key slot (HLG owns its anchors)
- Tactile square key ~**36px**: light face + secondary lip **4px** below; soft corners (`T_UiKeySquare9Slice`)
- Key letter: Nunito ExtraBold ~18 on `textPrimary`; action: Nunito Body on-dark
- Optical: key face raised **2px** inside the slot so the lip reads under the face
- Runtime: `PlayerController.InteractionKeyHint`; prompts may be plain text or `[E] Action` — `VsKeyHint.SetPrompt` parses both

Do not invent alternate KeyHint layouts without an explicit design decision.

## HudHotkeys - dynamic list

- Bottom-right `VsHudHotkeys` (created by `VsHudBootstrap`) is context-driven, no per-frame polling: `PlayerController.RefreshHudHotkeys` applies a `PlayerHudHotkeysSnapshot` on explicit events.
- Three rows: **LMB** (`HandUse`, label from `GetUsePrompt()` or «Закрыть» while inspecting), **Выбросить** (`Drop`), **Освободить руки** (`FreeHands`); unavailable rows are hidden and the layout collapses.
- Drop / free hands show only for a non-empty selected slot; LMB shows only for an `InspectableHandItem` in hand.
- `isPaused` or `isDrawingMode` hides the whole list, except an active inspect which shows only the LMB «Закрыть» row. Phone/pause are not listed.
- Key caps follow Input System bindings; mouse buttons use `IconMouse*` sprites from the theme (`mouseLeftIcon` / `mouseRightIcon` / `mouseWheelIcon`).

## Migration / authorship rules

1. Match existing stack: **uGUI + TMP**, English code/comments.
2. Import / use **Nunito with Cyrillic**; do not regress to Latin-only atlases for player-facing RU copy.
3. After structural font or theme changes, run **Rebuild Nunito TMP Fonts** then **Bootstrap And Migrate** (or only the font builder if prefabs are already migrated).
4. Prefer Editor / `UiKitBootstrap` over huge hand-edited YAML for scene/prefab restyles.
5. Keep `.meta` paired; do not commit `Library/`.
6. Main menu + ballot paper stay **out of scope** for this kit; they only borrow the theme fonts. The phone settings page shown in the menu is a kit screen.

## Related

- Product roadmap (human, Russian): `docs/ROADMAP.md`
- Cursor rule pointer: `.cursor/rules/ui-kit.mdc`
- Cloud Unity launch: skill `unity-cloud-agent`
