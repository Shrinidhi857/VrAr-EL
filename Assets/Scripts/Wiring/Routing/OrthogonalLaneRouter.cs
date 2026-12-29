using System;
using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring.Core;

namespace Electrode.Wiring.Routing
{
    public enum CorridorAxis
    {
        HorizontalX,
        VerticalY,
        DepthZ
    }

    /// <summary>
    /// Deterministic corridor allocator so parallel wires between components
    /// never share the exact same (axis, quantizedCoord, laneSlot) corridor.
    /// </summary>
    public class LaneReservationTable
    {
        private readonly struct CorridorKey : IEquatable<CorridorKey>
        {
            public readonly CorridorAxis Axis;
            public readonly int QuantizedCoord;
            public readonly int LaneSlot;

            public CorridorKey(CorridorAxis axis, int quantizedCoord, int laneSlot)
            {
                Axis = axis;
                QuantizedCoord = quantizedCoord;
                LaneSlot = laneSlot;
            }

            public bool Equals(CorridorKey other) =>
                Axis == other.Axis && QuantizedCoord == other.QuantizedCoord && LaneSlot == other.LaneSlot;

            public override bool Equals(object obj) => obj is CorridorKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = (int)Axis;
                    hash = (hash * 397) ^ QuantizedCoord;
                    hash = (hash * 397) ^ LaneSlot;
                    return hash;
                }
            }
        }

        private readonly Dictionary<CorridorKey, string> occupied = new Dictionary<CorridorKey, string>(64);
        private readonly List<CorridorKey> removeBuffer = new List<CorridorKey>(8);
        private float quantizeStep = 0.25f;

        public void SetQuantizeStep(float step)
        {
            quantizeStep = Mathf.Max(0.05f, step);
        }

        public void Clear()
        {
            occupied.Clear();
        }

        public void ReleaseWire(string wireId)
        {
            if (string.IsNullOrEmpty(wireId)) return;
            removeBuffer.Clear();
            foreach (var kvp in occupied)
            {
                if (kvp.Value == wireId) removeBuffer.Add(kvp.Key);
            }
            for (int i = 0; i < removeBuffer.Count; i++)
            {
                occupied.Remove(removeBuffer[i]);
            }
        }

        public int ReserveLane(string wireId, CorridorAxis axis, float worldCoord, int preferredSlot = 0)
        {
            int q = Mathf.RoundToInt(worldCoord / quantizeStep);
            int slot = Mathf.Max(0, preferredSlot);

            for (int attempt = 0; attempt < 32; attempt++)
            {
                var key = new CorridorKey(axis, q, slot);
                if (!occupied.TryGetValue(key, out string owner) || owner == wireId)
                {
                    occupied[key] = wireId;
                    return slot;
                }
                slot++;
            }

            return slot;
        }
    }

    /// <summary>
    /// Computes minimal orthogonal paths with:
    /// 1. Locked normal exit &amp; entry stubs (P0->P1 and Pn_1->Pn)
    /// 2. Deterministic non-overlapping lane separation (minWireSeparation >= 2.2 * wireRadius + gap)
    /// 3. Neighboring terminal keepout avoidance so mid-spans never slice across adjacent pins.
    /// </summary>
    public class OrthogonalLaneRouter : IWireRouter
    {
        private float exitStubLength;
        private float entryStubLength;
        private float minWireSeparation;
        private float terminalKeepoutRadius;
        private IReadOnlyList<TerminalAnchor> keepoutAnchors;

        public OrthogonalLaneRouter(
            float defaultExitStub = 0.22f,
            float defaultMinSeparation = 0.12f,
            float defaultKeepoutRadius = 0.14f)
        {
            exitStubLength = Mathf.Max(0.05f, defaultExitStub);
            entryStubLength = Mathf.Max(0.05f, defaultExitStub);
            minWireSeparation = Mathf.Max(0.04f, defaultMinSeparation);
            terminalKeepoutRadius = Mathf.Max(0.03f, defaultKeepoutRadius);
        }

        public void Configure(float exitStub, float entryStub, float minSep, float keepoutRadius)
        {
            exitStubLength = Mathf.Max(0.05f, exitStub);
            entryStubLength = Mathf.Max(0.05f, entryStub);
            minWireSeparation = Mathf.Max(0.04f, minSep);
            terminalKeepoutRadius = Mathf.Max(0.03f, keepoutRadius);
        }

        public void SetTerminalKeepouts(IReadOnlyList<TerminalAnchor> anchors)
        {
            keepoutAnchors = anchors;
        }

        public bool ComputeRoute(
            WireData wireData,
            Vector3 startPos,
            Vector3 startNormal,
            Vector3 endPos,
            Vector3 endNormal,
            IReadOnlyList<Bounds> obstacleBounds,
            LaneReservationTable laneTable,
            List<Vector3> outWaypoints)
        {
            if (outWaypoints == null) return false;
            outWaypoints.Clear();

            Vector3 rawStartNormal = (wireData != null && wireData.startTerminal != null)
                ? wireData.startTerminal.ExitNormal
                : startNormal;
            Vector3 rawEndNormal = (wireData != null && wireData.endTerminal != null)
                ? wireData.endTerminal.ExitNormal
                : endNormal;

            Vector3 nA = rawStartNormal.sqrMagnitude > 0.001f ? rawStartNormal.normalized : Vector3.up;
            Vector3 nB = rawEndNormal.sqrMagnitude > 0.001f ? rawEndNormal.normalized : Vector3.up;

            float wireRadius = wireData != null ? Mathf.Max(0.01f, wireData.thickness) : 0.04f;
            float sep = Mathf.Max(minWireSeparation, wireRadius * 2.2f + 0.02f);

            float stubA = (wireData != null && wireData.startTerminal != null)
                ? wireData.startTerminal.ExitStubLength
                : exitStubLength;
            float stubB = (wireData != null && wireData.endTerminal != null)
                ? wireData.endTerminal.EntryStubLength
                : entryStubLength;

            stubA = Mathf.Max(stubA, wireRadius * 2.0f);
            stubB = Mathf.Max(stubB, wireRadius * 2.0f);

            // Locked terminal exit and entry stubs
            Vector3 p0 = startPos;
            Vector3 p1 = p0 + nA * stubA;
            Vector3 pn = endPos;
            Vector3 pn1 = pn + nB * stubB;

            // Reserve deterministic lane index
            int preferredSlot = wireData != null ? (int)wireData.phase : 0;
            float midY = (p1.y + pn1.y) * 0.5f;
            int laneIndex = laneTable != null && wireData != null
                ? laneTable.ReserveLane(wireData.wireId, CorridorAxis.HorizontalX, midY, preferredSlot)
                : preferredSlot;

            if (wireData != null)
            {
                wireData.assignedLaneIndex = laneIndex;
            }

            // Determine lateral span & room-facing depth axis
            Vector3 roomDir = GetRoomOutwardDirection(p1, pn1);
            bool spanAlongZ = Mathf.Abs(pn1.z - p1.z) > Mathf.Abs(pn1.x - p1.x);

            float laneElevationOffset = ((laneIndex % 4) - 1.5f) * sep;
            float laneDepthOffset = laneIndex * (sep * 0.85f);

            float corridorY = midY + laneElevationOffset;
            float corridorX = p1.x;
            float corridorZ = p1.z;

            if (spanAlongZ)
            {
                // Devices arranged along Z (e.g. facing Camera at -X): step out along X toward room
                float baseX = roomDir.x < 0f ? Mathf.Min(p1.x, pn1.x) : Mathf.Max(p1.x, pn1.x);
                corridorX = baseX + roomDir.x * laneDepthOffset;
                corridorX = StepAroundTerminalKeepoutsX(p1, pn1, corridorY, corridorX, roomDir.x, sep, wireData);

                outWaypoints.Add(p0);
                outWaypoints.Add(p1);

                // Only turn after P1 and before Pn_1
                outWaypoints.Add(new Vector3(corridorX, p1.y, p1.z));
                outWaypoints.Add(new Vector3(corridorX, corridorY, p1.z));
                outWaypoints.Add(new Vector3(corridorX, corridorY, pn1.z));
                outWaypoints.Add(new Vector3(corridorX, pn1.y, pn1.z));

                outWaypoints.Add(pn1);
                outWaypoints.Add(pn);
            }
            else
            {
                // Devices arranged along X: step out along Z toward room
                float baseZ = roomDir.z < 0f ? Mathf.Min(p1.z, pn1.z) : Mathf.Max(p1.z, pn1.z);
                corridorZ = baseZ + roomDir.z * laneDepthOffset;
                corridorZ = StepAroundTerminalKeepoutsZ(p1, pn1, corridorY, corridorZ, roomDir.z, sep, wireData);

                outWaypoints.Add(p0);
                outWaypoints.Add(p1);

                // Only turn after P1 and before Pn_1
                outWaypoints.Add(new Vector3(p1.x, p1.y, corridorZ));
                outWaypoints.Add(new Vector3(p1.x, corridorY, corridorZ));
                outWaypoints.Add(new Vector3(pn1.x, corridorY, corridorZ));
                outWaypoints.Add(new Vector3(pn1.x, pn1.y, corridorZ));

                outWaypoints.Add(pn1);
                outWaypoints.Add(pn);
            }

            // Simplify interior bends while strictly preserving P0, P1 and Pn_1, Pn
            OrthogonalPathSimplifier.Simplify(outWaypoints, Mathf.Max(0.004f, wireRadius * 0.2f), lockEndStubs: true);

            // Push any intermediate segment out of padded device bounding boxes (preserving P0->P1 and Pn_1->Pn)
            PushSegmentsOutOfDeviceBounds(outWaypoints, obstacleBounds, roomDir, sep);
            OrthogonalPathSimplifier.Simplify(outWaypoints, Mathf.Max(0.004f, wireRadius * 0.2f), lockEndStubs: true);

            return outWaypoints.Count >= 4;
        }

        private static void PushSegmentsOutOfDeviceBounds(
            List<Vector3> pts,
            IReadOnlyList<Bounds> deviceBounds,
            Vector3 roomDir,
            float sep)
        {
            if (deviceBounds == null || deviceBounds.Count == 0 || pts.Count < 4) return;

            const float eps = 0.02f;

            // Only push interior corridor segments (skip locked stubs 0->1 and Count-2->Count-1,
            // and never loop infinitely on newly inserted jog legs).
            for (int bIdx = 0; bIdx < deviceBounds.Count; bIdx++)
            {
                Bounds b = deviceBounds[bIdx];
                int maxPasses = 4;

                for (int pass = 0; pass < maxPasses; pass++)
                {
                    bool shiftedAny = false;

                    for (int i = 1; i < pts.Count - 2; i++)
                    {
                        Vector3 a = pts[i];
                        Vector3 c = pts[i + 1];

                        // Skip segments whose endpoint is a locked stub (P1 or Pn_1) that naturally sits near its own terminal
                        if (i == 1 && b.Contains(a)) continue;
                        if (i + 1 == pts.Count - 2 && b.Contains(c)) continue;

                        if (!SegmentIntersectsBounds(a, c, b)) continue;

                        AxisDirection axis = OrthogonalPathSimplifier.GetDominantAxis(c - a);
                        Vector3 shift;

                        if (axis == AxisDirection.X || axis == AxisDirection.Z)
                        {
                            float distTop = Mathf.Abs(b.max.y - a.y);
                            float distBot = Mathf.Abs(a.y - b.min.y);
                            float targetY = distTop <= distBot ? b.max.y + eps : b.min.y - eps;
                            shift = new Vector3(0f, targetY - a.y, 0f);
                        }
                        else
                        {
                            float distMinX = Mathf.Abs(a.x - b.min.x);
                            float distMaxX = Mathf.Abs(b.max.x - a.x);
                            float distMinZ = Mathf.Abs(a.z - b.min.z);
                            float distMaxZ = Mathf.Abs(b.max.z - a.z);

                            float minHorizontal = Mathf.Min(Mathf.Min(distMinX, distMaxX), Mathf.Min(distMinZ, distMaxZ));
                            if (Mathf.Approximately(minHorizontal, distMinX))
                                shift = new Vector3((b.min.x - eps) - a.x, 0f, 0f);
                            else if (Mathf.Approximately(minHorizontal, distMaxX))
                                shift = new Vector3((b.max.x + eps) - a.x, 0f, 0f);
                            else if (Mathf.Approximately(minHorizontal, distMinZ))
                                shift = new Vector3(0f, 0f, (b.min.z - eps) - a.z);
                            else
                                shift = new Vector3(0f, 0f, (b.max.z + eps) - a.z);
                        }

                        if (shift.sqrMagnitude > 1e-5f)
                        {
                            ShiftSegmentWithOrthogonalCorners(pts, ref i, shift);
                            shiftedAny = true;
                            break;
                        }
                    }

                    if (!shiftedAny) break;
                }
            }
        }

        private static void ShiftSegmentWithOrthogonalCorners(List<Vector3> pts, ref int segIdx, Vector3 shift)
        {
            if (shift.sqrMagnitude < 1e-6f) return;

            bool aIsStub = (segIdx == 1);
            bool bIsStub = (segIdx + 1 == pts.Count - 2);

            Vector3 a = pts[segIdx];
            Vector3 c = pts[segIdx + 1];

            if (!aIsStub && !bIsStub)
            {
                pts[segIdx] = a + shift;
                pts[segIdx + 1] = c + shift;
                return;
            }

            // Insert 90-degree jogs so locked stub points P1 and Pn_1 never move
            if (bIsStub)
            {
                pts.Insert(segIdx + 1, c + shift);
            }
            else
            {
                pts[segIdx + 1] = c + shift;
            }

            if (aIsStub)
            {
                pts.Insert(segIdx + 1, a + shift);
                segIdx++;
            }
            else
            {
                pts[segIdx] = a + shift;
            }
        }

        public static bool SegmentIntersectsBounds(Vector3 a, Vector3 b, Bounds bounds)
        {
            Vector3 segMin = Vector3.Min(a, b);
            Vector3 segMax = Vector3.Max(a, b);
            return segMax.x >= bounds.min.x && segMin.x <= bounds.max.x &&
                   segMax.y >= bounds.min.y && segMin.y <= bounds.max.y &&
                   segMax.z >= bounds.min.z && segMin.z <= bounds.max.z;
        }

        private float StepAroundTerminalKeepoutsX(
            Vector3 p1,
            Vector3 pn1,
            float corridorY,
            float corridorX,
            float roomSignX,
            float sep,
            WireData wireData)
        {
            if (keepoutAnchors == null) return corridorX;

            float minZ = Mathf.Min(p1.z, pn1.z) - terminalKeepoutRadius;
            float maxZ = Mathf.Max(p1.z, pn1.z) + terminalKeepoutRadius;

            for (int i = 0; i < keepoutAnchors.Count; i++)
            {
                TerminalAnchor t = keepoutAnchors[i];
                if (t == null) continue;
                if (wireData != null && (t == wireData.startTerminal || t == wireData.endTerminal)) continue;

                Vector3 tp = t.WorldPosition;
                float r = Mathf.Max(terminalKeepoutRadius, t.TerminalKeepoutRadius);
                if (tp.z < minZ || tp.z > maxZ) continue;

                if (Mathf.Abs(corridorY - tp.y) < r && Mathf.Abs(corridorX - tp.x) < r)
                {
                    corridorX = tp.x + roomSignX * (r + sep);
                }
            }
            return corridorX;
        }

        private float StepAroundTerminalKeepoutsZ(
            Vector3 p1,
            Vector3 pn1,
            float corridorY,
            float corridorZ,
            float roomSignZ,
            float sep,
            WireData wireData)
        {
            if (keepoutAnchors == null) return corridorZ;

            float minX = Mathf.Min(p1.x, pn1.x) - terminalKeepoutRadius;
            float maxX = Mathf.Max(p1.x, pn1.x) + terminalKeepoutRadius;

            for (int i = 0; i < keepoutAnchors.Count; i++)
            {
                TerminalAnchor t = keepoutAnchors[i];
                if (t == null) continue;
                if (wireData != null && (t == wireData.startTerminal || t == wireData.endTerminal)) continue;

                Vector3 tp = t.WorldPosition;
                float r = Mathf.Max(terminalKeepoutRadius, t.TerminalKeepoutRadius);
                if (tp.x < minX || tp.x > maxX) continue;

                if (Mathf.Abs(corridorY - tp.y) < r && Mathf.Abs(corridorZ - tp.z) < r)
                {
                    corridorZ = tp.z + roomSignZ * (r + sep);
                }
            }
            return corridorZ;
        }

        private static Vector3 GetRoomOutwardDirection(Vector3 p1, Vector3 pn1)
        {
            Camera cam = Camera.main;
            Vector3 mid = (p1 + pn1) * 0.5f;
            if (cam != null)
            {
                Vector3 toCam = cam.transform.position - mid;
                return new Vector3(toCam.x >= 0f ? 1f : -1f, 0f, toCam.z >= 0f ? 1f : -1f);
            }
            return new Vector3(-1f, 0f, -1f);
        }

        private static Vector3 SnapToPrimaryAxis(Vector3 v)
        {
            AxisDirection axis = OrthogonalPathSimplifier.GetDominantAxis(v);
            return axis switch
            {
                AxisDirection.X => new Vector3(Mathf.Sign(v.x), 0f, 0f),
                AxisDirection.Y => new Vector3(0f, Mathf.Sign(v.y), 0f),
                _ => new Vector3(0f, 0f, Mathf.Sign(v.z))
            };
        }
    }
}
