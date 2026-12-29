using System.Collections.Generic;
using UnityEngine;

namespace Electrode.UI.DeviceInspector
{
    /// <summary>
    /// Top-left translucent dark Inspector Panel for the currently selected 3D device.
    /// Hidden by default on Play start (when selectedDevice == null) and appears immediately
    /// when a 3D model with a DeviceControlBehaviour adapter is clicked.
    /// </summary>
    public class DeviceInspectorPanelUI : MonoBehaviour
    {
        [Header("Layout")]
        [SerializeField] private float marginX = 14f;
        [SerializeField] private float marginY = 14f;
        [SerializeField] private float panelWidth = 300f;

        [Header("References")]
        [SerializeField] private DeviceSelectionController selectionController;

        private readonly List<DeviceStatusLine> statusBuffer = new List<DeviceStatusLine>(8);
        private readonly List<DeviceActionDescriptor> actionBuffer = new List<DeviceActionDescriptor>(6);

        private Rect currentPanelRect = Rect.zero;
        private Texture2D darkBgTex;
        private GUIStyle panelBoxStyle;
        private GUIStyle headerStyle;
        private GUIStyle categoryStyle;
        private GUIStyle labelStyle;
        private GUIStyle closeBtnStyle;

        public static DeviceInspectorPanelUI Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            if (selectionController == null)
            {
                selectionController = GetComponent<DeviceSelectionController>() ?? FindFirstObjectByType<DeviceSelectionController>();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (darkBgTex != null) Destroy(darkBgTex);
        }

        public bool IsPointerOverPanel(Vector2 screenPosition)
        {
            if (selectionController == null || selectionController.SelectedDevice == null)
                return false;

            float guiY = Screen.height - screenPosition.y;
            return currentPanelRect.Contains(new Vector2(screenPosition.x, guiY));
        }

        private void OnGUI()
        {
            if (selectionController == null)
            {
                selectionController = FindFirstObjectByType<DeviceSelectionController>();
            }

            DeviceControlBehaviour device = selectionController != null ? selectionController.SelectedDevice : null;

            // Hidden by default when no 3D device is selected
            if (device == null)
            {
                currentPanelRect = Rect.zero;
                return;
            }

            EnsureStyles();

            statusBuffer.Clear();
            actionBuffer.Clear();
            device.PopulateStatusLines(statusBuffer);
            device.PopulateActions(actionBuffer);

            float innerWidth = panelWidth - 24f;
            float headerHeight = 44f;
            float statusHeight = 0f;
            for (int i = 0; i < statusBuffer.Count; i++)
            {
                DeviceStatusLine line = statusBuffer[i];
                string hex = ColorUtility.ToHtmlStringRGB(line.ValueColor);
                float h = labelStyle.CalcHeight(new GUIContent($"{line.Label}: <color=#{hex}><b>{line.Value}</b></color>"), innerWidth);
                statusHeight += Mathf.Max(20f, h) + 3f;
            }

            const float buttonHeight = 26f;
            const float buttonSpacing = 5f;
            float actionsHeight = actionBuffer.Count > 0
                ? 8f + actionBuffer.Count * (buttonHeight + buttonSpacing)
                : 0f;

            float contentHeight = 20f + headerHeight + 6f + statusHeight + actionsHeight + 10f;
            currentPanelRect = new Rect(marginX, marginY, panelWidth, contentHeight);

            GUI.Box(currentPanelRect, GUIContent.none, panelBoxStyle);

            Rect inner = new Rect(
                currentPanelRect.x + 12f,
                currentPanelRect.y + 10f,
                innerWidth,
                currentPanelRect.height - 20f);

            GUILayout.BeginArea(inner);

            // Header with Device Name & Close (X) button
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            GUILayout.Label($"<b>{device.DeviceDisplayName}</b>", headerStyle);
            GUILayout.Label($"<color=#94A3B8>{device.Category}</color>", categoryStyle);
            GUILayout.EndVertical();

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("X", closeBtnStyle, GUILayout.Width(24f), GUILayout.Height(22f)))
            {
                selectionController.ClearSelection();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // Live status lines
            for (int i = 0; i < statusBuffer.Count; i++)
            {
                DeviceStatusLine line = statusBuffer[i];
                string hex = ColorUtility.ToHtmlStringRGB(line.ValueColor);
                GUILayout.Label($"{line.Label}: <color=#{hex}><b>{line.Value}</b></color>", labelStyle);
            }

            if (actionBuffer.Count > 0)
            {
                GUILayout.Space(8f);
                for (int i = 0; i < actionBuffer.Count; i++)
                {
                    DeviceActionDescriptor act = actionBuffer[i];
                    if (GUILayout.Button(act.Label, GUILayout.Height(buttonHeight)))
                    {
                        act.Callback?.Invoke();
                    }
                    if (i < actionBuffer.Count - 1) GUILayout.Space(2f);
                }
            }

            GUILayout.EndArea();
        }

        private void EnsureStyles()
        {
            if (darkBgTex == null)
            {
                darkBgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                darkBgTex.SetPixel(0, 0, new Color(0.08f, 0.10f, 0.14f, 0.86f));
                darkBgTex.Apply();
            }

            if (panelBoxStyle == null)
            {
                panelBoxStyle = new GUIStyle(GUI.skin.box);
                panelBoxStyle.normal.background = darkBgTex;
            }

            if (headerStyle == null)
            {
                headerStyle = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 14 };
                headerStyle.normal.textColor = new Color(0.95f, 0.96f, 0.98f, 1f);
            }

            if (categoryStyle == null)
            {
                categoryStyle = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 11 };
            }

            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 12, wordWrap = true };
                labelStyle.normal.textColor = new Color(0.84f, 0.87f, 0.92f, 1f);
            }

            if (closeBtnStyle == null)
            {
                closeBtnStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, fontStyle = FontStyle.Bold };
            }
        }
    }
}
