using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.XR;

public class MagicWindowCamera : MonoBehaviour
{
    /// <summary>
    /// 供 DynamicVirtualJoystick 查詢目前正被視角轉動鎖定的手指 ID，避免雙指互相搶奪
    /// </summary>
    public static int ActiveLookTouchId { get; private set; } = -1;

    [Header("VR 層級參考（留空會自動抓取父物件 CameraPivot）")]
    [Tooltip("Main Camera 的父物件，負責承接右搖桿、方向鍵、觸控與滑鼠旋轉")]
    public Transform cameraPivot;

    [Header("輸入綁定")]
    public InputActionReference recenterAction;
    public InputActionReference fineTuneAction;

    [Header("陀螺儀設定（觸屏偽 VR 與 VR 模式共用）")]
    [Tooltip("手機橫放方向補償：Landscape Left 設為 -90；Landscape Right 設為 90")]
    public float landscapeZOffset = -90f;
    [Tooltip("勾選後，VR 模式下強制優先使用手機硬體陀螺儀（若某些機型 XR 頭部追蹤異常可勾選此項）")]
    public bool forceHardwareGyroInVR = false;

    [Header("微調速度、滑鼠與觸控設定")]
    public float baseFineTuneSpeed = 150f;
    [Tooltip("電腦端滑鼠移動轉動視角的基礎靈敏度")]
    public float mouseLookSensitivity = 0.14f;
    public float touchSensitivity = 0.15f;
    [Tooltip("左側保留給移動搖桿的螢幕寬度比例（預設 0.45 = 左半邊 45% 區域專供移動，右側專供轉視角）")]
    [Range(0.2f, 0.6f)]
    public float leftJoystickScreenWidthRatio = 0.45f;
    public bool invertY = false;

    [Header("視角限制")]
    public float maxPitch = 80f;

    private float currentFineTuneSpeed;
    private float currentMouseSensitivity;
    private float currentTouchSensitivity;
    private float gyroSensitivity = 1.0f;
    private bool isVRMode = false;
    private bool isTouchEnabled = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;
    private int cursorLockedFrame = -1;

    private int activeLookTouchId = -1;
    private bool isMouseLookDragging = false;

    private Quaternion gyroCalibrationOffset = Quaternion.identity;
    private Quaternion lastAppliedGyroRotation = Quaternion.identity;
    private bool hasCalibratedInitialPose = false;
    private bool webPermissionRequested = false;

    private readonly List<XRInputSubsystem> xrInputSubsystems = new List<XRInputSubsystem>();

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void RequestWebDeviceOrientation();
#endif

    public static bool JustLockedCursorThisFrame { get; private set; } = false;

    void Start()
    {
        EnsureCameraRig();

        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        RefreshSettings();
    }

    public Transform EnsureCameraRig()
    {
        if (cameraPivot == null)
        {
            cameraPivot = transform.parent;
        }

        if (cameraPivot == null)
        {
            Debug.LogError("[MagicWindowCamera] 找不到父物件 CameraPivot！請確認 Main Camera 位於 CameraPivot 底下。");
        }

        return cameraPivot;
    }

    public void RefreshSettings()
    {
        EnsureCameraRig();

        float joySens = PlayerPrefs.GetFloat("JoystickSensitivity", 1.0f);
        currentFineTuneSpeed = baseFineTuneSpeed * joySens;
        currentMouseSensitivity = mouseLookSensitivity * joySens;
        currentTouchSensitivity = touchSensitivity * joySens;
        gyroSensitivity = PlayerPrefs.GetFloat("GyroSensitivity", 1.0f);

        bool prevVR = isVRMode;
        bool prevTouch = isTouchEnabled;

        isVRMode = PlayerPrefs.GetInt("VRMode", 0) == 1;
        isTouchEnabled = !isVRMode && (PlayerPrefs.GetInt("TouchEnabled", 0) == 1);

        ResetTouchLookState();

        if (isVRMode || isTouchEnabled)
        {
            EnsureGyroSensorsEnabled();

            if (!prevVR && !prevTouch)
            {
                hasCalibratedInitialPose = false;
            }
            Recenter();
        }
        else
        {
            hasCalibratedInitialPose = false;
            lastAppliedGyroRotation = Quaternion.identity;
            transform.localRotation = Quaternion.identity;
        }
    }

    private void ResetTouchLookState()
    {
        activeLookTouchId = -1;
        ActiveLookTouchId = -1;
        isMouseLookDragging = false;
    }

    private void OnRecenterPerformed(InputAction.CallbackContext ctx)
    {
        Recenter();
    }

    void OnEnable()
    {
        if (recenterAction != null && recenterAction.action != null)
        {
            recenterAction.action.Enable();
            recenterAction.action.performed += OnRecenterPerformed;
        }
        if (fineTuneAction != null && fineTuneAction.action != null)
        {
            fineTuneAction.action.Enable();
        }
    }

    void OnDisable()
    {
        if (recenterAction != null && recenterAction.action != null)
        {
            recenterAction.action.performed -= OnRecenterPerformed;
            recenterAction.action.Disable();
        }
        if (fineTuneAction != null && fineTuneAction.action != null)
        {
            fineTuneAction.action.Disable();
        }

        ResetTouchLookState();
        UnlockCursor();
    }

    void Update()
    {
        JustLockedCursorThisFrame = (Time.frameCount == cursorLockedFrame);

        if (Time.timeScale == 0f || cameraPivot == null)
        {
            ResetTouchLookState();
            UnlockCursor();
            return;
        }

        if (isVRMode || isTouchEnabled)
        {
            TryRequestWebGyroPermission();
            EnsureGyroSensorsEnabled();
            UpdateGyroscopeTracking();
        }

        if (DialogueManager.IsDialogueOpen)
        {
            ResetTouchLookState();
            if (!isVRMode && !isTouchEnabled && Cursor.lockState == CursorLockMode.Locked)
            {
                Cursor.visible = false;
            }
            return;
        }

        Vector2 finalInput = Vector2.zero;
        if (fineTuneAction != null && fineTuneAction.action != null)
        {
            finalInput = fineTuneAction.action.ReadValue<Vector2>();
        }

        if (finalInput.sqrMagnitude > 0.01f)
        {
            ApplyInputDelta(
                finalInput.x * currentFineTuneSpeed * Time.deltaTime,
                finalInput.y * currentFineTuneSpeed * Time.deltaTime
            );
        }

        if (isTouchEnabled)
        {
            UnlockCursor();
            HandleDirectTouch();
        }
        else if (!isVRMode)
        {
            ResetTouchLookState();
            HandlePCMouseLook();
        }

        cameraPivot.localRotation = Quaternion.Euler(joystickPitch, joystickYaw, 0f);
    }

    private void TryRequestWebGyroPermission()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (webPermissionRequested) return;

        bool hasUserTap = (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) ||
                          (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
        if (hasUserTap)
        {
            webPermissionRequested = true;
            try
            {
                RequestWebDeviceOrientation();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[MagicWindowCamera] 呼叫瀏覽器陀螺儀授權時發生例外: {e.Message}");
            }
        }
#endif
    }

    private void EnsureGyroSensorsEnabled()
    {
        if (AttitudeSensor.current != null && !AttitudeSensor.current.enabled)
        {
            InputSystem.EnableDevice(AttitudeSensor.current);
        }

        if (SystemInfo.supportsGyroscope && !UnityEngine.Input.gyro.enabled)
        {
            UnityEngine.Input.gyro.enabled = true;
        }
    }

    private bool TryReadValidDeviceAttitude(out Quaternion rawAttitude)
    {
        rawAttitude = Quaternion.identity;

        if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
        {
            Quaternion q = AttitudeSensor.current.attitude.ReadValue();
            if (IsNonZeroAttitude(q))
            {
                rawAttitude = q;
                return true;
            }
        }

        if (SystemInfo.supportsGyroscope && UnityEngine.Input.gyro.enabled)
        {
            Quaternion q = UnityEngine.Input.gyro.attitude;
            if (IsNonZeroAttitude(q))
            {
                rawAttitude = q;
                return true;
            }
        }

        return false;
    }

    private bool IsNonZeroAttitude(Quaternion q)
    {
        return (Mathf.Abs(q.x) + Mathf.Abs(q.y) + Mathf.Abs(q.z)) > 0.001f;
    }

    private bool IsNativeXRHeadTrackingDrivingCamera()
    {
        if (!isVRMode || forceHardwareGyroInVR) return false;

        xrInputSubsystems.Clear();
        SubsystemManager.GetSubsystems(xrInputSubsystems);
        bool anyXRRunning = false;
        for (int i = 0; i < xrInputSubsystems.Count; i++)
        {
            if (xrInputSubsystems[i] != null && xrInputSubsystems[i].running)
            {
                anyXRRunning = true;
                break;
            }
        }

        if (!anyXRRunning) return false;

        return Quaternion.Angle(transform.localRotation, lastAppliedGyroRotation) > 0.05f &&
               Quaternion.Angle(transform.localRotation, Quaternion.identity) > 0.05f;
    }

    private void UpdateGyroscopeTracking()
    {
        if (IsNativeXRHeadTrackingDrivingCamera())
            return;

        if (!TryReadValidDeviceAttitude(out Quaternion deviceAttitude))
            return;

        if (!hasCalibratedInitialPose)
        {
            hasCalibratedInitialPose = true;
            CalibrateGyroWithAttitude(deviceAttitude);
        }

        Quaternion orientedGyro = ConvertToUnityLandscapeRotation(deviceAttitude);
        Quaternion calibratedGyro = gyroCalibrationOffset * orientedGyro;

        if (Mathf.Abs(gyroSensitivity - 1.0f) > 0.01f)
        {
            calibratedGyro = Quaternion.SlerpUnclamped(Quaternion.identity, calibratedGyro, gyroSensitivity);
        }

        transform.localRotation = calibratedGyro;
        lastAppliedGyroRotation = calibratedGyro;
    }

    private Quaternion ConvertToUnityLandscapeRotation(Quaternion deviceAttitude)
    {
        Quaternion rawGyro = new Quaternion(deviceAttitude.x, deviceAttitude.y, -deviceAttitude.z, -deviceAttitude.w);
        Quaternion landscapeRot = Quaternion.Euler(90f, 0f, landscapeZOffset);
        return landscapeRot * rawGyro;
    }

    private void CalibrateGyroWithAttitude(Quaternion deviceAttitude)
    {
        Quaternion orientedGyro = ConvertToUnityLandscapeRotation(deviceAttitude);
        gyroCalibrationOffset = Quaternion.Inverse(orientedGyro);
    }

    private void HandlePCMouseLook()
    {
        if (Mouse.current == null) return;

        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                    return;

                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                cursorLockedFrame = Time.frameCount;
                JustLockedCursorThisFrame = true;
            }
            return;
        }

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();
        if (mouseDelta.sqrMagnitude > 0.0001f)
        {
            ApplyInputDelta(mouseDelta.x * currentMouseSensitivity, mouseDelta.y * currentMouseSensitivity);
        }
    }

    private void UnlockCursor()
    {
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void HandleDirectTouch()
    {
        if (Touchscreen.current != null && Touchscreen.current.touches.Count > 0)
        {
            var touches = Touchscreen.current.touches;

            // 1. 持續追蹤已鎖定的轉視角手指
            if (activeLookTouchId != -1)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    if (t.touchId.ReadValue() != activeLookTouchId) continue;

                    if (t.press.isPressed)
                    {
                        if (t.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Moved)
                        {
                            Vector2 delta = t.delta.ReadValue();
                            ApplyInputDelta(delta.x * currentTouchSensitivity, delta.y * currentTouchSensitivity);
                        }
                        return;
                    }
                    break;
                }

                activeLookTouchId = -1;
                ActiveLookTouchId = -1;
            }

            // 2. 尋找落在右半邊且未被搖桿認領的新手指
            float leftZoneBoundaryX = Screen.width * leftJoystickScreenWidthRatio;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (!t.press.isPressed) continue;

                int id = t.touchId.ReadValue();
                if (id == DynamicVirtualJoystick.ActiveJoystickTouchId)
                    continue;

                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(id))
                    continue;

                Vector2 startPos = t.startPosition.ReadValue();
                if (startPos.x < leftZoneBoundaryX)
                    continue;

                activeLookTouchId = id;
                ActiveLookTouchId = id;
                if (t.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Moved)
                {
                    Vector2 delta = t.delta.ReadValue();
                    ApplyInputDelta(delta.x * currentTouchSensitivity, delta.y * currentTouchSensitivity);
                }
                return;
            }

            return;
        }

        ResetTouchLookState();

        if (Mouse.current != null)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                bool inLeftZone = Mouse.current.position.ReadValue().x < (Screen.width * leftJoystickScreenWidthRatio);
                isMouseLookDragging = !overUI && !inLeftZone;
            }

            if (Mouse.current.leftButton.isPressed && isMouseLookDragging)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                ApplyInputDelta(delta.x * currentTouchSensitivity, delta.y * currentTouchSensitivity);
            }
            else if (!Mouse.current.leftButton.isPressed)
            {
                isMouseLookDragging = false;
            }
        }
    }

    private void ApplyInputDelta(float deltaX, float deltaY)
    {
        joystickYaw += deltaX;

        float pitchDir = invertY ? 1f : -1f;
        joystickPitch += deltaY * pitchDir;
        joystickPitch = Mathf.Clamp(joystickPitch, -maxPitch, maxPitch);
    }

    public void Recenter()
    {
        joystickYaw = 0f;
        joystickPitch = 0f;
        ResetTouchLookState();

        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.identity;
        }

        if (isVRMode || isTouchEnabled)
        {
            EnsureGyroSensorsEnabled();
            if (TryReadValidDeviceAttitude(out Quaternion deviceAttitude))
            {
                hasCalibratedInitialPose = true;
                CalibrateGyroWithAttitude(deviceAttitude);
            }
            else
            {
                hasCalibratedInitialPose = false;
            }
        }

        if (isVRMode)
        {
            xrInputSubsystems.Clear();
            SubsystemManager.GetSubsystems(xrInputSubsystems);
            for (int i = 0; i < xrInputSubsystems.Count; i++)
            {
                if (xrInputSubsystems[i].running)
                {
                    xrInputSubsystems[i].TryRecenter();
                }
            }
        }
        else if (!isTouchEnabled)
        {
            transform.localRotation = Quaternion.identity;
        }
    }
}