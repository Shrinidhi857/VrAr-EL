using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring.Core;

namespace Electrode.Wiring.MeshGen
{
    /// <summary>
    /// Maps WirePhase (L1, L2, L3, N) to cached URP Lit materials
    /// with support for selected highlight and energized emission glow.
    /// </summary>
    public class WireMaterialLibrary
    {
        private readonly Dictionary<WirePhase, Color> phaseColors = new Dictionary<WirePhase, Color>
        {
            { WirePhase.L1, new Color(0.90f, 0.14f, 0.14f, 1f) }, // Red
            { WirePhase.L2, new Color(0.95f, 0.80f, 0.08f, 1f) }, // Yellow
            { WirePhase.L3, new Color(0.14f, 0.45f, 0.95f, 1f) }, // Blue
            { WirePhase.N,  new Color(0.16f, 0.17f, 0.20f, 1f) }  // Neutral Black/Slate
        };

        private static readonly Color SelectedEmission = new Color(0.20f, 0.80f, 1.0f, 1f) * 1.4f;
        private static readonly Color EnergizedEmission = new Color(1.0f, 0.88f, 0.22f, 1f) * 1.15f;

        public Color GetPhaseColor(WirePhase phase)
        {
            return phaseColors.TryGetValue(phase, out Color c) ? c : Color.red;
        }

        public Material CreateInstanceMaterial(WirePhase phase)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                         ?? Shader.Find("Standard");

            Material mat = new Material(shader);
            Color baseCol = GetPhaseColor(phase);
            ApplyBaseColor(mat, baseCol);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.68f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.12f);
            return mat;
        }

        public void UpdateMaterialState(Material mat, WirePhase phase, bool isSelected, bool isEnergized, bool isPreview = false)
        {
            if (mat == null) return;

            Color baseCol = GetPhaseColor(phase);
            baseCol.a = isPreview ? 0.72f : 1.0f;
            ApplyBaseColor(mat, baseCol);

            if (isSelected)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", SelectedEmission);
            }
            else if (isEnergized)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", EnergizedEmission);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            }
        }

        private static void ApplyBaseColor(Material mat, Color c)
        {
            mat.color = c;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }
    }
}
