using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Electrode.Breaker;
using Electrode.Devices;
using Electrode.UI;
using Electrode.Wiring;

namespace Electrode.Simulation
{
    /// <summary>
    /// Authoritative multi-pass BFS electrical circuit simulator.
    /// - Resets ALL terminal &amp; wire electrical flags at the start of every BFS pass.
    /// - Propagates ONLY from active MainPanelController sources (L1, L2, L3, N).
    /// - Evaluates Contactor coils (A1/A2) purely from the solved graph (combinational, no sticky latch).
    /// - Converges in up to 3 iterations so coil -> contacts -> holding circuit -> motor settle in one tick.
    /// </summary>
    public class PowerCircuitSimulator : MonoBehaviour
    {
        [Header("Scene Devices")]
        [SerializeField] private MainPanelController mainPanel;
        [SerializeField] private MCBController mcb;
        [SerializeField] private ContactorArmatureController contactor;

        [Header("Fault Detection")]
        [SerializeField] private bool autoTripOnShortCircuit = true;

        [Header("Debug Trace")]
        [SerializeField] private bool debugCircuitTrace = false;
        [SerializeField] private float debugTraceInterval = 1.0f;

        [Header("Telemetry")]
        [SerializeField] private bool isShortCircuitFault = false;
        [SerializeField] private string faultMessage = "";
        [SerializeField] private float totalLoadCurrent = 0.0f;

        public MainPanelController MainPanel => mainPanel;
        public MCBController MCB => mcb;
        public ContactorArmatureController Contactor => contactor;
        public bool IsShortCircuitFault => isShortCircuitFault;
        public string FaultMessage => faultMessage;
        public float TotalLoadCurrent => totalLoadCurrent;
        public bool DebugCircuitTrace { get => debugCircuitTrace; set => debugCircuitTrace = value; }

        public event Action OnCircuitEvaluated;
        public event Action<List<(TerminalPoint a, TerminalPoint b)>> OnCollectExternalEdges;

        private readonly Dictionary<TerminalPoint, List<TerminalPoint>> adjacency
            = new Dictionary<TerminalPoint, List<TerminalPoint>>();
        private readonly Dictionary<TerminalPoint, string> visitedPhase
            = new Dictionary<TerminalPoint, string>();
        private readonly Queue<TerminalPoint> bfsQueue = new Queue<TerminalPoint>();
        private readonly List<(TerminalPoint a, TerminalPoint b)> tempPairs
            = new List<(TerminalPoint a, TerminalPoint b)>();
        private readonly List<(TerminalPoint a, TerminalPoint b)> externalEdges
            = new List<(TerminalPoint a, TerminalPoint b)>();
        private readonly StringBuilder traceSb = new StringBuilder(512);
        private float nextTraceTime = 0f;

        private void Awake()
        {
            DiscoverDevices();
        }

        public void DiscoverDevices()
        {
            if (mainPanel == null) mainPanel = FindFirstObjectByType<MainPanelController>();
            if (mcb == null) mcb = FindFirstObjectByType<MCBController>();
            if (contactor == null) contactor = FindFirstObjectByType<ContactorArmatureController>();
        }

        private void Start()
        {
            DiscoverDevices();
            EvaluateCircuit();
        }

        private void Update()
        {
            EvaluateCircuit();
        }

        public void NotifyCircuitDirty()
        {
            EvaluateCircuit();
        }

        private void AddEdge(TerminalPoint a, TerminalPoint b)
        {
            if (a == null || b == null || a == b) return;

            if (!adjacency.TryGetValue(a, out var listA))
            {
                listA = new List<TerminalPoint>(4);
                adjacency[a] = listA;
            }
            if (!listA.Contains(b)) listA.Add(b);

            if (!adjacency.TryGetValue(b, out var listB))
            {
                listB = new List<TerminalPoint>(4);
                adjacency[b] = listB;
            }
            if (!listB.Contains(a)) listB.Add(a);
        }

        public void EvaluateCircuit()
        {
            isShortCircuitFault = false;
            faultMessage = "";
            totalLoadCurrent = 0f;

            TerminalPoint[] allTerminals = FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
            CylindricalWire[] allWires = FindObjectsByType<CylindricalWire>(FindObjectsSortMode.None);
            MCBController[] allMcbs = FindObjectsByType<MCBController>(FindObjectsSortMode.None);
            ContactorArmatureController[] allContactors = FindObjectsByType<ContactorArmatureController>(FindObjectsSortMode.None);
            MainPanelController[] panels = FindObjectsByType<MainPanelController>(FindObjectsSortMode.None);

            // Collect external modular wires & closed push buttons once per solve
            externalEdges.Clear();
            OnCollectExternalEdges?.Invoke(externalEdges);

            // Fixed-point BFS loop (converges coil -> contact flip -> downstream motor within one tick)
            const int maxIterations = 3;
            for (int iter = 0; iter < maxIterations; iter++)
            {
                isShortCircuitFault = false;
                faultMessage = "";

                // 1. Reset ALL terminal states before propagating
                for (int i = 0; i < allTerminals.Length; i++)
                {
                    allTerminals[i].SetElectricalState(false, 0f, "");
                }

                // 2. Build conductive adjacency graph
                adjacency.Clear();
                visitedPhase.Clear();
                bfsQueue.Clear();

                for (int i = 0; i < allWires.Length; i++)
                {
                    CylindricalWire wire = allWires[i];
                    if (wire != null && wire.IsFullyConnected)
                    {
                        AddEdge(wire.EndA.SnappedTerminal, wire.EndB.SnappedTerminal);
                    }
                }

                for (int i = 0; i < externalEdges.Count; i++)
                {
                    AddEdge(externalEdges[i].a, externalEdges[i].b);
                }

                for (int m = 0; m < allMcbs.Length; m++)
                {
                    MCBController breaker = allMcbs[m];
                    if (breaker == null || !breaker.IsClosed) continue;

                    var poles = breaker.Poles;
                    for (int p = 0; p < poles.Count; p++)
                    {
                        if (poles[p].inputTerminal != null && poles[p].outputTerminal != null)
                        {
                            AddEdge(poles[p].inputTerminal, poles[p].outputTerminal);
                        }
                    }
                }

                for (int c = 0; c < allContactors.Length; c++)
                {
                    ContactorArmatureController cont = allContactors[c];
                    if (cont == null) continue;
                    if (cont.TermA1 == null || cont.TermA2 == null || cont.TermNoU == null || cont.TermNoD == null)
                    {
                        cont.DiscoverContactorTerminals();
                    }
                    tempPairs.Clear();
                    cont.GetConductivePairs(tempPairs);
                    for (int p = 0; p < tempPairs.Count; p++)
                    {
                        AddEdge(tempPairs[p].a, tempPairs[p].b);
                    }
                }

                // 3. Seed BFS from active MainPanelController(s)
                for (int i = 0; i < panels.Length; i++)
                {
                    MainPanelController panel = panels[i];
                    if (panel == null || !panel.IsPowerOn) continue;

                    var sources = panel.GetSourceTerminals();
                    for (int s = 0; s < sources.Count; s++)
                    {
                        var (term, phase, volt) = sources[s];
                        if (term == null) continue;

                        bool energized = phase != "N" && volt > 0f;
                        term.SetElectricalState(energized, volt, phase);
                        visitedPhase[term] = phase;
                        bfsQueue.Enqueue(term);
                    }
                }

                // 4. BFS propagation
                while (bfsQueue.Count > 0)
                {
                    TerminalPoint curr = bfsQueue.Dequeue();
                    if (!adjacency.TryGetValue(curr, out var neighbors)) continue;

                    string currPhase = visitedPhase[curr];
                    bool currEnergized = curr.IsEnergized;
                    float currVolt = curr.Voltage;

                    for (int i = 0; i < neighbors.Count; i++)
                    {
                        TerminalPoint next = neighbors[i];
                        if (visitedPhase.TryGetValue(next, out string existingPhase))
                        {
                            if (existingPhase != currPhase)
                            {
                                isShortCircuitFault = true;
                                faultMessage = $"Short Circuit: {currPhase} connected to {existingPhase}!";
                            }
                            continue;
                        }

                        visitedPhase[next] = currPhase;
                        next.SetElectricalState(currEnergized, currVolt, currPhase);
                        bfsQueue.Enqueue(next);
                    }
                }

                // 5. Combinational coil evaluation from solved A1/A2 terminals
                bool anyContactorChanged = false;
                for (int c = 0; c < allContactors.Length; c++)
                {
                    ContactorArmatureController cont = allContactors[c];
                    if (cont == null) continue;

                    bool coilShouldEnergize = cont.EvaluateCoilFromSolvedTerminals(out string coilReason);
                    if (coilShouldEnergize != cont.IsCoilElectricallyEnergized)
                    {
                        bool wasEnergized = cont.IsCoilElectricallyEnergized;
                        cont.ApplySolvedCoilState(coilShouldEnergize, coilReason);
                        anyContactorChanged = true;

                        if (!coilShouldEnergize && wasEnergized)
                        {
                            string dropMsg = $"Contactor '{cont.name}' dropped out: {coilReason}";
                            Debug.LogWarning(
                                $"[SelfHoldTrace] Contactor '{cont.name}' DROPPED OUT | {coilReason} | " +
                                $"A1={FormatTerm(cont.TermA1)}->{FormatNeighbors(cont.TermA1)}, " +
                                $"A2={FormatTerm(cont.TermA2)}->{FormatNeighbors(cont.TermA2)}, " +
                                $"term_no_u={FormatTerm(cont.TermNoU)}->{FormatNeighbors(cont.TermNoU)}, " +
                                $"term_no_d={FormatTerm(cont.TermNoD)}->{FormatNeighbors(cont.TermNoD)}");
                            CircuitWarningBanner.Show(dropMsg, AlertSeverity.Warning, 5f, key: $"coil_drop_{cont.GetEntityId()}");
                        }
                        else if (debugCircuitTrace)
                        {
                            Debug.Log($"[CircuitTrace] Contactor '{cont.name}' Coil -> ENERGIZED | {coilReason}");
                        }
                    }
                }

                if (!anyContactorChanged)
                {
                    break;
                }
            }

            // 6. Compute load current & update legacy wire glow AFTER BFS converges
            for (int i = 0; i < externalEdges.Count; i++)
            {
                TerminalPoint a = externalEdges[i].a;
                TerminalPoint b = externalEdges[i].b;
                if ((a != null && a.IsEnergized) || (b != null && b.IsEnergized))
                {
                    totalLoadCurrent += 4.5f;
                }
            }

            for (int i = 0; i < allWires.Length; i++)
            {
                CylindricalWire wire = allWires[i];
                if (wire == null || !wire.IsFullyConnected) continue;

                TerminalPoint termA = wire.EndA.SnappedTerminal;
                TerminalPoint termB = wire.EndB.SnappedTerminal;
                bool live = (termA != null && termA.IsEnergized) || (termB != null && termB.IsEnergized);

                if (live)
                {
                    float v = Mathf.Max(termA != null ? termA.Voltage : 0f, termB != null ? termB.Voltage : 0f);
                    wire.SetElectricalState(true, v);
                    totalLoadCurrent += 4.5f;
                }
                else
                {
                    wire.SetElectricalState(false, 0f);
                }
            }

            // 7. Auto-trip MCB on short circuit & update in-game fault banner
            if (isShortCircuitFault)
            {
                CircuitWarningBanner.SetPersistent("short_circuit", faultMessage, AlertSeverity.Error);
                if (autoTripOnShortCircuit)
                {
                    for (int m = 0; m < allMcbs.Length; m++)
                    {
                        if (allMcbs[m] != null && allMcbs[m].IsClosed)
                        {
                            allMcbs[m].TriggerOverloadTrip(faultMessage);
                        }
                    }
                }
            }
            else
            {
                CircuitWarningBanner.ClearPersistent("short_circuit");
            }

            if (debugCircuitTrace && Time.unscaledTime >= nextTraceTime)
            {
                nextTraceTime = Time.unscaledTime + Mathf.Max(0.2f, debugTraceInterval);
                LogCircuitTrace(panels, allMcbs, allContactors);
            }

            OnCircuitEvaluated?.Invoke();
        }

        private void LogCircuitTrace(
            MainPanelController[] panels,
            MCBController[] mcbs,
            ContactorArmatureController[] contactors)
        {
            traceSb.Clear();
            traceSb.AppendLine("[CircuitTrace]");
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] != null)
                    traceSb.AppendLine($"  Panel '{panels[i].name}': {(panels[i].IsPowerOn ? "ON" : "OFF")}");
            }
            for (int m = 0; m < mcbs.Length; m++)
            {
                if (mcbs[m] != null)
                    traceSb.AppendLine($"  MCB '{mcbs[m].name}': {mcbs[m].State} (Closed={mcbs[m].IsClosed})");
            }
            PushButtonController[] buttons = FindObjectsByType<PushButtonController>(FindObjectsSortMode.None);
            for (int b = 0; b < buttons.Length; b++)
            {
                PushButtonController pb = buttons[b];
                if (pb == null) continue;
                string role = pb.IsNormallyClosed ? "STOP(NC)" : "START(NO)";
                traceSb.AppendLine($"  Button '{pb.name}' [{role}]: Pressed={pb.IsPressed}, ContactClosed={pb.IsContactClosed}, IN={FormatTerm(pb.TermIn)}, OUT={FormatTerm(pb.TermOut)}");
            }
            for (int c = 0; c < contactors.Length; c++)
            {
                ContactorArmatureController cont = contactors[c];
                if (cont == null) continue;
                traceSb.AppendLine($"  Contactor '{cont.name}': Coil={cont.IsCoilElectricallyEnergized}, Override={cont.IsManualOverride}, Active={cont.IsEnergized}");
                traceSb.AppendLine($"    A1={FormatTerm(cont.TermA1)}, A2={FormatTerm(cont.TermA2)}");
                traceSb.AppendLine($"    AuxNO(13-14): Closed={cont.MainNOClosed}, term_no_u={FormatTerm(cont.TermNoU)}, term_no_d={FormatTerm(cont.TermNoD)}, HoldingPathLive={cont.IsHoldingPathLive}");
                traceSb.AppendLine($"    IN=[{FormatTerm(cont.TermIn1)}, {FormatTerm(cont.TermIn2)}, {FormatTerm(cont.TermIn3)}]");
                traceSb.AppendLine($"    OUT=[{FormatTerm(cont.TermOut1)}, {FormatTerm(cont.TermOut2)}, {FormatTerm(cont.TermOut3)}]");
                if (!cont.IsCoilElectricallyEnergized && !string.IsNullOrEmpty(cont.LastDeactivationReason))
                {
                    traceSb.AppendLine($"    DeactivationReason: {cont.LastDeactivationReason}");
                }
            }

            ThreePhaseMotorController[] motors = FindObjectsByType<ThreePhaseMotorController>(FindObjectsSortMode.None);
            for (int i = 0; i < motors.Length; i++)
            {
                if (motors[i] != null)
                    traceSb.AppendLine($"  Motor '{motors[i].name}': Running={motors[i].IsRunning}, Phases='{motors[i].PhaseSummary}', Dir={motors[i].RotationDirection}");
            }

            Debug.Log(traceSb.ToString());
        }

        private string FormatNeighbors(TerminalPoint tp)
        {
            if (tp == null) return "NULL";
            if (!adjacency.TryGetValue(tp, out var list) || list.Count == 0) return "[]";
            var names = new List<string>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null) names.Add($"{list[i].name}({list[i].TerminalLabel})");
            }
            return "[" + string.Join(", ", names) + "]";
        }

        private static string FormatTerm(TerminalPoint tp)
        {
            if (tp == null) return "NULL";
            if (string.IsNullOrEmpty(tp.PhaseTag)) return "DEAD";
            return $"{tp.PhaseTag}({tp.Voltage:0}V)";
        }
    }
}
