using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("綁定設定")]
    public Transform cameraTransform;
    public InputActionReference moveAction;

    [Header("移動參數")]
    public float baseMoveSpeed = 3.0f;
    public float gravity = -9.81f;

    private CharacterController controller;
    private Vector2 inputVector;
    private Vector3 velocity;

    private float currentMoveSpeed;
    private bool isDebugMode;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        RefreshSettings();
    }

    public void RefreshSettings()
    {
        float joySens = PlayerPrefs.GetFloat("JoystickSensitivity", 1.0f);
        currentMoveSpeed = baseMoveSpeed * joySens;
        isDebugMode = PlayerPrefs.GetInt("DebugMode", 0) == 1;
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
        if (cameraTransform == null) return;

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
            controller.Move(moveDirection * currentMoveSpeed * Time.deltaTime);
        }

        if (controller.isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}