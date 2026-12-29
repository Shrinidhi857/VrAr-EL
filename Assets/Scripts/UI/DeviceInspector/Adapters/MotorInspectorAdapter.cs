using System.Collections.Generic;
using UnityEngine;
using Electrode.Breaker;

namespace Electrode.UI.DeviceInspector.Adapters
{
    /// <summary>
    /// Thin adapter binding DeviceInspectorPanelUI to a ThreePhaseMotorController instance.
    /// </summary>
    public class MotorInspectorAdapter : DeviceControlBehaviour
    {
        [Header("Target Control Script")]
        [SerializeField] private ThreePhaseMotorController motorController;

        public override string DeviceDisplayName =>
            string.IsNullOrEmpty(customDisplayName) ? "3-Phase Induction Motor" : customDisplayName;

        public override DeviceCategory Category => DeviceCategory.Generic;
        public override bool HasValidController => motorController != null;

        private void Awake()
        {
            if (motorController == null)
            {
                motorController = GetComponent<ThreePhaseMotorController>() ?? GetComponentInChildren<ThreePhaseMotorController>();
            }
            if (motorController == null)
            {
                Debug.LogWarning($"[MotorInspectorAdapter] No ThreePhaseMotorController found on '{gameObject.name}'.", this);
            }
        }

        public override void PopulateStatusLines(List<DeviceStatusLine> outLines)
        {
            if (motorController == null)
            {
                outLines.Add(new DeviceStatusLine("Status", "Missing ThreePhaseMotorController", new Color(0.95f, 0.35f, 0.35f)));
                return;
            }

            bool running = motorController.IsRunning;
            Color statusCol = running ? new Color(0.29f, 0.87f, 0.50f) : new Color(0.97f, 0.44f, 0.44f);

            string dirText = motorController.RotationDirection switch
            {
                1 => "FORWARD (+)",
                -1 => "REVERSE (-)",
                _ => "STOPPED"
            };

            outLines.Add(new DeviceStatusLine("Status", running ? "RUNNING" : "STOPPED", statusCol));
            outLines.Add(new DeviceStatusLine("Speed", $"{motorController.CurrentRpm:0} RPM ({dirText})"));
            outLines.Add(new DeviceStatusLine("Phases (L1/L2/L3)", motorController.PhaseSummary));
        }

        public override void PopulateActions(List<DeviceActionDescriptor> outActions)
        {
            if (motorController == null) return;

            outActions.Add(new DeviceActionDescriptor(
                motorController.ManualTestSpin ? "Stop Test Spin" : "Test Spin",
                () => motorController.ToggleManualTestSpin()));
        }
    }
}
