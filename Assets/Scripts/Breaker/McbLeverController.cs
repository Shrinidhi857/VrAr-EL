using System;
using UnityEngine;

namespace Electrode.Breaker
{
    /// <summary>
    /// Controls the physical lever rotation on 3_pole_mcb_final's mcb_pivot child transform.
    /// ON (Closed): localEulerAngles = (5.537, 0, 0)
    /// OFF / Tripped (Open): localEulerAngles = (-81.706, 0, 0)
    /// Preserves localPosition untouched and rotates smoothly with Mathf.MoveTowardsAngle.
    /// </summary>
    [DisallowMultipleComponent]
    public class McbLeverController : MonoBehaviour
    {
        [Header("Pivot Configuration")]
        [SerializeField] private Transform pivotTransform;
        [SerializeField] private float onAngleX = 5.537f;
        [SerializeField] private float offAngleX = -81.706f;
        [SerializeField] private float rotateSpeed = 360f;
        [SerializeField] private bool snapOnAwake = false;

        public bool IsOn { get; private set; }
        public bool IsTripped { get; private set; }
        public Transform PivotTransform => pivotTransform;

        public event Action<bool, bool> OnStateChanged;

        private float currentAngleX;
        private float targetAngleX;

        private void Awake()
        {
            if (pivotTransform == null)
            {
                pivotTransform = FindDeepChild(transform, "mcb_pivot");
            }

            if (pivotTransform != null)
            {
                EnsurePivotCollider();
                if (snapOnAwake)
                {
                    currentAngleX = offAngleX;
                    ApplyAngle(currentAngleX);
                }
                else
                {
                    currentAngleX = pivotTransform.localEulerAngles.x;
                }
            }
            else
            {
                currentAngleX = offAngleX;
            }

            IsOn = false;
            IsTripped = false;
            targetAngleX = offAngleX;
        }

        private void Update()
        {
            if (pivotTransform == null) return;

            if (!Mathf.Approximately(Mathf.DeltaAngle(currentAngleX, targetAngleX), 0f))
            {
                currentAngleX = Mathf.MoveTowardsAngle(currentAngleX, targetAngleX, rotateSpeed * Time.deltaTime);
                ApplyAngle(currentAngleX);
            }
        }

        public void TurnOn() => SetState(true, false);
        public void TurnOff() => SetState(false, false);
        public void Trip() => SetState(false, true);

        public void Toggle()
        {
            if (IsOn && !IsTripped)
                TurnOff();
            else
                TurnOn();
        }

        public void SetState(bool on, bool tripped = false)
        {
            bool effectiveOn = on && !tripped;
            bool changed = (IsOn != effectiveOn) || (IsTripped != tripped);

            IsOn = effectiveOn;
            IsTripped = tripped;
            targetAngleX = IsOn ? onAngleX : offAngleX;

            if (changed)
            {
                OnStateChanged?.Invoke(IsOn, IsTripped);
            }
        }

        private void ApplyAngle(float xAngle)
        {
            if (pivotTransform == null) return;
            pivotTransform.localEulerAngles = new Vector3(xAngle, 0f, 0f);
        }

        private void EnsurePivotCollider()
        {
            if (pivotTransform == null || pivotTransform.GetComponent<Collider>() != null) return;

            BoxCollider bc = pivotTransform.gameObject.AddComponent<BoxCollider>();
            Renderer rend = pivotTransform.GetComponentInChildren<Renderer>();
            if (rend != null)
            {
                Bounds b = rend.bounds;
                bc.center = pivotTransform.InverseTransformPoint(b.center);
                Vector3 lossy = pivotTransform.lossyScale;
                bc.size = new Vector3(
                    Mathf.Abs(b.size.x / Mathf.Max(0.0001f, Mathf.Abs(lossy.x))),
                    Mathf.Abs(b.size.y / Mathf.Max(0.0001f, Mathf.Abs(lossy.y))),
                    Mathf.Abs(b.size.z / Mathf.Max(0.0001f, Mathf.Abs(lossy.z)))
                );
            }
            else
            {
                bc.size = new Vector3(0.12f, 0.08f, 0.1f);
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
