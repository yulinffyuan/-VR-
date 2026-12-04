using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class MagicWindowCamera : MonoBehaviour
{
    private GameObject yawContainer;
    private GameObject gyroContainer;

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

    void Start()
    {
        RefreshSettings();

        yawContainer = new GameObject("YawContainer");
        yawContainer.transform.position = transform.position;
        yawContainer.transform.parent = transform.parent;

        gyroContainer = new GameObject("GyroContainer");
        gyroContainer.transform.position = transform.position;
        gyroContainer.transform.parent = yawContainer.transform;

        transform.SetParent(gyroContainer.transform);
        transform.localPosition = Vector3.zero;

        TryInitializeAttitudeSensor();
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
            fineTuneAction.action.Enable();
    }

    void OnDisable()
    {
        if (recenterAction != null && recenterAction.action != null)
        {
            recenterAction.action.performed -= OnRecenterPerformed;
            recenterAction.action.Disable();
        }
        if (fineTuneAction != null && fineTuneAction.action != null)
            fineTuneAction.action.Disable();
    }

    void Update()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        // iOS Safari 需在使用者首次觸碰/點擊螢幕時觸發感測器權限授權
        if (!webPermissionRequested &&
            ((Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) ||
             (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)))
        {
            webPermissionRequested = true;
            RequestWebDeviceOrientation();
        }
#endif
        // 1. WebGL 瀏覽器常在頁面載入數幀後才派發首筆感測器事件，持續檢查並啟用
        if (!sensorInitialized)
        {
            TryInitializeAttitudeSensor();
        }

        if (AttitudeSensor.current != null)
        {
            Quaternion deviceAttitude = AttitudeSensor.current.attitude.ReadValue();

            // 確認瀏覽器已回傳非零有效四元數（避免尚未收到數據前就用 identity 錯誤校正）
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

        // 2. 處理搖桿微調
        Vector2 finalInput = Vector2.zero;
        if (fineTuneAction != null)
        {
            finalInput = fineTuneAction.action.ReadValue<Vector2>();
        }

        if (finalInput.sqrMagnitude > 0.01f)
        {
            ApplyInputDelta(finalInput.x * currentFineTuneSpeed * Time.deltaTime, finalInput.y * currentFineTuneSpeed * Time.deltaTime);
        }

        // 3. 處理觸控滑動
        if (isTouchEnabled)
        {
            HandleDirectTouch();
        }

        yawContainer.transform.localRotation = Quaternion.Euler(0f, joystickYaw, 0f);
        transform.localRotation = Quaternion.Euler(joystickPitch, 0f, 0f);
    }

    private void HandleDirectTouch()
    {
        if (Touchscreen.current != null && Touchscreen.current.touches.Count > 0)
        {
            var touch = Touchscreen.current.touches[0];
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.touchId.ReadValue()))
                return;

            if (touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Moved)
            {
                ApplyInputDelta(touch.delta.ReadValue().x * currentTouchSensitivity, touch.delta.ReadValue().y * currentTouchSensitivity);
            }
        }
        else if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            ApplyInputDelta(Mouse.current.delta.ReadValue().x * currentTouchSensitivity, Mouse.current.delta.ReadValue().y * currentTouchSensitivity);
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