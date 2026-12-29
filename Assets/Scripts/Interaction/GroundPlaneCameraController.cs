using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Electrode.Interaction
{
    /// <summary>
    /// Moves the Main Camera using keyboard keys:
    /// - W/S or Up/Down: Move forward/backward within the ground plane (XZ)
    /// - A/D or Left/Right: Strafe left/right within the ground plane (XZ)
    /// - E / Space / PageUp: Move vertically UP
    /// - Q / LeftCtrl / C / PageDown: Move vertically DOWN
    /// - Hold Shift: Sprint/fast movement
    /// - Hold Right Mouse Button + Move Mouse: Look around
    /// Movement is clamped horizontally within the ground plane's bounds and vertically above the ground.
    /// </summary>
    public class GroundPlaneCameraController : MonoBehaviour
    {
        [Header("Movement Settings")]
        [SerializeField] private float moveSpeed = 12.0f;
        [SerializeField] private float verticalSpeed = 8.0f;
        [SerializeField] private float sprintMultiplier = 2.2f;
        [SerializeField] private float lookSensitivity = 0.18f;

        [Header("Ground Plane Bounds")]
        [SerializeField] private Transform groundTransform;
        [SerializeField] private float edgePadding = 0.5f;
        [SerializeField] private float minHeightAboveGround = 0.5f;
        [SerializeField] private float maxHeightAboveGround = 80.0f;

        private Bounds groundBounds;
        private bool hasGroundBounds = false;
        private float yaw;
        private float pitch;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private float initialFov = 60f;
        private bool isResetting = false;
        private Camera cam;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            CacheInitialPose();
            DetectGroundBounds();
        }

        private void Start()
        {
            CacheInitialPose();
            DetectGroundBounds();
        }

        private void CacheInitialPose()
        {
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            if (cam != null) initialFov = cam.fieldOfView;

            Vector3 euler = transform.eulerAngles;
            yaw = euler.y;
            pitch = euler.x;
            if (pitch > 180f) pitch -= 360f;
        }

        public void ResetCamera()
        {
            isResetting = true;
        }

        public void DetectGroundBounds()
        {
            if (groundTransform == null)
            {
                GameObject groundObj = GameObject.Find("ground") ?? GameObject.Find("Ground") ?? GameObject.Find("Plane");
                if (groundObj != null)
                {
                    groundTransform = groundObj.transform;
                }
            }

            if (groundTransform != null)
            {
                Renderer rend = groundTransform.GetComponentInChildren<Renderer>();
                if (rend != null)
                {
                    groundBounds = rend.bounds;
                    hasGroundBounds = true;
                    return;
                }

                Collider col = groundTransform.GetComponentInChildren<Collider>();
                if (col != null)
                {
                    groundBounds = col.bounds;
                    hasGroundBounds = true;
                    return;
                }
            }

            hasGroundBounds = false;
        }

        private void Update()
        {
            HandleResetHotkey();
            if (isResetting)
            {
                transform.position = Vector3.Lerp(transform.position, initialPosition, Time.deltaTime * 8f);
                transform.rotation = Quaternion.Slerp(transform.rotation, initialRotation, Time.deltaTime * 8f);
                if (cam != null) cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, initialFov, Time.deltaTime * 8f);

                if (Vector3.Distance(transform.position, initialPosition) < 0.02f &&
                    Quaternion.Angle(transform.rotation, initialRotation) < 0.2f)
                {
                    transform.position = initialPosition;
                    transform.rotation = initialRotation;
                    if (cam != null) cam.fieldOfView = initialFov;
                    Vector3 euler = transform.eulerAngles;
                    yaw = euler.y;
                    pitch = euler.x;
                    if (pitch > 180f) pitch -= 360f;
                    isResetting = false;
                }
                return;
            }

            HandleMouseLook();
            HandleKeyboardMovement();
        }

        private void HandleResetHotkey()
        {
            bool resetPressed = false;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null) resetPressed = Keyboard.current.homeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            resetPressed = Input.GetKeyDown(KeyCode.Home);
#endif
            if (resetPressed) ResetCamera();
        }

        private void HandleMouseLook()
        {
            bool rightHeld = false;
            Vector2 mouseDelta = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                rightHeld = Mouse.current.rightButton.isPressed;
                mouseDelta = Mouse.current.delta.ReadValue();
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            rightHeld = Input.GetMouseButton(1);
            mouseDelta = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f;
#endif

            if (!rightHeld) return;

            yaw += mouseDelta.x * lookSensitivity;
            pitch -= mouseDelta.y * lookSensitivity;
            pitch = Mathf.Clamp(pitch, -85f, 85f);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        private void HandleKeyboardMovement()
        {
            float forwardInput = 0f;
            float rightInput = 0f;
            float verticalInput = 0f;
            bool sprint = false;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                var kb = Keyboard.current;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) forwardInput += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) forwardInput -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) rightInput += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) rightInput -= 1f;

                if (kb.eKey.isPressed || kb.spaceKey.isPressed || kb.pageUpKey.isPressed) verticalInput += 1f;
                if (kb.qKey.isPressed || kb.leftCtrlKey.isPressed || kb.cKey.isPressed || kb.pageDownKey.isPressed) verticalInput -= 1f;

                sprint = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) forwardInput += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) forwardInput -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) rightInput += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) rightInput -= 1f;

            if (Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.PageUp)) verticalInput += 1f;
            if (Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C) || Input.GetKey(KeyCode.PageDown)) verticalInput -= 1f;

            sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif

            if (Mathf.Approximately(forwardInput, 0f) &&
                Mathf.Approximately(rightInput, 0f) &&
                Mathf.Approximately(verticalInput, 0f))
            {
                return;
            }

            float mult = sprint ? sprintMultiplier : 1f;

            // Flatten camera forward/right onto the horizontal ground plane (XZ)
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 flatRight = transform.right;
            flatRight.y = 0f;
            if (flatRight.sqrMagnitude < 0.0001f) flatRight = Vector3.right;
            flatRight.Normalize();

            Vector3 horizontalMove = (flatForward * forwardInput + flatRight * rightInput);
            if (horizontalMove.sqrMagnitude > 1f) horizontalMove.Normalize();

            Vector3 newPos = transform.position
                + horizontalMove * (moveSpeed * mult * Time.deltaTime)
                + Vector3.up * (verticalInput * verticalSpeed * mult * Time.deltaTime);

            // Clamp within the ground plane bounds
            if (hasGroundBounds)
            {
                float minX = groundBounds.min.x + edgePadding;
                float maxX = groundBounds.max.x - edgePadding;
                float minZ = groundBounds.min.z + edgePadding;
                float maxZ = groundBounds.max.z - edgePadding;

                if (minX <= maxX) newPos.x = Mathf.Clamp(newPos.x, minX, maxX);
                if (minZ <= maxZ) newPos.z = Mathf.Clamp(newPos.z, minZ, maxZ);

                float groundY = groundBounds.max.y;
                newPos.y = Mathf.Clamp(newPos.y, groundY + minHeightAboveGround, groundY + maxHeightAboveGround);
            }
            else
            {
                newPos.y = Mathf.Clamp(newPos.y, minHeightAboveGround, maxHeightAboveGround);
            }

            transform.position = newPos;
        }
    }
}
