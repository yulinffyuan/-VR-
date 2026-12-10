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
    [Tooltip("【被害妄想症模式專用】若填寫此欄，在被害妄想症模式下會播原本的 Voice Clip，但對話框文字會改顯示這裡的威脅內容")]
    public string paranoidContent;

    [Header("NPC 轉向與動畫連動（選填）")]
    [Tooltip("選擇講這句台詞時 NPC 是否面向玩家（預設 FollowNPCSetting = 依 NPC 自身設定，不衝突）")]
    public DialogueFacePlayerMode facePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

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

    [Header("NPC 面向玩家預設規則（不與 NPCBehaviorController 衝突）")]
    [Tooltip("當單句台詞與 DialogueTrigger 皆設為 FollowNPCSetting 時的預設行為（建議維持 FollowNPCSetting）")]
    public DialogueFacePlayerMode defaultFacePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

    [Header("打字機與動畫設定")]
    public float typingInterval = 0.035f;
    public float panelFadeSpeed = 14f;

    [Header("輸入綁定（選填，未綁定亦會自動偵測手把 A 鍵與點擊）")]
    public InputActionReference advanceDialogueAction;

    private readonly Queue<DialogueLine> lineQueue = new Queue<DialogueLine>();
    private Action onDialogueCompleteCallback;
    private Action<DialogueLine> onLineStartedCallback;
    private Coroutine typingCoroutine;

    private NPCBehaviorController activeSpeakerNpc;
    private DialogueFacePlayerMode activeDialogueFaceMode = DialogueFacePlayerMode.FollowNPCSetting;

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
            dialogueCanvasGroup.alpha = 0f;
            dialogueCanvasGroup.blocksRaycasts = false;
            dialogueCanvasGroup.interactable = false;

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

    /// <summary>
    /// 開始播放一組對話序列（完全相容既有呼叫方式，並支援 NPC 行為與被害妄想症替換）
    /// </summary>
    public void StartDialogue(
        List<DialogueLine> lines,
        Action onComplete = null,
        Action<DialogueLine> onLineStarted = null,
        NPCBehaviorController speakerNpc = null,
        DialogueFacePlayerMode dialogueFaceMode = DialogueFacePlayerMode.FollowNPCSetting)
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

        bool isParanoidMode = IsParanoidActive();

        lineQueue.Clear();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] == null) continue;
            bool hasNormalText = !string.IsNullOrWhiteSpace(lines[i].content);
            bool hasParanoidText = isParanoidMode && !string.IsNullOrWhiteSpace(lines[i].paranoidContent);
            if (hasNormalText || hasParanoidText)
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

        onDialogueCompleteCallback = onComplete;
        onLineStartedCallback = onLineStarted;
        activeSpeakerNpc = speakerNpc;
        activeDialogueFaceMode = (dialogueFaceMode != DialogueFacePlayerMode.FollowNPCSetting)
            ? dialogueFaceMode
            : defaultFacePlayerMode;

        isOpen = true;
        ignoreInputUntilFrame = Time.frameCount + 1;

        SetTouchUIVisible(false);

        dialogueCanvasGroup.blocksRaycasts = true;
        dialogueCanvasGroup.interactable = true;

        DisplayNextLine();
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

        DialogueLine line = lineQueue.Dequeue();

        bool isParanoidMode = IsParanoidActive();
        currentFullText = (isParanoidMode && !string.IsNullOrWhiteSpace(line.paranoidContent))
            ? line.paranoidContent
            : line.content;

        bool hasSpeaker = !string.IsNullOrWhiteSpace(line.speakerName);
        if (speakerBadgeObj != null) speakerBadgeObj.SetActive(hasSpeaker);
        if (speakerNameText != null && hasSpeaker) speakerNameText.text = line.speakerName;

        // 播放 NPC 對應語音（並套用當前視知覺音效濾波）
        if (PerceptualAudioManager.Instance != null)
        {
            PerceptualAudioManager.Instance.PlayNpcVoice(line.voiceClip);
        }

        // 解析此句台詞的最終面向規則：單句設定 > 整段對話設定 > NPC 自身設定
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
            dialogueBodyText.ForceMeshUpdate();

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

        bool isTouchEnabled = PlayerPrefs.GetInt("TouchEnabled", 1) == 1;
        SetTouchUIVisible(isTouchEnabled);

        onLineStartedCallback = null;
        Action callback = onDialogueCompleteCallback;
        onDialogueCompleteCallback = null;
        callback?.Invoke();
    }

    private bool IsParanoidActive()
    {
        return VisualEffectManager.IsParanoidGlobalActive ||
               PlayerPrefs.GetInt("SelectedDefect", 0) == 9;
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