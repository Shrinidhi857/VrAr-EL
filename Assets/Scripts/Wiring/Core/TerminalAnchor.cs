using System;
using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring.Core
{
    public enum ExitSpace
    {
        Local,
        World
    }

    public enum ExitAxisPreset
    {
        PositiveZ,
        NegativeZ,
        PositiveY,
        NegativeY,
        PositiveX,
        NegativeX,
        Custom
    }

    public enum TerminalExitAxis
    {
        Auto,
        Forward,
        Back,
        Up,
        Down,
        Left,
        Right
    }

    /// <summary>
    /// Anchor component placed on MCB, Contactor, and Main Panel terminals.
    /// Exposes world position, outward exit normal, pole index, validation rules,
    /// and a visual hover/snap highlight ring.
    /// </summary>
    [DisallowMultipleComponent]
    [SelectionBase]
    public class TerminalAnchor : MonoBehaviour
    {
        [Header("Anchor Identity")]
        [SerializeField] private string anchorId;
        [SerializeField] private string displayLabel = "Terminal";
        [SerializeField] private int poleIndex = 0;
        [SerializeField] private WirePhase phaseHint = WirePhase.L1;

        [Header("Exit Geometry")]
        [SerializeField] private ExitSpace exitSpace = ExitSpace.Local;
        [SerializeField] private ExitAxisPreset axisPreset = ExitAxisPreset.PositiveZ;
        [SerializeField] private Vector3 localExitDirection = Vector3.forward;
        [SerializeField] private Vector3 localAnchorOffset = Vector3.zero;
        [SerializeField] private float exitStubLength = 0.25f;
        [SerializeField] private float entryStubLength = 0.25f;
        [SerializeField] private float stubPreviewLength = 0.30f;
        [SerializeField] private float terminalKeepoutRadius = 0.12f;
        [SerializeField] private bool directionInitialized = false;

        [Header("Connection Rules")]
        [SerializeField] private int maxConnections = 4;
        [SerializeField] private bool preventSameDeviceLoop = false;
        [SerializeField] private Transform deviceRoot;

        [Header("Link to Legacy/Circuit TerminalPoint")]
        [SerializeField] private TerminalPoint linkedTerminalPoint;

        private readonly List<string> connectedWireIds = new List<string>(4);
        private GameObject hoverRing;
        private Material hoverRingMat;
        private bool isHighlighted;

        public string AnchorId => string.IsNullOrEmpty(anchorId) ? (anchorId = $"{gameObject.name}_{GetEntityId()}") : anchorId;
        public string DisplayLabel => displayLabel;
        public int PoleIndex => poleIndex;
        public WirePhase PhaseHint => phaseHint;
        public float ExitStubLength => exitStubLength;
        public float EntryStubLength => entryStubLength;
        public float TerminalKeepoutRadius => terminalKeepoutRadius;
        public int MaxConnections => maxConnections;
        public int ConnectionCount => connectedWireIds.Count;
        public bool IsFull => connectedWireIds.Count >= maxConnections;
        public TerminalPoint LinkedTerminalPoint => linkedTerminalPoint;
        public Transform DeviceRoot => deviceRoot != null ? deviceRoot : (transform.root != null ? transform.root : transform);

        public Vector3 WorldPosition => transform.TransformPoint(localAnchorOffset);

        /// <summary>
        /// World-space exit normal computed from exitSpace and localExitDirection (or preset).
        /// </summary>
        public Vector3 ExitNormal
        {
            get
            {
                Vector3 dir = GetPresetOrCustomDirection();
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
                return exitSpace == ExitSpace.World
                    ? dir.normalized
                    : transform.TransformDirection(dir).normalized;
            }
        }

        public Vector3 OutwardNormal => ExitNormal;

        private Vector3 GetPresetOrCustomDirection()
        {
            return axisPreset switch
            {
                ExitAxisPreset.PositiveZ => Vector3.forward,
                ExitAxisPreset.NegativeZ => Vector3.back,
                ExitAxisPreset.PositiveY => Vector3.up,
                ExitAxisPreset.NegativeY => Vector3.down,
                ExitAxisPreset.PositiveX => Vector3.right,
                ExitAxisPreset.NegativeX => Vector3.left,
                _ => localExitDirection
            };
        }

        private void OnValidate()
        {
            if (axisPreset != ExitAxisPreset.Custom)
            {
                localExitDirection = GetPresetOrCustomDirection();
            }
        }

        private void Awake()
        {
            SyncFromTerminalPoint();
            EnsureTriggerCollider();
            CreateHoverRing();
        }

        public void SyncFromTerminalPoint()
        {
            if (linkedTerminalPoint == null)
            {
                linkedTerminalPoint = GetComponent<TerminalPoint>();
            }

            if (linkedTerminalPoint != null)
            {
                displayLabel = linkedTerminalPoint.TerminalLabel;
                poleIndex = linkedTerminalPoint.PoleIndex;
                maxConnections = Mathf.Max(maxConnections, linkedTerminalPoint.MaxConnections);
                phaseHint = WireData.ParsePhase(linkedTerminalPoint.PhaseTag, poleIndex);

                if (linkedTerminalPoint.ParentDevice != null)
                {
                    deviceRoot = linkedTerminalPoint.ParentDevice.transform;
                }

                if (!directionInitialized)
                {
                    directionInitialized = true;
                    if (linkedTerminalPoint.DeviceType == TerminalDeviceType.MainPanel)
                    {
                        exitSpace = ExitSpace.World;
                        Vector3 autoWorld = ComputeAutoOutwardNormal();
                        axisPreset = Vector3ToPreset(autoWorld);
                        localExitDirection = autoWorld;
                    }
                    else if (linkedTerminalPoint.Type == TerminalType.Input)
                    {
                        exitSpace = ExitSpace.World;
                        axisPreset = ExitAxisPreset.PositiveY;
                        localExitDirection = Vector3.up;
                    }
                    else if (linkedTerminalPoint.Type == TerminalType.Output)
                    {
                        exitSpace = ExitSpace.World;
                        axisPreset = ExitAxisPreset.NegativeY;
                        localExitDirection = Vector3.down;
                    }
                }
            }

            if (deviceRoot == null && transform.root != null)
            {
                deviceRoot = transform.root;
            }
        }

        private static ExitAxisPreset Vector3ToPreset(Vector3 dir)
        {
            if (Vector3.Dot(dir, Vector3.forward) > 0.9f) return ExitAxisPreset.PositiveZ;
            if (Vector3.Dot(dir, Vector3.back) > 0.9f) return ExitAxisPreset.NegativeZ;
            if (Vector3.Dot(dir, Vector3.up) > 0.9f) return ExitAxisPreset.PositiveY;
            if (Vector3.Dot(dir, Vector3.down) > 0.9f) return ExitAxisPreset.NegativeY;
            if (Vector3.Dot(dir, Vector3.right) > 0.9f) return ExitAxisPreset.PositiveX;
            if (Vector3.Dot(dir, Vector3.left) > 0.9f) return ExitAxisPreset.NegativeX;
            return ExitAxisPreset.Custom;
        }

        public void Configure(string label, int pole, WirePhase phase, TerminalExitAxis axis, int maxConn, Transform root, float stubLen = 0.25f)
        {
            displayLabel = label;
            poleIndex = pole;
            phaseHint = phase;
            if (axis != TerminalExitAxis.Auto)
            {
                exitSpace = ExitSpace.Local;
                axisPreset = axis switch
                {
                    TerminalExitAxis.Forward => ExitAxisPreset.PositiveZ,
                    TerminalExitAxis.Back => ExitAxisPreset.NegativeZ,
                    TerminalExitAxis.Up => ExitAxisPreset.PositiveY,
                    TerminalExitAxis.Down => ExitAxisPreset.NegativeY,
                    TerminalExitAxis.Left => ExitAxisPreset.NegativeX,
                    TerminalExitAxis.Right => ExitAxisPreset.PositiveX,
                    _ => ExitAxisPreset.PositiveZ
                };
                localExitDirection = GetPresetOrCustomDirection();
                directionInitialized = true;
            }
            maxConnections = Mathf.Max(1, maxConn);
            deviceRoot = root;
            exitStubLength = Mathf.Max(0.05f, stubLen);
            entryStubLength = exitStubLength;
            EnsureTriggerCollider();
        }

        public void SetExitStubLength(float stubLen)
        {
            float clamped = Mathf.Max(0.05f, stubLen);
            exitStubLength = clamped;
            entryStubLength = clamped;
        }

        public void SetStubAndKeepout(float exitLen, float entryLen, float keepout)
        {
            exitStubLength = Mathf.Max(0.05f, exitLen);
            entryStubLength = Mathf.Max(0.05f, entryLen);
            terminalKeepoutRadius = Mathf.Max(0.02f, keepout);
        }

        private Vector3 ComputeAutoOutwardNormal()
        {
            if (linkedTerminalPoint != null)
            {
                if (linkedTerminalPoint.DeviceType == TerminalDeviceType.MainPanel)
                {
                    // Main panel terminals face out from the panel front into the room
                    Vector3 fromRoot = WorldPosition - DeviceRoot.position;
                    if (Mathf.Abs(fromRoot.x) >= Mathf.Abs(fromRoot.z) && Mathf.Abs(fromRoot.x) > 0.005f)
                        return fromRoot.x >= 0f ? Vector3.right : Vector3.left;
                    if (Mathf.Abs(fromRoot.z) > 0.005f)
                        return fromRoot.z >= 0f ? Vector3.forward : Vector3.back;

                    Camera cam = Camera.main;
                    if (cam != null)
                    {
                        Vector3 toCam = cam.transform.position - WorldPosition;
                        if (Mathf.Abs(toCam.x) >= Mathf.Abs(toCam.z))
                            return toCam.x >= 0f ? Vector3.right : Vector3.left;
                        return toCam.z >= 0f ? Vector3.forward : Vector3.back;
                    }
                    return Vector3.left;
                }

                // MCB & Contactor: input terminals exit UP (+Y), output terminals exit DOWN (-Y)
                if (linkedTerminalPoint.Type == TerminalType.Input)
                {
                    return Vector3.up;
                }
                if (linkedTerminalPoint.Type == TerminalType.Output)
                {
                    return Vector3.down;
                }
            }

            Vector3 diff = WorldPosition - DeviceRoot.position;
            if (diff.sqrMagnitude > 0.0001f)
            {
                if (Mathf.Abs(diff.y) >= Mathf.Abs(diff.x) && Mathf.Abs(diff.y) >= Mathf.Abs(diff.z))
                    return diff.y >= 0 ? Vector3.up : Vector3.down;
                if (Mathf.Abs(diff.z) >= Mathf.Abs(diff.x))
                    return diff.z >= 0 ? Vector3.forward : Vector3.back;
                return diff.x >= 0 ? Vector3.right : Vector3.left;
            }

            return Vector3.forward;
        }

        public bool CanConnectTo(TerminalAnchor other)
        {
            if (other == null || other == this) return false;
            if (IsFull || other.IsFull) return false;
            if (preventSameDeviceLoop && DeviceRoot == other.DeviceRoot) return false;
            return true;
        }

        public void RegisterWire(string wireId)
        {
            if (!string.IsNullOrEmpty(wireId) && !connectedWireIds.Contains(wireId))
            {
                connectedWireIds.Add(wireId);
            }
        }

        public void UnregisterWire(string wireId)
        {
            if (!string.IsNullOrEmpty(wireId))
            {
                connectedWireIds.Remove(wireId);
            }
        }

        public void ClearWires()
        {
            connectedWireIds.Clear();
        }

        public void SetHighlight(bool active, Color? color = null)
        {
            if (hoverRing == null) CreateHoverRing();
            isHighlighted = active;
            if (hoverRing != null)
            {
                hoverRing.SetActive(active && !IsFull);
                if (active && color.HasValue && hoverRingMat != null)
                {
                    hoverRingMat.color = color.Value;
                    if (hoverRingMat.HasProperty("_BaseColor"))
                        hoverRingMat.SetColor("_BaseColor", color.Value);
                }
            }
        }

        private void EnsureTriggerCollider()
        {
            Collider col = GetComponent<Collider>();
            if (col == null)
            {
                SphereCollider sc = gameObject.AddComponent<SphereCollider>();
                sc.isTrigger = true;
                Vector3 lossy = transform.lossyScale;
                float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z), 0.0001f);
                sc.radius = 0.06f / maxScale;
            }
        }

        private void CreateHoverRing()
        {
            if (hoverRing != null) return;

            hoverRing = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hoverRing.name = "TerminalAnchorHighlight";
            hoverRing.transform.SetParent(transform, false);
            hoverRing.transform.localPosition = localAnchorOffset;

            Vector3 lossy = transform.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z), 0.0001f);
            float localDia = 0.09f / maxScale;
            hoverRing.transform.localScale = Vector3.one * localDia;

            Collider c = hoverRing.GetComponent<Collider>();
            if (c != null) Destroy(c);

            MeshRenderer mr = hoverRing.GetComponent<MeshRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            hoverRingMat = new Material(shader);
            Color col = new Color(0.25f, 0.85f, 1.0f, 0.55f);
            hoverRingMat.color = col;
            if (hoverRingMat.HasProperty("_BaseColor")) hoverRingMat.SetColor("_BaseColor", col);
            mr.material = hoverRingMat;

            hoverRing.SetActive(false);
        }

        private void OnDrawGizmos()
        {
            DrawExitNormalGizmo(new Color(1f, 0.85f, 0.1f, 0.85f), Mathf.Max(0.12f, stubPreviewLength * 0.75f));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(WorldPosition, terminalKeepoutRadius);
            DrawExitNormalGizmo(new Color(0.2f, 1.0f, 0.35f, 1.0f), Mathf.Max(0.15f, stubPreviewLength));
        }

        private void DrawExitNormalGizmo(Color color, float len)
        {
            Vector3 p = transform.position;
            Vector3 n = ExitNormal;
            Vector3 tip = p + n * len;

            Gizmos.color = color;
            Gizmos.DrawLine(p, tip);

            Vector3 perp = Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 side = Vector3.Cross(n, perp).normalized;
            float head = len * 0.25f;
            Gizmos.DrawLine(tip, tip - n * head + side * head * 0.6f);
            Gizmos.DrawLine(tip, tip - n * head - side * head * 0.6f);
        }
    }
}
