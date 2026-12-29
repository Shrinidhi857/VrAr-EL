using System;
using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring.Core
{
    public enum WirePhase
    {
        L1,
        L2,
        L3,
        N
    }

    /// <summary>
    /// Serializable runtime data model for a single 3D routed wire.
    /// Stores identity, phase, terminal references, auto/manual waypoints,
    /// geometry parameters, and electrical state.
    /// </summary>
    [Serializable]
    public class WireData
    {
        public string wireId;
        public WirePhase phase = WirePhase.L1;
        public TerminalAnchor startTerminal;
        public TerminalAnchor endTerminal;

        [Header("Routing")]
        public bool autoRoute = true;
        public bool isLocked = false;
        public int assignedLaneIndex = 0;
        public List<Vector3> autoWaypoints = new List<Vector3>(12);
        public List<Vector3> manualWaypoints = new List<Vector3>(12);

        [Header("Geometry")]
        public float thickness = 0.025f;
        public float cornerRadius = 0.08f;
        public bool showDirectionArrow = true;

        [Header("Electrical State")]
        public bool isEnergized = false;
        public float voltage = 0f;

        public bool IsValid => startTerminal != null && endTerminal != null && startTerminal != endTerminal;

        public List<Vector3> ActiveWaypoints => (!autoRoute && manualWaypoints != null && manualWaypoints.Count >= 2)
            ? manualWaypoints
            : autoWaypoints;

        public WireData()
        {
            wireId = Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        public WireData(WirePhase wirePhase, TerminalAnchor start, TerminalAnchor end, float radius, float filletRadius)
        {
            wireId = Guid.NewGuid().ToString("N").Substring(0, 8);
            phase = wirePhase;
            startTerminal = start;
            endTerminal = end;
            thickness = Mathf.Max(0.002f, radius);
            cornerRadius = Mathf.Max(0.004f, filletRadius);
            autoRoute = true;
        }

        public static WirePhase ParsePhase(string phaseTag, int fallbackPoleIndex = 0)
        {
            if (!string.IsNullOrEmpty(phaseTag))
            {
                string upper = phaseTag.Trim().ToUpperInvariant();
                if (upper == "L1" || upper.Contains("L1")) return WirePhase.L1;
                if (upper == "L2" || upper.Contains("L2")) return WirePhase.L2;
                if (upper == "L3" || upper.Contains("L3")) return WirePhase.L3;
                if (upper == "N" || upper == "NEUTRAL") return WirePhase.N;
            }

            return (fallbackPoleIndex % 4) switch
            {
                0 => WirePhase.L1,
                1 => WirePhase.L2,
                2 => WirePhase.L3,
                _ => WirePhase.N
            };
        }

        public static string PhaseToTag(WirePhase p)
        {
            return p switch
            {
                WirePhase.L1 => "L1",
                WirePhase.L2 => "L2",
                WirePhase.L3 => "L3",
                WirePhase.N => "N",
                _ => "L1"
            };
        }

        public void CopyAutoToManualWaypoints()
        {
            manualWaypoints.Clear();
            for (int i = 0; i < autoWaypoints.Count; i++)
            {
                manualWaypoints.Add(autoWaypoints[i]);
            }
        }
    }
}
