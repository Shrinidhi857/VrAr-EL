using UnityEngine;
using Electrode.Breaker;
using Electrode.Devices;
using Electrode.Interaction;
using Electrode.Mounting;
using Electrode.Simulation;
using Electrode.UI;
using Electrode.UI.DeviceInspector;
using Electrode.UI.DeviceInspector.Adapters;
using Electrode.Wiring;
using Electrode.Wiring.Core;
using Electrode.Wiring.Editing;
using Electrode.Wiring.Integration;

namespace Electrode.Simulation
{
    /// <summary>
    /// Automatically configures the Universal 3D scene at runtime (and via Editor menu)
    /// without altering or removing any existing models in the scene.
    /// </summary>
    public static class CircuitSceneBootstrapper
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnAfterSceneLoad()
        {
            SetupScene();
        }

        public static void SetupScene()
        {
            // 1. Main Panel (3-Phase current input)
            MainPanelController mainPanel = Object.FindFirstObjectByType<MainPanelController>();
            if (mainPanel == null)
            {
                GameObject panelObj = FindSceneObjectByNameOrChild("main-pannel", "Panel_Assembly");
                if (panelObj != null)
                {
                    mainPanel = panelObj.AddComponent<MainPanelController>();
                }
            }
            if (mainPanel != null)
            {
                mainPanel.DiscoverAndConfigureTerminals();
                if (mainPanel.GetComponent<MainPanelInspectorAdapter>() == null)
                    mainPanel.gameObject.AddComponent<MainPanelInspectorAdapter>();
                SurfaceMountConstraint existingMount = mainPanel.GetComponent<SurfaceMountConstraint>();
                if (existingMount != null)
                {
                    if (Application.isPlaying) Object.Destroy(existingMount);
                    else Object.DestroyImmediate(existingMount);
                }
                EnsureDeviceCollider(mainPanel.gameObject);
            }

            // 2. 4-Pole MCB (3_pole_mcb_final)
            MCBController mcb = Object.FindFirstObjectByType<MCBController>();
            if (mcb == null)
            {
                GameObject mcbObj = FindSceneObjectByNameOrChild("3_pole_mcb_final", "mcb_pivot");
                if (mcbObj != null)
                {
                    mcb = mcbObj.AddComponent<MCBController>();
                }
            }
            if (mcb != null)
            {
                mcb.AutoDiscoverTerminalsIfEmpty();
                if (mcb.GetComponent<McbInspectorAdapter>() == null)
                    mcb.gameObject.AddComponent<McbInspectorAdapter>();
                EnsureMountConstraint(mcb.gameObject, MountSurfaceType.WallOnly);
                EnsureDeviceCollider(mcb.gameObject);
            }

            // 3. 3-Pole Contactor (3_pole_contactor / 3_pole_contact)
            ContactorArmatureController contactor = Object.FindFirstObjectByType<ContactorArmatureController>();
            if (contactor == null)
            {
                GameObject contObj = FindSceneObjectByNameOrChild("3_pole_contactor", ContactorArmatureController.ARMATURE_NODE_NAME)
                                  ?? FindSceneObjectByNameOrChild("3_pole_contact", ContactorArmatureController.ARMATURE_NODE_NAME);
                if (contObj != null)
                {
                    contactor = contObj.AddComponent<ContactorArmatureController>();
                }
            }
            if (contactor != null)
            {
                contactor.InitializeArmature();
                contactor.DiscoverContactorTerminals();
                if (contactor.GetComponent<ContactorInspectorAdapter>() == null)
                    contactor.gameObject.AddComponent<ContactorInspectorAdapter>();
                EnsureMountConstraint(contactor.gameObject, MountSurfaceType.WallOnly);
                EnsureDeviceCollider(contactor.gameObject);
            }

            // 3c. 3-Phase Induction Motor (3_phase_Motor_final)
            ThreePhaseMotorController motor = Object.FindFirstObjectByType<ThreePhaseMotorController>();
            if (motor == null)
            {
                GameObject motorObj = FindSceneObjectByNameOrChild("3_phase_Motor_final", "shaft");
                if (motorObj != null)
                {
                    motor = motorObj.AddComponent<ThreePhaseMotorController>();
                }
            }
            if (motor != null)
            {
                motor.DiscoverShaftAndTerminals();
                if (motor.GetComponent<MotorInspectorAdapter>() == null)
                    motor.gameObject.AddComponent<MotorInspectorAdapter>();
                EnsureMountConstraint(motor.gameObject, MountSurfaceType.GroundOnly);
                EnsureDeviceCollider(motor.gameObject);
            }

            // 3d. Push Buttons (push_button_red, push_button_green)
            SetupPushButton("push_button_red", isNc: true);
            SetupPushButton("push_button_green", isNc: false);

            // 3b. Ensure TerminalAnchor on every TerminalPoint
            TerminalPoint[] allPoints = Object.FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
            for (int i = 0; i < allPoints.Length; i++)
            {
                TerminalPoint tp = allPoints[i];
                if (tp == null) continue;
                TerminalAnchor anchor = tp.GetComponent<TerminalAnchor>() ?? tp.gameObject.AddComponent<TerminalAnchor>();
                anchor.SyncFromTerminalPoint();
            }

            // 4. CircuitManager (Simulator, Modular Wiring System, HUD)
            PowerCircuitSimulator sim = Object.FindFirstObjectByType<PowerCircuitSimulator>();
            GameObject managerObj = sim != null ? sim.gameObject : GameObject.Find("CircuitManager");
            if (managerObj == null)
            {
                managerObj = new GameObject("CircuitManager");
            }

            if (sim == null) sim = managerObj.AddComponent<PowerCircuitSimulator>();
            sim.DiscoverDevices();

            if (managerObj.GetComponent<WireHandleGizmoController>() == null && Object.FindFirstObjectByType<WireHandleGizmoController>() == null)
            {
                managerObj.AddComponent<WireHandleGizmoController>();
            }

            WireNetworkManager netMgr = managerObj.GetComponent<WireNetworkManager>() ?? Object.FindFirstObjectByType<WireNetworkManager>();
            if (netMgr == null) netMgr = managerObj.AddComponent<WireNetworkManager>();
            netMgr.RefreshObstacleBounds();
            netMgr.AutoCalibrateForSceneScale();

            if (managerObj.GetComponent<CircuitWireBridge>() == null && Object.FindFirstObjectByType<CircuitWireBridge>() == null)
            {
                managerObj.AddComponent<CircuitWireBridge>();
            }

            if (managerObj.GetComponent<WireInteractionController>() == null && Object.FindFirstObjectByType<WireInteractionController>() == null)
            {
                managerObj.AddComponent<WireInteractionController>();
            }

            if (managerObj.GetComponent<CircuitHUD>() == null && Object.FindFirstObjectByType<CircuitHUD>() == null)
            {
                managerObj.AddComponent<CircuitHUD>();
            }

            if (managerObj.GetComponent<CircuitWarningBanner>() == null && Object.FindFirstObjectByType<CircuitWarningBanner>() == null)
            {
                managerObj.AddComponent<CircuitWarningBanner>();
            }

            if (managerObj.GetComponent<DeviceSelectionController>() == null && Object.FindFirstObjectByType<DeviceSelectionController>() == null)
            {
                managerObj.AddComponent<DeviceSelectionController>();
            }

            if (managerObj.GetComponent<DeviceInspectorPanelUI>() == null && Object.FindFirstObjectByType<DeviceInspectorPanelUI>() == null)
            {
                managerObj.AddComponent<DeviceInspectorPanelUI>();
            }

            if (managerObj.GetComponent<WallDragController>() == null && Object.FindFirstObjectByType<WallDragController>() == null)
            {
                managerObj.AddComponent<WallDragController>();
            }

            // 5. Camera movement within ground plane
            Camera cam = Camera.main;
            if (cam != null && cam.GetComponent<GroundPlaneCameraController>() == null)
            {
                cam.gameObject.AddComponent<GroundPlaneCameraController>();
            }
        }

        private static void SetupPushButton(string buttonName, bool isNc)
        {
            GameObject btnObj = GameObject.Find(buttonName);
            if (btnObj == null) return;

            PushButtonController pb = btnObj.GetComponent<PushButtonController>() ?? btnObj.AddComponent<PushButtonController>();
            pb.IsNormallyClosed = isNc;
            pb.DiscoverCapAndTerminals();

            if (btnObj.GetComponent<PushButtonInspectorAdapter>() == null)
                btnObj.AddComponent<PushButtonInspectorAdapter>();

            EnsureMountConstraint(btnObj, MountSurfaceType.WallOnly);
            EnsureDeviceCollider(btnObj);
        }

        private static void EnsureMountConstraint(GameObject deviceRoot, MountSurfaceType surfaceType)
        {
            if (deviceRoot == null) return;
            SurfaceMountConstraint constraint = deviceRoot.GetComponent<SurfaceMountConstraint>()
                                             ?? deviceRoot.AddComponent<SurfaceMountConstraint>();
            constraint.Configure(surfaceType);
        }

        private static void EnsureDeviceCollider(GameObject deviceRoot)
        {
            if (deviceRoot == null) return;
            if (deviceRoot.GetComponent<Collider>() != null) return;

            Renderer[] rends = deviceRoot.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return;

            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
            {
                if (rends[i].gameObject.name.Contains("Highlight")) continue;
                b.Encapsulate(rends[i].bounds);
            }

            BoxCollider bc = deviceRoot.AddComponent<BoxCollider>();
            bc.center = deviceRoot.transform.InverseTransformPoint(b.center);
            Vector3 lossy = deviceRoot.transform.lossyScale;
            bc.size = new Vector3(
                Mathf.Abs(b.size.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x))),
                Mathf.Abs(b.size.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y))),
                Mathf.Abs(b.size.z / Mathf.Max(0.0001f, Mathf.Abs(lossy.z)))
            );
        }

        private static void CalibrateWireSpawner(WireSpawner spawner)
        {
            if (spawner == null) return;

            TerminalPoint[] terms = Object.FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
            float minPositiveDist = float.MaxValue;

            for (int i = 0; i < terms.Length; i++)
            {
                for (int j = i + 1; j < terms.Length; j++)
                {
                    if (terms[i].ParentDevice != terms[j].ParentDevice) continue;
                    float d = Vector3.Distance(terms[i].SnapPosition, terms[j].SnapPosition);
                    if (d > 0.005f && d < minPositiveDist)
                    {
                        minPositiveDist = d;
                    }
                }
            }

            if (minPositiveDist < float.MaxValue)
            {
                float wireRadius = Mathf.Clamp(minPositiveDist * 0.09f, 0.002f, 0.025f);
                float snapThresh = Mathf.Clamp(minPositiveDist * 0.45f, 0.02f, 0.25f);
                spawner.SetAutoDimensions(wireRadius, snapThresh);
            }
        }

        private static GameObject FindSceneObjectByNameOrChild(string exactOrPartialName, string uniqueChildName)
        {
            GameObject byName = GameObject.Find(exactOrPartialName);
            if (byName != null) return byName;

            Transform[] allTransforms = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t.name.Equals(uniqueChildName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return t.root != null ? t.root.gameObject : t.gameObject;
                }
            }
            return null;
        }
    }
}
