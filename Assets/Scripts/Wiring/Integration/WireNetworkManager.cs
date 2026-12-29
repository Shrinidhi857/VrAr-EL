using System.Collections.Generic;
using UnityEngine;
using Electrode.UI;
using Electrode.Wiring.Core;
using Electrode.Wiring.Editing;
using Electrode.Wiring.MeshGen;
using Electrode.Wiring.Routing;

namespace Electrode.Wiring.Integration
{
    /// <summary>
    /// Owns all active routed wires (WireData + WireInstanceView), manages lane reservations,
    /// obstacle bounding boxes, incremental rerouting, and exposes clean methods for UI & interaction.
    /// </summary>
    public class WireNetworkManager : MonoBehaviour
    {
        [Header("Wire Geometry Settings")]
        [Tooltip("3D cylinder radius of each wire (noticeably thick and readable in Game view).")]
        [SerializeField] private float wireRadius = 0.045f;
        [SerializeField] private float cornerRadius = 0.10f;
        [Range(8, 24)] [SerializeField] private int segmentSides = 14;
        [SerializeField] private float exitStubLength = 0.22f;
        [SerializeField] private float entryStubLength = 0.22f;
        [SerializeField] private float terminalKeepoutRadius = 0.14f;
        [SerializeField] private float bodyPadding = 0.20f;
        [SerializeField] private float minWireSeparation = 0.12f;
        [SerializeField] private bool enforceLaneSeparationOnDrag = true;
        [SerializeField] private bool showDirectionArrows = true;

        [Header("Validation")]
        [SerializeField] private bool preventDuplicateConnections = true;

        [Header("Obstacle Sources (Auto-discovered if empty)")]
        [SerializeField] private List<GameObject> obstacleObjects = new List<GameObject>();

        private readonly List<WireInstanceView> activeWires = new List<WireInstanceView>(32);
        private readonly List<Bounds> cachedObstacles = new List<Bounds>(16);
        private readonly List<TerminalAnchor> cachedAnchors = new List<TerminalAnchor>(32);
        private readonly LaneReservationTable laneTable = new LaneReservationTable();
        private readonly WireMaterialLibrary materialLibrary = new WireMaterialLibrary();
        private OrthogonalLaneRouter router;

        private WireHandleGizmoController handleGizmo;
        private WireInstanceView selectedWire;
        private WireInstanceView previewWire;
        private WireData previewData;

        public IReadOnlyList<WireInstanceView> ActiveWires => activeWires;
        public WireInstanceView SelectedWire => selectedWire;
        public float WireRadius => wireRadius;

        private void Awake()
        {
            handleGizmo = GetComponent<WireHandleGizmoController>() ?? FindFirstObjectByType<WireHandleGizmoController>();
            if (handleGizmo == null) handleGizmo = gameObject.AddComponent<WireHandleGizmoController>();

            router = new OrthogonalLaneRouter(exitStubLength, minWireSeparation, terminalKeepoutRadius);
            router.Configure(exitStubLength, entryStubLength, minWireSeparation, terminalKeepoutRadius);
            if (handleGizmo != null)
            {
                handleGizmo.ConfigureSeparation(enforceLaneSeparationOnDrag, minWireSeparation, activeWires);
            }
            RefreshObstacleBounds();
            AutoCalibrateForSceneScale();
        }

        private void Update()
        {
            // Rebuild only wires whose terminals actually moved
            bool anyMoved = false;
            for (int i = 0; i < activeWires.Count; i++)
            {
                WireInstanceView view = activeWires[i];
                if (view != null && view.HaveTerminalsMoved())
                {
                    anyMoved = true;
                    break;
                }
            }

            if (anyMoved)
            {
                RerouteAllAutoWires();
            }
        }

        public void AutoCalibrateForSceneScale()
        {
            TerminalAnchor[] anchors = FindObjectsByType<TerminalAnchor>(FindObjectsSortMode.None);
            float minPositiveDist = float.MaxValue;

            for (int i = 0; i < anchors.Length; i++)
            {
                for (int j = i + 1; j < anchors.Length; j++)
                {
                    if (anchors[i].DeviceRoot != anchors[j].DeviceRoot) continue;
                    float d = Vector3.Distance(anchors[i].WorldPosition, anchors[j].WorldPosition);
                    if (d > 0.005f && d < minPositiveDist)
                    {
                        minPositiveDist = d;
                    }
                }
            }

            if (minPositiveDist < float.MaxValue)
            {
                wireRadius = Mathf.Clamp(minPositiveDist * 0.20f, 0.025f, 0.09f);
                cornerRadius = Mathf.Clamp(wireRadius * 2.2f, 0.04f, 0.22f);
                minWireSeparation = Mathf.Max(wireRadius * 2.5f + 0.02f, 0.08f);
                terminalKeepoutRadius = Mathf.Max(wireRadius * 2.8f, 0.10f);
                bodyPadding = Mathf.Max(wireRadius * 2.5f, 0.15f);
                exitStubLength = Mathf.Clamp(minPositiveDist * 0.45f, 0.15f, 0.35f);
                entryStubLength = exitStubLength;

                router.Configure(exitStubLength, entryStubLength, minWireSeparation, terminalKeepoutRadius);
                laneTable.SetQuantizeStep(Mathf.Max(0.10f, minWireSeparation * 1.8f));

                if (handleGizmo != null)
                {
                    handleGizmo.SetHandleRadius(wireRadius * 1.35f);
                    handleGizmo.ConfigureSeparation(enforceLaneSeparationOnDrag, minWireSeparation, activeWires, cachedObstacles);
                }

                for (int i = 0; i < anchors.Length; i++)
                {
                    anchors[i].SetStubAndKeepout(exitStubLength, entryStubLength, terminalKeepoutRadius);
                }
            }
        }

        public void RefreshObstacleBounds()
        {
            // Collect padded device body bounds ONLY for circuit devices (never wall, Plane, or ground)
            cachedObstacles.Clear();

            if (obstacleObjects.Count == 0)
            {
                TryAddObstacleByName("3_pole_mcb_final");
                TryAddObstacleByName("3_pole_contact");
                TryAddObstacleByName("3_pole_contactor");
                TryAddObstacleByName("main-pannel");
                TryAddObstacleByName("3_phase_Motor_final");
                TryAddObstacleByName("push_button_red");
                TryAddObstacleByName("push_button_green");
            }

            float pad = Mathf.Max(bodyPadding, wireRadius * 2.5f);

            for (int i = 0; i < obstacleObjects.Count; i++)
            {
                GameObject go = obstacleObjects[i];
                if (go == null) continue;

                string lower = go.name.ToLowerInvariant();
                if (lower == "wall" || lower == "plane" || lower == "ground") continue;

                Renderer[] rends = go.GetComponentsInChildren<Renderer>();
                if (rends.Length == 0) continue;

                Bounds combined = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++)
                {
                    if (rends[r].gameObject.name.Contains("Highlight")) continue;
                    combined.Encapsulate(rends[r].bounds);
                }

                combined.Expand(pad * 2f);
                cachedObstacles.Add(combined);
            }

            cachedAnchors.Clear();
            TerminalAnchor[] found = FindObjectsByType<TerminalAnchor>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                cachedAnchors.Add(found[i]);
            }
            if (router != null)
            {
                router.SetTerminalKeepouts(cachedAnchors);
            }
            if (handleGizmo != null)
            {
                handleGizmo.ConfigureSeparation(enforceLaneSeparationOnDrag, minWireSeparation, activeWires, cachedObstacles);
            }
        }

        private void TryAddObstacleByName(string objName)
        {
            GameObject go = GameObject.Find(objName);
            if (go != null && !obstacleObjects.Contains(go))
            {
                obstacleObjects.Add(go);
            }
        }

        public bool HasConnectionBetween(TerminalAnchor a, TerminalAnchor b)
        {
            for (int i = 0; i < activeWires.Count; i++)
            {
                WireData d = activeWires[i] != null ? activeWires[i].Data : null;
                if (d == null) continue;
                if ((d.startTerminal == a && d.endTerminal == b) ||
                    (d.startTerminal == b && d.endTerminal == a))
                {
                    return true;
                }
            }
            return false;
        }

        public WireInstanceView CreateWire(TerminalAnchor start, TerminalAnchor end, WirePhase phase)
        {
            if (start == null || end == null)
            {
                CircuitWarningBanner.Show("Invalid wire connection: start or end terminal is missing.", AlertSeverity.Warning, 4f, "wire_null");
                return null;
            }
            if (start == end)
            {
                CircuitWarningBanner.Show("Cannot connect a terminal to itself.", AlertSeverity.Warning, 4f, "wire_self");
                return null;
            }
            if (start.IsFull || end.IsFull)
            {
                string fullName = start.IsFull ? start.DisplayLabel : end.DisplayLabel;
                CircuitWarningBanner.Show($"Terminal '{fullName}' is full (max connections reached).", AlertSeverity.Warning, 4f, "wire_full");
                return null;
            }
            if (!start.CanConnectTo(end))
            {
                CircuitWarningBanner.Show($"Cannot connect '{start.DisplayLabel}' to '{end.DisplayLabel}'.", AlertSeverity.Warning, 4f, "wire_blocked");
                return null;
            }
            if (preventDuplicateConnections && HasConnectionBetween(start, end))
            {
                CircuitWarningBanner.Show($"Duplicate wire blocked: '{start.DisplayLabel}' and '{end.DisplayLabel}' are already connected.", AlertSeverity.Warning, 4f, "wire_dup");
                return null;
            }

            RefreshObstacleBounds();

            WireData data = new WireData(phase, start, end, wireRadius, cornerRadius)
            {
                showDirectionArrow = showDirectionArrows
            };

            GameObject go = new GameObject($"Wire_{phase}_{data.wireId}");
            go.transform.SetParent(transform, true);

            WireInstanceView view = go.AddComponent<WireInstanceView>();
            view.Initialize(data, materialLibrary, segmentSides, preview: false);

            start.RegisterWire(data.wireId);
            end.RegisterWire(data.wireId);
            activeWires.Add(view);

            ComputeAndApplyRoute(view);
            WireEventBus.PublishCreated(data);
            return view;
        }

        /// <summary>
        /// Spawns a quick wire from the first available unoccupied terminal matching the phase (for HUD buttons).
        /// </summary>
        public WireInstanceView SpawnQuickWireForPhase(WirePhase phase)
        {
            TerminalAnchor[] anchors = FindObjectsByType<TerminalAnchor>(FindObjectsSortMode.None);
            TerminalAnchor start = null;
            TerminalAnchor end = null;

            for (int i = 0; i < anchors.Length; i++)
            {
                if (anchors[i].IsFull) continue;
                if (anchors[i].PhaseHint == phase && anchors[i].LinkedTerminalPoint != null &&
                    anchors[i].LinkedTerminalPoint.DeviceType == TerminalDeviceType.MainPanel)
                {
                    start = anchors[i];
                    break;
                }
            }

            if (start == null)
            {
                for (int i = 0; i < anchors.Length; i++)
                {
                    if (!anchors[i].IsFull && anchors[i].PhaseHint == phase)
                    {
                        start = anchors[i];
                        break;
                    }
                }
            }

            if (start != null)
            {
                for (int i = 0; i < anchors.Length; i++)
                {
                    if (anchors[i] == start || anchors[i].IsFull) continue;
                    if (anchors[i].DeviceRoot != start.DeviceRoot && anchors[i].PhaseHint == phase && !HasConnectionBetween(start, anchors[i]))
                    {
                        end = anchors[i];
                        break;
                    }
                }
            }

            if (start != null && end != null)
            {
                return CreateWire(start, end, phase);
            }

            string msg = $"No matching unoccupied terminal pair found for {phase}. Click & drag directly between any two terminals.";
            Debug.LogWarning($"[WireNetworkManager] {msg}");
            CircuitWarningBanner.Show(msg, AlertSeverity.Info, 4.5f, $"quick_wire_{phase}");
            return null;
        }

        public void BeginPreviewWire(TerminalAnchor start, WirePhase phase)
        {
            EndPreviewWire();
            if (start == null) return;

            RefreshObstacleBounds();

            previewData = new WireData(phase, start, null, wireRadius, cornerRadius)
            {
                showDirectionArrow = showDirectionArrows
            };

            GameObject go = new GameObject($"WirePreview_{phase}");
            go.transform.SetParent(transform, true);

            previewWire = go.AddComponent<WireInstanceView>();
            previewWire.Initialize(previewData, materialLibrary, segmentSides, preview: true);
        }

        public void UpdatePreviewWire(Vector3 endPos, Vector3 endNormal)
        {
            if (previewWire == null || previewData == null || previewData.startTerminal == null) return;

            laneTable.ReleaseWire(previewData.wireId);
            router.ComputeRoute(
                previewData,
                previewData.startTerminal.WorldPosition,
                previewData.startTerminal.OutwardNormal,
                endPos,
                endNormal,
                cachedObstacles,
                laneTable,
                previewData.autoWaypoints);

            previewWire.RebuildFromData();
        }

        public void EndPreviewWire()
        {
            if (previewData != null)
            {
                laneTable.ReleaseWire(previewData.wireId);
                previewData = null;
            }
            if (previewWire != null)
            {
                Destroy(previewWire.gameObject);
                previewWire = null;
            }
        }

        public void SelectWire(WireInstanceView view)
        {
            if (selectedWire == view) return;
            if (selectedWire != null) selectedWire.SetSelected(false);

            selectedWire = view;
            if (selectedWire != null) selectedWire.SetSelected(true);

            if (handleGizmo != null)
            {
                if (selectedWire != null) handleGizmo.ShowHandlesFor(selectedWire);
                else handleGizmo.ClearHandles();
            }

            WireEventBus.PublishSelected(selectedWire != null ? selectedWire.Data : null);
        }

        public void ResetWireToAutoRoute(WireInstanceView view)
        {
            if (view == null || view.Data == null) return;
            view.Data.autoRoute = true;
            ComputeAndApplyRoute(view);
            if (selectedWire == view && handleGizmo != null)
            {
                handleGizmo.ShowHandlesFor(view);
            }
            WireEventBus.PublishRerouted(view.Data);
        }

        public void DeleteWire(WireInstanceView view)
        {
            if (view == null) return;
            if (selectedWire == view) SelectWire(null);

            WireData data = view.Data;
            if (data != null)
            {
                laneTable.ReleaseWire(data.wireId);
                if (data.startTerminal != null) data.startTerminal.UnregisterWire(data.wireId);
                if (data.endTerminal != null) data.endTerminal.UnregisterWire(data.wireId);
                WireEventBus.PublishDeleted(data.wireId);
            }

            activeWires.Remove(view);
            Destroy(view.gameObject);
            RerouteAllAutoWires();
        }

        public void ClearAllWires()
        {
            SelectWire(null);
            EndPreviewWire();
            laneTable.Clear();

            for (int i = activeWires.Count - 1; i >= 0; i--)
            {
                WireInstanceView view = activeWires[i];
                if (view != null)
                {
                    if (view.Data != null)
                    {
                        if (view.Data.startTerminal != null) view.Data.startTerminal.UnregisterWire(view.Data.wireId);
                        if (view.Data.endTerminal != null) view.Data.endTerminal.UnregisterWire(view.Data.wireId);
                    }
                    Destroy(view.gameObject);
                }
            }
            activeWires.Clear();
        }

        public void RerouteAllAutoWires()
        {
            RefreshObstacleBounds();
            laneTable.Clear();

            for (int i = 0; i < activeWires.Count; i++)
            {
                WireInstanceView view = activeWires[i];
                if (view == null || view.Data == null || !view.Data.IsValid) continue;

                if (view.Data.autoRoute)
                {
                    ComputeAndApplyRoute(view);
                }
                else
                {
                    // Manually edited wires stay permanently attached to both model terminals
                    view.PinEndpointsToTerminals();
                    view.RebuildFromData();
                }
            }

            if (selectedWire != null && handleGizmo != null)
            {
                handleGizmo.RefreshHandlePositions();
            }
        }

        private void ComputeAndApplyRoute(WireInstanceView view)
        {
            if (view == null || view.Data == null || !view.Data.IsValid) return;

            WireData data = view.Data;
            laneTable.ReleaseWire(data.wireId);

            router.ComputeRoute(
                data,
                data.startTerminal.WorldPosition,
                data.startTerminal.OutwardNormal,
                data.endTerminal.WorldPosition,
                data.endTerminal.OutwardNormal,
                cachedObstacles,
                laneTable,
                data.autoWaypoints);

            view.RebuildFromData();
        }
    }
}
