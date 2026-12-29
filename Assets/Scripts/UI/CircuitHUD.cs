using UnityEngine;
using Electrode.Breaker;
using Electrode.Simulation;
using Electrode.Wiring.Core;
using Electrode.Wiring.Integration;

namespace Electrode.UI
{
    /// <summary>
    /// Compact global simulator &amp; wiring toolbar anchored top-right
    /// so top-left remains clear for the contextual DeviceInspectorPanelUI.
    /// </summary>
    public class CircuitHUD : MonoBehaviour
    {
        private PowerCircuitSimulator simulator;
        private WireNetworkManager networkManager;

        private Rect panelRect = new Rect(14, 14, 280, 240);

        public static CircuitHUD Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            simulator = FindFirstObjectByType<PowerCircuitSimulator>();
            networkManager = FindFirstObjectByType<WireNetworkManager>();
        }

        public bool IsPointerOverHUD(Vector2 screenPosition)
        {
            float guiY = Screen.height - screenPosition.y;
            return panelRect.Contains(new Vector2(screenPosition.x, guiY));
        }

        private void OnGUI()
        {
            if (simulator == null) simulator = FindFirstObjectByType<PowerCircuitSimulator>();
            if (networkManager == null) networkManager = FindFirstObjectByType<WireNetworkManager>();

            float height = networkManager != null && networkManager.SelectedWire != null ? 250f : 220f;
            panelRect = new Rect(Screen.width - 294f, 14f, 280f, height);

            GUI.Box(panelRect, "");
            GUILayout.BeginArea(new Rect(panelRect.x + 10, panelRect.y + 8, panelRect.width - 20, panelRect.height - 16));

            GUILayout.Label("<b>3-Phase Circuit Simulator</b>", GetHeaderStyle());
            GUILayout.Space(4);

            GUILayout.Label("<b>Wiring Tools</b>", GetHeaderStyle());

            if (networkManager != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("+ L1 (Red)")) networkManager.SpawnQuickWireForPhase(WirePhase.L1);
                if (GUILayout.Button("+ L2 (Yel)")) networkManager.SpawnQuickWireForPhase(WirePhase.L2);
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("+ L3 (Blu)")) networkManager.SpawnQuickWireForPhase(WirePhase.L3);
                if (GUILayout.Button("+ N (Blk)")) networkManager.SpawnQuickWireForPhase(WirePhase.N);
                GUILayout.EndHorizontal();

                if (networkManager.SelectedWire != null)
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Reset Auto (R)"))
                    {
                        networkManager.ResetWireToAutoRoute(networkManager.SelectedWire);
                    }
                    if (GUILayout.Button("Delete Wire (Del)"))
                    {
                        networkManager.DeleteWire(networkManager.SelectedWire);
                    }
                    GUILayout.EndHorizontal();
                }

                if (GUILayout.Button("Clear All Wires"))
                {
                    networkManager.ClearAllWires();
                }
            }

            GUILayout.Space(6);

            if (simulator != null)
            {
                if (simulator.IsShortCircuitFault)
                {
                    GUILayout.Label($"<color=#EF4444><b>FAULT: {simulator.FaultMessage}</b></color>", GetRichLabelStyle());
                }
                else
                {
                    GUILayout.Label($"Active Load: {simulator.TotalLoadCurrent:F1} A", GetRichLabelStyle());
                }
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label("<size=11><color=#CBD5E1>Click any 3D device to inspect &amp; control.\nDrag terminal-to-terminal to wire.</color></size>", GetRichLabelStyle());

            GUILayout.EndArea();
        }

        private static GUIStyle GetHeaderStyle()
        {
            GUIStyle s = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 13 };
            return s;
        }

        private static GUIStyle GetRichLabelStyle()
        {
            GUIStyle s = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true, fontSize = 12 };
            return s;
        }
    }
}
