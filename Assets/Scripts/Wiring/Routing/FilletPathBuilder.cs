using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring.Routing
{
    /// <summary>
    /// Converts raw orthogonal waypoints into a smooth, Lucidchart-style rounded-corner
    /// polyline while preserving crisp straight segments between elbows.
    /// Zero per-frame GC when used with pre-allocated output lists.
    /// </summary>
    public static class FilletPathBuilder
    {
        public static void BuildFilletedPath(
            IReadOnlyList<Vector3> waypoints,
            float cornerRadius,
            int cornerSubdivisions,
            List<Vector3> outPoints)
        {
            if (outPoints == null) return;
            outPoints.Clear();

            if (waypoints == null || waypoints.Count == 0) return;
            if (waypoints.Count == 1)
            {
                outPoints.Add(waypoints[0]);
                return;
            }
            if (waypoints.Count == 2 || cornerRadius <= 0.0001f)
            {
                for (int i = 0; i < waypoints.Count; i++)
                {
                    outPoints.Add(waypoints[i]);
                }
                return;
            }

            int subdivs = Mathf.Clamp(cornerSubdivisions, 2, 10);
            outPoints.Add(waypoints[0]);

            for (int i = 1; i < waypoints.Count - 1; i++)
            {
                Vector3 pPrev = waypoints[i - 1];
                Vector3 pCurr = waypoints[i];
                Vector3 pNext = waypoints[i + 1];

                Vector3 v1 = pPrev - pCurr;
                Vector3 v2 = pNext - pCurr;
                float len1 = v1.magnitude;
                float len2 = v2.magnitude;

                if (len1 < 0.0001f || len2 < 0.0001f)
                {
                    continue;
                }

                Vector3 d1 = v1 / len1;
                Vector3 d2 = v2 / len2;

                // Skip fillet if nearly collinear
                if (Vector3.Dot(d1, d2) < -0.998f)
                {
                    outPoints.Add(pCurr);
                    continue;
                }

                float maxR = Mathf.Min(len1, len2) * 0.42f;
                float r = Mathf.Min(cornerRadius, maxR);

                Vector3 startFillet = pCurr + d1 * r;
                Vector3 endFillet = pCurr + d2 * r;

                AddIfDistinct(outPoints, startFillet);

                for (int s = 1; s < subdivs; s++)
                {
                    float t = (float)s / subdivs;
                    float u = 1f - t;
                    Vector3 filletPt = (u * u) * startFillet + (2f * u * t) * pCurr + (t * t) * endFillet;
                    AddIfDistinct(outPoints, filletPt);
                }

                AddIfDistinct(outPoints, endFillet);
            }

            AddIfDistinct(outPoints, waypoints[waypoints.Count - 1]);
        }

        private static void AddIfDistinct(List<Vector3> pts, Vector3 p)
        {
            if (pts.Count == 0 || (pts[pts.Count - 1] - p).sqrMagnitude > 0.000004f)
            {
                pts.Add(p);
            }
        }
    }
}
