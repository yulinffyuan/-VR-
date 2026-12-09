using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class MagicWindowCamera : MonoBehaviour
{
    private GameObject yawContainer;   // 外層：負責右蘑菇頭 / 方向鍵 / 觸控的水平轉向 (Yaw)
    private GameObject gyroContainer;  // 中層：負責手機陀螺儀三軸姿態
    private GameObject pitchContainer; // 內層：負責右蘑菇頭 / 方向鍵 / 觸控的上下抬頭 (Pitch)，同步帶動雙眼與 VR UI

    [Header("輸入綁定")]
    public InputActionReference recenterAction;
    public InputActionReference fineTuneAction;

    [Header("橫向視角基準")]
    public float landscapeZOffset = -90f;

    [Header("右蘑菇頭微調與手感曲線")]
    [Tooltip("推滿搖桿或按住方向鍵時的最大轉速（度/秒），會再乘上設定選單的搖桿靈敏度")]
    public float baseFineTuneSpeed = 150f;
    [Tooltip("右蘑菇頭中心死區，過濾手把老化飄移")]
    [Range(0.05f, 0.3f)]
    public float stickDeadzone = 0.12f;
    [Tooltip("非線性微調指數（大於 1 時：輕推極慢方便精準瞄準小物，推到底快速轉身）")]
    [Range(1.0f, 3.0f)]
    public float stickResponseExponent = 1.85f;
    [Tooltip("右蘑菇頭轉向阻尼平滑時間（秒），消除突然啟停造成的 VR 暈眩感")]
    [Range(0f, 0.25f)]
    public float stickSmoothTime = 0.06f;

    [Header("VR 轉頭連動與快捷輔助")]
    [Tooltip("勾選後，按下右蘑菇頭 (R3 / RightStickPress) 即可一鍵回正視角")]
    public bool allowRightStickPressRecenter = true;
    [Tooltip("直接觸控螢幕滑動的靈敏度")]
    public float touchSensitivity = 0.15f;
    public bool invertY = false;

    [Header("視角限制")]
    public float maxPitch = 80f;

    private float currentFineTuneSpeed;
    private float currentTouchSensitivity;
    private float gyroSensitivity = 1.0f;
    private bool isTouchEnabled = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;
    private Vector2 smoothedStickVelocity = Vector2.zero;
    private Vector2 stickSmoothVelRef = Vector2.zero;

    private Quaternion gyroCalibrationOffset = Quaternion.identity;
    private bool sensorInitialized = false;
    private bool hasCalibratedInitialPose = false;

#if UNITY_WEBGL && !UNITY_EDITOR
    private bool webPermissionRequested = false;

    [DllImport("__Internal")]
    private static extern void RequestWebDeviceOrientation();
#endif

    void Awake()
    {
        EnsureCameraRig();
    }

    void Start()
    {
        RefreshSettings();
        EnsureCameraRig();
        TryInitializeAttitudeSensor();
    }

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

        if (PlayerPrefs.HasKey("InvertY"))
        {
            invertY = PlayerPrefs.GetInt("InvertY", 0) == 1;
        }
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

        // 1. 處理陀螺儀硬體姿態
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

        // 2. VR 轉頭快捷輔助：按下右蘑菇頭 (R3) 立即一鍵回正視角
        if (allowRightStickPressRecenter && Gamepad.current != null && Gamepad.current.rightStickButton.wasPressedThisFrame)
        {
            Recenter();
        }

        // 3. 讀取右蘑菇頭與全域鍵盤方向鍵輸入，套用死區、非線性微調曲線與阻尼平滑
        Vector2 rawStick = ReadCombinedFineTuneInput();
        Vector2 curvedStick = ApplyResponseCurve(rawStick);

        Vector2 targetVelocity = curvedStick * currentFineTuneSpeed;
        if (stickSmoothTime > 0.001f)
        {
            smoothedStickVelocity = Vector2.SmoothDamp(
                smoothedStickVelocity,
                targetVelocity,
                ref stickSmoothVelRef,
                stickSmoothTime
            );
        }
        else
        {
            smoothedStickVelocity = targetVelocity;
        }

        if (smoothedStickVelocity.sqrMagnitude > 0.0001f)
        {
            ApplyInputDelta(
                smoothedStickVelocity.x * Time.deltaTime,
                smoothedStickVelocity.y * Time.deltaTime
            );
        }

        // 4. 處理觸控滑動（僅在勾選觸屏模式時啟用）
        if (isTouchEnabled)
        {
            HandleDirectTouch();
        }

        // 5. 套用水平與俯仰轉向（同步帶動雙眼與 VR 世界畫布）
        yawContainer.transform.localRotation = Quaternion.Euler(0f, joystickYaw, 0f);
        pitchContainer.transform.localRotation = Quaternion.Euler(joystickPitch, 0f, 0f);
    }

    private Vector2 ReadCombinedFineTuneInput()
    {
        Vector2 stickInput = Vector2.zero;
        if (fineTuneAction != null && fineTuneAction.action != null)
        {
            if (!fineTuneAction.action.enabled) fineTuneAction.action.Enable();
            stickInput = fineTuneAction.action.ReadValue<Vector2>();
        }

        if (stickInput.sqrMagnitude < 0.001f && Gamepad.current != null)
        {
            stickInput = Gamepad.current.rightStick.ReadValue();
        }

        // 全域保留鍵盤方向鍵轉動視角（不受除錯開關限制）
        Vector2 keyInput = Vector2.zero;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.upArrowKey.isPressed) keyInput.y += 1f;
            if (Keyboard.current.downArrowKey.isPressed) keyInput.y -= 1f;
            if (Keyboard.current.leftArrowKey.isPressed) keyInput.x -= 1f;
            if (Keyboard.current.rightArrowKey.isPressed) keyInput.x += 1f;
        }

        return Vector2.ClampMagnitude(stickInput + keyInput, 1f);
    }

    /// <summary>
    /// 死區過濾 ＋ 指數微調曲線：輕推搖桿時速度極細膩，方便在 VR 中將準心對準小型物件
    /// </summary>
    private Vector2 ApplyResponseCurve(Vector2 input)
    {
        float mag = input.magnitude;
        if (mag <= stickDeadzone)
            return Vector2.zero;

        float normalizedMag = Mathf.Clamp01((mag - stickDeadzone) / (1f - stickDeadzone));
        float curvedMag = Mathf.Pow(normalizedMag, stickResponseExponent);
        return (input / mag) * curvedMag;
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
        smoothedStickVelocity = Vector2.zero;
        stickSmoothVelRef = Vector2.zero;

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