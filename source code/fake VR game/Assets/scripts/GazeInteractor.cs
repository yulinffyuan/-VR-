using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;

public class GazeInteractor : MonoBehaviour
{
    [Header("射線偵測設定")]
    [Tooltip("最大可互動距離（公尺）")]
    public float interactDistance = 3.5f;
    [Tooltip("球形射線半徑，增加瞄準細小物品或移動球體的容錯率")]
    public float gazeRadius = 0.1f;
    [Tooltip("請勾選 Interactable 圖層")]
    public LayerMask interactableLayer;

    [Header("輸入綁定")]
    [Tooltip("請綁定 PlayerControls 中的 Interact Action (對應 Gamepad Button South / A鍵)")]
    public InputActionReference interactAction;

    [Header("準心與動態提示 UI 參考")]
    public Image crosshairImage;
    public Color normalCrosshairColor = new Color(1f, 1f, 1f, 0.75f);
    public Color activeCrosshairColor = new Color(0.3f, 1f, 0.5f, 1f);
    public float normalCrosshairScale = 1f;
    public float activeCrosshairScale = 1.45f;

    [Tooltip("準心旁的互動提示面板（需掛有 CanvasGroup）")]
    public CanvasGroup promptCanvasGroup;
    public TextMeshProUGUI promptActionText;
    [Tooltip("顯示按鍵指引的文字（電腦模式顯示 E / 左鍵；VR 或觸屏模式顯示 A）")]
    public TextMeshProUGUI keyIconText;

    [Header("各平台按鍵提示字元設定")]
    [Tooltip("電腦模式（VR 與觸屏皆關閉）時顯示的按鍵提示")]
    public string pcKeyPrompt = "E / 左鍵";
    [Tooltip("VR 模式或觸屏模式開啟時顯示的按鍵提示")]
    public string vrOrTouchKeyPrompt = "A";

    [Header("動畫速度")]
    public float uiFadeSpeed = 12f;

    private InteractableObject currentTarget;
    internal BallCatchingChallenge catchFocus;
    private bool isVRMode;
    private bool isTouchEnabled;

    void Start()
    {
        RefreshModeFlags();

        if (promptCanvasGroup != null)
        {
            promptCanvasGroup.alpha = 0f;
            promptCanvasGroup.blocksRaycasts = false;
            promptCanvasGroup.interactable = false;

            Button promptBtn = promptCanvasGroup.GetComponent<Button>();
            if (promptBtn == null)
            {
                promptBtn = promptCanvasGroup.gameObject.AddComponent<Button>();
                promptBtn.transition = Selectable.Transition.None;
            }
            promptBtn.onClick.RemoveListener(TriggerCurrentInteraction);
            promptBtn.onClick.AddListener(TriggerCurrentInteraction);
        }
    }

    void OnEnable()
    {
        if (interactAction != null && interactAction.action != null)
            interactAction.action.Enable();
    }

    void OnDisable()
    {
        if (interactAction != null && interactAction.action != null)
            interactAction.action.Disable();
    }

    private void RefreshModeFlags()
    {
        isVRMode = PlayerPrefs.GetInt("VRMode", 0) == 1;
        isTouchEnabled = !isVRMode && (PlayerPrefs.GetInt("TouchEnabled", 0) == 1);
    }

    void Update()
    {
        bool isDialogueOpen = DialogueManager.IsDialogueOpen;
        bool inDialogueCooldown = !DialogueManager.CanStartNewDialogue;

        // 暫停、對話開啟中、或剛結束對話的冷卻期間內，不允許再次觸發互動
        if (Time.timeScale == 0f || isDialogueOpen || inDialogueCooldown)
        {
            currentTarget = null;
            UpdatePromptVisuals(false, isDialogueOpen);
            return;
        }

        RefreshModeFlags();

        // 球的外觀與判定位置會短暫分離，接球期間讓觸控提示、左鍵與手把指向同一顆球。
        if (catchFocus && catchFocus.IsRunning)
            currentTarget = catchFocus.CatchTarget;
        else
            ScanGazeTarget();
        UpdatePromptVisuals(currentTarget != null, false);
        HandleInteractInput();
    }

    private void ScanGazeTarget()
    {
        Ray ray = new Ray(transform.position, transform.forward);
        InteractableObject detected = null;

        if (Physics.SphereCast(ray, gazeRadius, out RaycastHit hit, interactDistance, interactableLayer, QueryTriggerInteraction.Ignore))
        {
            InteractableObject obj = hit.collider.GetComponentInParent<InteractableObject>();
            if (obj != null && obj.isInteractable)
            {
                detected = obj;
            }
        }

        currentTarget = detected;
    }

    private void UpdatePromptVisuals(bool hasTarget, bool hideCrosshair)
    {
        if (crosshairImage != null)
        {
            Color targetColor = hideCrosshair
                ? new Color(normalCrosshairColor.r, normalCrosshairColor.g, normalCrosshairColor.b, 0f)
                : (hasTarget ? activeCrosshairColor : normalCrosshairColor);

            crosshairImage.color = Color.Lerp(crosshairImage.color, targetColor, uiFadeSpeed * Time.unscaledDeltaTime);

            float targetScale = hasTarget ? activeCrosshairScale : normalCrosshairScale;
            crosshairImage.rectTransform.localScale = Vector3.Lerp(crosshairImage.rectTransform.localScale, Vector3.one * targetScale, uiFadeSpeed * Time.unscaledDeltaTime);
        }

        if (promptCanvasGroup != null)
        {
            float targetAlpha = hasTarget ? 1f : 0f;
            promptCanvasGroup.alpha = Mathf.MoveTowards(promptCanvasGroup.alpha, targetAlpha, uiFadeSpeed * Time.unscaledDeltaTime);

            bool canTapPrompt = isTouchEnabled && hasTarget;
            promptCanvasGroup.blocksRaycasts = canTapPrompt;
            promptCanvasGroup.interactable = canTapPrompt;

            if (hasTarget && currentTarget != null)
            {
                if (promptActionText != null)
                    promptActionText.text = currentTarget.GetCurrentPrompt();

                if (keyIconText != null)
                {
                    keyIconText.text = (isVRMode || isTouchEnabled) ? vrOrTouchKeyPrompt : pcKeyPrompt;
                }
            }
        }
    }

    private void HandleInteractInput()
    {
        if (currentTarget == null || !DialogueManager.CanStartNewDialogue) return;

        bool triggered = false;

        // 1. Input System 綁定的 Interact Action
        if (interactAction != null && interactAction.action != null && interactAction.action.WasPressedThisFrame())
        {
            triggered = true;
        }
        // 2. 實體藍牙手把 A 鍵
        else if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            triggered = true;
        }
        // 3. 電腦鍵盤 E 鍵
        else if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            triggered = true;
        }
        // 4. 電腦模式（非 VR 且非觸屏）滑鼠左鍵直接點擊互動
        else if (!isVRMode && !isTouchEnabled && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (!MagicWindowCamera.JustLockedCursorThisFrame)
            {
                if (Cursor.lockState == CursorLockMode.Locked ||
                    EventSystem.current == null ||
                    !EventSystem.current.IsPointerOverGameObject())
                {
                    triggered = true;
                }
            }
        }

        if (triggered)
        {
            TriggerCurrentInteraction();
        }
    }

    public void TriggerCurrentInteraction()
    {
        if (!DialogueManager.CanStartNewDialogue) return;

        if (currentTarget != null && currentTarget.isInteractable)
        {
            currentTarget.TriggerInteract();
        }
    }
}