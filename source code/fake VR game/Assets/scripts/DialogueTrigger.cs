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

public class DialogueTrigger : MonoBehaviour
{
    [Header("預設對話內容（當無特定障礙覆寫時播放）")]
    public List<DialogueLine> defaultDialogueLines = new List<DialogueLine>();

    [Header("視知覺障礙專屬對話回饋（依當前體驗模式自動切換台詞）")]
    public List<DefectDialogueOverride> defectDialogueOverrides = new List<DefectDialogueOverride>();

    [Header("對話結束後觸發事件（例如連接 TaskManager.CompleteCurrentStep）")]
    public UnityEvent onDialogueFinished;

    public void TriggerDialogue()
    {
        DialogueManager mgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindFirstObjectByType<DialogueManager>(FindObjectsInactive.Include);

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

        mgr.StartDialogue(linesToPlay, () =>
        {
            onDialogueFinished?.Invoke();
        });
    }

    private List<DialogueLine> ResolveDialogueLines()
    {
        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);

        for (int i = 0; i < defectDialogueOverrides.Count; i++)
        {
            var ov = defectDialogueOverrides[i];
            if (ov != null && ov.defectId == currentDefect && ov.customLines != null && ov.customLines.Count > 0)
            {
                return ov.customLines;
            }
        }

        return defaultDialogueLines;
    }
}