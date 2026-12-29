using System;
using UnityEngine;

namespace Electrode.Breaker
{
    /// <summary>
    /// Controls smooth localPosition animation for CJX2S-090018 inside 3_pole_contact.
    /// Released (Open): (0.045, -0.0759, -0.0107)
    /// Pressed (Closed): (0.045, -0.0816, -0.0101)
    /// Never overwrites localRotation or localScale.
    /// </summary>
    [DisallowMultipleComponent]
    public class ContactorPlungerController : MonoBehaviour
    {
        [Header("Local Position States")]
        [SerializeField] private Vector3 releasedLocalPosition = new Vector3(0.045f, -0.0759f, -0.0107f);
        [SerializeField] private Vector3 pressedLocalPosition = new Vector3(0.045f, -0.0816f, -0.0101f);

        [Header("Animation & Safety")]
        [SerializeField] private float moveSpeed = 0.08f;
        [SerializeField] private float debugClampRadius = 0.05f;

        public bool IsPressed { get; private set; }
        public Vector3 ReleasedLocalPosition => releasedLocalPosition;
        public Vector3 PressedLocalPosition => pressedLocalPosition;

        public event Action<bool> OnPressedStateChanged;

        private Vector3 targetLocalPos;

        private void Awake()
        {
            IsPressed = false;
            targetLocalPos = ClampToHousing(releasedLocalPosition);
            transform.localPosition = targetLocalPos;
        }

        private void Update()
        {
            Vector3 clampedTarget = ClampToHousing(targetLocalPos);
            if ((transform.localPosition - clampedTarget).sqrMagnitude > 1e-10f)
            {
                Vector3 next = Vector3.MoveTowards(transform.localPosition, clampedTarget, moveSpeed * Time.deltaTime);
                transform.localPosition = ClampToHousing(next);
            }
        }

        public void TurnOn() => SetPressed(true);
        public void TurnOff() => SetPressed(false);
        public void Toggle() => SetPressed(!IsPressed);

        public void SetPressed(bool pressed)
        {
            Vector3 nextTarget = ClampToHousing(pressed ? pressedLocalPosition : releasedLocalPosition);
            if (IsPressed == pressed && (targetLocalPos - nextTarget).sqrMagnitude < 1e-10f)
                return;

            IsPressed = pressed;
            targetLocalPos = nextTarget;
            OnPressedStateChanged?.Invoke(IsPressed);
        }

        private Vector3 ClampToHousing(Vector3 candidate)
        {
            if (debugClampRadius <= 0f) return candidate;
            Vector3 offset = candidate - releasedLocalPosition;
            if (offset.magnitude > debugClampRadius)
            {
                return releasedLocalPosition + offset.normalized * debugClampRadius;
            }
            return candidate;
        }

        [ContextMenu("Capture Current As Released")]
        private void CaptureCurrentAsReleased()
        {
            releasedLocalPosition = transform.localPosition;
        }

        [ContextMenu("Capture Current As Pressed")]
        private void CaptureCurrentAsPressed()
        {
            pressedLocalPosition = transform.localPosition;
        }
    }
}
