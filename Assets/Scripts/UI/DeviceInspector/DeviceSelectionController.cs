using System;
using UnityEngine;
using UnityEngine.EventSystems;
using Electrode.Mounting;
using Electrode.Wiring.Editing;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.UI.DeviceInspector
{
    /// <summary>
    /// Raycasts 3D circuit devices on quick left-clicks (MouseDown->MouseUp &lt; 6px).
    /// Ignores clicks over UI/HUD panels, ignores active wire/handle drags,
    /// and deselects on empty space / Plane / wall / sky or Esc key.
    /// </summary>
    public class DeviceSelectionController : MonoBehaviour
    {
        [Header("Raycast Settings")]
        [SerializeField] private float raycastDistance = 150f;
        [SerializeField] private float maxClickDragPixels = 6f;

        private Camera mainCamera;
        private DeviceControlBehaviour selectedDevice;
        private WireHandleGizmoController handleGizmo;
        private WallDragController wallDragController;

        private bool pointerDownValid = false;
        private Vector2 pointerDownPos;

        public DeviceControlBehaviour SelectedDevice => selectedDevice;
        public event Action<DeviceControlBehaviour> OnSelectedDeviceChanged;

        private void Awake()
        {
            mainCamera = Camera.main;
            handleGizmo = FindFirstObjectByType<WireHandleGizmoController>();
            wallDragController = FindFirstObjectByType<WallDragController>();
        }

        private void Update()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;
            if (handleGizmo == null) handleGizmo = FindFirstObjectByType<WireHandleGizmoController>();
            if (wallDragController == null) wallDragController = FindFirstObjectByType<WallDragController>();

            HandleEscapeKey();
            HandlePointerSelection();
        }

        private void HandleEscapeKey()
        {
            bool escPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) escPressed = Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            escPressed = Input.GetKeyDown(KeyCode.Escape);
#endif
            if (escPressed && selectedDevice != null)
            {
                SelectDevice(null);
            }
        }

        private void HandlePointerSelection()
        {
            bool pressed = false;
            bool released = false;
            Vector2 pointerPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                pointerPos = Mouse.current.position.ReadValue();
                pressed = Mouse.current.leftButton.wasPressedThisFrame;
                released = Mouse.current.leftButton.wasReleasedThisFrame;
            }
            else if (Pointer.current != null)
            {
                pointerPos = Pointer.current.position.ReadValue();
                pressed = Pointer.current.press.wasPressedThisFrame;
                released = Pointer.current.press.wasReleasedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            pointerPos = Input.mousePosition;
            pressed = Input.GetMouseButtonDown(0);
            released = Input.GetMouseButtonUp(0);
#endif

            if (pressed)
            {
                if (IsPointerOverAnyUI(pointerPos))
                {
                    pointerDownValid = false;
                    return;
                }

                pointerDownValid = true;
                pointerDownPos = pointerPos;
            }

            if (released && pointerDownValid)
            {
                pointerDownValid = false;

                if (handleGizmo != null && handleGizmo.IsDraggingHandle) return;
                if (wallDragController != null && wallDragController.IsDraggingDevice) return;
                if (IsPointerOverAnyUI(pointerPos)) return;

                // Only trigger selection on a quick click (< 6px drag)
                if (Vector2.Distance(pointerDownPos, pointerPos) >= maxClickDragPixels)
                {
                    return;
                }

                TrySelectAtScreenPoint(pointerPos);
            }
        }

        private void TrySelectAtScreenPoint(Vector2 screenPos)
        {
            Ray ray = mainCamera.ScreenPointToRay(screenPos);
            RaycastHit[] hits = Physics.RaycastAll(ray, raycastDistance, ~0, QueryTriggerInteraction.Ignore);

            if (hits.Length > 0)
            {
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;

                    // If closest hit is a wire or handle, keep current device selection
                    if (i == 0 && (col.GetComponent<WireInstanceView>() != null || col.GetComponent<WireHandleNode>() != null))
                    {
                        return;
                    }

                    DeviceControlBehaviour device = col.GetComponentInParent<DeviceControlBehaviour>();
                    if (device != null)
                    {
                        SelectDevice(device);
                        return;
                    }
                }
            }

            // Clicked empty space, Plane, ground, wall, or sky -> Deselect & hide panel
            SelectDevice(null);
        }

        public void SelectDevice(DeviceControlBehaviour device)
        {
            if (selectedDevice == device) return;

            if (selectedDevice != null)
            {
                selectedDevice.SetSelectionHighlight(false);
            }

            selectedDevice = device;

            if (selectedDevice != null)
            {
                selectedDevice.SetSelectionHighlight(true);
            }

            OnSelectedDeviceChanged?.Invoke(selectedDevice);
        }

        public void ClearSelection()
        {
            SelectDevice(null);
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
