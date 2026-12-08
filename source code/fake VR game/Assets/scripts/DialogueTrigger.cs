using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public enum DialogueTaskActionType
{
    None = 0,                 // 對話結束後不推進任何任務步驟（純對話 / 給線索）
    CompleteCurrentStep = 1,  // 對話結束後完成當前正在進行的任務步驟
    CompleteSpecificStep = 2  // 對話結束後完成指定的任務步驟編號（需正好處於該步驟）
}

[System.Serializable]
public class DefectDialogueOverride
{
    [Tooltip("對應 SelectedDefect 編號 (0:正常, 1:色盲, 2:近視, 3:偏頭痛, 4:K他命, 5:遠視, 6:蘑菇, 7:ReversePhi, 8:黃斑部)")]
    public int defectId;

    [Tooltip("此視知覺模式專屬台詞（若留空，則會自動沿用上方的預設對話，僅套用下方的任務完成 Preset）")]
    public List<DialogueLine> customLines = new List<DialogueLine>();

    [Header("此視知覺模式專屬：對話結束後任務完成 Preset")]
    [Tooltip("選擇此視知覺模式下，對話結束後要如何處理 TaskManager 任務進度")]
    public DialogueTaskActionType taskAction = DialogueTaskActionType.None;
    [Tooltip("當 Task Action 設為 CompleteSpecificStep 時，要完成的步驟索引（0 = 第一步，1 = 第二步）")]
    public int specificStepIndex = 0;
    [Tooltip("勾選後，此模式的任務推進只會在第一次講完話時執行一次，避免重複對話誤推進後續步驟")]
    public bool onlyCompleteOnce = true;

    [Header("此視知覺模式專屬：額外結束事件（選填）")]
    public UnityEvent onDefectDialogueFinished;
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
    [Header("NPC 面向玩家規則（與 NPCBehaviorController 連動，不衝突）")]
    [Tooltip("整段對話的面向玩家設定（預設 FollowNPCSetting = 依 NPC 自身設定；單句台詞若有單獨設定則以單句為準）")]
    public DialogueFacePlayerMode dialogueFacePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

    [Header("預設對話內容（階段 0 或無多階段設定時播放）")]
    public List<DialogueLine> defaultDialogueLines = new List<DialogueLine>();

    [Header("預設對話結束任務 Preset（當下方清單未針對當前視知覺模式單獨設定時套用）")]
    public DialogueTaskActionType defaultTaskAction = DialogueTaskActionType.None;
    [Tooltip("當 Default Task Action 設為 CompleteSpecificStep 時，要完成的步驟索引（0 = 第一步，1 = 第二步）")]
    public int defaultSpecificStepIndex = 0;
    [Tooltip("勾選後，預設任務推進只會在第一次講完話時執行一次")]
    public bool defaultOnlyCompleteOnce = true;

    [Header("多階段對話設定（選填：隨互動進度切換整組對話與動畫）")]
    public List<DialogueStageGroup> dialogueStages = new List<DialogueStageGroup>();
    public bool autoAdvanceStageOnFinish = false;

    [Header("視知覺障礙專屬對話與任務完成 Preset（優先權最高，依當前體驗模式自動切換）")]
    public List<DefectDialogueOverride> defectDialogueOverrides = new List<DefectDialogueOverride>();

    [Header("通用對話結束後觸發事件（所有模式皆會觸發，選填）")]
    public UnityEvent onDialogueFinished;

    private int currentStageIndex = 0;
    private NPCBehaviorController npcController;
    private readonly HashSet<int> completedOverrideDefects = new HashSet<int>();
    private bool hasCompletedDefaultTask = false;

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

        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
        DefectDialogueOverride matchedOverride = FindOverrideForDefect(currentDefect);

        List<DialogueLine> linesToPlay = ResolveDialogueLines(matchedOverride);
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
                if (autoAdvanceStageOnFinish && dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
                    currentStageIndex++;

                // 1. 優先執行該視知覺模式專屬的任務完成 Preset（或預設任務 Preset）
                ExecuteTaskPreset(currentDefect, matchedOverride);

                // 2. 觸發該視知覺模式專屬的額外事件
                if (matchedOverride != null)
                {
                    matchedOverride.onDefectDialogueFinished?.Invoke();
                }

                // 3. 觸發通用結束事件
                onDialogueFinished?.Invoke();
            },
            onLineStarted: null,
            speakerNpc: npcController,
            dialogueFaceMode: dialogueFacePlayerMode
        );
    }

    private void ExecuteTaskPreset(int currentDefect, DefectDialogueOverride matchedOverride)
    {
        DialogueTaskActionType actionToRun;
        int stepIdx;
        bool onceOnly;

        if (matchedOverride != null)
        {
            if (matchedOverride.onlyCompleteOnce && completedOverrideDefects.Contains(currentDefect))
                return;

            actionToRun = matchedOverride.taskAction;
            stepIdx = matchedOverride.specificStepIndex;
            onceOnly = matchedOverride.onlyCompleteOnce;
        }
        else
        {
            if (defaultOnlyCompleteOnce && hasCompletedDefaultTask)
                return;

            actionToRun = defaultTaskAction;
            stepIdx = defaultSpecificStepIndex;
            onceOnly = defaultOnlyCompleteOnce;
        }

        if (actionToRun == DialogueTaskActionType.None) return;

        TaskManager taskMgr = TaskManager.Instance != null
            ? TaskManager.Instance
            : FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);

        if (taskMgr == null)
        {
            Debug.LogWarning($"[DialogueTrigger] 物件「{gameObject.name}」嘗試推進任務，但場景中找不到 TaskManager！");
            return;
        }

        if (actionToRun == DialogueTaskActionType.CompleteCurrentStep)
        {
            taskMgr.CompleteCurrentStep();
        }
        else if (actionToRun == DialogueTaskActionType.CompleteSpecificStep && stepIdx >= 0)
        {
            taskMgr.CompleteSpecificStep(stepIdx);
        }

        if (onceOnly)
        {
            if (matchedOverride != null)
                completedOverrideDefects.Add(currentDefect);
            else
                hasCompletedDefaultTask = true;
        }
    }

    /// <summary>
    /// 重置任務完成鎖定狀態（若需要重新測試或重置關卡時可呼叫）
    /// </summary>
    public void ResetTaskCompletionState()
    {
        completedOverrideDefects.Clear();
        hasCompletedDefaultTask = false;
    }

    public void AdvanceDialogueStage()
    {
        if (dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
        {
            currentStageIndex++;
        }
    }

    public void SetDialogueStage(int stageIndex)
    {
        if (dialogueStages == null || dialogueStages.Count == 0) return;
        currentStageIndex = Mathf.Clamp(stageIndex, 0, dialogueStages.Count - 1);
    }

    private DefectDialogueOverride FindOverrideForDefect(int defectId)
    {
        if (defectDialogueOverrides == null) return null;
        for (int i = 0; i < defectDialogueOverrides.Count; i++)
        {
            var ov = defectDialogueOverrides[i];
            if (ov != null && ov.defectId == defectId)
                return ov;
        }
        return null;
    }

    private List<DialogueLine> ResolveDialogueLines(DefectDialogueOverride matchedOverride)
    {
        // 1. 若該模式有填寫專屬台詞，優先使用
        if (matchedOverride != null && matchedOverride.customLines != null && matchedOverride.customLines.Count > 0)
        {
            return matchedOverride.customLines;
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

        // 3. 最後回傳預設對話（即使 matchedOverride 存在但 Custom Lines 留空，也會自動沿用預設對話並套用該模式的任務 Preset）
        return defaultDialogueLines;
    }
}