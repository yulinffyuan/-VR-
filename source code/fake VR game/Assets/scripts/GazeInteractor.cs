using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class GazeInteractor : MonoBehaviour
{
    [Header("射線偵測設定")]
    [Tooltip("最大可互動距離（公尺）")]
    public float interactDistance = 3.5f;
    [Tooltip("球形射線半徑，增加偽 VR 瞄準細小物品或移動球體的容錯率")]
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
    [Tooltip("顯示按鍵指引的文字（例如手把顯示 A，鍵盤 Debug 顯示 E，觸屏顯示 觸）")]
    public TextMeshProUGUI keyIconText;

    [Header("動畫速度")]
    public float uiFadeSpeed = 12f;

    private InteractableObject currentTarget;
    private bool isDebugMode;
    private bool isTouchEnabled;

    void Start()
    {
        isDebugMode = PlayerPrefs.GetInt("DebugMode", 0) == 1;
        isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 1) == 1;

        if (promptCanvasGroup != null)
        {
            promptCanvasGroup.alpha = 0f;
            promptCanvasGroup.blocksRaycasts = false;
            promptCanvasGroup.interactable = false;

            // 確保觸屏模式下點擊 InteractionPrompt 互動鈕一定能觸發互動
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

    void Update()
    {
        bool isDialogueOpen = DialogueManager.IsDialogueOpen;

        if (Time.timeScale == 0f || isDialogueOpen)
        {
            currentTarget = null;
            UpdatePromptVisuals(false, isDialogueOpen);
            return;
        }

        isDebugMode = PlayerPrefs.GetInt("DebugMode", 0) == 1;
        isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;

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
            Color targetColor;
            if (hideCrosshair)
            {
                targetColor = new Color(normalCrosshairColor.r, normalCrosshairColor.g, normalCrosshairColor.b, 0f);
            }
            else
            {
                targetColor = hasTarget ? activeCrosshairColor : normalCrosshairColor;
            }

            crosshairImage.color = Color.Lerp(crosshairImage.color, targetColor, uiFadeSpeed * Time.unscaledDeltaTime);

            float targetScale = hasTarget ? activeCrosshairScale : normalCrosshairScale;
            Vector3 scaleVec = Vector3.one * targetScale;
            crosshairImage.rectTransform.localScale = Vector3.Lerp(crosshairImage.rectTransform.localScale, scaleVec, uiFadeSpeed * Time.unscaledDeltaTime);
        }

        if (promptCanvasGroup != null)
        {
            float targetAlpha = hasTarget ? 1f : 0f;
            promptCanvasGroup.alpha = Mathf.MoveTowards(promptCanvasGroup.alpha, targetAlpha, uiFadeSpeed * Time.unscaledDeltaTime);

            // 僅在「觸屏模式開啟」且「準心正對準可互動物體」時才開啟射線阻擋，避免隱藏時誤擋畫面滑動
            bool canTapPrompt = isTouchEnabled && hasTarget;
            promptCanvasGroup.blocksRaycasts = canTapPrompt;
            promptCanvasGroup.interactable = canTapPrompt;

            if (hasTarget && currentTarget != null)
            {
                if (promptActionText != null)
                    promptActionText.text = currentTarget.GetCurrentPrompt();

                if (keyIconText != null)
                {
                    bool hasGamepad = Gamepad.current != null;
                    if (hasGamepad)
                        keyIconText.text = "A";
                    else if (isTouchEnabled)
                        keyIconText.text = "按";
                    else if (isDebugMode)
                        keyIconText.text = "E";
                    else
                        keyIconText.text = "A";
                }
            }
        }
    }

    private void HandleInteractInput()
    {
        if (currentTarget == null) return;

        bool triggered = false;

        if (interactAction != null && interactAction.action != null && interactAction.action.WasPressedThisFrame())
        {
            triggered = true;
        }
        else if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            triggered = true;
        }
        else if (isDebugMode && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            triggered = true;
        }

        if (triggered)
        {
            TriggerCurrentInteraction();
        }
    }

    public void TriggerCurrentInteraction()
    {
        if (currentTarget != null && currentTarget.isInteractable)
        {
            currentTarget.TriggerInteract();
        }
    }
}