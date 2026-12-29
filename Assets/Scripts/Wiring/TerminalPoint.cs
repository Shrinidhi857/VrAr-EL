using System;
using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring
{
    public enum TerminalType
    {
        Input,
        Output,
        Source
    }

    public enum TerminalDeviceType
    {
        Generic,
        MainPanel,
        MCB,
        Contactor
    }

    /// <summary>
    /// Attached to each electrical terminal (Main Panel p1..p3/n, MCB term_in/out_1..4, Contactor terminals).
    /// Provides magnetic snap targeting for wire ends, snap indicators,
    /// and acts as an electrical connection node in the circuit simulation.
    /// </summary>
    [SelectionBase]
    public class TerminalPoint : MonoBehaviour
    {
        [Header("Terminal Identity")]
        [SerializeField] private string terminalLabel = "IN 1";
        [SerializeField] private int poleIndex = 0;
        [SerializeField] private TerminalType terminalType = TerminalType.Input;
        [SerializeField] private TerminalDeviceType deviceType = TerminalDeviceType.Generic;
        [SerializeField] private MonoBehaviour parentDevice;

        [Header("Snap Configuration")]
        [Tooltip("Max world-space distance within which a wire end snaps to this terminal.")]
        [SerializeField] private float snapRadius = 0.05f;

        [Tooltip("Specific local offset for wire tip attachment if needed.")]
        [SerializeField] private Vector3 snapAnchorOffset = Vector3.zero;

        [Tooltip("Maximum number of wire ends that can connect to this terminal.")]
        [SerializeField] private int maxConnections = 2;

        [Tooltip("Optional explicit outward direction in local space (zero = auto-compute).")]
        [SerializeField] private Vector3 localOutwardHint = Vector3.zero;

        [Header("Electrical State")]
        [SerializeField] private bool isEnergized = false;
        [SerializeField] private float voltage = 0.0f;
        [SerializeField] private string phaseTag = "";

        [Header("Connected Wires")]
        [SerializeField] private List<WireConnectorEnd> connectedEnds = new List<WireConnectorEnd>();

        private GameObject snapHighlightObject;
        private bool isHighlighted = false;

        public string TerminalLabel => terminalLabel;
        public int PoleIndex => poleIndex;
        public TerminalType Type => terminalType;
        public TerminalDeviceType DeviceType => deviceType;
        public MonoBehaviour ParentDevice => parentDevice;
        public float SnapRadius => snapRadius;
        public int MaxConnections => maxConnections;
        public bool IsOccupied => connectedEnds.Count >= maxConnections;
        public bool HasAnyConnection => connectedEnds.Count > 0;
        public WireConnectorEnd ConnectedEnd => connectedEnds.Count > 0 ? connectedEnds[0] : null;
        public IReadOnlyList<WireConnectorEnd> ConnectedEnds => connectedEnds;
        public bool IsEnergized => isEnergized;
        public float Voltage => voltage;
        public string PhaseTag => phaseTag;

        public Vector3 SnapPosition => transform.TransformPoint(snapAnchorOffset);

        /// <summary>
        /// Outward pipeline exit direction pointing away from the device body for clean elbow routing.
        /// </summary>
        public Vector3 OutwardDirection
        {
            get
            {
                if (localOutwardHint.sqrMagnitude > 0.001f)
                {
                    return transform.TransformDirection(localOutwardHint).normalized;
                }

                if (parentDevice != null)
                {
                    Vector3 diff = SnapPosition - parentDevice.transform.position;
                    if (deviceType == TerminalDeviceType.MainPanel)
                    {
                        if (diff.sqrMagnitude > 0.0001f) return diff.normalized;
                        return transform.forward;
                    }

                    diff.z = 0f;
                    if (diff.sqrMagnitude > 0.0001f) return diff.normalized;
                }

                return terminalType == TerminalType.Input ? transform.up : -transform.up;
            }
        }

        public event Action<TerminalPoint, WireConnectorEnd> OnWireConnected;
        public event Action<TerminalPoint, WireConnectorEnd> OnWireDisconnected;
        public event Action<TerminalPoint> OnElectricalStateChanged;

        private void Awake()
        {
            if (parentDevice == null)
            {
                parentDevice = GetComponentInParent<MonoBehaviour>();
            }

            EnsureCollider();
            CreateSnapHighlight();
        }

        public void Initialize(
            MonoBehaviour device,
            TerminalDeviceType devType,
            int index,
            TerminalType type,
            string label,
            float worldSnapRadius = 0.05f,
            int maxConn = 2,
            Vector3? outwardLocalHint = null)
        {
            parentDevice = device;
            deviceType = devType;
            poleIndex = index;
            terminalType = type;
            terminalLabel = label;
            snapRadius = Mathf.Max(0.015f, worldSnapRadius);
            maxConnections = Mathf.Max(1, maxConn);
            if (outwardLocalHint.HasValue)
            {
                localOutwardHint = outwardLocalHint.Value;
            }

            EnsureCollider();
            UpdateHighlightScale();
        }

        private float GetCompensatedLocalRadius(float desiredWorldRadius)
        {
            Vector3 lossy = transform.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
            if (maxScale < 0.0001f) maxScale = 0.0001f;
            return desiredWorldRadius / maxScale;
        }

        private void EnsureCollider()
        {
            Collider existing = GetComponent<Collider>();
            if (existing == null)
            {
                SphereCollider sc = gameObject.AddComponent<SphereCollider>();
                sc.radius = GetCompensatedLocalRadius(Mathf.Max(snapRadius * 0.8f, 0.025f));
                sc.isTrigger = true;
            }
            else if (existing is SphereCollider sc)
            {
                sc.radius = GetCompensatedLocalRadius(Mathf.Max(snapRadius * 0.8f, 0.025f));
                sc.isTrigger = true;
            }
        }

        private void CreateSnapHighlight()
        {
            if (snapHighlightObject != null) return;

            snapHighlightObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            snapHighlightObject.name = "SnapHighlight";
            snapHighlightObject.transform.SetParent(transform, false);
            snapHighlightObject.transform.localPosition = snapAnchorOffset;
            UpdateHighlightScale();

            Collider col = snapHighlightObject.GetComponent<Collider>();
            if (col != null) Destroy(col);

            MeshRenderer mr = snapHighlightObject.GetComponent<MeshRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = new Material(shader);
            Color c = new Color(0.2f, 0.8f, 1.0f, 0.45f);
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            mr.material = mat;

            snapHighlightObject.SetActive(false);
        }

        private void UpdateHighlightScale()
        {
            if (snapHighlightObject == null) return;
            float localDia = GetCompensatedLocalRadius(Mathf.Max(snapRadius * 0.6f, 0.02f)) * 2f;
            snapHighlightObject.transform.localScale = Vector3.one * localDia;
        }

        /// <summary>
        /// Show or hide magnetic snap hint when user hovers a wire connector near this terminal.
        /// </summary>
        public void SetHighlight(bool active)
        {
            if (isHighlighted == active) return;
            isHighlighted = active;
            if (snapHighlightObject != null)
            {
                snapHighlightObject.SetActive(active && !IsOccupied);
            }
        }

        /// <summary>
        /// Connect a wire connector end to this terminal.
        /// </summary>
        public bool Connect(WireConnectorEnd wireEnd)
        {
            if (wireEnd == null) return false;
            if (connectedEnds.Contains(wireEnd)) return true;
            if (IsOccupied) return false;

            connectedEnds.Add(wireEnd);
            SetHighlight(false);
            OnWireConnected?.Invoke(this, wireEnd);
            return true;
        }

        /// <summary>
        /// Disconnect a specific wire connector end from this terminal.
        /// </summary>
        public void Disconnect(WireConnectorEnd wireEnd)
        {
            if (wireEnd != null && connectedEnds.Remove(wireEnd))
            {
                if (connectedEnds.Count == 0)
                {
                    SetElectricalState(false, 0f, "");
                }
                OnWireDisconnected?.Invoke(this, wireEnd);
            }
        }

        /// <summary>
        /// Disconnects all connected wire ends.
        /// </summary>
        public void DisconnectAll()
        {
            if (connectedEnds.Count == 0) return;
            var copy = new List<WireConnectorEnd>(connectedEnds);
            connectedEnds.Clear();
            SetElectricalState(false, 0f, "");
            foreach (var end in copy)
            {
                OnWireDisconnected?.Invoke(this, end);
            }
        }

        public void ResetConnection()
        {
            connectedEnds.Clear();
            SetElectricalState(false, 0f, "");
            SetHighlight(false);
        }

        /// <summary>
        /// Sets voltage and energization status from the circuit simulation.
        /// </summary>
        public void SetElectricalState(bool energized, float volt, string phase)
        {
            bool changed = (isEnergized != energized) || !Mathf.Approximately(voltage, volt) || (phaseTag != phase);
            isEnergized = energized;
            voltage = volt;
            phaseTag = phase ?? "";

            if (changed)
            {
                OnElectricalStateChanged?.Invoke(this);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = isEnergized ? Color.red : Color.cyan;
            Gizmos.DrawWireSphere(SnapPosition, snapRadius);
        }
    }
}
