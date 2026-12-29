using System.Collections.Generic;
using UnityEngine;
using Electrode.Devices;

namespace Electrode.UI.DeviceInspector.Adapters
{
    /// <summary>
    /// Thin adapter binding DeviceInspectorPanelUI to a PushButtonController (push_button_red / push_button_green).
    /// </summary>
    public class PushButtonInspectorAdapter : DeviceControlBehaviour
    {
        [Header("Target Control Script")]
        [SerializeField] private PushButtonController pushButton;

        public override string DeviceDisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(customDisplayName)) return customDisplayName;
                string lower = gameObject.name.ToLowerInvariant();
                if (lower.Contains("red")) return "Stop Push Button (Red)";
                if (lower.Contains("green")) return "Start Push Button (Green)";
                return "Push Button";
            }
        }

        public override DeviceCategory Category => DeviceCategory.Generic;
        public override bool HasValidController => pushButton != null;

        private void Awake()
        {
            if (pushButton == null)
            {
                pushButton = GetComponent<PushButtonController>() ?? GetComponentInChildren<PushButtonController>();
            }
            if (pushButton == null)
            {
                Debug.LogWarning($"[PushButtonInspectorAdapter] No PushButtonController found on '{gameObject.name}'.", this);
            }
        }

        public override void PopulateStatusLines(List<DeviceStatusLine> outLines)
        {
            if (pushButton == null)
            {
                outLines.Add(new DeviceStatusLine("Status", "Missing PushButtonController", new Color(0.95f, 0.35f, 0.35f)));
                return;
            }

            string contactType = pushButton.IsNormallyClosed ? "NC (Normally Closed)" : "NO (Normally Open)";
            Color pressCol = pushButton.IsPressed ? new Color(0.29f, 0.87f, 0.50f) : new Color(0.61f, 0.64f, 0.69f);
            Color circuitCol = pushButton.IsContactClosed ? new Color(0.29f, 0.87f, 0.50f) : new Color(0.97f, 0.44f, 0.44f);

            outLines.Add(new DeviceStatusLine("Contact", contactType));
            outLines.Add(new DeviceStatusLine("Mode", pushButton.Mode.ToString()));
            outLines.Add(new DeviceStatusLine("Button", pushButton.IsPressed ? "PRESSED" : "RELEASED", pressCol));
            outLines.Add(new DeviceStatusLine("Circuit", pushButton.IsContactClosed ? "CLOSED (Conducting)" : "OPEN", circuitCol));
        }

        public override void PopulateActions(List<DeviceActionDescriptor> outActions)
        {
            if (pushButton == null) return;

            outActions.Add(new DeviceActionDescriptor("Hold / Press", () => pushButton.PressDown()));
            outActions.Add(new DeviceActionDescriptor("Release", () => pushButton.ReleaseUp()));
            outActions.Add(new DeviceActionDescriptor("Pulse (0.25s)", () => pushButton.PulsePress(0.25f)));
            outActions.Add(new DeviceActionDescriptor("Toggle Latch", () => pushButton.SetLatched(!pushButton.IsPressed)));
        }
    }
}
