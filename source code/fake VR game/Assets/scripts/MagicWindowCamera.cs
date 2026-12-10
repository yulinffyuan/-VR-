using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.XR;

public class MagicWindowCamera : MonoBehaviour
{
    [Header("VR 層級參考（留空會自動抓取父物件 CameraPivot）")]
    [Tooltip("Main Camera 的父物件，負責承接右搖桿、方向鍵、觸控與滑鼠旋轉")]
    public Transform cameraPivot;

    [Header("輸入綁定")]
    public InputActionReference recenterAction;
    public InputActionReference fineTuneAction;

    [Header("微調速度、滑鼠與觸控設定")]
    public float baseFineTuneSpeed = 150f;
    [Tooltip("電腦端滑鼠移動轉動視角的基礎靈敏度")]
    public float mouseLookSensitivity = 0.14f;
    public float touchSensitivity = 0.15f;
    public bool invertY = false;

    [Header("視角限制")]
    public float maxPitch = 80f;

    private float currentFineTuneSpeed;
    private float currentMouseSensitivity;
    private float currentTouchSensitivity;
    private bool isVRMode = false;
    private bool isTouchEnabled = false;

    private float joystickYaw = 0f;
    private float joystickPitch = 0f;
    private int cursorLockedFrame = -1;

    private readonly List<XRInputSubsystem> xrInputSubsystems = new List<XRInputSubsystem>();

    /// <summary>
    /// 供 GazeInteractor 判斷本幀是否剛點擊畫面鎖定游標（避免鎖定瞬間誤觸互動）
    /// </summary>
    public static bool JustLockedCursorThisFrame { get; private set; } = false;

    void Start()
    {
        EnsureCameraRig();

        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        RefreshSettings();
        Invoke(nameof(Recenter), 0.5f);
    }

    /// <summary>
    /// 供 GameModeManager 呼叫，確保 CameraPivot 層級已正確綁定並回傳 cameraPivot
    /// </summary>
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

        isVRMode = PlayerPrefs.GetInt("VRMode", 0) == 1;
        isTouchEnabled = !isVRMode && (PlayerPrefs.GetInt("TouchEnabled", 0) == 1);

        if (!isVRMode)
        {
            transform.localRotation = Quaternion.identity;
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

        UnlockCursor();
    }

    void Update()
    {
        JustLockedCursorThisFrame = (Time.frameCount == cursorLockedFrame);

        // 1. 遊戲暫停（開啟暫停選單）：釋放並顯示游標以點擊選單按鈕
        if (Time.timeScale == 0f || cameraPivot == null)
        {
            UnlockCursor();
            return;
        }

        // 2. 對話開啟期間：凍結視角轉動，但電腦模式下保持游標隱藏不干擾閱讀
        if (DialogueManager.IsDialogueOpen)
        {
            if (!isVRMode && !isTouchEnabled && Cursor.lockState == CursorLockMode.Locked)
            {
                Cursor.visible = false;
            }
            return;
        }

        // 3. 處理右搖桿與鍵盤方向鍵微調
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

        // 4. 依目前操作模式處理觸屏或電腦滑鼠轉頭
        if (isTouchEnabled)
        {
            UnlockCursor();
            HandleDirectTouch();
        }
        else if (!isVRMode)
        {
            HandlePCMouseLook();
        }

        // 5. 將累積角度輸出至 CameraPivot
        cameraPivot.localRotation = Quaternion.Euler(joystickPitch, joystickYaw, 0f);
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
        joystickYaw = 0f;
        joystickPitch = 0f;

        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.identity;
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
        else
        {
            transform.localRotation = Quaternion.identity;
        }
    }
}