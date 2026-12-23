# Player locomotion controller

Agent runbook for the generated UAL1 Animator used by the FPS player: Idle / Walk / Sprint, jump, and sit enter/exit. Read this before changing locomotion builders, the UAL1 animation FBX, or `PlayerLocomotion.controller`.

Baked furniture sit poses are a separate pipeline — see [`pose-system.md`](pose-system.md).

## Paths

| Path | Role |
| ---- | ---- |
| `Assets/Art/Quaternius/Characters/Animations/UAL1_Standard.fbx` | Source clips (`Idle_Loop`, `Walk_Loop`, `Sprint_Loop`, `Jump_Start`, `Jump_Loop`, `Sitting_Enter`, `Sitting_Idle_Loop`, `Sitting_Exit`) |
| `Assets/Resources/Animations/PlayerLocomotion.controller` | Generated runtime controller (`Resources.Load("Animations/PlayerLocomotion")`) |
| `Assets/Scripts/Editor/PlayerLocomotionControllerBuilder.cs` | Blend Tree: Speed 0 = Idle, 1 = Walk, 2 = Sprint |
| `Assets/Scripts/Editor/PlayerJumpAnimationControllerBuilder.cs` | Jump Start / Jump Loop + `IsGrounded` |
| `Assets/Scripts/Editor/PlayerSitAnimationControllerBuilder.cs` | Disconnected sit enter / idle / exit states |
| `Assets/Scripts/PlayerController/PlayerLocomotionAnimationHandler.cs` | Runtime Speed / IsGrounded / jump playback |
| `Assets/Scripts/Poses/PlayerSofaSitPose.cs` | Plays sit states and baked sit pose |

Do **not** hand-edit `PlayerLocomotion.controller`. The builders own that YAML.

## Builder chain

`[InitializeOnLoad]` plus FBX import postprocessors keep the controller in sync when the Editor opens or `UAL1_Standard.fbx` reimports.

1. Locomotion builder creates or updates the Idle/Walk/Sprint Blend Tree.
2. Jump builder calls locomotion ensure, then adds jump states.
3. Sit builder calls jump ensure, then adds sit states.

Menus:

- **Tools → Voting Sim → Animations → Rebuild Player Locomotion Controller**
- **Tools → Voting Sim → Animations → Rebuild Player Locomotion + Jump Controller**

After changing builders or UAL1 import settings, let Unity finish compiling/importing so the sit builder runs, then commit the updated controller with the source change. Manual rebuild is for missing states or a broken graph, not a ritual after every `git pull`.

## Required controller graph

`tools/preflight.sh` fails a commit that touches the builders or `UAL1_Standard.fbx` without also staging `PlayerLocomotion.controller`, and checks that the committed controller still has:

- states: `Locomotion`, `Jump Start`, `Jump Loop`, `Sitting Enter`, `Sitting Idle`, `Sitting Exit`
- parameters: `Speed`, `IsGrounded`
