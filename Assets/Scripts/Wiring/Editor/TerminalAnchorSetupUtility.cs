#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Electrode.Simulation;
using Electrode.Wiring;
using Electrode.Wiring.Core;

namespace Electrode.Wiring.Editor
{
    /// <summary>
    /// Editor utility to auto-attach TerminalAnchor helpers on all TerminalPoints
    /// and configure the modular 3D wiring system in the active scene.
    /// </summary>
    public static class TerminalAnchorSetupUtility
    {
        [MenuItem("Tools/Electrode/Wiring/Auto-Attach Terminal Anchors")]
        public static void AutoAttachTerminalAnchors()
        {
            TerminalPoint[] points = Object.FindObjectsByType<TerminalPoint>(FindObjectsSortMode.None);
            int attached = 0;

            for (int i = 0; i < points.Length; i++)
            {
                TerminalPoint tp = points[i];
                if (tp == null) continue;

                TerminalAnchor anchor = tp.GetComponent<TerminalAnchor>();
                if (anchor == null)
                {
                    anchor = tp.gameObject.AddComponent<TerminalAnchor>();
                    attached++;
                }
                anchor.SyncFromTerminalPoint();
                EditorUtility.SetDirty(anchor);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[TerminalAnchorSetupUtility] Processed {points.Length} terminals ({attached} new TerminalAnchors attached).");
        }

        [MenuItem("Tools/Electrode/Wiring/Setup Modular Wiring System")]
        public static void SetupModularWiringSystem()
        {
            CircuitSceneBootstrapper.SetupScene();
            AutoAttachTerminalAnchors();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[TerminalAnchorSetupUtility] Modular 3D wiring system configured on CircuitManager.");
        }
    }
}
#endif
