using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring.MeshGen
{
    /// <summary>
    /// Procedurally generates a closed, UV-mapped 3D cylinder/swept-tube Mesh along
    /// a filleted 3D polyline using parallel-transport frames (zero twist),
    /// with end caps and an optional 3D directional cone/arrowhead at the destination.
    /// </summary>
    public class CylinderWireMeshGenerator
    {
        private readonly List<Vector3> vertices = new List<Vector3>(512);
        private readonly List<Vector3> normals = new List<Vector3>(512);
        private readonly List<Vector2> uvs = new List<Vector2>(512);
        private readonly List<int> triangles = new List<int>(2048);

        public void GenerateMesh(
            Mesh targetMesh,
            IReadOnlyList<Vector3> worldPoints,
            Transform localSpaceTransform,
            float radius,
            int radialSegments = 14,
            bool addEndCaps = true,
            bool addDirectionArrow = true)
        {
            if (targetMesh == null || worldPoints == null || worldPoints.Count < 2)
            {
                if (targetMesh != null) targetMesh.Clear();
                return;
            }

            int segs = Mathf.Clamp(radialSegments, 8, 24);
            float r = Mathf.Max(0.002f, radius);
            int ptCount = worldPoints.Count;

            vertices.Clear();
            normals.Clear();
            uvs.Clear();
            triangles.Clear();

            // Compute cumulative length for UVs
            float totalLen = 0f;
            for (int i = 1; i < ptCount; i++)
            {
                totalLen += Vector3.Distance(worldPoints[i - 1], worldPoints[i]);
            }
            if (totalLen < 0.0001f) totalLen = 0.0001f;

            // Initial parallel-transport frame
            Vector3 firstTangent = (GetPointLocal(worldPoints[1], localSpaceTransform) - GetPointLocal(worldPoints[0], localSpaceTransform));
            if (firstTangent.sqrMagnitude < 1e-8f) firstTangent = Vector3.forward;
            firstTangent.Normalize();

            Vector3 refUp = Mathf.Abs(Vector3.Dot(firstTangent, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 prevRight = Vector3.Cross(firstTangent, refUp).normalized;
            Vector3 prevUp = Vector3.Cross(prevRight, firstTangent).normalized;
            Vector3 prevTangent = firstTangent;

            float runningDist = 0f;
            int ringVertCount = segs + 1;

            for (int i = 0; i < ptCount; i++)
            {
                Vector3 curr = GetPointLocal(worldPoints[i], localSpaceTransform);
                Vector3 tangent;
                if (i == 0)
                    tangent = (GetPointLocal(worldPoints[1], localSpaceTransform) - curr);
                else if (i == ptCount - 1)
                    tangent = (curr - GetPointLocal(worldPoints[i - 1], localSpaceTransform));
                else
                    tangent = (GetPointLocal(worldPoints[i + 1], localSpaceTransform) - GetPointLocal(worldPoints[i - 1], localSpaceTransform));

                if (tangent.sqrMagnitude < 1e-8f) tangent = prevTangent;
                tangent.Normalize();

                if (i > 0)
                {
                    runningDist += Vector3.Distance(worldPoints[i - 1], worldPoints[i]);
                    Quaternion deltaRot = Quaternion.FromToRotation(prevTangent, tangent);
                    prevRight = (deltaRot * prevRight).normalized;
                    prevUp = Vector3.Cross(prevRight, tangent).normalized;
                    prevTangent = tangent;
                }

                float vCoord = (runningDist / totalLen) * 4f;

                for (int s = 0; s <= segs; s++)
                {
                    float angle = (float)s / segs * Mathf.PI * 2f;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);

                    Vector3 n = (prevRight * cos + prevUp * sin).normalized;
                    vertices.Add(curr + n * r);
                    normals.Add(n);
                    uvs.Add(new Vector2((float)s / segs, vCoord));
                }
            }

            // Tube side triangles
            for (int i = 0; i < ptCount - 1; i++)
            {
                int ringA = i * ringVertCount;
                int ringB = (i + 1) * ringVertCount;

                for (int s = 0; s < segs; s++)
                {
                    int a = ringA + s;
                    int b = a + 1;
                    int c = ringB + s;
                    int d = c + 1;

                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(b);

                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(d);
                }
            }

            // End caps
            if (addEndCaps)
            {
                Vector3 pStart = GetPointLocal(worldPoints[0], localSpaceTransform);
                Vector3 nStart = (pStart - GetPointLocal(worldPoints[1], localSpaceTransform)).normalized;
                AddCap(pStart, nStart, prevRight, prevUp, r, segs, flipWinding: true);

                Vector3 pEnd = GetPointLocal(worldPoints[ptCount - 1], localSpaceTransform);
                Vector3 nEnd = (pEnd - GetPointLocal(worldPoints[ptCount - 2], localSpaceTransform)).normalized;
                AddCap(pEnd, nEnd, prevRight, prevUp, r, segs, flipWinding: false);
            }

            // Optional 3D directional cone near the destination end
            if (addDirectionArrow && totalLen > r * 6f)
            {
                Vector3 pEnd = GetPointLocal(worldPoints[ptCount - 1], localSpaceTransform);
                Vector3 pPrev = GetPointLocal(worldPoints[ptCount - 2], localSpaceTransform);
                Vector3 dir = (pEnd - pPrev);
                float lastSegLen = dir.magnitude;
                if (lastSegLen > 0.001f)
                {
                    dir /= lastSegLen;
                    float arrowLen = Mathf.Min(r * 3.2f, lastSegLen * 0.45f);
                    float arrowBaseRadius = r * 1.95f;
                    Vector3 tipPos = pEnd - dir * Mathf.Min(r * 1.4f, lastSegLen * 0.2f);
                    Vector3 basePos = tipPos - dir * arrowLen;
                    AddDirectionCone(basePos, tipPos, dir, arrowBaseRadius, segs);
                }
            }

            targetMesh.Clear();
            targetMesh.SetVertices(vertices);
            targetMesh.SetNormals(normals);
            targetMesh.SetUVs(0, uvs);
            targetMesh.SetTriangles(triangles, 0, true);
            targetMesh.RecalculateBounds();
        }

        private void AddCap(Vector3 center, Vector3 capNormal, Vector3 rightHint, Vector3 upHint, float radius, int segs, bool flipWinding)
        {
            Vector3 tangent = Vector3.Cross(capNormal, upHint);
            if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.Cross(capNormal, rightHint);
            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(capNormal, tangent).normalized;

            int centerIdx = vertices.Count;
            vertices.Add(center);
            normals.Add(capNormal);
            uvs.Add(new Vector2(0.5f, 0.5f));

            int ringStart = vertices.Count;
            for (int s = 0; s <= segs; s++)
            {
                float angle = (float)s / segs * Mathf.PI * 2f;
                Vector3 radial = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
                vertices.Add(center + radial * radius);
                normals.Add(capNormal);
                uvs.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(angle), 0.5f + 0.5f * Mathf.Sin(angle)));
            }

            for (int s = 0; s < segs; s++)
            {
                if (flipWinding)
                {
                    triangles.Add(centerIdx);
                    triangles.Add(ringStart + s);
                    triangles.Add(ringStart + s + 1);
                }
                else
                {
                    triangles.Add(centerIdx);
                    triangles.Add(ringStart + s + 1);
                    triangles.Add(ringStart + s);
                }
            }
        }

        private void AddDirectionCone(Vector3 basePos, Vector3 tipPos, Vector3 forward, float baseRadius, int segs)
        {
            Vector3 refUp = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(forward, refUp).normalized;
            Vector3 up = Vector3.Cross(right, forward).normalized;

            int tipIdx = vertices.Count;
            vertices.Add(tipPos);
            normals.Add(forward);
            uvs.Add(new Vector2(0.5f, 1f));

            int baseRingStart = vertices.Count;
            for (int s = 0; s <= segs; s++)
            {
                float angle = (float)s / segs * Mathf.PI * 2f;
                Vector3 radial = (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)).normalized;
                Vector3 sideNormal = (radial + forward * 0.45f).normalized;
                vertices.Add(basePos + radial * baseRadius);
                normals.Add(sideNormal);
                uvs.Add(new Vector2((float)s / segs, 0f));
            }

            for (int s = 0; s < segs; s++)
            {
                triangles.Add(tipIdx);
                triangles.Add(baseRingStart + s + 1);
                triangles.Add(baseRingStart + s);
            }

            AddCap(basePos, -forward, right, up, baseRadius, segs, flipWinding: false);
        }

        private static Vector3 GetPointLocal(Vector3 worldPt, Transform localSpace)
        {
            return localSpace != null ? localSpace.InverseTransformPoint(worldPt) : worldPt;
        }
    }
}
