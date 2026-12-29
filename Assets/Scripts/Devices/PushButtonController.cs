using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Electrode.Wiring;
using Electrode.Wiring.Core;

namespace Electrode.Devices
{
    public enum PushButtonMode
    {
        Momentary,
        Latching
    }

    /// <summary>
    /// Controls industrial push buttons (push_button_red / push_button_green):
    /// - Supports Momentary and Latching modes, plus NO (Start) / NC (Stop) contact logic
    /// - Animates capTransform (Cylinder) smoothly via localPosition without touching localScale
    /// - Registers term_in_1 and term_out_1 as TerminalPoint + TerminalAnchor
    /// </summary>
    [SelectionBase]
    public class PushButtonController : MonoBehaviour
    {
        [Header("Button Behavior")]
        [SerializeField] private PushButtonMode mode = PushButtonMode.Momentary;
        [SerializeField] private bool isNormallyClosed = false;

        [Header("Cap Animation (Cylinder)")]
        [SerializeField] private Transform capTransform;
        [SerializeField] private Vector3 releasedLocalPosition = new Vector3(3e-05f, -0.00528f, -1e-05f);
        [SerializeField] private Vector3 pressedLocalPosition = new Vector3(-9e-05f, -0.00457f, -1e-05f);
        [SerializeField] private bool useCustomPressOffset = false;
        [SerializeField] private Vector3 pressLocalOffset = new Vector3(-0.00012f, 0.00071f, 0f);
        [SerializeField] private float lerpSpeed = 18f;

        [Header("Terminals")]
        [SerializeField] private TerminalPoint termIn;
        [SerializeField] private TerminalPoint termOut;

        public bool IsPressed { get; private set; }
        public bool IsContactClosed => isNormallyClosed ? !IsPressed : IsPressed;
        public bool IsNormallyClosed
        {
            get => isNormallyClosed;
            set
            {
                if (isNormallyClosed == value) return;
                isNormallyClosed = value;
                OnContactStateChanged?.Invoke(IsContactClosed);
            }
        }
        public PushButtonMode Mode
        {
            get => mode;
            set => mode = value;
        }
        public Transform CapTransform => capTransform;
        public TerminalPoint TermIn => termIn;
        public TerminalPoint TermOut => termOut;

        public event Action<bool> OnContactStateChanged;

        private Coroutine pulseCoroutine;

        private void Reset()
        {
            AutoAssignDefaultsByName();
        }

        private void Awake()
        {
            AutoAssignDefaultsByName();
            DiscoverCapAndTerminals();

            IsPressed = false;
            if (capTransform != null)
            {
                capTransform.localPosition = releasedLocalPosition;
            }
        }

        private void Start()
        {
            DiscoverCapAndTerminals();
            OnContactStateChanged?.Invoke(IsContactClosed);
        }

        private void Update()
        {
            if (capTransform == null) return;

            Vector3 targetPressed = useCustomPressOffset
                ? (releasedLocalPosition + pressLocalOffset)
                : pressedLocalPosition;

            Vector3 target = IsPressed ? targetPressed : releasedLocalPosition;
            if ((capTransform.localPosition - target).sqrMagnitude > 1e-10f)
            {
                capTransform.localPosition = Vector3.Lerp(capTransform.localPosition, target, Time.deltaTime * lerpSpeed);
            }
        }

        private void AutoAssignDefaultsByName()
        {
            string lower = gameObject.name.ToLowerInvariant();
            if (lower.Contains("red") || lower.Contains("stop"))
            {
                isNormallyClosed = true;
            }
            else if (lower.Contains("green") || lower.Contains("start"))
            {
                isNormallyClosed = false;
            }
        }

        public void DiscoverCapAndTerminals()
        {
            if (capTransform == null)
            {
                capTransform = FindDeepChild(transform, "Cylinder");
            }

            if (capTransform != null && capTransform.GetComponent<Collider>() == null)
            {
                CapsuleCollider cc = capTransform.gameObject.AddComponent<CapsuleCollider>();
                cc.isTrigger = false;
            }

            float worldSnapRadius = 0.05f;
            Transform tIn = FindDeepChild(transform, "term_in_1");
            Transform tOut = FindDeepChild(transform, "term_out_1");

            if (tIn != null && tOut != null)
            {
                float spacing = Vector3.Distance(tIn.position, tOut.position);
                if (spacing > 0.005f)
                {
                    worldSnapRadius = Mathf.Clamp(spacing * 0.42f, 0.015f, 0.20f);
                }
            }

            termIn = SetupTerminal(tIn, 0, TerminalType.Input, "PB IN", worldSnapRadius);
            termOut = SetupTerminal(tOut, 0, TerminalType.Output, "PB OUT", worldSnapRadius);
        }

        private TerminalPoint SetupTerminal(Transform t, int poleIndex, TerminalType type, string label, float snapRadius)
        {
            if (t == null) return null;

            TerminalPoint tp = t.GetComponent<TerminalPoint>();
            if (tp == null) tp = t.gameObject.AddComponent<TerminalPoint>();
            tp.Initialize(this, TerminalDeviceType.Generic, poleIndex, type, label, snapRadius, 4);

            TerminalAnchor anchor = t.GetComponent<TerminalAnchor>() ?? t.gameObject.AddComponent<TerminalAnchor>();
            anchor.SyncFromTerminalPoint();
            return tp;
        }

        public void PressDown()
        {
            if (pulseCoroutine != null)
            {
                StopCoroutine(pulseCoroutine);
                pulseCoroutine = null;
            }

            if (mode == PushButtonMode.Latching)
            {
                SetPressedState(!IsPressed);
            }
            else
            {
                SetPressedState(true);
            }
        }

        public void ReleaseUp()
        {
            if (mode == PushButtonMode.Momentary)
            {
                SetPressedState(false);
            }
        }

        public void PulsePress(float duration = 0.25f)
        {
            if (pulseCoroutine != null) StopCoroutine(pulseCoroutine);
            pulseCoroutine = StartCoroutine(PulseRoutine(Mathf.Max(0.05f, duration)));
        }

        public void SetLatched(bool state)
        {
            mode = PushButtonMode.Latching;
            SetPressedState(state);
        }

        private IEnumerator PulseRoutine(float duration)
        {
            SetPressedState(true);
            yield return new WaitForSeconds(duration);
            SetPressedState(false);
            pulseCoroutine = null;
        }

        private void SetPressedState(bool pressed)
        {
            if (IsPressed == pressed) return;
            IsPressed = pressed;
            OnContactStateChanged?.Invoke(IsContactClosed);
        }

        public void GetConductivePairs(List<(TerminalPoint a, TerminalPoint b)> pairs)
        {
            if (IsContactClosed && termIn != null && termOut != null)
            {
                pairs.Add((termIn, termOut));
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
