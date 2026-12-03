using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.XR;

public class MagicWindowCamera : MonoBehaviour
{
    [Header("VR 層級參考（留空會自動抓取父物件 CameraPivot）")]
    [Tooltip("Main Camera 的父物件，負責承接右搖桿微調旋轉")]
    public Transform cameraPivot;

    [Header("輸入綁定")]
    public InputActionReference recenterAction;
    public InputActionReference fineTuneAction;

    [Header("微調速度與觸控設定")]
    public float baseFineTuneSpeed = 150f;
    public float touchSensitivity = 0.15f;
    public bool invertY = false;

    [Header("視角限制")]
    public float maxPitch = 80f;

    private float currentFineTuneSpeed;
    private float currentTouchSensitivity;
    private bool isTouchEnabled = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;

    private readonly List<XRInputSubsystem> xrInputSubsystems = new List<XRInputSubsystem>();

    void Start()
    {
        RefreshSettings();

        // 若未手動指定，自動抓取 Main Camera 的父物件作為 CameraPivot
        if (cameraPivot == null)
        {
            cameraPivot = transform.parent;
        }

        if (cameraPivot == null)
        {
            Debug.LogError("[MagicWindowCamera] 找不到父物件 CameraPivot！請確認 Main Camera 位於 CameraPivot 底下。");
        }

        // 歸零相機本地偏移，將頭部追蹤控制權完整交給 Tracked Pose Driver
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        Invoke(nameof(Recenter), 0.5f);
    }

    public void RefreshSettings()
    {
        float joySens = PlayerPrefs.GetFloat("JoystickSensitivity", 1.0f);
        currentFineTuneSpeed = baseFineTuneSpeed * joySens;
        currentTouchSensitivity = touchSensitivity * joySens;
        isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;
    }

    void OnEnable()
    {
        if (recenterAction != null)
        {
            recenterAction.action.Enable();
            recenterAction.action.performed += OnRecenterPerformed;
        }
        if (fineTuneAction != null)
        {
            fineTuneAction.action.Enable();
        }
    }

    void OnDisable()
    {
        if (recenterAction != null)
        {
            recenterAction.action.performed -= OnRecenterPerformed;
            recenterAction.action.Disable();
        }
        if (fineTuneAction != null)
        {
            fineTuneAction.action.Disable();
        }
    }

    private void OnRecenterPerformed(InputAction.CallbackContext ctx)
    {
        Recenter();
    }

    void Update()
    {
        if (Time.timeScale == 0f || cameraPivot == null) return;

        // 1. 處理右搖桿微調（與編輯器方向鍵）
        Vector2 finalInput = Vector2.zero;
        if (fineTuneAction != null)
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

        // 2. 處理觸控滑動（未裝入眼鏡盒或測試時仍可使用）
        if (isTouchEnabled)
        {
            HandleDirectTouch();
        }

        // 3. 將微調角度輸出至父物件 CameraPivot，不干擾 Main Camera 的 XR 頭部追蹤
        cameraPivot.localRotation = Quaternion.Euler(joystickPitch, joystickYaw, 0f);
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
                Vector2 delta = touch.delta.ReadValue();
                ApplyInputDelta(delta.x * currentTouchSensitivity, delta.y * currentTouchSensitivity);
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
        // 1. 歸零右搖桿微調累積的角度
        joystickYaw = 0f;
        joystickPitch = 0f;

        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.identity;
        }

        // 2. 呼叫 Unity XR 輸入子系統重置 Cardboard 頭顯正前方基準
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