using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring.Core;
using Electrode.Wiring.MeshGen;
using Electrode.Wiring.Routing;

namespace Electrode.Wiring.Editing
{
    /// <summary>
    /// Scene representation of a single 3D routed wire.
    /// Owns MeshFilter, MeshRenderer, MeshCollider, and cached Mesh/polyline buffers.
    /// Rebuilds geometry only when dirty or when connected terminals move.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [SelectionBase]
    public class WireInstanceView : MonoBehaviour
    {
        [SerializeField] private WireData data;
        [SerializeField] private int radialSegments = 14;
        [SerializeField] private int cornerSubdivisions = 5;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private MeshCollider meshCollider;
        private Mesh proceduralMesh;
        private Material instanceMaterial;
        private WireMaterialLibrary materialLibrary;

        private readonly CylinderWireMeshGenerator meshGenerator = new CylinderWireMeshGenerator();
        private readonly List<Vector3> filletedBuffer = new List<Vector3>(64);

        private Vector3 lastStartPos;
        private Vector3 lastEndPos;
        private bool isSelected;
        private bool isPreview;
        private bool isDirty = true;

        public WireData Data => data;
        public bool IsSelected => isSelected;
        public bool IsPreview => isPreview;
        public IReadOnlyList<Vector3> FilletedPoints => filletedBuffer;

        private void Awake()
        {
            EnsureComponents();
        }

        private void EnsureComponents()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
            if (meshCollider == null) meshCollider = GetComponent<MeshCollider>();
            if (meshCollider == null && !isPreview)
            {
                meshCollider = gameObject.AddComponent<MeshCollider>();
            }
            if (proceduralMesh == null)
            {
                proceduralMesh = new Mesh { name = "RoutedWireMesh" };
                proceduralMesh.MarkDynamic();
                meshFilter.sharedMesh = proceduralMesh;
            }
        }

        public void Initialize(WireData wireData, WireMaterialLibrary matLib, int segments = 14, bool preview = false)
        {
            data = wireData;
            materialLibrary = matLib;
            radialSegments = Mathf.Clamp(segments, 8, 24);
            isPreview = preview;

            EnsureComponents();

            if (isPreview && meshCollider != null)
            {
                Destroy(meshCollider);
                meshCollider = null;
            }

            if (materialLibrary != null)
            {
                instanceMaterial = materialLibrary.CreateInstanceMaterial(data.phase);
                meshRenderer.sharedMaterial = instanceMaterial;
                materialLibrary.UpdateMaterialState(instanceMaterial, data.phase, isSelected, data.isEnergized, isPreview);
            }

            if (data.startTerminal != null) lastStartPos = data.startTerminal.WorldPosition;
            if (data.endTerminal != null) lastEndPos = data.endTerminal.WorldPosition;
            isDirty = true;
        }

        public void MarkDirty()
        {
            isDirty = true;
        }

        public void SetSelected(bool selected)
        {
            if (isSelected == selected) return;
            isSelected = selected;
            UpdateMaterial();
        }

        public void SetElectricalState(bool energized, float voltage)
        {
            if (data == null) return;
            if (data.isEnergized == energized && Mathf.Approximately(data.voltage, voltage)) return;
            data.isEnergized = energized;
            data.voltage = voltage;
            UpdateMaterial();
        }

        public void UpdateMaterial()
        {
            if (materialLibrary != null && instanceMaterial != null && data != null)
            {
                materialLibrary.UpdateMaterialState(instanceMaterial, data.phase, isSelected, data.isEnergized, isPreview);
            }
        }

        public bool HaveTerminalsMoved()
        {
            if (data == null || data.startTerminal == null || data.endTerminal == null) return false;
            Vector3 s = data.startTerminal.WorldPosition;
            Vector3 e = data.endTerminal.WorldPosition;
            return (s - lastStartPos).sqrMagnitude > 0.000001f || (e - lastEndPos).sqrMagnitude > 0.000001f;
        }

        /// <summary>
        /// Keeps manually edited wire endpoints and their locked normal stubs firmly attached
        /// to both model terminals whenever either device moves.
        /// </summary>
        public void PinEndpointsToTerminals()
        {
            if (data == null || data.startTerminal == null || data.endTerminal == null) return;

            var pts = data.manualWaypoints;
            if (pts == null || pts.Count < 2) return;

            Vector3 p0 = data.startTerminal.WorldPosition;
            Vector3 pn = data.endTerminal.WorldPosition;
            pts[0] = p0;
            pts[pts.Count - 1] = pn;

            if (pts.Count >= 4)
            {
                Vector3 nStart = data.startTerminal.ExitNormal;
                if (nStart.sqrMagnitude < 1e-6f) nStart = Vector3.up;
                Vector3 nEnd = data.endTerminal.ExitNormal;
                if (nEnd.sqrMagnitude < 1e-6f) nEnd = Vector3.up;

                float stubA = Mathf.Max(data.startTerminal.ExitStubLength, data.thickness * 2.0f);
                float stubB = Mathf.Max(data.endTerminal.EntryStubLength, data.thickness * 2.0f);

                pts[1] = p0 + nStart.normalized * stubA;
                pts[pts.Count - 2] = pn + nEnd.normalized * stubB;
            }

            isDirty = true;
        }

        public void RebuildFromData()
        {
            if (data == null) return;
            EnsureComponents();

            var waypoints = data.ActiveWaypoints;
            if (waypoints == null || waypoints.Count < 2) return;

            if (data.startTerminal != null) lastStartPos = data.startTerminal.WorldPosition;
            if (data.endTerminal != null) lastEndPos = data.endTerminal.WorldPosition;

            FilletPathBuilder.BuildFilletedPath(waypoints, data.cornerRadius, cornerSubdivisions, filletedBuffer);
            meshGenerator.GenerateMesh(
                proceduralMesh,
                filletedBuffer,
                transform,
                data.thickness,
                radialSegments,
                addEndCaps: true,
                addDirectionArrow: data.showDirectionArrow);

            if (meshCollider != null && !isPreview)
            {
                meshCollider.sharedMesh = null;
                meshCollider.sharedMesh = proceduralMesh;
            }

            isDirty = false;
        }

        private void LateUpdate()
        {
            if (isDirty)
            {
                RebuildFromData();
            }
        }

        private void OnDestroy()
        {
            if (proceduralMesh != null) Destroy(proceduralMesh);
            if (instanceMaterial != null) Destroy(instanceMaterial);
        }
    }
}
