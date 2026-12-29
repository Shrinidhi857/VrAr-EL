using System;
using UnityEngine;
using Electrode.UI;
using Electrode.Wiring;
using Electrode.Wiring.Core;

namespace Electrode.Breaker
{
    public enum MotorRotationAxis
    {
        X,
        Y,
        Z
    }

    /// <summary>
    /// Controls the 3-Phase Induction Motor (3_phase_Motor_final):
    /// - Discovers terminals term_In_1, term_In_2, term_In_3 and shaft child
    /// - Evaluates 3-phase supply (L1, L2, L3) and phase sequence direction (+1 forward, -1 reverse)
    /// - Smoothly accelerates/decelerates the shaft mesh around the configured local axis
    /// - Supports manual test/override spin and optional world-space status badge
    /// </summary>
    [SelectionBase]
    public class ThreePhaseMotorController : MonoBehaviour
    {
        [Header("Shaft & Rotation")]
        [SerializeField] private Transform shaftTransform;
        [SerializeField] private MotorRotationAxis rotationAxis = MotorRotationAxis.Z;
        [SerializeField] private bool invertAxis = false;
        [SerializeField] private float maxDegreesPerSecond = 1440f;
        [SerializeField] private float accelDecelRate = 720f;

        [Header("Terminals (term_In_1..3)")]
        [SerializeField] private TerminalPoint termIn1;
        [SerializeField] private TerminalPoint termIn2;
        [SerializeField] private TerminalPoint termIn3;

        [Header("Debug & Visuals")]
        [SerializeField] private bool manualTestSpin = false;
        [SerializeField] private bool showWorldStatusBadge = false;

        public bool IsRunning { get; private set; }
        public float CurrentRpm { get; private set; }
        public int RotationDirection { get; private set; } // +1 forward, -1 reverse, 0 stopped
        public bool ManualTestSpin => manualTestSpin;
        public bool HasValidThreePhase { get; private set; }
        public string PhaseSummary { get; private set; } = "NONE";

        public event Action<bool> OnRunningStateChanged;

        private float currentDegreesPerSec = 0f;
        private TextMesh worldBadgeText;
        private Camera mainCamera;

        private void Awake()
        {
            DiscoverShaftAndTerminals();
            EnsureWorldBadge();
        }

        private void Start()
        {
            DiscoverShaftAndTerminals();
            EvaluateCircuitState();
        }

        private void Update()
        {
            EvaluateCircuitState();
            UpdateShaftMotion();
            UpdateWorldBadge();
        }

        public void DiscoverShaftAndTerminals()
        {
            if (shaftTransform == null)
            {
                shaftTransform = FindDeepChild(transform, "shaft");
            }

            float worldSnapRadius = 0.06f;
            Transform t1 = FindDeepChild(transform, "term_In_1");
            Transform t2 = FindDeepChild(transform, "term_In_2");
            if (t1 != null && t2 != null)
            {
                float spacing = Vector3.Distance(t1.position, t2.position);
                if (spacing > 0.005f)
                {
                    worldSnapRadius = Mathf.Clamp(spacing * 0.42f, 0.02f, 0.25f);
                }
            }

            termIn1 = SetupTerminal("term_In_1", 0, "MOTOR L1 (U)", worldSnapRadius);
            termIn2 = SetupTerminal("term_In_2", 1, "MOTOR L2 (V)", worldSnapRadius);
            termIn3 = SetupTerminal("term_In_3", 2, "MOTOR L3 (W)", worldSnapRadius);
        }

        private TerminalPoint SetupTerminal(string nodeName, int poleIndex, string label, float snapRadius)
        {
            Transform t = FindDeepChild(transform, nodeName);
            if (t == null) return null;

            TerminalPoint tp = t.GetComponent<TerminalPoint>();
            if (tp == null) tp = t.gameObject.AddComponent<TerminalPoint>();
            tp.Initialize(this, TerminalDeviceType.Generic, poleIndex, TerminalType.Input, label, snapRadius, 2);

            TerminalAnchor anchor = t.GetComponent<TerminalAnchor>() ?? t.gameObject.AddComponent<TerminalAnchor>();
            anchor.SyncFromTerminalPoint();
            return tp;
        }

        /// <summary>
        /// Evaluates energization on term_In_1..3 and determines running state &amp; phase-sequence direction.
        /// </summary>
        public void EvaluateCircuitState()
        {
            string p1 = termIn1 != null && termIn1.IsEnergized ? termIn1.PhaseTag : "";
            string p2 = termIn2 != null && termIn2.IsEnergized ? termIn2.PhaseTag : "";
            string p3 = termIn3 != null && termIn3.IsEnergized ? termIn3.PhaseTag : "";

            bool e1 = !string.IsNullOrEmpty(p1) && p1 != "N";
            bool e2 = !string.IsNullOrEmpty(p2) && p2 != "N";
            bool e3 = !string.IsNullOrEmpty(p3) && p3 != "N";

            HasValidThreePhase = e1 && e2 && e3 && p1 != p2 && p2 != p3 && p1 != p3;

            int activeCount = (e1 ? 1 : 0) + (e2 ? 1 : 0) + (e3 ? 1 : 0);
            if (activeCount == 0)
            {
                PhaseSummary = "NONE";
                CircuitWarningBanner.ClearPersistent($"motor_phase_{GetEntityId()}");
            }
            else
            {
                PhaseSummary = $"{(e1 ? p1 : "-")} / {(e2 ? p2 : "-")} / {(e3 ? p3 : "-")}";
                if (!HasValidThreePhase)
                {
                    CircuitWarningBanner.SetPersistent(
                        $"motor_phase_{GetEntityId()}",
                        $"Motor '{name}' invalid 3-phase supply ({PhaseSummary}). Requires distinct L1, L2, and L3.",
                        AlertSeverity.Warning);
                }
                else
                {
                    CircuitWarningBanner.ClearPersistent($"motor_phase_{GetEntityId()}");
                }
            }

            int dir = 0;
            if (HasValidThreePhase)
            {
                dir = ComputePhaseSequenceDirection(p1, p2, p3);
            }
            else if (manualTestSpin)
            {
                dir = 1;
            }

            RotationDirection = dir;
            bool nextRunning = (dir != 0) || Mathf.Abs(currentDegreesPerSec) > 5f;
            if (IsRunning != nextRunning)
            {
                IsRunning = nextRunning;
                OnRunningStateChanged?.Invoke(IsRunning);
            }
        }

        private static int ComputePhaseSequenceDirection(string p1, string p2, string p3)
        {
            // Forward cyclic permutations: (L1, L2, L3), (L2, L3, L1), (L3, L1, L2)
            if ((p1 == "L1" && p2 == "L2" && p3 == "L3") ||
                (p1 == "L2" && p2 == "L3" && p3 == "L1") ||
                (p1 == "L3" && p2 == "L1" && p3 == "L2"))
            {
                return 1;
            }
            return -1;
        }

        private void UpdateShaftMotion()
        {
            float targetDegPerSec = RotationDirection * maxDegreesPerSecond;
            currentDegreesPerSec = Mathf.MoveTowards(currentDegreesPerSec, targetDegPerSec, accelDecelRate * Time.deltaTime);

            bool runningNow = (RotationDirection != 0) || Mathf.Abs(currentDegreesPerSec) > 5f;
            if (IsRunning != runningNow)
            {
                IsRunning = runningNow;
                OnRunningStateChanged?.Invoke(IsRunning);
            }

            // 1 revolution = 360 deg => RPM = (deg/s / 360) * 60 = deg/s / 6
            CurrentRpm = Mathf.Abs(currentDegreesPerSec) / 6f;

            if (shaftTransform != null && Mathf.Abs(currentDegreesPerSec) > 0.01f)
            {
                float deltaAngle = currentDegreesPerSec * Time.deltaTime * (invertAxis ? -1f : 1f);
                Vector3 axisVec = rotationAxis switch
                {
                    MotorRotationAxis.X => Vector3.right,
                    MotorRotationAxis.Y => Vector3.up,
                    _ => Vector3.forward
                };
                shaftTransform.Rotate(axisVec, deltaAngle, Space.Self);
            }
        }

        public void SetManualTestSpin(bool enabled)
        {
            manualTestSpin = enabled;
            EvaluateCircuitState();
        }

        public void ToggleManualTestSpin()
        {
            SetManualTestSpin(!manualTestSpin);
        }

        private void EnsureWorldBadge()
        {
            if (worldBadgeText != null) return;
            GameObject badgeObj = new GameObject("MotorStatusBadge");
            badgeObj.transform.SetParent(transform, false);
            badgeObj.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            worldBadgeText = badgeObj.AddComponent<TextMesh>();
            worldBadgeText.characterSize = 0.06f;
            worldBadgeText.fontSize = 36;
            worldBadgeText.anchor = TextAnchor.MiddleCenter;
            worldBadgeText.alignment = TextAlignment.Center;
            badgeObj.SetActive(showWorldStatusBadge);
        }

        private void UpdateWorldBadge()
        {
            if (worldBadgeText == null) return;
            if (worldBadgeText.gameObject.activeSelf != showWorldStatusBadge)
            {
                worldBadgeText.gameObject.SetActive(showWorldStatusBadge);
            }
            if (!showWorldStatusBadge) return;

            worldBadgeText.text = IsRunning ? $"RUNNING ({CurrentRpm:0} RPM)" : "STOPPED";
            worldBadgeText.color = IsRunning ? new Color(0.29f, 0.87f, 0.50f) : new Color(0.95f, 0.44f, 0.44f);

            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera != null)
            {
                worldBadgeText.transform.rotation = Quaternion.LookRotation(
                    worldBadgeText.transform.position - mainCamera.transform.position);
            }
        }

        private static Transform FindDeepChild(Transform parent, string childName)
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
