using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class MagicWindowCamera : MonoBehaviour
{
    private GameObject yawContainer;   // 外層：負責右蘑菇頭 / 方向鍵 / 觸控的水平轉向 (Yaw)
    private GameObject gyroContainer;  // 中層：負責手機陀螺儀三軸姿態 (保留自然歪斜)
    private GameObject pitchContainer; // 內層：負責右蘑菇頭 / 方向鍵 / 觸控的上下抬頭 (Pitch)，同步帶動雙眼與 VR UI

    [Header("輸入綁定")]
    public InputActionReference recenterAction;
    public InputActionReference fineTuneAction;

    [Header("橫向視角基準")]
    public float landscapeZOffset = -90f;

    [Header("微調速度與觸控設定")]
    public float baseFineTuneSpeed = 150f;
    public float touchSensitivity = 0.15f;
    public bool invertY = false;

    [Header("視角限制")]
    public float maxPitch = 80f;

    private float currentFineTuneSpeed;
    private float currentTouchSensitivity;
    private float gyroSensitivity = 1.0f;
    private bool isTouchEnabled = false;
    private bool isDebugMode = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;

    private Quaternion gyroCalibrationOffset = Quaternion.identity;
    private bool sensorInitialized = false;
    private bool hasCalibratedInitialPose = false;
    private bool webPermissionRequested = false;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void RequestWebDeviceOrientation();
#endif

    void Awake()
    {
        // 在 Awake 階段就先建立好三層視角容器，確保 GameModeManager 建立右眼相機與 VR Canvas 時不會掛錯父節點
        EnsureCameraRig();
    }

    void Start()
    {
        RefreshSettings();
        EnsureCameraRig();
        TryInitializeAttitudeSensor();
    }

    /// <summary>
    /// 建立並回傳最內層的視角基準節點（供 GameModeManager 掛載右眼相機與 VR 世界畫布）
    /// </summary>
    public Transform EnsureCameraRig()
    {
        if (pitchContainer != null)
            return pitchContainer.transform;

        Transform originalParent = transform.parent;
        Vector3 worldPos = transform.position;

        yawContainer = new GameObject("YawContainer");
        yawContainer.transform.position = worldPos;
        yawContainer.transform.SetParent(originalParent, true);

        gyroContainer = new GameObject("GyroContainer");
        gyroContainer.transform.position = worldPos;
        gyroContainer.transform.SetParent(yawContainer.transform, true);

        pitchContainer = new GameObject("PitchContainer");
        pitchContainer.transform.position = worldPos;
        pitchContainer.transform.SetParent(gyroContainer.transform, true);

        transform.SetParent(pitchContainer.transform, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        return pitchContainer.transform;
    }

    private void TryInitializeAttitudeSensor()
    {
        if (sensorInitialized) return;

        if (AttitudeSensor.current != null)
        {
            if (!AttitudeSensor.current.enabled)
            {
                InputSystem.EnableDevice(AttitudeSensor.current);
            }
            sensorInitialized = true;
            Debug.Log("[MagicWindowCamera] 已成功偵測並啟用 AttitudeSensor！");
        }
    }

    public void RefreshSettings()
    {
        float joySens = PlayerPrefs.GetFloat("JoystickSensitivity", 1.0f);
        currentFineTuneSpeed = baseFineTuneSpeed * joySens;
        currentTouchSensitivity = touchSensitivity * joySens;
        gyroSensitivity = PlayerPrefs.GetFloat("GyroSensitivity", 1.0f);
        isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;
        isDebugMode = PlayerPrefs.GetInt("DebugMode", 0) == 1;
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
    }

    void Update()
    {
        EnsureCameraRig();

#if UNITY_WEBGL && !UNITY_EDITOR
        if (!webPermissionRequested &&
            ((Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) ||
             (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)))
        {
            webPermissionRequested = true;
            RequestWebDeviceOrientation();
        }
#endif
        if (!sensorInitialized)
        {
            TryInitializeAttitudeSensor();
        }

        // 1. 處理陀螺儀硬體姿態（保留人類轉頭時的自然歪斜）
        if (AttitudeSensor.current != null)
        {
            Quaternion deviceAttitude = AttitudeSensor.current.attitude.ReadValue();
            bool hasValidData = Mathf.Abs(deviceAttitude.x) + Mathf.Abs(deviceAttitude.y) + Mathf.Abs(deviceAttitude.z) > 0.001f;

            if (hasValidData && !hasCalibratedInitialPose)
            {
                hasCalibratedInitialPose = true;
                Recenter();
            }

            if (hasValidData)
            {
                Quaternion rawGyro = new Quaternion(deviceAttitude.x, deviceAttitude.y, -deviceAttitude.z, -deviceAttitude.w);
                Quaternion landscapeRot = Quaternion.Euler(90f, 0f, landscapeZOffset);
                Quaternion orientedGyro = landscapeRot * rawGyro;
                Quaternion calibratedGyro = gyroCalibrationOffset * orientedGyro;

                if (Mathf.Abs(gyroSensitivity - 1.0f) > 0.01f)
                {
                    calibratedGyro = Quaternion.SlerpUnclamped(Quaternion.identity, calibratedGyro, gyroSensitivity);
                }

                gyroContainer.transform.localRotation = calibratedGyro;
            }
        }

        if (Time.timeScale == 0f) return;

        // 2. 處理右蘑菇頭微調與除錯模式方向鍵（累加機制 ＋ 硬體直接備援）
        Vector2 stickInput = Vector2.zero;
        if (fineTuneAction != null && fineTuneAction.action != null)
        {
            if (!fineTuneAction.action.enabled) fineTuneAction.action.Enable();
            stickInput = fineTuneAction.action.ReadValue<Vector2>();
        }

        // 硬體直接備援：若 InputAction 未觸發（常見於網頁版藍牙手把），直接讀取 Gamepad.rightStick
        if (stickInput.sqrMagnitude < 0.001f && Gamepad.current != null)
        {
            stickInput = Gamepad.current.rightStick.ReadValue();
        }

        Vector2 keyInput = Vector2.zero;
        bool allowDebugKeys = isDebugMode;
#if UNITY_EDITOR
        allowDebugKeys = true;
#endif
        if (allowDebugKeys && Keyboard.current != null)
        {
            if (Keyboard.current.upArrowKey.isPressed) keyInput.y += 1f;
            if (Keyboard.current.downArrowKey.isPressed) keyInput.y -= 1f;
            if (Keyboard.current.leftArrowKey.isPressed) keyInput.x -= 1f;
            if (Keyboard.current.rightArrowKey.isPressed) keyInput.x += 1f;
        }

        Vector2 finalInput = Vector2.ClampMagnitude(stickInput + keyInput, 1f);
        if (finalInput.sqrMagnitude > 0.01f)
        {
            ApplyInputDelta(
                finalInput.x * currentFineTuneSpeed * Time.deltaTime,
                finalInput.y * currentFineTuneSpeed * Time.deltaTime
            );
        }

        // 3. 處理觸控滑動（僅在勾選觸屏模式時啟用，支援多點觸控）
        if (isTouchEnabled)
        {
            HandleDirectTouch();
        }

        // 4. 套用水平與俯仰轉向（PitchContainer 同時包含左右眼與 VR UI，確保雙眼完全同步）
        yawContainer.transform.localRotation = Quaternion.Euler(0f, joystickYaw, 0f);
        pitchContainer.transform.localRotation = Quaternion.Euler(joystickPitch, 0f, 0f);
    }

    private void HandleDirectTouch()
    {
        if (Touchscreen.current != null && Touchscreen.current.touches.Count > 0)
        {
            for (int i = 0; i < Touchscreen.current.touches.Count; i++)
            {
                var touch = Touchscreen.current.touches[i];
                if (!touch.press.isPressed) continue;

                int touchId = touch.touchId.ReadValue();
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touchId))
                    continue;

                Vector2 startPos = touch.startPosition.ReadValue();
                if (startPos.x < Screen.width * 0.45f)
                    continue;

                if (touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Moved)
                {
                    Vector2 delta = touch.delta.ReadValue();
                    ApplyInputDelta(delta.x * currentTouchSensitivity, delta.y * currentTouchSensitivity);
                }
                break;
            }
        }
        else if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            Vector2 delta = Mouse.current.delta.ReadValue();
            ApplyInputDelta(delta.x * currentTouchSensitivity, delta.y * currentTouchSensitivity);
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

        if (AttitudeSensor.current != null)
        {
            Quaternion deviceAttitude = AttitudeSensor.current.attitude.ReadValue();
            if (Mathf.Abs(deviceAttitude.x) + Mathf.Abs(deviceAttitude.y) + Mathf.Abs(deviceAttitude.z) > 0.001f)
            {
                Quaternion rawGyro = new Quaternion(deviceAttitude.x, deviceAttitude.y, -deviceAttitude.z, -deviceAttitude.w);
                Quaternion landscapeRot = Quaternion.Euler(90f, 0f, landscapeZOffset);
                Quaternion orientedGyro = landscapeRot * rawGyro;

                gyroCalibrationOffset = Quaternion.Inverse(orientedGyro);
            }
        }
    }
}