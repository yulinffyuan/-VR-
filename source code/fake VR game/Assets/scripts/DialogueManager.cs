using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public enum DialogueFacePlayerMode
{
    FollowNPCSetting = 0, // 依照該 NPC 身上 NPCBehaviorController 的設定（預設，完全不衝突）
    FacePlayer = 1,       // 此對話／此句台詞強制轉身面向玩家
    DoNotFacePlayer = 2   // 此對話／此句台詞不面向玩家（維持原朝向或轉回原朝向）
}

[System.Serializable]
public class DialogueLine
{
    [Tooltip("說話者名稱（例如：大廳接待員、內心獨白、觀察筆記）")]
    public string speakerName = "內心獨白";

    [TextArea(2, 5)]
    [Tooltip("正常視覺下的對話內容（支援 Rich Text 顏色標記，例如 <color=#FFD659>紅色原子筆</color>）")]
    public string content;

    [Header("NPC 語音與被害妄想症替換（選填）")]
    [Tooltip("此句台詞對應的 NPC 語音音檔（留空則不播放語音）")]
    public AudioClip voiceClip;

    [TextArea(2, 5)]
    [Tooltip("舊版字幕備份。小組任務保留原話，主角的解讀另外顯示。")]
    public string paranoidContent;

    [Header("NPC 轉向與動畫連動（選填）")]
    [Tooltip("選擇講這句台詞時 NPC 是否面向玩家（預設 FollowNPCSetting = 依 NPC 自身設定，不衝突）")]
    public DialogueFacePlayerMode facePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

    [Tooltip("對應 Animator 的 TalkStyle 整數（0 = 一般說話，1 = 激動爭辯/強調，2 = 其他說話動作）")]
    public int talkAnimIndex = 0;

    [Tooltip("選填：此句開始時額外觸發的單次動作 Trigger 名稱（例如 Wave、Nod）")]
    public string animTrigger = "";

    [Tooltip("大麻模式專用。此句後由上一位說話者無聲回應，留空不插入。")]
    public string silentReaction;
    [NonSerialized] public float autoAdvanceSeconds;
}

public class DialogueManager : MonoBehaviour
{
    public static DialogueManager Instance { get; private set; }

    private bool showingNote;
    public static bool IsDialogueOpen => Instance != null && (Instance.isOpen || Instance.showingNote);

    internal void SetNoteOpen(bool open)
    {
        showingNote = open;
        if (open) dialogueCanvasGroup.alpha = 0f;
        else lastDialogueClosedTime = Time.unscaledTime;
        TaskManager.Instance?.RefreshPanelVisibility();
        SetTouchUIVisible(!open && !PauseMenuManager.IsMenuOpen && PlayerPrefs.GetInt("TouchEnabled", 0) == 1);
    }

    /// <summary>
    /// 供 GazeInteractor 與觸發器檢查：對話未開啟，且距離上次關閉對話已超過冷卻時間（防止結束對話按鍵誤觸重開）
    /// </summary>
    public static bool CanStartNewDialogue =>
        Instance == null || (!IsDialogueOpen && (Time.unscaledTime - Instance.lastDialogueClosedTime >= Instance.retriggerCooldownSeconds));

    [Header("對話框 UI 參考")]
    public CanvasGroup dialogueCanvasGroup;
    public GameObject speakerBadgeObj;
    public TextMeshProUGUI speakerNameText;
    public TextMeshProUGUI dialogueBodyText;
    public TextMeshProUGUI continueHintText;

    [Header("對話期間自動隱藏的 UI（選填，留空會自動尋找 TouchUICanvas）")]
    public GameObject touchUICanvas;

    [Header("NPC 面向玩家預設規則（不與 NPCBehaviorController 衝突）")]
    [Tooltip("當單句台詞與 DialogueTrigger 皆設為 FollowNPCSetting 時的預設行為（建議維持 FollowNPCSetting）")]
    public DialogueFacePlayerMode defaultFacePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

    [Header("打字機與防誤觸冷卻設定")]
    public float typingInterval = 0.035f;
    public float panelFadeSpeed = 14f;
    [Tooltip("對話結束關閉後，需間隔幾秒才允許再次觸發新對話（防止按同一顆互動鍵結束時又立刻重開對話）")]
    [Range(0.1f, 1.5f)]
    public float retriggerCooldownSeconds = 0.35f;
    [Tooltip("對話剛開啟後的輸入保護秒數（防止按互動鍵開啟對話時瞬間跳過第一句）")]
    [Range(0.05f, 0.8f)]
    public float openInputCooldownSeconds = 0.20f;

    [Header("輸入綁定（選填，未綁定亦會自動偵測手把 A 鍵與點擊）")]
    public InputActionReference advanceDialogueAction;

    private readonly Queue<DialogueLine> lineQueue = new Queue<DialogueLine>();
    private DialogueCardView card;
    private int lineCount;
    private float autoRemaining;
    private Action onDialogueCompleteCallback;
    private Action<DialogueLine> onLineStartedCallback;
    private Coroutine typingCoroutine;
    private DialogueNameOverlap nameOverlay;

    // 僅在指定台詞的 onLineStarted 回呼啟用，不改對話資料或下一句的打字設定。
    internal void OverlayName(string heard, string spoken, float start, float duration, float opacity)
    {
        ClearNameOverlay();
        nameOverlay = new DialogueNameOverlap(heard, spoken, start, duration, opacity);
    }

    private void LateUpdate()
    {
        if (nameOverlay != null && !nameOverlay.Refresh()) ClearNameOverlay();
    }

    private void ClearNameOverlay()
    {
        nameOverlay?.Clear();
        nameOverlay = null;
    }

    private NPCBehaviorController activeSpeakerNpc;
    private DialogueFacePlayerMode activeDialogueFaceMode = DialogueFacePlayerMode.FollowNPCSetting;

    private bool isOpen = false;
    private bool isTyping = false;
    private string currentFullText = string.Empty;
    private float dialogueOpenedTime = -999f;
    private float lastDialogueClosedTime = -999f;
    private int lastAdvancedFrame = -1;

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
            dialogueCanvasGroup.alpha = 0f;
            dialogueCanvasGroup.blocksRaycasts = false;
            dialogueCanvasGroup.interactable = false;

            card = dialogueCanvasGroup.GetComponent<DialogueCardView>();
            SetupPanelClickHandler(dialogueCanvasGroup.gameObject);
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
        if (Time.unscaledTime - dialogueOpenedTime < openInputCooldownSeconds) return;

        AdvanceDialogue();
    }

    void OnEnable()
    {
        if (advanceDialogueAction != null)
            advanceDialogueAction.action.Enable();
    }

    void OnDisable()
    {
        ClearNameOverlay();
        if (advanceDialogueAction != null)
            advanceDialogueAction.action.Disable();
    }

    void Update()
    {
        if (dialogueCanvasGroup != null)
        {
            float targetAlpha = isOpen ? 1f : 0f;
            dialogueCanvasGroup.alpha = Mathf.MoveTowards(
                dialogueCanvasGroup.alpha,
                targetAlpha,
                panelFadeSpeed * Time.unscaledDeltaTime
            );
        }

        if (!isOpen || Time.timeScale == 0f) return;
        if (Time.unscaledTime - dialogueOpenedTime < openInputCooldownSeconds) return;

        if (!isTyping && autoRemaining > 0 && (autoRemaining -= Time.deltaTime) <= 0)
        {
            AdvanceDialogue();
            return;
        }
        UpdateContinueHintVisual();
        HandleAdvanceInput();
    }

    private void UpdateContinueHintVisual()
    {
        if (continueHintText == null) return;

        bool isVR = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool isTouch = !isVR && (PlayerPrefs.GetInt("TouchEnabled", 0) == 1);
        if (card != null)
        {
            // 螢幕搖桿也會建立 Gamepad，因此觸控提示需優先於手把偵測。
            card.SetHint(continueHintText, isTyping, lineQueue.Count == 0,
                isTouch, isVR || Gamepad.current != null);
            return;
        }

        string keyLabel = (Gamepad.current != null || isVR)
            ? "A"
            : (isTouch ? "點擊" : "E / 左鍵");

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

        if (advanceDialogueAction != null && advanceDialogueAction.action.WasPressedThisFrame())
        {
            pressed = true;
        }
        else if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame)
        {
            pressed = true;
        }
        else if (Keyboard.current != null &&
                 (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            pressed = true;
        }
        else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            pressed = true;
        }

        if (pressed)
        {
            AdvanceDialogue();
        }
    }

    public void StartDialogue(
        List<DialogueLine> lines,
        Action onComplete = null,
        Action<DialogueLine> onLineStarted = null,
        NPCBehaviorController speakerNpc = null,
        DialogueFacePlayerMode dialogueFaceMode = DialogueFacePlayerMode.FollowNPCSetting)
    {
        if (showingNote) return;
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

        bool isParanoidMode = IsParanoidActive();

        lineQueue.Clear();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] == null) continue;
            bool hasNormalText = !string.IsNullOrWhiteSpace(lines[i].content);
            bool hasParanoidText = isParanoidMode && !string.IsNullOrWhiteSpace(lines[i].paranoidContent);
            if (!hasNormalText && !hasParanoidText) continue;
            lineQueue.Enqueue(lines[i]);
            if (i > 0 && lines[i-1] != null && !string.IsNullOrWhiteSpace(lines[i].silentReaction)
                && PlayerPrefs.GetInt("SelectedDefect", 0) == VisualEffectManager.CannabisDefectId)
            {
                lineQueue.Enqueue(new DialogueLine
                {
                    speakerName = lines[i-1].speakerName,
                    content = lines[i].silentReaction,
                    animTrigger = "thinking",
                    autoAdvanceSeconds = 1.2f
                });
            }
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
        lineCount = lineQueue.Count;
        // 新卡片在場景中已排在指引上方、暫停選單下方。
        if (card == null) dialogueCanvasGroup.transform.SetAsLastSibling();

        onDialogueCompleteCallback = onComplete;
        onLineStartedCallback = onLineStarted;
        activeSpeakerNpc = speakerNpc;
        activeDialogueFaceMode = (dialogueFaceMode != DialogueFacePlayerMode.FollowNPCSetting)
            ? dialogueFaceMode
            : defaultFacePlayerMode;

        isOpen = true;
        if (TaskManager.Instance != null) TaskManager.Instance.RefreshPanelVisibility();
        dialogueOpenedTime = Time.unscaledTime;

        SetTouchUIVisible(false);

        dialogueCanvasGroup.blocksRaycasts = true;
        dialogueCanvasGroup.interactable = true;

        DisplayNextLine();
    }

    public void AdvanceDialogue()
    {
        if (!isOpen) return;

        // 防止同一幀內 Mouse.leftButton 與對話框 Button.onClick 同時觸發導致連續跳過兩句
        if (Time.frameCount == lastAdvancedFrame) return;
        lastAdvancedFrame = Time.frameCount;

        if (isTyping)
        {
            if (typingCoroutine != null) StopCoroutine(typingCoroutine);
            if (dialogueBodyText != null)
            {
                dialogueBodyText.text = currentFullText;
                dialogueBodyText.ForceMeshUpdate();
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

        ClearNameOverlay();
        DialogueLine line = lineQueue.Dequeue();
        autoRemaining = line.autoAdvanceSeconds;

        bool isParanoidMode = IsParanoidActive();
        currentFullText = (isParanoidMode && !string.IsNullOrWhiteSpace(line.paranoidContent))
            ? line.paranoidContent
            : line.content;
        if (card != null) currentFullText = card.ForLightBackground(currentFullText);

        bool hasSpeaker = !string.IsNullOrWhiteSpace(line.speakerName);
        if (speakerBadgeObj != null) speakerBadgeObj.SetActive(hasSpeaker);
        if (speakerNameText != null && hasSpeaker) speakerNameText.text = line.speakerName;

        if (PerceptualAudioManager.Instance != null)
        {
            PerceptualAudioManager.Instance.PlayNpcVoice(line.voiceClip);
            PerceptualAudioManager.Instance.PrepareUpcomingVoices(lineQueue);
        }

        DialogueFacePlayerMode resolvedFaceMode = (line.facePlayerMode != DialogueFacePlayerMode.FollowNPCSetting)
            ? line.facePlayerMode
            : activeDialogueFaceMode;

        if (activeSpeakerNpc != null)
        {
            activeSpeakerNpc.ApplyDialogueLine(line, resolvedFaceMode);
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
            if (card != null)
            {
                card.ShowLine(speakerNameText, lineCount - lineQueue.Count, lineCount);
                UpdateContinueHintVisual();
            }
            dialogueBodyText.ForceMeshUpdate();

            int totalVisibleChars = dialogueBodyText.textInfo.characterCount;
            int firstCount = 1;
            if (nameOverlay != null && nameOverlay.Bind(dialogueBodyText))
            {
                // 前半句照常打字，念到姓名時一次揭露整個名字，不讓兩層文字逐字錯開。
                float started = Time.time;
                while (nameOverlay != null && nameOverlay.Waiting)
                {
                    int typed = 1 + Mathf.FloorToInt((Time.time - started) / Mathf.Max(0.001f, typingInterval));
                    dialogueBodyText.maxVisibleCharacters = Mathf.Min(typed, nameOverlay.First);
                    yield return null;
                }
                if (nameOverlay != null) firstCount = nameOverlay.End;
            }

            for (int i = firstCount; i <= totalVisibleChars; i++)
            {
                dialogueBodyText.maxVisibleCharacters = i;
                yield return new WaitForSecondsRealtime(typingInterval);
            }
        }

        isTyping = false;
    }

    public void CloseDialogue()
    {
        ClearNameOverlay();
        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        isTyping = false;
        isOpen = false;
        if (TaskManager.Instance != null) TaskManager.Instance.RefreshPanelVisibility();
        lastDialogueClosedTime = Time.unscaledTime;

        if (PerceptualAudioManager.Instance != null)
        {
            PerceptualAudioManager.Instance.StopNpcVoice();
        }

        if (dialogueCanvasGroup != null)
        {
            dialogueCanvasGroup.blocksRaycasts = false;
            dialogueCanvasGroup.interactable = false;
        }

        if (activeSpeakerNpc != null)
        {
            activeSpeakerNpc.StopTalking();
            activeSpeakerNpc = null;
        }
        activeDialogueFaceMode = DialogueFacePlayerMode.FollowNPCSetting;

        bool isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;
        SetTouchUIVisible(isTouchEnabled);

        onLineStartedCallback = null;
        Action callback = onDialogueCompleteCallback;
        onDialogueCompleteCallback = null;
        callback?.Invoke();
    }

    private bool IsParanoidActive()
    {
        // 僅保留開發時在其他場景試看的舊效果。
        return VisualEffectManager.IsParanoidGlobalActive &&
               PlayerPrefs.GetInt("SelectedDefect", 0) != VisualEffectManager.GroupDefectId;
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
