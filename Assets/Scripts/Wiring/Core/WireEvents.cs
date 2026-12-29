using System;
using UnityEngine;

namespace Electrode.Wiring.Core
{
    public readonly struct WireCreatedEvent
    {
        public readonly WireData Data;
        public WireCreatedEvent(WireData data) { Data = data; }
    }

    public readonly struct WireSelectedEvent
    {
        public readonly WireData Data;
        public WireSelectedEvent(WireData data) { Data = data; }
    }

    public readonly struct WireReroutedEvent
    {
        public readonly WireData Data;
        public WireReroutedEvent(WireData data) { Data = data; }
    }

    public readonly struct WireDeletedEvent
    {
        public readonly string WireId;
        public WireDeletedEvent(string wireId) { WireId = wireId; }
    }

    public readonly struct WireCircuitStateEvent
    {
        public readonly string WireId;
        public readonly bool IsEnergized;
        public readonly float Voltage;
        public WireCircuitStateEvent(string wireId, bool energized, float voltage)
        {
            WireId = wireId;
            IsEnergized = energized;
            Voltage = voltage;
        }
    }

    /// <summary>
    /// Lightweight C# event bus for decoupled communication between
    /// WireNetworkManager, WireHandleGizmoController, UI, and CircuitWireBridge.
    /// </summary>
    public static class WireEventBus
    {
        public static event Action<WireCreatedEvent> OnWireCreated;
        public static event Action<WireSelectedEvent> OnWireSelected;
        public static event Action<WireReroutedEvent> OnWireRerouted;
        public static event Action<WireDeletedEvent> OnWireDeleted;
        public static event Action<WireCircuitStateEvent> OnCircuitStateUpdated;

        public static void PublishCreated(WireData data) => OnWireCreated?.Invoke(new WireCreatedEvent(data));
        public static void PublishSelected(WireData data) => OnWireSelected?.Invoke(new WireSelectedEvent(data));
        public static void PublishRerouted(WireData data) => OnWireRerouted?.Invoke(new WireReroutedEvent(data));
        public static void PublishDeleted(string wireId) => OnWireDeleted?.Invoke(new WireDeletedEvent(wireId));
        public static void PublishCircuitState(string wireId, bool energized, float voltage) =>
            OnCircuitStateUpdated?.Invoke(new WireCircuitStateEvent(wireId, energized, voltage));
    }
}
