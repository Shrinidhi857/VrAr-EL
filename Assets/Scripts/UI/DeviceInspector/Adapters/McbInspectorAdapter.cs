using System.Collections.Generic;
using UnityEngine;
using Electrode.Breaker;

namespace Electrode.UI.DeviceInspector.Adapters
{
    /// <summary>
    /// Thin adapter binding DeviceInspectorPanelUI to McbLeverController &amp; MCBController.
    /// </summary>
    public class McbInspectorAdapter : DeviceControlBehaviour
    {
        [Header("Target Control Scripts")]
        [SerializeField] private MCBController mcbController;
        [SerializeField] private McbLeverController leverController;

        public override string DeviceDisplayName =>
            string.IsNullOrEmpty(customDisplayName) ? "4-Pole MCB Breaker" : customDisplayName;

        public override DeviceCategory Category => DeviceCategory.MCB;
        public override bool HasValidController => leverController != null || mcbController != null;

        private void Awake()
        {
            if (mcbController == null)
            {
                mcbController = GetComponent<MCBController>() ?? GetComponentInChildren<MCBController>();
            }
            if (leverController == null)
            {
                leverController = GetComponent<McbLeverController>() ?? GetComponentInChildren<McbLeverController>();
            }
            if (mcbController == null && leverController == null)
            {
                Debug.LogWarning($"[McbInspectorAdapter] No MCBController or McbLeverController found on '{gameObject.name}'.", this);
            }
        }

        public override void PopulateStatusLines(List<DeviceStatusLine> outLines)
        {
            if (leverController == null && mcbController != null)
            {
                leverController = mcbController.LeverController;
            }

            if (leverController == null && mcbController == null)
            {
                outLines.Add(new DeviceStatusLine("Status", "Missing MCB Controller", new Color(0.95f, 0.35f, 0.35f)));
                return;
            }

            bool isTripped = leverController != null ? leverController.IsTripped : mcbController.State == BreakerState.Tripped;
            bool isOn = leverController != null ? leverController.IsOn : mcbController.IsClosed;

            string stateText;
            Color stateCol;
            if (isTripped)
            {
                stateText = "TRIPPED";
                stateCol = new Color(0.98f, 0.75f, 0.14f);
            }
            else if (isOn)
            {
                stateText = "ON (Closed)";
                stateCol = new Color(0.29f, 0.87f, 0.50f);
            }
            else
            {
                stateText = "OFF (Open)";
                stateCol = new Color(0.97f, 0.44f, 0.44f);
            }

            outLines.Add(new DeviceStatusLine("Status", stateText, stateCol));
            outLines.Add(new DeviceStatusLine("Poles", (isOn && !isTripped) ? "4P CLOSED" : "4P OPEN"));

            if (mcbController != null)
            {
                outLines.Add(new DeviceStatusLine("Rating", $"{mcbController.RatedCurrent:0}A / {mcbController.RatedVoltage:0}V"));
            }
        }

        public override void PopulateActions(List<DeviceActionDescriptor> outActions)
        {
            if (leverController == null && mcbController != null)
            {
                leverController = mcbController.LeverController;
            }

            if (leverController != null)
            {
                outActions.Add(new DeviceActionDescriptor("MCB ON", () => leverController.TurnOn()));
                outActions.Add(new DeviceActionDescriptor("MCB OFF", () => leverController.TurnOff()));
                outActions.Add(new DeviceActionDescriptor("Test Trip", () => leverController.Trip()));
            }
            else if (mcbController != null)
            {
                outActions.Add(new DeviceActionDescriptor("MCB ON", () => mcbController.SwitchOn()));
                outActions.Add(new DeviceActionDescriptor("MCB OFF", () => mcbController.SwitchOff()));
                outActions.Add(new DeviceActionDescriptor("Test Trip", () => mcbController.TriggerOverloadTrip("Inspector Test Trip")));
            }
        }
    }
}
