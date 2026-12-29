using UnityEngine;
using UnityEngine.EventSystems;
using Electrode.Breaker;
using Electrode.UI;
using Electrode.Wiring;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.Interaction
{
    /// <summary>
    /// Handles mouse/touch interaction in the Universal 3D scene:
    /// - Dragging WireConnectorEnd spheres to connect/disconnect terminals
    /// - Clicking mcb_pivot to toggle the MCB ON/OFF
    /// - Clicking CJX2S-090018 plunger to manually test-press the Contactor
    /// - Selecting & deleting wires
    /// </summary>
    public class SceneInteractionController : MonoBehaviour
    {
        [SerializeField] private float raycastDistance = 50f;

        private Camera mainCamera;
        private WireConnectorEnd activeDragEnd;
        private CylindricalWire selectedWire;
        private WireSpawner wireSpawner;

        public CylindricalWire SelectedWire => selectedWire;

        private void Awake()
        {
            mainCamera = Camera.main;
            wireSpawner = GetComponent<WireSpawner>() ?? FindFirstObjectByType<WireSpawner>();
        }

        private void Update()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            HandlePointerInput();
            HandleKeyboardShortcuts();
        }

        private void HandlePointerInput()
        {
            bool pressedThisFrame = false;
            bool releasedThisFrame = false;
            Vector2 pointerPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
            if (Pointer.current != null)
            {
                pointerPos = Pointer.current.position.ReadValue();
                pressedThisFrame = Pointer.current.press.wasPressedThisFrame;
                releasedThisFrame = Pointer.current.press.wasReleasedThisFrame;
            }
            else if (Mouse.current != null)
            {
                pointerPos = Mouse.current.position.ReadValue();
                pressedThisFrame = Mouse.current.leftButton.wasPressedThisFrame;
                releasedThisFrame = Mouse.current.leftButton.wasReleasedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            pointerPos = Input.mousePosition;
            pressedThisFrame = Input.GetMouseButtonDown(0);
            releasedThisFrame = Input.GetMouseButtonUp(0);
#endif

            if (pressedThisFrame)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                {
                    return;
                }

                if (CircuitHUD.Instance != null && CircuitHUD.Instance.IsPointerOverHUD(pointerPos))
                {
                    return;
                }

                Ray ray = mainCamera.ScreenPointToRay(pointerPos);

                // 1. Existing wire connector sphere (non-trigger)
                if (Physics.Raycast(ray, out RaycastHit hit, raycastDistance, ~0, QueryTriggerInteraction.Ignore))
                {
                    WireConnectorEnd wireEnd = hit.collider.GetComponent<WireConnectorEnd>();
                    if (wireEnd != null)
                    {
                        activeDragEnd = wireEnd;
                        activeDragEnd.StartDragging(pointerPos);
                        SelectWire(wireEnd.ParentWire);
                        return;
                    }
                }

                // 2. Direct terminal click/drag to start a new wire from a TerminalPoint
                TerminalPoint clickedTerminal = FindClickedTerminal(ray, pointerPos);
                if (clickedTerminal != null && !clickedTerminal.IsOccupied)
                {
                    if (wireSpawner == null) wireSpawner = GetComponent<WireSpawner>() ?? FindFirstObjectByType<WireSpawner>();
                    if (wireSpawner != null)
                    {
                        CylindricalWire newWire = wireSpawner.SpawnWireForTerminal(clickedTerminal);
                        if (newWire != null && newWire.EndB != null)
                        {
                            activeDragEnd = newWire.EndB;
                            activeDragEnd.StartDragging(pointerPos);
                            SelectWire(newWire);
                            return;
                        }
                    }
                }

                if (Physics.Raycast(ray, out RaycastHit bodyHit, raycastDistance, ~0, QueryTriggerInteraction.Ignore))
                {
                    // 3. MCB Pivot Lever
                    MCBPivotLever lever = bodyHit.collider.GetComponentInParent<MCBPivotLever>();
                    if (lever != null && (bodyHit.transform == lever.PivotTransform || bodyHit.transform.IsChildOf(lever.PivotTransform)))
                    {
                        lever.Toggle();
                        SelectWire(null);
                        return;
                    }

                    // 4. Contactor Armature Plunger
                    ContactorArmatureController armature = bodyHit.collider.GetComponentInParent<ContactorArmatureController>();
                    if (armature != null && armature.ArmatureTransform != null &&
                        (bodyHit.transform == armature.ArmatureTransform || bodyHit.transform.IsChildOf(armature.ArmatureTransform)))
                    {
                        armature.ToggleManualOverride();
                        SelectWire(null);
                        return;
                    }

                    // 5. Wire body selection
                    CylindricalWire wire = bodyHit.collider.GetComponent<CylindricalWire>();
                    if (wire != null)
                    {
                        SelectWire(wire);
                        return;
                    }
                }

                SelectWire(null);
            }

            if (releasedThisFrame && activeDragEnd != null)
            {
                activeDragEnd.EndDragging();
                activeDragEnd = null;
            }
        }

        private void HandleKeyboardShortcuts()
        {
            if (selectedWire == null) return;

            bool deletePressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                deletePressed = Keyboard.current.deleteKey.wasPressedThisFrame ||
                                Keyboard.current.backspaceKey.wasPressedThisFrame;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            deletePressed = Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace);
#endif
            if (deletePressed)
            {
                selectedWire.DeleteWire();
                selectedWire = null;
            }
        }

        private TerminalPoint FindClickedTerminal(Ray ray, Vector2 pointerPos)
        {
            // Check trigger colliders along the ray first
            RaycastHit[] triggerHits = Physics.RaycastAll(ray, raycastDistance, ~0, QueryTriggerInteraction.Collide);
            float closestDist = float.MaxValue;
            TerminalPoint hitTerm = null;

            for (int i = 0; i < triggerHits.Length; i++)
            {
                TerminalPoint tp = triggerHits[i].collider.GetComponent<TerminalPoint>()
                                ?? triggerHits[i].collider.GetComponentInParent<TerminalPoint>();
                if (tp != null && !tp.IsOccupied && triggerHits[i].distance < closestDist)
                {
                    closestDist = triggerHits[i].distance;
                    hitTerm = tp;
                }
            }

            if (hitTerm != null) return hitTerm;

            // Fallback: screen-space proximity check so small terminals are easy to grab
            TerminalPoint[] allTerminals = FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
            float bestScreenDist = 28f;
            TerminalPoint bestTerm = null;

            for (int i = 0; i < allTerminals.Length; i++)
            {
                TerminalPoint tp = allTerminals[i];
                if (tp.IsOccupied) continue;

                Vector3 sp = mainCamera.WorldToScreenPoint(tp.SnapPosition);
                if (sp.z <= 0.05f) continue;

                float d = Vector2.Distance(pointerPos, new Vector2(sp.x, sp.y));
                if (d < bestScreenDist)
                {
                    bestScreenDist = d;
                    bestTerm = tp;
                }
            }

            return bestTerm;
        }

        public void SelectWire(CylindricalWire wire)
        {
            if (selectedWire == wire) return;
            if (selectedWire != null) selectedWire.SetSelected(false);
            selectedWire = wire;
            if (selectedWire != null) selectedWire.SetSelected(true);
        }

        public void DeleteSelectedWire()
        {
            if (selectedWire != null)
            {
                selectedWire.DeleteWire();
                selectedWire = null;
            }
        }
    }
}
