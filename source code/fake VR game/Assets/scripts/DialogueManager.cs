using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

[System.Serializable]
public class DialogueLine
{
    [Tooltip("說話者名稱（例如：大廳接待員、內心獨白、觀察筆記）")]
    public string speakerName = "內心獨白";

    [TextArea(2, 5)]
    [Tooltip("對話內容（支援 Rich Text 顏色標記，例如 <color=#FFD659>紅色原子筆</color>）")]
    public string content;

    [Header("NPC 動畫連動（選填，一般物件對話留 0 即可）")]
    [Tooltip("對應 Animator 的 TalkStyle 整數（0 = 一般說話，1 = 激動爭辯/強調，2 = 其他說話動作）")]
    public int talkAnimIndex = 0;

    [Tooltip("選填：此句開始時額外觸發的單次動作 Trigger 名稱（例如 Wave、Nod）")]
    public string animTrigger = "";
}

public class DialogueManager : MonoBehaviour
{
    public static DialogueManager Instance { get; private set; }

    public static bool IsDialogueOpen => Instance != null && Instance.isOpen;

    [Header("對話框 UI 參考")]
    public CanvasGroup dialogueCanvasGroup;
    public GameObject speakerBadgeObj;
    public TextMeshProUGUI speakerNameText;
    public TextMeshProUGUI dialogueBodyText;
    public TextMeshProUGUI continueHintText;

    [Header("對話期間自動隱藏的 UI（選填，留空會自動尋找 TouchUICanvas）")]
    public GameObject touchUICanvas;

    [Header("打字機與動畫設定")]
    public float typingInterval = 0.035f;
    public float panelFadeSpeed = 14f;

    [Header("輸入綁定（選填，未綁定亦會自動偵測手把 A 鍵與點擊）")]
    public InputActionReference advanceDialogueAction;

    private readonly Queue<DialogueLine> lineQueue = new Queue<DialogueLine>();
    private Action onDialogueCompleteCallback;
    private Action<DialogueLine> onLineStartedCallback;
    private Coroutine typingCoroutine;
    private RectTransform dialogueRect;

    private bool isOpen = false;
    private bool isTyping = false;
    private string currentFullText = string.Empty;
    private int ignoreInputUntilFrame = -1;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (dialogueCanvasGroup != null)
        {
            dialogueRect = dialogueCanvasGroup.GetComponent<RectTransform>();

            // 關鍵修正：alpha 永遠維持 1f，避免 Unity 6 CanvasRenderer 剔除並丟失 World Space 的 TexCoord1 通道
            dialogueCanvasGroup.alpha = 1f;
            dialogueCanvasGroup.blocksRaycasts = false;
            dialogueCanvasGroup.interactable = false;

            if (dialogueRect != null)
            {
                dialogueRect.localScale = Vector3.one;
            }

            SetupPanelClickHandler(dialogueCanvasGroup.gameObject);
            StartCoroutine(HideAfterFirstFrame());
        }
    }

    private IEnumerator HideAfterFirstFrame()
    {
        // 等待第一幀完成 World Space Canvas 初始化後，改用縮放為 0 隱藏（不將 alpha 設為 0）
        yield return new WaitForEndOfFrame();
        if (!isOpen && dialogueRect != null)
        {
            dialogueRect.localScale = Vector3.zero;
        }
    }

    private void SetupPanelClickHandler(GameObject panelObj)
    {
        Graphic graphic = panelObj.GetComponent<Graphic>();
        if (graphic == null)
        {
            Image fallbackImg = panelObj.AddComponent<Image>();
            fallbackImg.color = new Color(0f, 0f, 0f, 0f);
            graphic = fallbackImg;
        }
        graphic.raycastTarget = true;

        Button panelButton = panelObj.GetComponent<Button>();
        if (panelButton == null)
        {
            panelButton = panelObj.AddComponent<Button>();
            panelButton.transition = Selectable.Transition.None;
        }

        Navigation nav = panelButton.navigation;
        nav.mode = Navigation.Mode.None;
        panelButton.navigation = nav;

        panelButton.onClick.RemoveListener(OnPanelClicked);
        panelButton.onClick.AddListener(OnPanelClicked);
    }

    private void OnPanelClicked()
    {
        if (!isOpen || Time.timeScale == 0f) return;
        if (Time.frameCount <= ignoreInputUntilFrame) return;

        AdvanceDialogue();
    }

    void OnEnable()
    {
        if (advanceDialogueAction != null)
            advanceDialogueAction.action.Enable();
    }

    void OnDisable()
    {
        if (advanceDialogueAction != null)
            advanceDialogueAction.action.Disable();
    }

    void Update()
    {
        if (!isOpen || Time.timeScale == 0f) return;
        if (Time.frameCount <= ignoreInputUntilFrame) return;

        UpdateContinueHintVisual();
        HandleAdvanceInput();
    }

    private void UpdateContinueHintVisual()
    {
        if (continueHintText == null) return;

        bool isDebug = PlayerPrefs.GetInt("DebugMode", 0) == 1;
        string keyLabel = (Gamepad.current != null) ? "A" : (isDebug ? "E / 點擊" : "A / 點擊");

        if (isTyping)
        {
            continueHintText.text = $"[{keyLabel}] 略過";
        }
        else
        {
            string actionWord = lineQueue.Count > 0 ? "繼續 ▼" : "關閉 ■";
            float blink = 0.6f + Mathf.PingPong(Time.unscaledTime * 1.5f, 0.4f);
            continueHintText.alpha = blink;
            continueHintText.text = $"[{keyLabel}] {actionWord}";
        }
    }

    private void HandleAdvanceInput()
    {
        bool pressed = false;
        bool isDebug = PlayerPrefs.GetInt("DebugMode", 0) == 1;

        if (advanceDialogueAction != null && advanceDialogueAction.action.WasPressedThisFrame())
        {
            pressed = true;
        }
        else if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            pressed = true;
        }
#if UNITY_EDITOR
        else if (Keyboard.current != null &&
                 (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            pressed = true;
        }
#else
        else if (isDebug && Keyboard.current != null &&
                 (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            pressed = true;
        }
#endif

        if (pressed)
        {
            AdvanceDialogue();
        }
    }

    public void StartDialogue(List<DialogueLine> lines, Action onComplete = null, Action<DialogueLine> onLineStarted = null)
    {
        if (dialogueCanvasGroup == null || dialogueBodyText == null)
        {
            Debug.LogError("[DialogueManager] Dialogue Canvas Group 或 Dialogue Body Text 尚未在 Inspector 綁定！");
            onComplete?.Invoke();
            return;
        }

        if (lines == null || lines.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        lineQueue.Clear();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] != null && !string.IsNullOrWhiteSpace(lines[i].content))
                lineQueue.Enqueue(lines[i]);
        }

        if (lineQueue.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        if (!dialogueCanvasGroup.gameObject.activeSelf)
        {
            dialogueCanvasGroup.gameObject.SetActive(true);
        }
        dialogueCanvasGroup.transform.SetAsLastSibling();

        // 恢復正常縮放並保持 alpha = 1f（不切換 SetActive，避免破壞 CanvasRenderer 頂點通道）
        dialogueCanvasGroup.alpha = 1f;
        if (dialogueRect == null) dialogueRect = dialogueCanvasGroup.GetComponent<RectTransform>();
        if (dialogueRect != null)
        {
            dialogueRect.localScale = GameModeManager.Instance != null
                ? GameModeManager.Instance.GetDialoguePanelTargetScale()
                : Vector3.one;
        }
        PrepareWorldSpaceTMP();

        onDialogueCompleteCallback = onComplete;
        onLineStartedCallback = onLineStarted;
        isOpen = true;
        ignoreInputUntilFrame = Time.frameCount + 1;

        SetTouchUIVisible(false);

        dialogueCanvasGroup.blocksRaycasts = true;
        dialogueCanvasGroup.interactable = true;

        DisplayNextLine();
    }

    private void PrepareWorldSpaceTMP()
    {
        if (dialogueCanvasGroup == null) return;

        Canvas parentCanvas = dialogueCanvasGroup.GetComponentInParent<Canvas>();
        if (parentCanvas != null)
        {
            parentCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1
                                                 | AdditionalCanvasShaderChannels.Normal
                                                 | AdditionalCanvasShaderChannels.Tangent;
        }

        Canvas.ForceUpdateCanvases();

        TMP_Text[] panelTexts = dialogueCanvasGroup.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < panelTexts.Length; i++)
        {
            TMP_Text tmp = panelTexts[i];
            if (tmp == null) continue;

            // 確保文字在 3D World Space 下微幅浮在深灰底板前方，避免共面遮擋
            Vector3 lp = tmp.rectTransform.localPosition;
            if (lp.z >= -1f)
            {
                tmp.rectTransform.localPosition = new Vector3(lp.x, lp.y, -5f);
            }

            tmp.UpdateMeshPadding();
            tmp.ForceMeshUpdate(true, true);
        }
    }

    public void AdvanceDialogue()
    {
        if (!isOpen) return;

        if (isTyping)
        {
            if (typingCoroutine != null) StopCoroutine(typingCoroutine);
            if (dialogueBodyText != null)
            {
                dialogueBodyText.text = currentFullText;
                dialogueBodyText.UpdateMeshPadding();
                dialogueBodyText.ForceMeshUpdate(true, true);
                dialogueBodyText.maxVisibleCharacters = dialogueBodyText.textInfo.characterCount;
            }
            isTyping = false;
            return;
        }

        DisplayNextLine();
    }

    private void DisplayNextLine()
    {
        if (lineQueue.Count == 0)
        {
            CloseDialogue();
            return;
        }

        DialogueLine line = lineQueue.Dequeue();
        currentFullText = line.content;

        bool hasSpeaker = !string.IsNullOrWhiteSpace(line.speakerName);
        if (speakerBadgeObj != null) speakerBadgeObj.SetActive(hasSpeaker);
        if (speakerNameText != null && hasSpeaker)
        {
            speakerNameText.text = line.speakerName;
            speakerNameText.UpdateMeshPadding();
            speakerNameText.ForceMeshUpdate(true, true);
        }

        onLineStartedCallback?.Invoke(line);

        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        typingCoroutine = StartCoroutine(TypeLineRoutine(currentFullText));
    }

    private IEnumerator TypeLineRoutine(string fullText)
    {
        isTyping = true;
        if (continueHintText != null) continueHintText.alpha = 1f;

        if (dialogueBodyText != null)
        {
            dialogueBodyText.text = fullText;
            dialogueBodyText.maxVisibleCharacters = 0;
            dialogueBodyText.UpdateMeshPadding();
            dialogueBodyText.ForceMeshUpdate(true, true);

            int totalVisibleChars = dialogueBodyText.textInfo.characterCount;
            for (int i = 1; i <= totalVisibleChars; i++)
            {
                dialogueBodyText.maxVisibleCharacters = i;
                yield return new WaitForSecondsRealtime(typingInterval);
            }
        }

        isTyping = false;
    }

    public void CloseDialogue()
    {
        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        isTyping = false;
        isOpen = false;

        if (dialogueCanvasGroup != null)
        {
            // 保持 alpha = 1f 不被系統剔除，改以縮放歸零隱藏
            dialogueCanvasGroup.alpha = 1f;
            dialogueCanvasGroup.blocksRaycasts = false;
            dialogueCanvasGroup.interactable = false;
        }

        if (dialogueRect != null)
        {
            dialogueRect.localScale = Vector3.zero;
        }

        bool isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;
        SetTouchUIVisible(isTouchEnabled);

        onLineStartedCallback = null;
        Action callback = onDialogueCompleteCallback;
        onDialogueCompleteCallback = null;
        callback?.Invoke();
    }

    private void SetTouchUIVisible(bool visible)
    {
        if (touchUICanvas == null)
        {
            TouchUIManager touchMgr = FindAnyObjectByType<TouchUIManager>(FindObjectsInactive.Include);
            if (touchMgr != null)
                touchUICanvas = touchMgr.gameObject;
        }

        if (touchUICanvas != null)
        {
            touchUICanvas.SetActive(visible);
        }
    }
}