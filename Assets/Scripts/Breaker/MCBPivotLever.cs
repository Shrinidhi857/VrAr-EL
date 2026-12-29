using System;
using UnityEngine;
using UnityEngine.Events;

namespace Electrode.Breaker
{
    public enum BreakerState
    {
        Off,
        On,
        Tripped
    }

    public enum RotationAxis
    {
        X,
        Y,
        Z
    }

    /// <summary>
    /// Controls the physical lever/pivot (mcb_pivot) of the 3-pole/4-pole MCB.
    /// Supports exact angle rotation between -70 deg (OFF) and -160 deg (ON),
    /// smooth transitions, trip mechanism (-115 deg), click/drag manipulation, and event reporting.
    /// </summary>
    [SelectionBase]
    public class MCBPivotLever : MonoBehaviour
    {
        [Header("Pivot Configuration")]
        [SerializeField] private Transform pivotTransform;
        [SerializeField] private RotationAxis rotationAxis = RotationAxis.X;
        [SerializeField] private bool invertAxis = false;

        [Header("Angle Limits (Degrees)")]
        [SerializeField] private float offAngle = -70.0f;
        [SerializeField] private float onAngle = -160.0f;
        [SerializeField] private float tripAngle = -115.0f;

        [Header("Motion Settings")]
        [SerializeField] private float transitionSpeed = 350.0f;
        [SerializeField] private AudioSource audioSource;

        [Header("State")]
        [SerializeField] private BreakerState currentState = BreakerState.Off;
        [SerializeField] private float currentAngle = -70.0f;

        [Header("Events")]
        public UnityEvent<BreakerState> OnStateChanged = new UnityEvent<BreakerState>();
        public UnityEvent<float, float> OnAngleChanged = new UnityEvent<float, float>();

        private float targetAngle = -70.0f;
        private bool isAnimating = false;
        private bool isDragging = false;
        private Vector3 dragStartHit;
        private float dragStartAngle;
        private float baseEulerX = 0f;
        private float baseEulerY = 0f;
        private float baseEulerZ = 0f;
        private bool initialized = false;

        public Transform PivotTransform => pivotTransform;
        public float OffAngle => offAngle;
        public float OnAngle => onAngle;
        public float TripAngle => tripAngle;
        public float CurrentAngle => currentAngle;
        public BreakerState CurrentState => currentState;
        public bool IsOn => currentState == BreakerState.On;
        public bool IsTripped => currentState == BreakerState.Tripped;

        public void Configure(Transform pivot, float on = -160.0f, float off = -70.0f, float trip = -115.0f, RotationAxis axis = RotationAxis.X)
        {
            pivotTransform = pivot;
            onAngle = on;
            offAngle = off;
            tripAngle = trip;
            rotationAxis = axis;

            if (pivotTransform != null)
            {
                Vector3 euler = pivotTransform.localEulerAngles;
                baseEulerX = euler.x;
                baseEulerY = euler.y;
                baseEulerZ = euler.z;
                EnsurePivotCollider();
            }

            initialized = true;
            currentAngle = offAngle;
            targetAngle = offAngle;
            ApplyAngle(currentAngle);
        }

        private void Awake()
        {
            InitIfNeeded();
        }

        private void InitIfNeeded()
        {
            if (initialized) return;
            initialized = true;

            if (pivotTransform == null)
            {
                pivotTransform = FindDeepChild(transform, "mcb_pivot");
                if (pivotTransform == null) pivotTransform = transform;
            }

            if (pivotTransform != null)
            {
                Vector3 euler = pivotTransform.localEulerAngles;
                baseEulerX = euler.x;
                baseEulerY = euler.y;
                baseEulerZ = euler.z;
                EnsurePivotCollider();
            }

            currentAngle = offAngle;
            targetAngle = offAngle;
            ApplyAngle(currentAngle);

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

        private void EnsurePivotCollider()
        {
            if (pivotTransform == null) return;
            if (pivotTransform.GetComponent<Collider>() == null)
            {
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

        private void Start()
        {
            SetStateInstant(currentState);
        }

        private void Update()
        {
            if (isAnimating)
            {
                currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, transitionSpeed * Time.deltaTime);
                ApplyAngle(currentAngle);

                float normalized = Mathf.InverseLerp(offAngle, onAngle, currentAngle);
                OnAngleChanged?.Invoke(currentAngle, normalized);

                if (Mathf.Approximately(currentAngle, targetAngle))
                {
                    currentAngle = targetAngle;
                    ApplyAngle(currentAngle);
                    isAnimating = false;
                }
            }
        }

        public void TurnOn() => SetTargetState(BreakerState.On, onAngle);
        public void TurnOff() => SetTargetState(BreakerState.Off, offAngle);
        public void Trip() => SetTargetState(BreakerState.Tripped, tripAngle);

        public void Toggle()
        {
            if (currentState == BreakerState.On)
                TurnOff();
            else
                TurnOn();
        }

        private void SetTargetState(BreakerState newState, float angle)
        {
            targetAngle = angle;
            isAnimating = true;

            if (currentState != newState)
            {
                currentState = newState;
                PlaySoundEffect(newState);
                OnStateChanged?.Invoke(currentState);
            }
        }

        public void SetStateInstant(BreakerState state)
        {
            currentState = state;
            isAnimating = false;
            currentAngle = state switch
            {
                BreakerState.On => onAngle,
                BreakerState.Tripped => tripAngle,
                _ => offAngle
            };
            targetAngle = currentAngle;
            ApplyAngle(currentAngle);

            float normalized = Mathf.InverseLerp(offAngle, onAngle, currentAngle);
            OnAngleChanged?.Invoke(currentAngle, normalized);
            OnStateChanged?.Invoke(currentState);
        }

        public void SetAngleManual(float angle)
        {
            float min = Mathf.Min(offAngle, onAngle);
            float max = Mathf.Max(offAngle, onAngle);
            currentAngle = Mathf.Clamp(angle, min, max);
            isAnimating = false;
            ApplyAngle(currentAngle);

            float normalized = Mathf.InverseLerp(offAngle, onAngle, currentAngle);
            OnAngleChanged?.Invoke(currentAngle, normalized);

            BreakerState resolvedState = currentState;
            if (Mathf.Abs(currentAngle - onAngle) < 5.0f) resolvedState = BreakerState.On;
            else if (Mathf.Abs(currentAngle - offAngle) < 5.0f) resolvedState = BreakerState.Off;
            else if (Mathf.Abs(currentAngle - tripAngle) < 10.0f) resolvedState = BreakerState.Tripped;

            if (resolvedState != currentState)
            {
                currentState = resolvedState;
                OnStateChanged?.Invoke(currentState);
            }
        }

        private void ApplyAngle(float angle)
        {
            if (pivotTransform == null) return;

            float actualAngle = invertAxis ? -angle : angle;
            switch (rotationAxis)
            {
                case RotationAxis.X:
                    pivotTransform.localRotation = Quaternion.Euler(actualAngle, baseEulerY, baseEulerZ);
                    break;
                case RotationAxis.Y:
                    pivotTransform.localRotation = Quaternion.Euler(baseEulerX, actualAngle, baseEulerZ);
                    break;
                case RotationAxis.Z:
                    pivotTransform.localRotation = Quaternion.Euler(baseEulerX, baseEulerY, actualAngle);
                    break;
            }
        }

        private void PlaySoundEffect(BreakerState state)
        {
            if (audioSource == null) return;
            audioSource.pitch = state switch
            {
                BreakerState.On => 1.2f,
                BreakerState.Off => 0.9f,
                BreakerState.Tripped => 1.5f,
                _ => 1.0f
            };
            audioSource.PlayOneShot(GetDefaultClickClip(state));
        }

        private static AudioClip defaultClickClip;
        private static AudioClip defaultTripClip;

        private AudioClip GetDefaultClickClip(BreakerState state)
        {
            if (state == BreakerState.Tripped)
            {
                if (defaultTripClip == null)
                    defaultTripClip = CreateSyntheticAudioClip("TripSnap", 220, 0.12f);
                return defaultTripClip;
            }

            if (defaultClickClip == null)
                defaultClickClip = CreateSyntheticAudioClip("ClickSnap", 380, 0.08f);
            return defaultClickClip;
        }

        private static AudioClip CreateSyntheticAudioClip(string clipName, float freq, float duration)
        {
            int sampleRate = 44100;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float envelope = Mathf.Exp(-t * 35.0f);
                samples[i] = Mathf.Sin(2 * Mathf.PI * freq * t) * envelope * 0.8f;
                samples[i] += (UnityEngine.Random.value * 2f - 1f) * envelope * 0.3f;
            }

            AudioClip clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        #region Drag Interaction
        public void StartDragging(Vector3 worldPoint)
        {
            isDragging = true;
            isAnimating = false;
            dragStartHit = worldPoint;
            dragStartAngle = currentAngle;
        }

        public void DragLever(Vector3 currentWorldPoint)
        {
            if (!isDragging) return;
            Vector3 delta = currentWorldPoint - dragStartHit;
            float dragDistance = Vector3.Dot(delta, transform.up);
            float sign = (onAngle > offAngle) ? 1.0f : -1.0f;
            float angleDelta = dragDistance * 300.0f * sign;
            SetAngleManual(dragStartAngle + angleDelta);
        }

        public void EndDragging()
        {
            if (!isDragging) return;
            isDragging = false;

            float distToOn = Mathf.Abs(currentAngle - onAngle);
            float distToOff = Mathf.Abs(currentAngle - offAngle);
            float distToTrip = Mathf.Abs(currentAngle - tripAngle);

            if (distToOn < distToOff && distToOn < distToTrip) TurnOn();
            else if (distToTrip < distToOff) Trip();
            else TurnOff();
        }
        #endregion
    }
}
