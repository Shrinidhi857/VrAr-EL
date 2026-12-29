using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.Wiring
{
    /// <summary>
    /// Represents the spherical connector terminal at each end of the cylindrical wire.
    /// Supports mouse/touch drag manipulation, terminal magnetic snapping, and electrical link.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    [SelectionBase]
    public class WireConnectorEnd : MonoBehaviour
    {
        [Header("Parent Wire")]
        [SerializeField] private CylindricalWire parentWire;

        [Header("Snapping")]
        [Tooltip("Currently snapped terminal point, if connected.")]
        [SerializeField] private TerminalPoint snappedTerminal;

        [Tooltip("World-space snap distance threshold.")]
        [SerializeField] private float snapThreshold = 0.05f;

        [Tooltip("Minimum screen drag distance in pixels before an attached wire detaches.")]
        [SerializeField] private float detachScreenThresholdPx = 22.0f;

        [Header("Visual")]
        [SerializeField] private MeshRenderer sphereRenderer;
        [SerializeField] private Color defaultColor = new Color(0.75f, 0.75f, 0.8f);
        [SerializeField] private Color snappedColor = new Color(0.2f, 0.85f, 0.4f);
        [SerializeField] private Color energizedColor = new Color(1.0f, 0.85f, 0.1f);

        [Header("Interaction State")]
        [SerializeField] private bool isDragging = false;

        private Camera mainCamera;
        private float dragDistance;
        private TerminalPoint closestCandidate;
        private Material sphereMatInstance;
        private Vector3 currentDragScreenPos;
        private Vector3 dragStartScreenPos;
        private bool isDetachedFromTerminal = false;

        public CylindricalWire ParentWire => parentWire;
        public TerminalPoint SnappedTerminal => snappedTerminal;
        public bool IsConnected => snappedTerminal != null;
        public bool IsDragging => isDragging;

        public event Action<WireConnectorEnd, TerminalPoint> OnSnapped;
        public event Action<WireConnectorEnd> OnUnsnapped;

        private void Awake()
        {
            mainCamera = Camera.main;

            if (parentWire == null)
            {
                parentWire = GetComponentInParent<CylindricalWire>();
            }

            if (sphereRenderer == null)
            {
                sphereRenderer = GetComponent<MeshRenderer>();
            }

            if (sphereRenderer != null)
            {
                sphereMatInstance = sphereRenderer.material;
            }

            SphereCollider sc = GetComponent<SphereCollider>();
            if (sc != null)
            {
                sc.isTrigger = false;
            }
        }

        public void SetParentWire(CylindricalWire wire)
        {
            parentWire = wire;
        }

        public void SetSnapThreshold(float threshold)
        {
            snapThreshold = Mathf.Max(0.015f, threshold);
        }

        private void Update()
        {
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (isDragging)
            {
                PollCurrentInputPosition();
                ScanForNearbyTerminals();
                DragToScreenPosition(currentDragScreenPos);
            }
            else if (snappedTerminal != null)
            {
                transform.position = snappedTerminal.SnapPosition;
                transform.rotation = snappedTerminal.transform.rotation;
            }

            UpdateVisualColor();
        }

        private void PollCurrentInputPosition()
        {
#if ENABLE_INPUT_SYSTEM
            if (Pointer.current != null)
            {
                currentDragScreenPos = Pointer.current.position.ReadValue();
                return;
            }
            if (Mouse.current != null)
            {
                currentDragScreenPos = Mouse.current.position.ReadValue();
                return;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 0)
            {
                currentDragScreenPos = Input.GetTouch(0).position;
            }
            else
            {
                currentDragScreenPos = Input.mousePosition;
            }
#endif
        }

        #region Dragging & Manipulation
        public void StartDragging(Vector3 screenPosition)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return;

            isDragging = true;
            dragStartScreenPos = screenPosition;
            currentDragScreenPos = screenPosition;
            isDetachedFromTerminal = (snappedTerminal == null);
            dragDistance = Mathf.Clamp(Vector3.Distance(mainCamera.transform.position, transform.position), 0.25f, 15.0f);
        }

        public void DragToScreenPosition(Vector3 screenPosition, float depthDelta = 0f)
        {
            if (!isDragging || mainCamera == null) return;

            if (!isDetachedFromTerminal && snappedTerminal != null)
            {
                float screenMoved = Vector2.Distance(
                    new Vector2(screenPosition.x, screenPosition.y),
                    new Vector2(dragStartScreenPos.x, dragStartScreenPos.y));

                if (screenMoved >= detachScreenThresholdPx)
                {
                    Unsnap();
                    isDetachedFromTerminal = true;
                    dragDistance = Mathf.Clamp(Vector3.Distance(mainCamera.transform.position, transform.position), 0.25f, 15.0f);
                }
                else
                {
                    transform.position = snappedTerminal.SnapPosition;
                    transform.rotation = snappedTerminal.transform.rotation;
                    return;
                }
            }

            if (Mathf.Abs(depthDelta) > 0.001f)
            {
                dragDistance = Mathf.Clamp(dragDistance + depthDelta * 0.05f, 0.25f, 15.0f);
            }

            if (closestCandidate != null && !closestCandidate.IsOccupied)
            {
                transform.position = closestCandidate.SnapPosition;
                transform.rotation = closestCandidate.transform.rotation;
                return;
            }

            Ray ray = mainCamera.ScreenPointToRay(screenPosition);
            Plane currentPlane = new Plane(
                -mainCamera.transform.forward,
                mainCamera.transform.position + mainCamera.transform.forward * dragDistance);

            if (currentPlane.Raycast(ray, out float enter) && enter > 0.05f)
            {
                transform.position = ray.GetPoint(enter);
            }
            else
            {
                transform.position = ray.GetPoint(dragDistance);
            }
        }

        public void EndDragging()
        {
            if (!isDragging) return;
            isDragging = false;

            if (!isDetachedFromTerminal && snappedTerminal != null)
            {
                transform.position = snappedTerminal.SnapPosition;
                transform.rotation = snappedTerminal.transform.rotation;
                return;
            }

            if (closestCandidate != null && !closestCandidate.IsOccupied)
            {
                SnapToTerminal(closestCandidate);
            }

            if (closestCandidate != null)
            {
                closestCandidate.SetHighlight(false);
                closestCandidate = null;
            }

            if (parentWire != null)
            {
                parentWire.ValidateConnectionState();
            }
        }
        #endregion

        #region Terminal Snapping
        private void ScanForNearbyTerminals()
        {
            if (snappedTerminal != null && !isDetachedFromTerminal)
            {
                if (closestCandidate != null)
                {
                    closestCandidate.SetHighlight(false);
                    closestCandidate = null;
                }
                return;
            }

            TerminalPoint[] terminals = FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
            TerminalPoint best = null;
            float bestScore = float.MaxValue;
            const float maxScreenSnapPx = 38f;

            TerminalPoint otherEndTerm = null;
            if (parentWire != null)
            {
                WireConnectorEnd other = parentWire.EndA == this ? parentWire.EndB : parentWire.EndA;
                if (other != null) otherEndTerm = other.SnappedTerminal;
            }

            for (int i = 0; i < terminals.Length; i++)
            {
                TerminalPoint term = terminals[i];
                if (term == otherEndTerm) continue;
                if (term.IsOccupied && term != snappedTerminal) continue;

                float maxSnap = Mathf.Max(snapThreshold, term.SnapRadius);
                float worldDist = Vector3.Distance(transform.position, term.SnapPosition);

                float screenDist = float.MaxValue;
                if (mainCamera != null)
                {
                    Vector3 sp = mainCamera.WorldToScreenPoint(term.SnapPosition);
                    if (sp.z > 0.05f)
                    {
                        screenDist = Vector2.Distance(
                            new Vector2(currentDragScreenPos.x, currentDragScreenPos.y),
                            new Vector2(sp.x, sp.y));
                    }
                }

                if (worldDist <= maxSnap || screenDist <= maxScreenSnapPx)
                {
                    float score = screenDist <= maxScreenSnapPx ? screenDist : (maxScreenSnapPx + worldDist * 100f);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = term;
                    }
                }
            }

            if (closestCandidate != best)
            {
                if (closestCandidate != null) closestCandidate.SetHighlight(false);
                closestCandidate = best;
                if (closestCandidate != null) closestCandidate.SetHighlight(true);
            }
        }

        public void SnapToTerminal(TerminalPoint terminal)
        {
            if (terminal == null) return;

            if (snappedTerminal != null && snappedTerminal != terminal)
            {
                snappedTerminal.Disconnect(this);
            }

            if (terminal.Connect(this))
            {
                snappedTerminal = terminal;
                transform.position = terminal.SnapPosition;
                transform.rotation = terminal.transform.rotation;

                if (parentWire != null)
                {
                    transform.SetParent(parentWire.transform, true);
                    float sphereRadius = parentWire.WireRadius * 1.5f;
                    transform.localScale = Vector3.one * (sphereRadius * 2.0f);
                }

                OnSnapped?.Invoke(this, terminal);

                if (parentWire != null)
                {
                    parentWire.NotifyConnectionChanged();
                }
            }
        }

        public void Unsnap()
        {
            if (snappedTerminal != null)
            {
                TerminalPoint prev = snappedTerminal;
                snappedTerminal = null;

                if (parentWire != null)
                {
                    transform.SetParent(parentWire.transform, true);
                    float sphereRadius = parentWire.WireRadius * 1.5f;
                    transform.localScale = Vector3.one * (sphereRadius * 2.0f);
                }

                prev.Disconnect(this);
                OnUnsnapped?.Invoke(this);

                if (parentWire != null)
                {
                    parentWire.NotifyConnectionChanged();
                }
            }
        }
        #endregion

        private void UpdateVisualColor()
        {
            if (sphereMatInstance == null) return;

            Color target = defaultColor;
            if (parentWire != null && parentWire.IsEnergized)
            {
                target = energizedColor;
            }
            else if (IsConnected)
            {
                target = snappedColor;
            }
            else if (isDragging)
            {
                target = Color.white;
            }

            sphereMatInstance.color = target;
            if (sphereMatInstance.HasProperty("_BaseColor"))
            {
                sphereMatInstance.SetColor("_BaseColor", target);
            }

            if (parentWire != null && parentWire.IsEnergized)
            {
                sphereMatInstance.EnableKeyword("_EMISSION");
                if (sphereMatInstance.HasProperty("_EmissionColor"))
                {
                    sphereMatInstance.SetColor("_EmissionColor", target * 1.5f);
                }
            }
            else
            {
                sphereMatInstance.DisableKeyword("_EMISSION");
            }
        }

        private void OnDestroy()
        {
            if (closestCandidate != null)
            {
                closestCandidate.SetHighlight(false);
            }
            if (snappedTerminal != null)
            {
                snappedTerminal.Disconnect(this);
                snappedTerminal = null;
            }
        }
    }
}
