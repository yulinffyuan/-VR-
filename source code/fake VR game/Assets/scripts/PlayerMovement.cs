using UnityEngine;
using UnityEngine.InputSystem;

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
        if (moveAction != null && moveAction.action != null)
            moveAction.action.Disable();
    }

    void Update()
    {
        if (Time.timeScale == 0f || cameraTransform == null) return;

        // 對話開啟期間停用 WASD 與搖桿水平移動（僅維持重力貼地）
        if (DialogueManager.IsDialogueOpen)
        {
            inputVector = Vector2.zero;
        }
        else
        {
            inputVector = (moveAction != null && moveAction.action != null)
                ? moveAction.action.ReadValue<Vector2>()
                : Vector2.zero;

            // 電腦端鍵盤 WASD 移動支援
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.isPressed) inputVector.y += 1f;
                if (Keyboard.current.sKey.isPressed) inputVector.y -= 1f;
                if (Keyboard.current.aKey.isPressed) inputVector.x -= 1f;
                if (Keyboard.current.dKey.isPressed) inputVector.x += 1f;

                inputVector = Vector2.ClampMagnitude(inputVector, 1f);
            }
        }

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