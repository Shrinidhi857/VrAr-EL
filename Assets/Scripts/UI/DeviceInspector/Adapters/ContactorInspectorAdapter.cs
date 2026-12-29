using System.Collections.Generic;
using UnityEngine;
using Electrode.Breaker;

namespace Electrode.UI.DeviceInspector.Adapters
{
    /// <summary>
    /// Thin adapter reading strictly from ContactorArmatureController (Single Source of Truth)
    /// and dispatching authoritative control calls back to it.
    /// </summary>
    public class ContactorInspectorAdapter : DeviceControlBehaviour
    {
        [Header("Target Control Script")]
        [SerializeField] private ContactorArmatureController contactorController;

        public override string DeviceDisplayName =>
            string.IsNullOrEmpty(customDisplayName) ? "3-Pole Contactor" : customDisplayName;

        public override DeviceCategory Category => DeviceCategory.Contactor;
        public override bool HasValidController => contactorController != null;

        private void Awake()
        {
            if (contactorController == null)
            {
                contactorController = GetComponent<ContactorArmatureController>() ?? GetComponentInChildren<ContactorArmatureController>();
            }
            if (contactorController == null)
            {
                Debug.LogWarning($"[ContactorInspectorAdapter] No ContactorArmatureController found on '{gameObject.name}'.", this);
            }
        }

        public override void PopulateStatusLines(List<DeviceStatusLine> outLines)
        {
            if (contactorController == null)
            {
                outLines.Add(new DeviceStatusLine("Status", "Missing ContactorArmatureController", new Color(0.95f, 0.35f, 0.35f)));
                return;
            }

            bool active = contactorController.IsEnergized;
            bool coilLive = contactorController.IsCoilElectricallyEnergized;
            bool overrideHeld = contactorController.IsManualOverride;

            Color stateCol = active ? new Color(0.29f, 0.87f, 0.50f) : new Color(0.61f, 0.64f, 0.69f);
            string coilText = coilLive
                ? "ENERGIZED (A1/A2 Live)"
                : (overrideHeld ? "MANUAL OVERRIDE" : "DE-ENERGIZED");

            outLines.Add(new DeviceStatusLine("Coil", coilText, stateCol));
            outLines.Add(new DeviceStatusLine("Plunger", active ? "PRESSED (Closed)" : "RELEASED (Open)", stateCol));
            outLines.Add(new DeviceStatusLine("Main / NO 13-14", contactorController.MainNOClosed ? "CLOSED" : "OPEN"));
            outLines.Add(new DeviceStatusLine("Aux NC 21-22", contactorController.AuxNCClosed ? "CLOSED" : "OPEN"));

            if (contactorController.PlungerController != null)
            {
                outLines.Add(new DeviceStatusLine("Plunger Local Y", $"{contactorController.PlungerController.transform.localPosition.y:F4}"));
            }
        }

        public override void PopulateActions(List<DeviceActionDescriptor> outActions)
        {
            if (contactorController == null) return;

            if (contactorController.IsCoilElectricallyEnergized)
            {
                outActions.Add(new DeviceActionDescriptor(
                    "Coil Powered (Cut A1/A2 to Release)",
                    () => contactorController.SetManualOverride(false)));
            }
            else
            {
                outActions.Add(new DeviceActionDescriptor(
                    contactorController.IsManualOverride ? "Release Manual Override" : "Hold Manual Override (Test)",
                    () => contactorController.ToggleManualOverride()));
            }
        }
    }
}
