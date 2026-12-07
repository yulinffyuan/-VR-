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
    [Header("NPC 面向玩家規則（與 NPCBehaviorController 連動，不衝突）")]
    [Tooltip("整段對話的面向玩家設定（預設 FollowNPCSetting = 依 NPC 自身設定；單句台詞若有單獨設定則以單句為準）")]
    public DialogueFacePlayerMode dialogueFacePlayerMode = DialogueFacePlayerMode.FollowNPCSetting;

    [Header("預設對話內容（階段 0 或無多階段設定時播放）")]
    public List<DialogueLine> defaultDialogueLines = new List<DialogueLine>();

    [Header("多階段對話設定（選填：隨互動進度切換整組對話與動畫）")]
    public List<DialogueStageGroup> dialogueStages = new List<DialogueStageGroup>();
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
                if (autoAdvanceStageOnFinish && dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
                    currentStageIndex++;

                onDialogueFinished?.Invoke();
            },
            onLineStarted: null,
            speakerNpc: npcController,
            dialogueFaceMode: dialogueFacePlayerMode
        );

        // 若未來改為在對話結束時才推進階段，保留原本邏輯於完成回呼中執行
        if (autoAdvanceStageOnFinish && dialogueStages != null && currentStageIndex < dialogueStages.Count - 1)
        {
            // 改由 onComplete 推進，避免對話中途提前跳階
        }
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

    private List<DialogueLine> ResolveDialogueLines()
    {
        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);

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
}