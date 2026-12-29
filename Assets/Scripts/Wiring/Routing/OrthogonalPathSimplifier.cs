using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring.Routing
{
    public enum AxisDirection
    {
        X,
        Y,
        Z
    }

    /// <summary>
    /// Cleans up orthogonal wire polylines:
    /// - Removes near-zero segments (distance &lt; epsilon)
    /// - Merges consecutive collinear points (A, B, C) -> (A, C)
    /// - Guarantees interior segments stay strictly axis-aligned (X, Y, or Z)
    /// - Never merges or deletes locked terminal stub points (P0, P1) and (Pn_1, Pn)
    /// </summary>
    public static class OrthogonalPathSimplifier
    {
        public static void Simplify(List<Vector3> points, float epsilon = 0.004f, bool lockEndStubs = true)
        {
            if (points == null || points.Count < 3) return;

            float epsSq = epsilon * epsilon;
            bool changed = true;
            int safety = 0;

            while (changed && safety < 16)
            {
                changed = false;
                safety++;

                int minEditable = (lockEndStubs && points.Count >= 4) ? 2 : 1;
                int maxEditable = (lockEndStubs && points.Count >= 4) ? points.Count - 3 : points.Count - 2;

                if (minEditable > maxEditable) break;

                // 1. Remove near-zero intermediate segments (never delete locked stubs P0,P1 or Pn_1,Pn)
                for (int i = maxEditable; i >= minEditable; i--)
                {
                    if ((points[i] - points[i - 1]).sqrMagnitude < epsSq ||
                        (points[i + 1] - points[i]).sqrMagnitude < epsSq)
                    {
                        points.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }

                if (changed) continue;

                // 2. Snap slight drift on interior segments to dominant axis
                for (int i = 1; i < points.Count - 2; i++)
                {
                    Vector3 a = points[i];
                    Vector3 b = points[i + 1];
                    Vector3 d = b - a;
                    AxisDirection axis = GetDominantAxis(d);

                    if (axis == AxisDirection.X && (Mathf.Abs(d.y) > 1e-5f || Mathf.Abs(d.z) > 1e-5f))
                    {
                        if (i + 1 <= maxEditable) points[i + 1] = new Vector3(b.x, a.y, a.z);
                    }
                    else if (axis == AxisDirection.Y && (Mathf.Abs(d.x) > 1e-5f || Mathf.Abs(d.z) > 1e-5f))
                    {
                        if (i + 1 <= maxEditable) points[i + 1] = new Vector3(a.x, b.y, a.z);
                    }
                    else if (axis == AxisDirection.Z && (Mathf.Abs(d.x) > 1e-5f || Mathf.Abs(d.y) > 1e-5f))
                    {
                        if (i + 1 <= maxEditable) points[i + 1] = new Vector3(a.x, a.y, b.z);
                    }
                }

                // 3. Merge consecutive collinear or foldback interior points (A, B, C) -> (A, C)
                for (int i = maxEditable; i >= minEditable; i--)
                {
                    Vector3 d1 = points[i] - points[i - 1];
                    Vector3 d2 = points[i + 1] - points[i];

                    if (d1.sqrMagnitude < epsSq || d2.sqrMagnitude < epsSq)
                    {
                        points.RemoveAt(i);
                        changed = true;
                        break;
                    }

                    float dot = Vector3.Dot(d1.normalized, d2.normalized);
                    if (dot > 0.999f || dot < -0.999f)
                    {
                        points.RemoveAt(i);
                        changed = true;
                        break;
                    }
                }
            }
        }

        public static AxisDirection GetDominantAxis(Vector3 delta)
        {
            float ax = Mathf.Abs(delta.x);
            float ay = Mathf.Abs(delta.y);
            float az = Mathf.Abs(delta.z);

            if (ax >= ay && ax >= az) return AxisDirection.X;
            if (ay >= ax && ay >= az) return AxisDirection.Y;
            return AxisDirection.Z;
        }
    }
}
