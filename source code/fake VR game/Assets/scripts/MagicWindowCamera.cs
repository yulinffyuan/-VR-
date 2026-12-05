using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class MagicWindowCamera : MonoBehaviour
{
    private GameObject yawContainer;   // 外層：負責右蘑菇頭 / 方向鍵 / 觸控的水平轉向 (Yaw)
    private GameObject gyroContainer;  // 中層：負責手機陀螺儀三軸姿態（對齊真實重力軸）
    private GameObject pitchContainer; // 內層：負責右蘑菇頭 / 方向鍵 / 觸控的上下抬頭 (Pitch)，同步帶動雙眼與 VR UI

    [Header("輸入綁定")]
    public InputActionReference recenterAction;
    public InputActionReference fineTuneAction;

    [Header("橫向視角基準")]
    [Tooltip("勾選後自動偵測手機左橫置 (-90) 或右橫置 (+90)")]
    public bool autoDetectLandscape = true;
    [Tooltip("手動模式下的橫向 Z 軸補償角度（LandscapeLeft = -90, LandscapeRight = 90）")]
    public float landscapeZOffset = -90f;

    [Header("陀螺儀順滑與防翻轉保護")]
    [Tooltip("陀螺儀最大上下俯仰角限制（度），防止高靈敏度下抬頭超過 90 度導致畫面翻轉")]
    [Range(60f, 88f)]
    public float maxGyroPitch = 85f;
    [Tooltip("頭部靜止或緩慢移動時的平滑速度（數值越小越能過濾微幅手震與感測器雜訊）")]
    [Range(4f, 30f)]
    public float minGyroSmoothSpeed = 12f;
    [Tooltip("頭部快速轉動時的平滑速度（數值越大延遲越低，避免快速轉頭暈眩）")]
    [Range(25f, 90f)]
    public float maxGyroSmoothSpeed = 55f;
    [Tooltip("判定為緩慢移動的角速度門檻（度/秒）")]
    public float slowHeadSpeed = 15f;
    [Tooltip("判定為快速轉頭的角速度門檻（度/秒）")]
    public float fastHeadSpeed = 100f;

    [Header("右蘑菇頭微調與手感曲線")]
    [Tooltip("推滿搖桿時的最大轉速（度/秒），會再乘上設定選單的搖桿靈敏度")]
    public float baseFineTuneSpeed = 150f;
    [Tooltip("右蘑菇頭中心死區，過濾手把老化飄移")]
    [Range(0.05f, 0.3f)]
    public float stickDeadzone = 0.12f;
    [Tooltip("非線性微調指數（>1 時：輕推極慢方便精準瞄準小物，推到底快速轉身）")]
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

    [Header("搖桿/觸控上下視角限制")]
    public float maxPitch = 80f;

    private float currentFineTuneSpeed;
    private float currentTouchSensitivity;
    private float gyroSensitivity = 1.0f;
    private bool isTouchEnabled = false;
    private bool isDebugMode = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;
    private Vector2 smoothedStickVelocity = Vector2.zero;
    private Vector2 stickSmoothVelRef = Vector2.zero;

    private Quaternion gyroCalibrationOffset = Quaternion.identity;
    private Quaternion currentSmoothedGyro = Quaternion.identity;
    private float lastValidRawYaw = 0f;
    private float lastAppliedLandscapeOffset = -90f;

    private bool sensorInitialized = false;
    private bool hasCalibratedInitialPose = false;
    private bool webPermissionRequested = false;

#if UNITY_WEBGL && !UNITY_EDITOR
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
        lastAppliedLandscapeOffset = GetEffectiveLandscapeZOffset();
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
        isDebugMode = PlayerPrefs.GetInt("DebugMode", 0) == 1;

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

        // 1. 處理陀螺儀硬體姿態（含自動橫向偵測、水平重力校正、防翻轉保護與自適應平滑濾波）
        UpdateGyroscopeTracking();

        if (Time.timeScale == 0f) return;

        // 2. VR 轉頭快捷輔助：按下右蘑菇頭 (R3) 立即一鍵回正視角
        if (allowRightStickPressRecenter && Gamepad.current != null && Gamepad.current.rightStickButton.wasPressedThisFrame)
        {
            Recenter();
        }

        // 3. 讀取右蘑菇頭與除錯方向鍵輸入，套用死區、非線性微調曲線與阻尼平滑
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

    private float GetEffectiveLandscapeZOffset()
    {
        if (!autoDetectLandscape)
            return landscapeZOffset;

        if (Screen.orientation == ScreenOrientation.LandscapeRight)
            return 90f;

        return -90f;
    }

    private Quaternion GetOrientedAttitude(Quaternion deviceAttitude, float zOffset)
    {
        Quaternion rawGyro = new Quaternion(deviceAttitude.x, deviceAttitude.y, -deviceAttitude.z, -deviceAttitude.w);
        Quaternion landscapeRot = Quaternion.Euler(90f, 0f, zOffset);
        return landscapeRot * rawGyro;
    }

    private void UpdateGyroscopeTracking()
    {
        if (AttitudeSensor.current == null) return;

        Quaternion deviceAttitude = AttitudeSensor.current.attitude.ReadValue();
        bool hasValidData = Mathf.Abs(deviceAttitude.x) + Mathf.Abs(deviceAttitude.y) + Mathf.Abs(deviceAttitude.z) > 0.001f;
        if (!hasValidData) return;

        float currentZOffset = GetEffectiveLandscapeZOffset();
        Quaternion orientedGyro = GetOrientedAttitude(deviceAttitude, currentZOffset);

        // 首次收到有效感測器數據，或手機在橫向左右翻轉 180 度時，自動執行水平重力對齊
        if (!hasCalibratedInitialPose || Mathf.Abs(currentZOffset - lastAppliedLandscapeOffset) > 1f)
        {
            hasCalibratedInitialPose = true;
            lastAppliedLandscapeOffset = currentZOffset;
            ComputeYawOnlyCalibration(orientedGyro);
            currentSmoothedGyro = ApplySensitivityAndAntiFlip(gyroCalibrationOffset * orientedGyro);
            gyroContainer.transform.localRotation = currentSmoothedGyro;
            return;
        }

        // 套用僅水平 Y 軸的重力校正，確保真實地平線永遠垂直於地球重力，上下看絕不偏斜
        Quaternion calibratedGyro = gyroCalibrationOffset * orientedGyro;

        // 套用靈敏度縮放與防翻轉保護（限制上下最大仰角，並保留 1:1 自然頭部微傾）
        Quaternion targetGyroRot = ApplySensitivityAndAntiFlip(calibratedGyro);

        // 自適應四元數平滑濾波：緩慢掃視時濾除高頻手抖，快速轉頭時降低阻尼零延遲跟隨
        float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
        float angleDelta = Quaternion.Angle(currentSmoothedGyro, targetGyroRot);
        float angularSpeed = angleDelta / dt;

        float speedFactor = Mathf.InverseLerp(slowHeadSpeed, fastHeadSpeed, angularSpeed);
        float smoothRate = Mathf.Lerp(minGyroSmoothSpeed, maxGyroSmoothSpeed, speedFactor);
        float blend = 1f - Mathf.Exp(-smoothRate * dt);

        currentSmoothedGyro = Quaternion.Slerp(currentSmoothedGyro, targetGyroRot, blend);
        gyroContainer.transform.localRotation = currentSmoothedGyro;
    }

    /// <summary>
    /// 僅擷取水平偏航角（Yaw）進行反向補償，避免把手機當下的前傾或微歪鎖進基準軸
    /// </summary>
    private void ComputeYawOnlyCalibration(Quaternion orientedGyro)
    {
        Vector3 forward = orientedGyro * Vector3.forward;
        Vector3 horizontalFwd = new Vector3(forward.x, 0f, forward.z);

        float currentYaw = 0f;
        if (horizontalFwd.sqrMagnitude > 0.0001f)
        {
            currentYaw = Mathf.Atan2(horizontalFwd.x, horizontalFwd.z) * Mathf.Rad2Deg;
        }
        else
        {
            // 若校正瞬間手機幾乎垂直朝天或朝地，改用機身下方/上方向量推算水平朝向
            Vector3 fallback = (forward.y >= 0f) ? (orientedGyro * Vector3.down) : (orientedGyro * Vector3.up);
            Vector3 horizontalFallback = new Vector3(fallback.x, 0f, fallback.z);
            if (horizontalFallback.sqrMagnitude > 0.0001f)
            {
                currentYaw = Mathf.Atan2(horizontalFallback.x, horizontalFallback.z) * Mathf.Rad2Deg;
            }
        }

        gyroCalibrationOffset = Quaternion.Euler(0f, -currentYaw, 0f);
        lastValidRawYaw = 0f;
    }

    /// <summary>
    /// 拆解 Pitch / Yaw 與純 Roll 旋轉：獨立放大 Pitch/Yaw 並限制最大仰角防翻轉，同時保留 1:1 自然歪斜
    /// </summary>
    private Quaternion ApplySensitivityAndAntiFlip(Quaternion calibratedGyro)
    {
        Vector3 fwd = calibratedGyro * Vector3.forward;

        // 提取真實物理俯仰角 [-90, 90] 與水平偏航角 [-180, 180]
        float rawPitch = Mathf.Asin(Mathf.Clamp(-fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
        float horizontalMagSq = fwd.x * fwd.x + fwd.z * fwd.z;
        float rawYaw = (horizontalMagSq > 0.00001f)
            ? (Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg)
            : lastValidRawYaw;
        lastValidRawYaw = rawYaw;

        // 剝離出純粹繞視線前進軸的頭部自然傾斜 (Roll)
        Quaternion noRollRot = Quaternion.Euler(rawPitch, rawYaw, 0f);
        Quaternion pureRollRot = Quaternion.Inverse(noRollRot) * calibratedGyro;

        // 套用靈敏度與防翻轉俯仰限制（Roll 維持 1:1 自然比例，不隨高靈敏度過度誇大）
        float scaledYaw = rawYaw * gyroSensitivity;
        float scaledPitch = Mathf.Clamp(rawPitch * gyroSensitivity, -maxGyroPitch, maxGyroPitch);

        return Quaternion.Euler(scaledPitch, scaledYaw, 0f) * pureRollRot;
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

        return Vector2.ClampMagnitude(stickInput + keyInput, 1f);
    }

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
                float currentZOffset = GetEffectiveLandscapeZOffset();
                lastAppliedLandscapeOffset = currentZOffset;
                Quaternion orientedGyro = GetOrientedAttitude(deviceAttitude, currentZOffset);

                ComputeYawOnlyCalibration(orientedGyro);
                currentSmoothedGyro = ApplySensitivityAndAntiFlip(gyroCalibrationOffset * orientedGyro);

                if (gyroContainer != null)
                {
                    gyroContainer.transform.localRotation = currentSmoothedGyro;
                }
            }
        }
    }
}