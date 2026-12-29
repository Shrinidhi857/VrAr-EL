using System.Collections.Generic;
using UnityEngine;
using Electrode.Breaker;
using Electrode.Devices;
using Electrode.Simulation;
using Electrode.Wiring.Core;
using Electrode.Wiring.Editing;

namespace Electrode.Wiring.Integration
{
    /// <summary>
    /// Adapter connecting WireNetworkManager to PowerCircuitSimulator (CircuitManager)
    /// without placing mesh or routing logic inside PowerCircuitSimulator.
    /// </summary>
    public class CircuitWireBridge : MonoBehaviour
    {
        [SerializeField] private WireNetworkManager networkManager;
        [SerializeField] private PowerCircuitSimulator circuitSimulator;

        private readonly List<PushButtonController> hookedButtons = new List<PushButtonController>(4);

        private void Awake()
        {
            if (networkManager == null) networkManager = GetComponent<WireNetworkManager>() ?? FindFirstObjectByType<WireNetworkManager>();
            if (circuitSimulator == null) circuitSimulator = GetComponent<PowerCircuitSimulator>() ?? FindFirstObjectByType<PowerCircuitSimulator>();
        }

        private void Start()
        {
            HookPushButtonEvents();
        }

        private void OnEnable()
        {
            if (circuitSimulator == null) circuitSimulator = FindFirstObjectByType<PowerCircuitSimulator>();
            if (circuitSimulator != null)
            {
                circuitSimulator.OnCollectExternalEdges += HandleCollectExternalEdges;
                circuitSimulator.OnCircuitEvaluated += HandleCircuitEvaluated;
            }
            WireEventBus.OnWireCreated += HandleWireCreated;
            WireEventBus.OnWireDeleted += HandleWireDeleted;
            HookPushButtonEvents();
        }

        private void OnDisable()
        {
            if (circuitSimulator != null)
            {
                circuitSimulator.OnCollectExternalEdges -= HandleCollectExternalEdges;
                circuitSimulator.OnCircuitEvaluated -= HandleCircuitEvaluated;
            }
            WireEventBus.OnWireCreated -= HandleWireCreated;
            WireEventBus.OnWireDeleted -= HandleWireDeleted;
            UnhookPushButtonEvents();
        }

        private void HookPushButtonEvents()
        {
            UnhookPushButtonEvents();
            PushButtonController[] buttons = FindObjectsByType<PushButtonController>(FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                buttons[i].OnContactStateChanged += HandleButtonContactChanged;
                hookedButtons.Add(buttons[i]);
            }
        }

        private void UnhookPushButtonEvents()
        {
            for (int i = 0; i < hookedButtons.Count; i++)
            {
                if (hookedButtons[i] != null)
                {
                    hookedButtons[i].OnContactStateChanged -= HandleButtonContactChanged;
                }
            }
            hookedButtons.Clear();
        }

        private void HandleButtonContactChanged(bool isClosed) => circuitSimulator?.NotifyCircuitDirty();

        private void HandleWireCreated(WireCreatedEvent evt) => circuitSimulator?.NotifyCircuitDirty();
        private void HandleWireDeleted(WireDeletedEvent evt) => circuitSimulator?.NotifyCircuitDirty();

        private void HandleCollectExternalEdges(List<(TerminalPoint a, TerminalPoint b)> edges)
        {
            if (networkManager == null) return;

            var wires = networkManager.ActiveWires;
            for (int i = 0; i < wires.Count; i++)
            {
                WireInstanceView view = wires[i];
                if (view == null || view.Data == null || !view.Data.IsValid) continue;

                TerminalPoint tpA = view.Data.startTerminal.LinkedTerminalPoint;
                TerminalPoint tpB = view.Data.endTerminal.LinkedTerminalPoint;
                if (tpA != null && tpB != null)
                {
                    edges.Add((tpA, tpB));
                }
            }

            PushButtonController[] buttons = FindObjectsByType<PushButtonController>(FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null) buttons[i].GetConductivePairs(edges);
            }
        }

        private void HandleCircuitEvaluated()
        {
            if (networkManager == null) return;

            var wires = networkManager.ActiveWires;
            for (int i = 0; i < wires.Count; i++)
            {
                WireInstanceView view = wires[i];
                if (view == null || view.Data == null || !view.Data.IsValid) continue;

                TerminalPoint tpA = view.Data.startTerminal.LinkedTerminalPoint;
                TerminalPoint tpB = view.Data.endTerminal.LinkedTerminalPoint;

                bool live = (tpA != null && tpA.IsEnergized) || (tpB != null && tpB.IsEnergized);
                float volt = live ? Mathf.Max(tpA != null ? tpA.Voltage : 0f, tpB != null ? tpB.Voltage : 0f) : 0f;

                view.SetElectricalState(live, volt);
                WireEventBus.PublishCircuitState(view.Data.wireId, live, volt);
            }

            ThreePhaseMotorController[] motors = FindObjectsByType<ThreePhaseMotorController>(FindObjectsSortMode.None);
            for (int i = 0; i < motors.Length; i++)
            {
                if (motors[i] != null) motors[i].EvaluateCircuitState();
            }
        }
    }
}
