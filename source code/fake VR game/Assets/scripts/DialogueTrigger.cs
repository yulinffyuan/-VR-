using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[System.Serializable]
public class DefectDialogueOverride
{
    [Tooltip("對應 SelectedDefect 編號 (0:正常, 1:色盲, 2:近視, 3:偏頭痛, 4:K他命, 5:遠視, 6:蘑菇, 7:ReversePhi, 8:黃斑部)")]
    public int defectId;
    public List<DialogueLine> customLines = new List<DialogueLine>();
}

[System.Serializable]
public class DialogueStageGroup
{
    [Tooltip("階段備註名稱（方便編輯辨識，例如：階段0_初次導覽、階段1_任務提醒）")]
    public string stageNote = "對話階段";
    public List<DialogueLine> stageLines = new List<DialogueLine>();
}

public class DialogueTrigger : MonoBehaviour
{
    [Header("預設對話內容（階段 0 或無多階段設定時播放）")]
    public List<DialogueLine> defaultDialogueLines = new List<DialogueLine>();

    [Header("多階段對話設定（選填：隨互動進度切換整組對話與動畫）")]
    [Tooltip("若填入多個階段，可透過 AdvanceDialogueStage() 或 SetDialogueStage(int) 切換")]
    public List<DialogueStageGroup> dialogueStages = new List<DialogueStageGroup>();
    [Tooltip("勾選後，每次講完當前階段對話並關閉視窗時，自動推進到下一個階段（停留在最後一階）")]
    public bool autoAdvanceStageOnFinish = false;

    [Header("視知覺障礙專屬對話回饋（優先權最高，依當前體驗模式自動切換）")]
    public List<DefectDialogueOverride> defectDialogueOverrides = new List<DefectDialogueOverride>();

    [Header("對話結束後觸發事件（例如連接 TaskManager.CompleteCurrentStep）")]
    public UnityEvent onDialogueFinished;

    private int currentStageIndex = 0;
    private NPCBehaviorController npcController;

    void Awake()
    {
        npcController = GetComponent<NPCBehaviorController>();
    }

    public void TriggerDialogue()
    {
        DialogueManager mgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        if (mgr == null)
        {
            Debug.LogError("[DialogueTrigger] 場景中找不到 DialogueManager！請確認 GameManager 上有掛載 DialogueManager 腳本。");
            return;
        }

        if (!mgr.gameObject.activeInHierarchy)
            mgr.gameObject.SetActive(true);

        if (DialogueManager.IsDialogueOpen) return;

        List<DialogueLine> linesToPlay = ResolveDialogueLines();
        if (linesToPlay == null || linesToPlay.Count == 0)
        {
            Debug.LogWarning($"[DialogueTrigger] 物件「{gameObject.name}」沒有設定任何對話內容！");
            return;
        }

        if (npcController == null)
            npcController = GetComponent<NPCBehaviorController>();

        mgr.StartDialogue(
            linesToPlay,
            onComplete: () =>
            {
                if (npcController != null)
                    npcController.StopTalking();

                if (autoAdvanceStageOnFinish && dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
                    currentStageIndex++;

                onDialogueFinished?.Invoke();
            },
            onLineStarted: (line) =>
            {
                if (npcController != null)
                    npcController.ApplyDialogueLine(line);
            }
        );
    }

    /// <summary>
    /// 推進到下一個對話階段（可綁定於任務完成事件或 UnityEvent）
    /// </summary>
    public void AdvanceDialogueStage()
    {
        if (dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
        {
            currentStageIndex++;
        }
    }

    /// <summary>
    /// 直接指定切換到第幾個對話階段（0 = 第一階段）
    /// </summary>
    public void SetDialogueStage(int stageIndex)
    {
        if (dialogueStages == null || dialogueStages.Count == 0) return;
        currentStageIndex = Mathf.Clamp(stageIndex, 0, dialogueStages.Count - 1);
    }

    private List<DialogueLine> ResolveDialogueLines()
    {
        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);

        // 1. 優先檢查當前視知覺障礙模式的專屬台詞
        if (defectDialogueOverrides != null)
        {
            for (int i = 0; i < defectDialogueOverrides.Count; i++)
            {
                var ov = defectDialogueOverrides[i];
                if (ov != null && ov.defectId == currentDefect && ov.customLines != null && ov.customLines.Count > 0)
                {
                    return ov.customLines;
                }
            }
        }

        // 2. 其次檢查多階段對話清單
        if (dialogueStages != null && dialogueStages.Count > 0)
        {
            int idx = Mathf.Clamp(currentStageIndex, 0, dialogueStages.Count - 1);
            if (dialogueStages[idx] != null && dialogueStages[idx].stageLines != null && dialogueStages[idx].stageLines.Count > 0)
            {
                return dialogueStages[idx].stageLines;
            }
        }

        // 3. 回傳預設對話
        return defaultDialogueLines;
    }
}