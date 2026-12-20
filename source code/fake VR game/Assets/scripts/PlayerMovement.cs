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
    [Tooltip("步行速度，不隨觸屏、滑鼠或搖桿視角靈敏度改變。")]
    public float fixedMoveSpeed = 4.5f;
    public float gravity = -9.81f;

    [Header("衝刺")]
    [SerializeField] private TouchSprintButton touchSprint;
    [SerializeField, Min(1f)] private float sprintMultiplier = 1.6f;
    [SerializeField, Min(1f)] private float vrSprintMultiplier = 1.3f;
    [SerializeField, Min(0f)] private float accelerationSeconds = 0.2f;
    [SerializeField, Min(0f)] private float decelerationSeconds = 0.15f;
    [Tooltip("不允許衝刺的 SelectedDefect 編號，留空代表所有模式都能衝刺。")]
    [SerializeField] private int[] sprintBlockedDefectIds = System.Array.Empty<int>();

    private InputAction sprintAction;
    private bool useVR, sprintAllowed, waitForRelease;
    private float sprintBlend;
    private CharacterController controller;
    private Vector2 inputVector;
    private Vector3 velocity;

#if UNITY_EDITOR
    private GameViewKey forward, back, left, right, shift;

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
            case KeyCode.LeftShift: shift.Observe(e, keyboard?.leftShiftKey); break;
        }
    }
#endif

    void OnApplicationFocus(bool focused)
    {
        if (!focused) ResetSprint();
    }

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
    /// 速度與視角靈敏度分離。切換操作模式時取消上一次衝刺。
    /// </summary>
    public void RefreshSettings()
    {
        // 觸屏介面在 PC 模式會停用，切到手機前也要能取得左搖桿的衝刺狀態。
        if (touchSprint == null)
            touchSprint = FindAnyObjectByType<TouchSprintButton>(FindObjectsInactive.Include);
        useVR = PlayerPrefs.GetInt("VRMode", 0) == 1;
        int defect = PlayerPrefs.GetInt("SelectedDefect", 0);
        sprintAllowed = System.Array.IndexOf(sprintBlockedDefectIds, defect) < 0;
        ResetSprint();
        if (touchSprint != null) touchSprint.SetAvailable(sprintAllowed && !useVR);
    }

    void OnEnable()
    {
        if (moveAction == null || moveAction.action == null) return;
        moveAction.action.Enable();
        sprintAction = moveAction.action.actionMap?.FindAction("Sprint");
        sprintAction?.Enable();
    }

    void OnDisable()
    {
        ResetSprint();
        sprintAction?.Disable();
        if (moveAction != null && moveAction.action != null)
            moveAction.action.Disable();
    }

    private void ResetSprint()
    {
        sprintBlend = 0f;
        waitForRelease = sprintAction != null && sprintAction.IsPressed();
        if (touchSprint != null) touchSprint.ResetState();
#if UNITY_EDITOR
        forward = back = left = right = shift = default;
#endif
    }

    private float MovementSpeed(bool sprint)
    {
        float duration = sprint ? accelerationSeconds : decelerationSeconds;
        float target = sprint ? 1f : 0f;
        sprintBlend = duration <= 0f ? target :
            Mathf.MoveTowards(sprintBlend, target, Time.deltaTime / duration);
        float speed = fixedMoveSpeed * Mathf.Lerp(1f, useVR ? vrSprintMultiplier : sprintMultiplier, sprintBlend);
        var perception = CannabisPerceptionController.Active;
        return perception ? speed * perception.PlayerRate : speed;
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
        bool blocked = DialogueManager.IsDialogueOpen || PauseMenuManager.IsMenuOpen;
        if (Time.timeScale == 0f || cameraTransform == null || blocked) ResetSprint();
        if (Time.timeScale == 0f || cameraTransform == null) return;

        // 對話開啟期間停用 WASD 與搖桿水平移動（僅維持重力貼地）
        inputVector = blocked ? Vector2.zero : ReadMoveInput();
        bool held = sprintAction != null && sprintAction.IsPressed();
#if UNITY_EDITOR
        held |= shift.Read(allowHold: true);
#endif
        if (!held) waitForRelease = false;

        if (inputVector.sqrMagnitude > 0.01f)
        {
            Vector3 camForward = cameraTransform.forward;
            Vector3 camRight = cameraTransform.right;

            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            Vector3 moveDirection = (camForward * inputVector.y + camRight * inputVector.x).normalized;
            bool sprint = sprintAllowed && ((held && !waitForRelease) ||
                (touchSprint != null && touchSprint.SprintRequested && inputVector.y > 0f));
            controller.Move(moveDirection * MovementSpeed(sprint) * Time.deltaTime);
        }
        else sprintBlend = 0f;

        if (controller.isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}
