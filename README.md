# VrAr-EL — Unity 6 3-Phase Industrial Circuit Simulator

An interactive **Unity 6 (URP)** 3D electrical training simulator modeling a real-world **3-phase Direct-On-Line (DOL) motor starter** with a main feeder panel, 4-pole Miniature Circuit Breaker (MCB), 3-pole industrial contactor (with electromagnetic coil and auxiliary `NO`/`NC` contacts), `NO`/`NC` push buttons, 3-phase induction motor, and a modular **Lucidchart-style 3D orthogonal cylinder wiring engine**.

---

## Table of Contents

1. [Project Overview & Objectives](#1-project-overview--objectives)
2. [Technology Stack & Environment](#2-technology-stack--environment)
3. [Project Architecture & Folder Structure](#3-project-architecture--folder-structure)
4. [Module-by-Module Technical Breakdown](#4-module-by-module-technical-breakdown)
   - [4.1 Electrical Devices & Breakers](#41-electrical-devices--breakers)
   - [4.2 Modular 3D Wiring System](#42-modular-3d-wiring-system)
   - [4.3 Circuit Solver & Simulation Engine](#43-circuit-solver--simulation-engine)
   - [4.4 Mounting & Surface Constraints](#44-mounting--surface-constraints)
   - [4.5 Interaction, Camera & Contextual UI](#45-interaction-camera--contextual-ui)
   - [4.6 In-Game Warning & Fault Banner System](#46-in-game-warning--fault-banner-system)
5. [Scene Devices & Exact Terminal Mapping](#5-scene-devices--exact-terminal-mapping)
6. [DOL Starter & Self-Holding (Latching) Control Circuit](#6-dol-starter--self-holding-latching-control-circuit)
7. [Controls & Keyboard Shortcuts](#7-controls--keyboard-shortcuts)
8. [Setup & Running the Project](#8-setup--running-the-project)
9. [Debugging & Diagnostic Trace Tools](#9-debugging--diagnostic-trace-tools)
10. [Known Issues & Common Wiring Mistakes](#10-known-issues--common-wiring-mistakes)
11. [Future Enhancements](#11-future-enhancements)

---

## 1. Project Overview & Objectives

**VrAr-EL** bridges electrical engineering theory and hands-on 3D simulation without requiring physical switchgear. Users can wire a live 3-phase power and control panel directly in Unity's Game View, test real-world failure modes (short circuits, single-phasing, reversed phase sequence, improper latching), and visualize physical component actuation in real time.

### Core Capabilities
- **Actual 3-Phase Current Input**: Power originates exclusively from the `main-pannel` (`L1`, `L2`, `L3` at `230V` L-N / `400V` L-L, and Neutral `N` at `0V` reference).
- **Fixed-Point Graph-Based Circuit Solver**: Multi-pass Breadth-First Search (BFS) evaluates continuity across wires, MCB poles, push-button contacts, contactor main/auxiliary contacts, and coil excitation within a single simulation tick.
- **Physical Actuation & Kinematics**:
  - MCB lever (`mcb_pivot`) smoothly rotates between ON (`5.537°`) and OFF/Tripped (`-81.706°`).
  - Contactor red plunger (`CJX2S-090018`) translates smoothly on millimeter-scale `localPosition` offsets between released and energized states.
  - Push button caps (`Cylinder`) animate smoothly via `localPosition` without distorting imported negative FBX scales.
  - 3-Phase motor shaft (`shaft`) accelerates and coasts down smoothly; direction reverses automatically (`+1` / `-1`) when any two supply phases are swapped.
- **Lucidchart-Style 3D Orthogonal Wiring**: Thick, UV-mapped, parallel-transport 3D cylinder tubes with rounded corner fillets, directional arrowhead cones, locked terminal normal stubs, non-overlapping lane allocation, device body clearance, and draggable midpoint pill handles.
- **In-Game Fault & Wiring Dispute Alerts**: On-screen `CircuitWarningBanner` notifications surface short circuits, invalid 3-phase motor supplies, duplicate/full terminal attempts, self-loops, and contactor coil dropouts directly in the Game View.
- **Dynamic Contextual Inspector**: Clicking any 3D device opens a translucent dark top-left panel bound strictly to that device instance's own controller via an adapter pattern.

---

## 2. Technology Stack & Environment

| Component | Version / Details |
| :--- | :--- |
| **Game Engine** | Unity `6000.6.3f1` (Unity 6) |
| **Render Pipeline** | Universal Render Pipeline (URP) `17.6.0` |
| **Input System** | Unity Input System `1.20.0` (`ENABLE_INPUT_SYSTEM`, with legacy fallback guards) |
| **UI System** | Runtime IMGUI (`CircuitHUD`, `DeviceInspectorPanelUI`, `CircuitWarningBanner`) + uGUI `2.6.0` |
| **3D Assets** | Blender-exported FBX models (`main-pannel.fbx`, `3_pole_mcb_final.fbx`, `3_pole_contactor.fbx`, `3_phase_Motor_final.fbx`, `push_button_red.fbx`, `push_button_green.fbx`) |
| **Language** | C# (.NET / Unity Mono/IL2CPP) |
| **Version Control** | Git + GitHub (`https://github.com/Shrinidhi857/VrAr-EL.git`) |

---

## 3. Project Architecture & Folder Structure

```text
electrode-second/
├── .gitignore
├── README.md
├── Assets/
│   ├── 3_phase_Motor_final.fbx
│   ├── 3_pole_contactor.fbx
│   ├── 3_pole_mcb_final.fbx
│   ├── main-pannel.fbx
│   ├── push_button_green.fbx
│   ├── push_button_red.fbx
│   ├── InputSystem_Actions.inputactions
│   ├── Scenes/
│   │   └── SampleScene.unity
│   ├── Materials/
│   ├── textures/
│   ├── Settings/                          # URP renderer & volume profiles
│   └── Scripts/
│       ├── Breaker/
│       │   ├── MainPanelController.cs
│       │   ├── MCBController.cs
│       │   ├── McbLeverController.cs
│       │   ├── MCBPivotLever.cs           # Legacy lever fallback
│       │   ├── ContactorArmatureController.cs
│       │   ├── ContactorPlungerController.cs
│       │   └── ThreePhaseMotorController.cs
│       ├── Devices/
│       │   └── PushButtonController.cs
│       ├── Mounting/
│       │   ├── SurfaceMountConstraint.cs
│       │   └── WallDragController.cs
│       ├── Interaction/
│       │   ├── GroundPlaneCameraController.cs
│       │   └── SceneInteractionController.cs
│       ├── Simulation/
│       │   ├── PowerCircuitSimulator.cs
│       │   └── CircuitSceneBootstrapper.cs
│       ├── UI/
│       │   ├── CircuitHUD.cs
│       │   ├── CircuitWarningBanner.cs
│       │   └── DeviceInspector/
│       │       ├── DeviceControlBehaviour.cs
│       │       ├── DeviceSelectionController.cs
│       │       ├── DeviceInspectorPanelUI.cs
│       │       └── Adapters/
│       │           ├── MainPanelInspectorAdapter.cs
│       │           ├── McbInspectorAdapter.cs
│       │           ├── ContactorInspectorAdapter.cs
│       │           ├── MotorInspectorAdapter.cs
│       │           └── PushButtonInspectorAdapter.cs
│       ├── Wiring/
│       │   ├── Core/
│       │   │   ├── WireData.cs
│       │   │   ├── TerminalAnchor.cs
│       │   │   └── WireEvents.cs
│       │   ├── Routing/
│       │   │   ├── IWireRouter.cs
│       │   │   ├── OrthogonalLaneRouter.cs
│       │   │   ├── OrthogonalPathSimplifier.cs
│       │   │   └── FilletPathBuilder.cs
│       │   ├── Mesh/
│       │   │   ├── CylinderWireMeshGenerator.cs
│       │   │   └── WireMaterialLibrary.cs
│       │   ├── Editing/
│       │   │   ├── WireInstanceView.cs
│       │   │   ├── WireHandleGizmoController.cs
│       │   │   └── WireInteractionController.cs
│       │   ├── Integration/
│       │   │   ├── WireNetworkManager.cs
│       │   │   └── CircuitWireBridge.cs
│       │   ├── Editor/
│       │   │   └── TerminalAnchorSetupUtility.cs
│       │   ├── TerminalPoint.cs           # Electrical node & snap point
│       │   ├── CylindricalWire.cs         # Legacy wire support
│       │   ├── WireConnectorEnd.cs        # Legacy draggable end sphere
│       │   └── WireSpawner.cs             # Legacy spawner
│       └── Editor/
│           └── ElectrodeSceneSetupTool.cs
├── Packages/
└── ProjectSettings/
```

### High-Level Dependency Flow

```text
WireInteractionController ──► WireNetworkManager ──► OrthogonalLaneRouter (+ LaneReservationTable)
         │                           │                        │
         ▼                           ▼                        ▼
WireHandleGizmoController ──► WireInstanceView ◄── FilletPathBuilder + CylinderWireMeshGenerator + WireMaterialLibrary
                                     ▲
                                     │
PowerCircuitSimulator ◄──► CircuitWireBridge ◄──► PushButtonController / ThreePhaseMotorController
         │
         ├──► ContactorArmatureController ──► ContactorPlungerController (visual follower only)
         ├──► MCBController ──► McbLeverController
         ├──► MainPanelController
         └──► CircuitWarningBanner (in-game Error / Warning / Info alerts)

DeviceSelectionController ──► DeviceInspectorPanelUI ──► DeviceControlBehaviour Adapters
```

---

## 4. Module-by-Module Technical Breakdown

### 4.1 Electrical Devices & Breakers

- **`MainPanelController.cs`** (`main-pannel`)
  - Acts as the sole electrical energy source in the scene.
  - Exposes `p1` (`L1`, `230V`), `p2` (`L2`, `230V`), `p3` (`L3`, `230V`), and `n` (`N`, `0V` reference).
  - Drives emissive indicator glow on phase terminals when supply is ON.
  - Fixed in place (never draggable by `WallDragController`).

- **`McbLeverController.cs` & `MCBController.cs`** (`3_pole_mcb_final`)
  - Manages 4 internal electrical poles (`term_in_1..4` ↔ `term_out_1..4`).
  - `McbLeverController` smoothly animates `mcb_pivot.localEulerAngles.x` using `Mathf.MoveTowardsAngle`:
    - **ON (Closed)**: `(5.537°, 0°, 0°)`
    - **OFF / Tripped (Open)**: `(-81.706°, 0°, 0°)`
  - Preserves `mcb_pivot.localPosition` untouched.
  - `MCBController.IsClosed` evaluates strictly to `IsOn && !IsTripped`; short circuits auto-call `TriggerOverloadTrip()`.

- **`ContactorArmatureController.cs` & `ContactorPlungerController.cs`** (`3_pole_contact`)
  - **Single Source of Truth**: `isCoilElectricallyEnergized` is written *only* by `PowerCircuitSimulator` after BFS solves `term_in_A1` / `term_in_A2`.
  - `IsEnergized = isCoilElectricallyEnergized || manualOverrideHeld`.
  - `ContactorPlungerController` (on `CJX2S-090018`) is strictly a visual follower with **no feedback loop** back into `manualOverrideHeld`, preventing stuck-latch bugs.
  - Animates `CJX2S-090018` smoothly via `Vector3.MoveTowards` (`moveSpeed = 0.08f`, `debugClampRadius = 0.05f`):
    - **Released (Open)**: `localPosition = (0.045, -0.0759, -0.0107)`
    - **Pressed (Closed)**: `localPosition = (0.045, -0.0816, -0.0101)`
  - Contact behavior:
    - Energized: Main poles (`1-2`, `3-4`, `5-6`) **CLOSED**, Aux NO (`term_no_u` ↔ `term_no_d`) **CLOSED**, Aux NC (`term_nc_u` ↔ `term_nc_d`) **OPEN**.
    - De-energized: Main poles **OPEN**, Aux NO **OPEN**, Aux NC **CLOSED**.
  - Includes synthetic solenoid pull-in/release audio feedback and `[SelfHoldTrace]` drop-out diagnostics.

- **`PushButtonController.cs`** (`push_button_red`, `push_button_green`)
  - Supports `Momentary` (default) and `Latching` modes plus `IsNormallyClosed` (`true` for red STOP/NC, `false` for green START/NO).
  - Animates cap mesh (`Cylinder`) via `localPosition` (`Vector3.Lerp`) without modifying imported negative `localScale`.
  - Exposes `PressDown()`, `ReleaseUp()`, `PulsePress(duration)`, `SetLatched(bool)`, and `OnContactStateChanged` event for immediate re-evaluation by `CircuitWireBridge`.
  - Registers `term_in_1` / `term_out_1` with `maxConnections = 4` to support parallel T-junctions.

- **`ThreePhaseMotorController.cs`** (`3_phase_Motor_final`)
  - Discovers `shaft` and terminals `term_In_1`, `term_In_2`, `term_In_3`.
  - Checks for 3 distinct energized non-Neutral phases:
    - Forward (`+1`): `(L1, L2, L3)`, `(L2, L3, L1)`, `(L3, L1, L2)`
    - Reverse (`-1`): any other permutation of 3 distinct phases
    - Stopped (`0`): missing or duplicate phase
  - Smoothly accelerates/decelerates `shaft` around the configured local axis (`X`, `Y`, or `Z`, plus `invertAxis`) up to `maxDegreesPerSecond` (`1440 deg/s` = `240 RPM`).
  - Displays a persistent in-game warning banner if partially energized (single-phasing / duplicate phase).

---

### 4.2 Modular 3D Wiring System

Organized under `Assets/Scripts/Wiring/` with strict single-responsibility boundaries:

| Subfolder | Script | Responsibility |
| :--- | :--- | :--- |
| `Core/` | `WireData.cs` | Serializable runtime wire model (ID, phase, start/end anchors, auto/manual waypoints, lock flag, radius, fillet radius, electrical state). |
| `Core/` | `TerminalAnchor.cs` | World position, configurable `ExitSpace` (`Local`/`World`), `ExitAxisPreset` (`+X/-X/+Y/-Y/+Z/-Z/Custom`), locked stub lengths, keepout radius, `maxConnections = 4`, hover highlight, and Scene-view Gizmo arrows. |
| `Core/` | `WireEvents.cs` | Lightweight C# `WireEventBus` publishing `Created`, `Selected`, `Rerouted`, `Deleted`, and `CircuitStateUpdated` events. |
| `Routing/` | `IWireRouter.cs` | Strategy interface for swappable routing algorithms. |
| `Routing/` | `OrthogonalLaneRouter.cs` | Computes minimal orthogonal routes with locked normal exit/entry stubs (`P0 → P1`, `Pn-1 → Pn`), `LaneReservationTable` quantized corridor allocation, terminal keepout stepping, and padded device body box pushout (excluding `wall` and `Plane`). |
| `Routing/` | `OrthogonalPathSimplifier.cs` | Removes near-zero segments, snaps interior drift to primary axes, and merges collinear/foldback triples while strictly preserving locked stubs (`lockEndStubs = true`). |
| `Routing/` | `FilletPathBuilder.cs` | Converts sharp 90° corners into smooth quadratic Bezier rounded fillets while preserving straight runs. |
| `Mesh/` | `CylinderWireMeshGenerator.cs` | Parallel-transport swept 3D tube mesh generator (zero twist), end caps, UVs, and optional directional cone arrowhead at the destination terminal. |
| `Mesh/` | `WireMaterialLibrary.cs` | URP `Lit` phase materials (`L1` Red, `L2` Yellow, `L3` Blue, `N` Black/Slate) with selected and energized emission glow. |
| `Editing/` | `WireInstanceView.cs` | Owns a wire's `MeshFilter`, `MeshRenderer`, `MeshCollider`, dirty-only rebuilds, and `PinEndpointsToTerminals()` so manually edited wires stay permanently attached when devices move. |
| `Editing/` | `WireHandleGizmoController.cs` | Spawns midpoint capsule/pill handles on straight segments. Constrains dragging perpendicularly (camera-relative horizontal `X`/`Z` for vertical segments), auto-inserts 2-joint steps when dragging pinned segments, clamps outside device bounds and `minWireSeparation`, and runs `OrthogonalPathSimplifier` on release. |
| `Editing/` | `WireInteractionController.cs` | Input System click-drag terminal-to-terminal wiring with live preview, `WireHandles` layer-first raycasting, double-click/`R` auto-route reset, `Delete` removal, `L` lock toggle, and direct clicks on `mcb_pivot`/`CJX2S-090018`. |
| `Integration/` | `WireNetworkManager.cs` | Owns active wires, auto-calibrates wire radius/stub/lane spacing from scene terminal spacing, validates duplicates/full terminals/self-loops with in-game alerts, and performs incremental rerouting. |
| `Integration/` | `CircuitWireBridge.cs` | Adapter connecting `WireNetworkManager` and `PushButtonController` events to `PowerCircuitSimulator` and triggering motor re-evaluation after every solve. |
| `Editor/` | `TerminalAnchorSetupUtility.cs` | Editor menu tools under **Tools → Electrode → Wiring →** to auto-attach `TerminalAnchor` helpers and configure `CircuitManager`. |

---

### 4.3 Circuit Solver & Simulation Engine

- **`PowerCircuitSimulator.cs`** (`CircuitManager`):
  - Implements a **fixed-point multi-pass BFS solver** (up to `3` iterations per tick):
    1. Clears every `TerminalPoint`'s energized flag, voltage, and phase tag.
    2. Builds the undirected conductive adjacency graph from:
       - Connected wires (from `CircuitWireBridge` & legacy `CylindricalWire`).
       - Closed `MCBController` poles (`IsOn && !IsTripped`).
       - Closed `PushButtonController` contacts (`IsContactClosed`).
       - Active `ContactorArmatureController` contact pairs (Main + Aux NO if energized, Aux NC if de-energized).
    3. Seeds the BFS queue from active `MainPanelController` sources (`L1=230V`, `L2=230V`, `L3=230V`, `N=0V`).
    4. Propagates phase/voltage across all reachable nodes; if two distinct phases collide on the same node, flags `isShortCircuitFault = true`.
    5. Evaluates each contactor coil combinational state (`|V_A1 - V_A2| > 100V`). If any coil flipped, repeats the BFS pass so main/auxiliary contacts and downstream motors converge in the same tick.
    6. Computes `totalLoadCurrent` after convergence, updates wire glow, and triggers short-circuit auto-trip on closed MCBs.
- **`CircuitSceneBootstrapper.cs`**:
  - Runs automatically on `AfterSceneLoad` (and via **Tools → Electrode → Setup Circuit Components**) to wire up all device controllers, inspector adapters, colliders, surface mount constraints, `CircuitManager`, and `GroundPlaneCameraController` without deleting or modifying any scene models.

---

### 4.4 Mounting & Surface Constraints

- **`SurfaceMountConstraint.cs`**: Defines `MountSurfaceType { WallOnly, GroundOnly, Free }` and aligns each device flush against the target surface using its `Mount_Point` or `Mount_Point_ground` child empty.
- **`WallDragController.cs`**:
  - `main-pannel`: **Fixed** (never draggable).
  - `3_pole_mcb_final`, `3_pole_contact`, `push_button_red`, `push_button_green`: **`WallOnly`** (slides strictly on `wall`, with mathematical plane fallback for single-sided `MeshCollider`s).
  - `3_phase_Motor_final`: **`GroundOnly`** (slides strictly on `Plane`/`ground`).
  - Automatically blocks drag starts over UI panels or during wire/handle drags, and calls `WireNetworkManager.RerouteAllAutoWires()` on release while keeping manual wires pinned via `PinEndpointsToTerminals()`.

---

### 4.5 Interaction, Camera & Contextual UI

- **`GroundPlaneCameraController.cs`**:
  - Syncs `yaw`, `pitch`, `initialPosition`, `initialRotation`, and `initialFov` from `Main Camera` in `Awake()`/`Start()` so it never snaps on Play.
  - Default `SampleScene` camera pose: Position `(-46.2, 29, -35.5)`, Rotation `(0, 90.569, 0)`, FOV `60`.
  - Clamps horizontal motion inside the ground plane bounds and vertical motion safely above ground.
- **`DeviceSelectionController.cs` + `DeviceInspectorPanelUI.cs`**:
  - Hidden by default on Play start (`selectedDevice == null`).
  - Quick left-click (`< 6px` drag) on any device shows the translucent dark top-left card bound strictly to that instance's adapter (`MainPanelInspectorAdapter`, `McbInspectorAdapter`, `ContactorInspectorAdapter`, `MotorInspectorAdapter`, `PushButtonInspectorAdapter`).
  - Click empty space/`wall`/`Plane`, press `Esc`, or click `X` to dismiss.
- **`CircuitHUD.cs`**:
  - Compact top-right global toolbar with quick phase wire buttons (`+ L1`, `+ L2`, `+ L3`, `+ N`), selected wire actions (`Reset Auto (R)`, `Delete Wire (Del)`), `Clear All Wires`, and live `Active Load` / `FAULT` readout.

---

### 4.6 In-Game Warning & Fault Banner System

- **`CircuitWarningBanner.cs`**:
  - Renders translucent dark stacked alert cards at the **bottom-center of the Game view** (`[ERROR]` red, `[WARNING]` amber, `[INFO]` cyan) with individual dismiss `X` buttons.
  - Automatically displays:
    - **Short Circuit Faults** (persistent red error banner until fault is cleared).
    - **Invalid 3-Phase Motor Supply / Single-Phasing** (persistent amber warning showing exact detected phases, e.g., `L1 / - / L3`).
    - **Contactor Coil Drop-Out** (5s amber warning with exact reason when `A1`/`A2` loses continuity).
    - **Wiring Disputes** (duplicate wire blocked, terminal full, self-connection rejected, missing terminal, no free quick-wire pair).

---

## 5. Scene Devices & Exact Terminal Mapping

| Device GameObject | Mounting | Control Script | Terminals |
| :--- | :--- | :--- | :--- |
| `main-pannel` | Fixed | `MainPanelController` | `p1` (L1), `p2` (L2), `p3` (L3), `n` (N) |
| `3_pole_mcb_final` | `WallOnly` (`Mount_Point`) | `MCBController` + `McbLeverController` | `term_in_1..4`, `term_out_1..4` |
| `3_pole_contact` | `WallOnly` (`Mount_Point`) | `ContactorArmatureController` + `ContactorPlungerController` | `term_in_1..3`, `term_out_1..3`, `term_in_A1`, `term_in_A2`, `term_no_u`, `term_no_d`, `term_nc_u`, `term_nc_d` |
| `push_button_red` | `WallOnly` (`Mount_Point`) | `PushButtonController` (NC) | `term_in_1`, `term_out_1` |
| `push_button_green` | `WallOnly` (`Mount_Point`) | `PushButtonController` (NO) | `term_in_1`, `term_out_1` |
| `3_phase_Motor_final` | `GroundOnly` (`Mount_Point_ground`) | `ThreePhaseMotorController` | `term_In_1` (U), `term_In_2` (V), `term_In_3` (W) |

---

## 6. DOL Starter & Self-Holding (Latching) Control Circuit

### Power Circuit
```text
main-pannel p1 (L1) ──► MCB term_in_1 → term_out_1 ──► Contactor term_in_1 → term_out_1 ──► Motor term_In_1 (U)
main-pannel p2 (L2) ──► MCB term_in_2 → term_out_2 ──► Contactor term_in_2 → term_out_2 ──► Motor term_In_2 (V)
main-pannel p3 (L3) ──► MCB term_in_3 → term_out_3 ──► Contactor term_in_3 → term_out_3 ──► Motor term_In_3 (W)
main-pannel n  (N)  ──► MCB term_in_4 → term_out_4 ──► Contactor term_in_A2 (Neutral return)
```

### Control Circuit (Self-Holding Latch)
```text
L1 (from MCB term_out_1)
       │
       ▼
Red STOP Push Button (NC: term_in_1 → term_out_1)
       │
       ▼
    NODE X ────────────────────────┐
       │                           │
       ▼                           ▼
Green START (NO)            Contactor Aux NO
(term_in_1 → term_out_1)    (term_no_u → term_no_d)
       │                           │
       └──────────► NODE Y ◄───────┘
                      │
                      ▼
            Contactor term_in_A1 (Coil)
            Contactor term_in_A2 ──► Neutral (N)
```

### Expected Self-Holding Test Matrix

| Action | Expected Result |
| :--- | :--- |
| Turn Main Panel & MCB ON | Control supply ready at STOP input; contactor & motor remain OFF |
| Press / Hold `GREEN START` | Coil energizes, `Main` & `Aux NO (13-14)` close, motor spins UP |
| Release `GREEN START` | `Aux NO` holds `NODE X → NODE Y → A1` live; contactor & motor **stay ON** |
| Wait 10+ seconds | Contactor & motor remain ON indefinitely (no timer used) |
| Press `RED STOP` | NC opens, `A1` goes DEAD, coil drops, main & NO contacts open, motor coasts down |
| Release `RED STOP` | Contactor & motor remain OFF until `GREEN START` is pressed again |
| Turn MCB or Main Panel OFF | Coil drops immediately, motor stops |

---

## 7. Controls & Keyboard Shortcuts

| Input | Action |
| :--- | :--- |
| `W` / `A` / `S` / `D` or `Arrow Keys` | Move camera horizontally within ground bounds |
| `E` / `Space` / `PageUp` | Move camera UP |
| `Q` / `LeftCtrl` / `C` / `PageDown` | Move camera DOWN |
| Hold `Shift` + Move | Sprint camera movement |
| Right-Drag Mouse | Look around (`yaw` / `pitch`) |
| `Home` | Smoothly reset camera to starting pose |
| Left-Click 3D Device (`< 6px` drag) | Open top-left contextual Device Inspector panel |
| `Esc` / Click Empty Space / Panel `X` | Close Device Inspector panel |
| Left-Drag Terminal → Terminal | Create new routed 3D wire with live preview |
| Left-Click Wire | Select wire & display midpoint pill drag handles |
| Drag Pill Handle | Shift wire segment perpendicularly (`Shift` = depth axis) |
| Double-Click Wire or press `R` | Reset selected wire to auto-route |
| `Delete` / `Backspace` | Delete selected wire |
| `L` | Lock / unlock selected wire from manual handle edits |
| Drag Device Body | Slide `WallOnly` devices on `wall` or `GroundOnly` motor on `Plane` |

---

## 8. Setup & Running the Project

1. Clone the repository:
   ```bash
   git clone https://github.com/Shrinidhi857/VrAr-EL.git
   ```
2. Open the project folder in **Unity Hub** using **Unity `6000.6.3f1`** (or compatible Unity 6 URP release).
3. Open `Assets/Scenes/SampleScene.unity`.
4. *(Optional)* Run **Tools → Electrode → Wiring → Setup Modular Wiring System** to pre-attach all controllers and adapters in Edit Mode.
5. Press **Play** — `CircuitSceneBootstrapper` automatically configures any missing runtime components, terminal anchors, obstacle bounds, camera controller, HUD, and warning banner.

---

## 9. Debugging & Diagnostic Trace Tools

- **In-Game Warning Banner**: Automatically displays errors/warnings at the bottom-center of the Game View.
- **`debugCircuitTrace`**: Select `CircuitManager` → `PowerCircuitSimulator` in the Inspector and check **Debug Circuit Trace** to print periodic `[CircuitTrace]` snapshots showing Panel, MCB, Button (`START`/`STOP`), Contactor (`A1`, `A2`, `AuxNO`, `HoldingPathLive`, `IN`, `OUT`), and Motor (`Running`, `Phases`, `Dir`) states.
- **`[SelfHoldTrace]`**: Fires automatically in the Console whenever a contactor coil drops from energized to de-energized, printing each terminal's exact connected neighbor list (`A1->[...]`, `term_no_u->[...]`, `term_no_d->[...]`).
- **`debugHandles`**: Enable on `WireHandleGizmoController` to log drag start, step insertion, and delta vectors.
- **Scene Gizmos**: `TerminalAnchor` draws yellow/green `ExitNormal` arrows and cyan `terminalKeepoutRadius` spheres in the Scene view.

---

## 10. Known Issues & Common Wiring Mistakes

1. **Contactor drops out immediately when releasing `GREEN START`**
   - **Cause**: Connecting `term_no_u` to **Green button terminal 2** instead of **Green button terminal 1 / Red button terminal 2 (`NODE X`)**. That puts the NO contact on the switched side of START instead of in parallel with it.
   - **Fix**: Connect `term_no_u` → `NODE X` (Red STOP out / Green START in) and `term_no_d` → `NODE Y` (Green START out / `term_in_A1`).
2. **Motor shows `STOPPED` with warning banner (`L1 / - / L3`)**
   - **Cause**: Single-phasing or missing wire on one of `term_In_1..3`. Verify all 3 distinct phases pass through closed MCB and Contactor poles.
3. **Motor spins backwards**
   - **Cause**: Swapped phase sequence (e.g., `L1 / L3 / L2`). Swap any two motor phase leads (or toggle `invertAxis` on `ThreePhaseMotorController` if the imported FBX orientation is flipped).
4. **Unity 6 Editor assertion `Mismatched state in DefaultScenario, was Stopping but expected Idle`**
   - **Cause**: Internal Unity 6 Play Mode package assertion caused by domain reload while exiting Play Mode. Clear the Console and press Play again (or restart Unity if it repeats).

---

## 11. Future Enhancements

- Thermal overload relay model with adjustable trip current curve and manual reset.
- Star-Delta starter and Forward/Reverse interlocked contactor presets.
- Save/load circuit topologies as JSON presets.
- Live animated current-flow chevrons and per-wire voltage/phase tooltips on hover.
- VR/XR controller ray-interactor support built on the existing `WireInteractionController` and `DeviceSelectionController` interfaces.
