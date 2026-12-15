using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("綁定設定")]
    public Transform cameraTransform;
    public InputActionReference moveAction;

    [Header("移動參數（固定不受視角靈敏度影響）")]
    [Tooltip("玩家固定移動速度（預設 4.5，不隨觸屏、滑鼠或搖桿視角靈敏度改變）")]
    public float fixedMoveSpeed = 4.5f;
    public float gravity = -9.81f;

    private CharacterController controller;
    private Vector2 inputVector;
    private Vector3 velocity;

#if UNITY_EDITOR
    private GameViewKey forward, back, left, right;

    void OnGUI()
    {
        var e = Event.current;
        var keyboard = Keyboard.current;
        switch (e.keyCode)
        {
            case KeyCode.W: forward.Observe(e, keyboard?.wKey); break;
            case KeyCode.S: back.Observe(e, keyboard?.sKey); break;
            case KeyCode.A: left.Observe(e, keyboard?.aKey); break;
            case KeyCode.D: right.Observe(e, keyboard?.dKey); break;
        }
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused) forward = back = left = right = default;
    }
#endif

    void Start()
    {
        controller = GetComponent<CharacterController>();

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        RefreshSettings();
    }

    /// <summary>
    /// 供 GameModeManager 與 PauseMenuManager 呼叫（移動速度維持固定，不再乘上視角靈敏度）
    /// </summary>
    public void RefreshSettings()
    {
        // 移動速度固定使用 fixedMoveSpeed (4.5)，不受 JoystickSensitivity 影響
    }

    void OnEnable()
    {
        if (moveAction != null && moveAction.action != null)
            moveAction.action.Enable();
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        forward = back = left = right = default;
#endif
        if (moveAction != null && moveAction.action != null)
            moveAction.action.Disable();
    }

    private static bool IsDown(KeyControl key)
    {
        return key != null && (key.isPressed || key.wasPressedThisFrame);
    }

    private Vector2 ReadMoveInput()
    {
        // move 已綁定 WASD 和左搖桿。按鍵時優先採用鍵盤，避免重複相加或被反向搖桿抵消。
        var keyboard = Keyboard.current;
        bool w = IsDown(keyboard?.wKey);
        bool s = IsDown(keyboard?.sKey);
        bool a = IsDown(keyboard?.aKey);
        bool d = IsDown(keyboard?.dKey);
#if UNITY_EDITOR
        w |= forward.Read(allowHold: true);
        s |= back.Read(allowHold: true);
        a |= left.Read(allowHold: true);
        d |= right.Read(allowHold: true);
#endif
        if (w || s || a || d)
            return new Vector2((d ? 1 : 0) - (a ? 1 : 0), (w ? 1 : 0) - (s ? 1 : 0)).normalized;

        return moveAction != null && moveAction.action != null
            ? moveAction.action.ReadValue<Vector2>()
            : Vector2.zero;
    }

    void Update()
    {
#if UNITY_EDITOR
        if (Time.timeScale == 0f || DialogueManager.IsDialogueOpen)
            forward = back = left = right = default;
#endif
        if (Time.timeScale == 0f || cameraTransform == null) return;

        // 對話開啟期間停用 WASD 與搖桿水平移動（僅維持重力貼地）
        inputVector = DialogueManager.IsDialogueOpen ? Vector2.zero : ReadMoveInput();

        if (inputVector.sqrMagnitude > 0.01f)
        {
            Vector3 camForward = cameraTransform.forward;
            Vector3 camRight = cameraTransform.right;

            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            Vector3 moveDirection = (camForward * inputVector.y + camRight * inputVector.x).normalized;
            controller.Move(moveDirection * fixedMoveSpeed * Time.deltaTime);
        }

        if (controller.isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}
