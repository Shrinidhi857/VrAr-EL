using System;
using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring;

namespace Electrode.Breaker
{
    [System.Serializable]
    public class BreakerPole
    {
        public string poleName = "Pole 1";
        public TerminalPoint inputTerminal;
        public TerminalPoint outputTerminal;
        [HideInInspector] public bool isClosed;
    }

    /// <summary>
    /// Controller for the 4-Pole MCB (3_pole_mcb_final).
    /// Manages the 4 internal electrical poles (term_in_1..4 <-> term_out_1..4),
    /// synchronizes with MCBPivotLever (mcb_pivot), and handles overload/short-circuit tripping.
    /// </summary>
    [SelectionBase]
    public class MCBController : MonoBehaviour
    {
        [Header("Components")]
        [SerializeField] private McbLeverController leverController;
        [SerializeField] private MCBPivotLever lever;

        [Header("4-Pole Terminal Configuration")]
        [SerializeField] private List<BreakerPole> poles = new List<BreakerPole>();

        [Header("Electrical Specs")]
        [SerializeField] private float ratedCurrentAmps = 63f;
        [SerializeField] private float ratedVoltage = 400f;

        public McbLeverController LeverController => leverController;
        public MCBPivotLever Lever => lever;
        public IReadOnlyList<BreakerPole> Poles => poles;
        public BreakerState State
        {
            get
            {
                if (leverController != null)
                {
                    if (leverController.IsTripped) return BreakerState.Tripped;
                    return leverController.IsOn ? BreakerState.On : BreakerState.Off;
                }
                return lever != null ? lever.CurrentState : BreakerState.Off;
            }
        }
        public bool IsClosed => leverController != null
            ? (leverController.IsOn && !leverController.IsTripped)
            : (lever != null && lever.IsOn);
        public float RatedCurrent => ratedCurrentAmps;
        public float RatedVoltage => ratedVoltage;

        private void Awake()
        {
            if (leverController == null)
            {
                leverController = GetComponent<McbLeverController>() ?? GetComponentInChildren<McbLeverController>();
                if (leverController == null)
                {
                    leverController = gameObject.AddComponent<McbLeverController>();
                }
            }
        }

        private void OnEnable()
        {
            if (leverController != null)
            {
                leverController.OnStateChanged += HandleLeverControllerChanged;
            }
            if (lever != null)
            {
                lever.OnStateChanged.AddListener(HandleStateChanged);
            }
        }

        private void OnDisable()
        {
            if (leverController != null)
            {
                leverController.OnStateChanged -= HandleLeverControllerChanged;
            }
            if (lever != null)
            {
                lever.OnStateChanged.RemoveListener(HandleStateChanged);
            }
        }

        private void Start()
        {
            AutoDiscoverTerminalsIfEmpty();
            UpdatePolesConductivity(IsClosed);
        }

        public void AutoDiscoverTerminalsIfEmpty()
        {
            if (poles == null) poles = new List<BreakerPole>();
            if (poles.Count > 0 && poles[0].inputTerminal != null) return;

            poles.Clear();
            string[] phaseNames = { "Pole 1 (L1)", "Pole 2 (L2)", "Pole 3 (L3)", "Pole 4 (N)" };
            string[] labels = { "L1", "L2", "L3", "N" };

            float worldSnapRadius = 0.05f;
            Transform t1 = FindDeepChild(transform, "term_in_1");
            Transform t2 = FindDeepChild(transform, "term_in_2");
            if (t1 != null && t2 != null)
            {
                float spacing = Vector3.Distance(t1.position, t2.position);
                if (spacing > 0.005f)
                {
                    worldSnapRadius = Mathf.Clamp(spacing * 0.42f, 0.015f, 0.25f);
                }
            }

            for (int i = 1; i <= 4; i++)
            {
                Transform inTransform = FindDeepChild(transform, $"term_in_{i}");
                Transform outTransform = FindDeepChild(transform, $"term_out_{i}");

                TerminalPoint inPoint = null;
                TerminalPoint outPoint = null;

                if (inTransform != null)
                {
                    inPoint = inTransform.GetComponent<TerminalPoint>();
                    if (inPoint == null) inPoint = inTransform.gameObject.AddComponent<TerminalPoint>();
                    inPoint.Initialize(this, TerminalDeviceType.MCB, i - 1, TerminalType.Input, $"MCB IN {i} ({labels[i - 1]})", worldSnapRadius, 2);
                }

                if (outTransform != null)
                {
                    outPoint = outTransform.GetComponent<TerminalPoint>();
                    if (outPoint == null) outPoint = outTransform.gameObject.AddComponent<TerminalPoint>();
                    outPoint.Initialize(this, TerminalDeviceType.MCB, i - 1, TerminalType.Output, $"MCB OUT {i} ({labels[i - 1]})", worldSnapRadius, 2);
                }

                poles.Add(new BreakerPole
                {
                    poleName = phaseNames[i - 1],
                    inputTerminal = inPoint,
                    outputTerminal = outPoint,
                    isClosed = false
                });
            }
        }

        private static Transform FindDeepChild(Transform parent, string childName)
        {
            if (parent == null || string.IsNullOrEmpty(childName)) return null;
            foreach (Transform child in parent)
            {
                if (child.name.Equals(childName, StringComparison.OrdinalIgnoreCase))
                    return child;
                Transform found = FindDeepChild(child, childName);
                if (found != null) return found;
            }
            return null;
        }

        private void HandleLeverControllerChanged(bool isOn, bool isTripped)
        {
            UpdatePolesConductivity(isOn && !isTripped);
        }

        private void HandleStateChanged(BreakerState newState)
        {
            UpdatePolesConductivity(newState == BreakerState.On);
        }

        private void UpdatePolesConductivity(bool closed)
        {
            for (int i = 0; i < poles.Count; i++)
            {
                poles[i].isClosed = closed;
            }
        }

        public bool IsPoleConducting(int poleIndex)
        {
            if (poleIndex < 0 || poleIndex >= poles.Count) return false;
            return poles[poleIndex].isClosed;
        }

        public TerminalPoint GetPairedTerminal(TerminalPoint terminal)
        {
            for (int i = 0; i < poles.Count; i++)
            {
                if (poles[i].inputTerminal == terminal) return poles[i].outputTerminal;
                if (poles[i].outputTerminal == terminal) return poles[i].inputTerminal;
            }
            return null;
        }

        public void TriggerOverloadTrip(string reason = "Overload")
        {
            Debug.LogWarning($"[MCBController] MCB Tripped! Reason: {reason}");
            if (leverController != null) leverController.Trip();
            else if (lever != null) lever.Trip();
        }

        public void ToggleBreaker()
        {
            if (leverController != null) leverController.Toggle();
            else if (lever != null) lever.Toggle();
        }

        public void SwitchOn()
        {
            if (leverController != null) leverController.TurnOn();
            else if (lever != null) lever.TurnOn();
        }

        public void SwitchOff()
        {
            if (leverController != null) leverController.TurnOff();
            else if (lever != null) lever.TurnOff();
        }
    }
}
