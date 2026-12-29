using UnityEngine;
using UnityEngine.EventSystems;
using Electrode.UI;
using Electrode.UI.DeviceInspector;
using Electrode.Wiring.Editing;
using Electrode.Wiring.Integration;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.Mounting
{
    /// <summary>
    /// Enforces surface-locked dragging (WallOnly on 'wall', GroundOnly on 'Plane'/'ground')
    /// aligned by each device's Mount_Point / Mount_Point_ground.
    /// Blocks drag starts when over UI, dragging a WireHandleNode, or creating a wire.
    /// </summary>
    public class WallDragController : MonoBehaviour
    {
        [Header("Surface Targets")]
        [SerializeField] private Collider wallCollider;
        [SerializeField] private Collider groundCollider;
        [SerializeField] private float dragStartThresholdPx = 7f;
        [SerializeField] private float raycastDistance = 150f;

        private Camera mainCamera;
        private WireHandleGizmoController handleGizmo;
        private WireInteractionController wireInteraction;
        private WireNetworkManager wireNetworkManager;

        private SurfaceMountConstraint candidateDevice;
        private SurfaceMountConstraint activeDragDevice;
        private Vector2 pointerDownPos;
        private bool pointerTracking = false;

        public bool IsDraggingDevice => activeDragDevice != null;

        private void Awake()
        {
            mainCamera = Camera.main;
            DiscoverSurfaces();
        }

        private void Start()
        {
            DiscoverSurfaces();
            handleGizmo = FindFirstObjectByType<WireHandleGizmoController>();
            wireInteraction = FindFirstObjectByType<WireInteractionController>();
            wireNetworkManager = FindFirstObjectByType<WireNetworkManager>();
        }

        public void DiscoverSurfaces()
        {
            if (wallCollider == null)
            {
                GameObject wallObj = GameObject.Find("wall");
                if (wallObj != null) wallCollider = wallObj.GetComponentInChildren<Collider>();
            }
            if (groundCollider == null)
            {
                GameObject groundObj = GameObject.Find("Plane") ?? GameObject.Find("ground") ?? GameObject.Find("Ground");
                if (groundObj != null) groundCollider = groundObj.GetComponentInChildren<Collider>();
            }
        }

        private void Update()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            if (handleGizmo == null) handleGizmo = FindFirstObjectByType<WireHandleGizmoController>();
            if (wireInteraction == null) wireInteraction = FindFirstObjectByType<WireInteractionController>();
            if (wireNetworkManager == null) wireNetworkManager = FindFirstObjectByType<WireNetworkManager>();

            if ((handleGizmo != null && handleGizmo.IsDraggingHandle) ||
                (wireInteraction != null && wireInteraction.IsCreatingWire))
            {
                CancelDrag();
                return;
            }

            HandlePointerDrag();
        }

        private void HandlePointerDrag()
        {
            bool pressed = false;
            bool held = false;
            bool released = false;
            Vector2 pointerPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                pointerPos = Mouse.current.position.ReadValue();
                pressed = Mouse.current.leftButton.wasPressedThisFrame;
                held = Mouse.current.leftButton.isPressed;
                released = Mouse.current.leftButton.wasReleasedThisFrame;
            }
            else if (Pointer.current != null)
            {
                pointerPos = Pointer.current.position.ReadValue();
                pressed = Pointer.current.press.wasPressedThisFrame;
                held = Pointer.current.press.isPressed;
                released = Pointer.current.press.wasReleasedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            pointerPos = Input.mousePosition;
            pressed = Input.GetMouseButtonDown(0);
            held = Input.GetMouseButton(0);
            released = Input.GetMouseButtonUp(0);
#endif

            if (pressed)
            {
                if (IsPointerOverAnyUI(pointerPos)) return;

                Ray ray = mainCamera.ScreenPointToRay(pointerPos);
                RaycastHit[] hits = Physics.RaycastAll(ray, raycastDistance, ~0, QueryTriggerInteraction.Ignore);
                if (hits.Length > 0)
                {
                    System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                    Collider first = hits[0].collider;

                    if (first.GetComponent<WireHandleNode>() != null || first.GetComponent<WireInstanceView>() != null)
                    {
                        return;
                    }

                    // Main Panel is fixed in place and must never be dragged
                    if (first.GetComponentInParent<Electrode.Breaker.MainPanelController>() != null)
                    {
                        return;
                    }

                    SurfaceMountConstraint mount = first.GetComponentInParent<SurfaceMountConstraint>();
                    if (mount != null && mount.SurfaceType != MountSurfaceType.Free)
                    {
                        candidateDevice = mount;
                        pointerDownPos = pointerPos;
                        pointerTracking = true;
                    }
                }
            }

            if (held && pointerTracking && candidateDevice != null)
            {
                if (activeDragDevice == null)
                {
                    if (Vector2.Distance(pointerDownPos, pointerPos) >= dragStartThresholdPx)
                    {
                        activeDragDevice = candidateDevice;
                    }
                }

                if (activeDragDevice != null)
                {
                    DragDeviceOnAllowedSurface(activeDragDevice, pointerPos);
                }
            }

            if (released)
            {
                if (activeDragDevice != null && wireNetworkManager != null)
                {
                    wireNetworkManager.RerouteAllAutoWires();
                }
                CancelDrag();
            }
        }

        private void DragDeviceOnAllowedSurface(SurfaceMountConstraint device, Vector2 pointerPos)
        {
            DiscoverSurfaces();

            Collider targetSurface = device.SurfaceType switch
            {
                MountSurfaceType.WallOnly => wallCollider,
                MountSurfaceType.GroundOnly => groundCollider,
                _ => null
            };

            if (targetSurface == null) return;

            Ray ray = mainCamera.ScreenPointToRay(pointerPos);
            Vector3 hitPoint;
            Vector3 hitNormal;

            if (targetSurface.Raycast(ray, out RaycastHit hit, raycastDistance))
            {
                hitPoint = hit.point;
                hitNormal = hit.normal;
            }
            else
            {
                // Fallback mathematical plane in case wall/Plane MeshCollider is single-sided or pointer is near edge
                Bounds sb = targetSurface.bounds;
                Vector3 planeNormal = device.SurfaceType == MountSurfaceType.GroundOnly
                    ? Vector3.up
                    : (sb.size.x < sb.size.z ? Vector3.right : Vector3.forward);

                if (Vector3.Dot(planeNormal, mainCamera.transform.position - sb.center) < 0f)
                {
                    planeNormal = -planeNormal;
                }

                Plane fallbackPlane = new Plane(planeNormal, sb.center);
                if (!fallbackPlane.Raycast(ray, out float enter) || enter <= 0.05f) return;

                hitPoint = ray.GetPoint(enter);
                hitNormal = planeNormal;
            }

            Bounds b = targetSurface.bounds;
            Vector3 clampedPoint = hitPoint;

            if (device.SurfaceType == MountSurfaceType.WallOnly)
            {
                clampedPoint.y = Mathf.Clamp(clampedPoint.y, b.min.y + 0.1f, b.max.y - 0.1f);
                clampedPoint.z = Mathf.Clamp(clampedPoint.z, b.min.z + 0.1f, b.max.z - 0.1f);
                clampedPoint.x = Mathf.Clamp(clampedPoint.x, b.min.x, b.max.x);
            }
            else if (device.SurfaceType == MountSurfaceType.GroundOnly)
            {
                clampedPoint.x = Mathf.Clamp(clampedPoint.x, b.min.x + 0.2f, b.max.x - 0.2f);
                clampedPoint.z = Mathf.Clamp(clampedPoint.z, b.min.z + 0.2f, b.max.z - 0.2f);
                clampedPoint.y = Mathf.Clamp(clampedPoint.y, b.min.y, b.max.y);
            }

            device.PlaceMountAt(clampedPoint, hitNormal);
        }

        private void CancelDrag()
        {
            pointerTracking = false;
            candidateDevice = null;
            activeDragDevice = null;
        }

        private static bool IsPointerOverAnyUI(Vector2 pointerPos)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return true;
            if (DeviceInspectorPanelUI.Instance != null && DeviceInspectorPanelUI.Instance.IsPointerOverPanel(pointerPos))
                return true;
            if (CircuitHUD.Instance != null && CircuitHUD.Instance.IsPointerOverHUD(pointerPos))
                return true;
            if (CircuitWarningBanner.Instance != null && CircuitWarningBanner.Instance.IsPointerOverBanner(pointerPos))
                return true;
            return false;
        }
    }
}
