using System;
using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring
{
    public enum WireRoutingStyle
    {
        PipelineElbow,
        StraightLine,
        CatenarySag
    }

    /// <summary>
    /// Renders a 3D pipeline/conduit wire between two spherical snap-connector ends.
    /// Supports orthogonal 90-degree rounded elbows, dynamic snap validation,
    /// and live electrical glow simulation.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [SelectionBase]
    public class CylindricalWire : MonoBehaviour
    {
        [Header("Connector Ends (Spheres)")]
        [SerializeField] private WireConnectorEnd endA;
        [SerializeField] private WireConnectorEnd endB;

        [Header("Pipeline Routing Style")]
        [SerializeField] private WireRoutingStyle routingStyle = WireRoutingStyle.PipelineElbow;

        [Header("Cylindrical Geometry")]
        [SerializeField] private float wireRadius = 0.006f;
        [SerializeField] private float sphereScaleMultiplier = 1.6f;
        [Range(6, 16)] [SerializeField] private int radialSegments = 10;
        [Range(12, 48)] [SerializeField] private int curveSegments = 28;
        [SerializeField] private float elbowCornerRadius = 0.02f;

        [Header("Wire Aesthetics")]
        [SerializeField] private Color wireColor = new Color(0.85f, 0.15f, 0.15f, 1.0f);
        [SerializeField] private Color energizedGlowColor = new Color(1.0f, 0.9f, 0.2f, 1.0f);
        [SerializeField] private string phaseName = "Phase L1";

        [Header("Electrical & Connection State")]
        [SerializeField] private bool isEnergized = false;
        [SerializeField] private float voltage = 0.0f;

        public WireConnectorEnd EndA => endA;
        public WireConnectorEnd EndB => endB;
        public Color WireColor => wireColor;
        public bool IsEnergized => isEnergized;
        public float Voltage => voltage;
        public string PhaseName => phaseName;
        public float WireRadius => wireRadius;

        private bool isSelected = false;
        public bool IsSelected => isSelected;

        public bool IsFullyConnected => (endA != null && endA.IsConnected && endB != null && endB.IsConnected);

        public event Action OnConnectionChanged;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh proceduralMesh;
        private Material wireMaterial;
        private Vector3[] curvePoints;
        private readonly List<Vector3> pipelineWaypoints = new List<Vector3>(16);

        private void Awake()
        {
            meshFilter = GetComponent<MeshFilter>();
            meshRenderer = GetComponent<MeshRenderer>();

            proceduralMesh = new Mesh { name = "CylindricalWireMesh" };
            meshFilter.sharedMesh = proceduralMesh;

            SetupMaterial();
            curvePoints = new Vector3[curveSegments + 1];
        }

        private void Start()
        {
            EnsureConnectorEnds();
            RebuildWireMesh();
            UpdateVisualAppearance();
        }

        private void LateUpdate()
        {
            if (endA == null || endB == null) return;

            if (endA.transform.hasChanged || endB.transform.hasChanged || transform.hasChanged)
            {
                RebuildWireMesh();
                endA.transform.hasChanged = false;
                endB.transform.hasChanged = false;
                transform.hasChanged = false;
            }

            UpdateEmissionPulse();
        }

        public void SetWireDimensions(float radius, float cornerRadius, float snapThreshold)
        {
            wireRadius = Mathf.Max(0.0015f, radius);
            elbowCornerRadius = Mathf.Max(0.004f, cornerRadius);

            float sphereDia = wireRadius * sphereScaleMultiplier * 2.0f;
            if (endA != null)
            {
                endA.transform.localScale = Vector3.one * sphereDia;
                endA.SetSnapThreshold(snapThreshold);
            }
            if (endB != null)
            {
                endB.transform.localScale = Vector3.one * sphereDia;
                endB.SetSnapThreshold(snapThreshold);
            }
        }

        public void Setup(WireConnectorEnd a, WireConnectorEnd b, Color color, string phase)
        {
            endA = a;
            endB = b;
            wireColor = color;
            phaseName = phase;

            if (endA != null) endA.SetParentWire(this);
            if (endB != null) endB.SetParentWire(this);

            SetupMaterial();
            RebuildWireMesh();
            UpdateVisualAppearance();
        }

        public void SetSelected(bool selected)
        {
            if (isSelected == selected) return;
            isSelected = selected;
            UpdateVisualAppearance();
        }

        public void DeleteWire()
        {
            WireSpawner spawner = GetComponentInParent<WireSpawner>() ?? FindFirstObjectByType<WireSpawner>();
            if (spawner != null)
            {
                spawner.RemoveWire(this);
            }
            else
            {
                if (endA != null && endA.SnappedTerminal != null) endA.SnappedTerminal.Disconnect(endA);
                if (endB != null && endB.SnappedTerminal != null) endB.SnappedTerminal.Disconnect(endB);
                Destroy(gameObject);
            }
        }

        private void SetupMaterial()
        {
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();

            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                         ?? Shader.Find("Standard");

            wireMaterial = new Material(shader);
            wireMaterial.color = wireColor;
            if (wireMaterial.HasProperty("_BaseColor")) wireMaterial.SetColor("_BaseColor", wireColor);
            if (wireMaterial.HasProperty("_Smoothness")) wireMaterial.SetFloat("_Smoothness", 0.7f);
            meshRenderer.material = wireMaterial;
        }

        public void EnsureConnectorEnds()
        {
            if (endA == null)
            {
                endA = CreateConnectorSphere("EndA", transform.position - transform.right * 0.15f);
            }
            if (endB == null)
            {
                endB = CreateConnectorSphere("EndB", transform.position + transform.right * 0.15f);
            }

            endA.SetParentWire(this);
            endB.SetParentWire(this);
        }

        private WireConnectorEnd CreateConnectorSphere(string sphereName, Vector3 pos)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = sphereName;
            sphere.transform.SetParent(transform, true);
            sphere.transform.position = pos;

            float sphereRadius = wireRadius * sphereScaleMultiplier;
            sphere.transform.localScale = Vector3.one * (sphereRadius * 2.0f);

            SphereCollider sc = sphere.GetComponent<SphereCollider>();
            sc.radius = 1.6f;

            return sphere.AddComponent<WireConnectorEnd>();
        }

        public void ValidateConnectionState()
        {
            if ((endA == null || !endA.IsConnected) && (endB == null || !endB.IsConnected))
            {
                Debug.Log($"[CylindricalWire] Wire {name} dropped without any terminal connections. Cleaning up.");
                WireSpawner spawner = GetComponentInParent<WireSpawner>() ?? FindFirstObjectByType<WireSpawner>();
                if (spawner != null)
                {
                    spawner.RemoveWire(this);
                }
                else
                {
                    Destroy(gameObject);
                }
                return;
            }

            UpdateVisualAppearance();
            OnConnectionChanged?.Invoke();
        }

        private void UpdateVisualAppearance()
        {
            if (wireMaterial == null) return;

            if (isSelected)
            {
                Color c = wireColor;
                c.a = 1.0f;
                wireMaterial.color = c;
                if (wireMaterial.HasProperty("_BaseColor")) wireMaterial.SetColor("_BaseColor", c);
                wireMaterial.EnableKeyword("_EMISSION");
                if (wireMaterial.HasProperty("_EmissionColor")) wireMaterial.SetColor("_EmissionColor", new Color(0.2f, 0.75f, 1.0f) * 2.0f);
                return;
            }

            Color col = wireColor;
            col.a = IsFullyConnected ? 1.0f : 0.7f;
            wireMaterial.color = col;
            if (wireMaterial.HasProperty("_BaseColor")) wireMaterial.SetColor("_BaseColor", col);

            if (isEnergized)
            {
                wireMaterial.EnableKeyword("_EMISSION");
                if (wireMaterial.HasProperty("_EmissionColor")) wireMaterial.SetColor("_EmissionColor", energizedGlowColor * 1.6f);
            }
            else
            {
                wireMaterial.DisableKeyword("_EMISSION");
                if (wireMaterial.HasProperty("_EmissionColor")) wireMaterial.SetColor("_EmissionColor", Color.black);
            }
        }

        public void SetElectricalState(bool energized, float volt)
        {
            isEnergized = energized && IsFullyConnected;
            voltage = isEnergized ? volt : 0.0f;

            if (wireMaterial != null)
            {
                if (isEnergized)
                {
                    wireMaterial.EnableKeyword("_EMISSION");
                    if (wireMaterial.HasProperty("_EmissionColor")) wireMaterial.SetColor("_EmissionColor", energizedGlowColor * 1.6f);
                }
                else if (!isSelected)
                {
                    wireMaterial.DisableKeyword("_EMISSION");
                    if (wireMaterial.HasProperty("_EmissionColor")) wireMaterial.SetColor("_EmissionColor", Color.black);
                }
            }
        }

        private void UpdateEmissionPulse()
        {
            if (!isEnergized || isSelected || wireMaterial == null) return;
            float pulse = 1.2f + Mathf.Sin(Time.time * 10.0f) * 0.35f;
            if (wireMaterial.HasProperty("_EmissionColor"))
            {
                wireMaterial.SetColor("_EmissionColor", energizedGlowColor * pulse);
            }
        }

        public void NotifyConnectionChanged()
        {
            ValidateConnectionState();
        }

        #region Procedural 3D Pipeline & Wire Mesh Generation
        public void RebuildWireMesh()
        {
            if (endA == null || endB == null) return;
            if (curvePoints == null || curvePoints.Length != curveSegments + 1)
            {
                curvePoints = new Vector3[curveSegments + 1];
            }

            Vector3 pA = endA.transform.position;
            Vector3 pB = endB.transform.position;

            switch (routingStyle)
            {
                case WireRoutingStyle.PipelineElbow:
                    BuildPipelineElbowPath(pA, pB);
                    break;
                case WireRoutingStyle.StraightLine:
                    BuildStraightLinePath(pA, pB);
                    break;
                case WireRoutingStyle.CatenarySag:
                default:
                    BuildCatenaryPath(pA, pB);
                    break;
            }

            int ringVertexCount = radialSegments + 1;
            int totalVertices = (curveSegments + 1) * ringVertexCount;
            int totalIndices = curveSegments * radialSegments * 6;

            Vector3[] vertices = new Vector3[totalVertices];
            Vector3[] normals = new Vector3[totalVertices];
            Vector2[] uvs = new Vector2[totalVertices];
            int[] triangles = new int[totalIndices];

            int vertIdx = 0;
            int triIdx = 0;

            for (int i = 0; i <= curveSegments; i++)
            {
                Vector3 current = curvePoints[i];
                Vector3 forward;
                if (i == 0) forward = (curvePoints[1] - current).normalized;
                else if (i == curveSegments) forward = (current - curvePoints[i - 1]).normalized;
                else forward = (curvePoints[i + 1] - curvePoints[i - 1]).normalized;

                if (forward == Vector3.zero) forward = Vector3.forward;

                Vector3 up = Vector3.up;
                if (Mathf.Abs(Vector3.Dot(forward, up)) > 0.88f) up = Vector3.right;
                Vector3 right = Vector3.Cross(forward, up).normalized;
                up = Vector3.Cross(right, forward).normalized;

                float vCoord = (float)i / curveSegments;

                for (int r = 0; r <= radialSegments; r++)
                {
                    float angle = (float)r / radialSegments * Mathf.PI * 2.0f;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);

                    Vector3 normal = (right * cos + up * sin).normalized;
                    vertices[vertIdx] = current + normal * wireRadius;
                    normals[vertIdx] = normal;
                    uvs[vertIdx] = new Vector2((float)r / radialSegments, vCoord * 4.0f);
                    vertIdx++;
                }
            }

            for (int i = 0; i < curveSegments; i++)
            {
                int ringStart = i * ringVertexCount;
                int nextRingStart = (i + 1) * ringVertexCount;

                for (int r = 0; r < radialSegments; r++)
                {
                    int current = ringStart + r;
                    int next = current + 1;
                    int above = nextRingStart + r;
                    int aboveNext = above + 1;

                    triangles[triIdx++] = current;
                    triangles[triIdx++] = above;
                    triangles[triIdx++] = next;

                    triangles[triIdx++] = next;
                    triangles[triIdx++] = above;
                    triangles[triIdx++] = aboveNext;
                }
            }

            proceduralMesh.Clear();
            proceduralMesh.vertices = vertices;
            proceduralMesh.normals = normals;
            proceduralMesh.uv = uvs;
            proceduralMesh.triangles = triangles;
            proceduralMesh.RecalculateBounds();

            MeshCollider mc = GetComponent<MeshCollider>();
            if (mc == null) mc = gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = null;
            mc.sharedMesh = proceduralMesh;
        }

        private void BuildPipelineElbowPath(Vector3 pA, Vector3 pB)
        {
            pipelineWaypoints.Clear();

            Vector3 exitA = (endA != null && endA.SnappedTerminal != null)
                ? endA.SnappedTerminal.OutwardDirection
                : (pB - pA).normalized;

            Vector3 exitB = (endB != null && endB.SnappedTerminal != null)
                ? endB.SnappedTerminal.OutwardDirection
                : (pA - pB).normalized;

            float span = Vector3.Distance(pA, pB);
            float stub = Mathf.Clamp(span * 0.14f, wireRadius * 3f, 0.15f);

            Vector3 stubA = pA + exitA * stub;
            Vector3 stubB = pB + exitB * stub;

            pipelineWaypoints.Add(pA);
            pipelineWaypoints.Add(stubA);

            Vector3 mid = (stubA + stubB) * 0.5f;

            if (Mathf.Abs(stubA.y - stubB.y) > Mathf.Abs(stubA.x - stubB.x))
            {
                pipelineWaypoints.Add(new Vector3(stubA.x, mid.y, stubA.z));
                pipelineWaypoints.Add(new Vector3(stubB.x, mid.y, stubB.z));
            }
            else
            {
                pipelineWaypoints.Add(new Vector3(mid.x, stubA.y, stubA.z));
                pipelineWaypoints.Add(new Vector3(mid.x, stubB.y, stubB.z));
            }

            pipelineWaypoints.Add(stubB);
            pipelineWaypoints.Add(pB);

            SamplePolylineWithCornerFillets(pipelineWaypoints, elbowCornerRadius, curvePoints);
        }

        private void BuildStraightLinePath(Vector3 pA, Vector3 pB)
        {
            for (int i = 0; i <= curveSegments; i++)
            {
                float t = (float)i / curveSegments;
                Vector3 worldPt = Vector3.Lerp(pA, pB, t);
                curvePoints[i] = transform.InverseTransformPoint(worldPt);
            }
        }

        private void BuildCatenaryPath(Vector3 pA, Vector3 pB)
        {
            float span = Vector3.Distance(pA, pB);
            float sag = Mathf.Clamp(span * 0.08f, 0.005f, 0.15f);
            Vector3 midPoint = (pA + pB) * 0.5f + Vector3.down * sag;

            for (int i = 0; i <= curveSegments; i++)
            {
                float t = (float)i / curveSegments;
                Vector3 worldPt = (1 - t) * (1 - t) * pA + 2 * (1 - t) * t * midPoint + t * t * pB;
                curvePoints[i] = transform.InverseTransformPoint(worldPt);
            }
        }

        private void SamplePolylineWithCornerFillets(List<Vector3> waypoints, float radius, Vector3[] output)
        {
            if (waypoints.Count < 2) return;

            List<Vector3> densePoints = new List<Vector3>(64);
            densePoints.Add(waypoints[0]);

            for (int i = 1; i < waypoints.Count - 1; i++)
            {
                Vector3 pPrev = waypoints[i - 1];
                Vector3 pCurr = waypoints[i];
                Vector3 pNext = waypoints[i + 1];

                Vector3 d1 = (pPrev - pCurr).normalized;
                Vector3 d2 = (pNext - pCurr).normalized;

                float maxR = Mathf.Min(Vector3.Distance(pPrev, pCurr), Vector3.Distance(pNext, pCurr)) * 0.45f;
                float r = Mathf.Min(radius, maxR);

                Vector3 startFillet = pCurr + d1 * r;
                Vector3 endFillet = pCurr + d2 * r;

                densePoints.Add(startFillet);

                for (int s = 1; s <= 4; s++)
                {
                    float t = s / 5.0f;
                    Vector3 filletPt = (1 - t) * (1 - t) * startFillet + 2 * (1 - t) * t * pCurr + t * t * endFillet;
                    densePoints.Add(filletPt);
                }

                densePoints.Add(endFillet);
            }

            densePoints.Add(waypoints[waypoints.Count - 1]);

            float[] cumDist = new float[densePoints.Count];
            cumDist[0] = 0;
            for (int i = 1; i < densePoints.Count; i++)
            {
                cumDist[i] = cumDist[i - 1] + Vector3.Distance(densePoints[i - 1], densePoints[i]);
            }

            float totalLength = cumDist[cumDist.Length - 1];
            if (totalLength < 0.0001f) totalLength = 0.0001f;

            for (int i = 0; i <= curveSegments; i++)
            {
                float targetDist = ((float)i / curveSegments) * totalLength;

                int seg = 0;
                while (seg < cumDist.Length - 2 && cumDist[seg + 1] < targetDist)
                {
                    seg++;
                }

                float segLen = cumDist[seg + 1] - cumDist[seg];
                float t = segLen > 0.0001f ? (targetDist - cumDist[seg]) / segLen : 0f;
                Vector3 worldPt = Vector3.Lerp(densePoints[seg], densePoints[seg + 1], t);
                output[i] = transform.InverseTransformPoint(worldPt);
            }
        }
        #endregion
    }
}
