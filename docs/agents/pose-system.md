# Character pose system

Agent runbook for sit poses on Quaternius humanoids. Tune the look on `PoseTest`, bake furniture-local handles, then play the bake back on the player. Read this before changing sit poses, PoseTest handles, the pose baker, or seated player look.

## Paths

| Path | Role |
| ---- | ---- |
| `Assets/Scenes/Tests/PoseTest.unity` | Authoring scene. Keep it out of Build Settings. |
| `Assets/Editor/PoseTestSceneBuilder.cs` | Menu **Voting Sim → Build Pose Test Scene**. Rebuilds the scene from prefabs and **replaces** hand-tuned handles. |
| `Assets/Editor/PoseTestCapture.cs` | Menu **Voting Sim → Capture Pose Test Screenshots**. Writes review PNGs; delete them after review. |
| `Assets/Editor/SitPoseBaker.cs` | Menu **Voting Sim → Bake Sit Poses From Pose Test**. |
| `Assets/Resources/Poses/SitPoseLibrary.asset` | Runtime bake. Script class lives in `SitPoseLibrary.cs`. |
| `Assets/Art/Quaternius/Characters/Prefabs/CharacterSit.controller` | Frozen `Sitting_Idle_Loop` controller used by the driver. |
| `Assets/Scripts/Poses/CharacterPose.cs` | NPC / PoseTest entry point. |
| `Assets/Scripts/Poses/CharacterPoseDriver.cs` | Humanoid sit solver. `ExecuteAlways`, execution order 40. |
| `Assets/Scripts/Poses/PlayerSofaSitPose.cs` | Player playback of a baked sofa or office-chair pose. |
| `Assets/Scripts/InteractableObjects/SitInteractable.cs` | Seat + `BakedSitPoseId` (`None`, `Sofa`, `OfficeChair`). |
| `Assets/Editor/WireSitSeats.cs` | Menu **Voting Sim → Wire Sit Seats**. Sets `bakedSitPose` on sofa and `OfficeChair (2)`. |

Runtime seats today:

| Seat | Prefab root used as bake space | Pose id | Characters |
| ---- | ------------------------------ | ------- | ---------- |
| Home sofa | `Sofa.prefab` root | `Sofa` | Casual male / female from `PlayerData.sex` |
| Polling-station chair | `DeskAndChairs` child `OfficeChair (2)` | `OfficeChair` | Casual male / female |

Desk sitting (`SitAtDesk`, semi-formal) exists on PoseTest only. `SitPoseBaker` ignores anything under `DeskPair_X0`.

## PoseTest layout

Bake sources, all facing **+Z** with the character on **x = 0**:

| Furniture | Character | Pose root | Handles |
| --------- | --------- | --------- | ------- |
| `Sofa_Male` / `Sofa_Female` | `MaleCasual_Sofa` / `FemaleCasual_Sofa` | `*_Pose` | `LeftHand`, `RightHand`, `LeftLowerArm`, `RightLowerArm`, `Hips`, `Chest` |
| `Chair_Male` / `Chair_Female` | `MaleCasual_Chair` / `FemaleCasual_Chair` | `*_Pose` | same |

PoseTest characters face +Z and the pose root stays identity. Wrist rotation is a delta relative to that pose-root parent. Runtime recreates the same parent frame from the seated character rotation.

`CharacterPoseDriver.Evaluate` runs in edit mode. Move handles in Scene view, then let the driver settle before judging the pose.

## Tune and bake

1. Open `Assets/Scenes/Tests/PoseTest.unity`. Rebuild only when the scene is missing or the furniture prefab itself changed. A rebuild discards handle edits.
2. Adjust the pose-root handles for the sex and seat you are changing. Keep the character on x = 0 facing +Z.
3. Check the result from the side and from the front: hips on the cushion, feet on the floor, hands on the lap, elbows clear of the torso.
4. Run **Voting Sim → Bake Sit Poses From Pose Test**. The Console line must start with `OK`.
5. Confirm `SitPoseLibrary.asset` still references `SitPoseLibrary` (`m_Script` guid `039e73dc399499548a99a6656d4fc182`) and that male/female sofa and chair blocks are filled.
6. Play the matching gameplay scene and sit. Compare hands, hips, and feet with PoseTest.

Done when the bake reports `OK`, the library script binding is intact, and the gameplay sitter matches the PoseTest side view for that sex and seat.

## Runtime player sit

`PlayerSitHandler.SitDown` places the FPS root on `SitAnchor`, then `PlayerSofaSitPose.Begin`:

1. Load `Resources/Poses/SitPoseLibrary`.
2. Pick the bake with `BakedSitPoseId` and `PlayerData.sex` (`F…` is female, otherwise male).
3. Show the spawned model and parent it to `SitInteractable.transform`. That transform **is** the furniture root the bake was measured from.
4. Apply furniture-local character position/rotation, then restore the model's world scale so a scaled office chair does not enlarge the body.
5. Create `BakedSitPose` handles in furniture space. Set the pose-root rotation to the seated character rotation before applying wrist deltas.
6. `CharacterPoseDriver.ApplyBakedSit` with lap hands.
7. Hide head renderers for the first-person camera.
8. Face the player look along the seated body forward. Seated yaw limits are centered on that body facing, not on `SitAnchor.eulerAngles.y`. Office-chair anchors can yaw toward the desk while the baked body faces another way.

`StandUp` clears the pose, restores the model parent/scale, and returns the head renderers.

Seated camera height follows the Head bone plus `0.08`. Prefab look limits live on `Player.prefab` (`seatedLookYawLimit` / `Up` / `Down`). Script defaults are only fallbacks.

Player skinned meshes keep `updateWhenOffscreen` enabled. Sit IK moves the feet far from the bind pose; stale bounds cull the shoes when the seated camera turns.

## Apply a pose to an NPC

Use the same driver the player uses:

```csharp
CharacterPose.SitRelaxed(npc, sitController);
CharacterPose.SitAtDesk(npc, sitController, leftHand, rightHand);
CharacterPose.Clear(npc);
```

`CharacterPose.Bind` adds `CharacterPoseDriver` when it is missing. Pass the sit controller from the library or `CharacterSit.controller`. Optional hand, elbow, hips, and chest handles go on the driver. Call `SeatHips` after `Apply` when the NPC still needs to be fitted to a cushion.

A baked furniture pose for an NPC uses the same furniture-local transforms as `PlayerSofaSitPose`: parent or place the character from the furniture root, keep world scale, and rotate the pose root with the character.

## Add a new baked seat

1. Add a `BakedSitPoseId` value and a matching male/female `SitPoseBake` on `SitPoseLibrary`.
2. Place the furniture and both casual sitters on PoseTest with the handle names above.
3. Teach `SitPoseBaker` the new object names and write the new library fields.
4. Set `bakedSitPose` on the gameplay seat. The `SitInteractable` object must be the same furniture root PoseTest used for the bake.
5. Bake, then sit in Play mode as male and as female.

Done when both sexes sit with the PoseTest hands and the look yaw is centered on the body.

## Checks that fail the pose

- Library asset `m_Script` is `{fileID: 0}`: the ScriptableObject class is not in `SitPoseLibrary.cs`, or the guid drifted. Fix the script binding and rebake.
- Gameplay hands differ from PoseTest: pose-root rotation did not follow the seated character, or handles were baked from a different furniture root than `SitInteractable.transform`.
- Seated body is huge or floating: world scale was not preserved under a scaled chair.
- Seated yaw turns only a few degrees one way: look limits were centered on the sit anchor instead of the body.
- Feet vanish while looking around: player skinned meshes lost `updateWhenOffscreen`.
- `SitPoseLibrary` class moved into another file: Unity drops the asset script binding.

## Do not

- Put PoseTest in Build Settings, or replace `SampleScene` with it.
- Commit PoseTest capture PNGs or a rebuilt scene that only reshuffles YAML fileIDs.
- Hand-edit `SitPoseLibrary.asset` handle values. Tune PoseTest and rebake.
- Rebake from a PoseTest scene whose sitters no longer face +Z on x = 0.
