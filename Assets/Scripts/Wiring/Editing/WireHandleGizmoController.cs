using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring.Core;
using Electrode.Wiring.Routing;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.Wiring.Editing
{
    /// <summary>
    /// Interactive midpoint pill/capsule handle placed on each straight segment of a selected wire.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    public class WireHandleNode : MonoBehaviour
    {
        public int SegmentStartIndex { get; private set; }
        public AxisDirection SegmentAxis { get; private set; }
        public WireHandleGizmoController Owner { get; private set; }

        private MeshRenderer meshRenderer;
        private Material matInstance;

        public void Setup(
            WireHandleGizmoController owner,
            int segStartIndex,
            Vector3 pA,
            Vector3 pB,
            float pillRadius,
            Color color)
        {
            Owner = owner;
            SegmentStartIndex = segStartIndex;

            Vector3 delta = pB - pA;
            float segLen = delta.magnitude;
            SegmentAxis = OrthogonalPathSimplifier.GetDominantAxis(delta);

            transform.position = (pA + pB) * 0.5f;
            if (segLen > 0.0001f)
            {
                transform.rotation = Quaternion.FromToRotation(Vector3.up, delta / segLen);
            }

            float pillHalfLen = Mathf.Clamp(segLen * 0.22f, pillRadius * 1.4f, pillRadius * 3.2f);
            transform.localScale = new Vector3(pillRadius * 2f, pillHalfLen, pillRadius * 2f);

            CapsuleCollider cc = GetComponent<CapsuleCollider>();
            cc.isTrigger = false;
            cc.radius = 0.75f;
            cc.height = 2.2f;

            meshRenderer = GetComponent<MeshRenderer>();
            if (meshRenderer != null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                matInstance = new Material(shader);
                matInstance.color = color;
                if (matInstance.HasProperty("_BaseColor")) matInstance.SetColor("_BaseColor", color);
                meshRenderer.material = matInstance;
            }
        }

        public void SetHover(bool hovered)
        {
            if (matInstance == null) return;
            Color c = hovered ? Color.white : new Color(0.15f, 0.85f, 1.0f, 1.0f);
            matInstance.color = c;
            if (matInstance.HasProperty("_BaseColor")) matInstance.SetColor("_BaseColor", c);
        }

        private void OnDestroy()
        {
            if (matInstance != null) Destroy(matInstance);
        }
    }

    /// <summary>
    /// Lucidchart-style Orthogonal Segment-Drag controller:
    /// - Spawns selectable pill handles at the midpoint of each editable straight segment.
    /// - Dragging a segment moves it perpendicularly, stretching/shrinking adjacent segments at 90 deg.
    /// - If an endpoint is pinned to a terminal stub, auto-splits the segment by inserting 2 new joints (Z-step).
    /// - On drag end, runs OrthogonalPathSimplifier.Simplify() to auto-merge collinear/zero-length segments.
    /// </summary>
    public class WireHandleGizmoController : MonoBehaviour
    {
        [SerializeField] private float handleRadius = 0.032f;
        [SerializeField] private Color handleColor = new Color(0.15f, 0.85f, 1.0f, 1.0f);
        [SerializeField] private float mergeEpsilon = 0.01f;

        [Header("Lane Separation on Drag")]
        [SerializeField] private bool enforceLaneSeparationOnDrag = true;
        [SerializeField] private float minWireSeparation = 0.12f;

        [Header("Debug")]
        [SerializeField] private bool debugHandles = false;

        private const string HandleLayerName = "WireHandles";

        private IReadOnlyList<WireInstanceView> allNetworkWires;
        private IReadOnlyList<Bounds> deviceClearanceBounds;

        private readonly List<WireHandleNode> activeHandles = new List<WireHandleNode>(12);
        private WireInstanceView selectedView;
        private WireHandleNode draggingHandle;
        private Plane dragPlane;
        private Vector3 dragStartPlanePoint;
        private Vector3 dragBasePointA;
        private Vector3 dragBasePointB;
        private int activeSegIndex;
        private AxisDirection activeSegAxis;
        private bool splitDoneForThisDrag;
        private Camera mainCamera;

        public WireInstanceView SelectedView => selectedView;
        public bool IsDraggingHandle => draggingHandle != null;

        public void SetHandleRadius(float radius)
        {
            handleRadius = Mathf.Max(0.012f, radius);
        }

        public void ConfigureSeparation(
            bool enforce,
            float minSep,
            IReadOnlyList<WireInstanceView> wires,
            IReadOnlyList<Bounds> deviceBounds = null)
        {
            enforceLaneSeparationOnDrag = enforce;
            minWireSeparation = Mathf.Max(0.03f, minSep);
            allNetworkWires = wires;
            deviceClearanceBounds = deviceBounds;
        }

        public void ShowHandlesFor(WireInstanceView view)
        {
            ClearHandles();
            selectedView = view;
            if (selectedView == null || selectedView.Data == null) return;

            var pts = selectedView.Data.ActiveWaypoints;
            if (pts == null || pts.Count < 2) return;

            float r = Mathf.Max(handleRadius, selectedView.Data.thickness * 1.45f);

            // Place midpoint pill handles on straight segments (skip tiny fixed stubs if long enough)
            for (int i = 0; i < pts.Count - 1; i++)
            {
                bool isFirstStub = (i == 0 && pts.Count > 3);
                bool isLastStub = (i == pts.Count - 2 && pts.Count > 3);
                if (isFirstStub || isLastStub) continue;

                float segLen = Vector3.Distance(pts[i], pts[i + 1]);
                if (segLen < r * 1.2f) continue;

                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                go.name = $"WireSegHandle_{i}";
                go.transform.SetParent(transform, true);

                int handleLayer = LayerMask.NameToLayer(HandleLayerName);
                if (handleLayer != -1)
                {
                    go.layer = handleLayer;
                }

                WireHandleNode node = go.AddComponent<WireHandleNode>();
                node.Setup(this, i, pts[i], pts[i + 1], r, handleColor);
                activeHandles.Add(node);
            }
        }

        public void RefreshHandlePositions()
        {
            if (selectedView != null)
            {
                ShowHandlesFor(selectedView);
            }
        }

        public void ClearHandles()
        {
            draggingHandle = null;
            for (int i = 0; i < activeHandles.Count; i++)
            {
                if (activeHandles[i] != null) Destroy(activeHandles[i].gameObject);
            }
            activeHandles.Clear();
            selectedView = null;
        }

        public void BeginDragHandle(WireHandleNode node, Vector2 screenPos)
        {
            if (node == null || selectedView == null || selectedView.Data == null) return;
            if (selectedView.Data.isLocked) return;

            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            WireData data = selectedView.Data;
            if (data.autoRoute)
            {
                data.CopyAutoToManualWaypoints();
                data.autoRoute = false;
            }

            var pts = data.manualWaypoints;
            if (node.SegmentStartIndex < 0 || node.SegmentStartIndex >= pts.Count - 1) return;

            draggingHandle = node;
            draggingHandle.SetHover(true);
            activeSegIndex = node.SegmentStartIndex;
            activeSegAxis = node.SegmentAxis;
            dragBasePointA = pts[activeSegIndex];
            dragBasePointB = pts[activeSegIndex + 1];
            splitDoneForThisDrag = false;

            dragPlane = BuildDragPlane(activeSegAxis, node.transform.position);
            Ray ray = mainCamera.ScreenPointToRay(screenPos);
            if (dragPlane.Raycast(ray, out float enter) && enter > 0.05f)
            {
                dragStartPlanePoint = ray.GetPoint(enter);
            }
            else
            {
                dragStartPlanePoint = node.transform.position;
            }

            if (debugHandles)
            {
                Debug.Log($"[WireHandleGizmo] BeginDrag seg={activeSegIndex} axis={activeSegAxis} start={dragStartPlanePoint}");
            }
        }

        private Plane BuildDragPlane(AxisDirection segAxis, Vector3 origin)
        {
            if (segAxis == AxisDirection.Y)
            {
                // Use horizontal plane when camera looks down enough; otherwise use vertical camera-facing plane
                if (Mathf.Abs(mainCamera.transform.forward.y) > 0.22f)
                {
                    return new Plane(Vector3.up, origin);
                }
                Vector3 flatFwd = mainCamera.transform.forward;
                flatFwd.y = 0f;
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                return new Plane(-flatFwd.normalized, origin);
            }

            return new Plane(-mainCamera.transform.forward, origin);
        }

        public void DragHandle(Vector2 screenPos)
        {
            if (draggingHandle == null || selectedView == null || selectedView.Data == null) return;
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            Ray ray = mainCamera.ScreenPointToRay(screenPos);
            if (!dragPlane.Raycast(ray, out float enter) || enter <= 0.05f) return;

            Vector3 rawDelta = ray.GetPoint(enter) - dragStartPlanePoint;
            Vector3 perpDelta = ComputePerpendicularDelta(rawDelta, activeSegAxis);

            var pts = selectedView.Data.manualWaypoints;
            if (activeSegIndex < 0 || activeSegIndex >= pts.Count - 1) return;

            // Only segments adjacent to locked terminal stubs (P1 or Pn_1) need a 2-joint step insertion
            bool startPinned = activeSegIndex <= 1;
            bool endPinned = (activeSegIndex + 1) >= (pts.Count - 2);

            if (!splitDoneForThisDrag && (startPinned || endPinned) && perpDelta.sqrMagnitude > 0.000025f)
            {
                // Auto-insert a perpendicular Z/X/Y step (2 new joints) in the middle of the pinned segment
                Vector3 segA = pts[activeSegIndex];
                Vector3 segB = pts[activeSegIndex + 1];
                Vector3 q1 = Vector3.Lerp(segA, segB, 0.35f);
                Vector3 q2 = Vector3.Lerp(segA, segB, 0.65f);

                pts.Insert(activeSegIndex + 1, q2);
                pts.Insert(activeSegIndex + 1, q1);

                activeSegIndex += 1;
                dragBasePointA = pts[activeSegIndex];
                dragBasePointB = pts[activeSegIndex + 1];
                splitDoneForThisDrag = true;

                if (debugHandles)
                {
                    Debug.Log($"[WireHandleGizmo] Inserted 2-joint step at seg={activeSegIndex}");
                }
            }

            if (splitDoneForThisDrag || (!startPinned && !endPinned))
            {
                Vector3 nextA = dragBasePointA + perpDelta;
                Vector3 nextB = dragBasePointB + perpDelta;

                if (enforceLaneSeparationOnDrag)
                {
                    Vector3 bodyNudge = ClampOutsideDeviceBounds(nextA, nextB, perpDelta);
                    nextA += bodyNudge;
                    nextB += bodyNudge;

                    Vector3 nudge = ResolveParallelLaneCollision(nextA, nextB, activeSegAxis, perpDelta);
                    nextA += nudge;
                    nextB += nudge;
                }

                pts[activeSegIndex] = nextA;
                pts[activeSegIndex + 1] = nextB;

                draggingHandle.transform.position = (pts[activeSegIndex] + pts[activeSegIndex + 1]) * 0.5f;
                selectedView.RebuildFromData();

                if (debugHandles)
                {
                    Debug.Log($"[WireHandleGizmo] Drag seg={activeSegIndex} rawDelta={rawDelta} perpDelta={perpDelta}");
                }
            }
        }

        private Vector3 ClampOutsideDeviceBounds(Vector3 segA, Vector3 segB, Vector3 perpDelta)
        {
            if (deviceClearanceBounds == null || perpDelta.sqrMagnitude < 1e-6f) return Vector3.zero;

            Vector3 totalNudge = Vector3.zero;
            for (int i = 0; i < deviceClearanceBounds.Count; i++)
            {
                Bounds b = deviceClearanceBounds[i];
                if (!OrthogonalLaneRouter.SegmentIntersectsBounds(segA + totalNudge, segB + totalNudge, b))
                    continue;

                Vector3 p = (segA + segB) * 0.5f + totalNudge;
                if (Mathf.Abs(perpDelta.y) >= Mathf.Abs(perpDelta.x) && Mathf.Abs(perpDelta.y) >= Mathf.Abs(perpDelta.z))
                {
                    float targetY = perpDelta.y >= 0f ? b.max.y + 0.01f : b.min.y - 0.01f;
                    totalNudge.y += targetY - p.y;
                }
                else if (Mathf.Abs(perpDelta.x) >= Mathf.Abs(perpDelta.z))
                {
                    float targetX = perpDelta.x >= 0f ? b.max.x + 0.01f : b.min.x - 0.01f;
                    totalNudge.x += targetX - p.x;
                }
                else
                {
                    float targetZ = perpDelta.z >= 0f ? b.max.z + 0.01f : b.min.z - 0.01f;
                    totalNudge.z += targetZ - p.z;
                }
            }

            return totalNudge;
        }

        private Vector3 ResolveParallelLaneCollision(Vector3 segA, Vector3 segB, AxisDirection segAxis, Vector3 perpDelta)
        {
            if (allNetworkWires == null || perpDelta.sqrMagnitude < 1e-6f) return Vector3.zero;

            Vector3 perpDir = perpDelta.normalized;
            float minSep = Mathf.Max(minWireSeparation, selectedView.Data.thickness * 2.2f + 0.02f);

            for (int w = 0; w < allNetworkWires.Count; w++)
            {
                WireInstanceView other = allNetworkWires[w];
                if (other == null || other == selectedView || other.Data == null) continue;

                var otherPts = other.Data.ActiveWaypoints;
                if (otherPts == null) continue;

                for (int i = 0; i < otherPts.Count - 1; i++)
                {
                    AxisDirection otherAxis = OrthogonalPathSimplifier.GetDominantAxis(otherPts[i + 1] - otherPts[i]);
                    if (otherAxis != segAxis) continue;

                    float dist = SegmentToSegmentDistance(segA, segB, otherPts[i], otherPts[i + 1]);
                    if (dist < minSep)
                    {
                        return perpDir * (minSep - dist + 0.005f);
                    }
                }
            }

            return Vector3.zero;
        }

        private static float SegmentToSegmentDistance(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            Vector3 midA = (a0 + a1) * 0.5f;
            Vector3 ab = b1 - b0;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector3.Distance(midA, b0);
            float t = Mathf.Clamp01(Vector3.Dot(midA - b0, ab) / lenSq);
            Vector3 proj = b0 + ab * t;
            return Vector3.Distance(midA, proj);
        }

        public void EndDragHandle()
        {
            if (draggingHandle == null) return;
            draggingHandle.SetHover(false);
            draggingHandle = null;

            if (selectedView != null && selectedView.Data != null)
            {
                OrthogonalPathSimplifier.Simplify(
                    selectedView.Data.manualWaypoints,
                    Mathf.Max(mergeEpsilon, selectedView.Data.thickness * 0.6f),
                    lockEndStubs: true);
                selectedView.RebuildFromData();
                ShowHandlesFor(selectedView);
                WireEventBus.PublishRerouted(selectedView.Data);
            }
        }

        private Vector3 ComputePerpendicularDelta(Vector3 rawDelta, AxisDirection segAxis)
        {
            bool depthModifier = IsDepthModifierHeld();
            Vector3 camRight = mainCamera != null ? mainCamera.transform.right : Vector3.right;
            bool screenRightIsZ = Mathf.Abs(camRight.z) > Mathf.Abs(camRight.x);

            switch (segAxis)
            {
                case AxisDirection.X:
                    return depthModifier
                        ? new Vector3(0f, 0f, rawDelta.z)
                        : new Vector3(0f, rawDelta.y, 0f);

                case AxisDirection.Y:
                    if (screenRightIsZ)
                    {
                        return depthModifier
                            ? new Vector3(rawDelta.x, 0f, 0f)
                            : new Vector3(0f, 0f, rawDelta.z);
                    }
                    return depthModifier
                        ? new Vector3(0f, 0f, rawDelta.z)
                        : new Vector3(rawDelta.x, 0f, 0f);

                case AxisDirection.Z:
                    return depthModifier
                        ? new Vector3(rawDelta.x, 0f, 0f)
                        : new Vector3(0f, rawDelta.y, 0f);

                default:
                    return rawDelta;
            }
        }

        private static bool IsDepthModifierHeld()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
                return Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
            return false;
        }
    }
}
