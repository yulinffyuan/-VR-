using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

public enum DialogueTaskActionType
{
    None = 0,                 // 對話結束後不推進任何任務步驟（純對話 / 給線索）
    CompleteCurrentStep = 1,  // 對話結束後完成當前正在進行的任務步驟
    CompleteSpecificStep = 2  // 對話結束後完成指定的任務步驟編號
}

[System.Serializable]
public class DefectDialogueOverride
{
    [Tooltip("對應 SelectedDefect 編號 (0:正常, 1:色盲, 2:近視, 3:偏頭痛, 4:大麻, 5:遠視, 6:LSD, 7:ReversePhi, 8:黃斑部)")]
    public int defectId;

    [Header("1. 任務步驟門檻設定（防止玩家偷跑提早觸發）")]
    [Tooltip("勾選後，玩家必須到達指定的任務步驟才會觸發「任務目標對話」與結算；未達步驟前會改播「未達步驟對話」")]
    public bool requireSpecificStep = true;
    [Tooltip("需要玩家目前進行到此步驟索引（0 = 第 1 步，1 = 第 2 步，2 = 第 3 步）")]
    public int requiredStepIndex = 0;

    [Header("2. 兩套對話內容（依玩家是否到達指定步驟自動切換）")]
    [Tooltip("【第一套：未達任務指定步驟時】玩家提早找 NPC 對話（偷跑）時播放的台詞；結束後不會推進任務")]
    public List<DialogueLine> notReadyLines = new List<DialogueLine>();

    [FormerlySerializedAs("customLines")]
    [Tooltip("【第二套：已達任務指定步驟時】玩家正好處於指定步驟時播放的任務目標對話（若留空則沿用上方預設對話）")]
    public List<DialogueLine> targetStepLines = new List<DialogueLine>();

    [Tooltip("【選填：已完成該步驟後】玩家完成此步驟後再次對話時播放的台詞（留空則沿用第二套對話，且不會重複推進任務）")]
    public List<DialogueLine> completedStepLines = new List<DialogueLine>();

    [Header("3. 已達步驟對話結束後：任務完成 Preset")]
    [Tooltip("僅在「已達任務指定步驟」並播完第二套對話後執行")]
    public DialogueTaskActionType taskAction = DialogueTaskActionType.CompleteCurrentStep;
    [Tooltip("當 Task Action 設為 CompleteSpecificStep 時，要完成的步驟索引（0 = 第一步，1 = 第二步）")]
    public int specificStepIndex = 0;
    [Tooltip("勾選後，此模式的任務推進只會在第一次完成目標對話時執行一次")]
    public bool onlyCompleteOnce = true;

    [Header("4. 已達步驟對話結束後：額外事件（選填）")]
    public UnityEvent onDefectDialogueFinished;

    // 保留相容性屬性，確保其他腳本（如 ClassroomDeskRandomizer）存取 customLines 時正常運作
    public List<DialogueLine> customLines
    {
        get => targetStepLines;
        set => targetStepLines = value;
    }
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
    private enum StepGateStatus
    {
        NotReadyYet,     // 尚未到達指定任務步驟（玩家偷跑）
        ReadyAtTarget,   // 正好處於指定任務步驟（或未啟用步驟限制）
        AlreadyCompleted // 已經超過指定任務步驟（或整個任務已全數完成）
    }

    [Header("NPC 面向玩家規則（與 NPCBehaviorController 連動，不衝突）")]
    [Tooltip("整段對話的面向玩家設定（預設 FollowNPCSetting = 依 NPC 自身設定；單句台詞若有單獨設定則以單句為準）")]
    public DialogueFacePlayerMode dialogueFacePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

    [Header("預設對話與步驟限制（當下方清單未針對當前視知覺模式單獨設定時套用）")]
    public bool defaultRequireSpecificStep = false;
    public int defaultRequiredStepIndex = 0;
    [Tooltip("預設模式下，未達指定步驟時播放的台詞")]
    public List<DialogueLine> defaultNotReadyLines = new List<DialogueLine>();
    [Tooltip("預設對話內容（已達指定步驟或未啟用步驟限制時播放）")]
    public List<DialogueLine> defaultDialogueLines = new List<DialogueLine>();

    [Header("預設對話結束任務 Preset")]
    public DialogueTaskActionType defaultTaskAction = DialogueTaskActionType.None;
    public int defaultSpecificStepIndex = 0;
    public bool defaultOnlyCompleteOnce = true;

    [Header("多階段對話設定（選填：隨互動進度切換整組對話與動畫）")]
    public List<DialogueStageGroup> dialogueStages = new List<DialogueStageGroup>();
    public bool autoAdvanceStageOnFinish = false;

    [Header("視知覺障礙專屬對話與任務完成 Preset（優先權最高，依當前體驗模式自動切換）")]
    public List<DefectDialogueOverride> defectDialogueOverrides = new List<DefectDialogueOverride>();

    [Header("通用對話結束後觸發事件（選填）")]
    [Tooltip("勾選後，只有當玩家「已達指定任務步驟」講完正式對話時才會觸發下方通用事件，防止偷跑誤觸發小遊戲")]
    public bool invokeGeneralEventOnlyWhenReady = true;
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
        if (currentDefect == VisualEffectManager.CannabisDefectId &&
            TryGetComponent(out BallCatchingChallenge challenge) && challenge.IsRunning) return;

        // 舊任務的專屬台詞與 UnityEvent 仍留在場景中，模式 9 只提供一般互動。
        bool groupMode = currentDefect == VisualEffectManager.GroupDefectId;
        DefectDialogueOverride matchedOverride = groupMode ? null : FindOverrideForDefect(currentDefect);

        // 1. 判定目前玩家相對於此對話的任務步驟狀態
        StepGateStatus gateStatus = EvaluateStepGateStatus(matchedOverride);

        // 2. 依據步驟狀態決定要播放「未達步驟對話」或「已達步驟任務對話」
        List<DialogueLine> linesToPlay = ResolveDialogueLines(matchedOverride, gateStatus);
        if (linesToPlay == null || linesToPlay.Count == 0)
        {
            Debug.LogWarning($"[DialogueTrigger] 物件「{gameObject.name}」在狀態 {gateStatus} 下沒有設定任何可播放的對話內容！");
            return;
        }

        if (npcController == null)
            npcController = GetComponent<NPCBehaviorController>();

        mgr.StartDialogue(
            linesToPlay,
            onComplete: () =>
            {
                if (groupMode) return;
                // 只有在「已達指定步驟」時，才推進階段、結算任務與觸發正式事件
                if (gateStatus == StepGateStatus.ReadyAtTarget)
                {
                    if (autoAdvanceStageOnFinish && dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
                        currentStageIndex++;

                    ExecuteTaskPreset(currentDefect, matchedOverride);

                    if (matchedOverride != null)
                        matchedOverride.onDefectDialogueFinished?.Invoke();

                    onDialogueFinished?.Invoke();
                }
                else if (!invokeGeneralEventOnlyWhenReady)
                {
                    onDialogueFinished?.Invoke();
                }
            },
            onLineStarted: null,
            speakerNpc: npcController,
            dialogueFaceMode: dialogueFacePlayerMode
        );
    }

    private StepGateStatus EvaluateStepGateStatus(DefectDialogueOverride matchedOverride)
    {
        bool requireStep = matchedOverride != null
            ? matchedOverride.requireSpecificStep
            : defaultRequireSpecificStep;

        if (!requireStep)
            return StepGateStatus.ReadyAtTarget;

        int requiredStep = matchedOverride != null
            ? matchedOverride.requiredStepIndex
            : defaultRequiredStepIndex;

        if (requiredStep < 0)
            return StepGateStatus.ReadyAtTarget;

        TaskManager taskMgr = TaskManager.Instance != null
            ? TaskManager.Instance
            : FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);

        if (taskMgr == null)
        {
            Debug.LogWarning($"[DialogueTrigger] 物件「{gameObject.name}」啟用了步驟限制，但場景中找不到 TaskManager，已暫時放行。");
            return StepGateStatus.ReadyAtTarget;
        }

        if (taskMgr.IsTaskCompleted)
            return StepGateStatus.AlreadyCompleted;

        int currentStep = taskMgr.CurrentStepIndex;
        if (currentStep < 0)
            return StepGateStatus.AlreadyCompleted;

        if (currentStep < requiredStep)
            return StepGateStatus.NotReadyYet;

        if (currentStep > requiredStep)
            return StepGateStatus.AlreadyCompleted;

        return StepGateStatus.ReadyAtTarget;
    }

    private List<DialogueLine> ResolveDialogueLines(DefectDialogueOverride matchedOverride, StepGateStatus gateStatus)
    {
        // A. 未達指定任務步驟（玩家偷跑）：優先播放第一套「未達步驟對話」
        if (gateStatus == StepGateStatus.NotReadyYet)
        {
            if (matchedOverride != null && matchedOverride.notReadyLines != null && matchedOverride.notReadyLines.Count > 0)
                return matchedOverride.notReadyLines;

            if (defaultNotReadyLines != null && defaultNotReadyLines.Count > 0)
                return defaultNotReadyLines;

            // 若未填寫未達步驟台詞，回傳安全預設提醒（且結束後不會推進任務）
            return new List<DialogueLine>
            {
                new DialogueLine
                {
                    speakerName = "提示",
                    content = "現在還不是進行這項目標的時候，先完成目前的任務步驟再過來吧。"
                }
            };
        }

        // B. 已完成該步驟後再次對話：若有填寫完成後台詞則優先播放
        if (gateStatus == StepGateStatus.AlreadyCompleted)
        {
            if (matchedOverride != null && matchedOverride.completedStepLines != null && matchedOverride.completedStepLines.Count > 0)
                return matchedOverride.completedStepLines;
        }

        // C. 已達指定步驟（正式任務目標對話）：播放第二套對話
        if (matchedOverride != null && matchedOverride.targetStepLines != null && matchedOverride.targetStepLines.Count > 0)
        {
            return matchedOverride.targetStepLines;
        }

        if (dialogueStages != null && dialogueStages.Count > 0)
        {
            int idx = Mathf.Clamp(currentStageIndex, 0, dialogueStages.Count - 1);
            if (dialogueStages[idx] != null && dialogueStages[idx].stageLines != null && dialogueStages[idx].stageLines.Count > 0)
            {
                return dialogueStages[idx].stageLines;
            }
        }

        return defaultDialogueLines;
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
}
