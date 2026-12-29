using System;
using System.Collections.Generic;
using UnityEngine;

namespace Electrode.UI.DeviceInspector
{
    public enum DeviceCategory
    {
        MainPanel,
        MCB,
        Contactor,
        Generic
    }

    public readonly struct DeviceStatusLine
    {
        public readonly string Label;
        public readonly string Value;
        public readonly Color ValueColor;

        public DeviceStatusLine(string label, string value, Color? color = null)
        {
            Label = label;
            Value = value;
            ValueColor = color ?? new Color(0.90f, 0.92f, 0.95f, 1f);
        }
    }

    public readonly struct DeviceActionDescriptor
    {
        public readonly string Label;
        public readonly Action Callback;
        public readonly Color? AccentColor;

        public DeviceActionDescriptor(string label, Action callback, Color? accentColor = null)
        {
            Label = label;
            Callback = callback;
            AccentColor = accentColor;
        }
    }

    public interface IDeviceControllable
    {
        string DeviceDisplayName { get; }
        DeviceCategory Category { get; }
        void PopulateStatusLines(List<DeviceStatusLine> outLines);
        void PopulateActions(List<DeviceActionDescriptor> outActions);
    }

    /// <summary>
    /// Base MonoBehaviour attached to selectable 3D circuit devices (MCB, Contactor, Main Panel).
    /// Adapters override PopulateStatusLines and PopulateActions to bind directly
    /// to each model's own control script without duplicating simulation logic in the UI.
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class DeviceControlBehaviour : MonoBehaviour, IDeviceControllable
    {
        [Header("Inspector Identity")]
        [SerializeField] protected string customDisplayName = "";

        public abstract string DeviceDisplayName { get; }
        public abstract DeviceCategory Category { get; }
        public virtual bool HasValidController => true;

        public abstract void PopulateStatusLines(List<DeviceStatusLine> outLines);
        public abstract void PopulateActions(List<DeviceActionDescriptor> outActions);

        public virtual void SetSelectionHighlight(bool selected)
        {
            // Subtle selection feedback hook for subclasses if desired
        }
    }
}
