using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Electrode.Wiring;

namespace Electrode.Breaker
{
    /// <summary>
    /// Authoritative controller for the 3-Pole Industrial Contactor (3_pole_contact / 3_pole_contactor).
    ///
    /// Single Source of Truth:
    /// - isCoilElectricallyEnergized is written ONLY by PowerCircuitSimulator from solved A1/A2 terminals.
    /// - manualOverrideHeld is toggled ONLY by explicit user override actions.
    /// - IsEnergized = isCoilElectricallyEnergized || manualOverrideHeld.
    /// - ContactorPlungerController (CJX2S-090018) is strictly a visual follower and NEVER latches back into state.
    /// </summary>
    [SelectionBase]
    public class ContactorArmatureController : MonoBehaviour
    {
        public const string ARMATURE_NODE_NAME = "CJX2S-090018";
        public const float RELEASED_Y = 0.0069f;
        public const float ENERGIZED_Y = 0.0126f;

        [Header("Armature Plunger (CJX2S-090018)")]
        [SerializeField] private Transform armatureTransform;
        [SerializeField] private float releasedY = RELEASED_Y;
        [SerializeField] private float energizedY = ENERGIZED_Y;
        [SerializeField] private float actuationSpeed = 0.15f;

        [Header("Coil Status (Read-Only Runtime State)")]
        [SerializeField] private bool isCoilElectricallyEnergized = false;
        [SerializeField] private bool manualOverrideHeld = false;
        [SerializeField] private float currentY = RELEASED_Y;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;

        [Header("Events")]
        public UnityEvent<bool> OnCoilStateChanged = new UnityEvent<bool>();

        private float targetY = RELEASED_Y;
        private float initialLocalX = 0f;
        private float initialLocalZ = 0f;
        private bool isMoving = false;
        private bool lastBroadcastEnergized = false;

        private TerminalPoint termA1;
        private TerminalPoint termA2;
        private TerminalPoint termIn1, termOut1;
        private TerminalPoint termIn2, termOut2;
        private TerminalPoint termIn3, termOut3;
        private TerminalPoint termNoU, termNoD;
        private TerminalPoint termNcU, termNcD;
        private ContactorPlungerController plungerController;

        public bool IsCoilElectricallyEnergized => isCoilElectricallyEnergized;
        public bool IsManualOverride => manualOverrideHeld;
        public bool IsEnergized => isCoilElectricallyEnergized || manualOverrideHeld;
        public bool MainNOClosed => IsEnergized;
        public bool AuxNCClosed => !IsEnergized;

        public float ReleasedY => releasedY;
        public float EnergizedY => energizedY;
        public float CurrentY => currentY;
        public Transform ArmatureTransform => armatureTransform;
        public ContactorPlungerController PlungerController => plungerController;

        public TerminalPoint TermA1 => termA1;
        public TerminalPoint TermA2 => termA2;
        public TerminalPoint TermIn1 => termIn1;
        public TerminalPoint TermIn2 => termIn2;
        public TerminalPoint TermIn3 => termIn3;
        public TerminalPoint TermOut1 => termOut1;
        public TerminalPoint TermOut2 => termOut2;
        public TerminalPoint TermOut3 => termOut3;
        public TerminalPoint TermNoU => termNoU;
        public TerminalPoint TermNoD => termNoD;
        public TerminalPoint TermNcU => termNcU;
        public TerminalPoint TermNcD => termNcD;

        public bool IsHoldingPathLive =>
            IsEnergized &&
            termNoU != null && !string.IsNullOrEmpty(termNoU.PhaseTag) &&
            termNoD != null && !string.IsNullOrEmpty(termNoD.PhaseTag) &&
            termNoU.PhaseTag == termNoD.PhaseTag;

        public string LastDeactivationReason { get; private set; } = "Initial state (OFF)";

        private void Awake()
        {
            InitializeArmature();
            InitializeAudio();
        }

        private void Start()
        {
            DiscoverContactorTerminals();
            SyncVisuals(instant: true);
        }

        private void Update()
        {
            if (isMoving)
            {
                currentY = Mathf.MoveTowards(currentY, targetY, actuationSpeed * Time.deltaTime);
                ApplyArmaturePosition(currentY);

                if (Mathf.Approximately(currentY, targetY))
                {
                    currentY = targetY;
                    ApplyArmaturePosition(currentY);
                    isMoving = false;
                }
            }
        }

        public void InitializeArmature()
        {
            if (armatureTransform == null)
            {
                armatureTransform = FindDeepChild(transform, ARMATURE_NODE_NAME);
            }

            if (armatureTransform != null)
            {
                Vector3 pos = armatureTransform.localPosition;
                initialLocalX = pos.x;
                initialLocalZ = pos.z;

                BoxCollider col = armatureTransform.GetComponent<BoxCollider>();
                if (col == null)
                {
                    col = armatureTransform.gameObject.AddComponent<BoxCollider>();
                    col.size = new Vector3(0.025f, 0.015f, 0.035f);
                }

                // Pure visual follower: NO feedback subscription back into manualOverrideHeld!
                plungerController = armatureTransform.GetComponent<ContactorPlungerController>();
                if (plungerController == null)
                {
                    plungerController = armatureTransform.gameObject.AddComponent<ContactorPlungerController>();
                }
            }
        }

        private void InitializeAudio()
        {
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null)
                {
                    audioSource = gameObject.AddComponent<AudioSource>();
                    audioSource.playOnAwake = false;
                    audioSource.spatialBlend = 0.8f;
                }
            }
        }

        /// <summary>
        /// Evaluates whether the coil (A1/A2) has valid electrical supply from the CURRENT solved graph.
        /// Purely combinational: returns false immediately if either A1 or A2 loses continuity to Main Panel.
        /// </summary>
        public bool EvaluateCoilFromSolvedTerminals(out string reason)
        {
            if (termA1 == null || termA2 == null)
            {
                reason = "Missing term_in_A1 or term_in_A2 reference";
                return false;
            }

            bool a1ConnectedToSource = !string.IsNullOrEmpty(termA1.PhaseTag);
            bool a2ConnectedToSource = !string.IsNullOrEmpty(termA2.PhaseTag);
            if (!a1ConnectedToSource && !a2ConnectedToSource)
            {
                reason = "Control supply lost (both A1 and A2 DEAD)";
                return false;
            }
            if (!a1ConnectedToSource)
            {
                reason = "A1 DEAD (STOP opened, START/NO holding open, or upstream MCB/Panel OFF)";
                return false;
            }
            if (!a2ConnectedToSource)
            {
                reason = "A2 DEAD (Neutral return disconnected or upstream OFF)";
                return false;
            }

            float potentialDiff = Mathf.Abs(termA1.Voltage - termA2.Voltage);
            if (potentialDiff <= 100f)
            {
                reason = $"Insufficient coil potential diff ({potentialDiff:0}V <= 100V: A1={termA1.PhaseTag}, A2={termA2.PhaseTag})";
                return false;
            }

            reason = $"Coil LIVE (A1={termA1.PhaseTag}/{termA1.Voltage:0}V, A2={termA2.PhaseTag}/{termA2.Voltage:0}V)";
            return true;
        }

        public bool EvaluateCoilFromSolvedTerminals()
        {
            return EvaluateCoilFromSolvedTerminals(out _);
        }

        /// <summary>
        /// Written ONLY by PowerCircuitSimulator after evaluating A1/A2 from the BFS graph.
        /// </summary>
        public void ApplySolvedCoilState(bool electricallyEnergized, string reason = "")
        {
            if (!electricallyEnergized && isCoilElectricallyEnergized && !string.IsNullOrEmpty(reason))
            {
                LastDeactivationReason = reason;
            }
            else if (electricallyEnergized)
            {
                LastDeactivationReason = "";
            }

            if (isCoilElectricallyEnergized == electricallyEnergized && lastBroadcastEnergized == IsEnergized)
                return;

            isCoilElectricallyEnergized = electricallyEnergized;
            SyncVisuals(instant: false);
        }

        public void SetManualOverride(bool held)
        {
            if (manualOverrideHeld == held) return;
            manualOverrideHeld = held;
            SyncVisuals(instant: false);
        }

        public void ToggleManualOverride()
        {
            SetManualOverride(!manualOverrideHeld);
        }

        /// <summary>
        /// Authoritative UI button helper:
        /// - If not energized: holds manual override ON.
        /// - If manual override is ON: releases it.
        /// - If electrically energized via A1/A2: logs reason (cannot force-off a live coil without cutting A1/A2).
        /// </summary>
        public void ToggleAuthoritative()
        {
            if (manualOverrideHeld)
            {
                SetManualOverride(false);
            }
            else if (!isCoilElectricallyEnergized)
            {
                SetManualOverride(true);
            }
            else
            {
                // Coil is electrically powered; release override flag (if any) and stay honest to circuit state
                manualOverrideHeld = false;
                SyncVisuals(instant: false);
            }
        }

        // Kept for backwards compatibility with older callers
        public void Energize() => SetManualOverride(true);
        public void Release() => SetManualOverride(false);
        public void Toggle() => ToggleManualOverride();

        private void SyncVisuals(bool instant)
        {
            bool active = IsEnergized;
            targetY = active ? energizedY : releasedY;

            if (instant)
            {
                isMoving = false;
                currentY = targetY;
                ApplyArmaturePosition(currentY);
            }
            else
            {
                isMoving = true;
            }

            if (plungerController != null)
            {
                plungerController.SetPressed(active);
            }

            if (lastBroadcastEnergized != active)
            {
                lastBroadcastEnergized = active;
                PlaySolenoidSound(active);
                OnCoilStateChanged?.Invoke(active);
            }
        }

        private void ApplyArmaturePosition(float y)
        {
            // When ContactorPlungerController is active on CJX2S-090018, it owns localPosition animation.
            if (plungerController != null) return;
            if (armatureTransform != null)
            {
                armatureTransform.localPosition = new Vector3(initialLocalX, y, initialLocalZ);
            }
        }

        /// <summary>
        /// Appends all currently conductive contact pairs (A <-> B) for circuit simulation.
        /// </summary>
        public void GetConductivePairs(List<(TerminalPoint a, TerminalPoint b)> pairs)
        {
            if (IsEnergized)
            {
                if (termIn1 != null && termOut1 != null) pairs.Add((termIn1, termOut1));
                if (termIn2 != null && termOut2 != null) pairs.Add((termIn2, termOut2));
                if (termIn3 != null && termOut3 != null) pairs.Add((termIn3, termOut3));
                if (termNoU != null && termNoD != null) pairs.Add((termNoU, termNoD));
            }
            else
            {
                if (termNcU != null && termNcD != null) pairs.Add((termNcU, termNcD));
            }
        }

        public void DiscoverContactorTerminals()
        {
            float worldSnapRadius = 0.04f;
            Transform t1 = FindDeepChild(transform, "term_in_1");
            Transform t2 = FindDeepChild(transform, "term_in_2");
            if (t1 != null && t2 != null)
            {
                float spacing = Vector3.Distance(t1.position, t2.position);
                if (spacing > 0.005f)
                {
                    worldSnapRadius = Mathf.Clamp(spacing * 0.42f, 0.015f, 0.25f);
                }
            }

            termIn1  = SetupTerminal("term_in_1",  0, TerminalType.Input,  "CONT IN L1", worldSnapRadius);
            termIn2  = SetupTerminal("term_in_2",  1, TerminalType.Input,  "CONT IN L2", worldSnapRadius);
            termIn3  = SetupTerminal("term_in_3",  2, TerminalType.Input,  "CONT IN L3", worldSnapRadius);
            termOut1 = SetupTerminal("term_out_1", 0, TerminalType.Output, "CONT OUT L1", worldSnapRadius);
            termOut2 = SetupTerminal("term_out_2", 1, TerminalType.Output, "CONT OUT L2", worldSnapRadius);
            termOut3 = SetupTerminal("term_out_3", 2, TerminalType.Output, "CONT OUT L3", worldSnapRadius);

            termA1   = SetupTerminal("term_in_A1", 3, TerminalType.Input,  "COIL A1", worldSnapRadius);
            termA2   = SetupTerminal("term_in_A2", 4, TerminalType.Input,  "COIL A2", worldSnapRadius);

            termNoU  = SetupTerminal("term_no_u",  5, TerminalType.Input,  "NO 13", worldSnapRadius);
            termNoD  = SetupTerminal("term_no_d",  5, TerminalType.Output, "NO 14", worldSnapRadius);
            termNcU  = SetupTerminal("term_nc_u",  6, TerminalType.Input,  "NC 21", worldSnapRadius);
            termNcD  = SetupTerminal("term_nc_d",  6, TerminalType.Output, "NC 22", worldSnapRadius);
        }

        private TerminalPoint SetupTerminal(string nodeName, int poleIndex, TerminalType type, string label, float snapRadius)
        {
            Transform t = FindDeepChild(transform, nodeName);
            if (t == null) return null;

            TerminalPoint tp = t.GetComponent<TerminalPoint>();
            if (tp == null) tp = t.gameObject.AddComponent<TerminalPoint>();
            tp.Initialize(this, TerminalDeviceType.Contactor, poleIndex, type, label, snapRadius, 4);
            return tp;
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

        private void PlaySolenoidSound(bool energized)
        {
            if (audioSource == null) return;
            audioSource.pitch = energized ? 1.0f : 0.85f;
            audioSource.PlayOneShot(GetContactorClickClip(energized));
        }

        private static AudioClip contactorClackClip;
        private static AudioClip contactorReleaseClip;

        private AudioClip GetContactorClickClip(bool energized)
        {
            if (energized)
            {
                if (contactorClackClip == null)
                    contactorClackClip = CreateSyntheticAudioClip("ContactorPullInClack", 180, 0.09f, 0.9f);
                return contactorClackClip;
            }
            else
            {
                if (contactorReleaseClip == null)
                    contactorReleaseClip = CreateSyntheticAudioClip("ContactorReleaseSnap", 280, 0.06f, 0.6f);
                return contactorReleaseClip;
            }
        }

        private static AudioClip CreateSyntheticAudioClip(string clipName, float freq, float duration, float strength)
        {
            int sampleRate = 44100;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float envelope = Mathf.Exp(-t * 40.0f);
                samples[i] = Mathf.Sin(2 * Mathf.PI * freq * t) * envelope * strength;
                samples[i] += (UnityEngine.Random.value * 2f - 1f) * envelope * 0.4f * strength;
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
