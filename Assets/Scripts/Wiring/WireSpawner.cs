using System.Collections.Generic;
using UnityEngine;

namespace Electrode.Wiring
{
    [System.Serializable]
    public struct WireColorPreset
    {
        public string name;
        public Color color;
        public string phase;
    }

    /// <summary>
    /// Spawns and manages 3D cylindrical wires in the scene.
    /// Supports preset electrical phase colorings (L1, L2, L3, N)
    /// and clean resets.
    /// </summary>
    public class WireSpawner : MonoBehaviour
    {
        [Header("Spawn Settings")]
        [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0f, 1.0f);

        [Header("Auto-Calibrated Dimensions")]
        [SerializeField] private float defaultWireRadius = 0.006f;
        [SerializeField] private float defaultSnapThreshold = 0.06f;

        [Header("Color Presets")]
        [SerializeField] private List<WireColorPreset> presets = new List<WireColorPreset>
        {
            new WireColorPreset { name = "Phase L1 (Red)", color = new Color(0.9f, 0.15f, 0.15f, 1f), phase = "L1" },
            new WireColorPreset { name = "Phase L2 (Yellow)", color = new Color(0.95f, 0.85f, 0.1f, 1f), phase = "L2" },
            new WireColorPreset { name = "Phase L3 (Blue)", color = new Color(0.15f, 0.45f, 0.95f, 1f), phase = "L3" },
            new WireColorPreset { name = "Neutral N (Black)", color = new Color(0.15f, 0.15f, 0.18f, 1f), phase = "N" }
        };

        private readonly List<CylindricalWire> spawnedWires = new List<CylindricalWire>();
        private int currentPresetIndex = 0;

        public IReadOnlyList<CylindricalWire> SpawnedWires => spawnedWires;
        public IReadOnlyList<WireColorPreset> Presets => presets;

        public void SetAutoDimensions(float wireRadius, float snapThreshold)
        {
            defaultWireRadius = Mathf.Max(0.0015f, wireRadius);
            defaultSnapThreshold = Mathf.Max(0.02f, snapThreshold);
        }

        public CylindricalWire SpawnNextWire()
        {
            WireColorPreset preset = presets[currentPresetIndex % presets.Count];
            currentPresetIndex++;
            return SpawnWire(preset.color, preset.phase, preset.name);
        }

        public CylindricalWire SpawnWireForPhase(string phase, TerminalPoint startTerminal = null)
        {
            for (int i = 0; i < presets.Count; i++)
            {
                if (presets[i].phase == phase)
                {
                    return SpawnWire(presets[i].color, presets[i].phase, presets[i].name, startTerminal);
                }
            }
            return SpawnWireForTerminal(startTerminal);
        }

        public CylindricalWire SpawnWireForTerminal(TerminalPoint startTerminal)
        {
            if (startTerminal != null)
            {
                string phase = !string.IsNullOrEmpty(startTerminal.PhaseTag)
                    ? startTerminal.PhaseTag
                    : (startTerminal.PoleIndex % 4) switch
                    {
                        0 => "L1",
                        1 => "L2",
                        2 => "L3",
                        _ => "N"
                    };

                for (int i = 0; i < presets.Count; i++)
                {
                    if (presets[i].phase == phase)
                    {
                        return SpawnWire(presets[i].color, presets[i].phase, presets[i].name, startTerminal);
                    }
                }
            }

            WireColorPreset preset = presets[currentPresetIndex % presets.Count];
            currentPresetIndex++;
            return SpawnWire(preset.color, preset.phase, preset.name, startTerminal);
        }

        public CylindricalWire SpawnWire(Color color, string phase, string wireName = "CylindricalWire", TerminalPoint startTerminal = null, TerminalPoint endTerminal = null)
        {
            Camera cam = Camera.main;
            Vector3 spawnOrigin = cam != null
                ? cam.transform.position + cam.transform.forward * spawnOffset.z + cam.transform.up * spawnOffset.y + cam.transform.right * spawnOffset.x
                : transform.position + spawnOffset;

            GameObject wireObj = new GameObject(wireName);
            wireObj.transform.position = spawnOrigin;
            wireObj.transform.SetParent(transform, true);

            CylindricalWire wire = wireObj.AddComponent<CylindricalWire>();
            wire.EnsureConnectorEnds();
            wire.SetWireDimensions(defaultWireRadius, defaultWireRadius * 3.0f, defaultSnapThreshold);

            if (startTerminal != null && endTerminal != null)
            {
                wire.EndA.SnapToTerminal(startTerminal);
                wire.EndB.SnapToTerminal(endTerminal);
            }
            else
            {
                TerminalPoint openTerminal = startTerminal;
                if (openTerminal == null)
                {
                    TerminalPoint[] allTerminals = FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
                    for (int i = 0; i < allTerminals.Length; i++)
                    {
                        if (!allTerminals[i].IsOccupied)
                        {
                            openTerminal = allTerminals[i];
                            break;
                        }
                    }
                }

                if (openTerminal != null)
                {
                    wire.EndA.SnapToTerminal(openTerminal);
                    float offsetDist = Mathf.Max(defaultSnapThreshold * 1.4f, 0.08f);
                    wire.EndB.transform.position = openTerminal.SnapPosition + openTerminal.OutwardDirection * offsetDist;
                }
                else
                {
                    Vector3 spread = cam != null ? cam.transform.right * 0.08f : Vector3.right * 0.08f;
                    wire.EndA.transform.position = spawnOrigin - spread;
                    wire.EndB.transform.position = spawnOrigin + spread;
                }
            }

            wire.Setup(wire.EndA, wire.EndB, color, phase);
            spawnedWires.Add(wire);
            return wire;
        }

        public void RemoveWire(CylindricalWire wire)
        {
            if (wire == null) return;
            spawnedWires.Remove(wire);
            if (wire.EndA != null && wire.EndA.SnappedTerminal != null)
            {
                wire.EndA.SnappedTerminal.Disconnect(wire.EndA);
            }
            if (wire.EndB != null && wire.EndB.SnappedTerminal != null)
            {
                wire.EndB.SnappedTerminal.Disconnect(wire.EndB);
            }
            Destroy(wire.gameObject);
        }

        public void ClearAllWires()
        {
            for (int i = spawnedWires.Count - 1; i >= 0; i--)
            {
                if (spawnedWires[i] != null)
                {
                    Destroy(spawnedWires[i].gameObject);
                }
            }
            spawnedWires.Clear();
            currentPresetIndex = 0;
        }
    }
}
