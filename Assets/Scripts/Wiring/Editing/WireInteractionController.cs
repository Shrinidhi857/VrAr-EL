using UnityEngine;
using UnityEngine.EventSystems;
using Electrode.Breaker;
using Electrode.UI;
using Electrode.UI.DeviceInspector;
using Electrode.Wiring.Core;
using Electrode.Wiring.Integration;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.Wiring.Editing
{
    /// <summary>
    /// Handles all runtime 3D pointer/keyboard interactions for the modular wiring system:
    /// - Click-drag from any TerminalAnchor to another TerminalAnchor with live routed preview
    /// - Hovering & highlighting valid target TerminalAnchors
    /// - Selecting existing WireInstanceViews and dragging their elbow handles
    /// - Double-click or 'R' to reset a wire to auto-route; 'Delete'/'Backspace' to delete; 'L' to lock
    /// - Clicking mcb_pivot or contactor plunger without conflicting with camera movement
    /// </summary>
    public class WireInteractionController : MonoBehaviour
    {
        [SerializeField] private float raycastDistance = 120f;
        [SerializeField] private float screenSnapPixels = 36f;

        private Camera mainCamera;
        private WireNetworkManager networkManager;
        private WireHandleGizmoController handleGizmo;

        private TerminalAnchor dragStartAnchor;
        private TerminalAnchor hoveredTargetAnchor;
        private bool isCreatingWire = false;
        private WirePhase pendingPhase = WirePhase.L1;
        private float lastClickTime = -10f;
        private WireInstanceView lastClickedView;

        public bool IsCreatingWire => isCreatingWire;

        private void Awake()
        {
            mainCamera = Camera.main;
            networkManager = GetComponent<WireNetworkManager>() ?? FindFirstObjectByType<WireNetworkManager>();
            handleGizmo = GetComponent<WireHandleGizmoController>() ?? FindFirstObjectByType<WireHandleGizmoController>();
        }

        private void Update()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;
            if (networkManager == null) networkManager = FindFirstObjectByType<WireNetworkManager>();
            if (handleGizmo == null) handleGizmo = FindFirstObjectByType<WireHandleGizmoController>();

            HandlePointerInput();
            HandleKeyboardShortcuts();
        }

        private void HandlePointerInput()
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
                if (IsPointerOverUI(pointerPos)) return;
                OnPointerDown(pointerPos);
            }

            if (held)
            {
                if (handleGizmo != null && handleGizmo.IsDraggingHandle)
                {
                    handleGizmo.DragHandle(pointerPos);
                }
                else if (isCreatingWire && dragStartAnchor != null && networkManager != null)
                {
                    UpdateInteractiveWirePreview(pointerPos);
                }
            }

            if (released)
            {
                if (handleGizmo != null && handleGizmo.IsDraggingHandle)
                {
                    handleGizmo.EndDragHandle();
                }
                else if (isCreatingWire)
                {
                    CompleteInteractiveWire(pointerPos);
                }
            }
        }

        private void OnPointerDown(Vector2 pointerPos)
        {
            Ray ray = mainCamera.ScreenPointToRay(pointerPos);

            // 1. Check elbow/segment handle gizmos FIRST (WireHandles layer if defined, then sorted RaycastAll)
            int handleLayer = LayerMask.NameToLayer("WireHandles");
            if (handleLayer != -1)
            {
                int handleMask = 1 << handleLayer;
                if (Physics.Raycast(ray, out RaycastHit layerHit, raycastDistance, handleMask, QueryTriggerInteraction.Ignore))
                {
                    WireHandleNode node = layerHit.collider.GetComponent<WireHandleNode>();
                    if (node != null && handleGizmo != null)
                    {
                        handleGizmo.BeginDragHandle(node, pointerPos);
                        return;
                    }
                }
            }

            RaycastHit[] allHandleHits = Physics.RaycastAll(ray, raycastDistance, ~0, QueryTriggerInteraction.Ignore);
            if (allHandleHits.Length > 0)
            {
                System.Array.Sort(allHandleHits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < allHandleHits.Length; i++)
                {
                    WireHandleNode node = allHandleHits[i].collider.GetComponent<WireHandleNode>();
                    if (node != null && handleGizmo != null)
                    {
                        handleGizmo.BeginDragHandle(node, pointerPos);
                        return;
                    }
                }
            }

            // 2. Check TerminalAnchor (click-drag terminal-to-terminal wiring)
            TerminalAnchor clickedAnchor = FindTerminalNearPointer(ray, pointerPos, null);
            if (clickedAnchor != null && !clickedAnchor.IsFull && networkManager != null)
            {
                dragStartAnchor = clickedAnchor;
                pendingPhase = clickedAnchor.PhaseHint;
                isCreatingWire = true;
                networkManager.BeginPreviewWire(dragStartAnchor, pendingPhase);
                return;
            }

            // 3. Check existing WireInstanceView, MCB lever, or Contactor plunger (RaycastAll so root BoxCollider never blocks child lever/plunger)
            RaycastHit[] bodyHits = Physics.RaycastAll(ray, raycastDistance, ~0, QueryTriggerInteraction.Ignore);
            if (bodyHits.Length > 0)
            {
                System.Array.Sort(bodyHits, (a, b) => a.distance.CompareTo(b.distance));

                for (int i = 0; i < bodyHits.Length; i++)
                {
                    RaycastHit hit = bodyHits[i];

                    WireInstanceView wireView = hit.collider.GetComponent<WireInstanceView>();
                    if (wireView != null && networkManager != null)
                    {
                        float now = Time.unscaledTime;
                        bool isDoubleClick = (lastClickedView == wireView) && (now - lastClickTime < 0.32f);
                        lastClickTime = now;
                        lastClickedView = wireView;

                        networkManager.SelectWire(wireView);
                        if (isDoubleClick)
                        {
                            networkManager.ResetWireToAutoRoute(wireView);
                        }
                        return;
                    }

                    McbLeverController leverCtrl = hit.collider.GetComponentInParent<McbLeverController>();
                    if (leverCtrl != null && leverCtrl.PivotTransform != null &&
                        (hit.transform == leverCtrl.PivotTransform || hit.transform.IsChildOf(leverCtrl.PivotTransform)))
                    {
                        leverCtrl.Toggle();
                        networkManager?.SelectWire(null);
                        return;
                    }

                    MCBPivotLever lever = hit.collider.GetComponentInParent<MCBPivotLever>();
                    if (lever != null && (hit.transform == lever.PivotTransform || hit.transform.IsChildOf(lever.PivotTransform)))
                    {
                        lever.Toggle();
                        networkManager?.SelectWire(null);
                        return;
                    }

                    ContactorArmatureController armature = hit.collider.GetComponentInParent<ContactorArmatureController>();
                    if (armature != null && armature.ArmatureTransform != null &&
                        (hit.transform == armature.ArmatureTransform || hit.transform.IsChildOf(armature.ArmatureTransform)))
                    {
                        armature.ToggleManualOverride();
                        networkManager?.SelectWire(null);
                        return;
                    }
                }
            }

            networkManager?.SelectWire(null);
        }

        private void UpdateInteractiveWirePreview(Vector2 pointerPos)
        {
            Ray ray = mainCamera.ScreenPointToRay(pointerPos);
            TerminalAnchor target = FindTerminalNearPointer(ray, pointerPos, dragStartAnchor);

            if (hoveredTargetAnchor != target)
            {
                if (hoveredTargetAnchor != null) hoveredTargetAnchor.SetHighlight(false);
                hoveredTargetAnchor = target;
                if (hoveredTargetAnchor != null) hoveredTargetAnchor.SetHighlight(true, Color.cyan);
            }

            Vector3 previewEndPos;
            Vector3 previewEndNormal;

            if (hoveredTargetAnchor != null)
            {
                previewEndPos = hoveredTargetAnchor.WorldPosition;
                previewEndNormal = hoveredTargetAnchor.OutwardNormal;
            }
            else
            {
                Plane dragPlane = new Plane(-mainCamera.transform.forward, dragStartAnchor.WorldPosition);
                if (dragPlane.Raycast(ray, out float enter) && enter > 0.05f)
                {
                    previewEndPos = ray.GetPoint(enter);
                }
                else
                {
                    previewEndPos = ray.GetPoint(Vector3.Distance(mainCamera.transform.position, dragStartAnchor.WorldPosition));
                }
                previewEndNormal = (dragStartAnchor.WorldPosition - previewEndPos).normalized;
            }

            networkManager.UpdatePreviewWire(previewEndPos, previewEndNormal);
        }

        private void CompleteInteractiveWire(Vector2 pointerPos)
        {
            if (hoveredTargetAnchor != null)
            {
                hoveredTargetAnchor.SetHighlight(false);
            }

            Ray ray = mainCamera.ScreenPointToRay(pointerPos);
            TerminalAnchor target = hoveredTargetAnchor ?? FindTerminalNearPointer(ray, pointerPos, dragStartAnchor);

            networkManager?.EndPreviewWire();

            if (dragStartAnchor != null && target != null && dragStartAnchor.CanConnectTo(target) && networkManager != null)
            {
                WireInstanceView created = networkManager.CreateWire(dragStartAnchor, target, pendingPhase);
                if (created != null)
                {
                    networkManager.SelectWire(created);
                }
            }

            dragStartAnchor = null;
            hoveredTargetAnchor = null;
            isCreatingWire = false;
        }

        private TerminalAnchor FindTerminalNearPointer(Ray ray, Vector2 pointerPos, TerminalAnchor exclude)
        {
            RaycastHit[] hits = Physics.RaycastAll(ray, raycastDistance, ~0, QueryTriggerInteraction.Collide);
            float closestRayDist = float.MaxValue;
            TerminalAnchor rayAnchor = null;

            for (int i = 0; i < hits.Length; i++)
            {
                TerminalAnchor anchor = hits[i].collider.GetComponent<TerminalAnchor>()
                                     ?? hits[i].collider.GetComponentInParent<TerminalAnchor>();
                if (anchor == null || anchor == exclude) continue;
                if (exclude != null && !exclude.CanConnectTo(anchor)) continue;
                if (exclude == null && anchor.IsFull) continue;

                if (hits[i].distance < closestRayDist)
                {
                    closestRayDist = hits[i].distance;
                    rayAnchor = anchor;
                }
            }

            if (rayAnchor != null) return rayAnchor;

            TerminalAnchor[] all = FindObjectsByType<TerminalAnchor>(FindObjectsSortMode.None);
            float bestPx = screenSnapPixels;
            TerminalAnchor best = null;

            for (int i = 0; i < all.Length; i++)
            {
                TerminalAnchor anchor = all[i];
                if (anchor == exclude) continue;
                if (exclude != null && !exclude.CanConnectTo(anchor)) continue;
                if (exclude == null && anchor.IsFull) continue;

                Vector3 sp = mainCamera.WorldToScreenPoint(anchor.WorldPosition);
                if (sp.z <= 0.05f) continue;

                float px = Vector2.Distance(pointerPos, new Vector2(sp.x, sp.y));
                if (px < bestPx)
                {
                    bestPx = px;
                    best = anchor;
                }
            }

            return best;
        }

        private void HandleKeyboardShortcuts()
        {
            if (networkManager == null || networkManager.SelectedWire == null) return;

            bool deletePressed = false;
            bool resetPressed = false;
            bool lockPressed = false;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                deletePressed = Keyboard.current.deleteKey.wasPressedThisFrame || Keyboard.current.backspaceKey.wasPressedThisFrame;
                resetPressed = Keyboard.current.rKey.wasPressedThisFrame;
                lockPressed = Keyboard.current.lKey.wasPressedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            deletePressed = Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace);
            resetPressed = Input.GetKeyDown(KeyCode.R);
            lockPressed = Input.GetKeyDown(KeyCode.L);
#endif

            if (deletePressed)
            {
                networkManager.DeleteWire(networkManager.SelectedWire);
            }
            else if (resetPressed)
            {
                networkManager.ResetWireToAutoRoute(networkManager.SelectedWire);
            }
            else if (lockPressed && networkManager.SelectedWire.Data != null)
            {
                networkManager.SelectedWire.Data.isLocked = !networkManager.SelectedWire.Data.isLocked;
            }
        }

        private static bool IsPointerOverUI(Vector2 pointerPos)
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
