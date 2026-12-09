using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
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
    [Tooltip("顯示按鍵指引的文字（請拖入 InteractionPrompt/Image/Text (TMP)）")]
    public TextMeshProUGUI keyIconText;

    [Header("各平台按鍵提示字元設定")]
    [Tooltip("電腦模式（VR 與觸屏皆關閉）時顯示的按鍵提示")]
    public string pcKeyPrompt = "E";
    [Tooltip("VR 模式或觸屏模式開啟時顯示的按鍵提示")]
    public string vrOrTouchKeyPrompt = "A";

    [Header("動畫速度")]
    public float uiFadeSpeed = 12f;

    private InteractableObject currentTarget;
    private bool isVRMode;
    private bool isTouchEnabled;
    private string lastDisplayedKey = string.Empty;

    void Start()
    {
        RefreshModeFlags();

        if (promptCanvasGroup != null)
        {
            // 保底自動尋找：若尚未手動拖入 Key Icon Text，自動抓取 InteractionPrompt 底下非 ActionPrompt 的 TMP 文字
            if (keyIconText == null)
            {
                TextMeshProUGUI[] childTexts = promptCanvasGroup.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int i = 0; i < childTexts.Length; i++)
                {
                    if (childTexts[i] != null && childTexts[i] != promptActionText)
                    {
                        keyIconText = childTexts[i];
                        break;
                    }
                }
            }

            promptCanvasGroup.alpha = 0f;
            promptCanvasGroup.blocksRaycasts = false;
            promptCanvasGroup.interactable = false;

            // 確保觸屏或滑鼠點擊 InteractionPrompt 互動鈕都能觸發互動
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

        if (Time.timeScale == 0f || isDialogueOpen)
        {
            currentTarget = null;
            UpdatePromptVisuals(false, isDialogueOpen);
            return;
        }

        RefreshModeFlags();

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
                    string targetKey = (isVRMode || isTouchEnabled) ? vrOrTouchKeyPrompt : pcKeyPrompt;
                    if (lastDisplayedKey != targetKey)
                    {
                        lastDisplayedKey = targetKey;
                        keyIconText.text = targetKey;
                        keyIconText.UpdateMeshPadding();
                        keyIconText.ForceMeshUpdate(true, true);
                    }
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
        else if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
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