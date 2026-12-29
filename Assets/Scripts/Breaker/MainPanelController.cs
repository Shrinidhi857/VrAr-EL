using System;
using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring;

namespace Electrode.Breaker
{
    /// <summary>
    /// Controls the 3-Phase Main Panel (main-pannel) which acts as the actual
    /// electrical current input source (L1, L2, L3, and Neutral N) for the scene.
    /// </summary>
    [SelectionBase]
    public class MainPanelController : MonoBehaviour
    {
        [Header("Power Supply")]
        [SerializeField] private bool isPowerOn = true;
        [SerializeField] private float lineVoltage = 230f;

        [Header("Terminals")]
        [SerializeField] private TerminalPoint terminalP1; // Phase L1 (Red)
        [SerializeField] private TerminalPoint terminalP2; // Phase L2 (Yellow)
        [SerializeField] private TerminalPoint terminalP3; // Phase L3 (Blue)
        [SerializeField] private TerminalPoint terminalN;  // Neutral N (0V reference)

        public bool IsPowerOn => isPowerOn;
        public float LineVoltage => lineVoltage;
        public TerminalPoint TerminalP1 => terminalP1;
        public TerminalPoint TerminalP2 => terminalP2;
        public TerminalPoint TerminalP3 => terminalP3;
        public TerminalPoint TerminalN => terminalN;

        public event Action<bool> OnPowerStateChanged;

        private readonly List<(TerminalPoint terminal, string phase, float voltage)> sourceEntries
            = new List<(TerminalPoint, string, float)>(4);

        private void Awake()
        {
            DiscoverAndConfigureTerminals();
        }

        private void Start()
        {
            DiscoverAndConfigureTerminals();
            UpdatePhaseIndicatorVisuals();
        }

        public void DiscoverAndConfigureTerminals(float worldSnapRadius = 0.06f)
        {
            Transform p1T = FindDeepChild(transform, "p1");
            Transform p2T = FindDeepChild(transform, "p2");
            Transform p3T = FindDeepChild(transform, "p3");
            Transform nT  = FindDeepChild(transform, "n");

            if (p1T != null && p2T != null)
            {
                float spacing = Vector3.Distance(p1T.position, p2T.position);
                if (spacing > 0.005f)
                {
                    worldSnapRadius = Mathf.Clamp(spacing * 0.42f, 0.02f, 0.25f);
                }
            }

            terminalP1 = SetupTerminal(p1T, 0, "MAIN L1 (P1)", worldSnapRadius);
            terminalP2 = SetupTerminal(p2T, 1, "MAIN L2 (P2)", worldSnapRadius);
            terminalP3 = SetupTerminal(p3T, 2, "MAIN L3 (P3)", worldSnapRadius);
            terminalN  = SetupTerminal(nT,  3, "MAIN N",       worldSnapRadius);

            sourceEntries.Clear();
            if (terminalP1 != null) sourceEntries.Add((terminalP1, "L1", lineVoltage));
            if (terminalP2 != null) sourceEntries.Add((terminalP2, "L2", lineVoltage));
            if (terminalP3 != null) sourceEntries.Add((terminalP3, "L3", lineVoltage));
            if (terminalN  != null) sourceEntries.Add((terminalN,  "N",  0f));
        }

        private TerminalPoint SetupTerminal(Transform t, int index, string label, float snapRadius)
        {
            if (t == null) return null;
            TerminalPoint tp = t.GetComponent<TerminalPoint>();
            if (tp == null) tp = t.gameObject.AddComponent<TerminalPoint>();
            tp.Initialize(this, TerminalDeviceType.MainPanel, index, TerminalType.Source, label, snapRadius, 4);
            return tp;
        }

        public IReadOnlyList<(TerminalPoint terminal, string phase, float voltage)> GetSourceTerminals()
        {
            if (sourceEntries.Count == 0) DiscoverAndConfigureTerminals();
            return sourceEntries;
        }

        public void SetPower(bool on)
        {
            if (isPowerOn == on) return;
            isPowerOn = on;
            UpdatePhaseIndicatorVisuals();
            OnPowerStateChanged?.Invoke(isPowerOn);
        }

        public void TogglePower()
        {
            SetPower(!isPowerOn);
        }

        private void UpdatePhaseIndicatorVisuals()
        {
            SetTerminalGlow(terminalP1, isPowerOn ? new Color(1.0f, 0.2f, 0.15f) : Color.black);
            SetTerminalGlow(terminalP2, isPowerOn ? new Color(1.0f, 0.85f, 0.1f) : Color.black);
            SetTerminalGlow(terminalP3, isPowerOn ? new Color(0.2f, 0.5f, 1.0f) : Color.black);
        }

        private static void SetTerminalGlow(TerminalPoint tp, Color emissionColor)
        {
            if (tp == null) return;
            MeshRenderer mr = tp.GetComponent<MeshRenderer>();
            if (mr == null || mr.material == null) return;

            if (emissionColor != Color.black)
            {
                mr.material.EnableKeyword("_EMISSION");
                if (mr.material.HasProperty("_EmissionColor"))
                    mr.material.SetColor("_EmissionColor", emissionColor * 1.4f);
            }
            else
            {
                mr.material.DisableKeyword("_EMISSION");
                if (mr.material.HasProperty("_EmissionColor"))
                    mr.material.SetColor("_EmissionColor", Color.black);
            }
        }

        public static Transform FindDeepChild(Transform parent, string childName)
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
    }
}
