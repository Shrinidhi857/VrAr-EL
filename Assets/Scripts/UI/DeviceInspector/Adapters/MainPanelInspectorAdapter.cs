using System.Collections.Generic;
using UnityEngine;
using Electrode.Breaker;

namespace Electrode.UI.DeviceInspector.Adapters
{
    /// <summary>
    /// Thin adapter binding DeviceInspectorPanelUI to a MainPanelController instance.
    /// </summary>
    public class MainPanelInspectorAdapter : DeviceControlBehaviour
    {
        [Header("Target Control Script")]
        [SerializeField] private MainPanelController mainPanelController;

        public override string DeviceDisplayName =>
            string.IsNullOrEmpty(customDisplayName) ? "3-Phase Main Panel" : customDisplayName;

        public override DeviceCategory Category => DeviceCategory.MainPanel;
        public override bool HasValidController => mainPanelController != null;

        private void Awake()
        {
            if (mainPanelController == null)
            {
                mainPanelController = GetComponent<MainPanelController>() ?? GetComponentInChildren<MainPanelController>();
            }
            if (mainPanelController == null)
            {
                Debug.LogWarning($"[MainPanelInspectorAdapter] No MainPanelController found on '{gameObject.name}'.", this);
            }
        }

        public override void PopulateStatusLines(List<DeviceStatusLine> outLines)
        {
            if (mainPanelController == null)
            {
                outLines.Add(new DeviceStatusLine("Status", "Missing MainPanelController", new Color(0.95f, 0.35f, 0.35f)));
                return;
            }

            bool on = mainPanelController.IsPowerOn;
            Color statusCol = on ? new Color(0.29f, 0.87f, 0.50f) : new Color(0.97f, 0.44f, 0.44f);
            float vLine = mainPanelController.LineVoltage;
            float vPhase = vLine * 1.732f;

            outLines.Add(new DeviceStatusLine("Supply", on ? "ON (Live)" : "OFF (Isolated)", statusCol));
            outLines.Add(new DeviceStatusLine("3-Phase Bus", on ? $"{vPhase:0}V L-L / {vLine:0}V L-N" : "0V"));
            outLines.Add(new DeviceStatusLine("Terminals", "P1 (L1)  P2 (L2)  P3 (L3)  N"));
        }

        public override void PopulateActions(List<DeviceActionDescriptor> outActions)
        {
            if (mainPanelController == null) return;

            outActions.Add(new DeviceActionDescriptor(
                mainPanelController.IsPowerOn ? "Turn Main Panel OFF" : "Turn Main Panel ON",
                () => mainPanelController.TogglePower()));
        }
    }
}
