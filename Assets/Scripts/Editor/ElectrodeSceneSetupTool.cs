#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Electrode.Simulation;

namespace Electrode.Editor
{
    public static class ElectrodeSceneSetupTool
    {
        [MenuItem("Tools/Electrode/Setup Circuit Components")]
        public static void SetupCircuitComponents()
        {
            CircuitSceneBootstrapper.SetupScene();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Electrode] Circuit components configured on Main Panel, MCB, Contactor, and CircuitManager.");
        }
    }
}
#endif
