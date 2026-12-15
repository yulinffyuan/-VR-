using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.XR;
using EnhancedTouchSupport = UnityEngine.InputSystem.EnhancedTouch.EnhancedTouchSupport;
using FingerTouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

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
    [Tooltip("陀螺儀平滑時間（秒）。0 為直接跟隨。快速轉頭時最多落後 1 度。")]
    [Range(0f, 0.1f)]
    public float gyroSmoothingTime = 0.035f;

    [Header("微調速度、滑鼠與觸控設定")]
    [Tooltip("右搖桿與方向鍵的最大轉速（度／秒），獨立於觸屏靈敏度。")]
    public float baseFineTuneSpeed = 150f;
    [Tooltip("電腦端滑鼠移動轉動視角的基礎靈敏度")]
    public float mouseLookSensitivity = 0.14f;
    [Tooltip("以 1920 × 1080 為基準，每像素旋轉角度。設定滑桿 50 對應 1 倍。")]
    public float touchSensitivity = 0.15f;
    [Tooltip("拖曳視角的平滑時間（秒）。0 為直接跟手，數值越高越平穩。只影響觸屏模式。")]
    [Range(0f, 0.06f)]
    public float touchSmoothingTime = 0.022f;
    [Tooltip("左側保留給移動搖桿的螢幕寬度比例（預設 0.45 = 左半邊 45% 區域專供移動，右側專供轉視角）")]
    [Range(0.2f, 0.6f)]
    public float leftJoystickScreenWidthRatio = 0.45f;
    public bool invertY = false;

    [Header("視角限制")]
    public float maxPitch = 80f;

    private float currentTouchSensitivity;
    private float gyroSensitivity = 1.0f;
    private bool isVRMode = false;
    private bool isTouchEnabled = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;
    private int cursorLockedFrame = -1;

    private bool trackingTouches;
    private double lookTouchStartTime;
    private bool isMouseLookDragging = false;
    private Vector2 lastDragPosition;
    private Vector2Int dragResolution;
    private Vector2 pendingLookDegrees;
    private readonly List<RaycastResult> dragHits = new List<RaycastResult>();
    private PointerEventData dragPointer;

    private Quaternion gyroCalibrationOffset = Quaternion.identity;
    private Quaternion gyroOutputOrigin = Quaternion.identity;
    private Quaternion lastAppliedGyroRotation = Quaternion.identity;
    private float continuousGyroYaw;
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

        currentTouchSensitivity = touchSensitivity * LookSensitivity.TouchMultiplier;
        float previousGyroSensitivity = gyroSensitivity;
        gyroSensitivity = LookSensitivity.GyroMultiplier;

        bool prevVR = isVRMode;
        bool prevTouch = isTouchEnabled;

        isVRMode = PlayerPrefs.GetInt("VRMode", 0) == 1;
        isTouchEnabled = !isVRMode && (PlayerPrefs.GetInt("TouchEnabled", 1) == 1);

        SetTouchTracking(isTouchEnabled && isActiveAndEnabled);
        ResetTouchLookState();

        if (prevVR != isVRMode || prevTouch != isTouchEnabled)
        {
            Recenter();
        }
        else if (previousGyroSensitivity == 0f || gyroSensitivity == 0f)
        {
            ResetGyroTracking();
        }
        else if (isVRMode || isTouchEnabled)
        {
            // 把目前朝向當成新倍率的起點，避免將之前累積的轉角重新放大。
            if (!Mathf.Approximately(previousGyroSensitivity, gyroSensitivity))
            {
                gyroOutputOrigin = lastAppliedGyroRotation;
                hasCalibratedInitialPose = false;
                continuousGyroYaw = 0f;
            }
            // 套用畫面模式時總管會先將相機歸零。
            transform.localRotation = lastAppliedGyroRotation;
        }
    }

    private void ResetTouchLookState()
    {
        ActiveLookTouchId = -1;
        isMouseLookDragging = false;
        pendingLookDegrees = Vector2.zero;
    }

    private void SetTouchTracking(bool enabled)
    {
        // EnhancedTouchSupport 有引用計數，僅成對釋放本相機的訂閱。
        if (trackingTouches == enabled) return;
        if (enabled) EnhancedTouchSupport.Enable();
        else EnhancedTouchSupport.Disable();
        trackingTouches = enabled;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus) ResetTouchLookState();
    }

    private void OnRecenterPerformed(InputAction.CallbackContext ctx)
    {
        Recenter();
    }

    void OnEnable()
    {
        SetTouchTracking(isTouchEnabled);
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

        SetTouchTracking(false);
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

        if ((isVRMode || isTouchEnabled) && gyroSensitivity > 0f)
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
                finalInput.x * baseFineTuneSpeed * Time.deltaTime,
                finalInput.y * baseFineTuneSpeed * Time.deltaTime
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

#if ENABLE_LEGACY_INPUT_MANAGER
        if (SystemInfo.supportsGyroscope && !UnityEngine.Input.gyro.enabled)
        {
            UnityEngine.Input.gyro.enabled = true;
        }
#endif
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

#if ENABLE_LEGACY_INPUT_MANAGER
        if (SystemInfo.supportsGyroscope && UnityEngine.Input.gyro.enabled)
        {
            Quaternion q = UnityEngine.Input.gyro.attitude;
            if (IsNonZeroAttitude(q))
            {
                rawAttitude = q;
                return true;
            }
        }

#endif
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

        Quaternion target = gyroOutputOrigin * ScaleGyroRotation(calibratedGyro);
        lastAppliedGyroRotation = SmoothGyroRotation(target, Time.unscaledDeltaTime);
        transform.localRotation = lastAppliedGyroRotation;
    }

    private Quaternion ScaleGyroRotation(Quaternion rotation)
    {
        // 水平轉角需跨過 ±180° 仍連續。其餘傾斜用四元數處理，避免拆成歐拉角。
        float yaw = 2f * Mathf.Atan2(rotation.y, rotation.w) * Mathf.Rad2Deg;
        continuousGyroYaw += Mathf.DeltaAngle(continuousGyroYaw, yaw);
        if (gyroSensitivity == 1f) return rotation;

        Quaternion tilt = Quaternion.AngleAxis(-yaw, Vector3.up) * rotation;
        return Quaternion.AngleAxis(continuousGyroYaw * gyroSensitivity, Vector3.up) *
               Quaternion.SlerpUnclamped(Quaternion.identity, tilt, gyroSensitivity);
    }

    private Quaternion SmoothGyroRotation(Quaternion target, float deltaTime)
    {
        if (gyroSmoothingTime <= 0f) return target;

        // 時間常數不隨幀率改變。小幅振動平滑處理，快速轉頭則限制跟隨的角度差。
        float follow = 1f - Mathf.Exp(-deltaTime / gyroSmoothingTime);
        float angle = Quaternion.Angle(lastAppliedGyroRotation, target);
        if (angle > 1f) follow = Mathf.Max(follow, 1f - 1f / angle);
        return Quaternion.Slerp(lastAppliedGyroRotation, target, follow);
    }

    private void ResetGyroTracking()
    {
        hasCalibratedInitialPose = false;
        continuousGyroYaw = 0f;
        gyroOutputOrigin = Quaternion.identity;
        lastAppliedGyroRotation = Quaternion.identity;
        transform.localRotation = Quaternion.identity;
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
            ApplyInputDelta(mouseDelta.x * mouseLookSensitivity, mouseDelta.y * mouseLookSensitivity);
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
        var resolution = new Vector2Int(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
        if (dragResolution != resolution)
        {
            // 螢幕旋轉或 WebGL 改變畫布大小後，舊指位與新指位不在同一個座標系。
            ResetTouchLookState();
            dragResolution = resolution;
        }
        if (currentTouchSensitivity == 0f) return;
        ReadDragPosition();

        // 只平滑尚未套用的角度。沒有新取樣時仍可平順補足位移，不對像素差再乘一次幀時間。
        if (pendingLookDegrees == Vector2.zero) return;
        float keep = touchSmoothingTime > 0f ? Mathf.Exp(-Time.unscaledDeltaTime / touchSmoothingTime) : 0f;
        // 快速滑動時限制跟手誤差，停手時不會再多轉一大段。
        Vector2 remaining = Vector2.ClampMagnitude(pendingLookDegrees * keep, 2f);
        if (remaining.sqrMagnitude < 0.000004f) remaining = Vector2.zero;
        Vector2 step = pendingLookDegrees - remaining;
        pendingLookDegrees = remaining;
        ApplyInputDelta(step.x, step.y);
        if (Mathf.Abs(joystickPitch) >= maxPitch) pendingLookDegrees.y = 0f;
    }

    private void ReadDragPosition()
    {
        var touches = FingerTouch.activeTouches;
        if (ActiveLookTouchId != -1)
        {
            // 以同一次按下的起始時間區分系統重用的 touchId，避免跨手指跳動。
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId != ActiveLookTouchId || touch.startTime != lookTouchStartTime) continue;
                if (touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled) break;

                AccumulateDrag(touch.screenPosition);
                if (touch.inProgress) return;

                // 放開時可能還有最後一段位移，同一幀也可能有另一根新手指按下。
                ActiveLookTouchId = -1;
                break;
            }
            if (ActiveLookTouchId != -1) ResetTouchLookState();
        }

        if (touches.Count > 0)
        {
            isMouseLookDragging = false;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (!touch.began || touch.touchId == DynamicVirtualJoystick.ActiveJoystickTouchId) continue;
                if (!CanStartLook(touch.startScreenPosition)) continue;

                ActiveLookTouchId = touch.touchId;
                lookTouchStartTime = touch.startTime;
                lastDragPosition = touch.startScreenPosition;
                AccumulateDrag(touch.screenPosition);
                break;
            }
            return;
        }

        // 觸控裝置有固定數量的輸入槽。沒有實際觸點時，仍允許在編輯器或瀏覽器用滑鼠拖曳。
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.isPressed)
        {
            isMouseLookDragging = false;
            return;
        }

        Vector2 position = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame)
        {
            isMouseLookDragging = CanStartLook(position);
            lastDragPosition = position;
        }
        if (isMouseLookDragging) AccumulateDrag(position);
    }

    private void AccumulateDrag(Vector2 position)
    {
        Vector2 delta = position - lastDragPosition;
        delta.x *= 1920f / dragResolution.x;
        delta.y *= 1080f / dragResolution.y;
        pendingLookDegrees += delta * currentTouchSensitivity;
        lastDragPosition = position;
    }

    private bool CanStartLook(Vector2 position)
    {
        if (position.x < Screen.width * leftJoystickScreenWidthRatio) return false;
        var events = EventSystem.current;
        if (events == null) return true;

        // 只在按下時檢查 UI。拖曳途中穿過準心、按鍵或搖桿區不會中斷，也不會接手按鍵的觸點。
        dragPointer ??= new PointerEventData(events);
        dragPointer.position = position;
        events.RaycastAll(dragPointer, dragHits);
        foreach (var hit in dragHits)
        {
            if (ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject) != null ||
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject) != null ||
                ExecuteEvents.GetEventHandler<IDragHandler>(hit.gameObject) != null)
                return false;
        }
        return true;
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
        ResetGyroTracking();

        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.identity;
        }

        if ((isVRMode || isTouchEnabled) && gyroSensitivity > 0f)
        {
            EnsureGyroSensorsEnabled();
            if (TryReadValidDeviceAttitude(out Quaternion deviceAttitude))
            {
                hasCalibratedInitialPose = true;
                CalibrateGyroWithAttitude(deviceAttitude);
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
    }
}
