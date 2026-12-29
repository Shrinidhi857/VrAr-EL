using System.Collections.Generic;
using UnityEngine;

namespace Electrode.UI
{
    public enum AlertSeverity
    {
        Info,
        Warning,
        Error
    }

    /// <summary>
    /// Displays in-game warning/error banners (wiring disputes, short circuits,
    /// full/duplicate terminal attempts, coil dropouts, and phase mismatch alerts)
    /// at the bottom-center of the Game view.
    /// </summary>
    public class CircuitWarningBanner : MonoBehaviour
    {
        private class AlertEntry
        {
            public string key;
            public string message;
            public AlertSeverity severity;
            public float expiresAt; // <= 0 means persistent until cleared
            public bool persistent;
        }

        [Header("Display Settings")]
        [SerializeField] private float defaultDuration = 5.0f;
        [SerializeField] private int maxVisibleAlerts = 4;
        [SerializeField] private float bannerWidth = 560f;
        [SerializeField] private float bottomMargin = 18f;

        private readonly List<AlertEntry> alerts = new List<AlertEntry>(8);
        private Rect combinedRect = Rect.zero;

        private Texture2D errorBgTex;
        private Texture2D warningBgTex;
        private Texture2D infoBgTex;
        private GUIStyle textStyle;
        private GUIStyle dismissStyle;

        public static CircuitWarningBanner Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (errorBgTex != null) Destroy(errorBgTex);
            if (warningBgTex != null) Destroy(warningBgTex);
            if (infoBgTex != null) Destroy(infoBgTex);
        }

        public static void Show(string message, AlertSeverity severity = AlertSeverity.Warning, float duration = 5f, string key = null)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (Instance == null)
            {
                Instance = FindFirstObjectByType<CircuitWarningBanner>();
                if (Instance == null) return;
            }
            Instance.AddOrRefresh(message, severity, duration, persistent: false, key: key ?? message);
        }

        public static void SetPersistent(string key, string message, AlertSeverity severity)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(message)) return;
            if (Instance == null)
            {
                Instance = FindFirstObjectByType<CircuitWarningBanner>();
                if (Instance == null) return;
            }
            Instance.AddOrRefresh(message, severity, 0f, persistent: true, key: key);
        }

        public static void ClearPersistent(string key)
        {
            if (Instance == null || string.IsNullOrEmpty(key)) return;
            for (int i = Instance.alerts.Count - 1; i >= 0; i--)
            {
                if (Instance.alerts[i].key == key)
                {
                    Instance.alerts.RemoveAt(i);
                }
            }
        }

        public bool IsPointerOverBanner(Vector2 screenPosition)
        {
            if (alerts.Count == 0) return false;
            float guiY = Screen.height - screenPosition.y;
            return combinedRect.Contains(new Vector2(screenPosition.x, guiY));
        }

        private void AddOrRefresh(string message, AlertSeverity severity, float duration, bool persistent, string key)
        {
            float expiry = persistent ? -1f : Time.unscaledTime + (duration > 0f ? duration : defaultDuration);

            for (int i = 0; i < alerts.Count; i++)
            {
                if (alerts[i].key == key)
                {
                    alerts[i].message = message;
                    alerts[i].severity = severity;
                    alerts[i].persistent = persistent;
                    alerts[i].expiresAt = expiry;
                    return;
                }
            }

            if (alerts.Count >= maxVisibleAlerts)
            {
                // Drop oldest non-persistent alert first
                int removeIdx = -1;
                for (int i = 0; i < alerts.Count; i++)
                {
                    if (!alerts[i].persistent) { removeIdx = i; break; }
                }
                if (removeIdx >= 0) alerts.RemoveAt(removeIdx);
                else alerts.RemoveAt(0);
            }

            alerts.Add(new AlertEntry
            {
                key = key,
                message = message,
                severity = severity,
                persistent = persistent,
                expiresAt = expiry
            });
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            for (int i = alerts.Count - 1; i >= 0; i--)
            {
                if (!alerts[i].persistent && now >= alerts[i].expiresAt)
                {
                    alerts.RemoveAt(i);
                }
            }
        }

        private void OnGUI()
        {
            if (alerts.Count == 0)
            {
                combinedRect = Rect.zero;
                return;
            }

            EnsureStyles();

            float width = Mathf.Min(bannerWidth, Screen.width - 28f);
            float x = (Screen.width - width) * 0.5f;
            float y = Screen.height - bottomMargin;
            float minY = y;

            for (int i = alerts.Count - 1; i >= 0; i--)
            {
                AlertEntry entry = alerts[i];
                string prefix = entry.severity switch
                {
                    AlertSeverity.Error => "<b>[ERROR]</b> ",
                    AlertSeverity.Warning => "<b>[WARNING]</b> ",
                    _ => "<b>[INFO]</b> "
                };

                GUIContent content = new GUIContent(prefix + entry.message);
                float textWidth = width - 50f;
                float rowHeight = Mathf.Max(34f, textStyle.CalcHeight(content, textWidth) + 14f);
                y -= rowHeight;

                Rect rect = new Rect(x, y, width, rowHeight);
                Texture2D bg = entry.severity switch
                {
                    AlertSeverity.Error => errorBgTex,
                    AlertSeverity.Warning => warningBgTex,
                    _ => infoBgTex
                };

                GUI.DrawTexture(rect, bg);

                Rect labelRect = new Rect(rect.x + 12f, rect.y + 7f, textWidth, rect.height - 14f);
                GUI.Label(labelRect, content, textStyle);

                Rect closeRect = new Rect(rect.xMax - 30f, rect.y + 6f, 22f, 22f);
                if (GUI.Button(closeRect, "X", dismissStyle))
                {
                    alerts.RemoveAt(i);
                }

                y -= 6f;
                minY = rect.y;
            }

            combinedRect = new Rect(x, minY, width, (Screen.height - bottomMargin) - minY);
        }

        private void EnsureStyles()
        {
            if (errorBgTex == null) errorBgTex = MakeSolidTex(new Color(0.55f, 0.09f, 0.09f, 0.92f));
            if (warningBgTex == null) warningBgTex = MakeSolidTex(new Color(0.58f, 0.36f, 0.04f, 0.92f));
            if (infoBgTex == null) infoBgTex = MakeSolidTex(new Color(0.08f, 0.28f, 0.42f, 0.90f));

            if (textStyle == null)
            {
                textStyle = new GUIStyle(GUI.skin.label)
                {
                    richText = true,
                    wordWrap = true,
                    fontSize = 12,
                    alignment = TextAnchor.MiddleLeft
                };
                textStyle.normal.textColor = new Color(0.97f, 0.98f, 0.99f, 1f);
            }

            if (dismissStyle == null)
            {
                dismissStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 10,
                    fontStyle = FontStyle.Bold
                };
            }
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, c);
            tex.Apply();
            return tex;
        }
    }
}
