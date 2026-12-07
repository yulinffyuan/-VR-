using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

#if UNITY_EDITOR
using UnityEditor;
#endif

[System.Serializable]
public class DefectTriggerOverride
{
    [Tooltip("對應的視知覺障礙編號（0:正常, 1:色盲, 2:近視, 3:偏頭痛, 4:K他命, 5:遠視, 6:蘑菇, 7:ReversePhi, 8:黃斑部）")]
    public int defectId = 0;

    [Tooltip("取消勾選則此障礙模式下完全忽略這個觸發點（不觸發、也不跳未準備提示）")]
    public bool enabledInThisMode = true;

    [Header("此模式下的任務步驟與導引設定")]
    [Tooltip("此模式下對應 TaskManager 的第幾個步驟（0 = 第一步驟，1 = 第二步驟，2 = 第三步驟）")]
    public int targetStepIndex = 0;
    [Tooltip("是否自動將此觸發點註冊為該模式與步驟的導引目標")]
    public bool autoBindWaypoint = true;
    [Tooltip("是否啟用隔牆導引標記追蹤此位置")]
    public bool showThroughWallGuide = true;
    [Tooltip("勾選後，在正確步驟完成觸發一次後即失效")]
    public bool triggerOnce = true;

    [Header("此模式下的「未到達步驟（提早踩點）」提示")]
    [Tooltip("勾選後，在尚未到達 Target Step Index 前進入此區域，會跳出未準備提示且不推進任務")]
    public bool showNotReadyMessage = true;
    [Tooltip("提早踩點時播放的台詞（留空則顯示預設內心獨白）")]
    public List<DialogueLine> notReadyDialogueLines = new List<DialogueLine>();

    [Header("此模式下的「到達正確步驟」正式對話")]
    [Tooltip("勾選後，到達指定步驟踏入此區域時會自動彈出正式對話框")]
    public bool triggerDialogueOnEnter = true;
    [Tooltip("勾選後，等玩家看完並關閉對話框才推進任務步驟；取消則踏入瞬間立即完成")]
    public bool completeTaskAfterDialogue = true;
    [Tooltip("到達正確步驟時播放的正式台詞")]
    public List<DialogueLine> inlineDialogueLines = new List<DialogueLine>();

    [Header("此模式下的額外自訂事件（選填）")]
    public UnityEvent onPlayerEnter;
}

[RequireComponent(typeof(Collider))]
public class TaskTriggerPoint : MonoBehaviour
{
    private struct ActiveTriggerRule
    {
        public bool isValid;
        public int targetStepIndex;
        public bool triggerOnce;
        public bool showNotReadyMessage;
        public List<DialogueLine> notReadyDialogueLines;
        public bool triggerDialogueOnEnter;
        public bool completeTaskAfterDialogue;
        public List<DialogueLine> inlineDialogueLines;
        public UnityEvent onPlayerEnter;
    }

    [Header("1. 預設任務與空間導引設定（未在下方清單單獨覆寫的模式會套用此區）")]
    [Tooltip("勾選後，遊戲啟動時會自動將此觸發點註冊為 TaskManager 對應步驟的導引目標")]
    public bool autoBindToTaskManager = true;
    [Tooltip("預設對應的視知覺障礙編號（設為 -1 則代表所有未在下方清單覆寫的模式皆適用）")]
    public int targetDefectId = -1;
    [Tooltip("預設對應 TaskManager 的第幾個步驟（0 = 第一步驟，1 = 第二步驟，2 = 第三步驟）")]
    public int targetStepIndex = 0;
    [Tooltip("是否啟用隔牆導引標記追蹤此位置")]
    public bool showThroughWallGuide = true;
    [Tooltip("導引標記相對於觸發點中心的懸浮高度（公尺），避免圖示貼在地板上")]
    public float waypointHeightOffset = 1.2f;

    [Header("2. 預設觸發條件設定")]
    [Tooltip("勾選後，在正確步驟完成觸發一次後即失效，不會重複觸發")]
    public bool triggerOnce = true;

    [Header("3. 預設「未到達任務階段」提早觸發提示")]
    [Tooltip("勾選後，若玩家在尚未到達 Target Step Index 前就進入此區域，會跳出提示訊息且不推進任務")]
    public bool showNotReadyMessage = true;
    [Tooltip("提早踩點時播放的台詞（若留空，會自動顯示預設的內心獨白提醒）")]
    public List<DialogueLine> notReadyDialogueLines = new List<DialogueLine>();
    [Tooltip("提早觸發提示的冷卻秒數，避免玩家站在感應區邊緣時連續彈出對話")]
    public float notReadyCooldown = 3f;

    [Header("4. 預設「到達正確任務階段」對話設定")]
    [Tooltip("勾選後，玩家在正確任務階段踏入此區域時會自動彈出對話框")]
    public bool triggerDialogueOnEnter = false;
    [Tooltip("勾選後，會等玩家看完並關閉對話框才推進任務步驟；取消勾選則踏入瞬間立即完成任務")]
    public bool completeTaskAfterDialogue = true;
    [Tooltip("直接在此填寫到達時播放的台詞（若同物件上有掛載 DialogueTrigger 且此欄留空，則會使用 DialogueTrigger 的設定）")]
    public List<DialogueLine> inlineDialogueLines = new List<DialogueLine>();

    [Header("5. 預設額外自訂事件（選填）")]
    public UnityEvent onPlayerEnter;

    [Header("6. 各視知覺模式專屬規則覆寫（優先權最高，可為不同障礙設定不同步驟與對話）")]
    public List<DefectTriggerOverride> defectOverrides = new List<DefectTriggerOverride>();

    private bool hasTriggered = false;
    private bool hasShownNotReadyInCurrentStay = false;
    private float lastNotReadyTime = -999f;
    private TaskManager cachedTaskManager;

    void Awake()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;

        cachedTaskManager = ResolveTaskManager();

        if (autoBindToTaskManager)
        {
            BindAsTaskWaypoint(isEditorPreview: false);
        }
    }

    [ContextMenu("立即綁定至 TaskManager 導引點")]
    public void BindInEditor()
    {
        cachedTaskManager = ResolveTaskManager();
        BindAsTaskWaypoint(isEditorPreview: true);
    }

    public void BindAsTaskWaypoint(bool isEditorPreview)
    {
        if (cachedTaskManager == null || cachedTaskManager.taskProfiles == null) return;

        Transform anchor = GetOrCreateWaypointAnchor();

        // 1. 綁定預設規則指定的模式（若有設定特定 targetDefectId 且未被覆寫清單停用）
        if (targetDefectId >= 0)
        {
            DefectTriggerOverride existingOv = FindOverrideForDefect(targetDefectId);
            if (existingOv == null)
            {
                AssignWaypointToProfile(targetDefectId, targetStepIndex, anchor, showThroughWallGuide);
            }
        }

        // 2. 綁定所有在 Defect Overrides 清單中啟用的視知覺模式導引點
        if (defectOverrides != null)
        {
            for (int i = 0; i < defectOverrides.Count; i++)
            {
                var ov = defectOverrides[i];
                if (ov != null && ov.defectId >= 0 && ov.enabledInThisMode && ov.autoBindWaypoint)
                {
                    AssignWaypointToProfile(ov.defectId, ov.targetStepIndex, anchor, ov.showThroughWallGuide);
                }
            }
        }

#if UNITY_EDITOR
        if (isEditorPreview && !Application.isPlaying && cachedTaskManager != null)
        {
            EditorUtility.SetDirty(cachedTaskManager);
        }
#endif
    }

    private void AssignWaypointToProfile(int defectId, int stepIndex, Transform anchor, bool throughWall)
    {
        for (int i = 0; i < cachedTaskManager.taskProfiles.Count; i++)
        {
            var profile = cachedTaskManager.taskProfiles[i];
            if (profile != null && profile.defectId == defectId)
            {
                if (profile.steps != null && stepIndex >= 0 && stepIndex < profile.steps.Count && profile.steps[stepIndex] != null)
                {
                    profile.steps[stepIndex].waypointTarget = anchor;
                    profile.steps[stepIndex].showThroughWallGuide = throughWall;
                    Debug.Log($"[TaskTriggerPoint] 已將「{gameObject.name}」設為模式 {defectId} 步驟 {stepIndex} 的任務導引點。");
                }
                else
                {
                    Debug.LogWarning($"[TaskTriggerPoint] 「{gameObject.name}」的 Target Step Index ({stepIndex}) 超出模式 {defectId} 的步驟數量。");
                }
                break;
            }
        }
    }

    void OnTriggerEnter(Collider other)
    {
        EvaluatePlayerPresence(other, isInitialEnter: true);
    }

    void OnTriggerStay(Collider other)
    {
        EvaluatePlayerPresence(other, isInitialEnter: false);
    }

    void OnTriggerExit(Collider other)
    {
        if (!IsPlayerCollider(other)) return;
        hasShownNotReadyInCurrentStay = false;
    }

    private void EvaluatePlayerPresence(Collider other, bool isInitialEnter)
    {
        if (!IsPlayerCollider(other)) return;

        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
        ActiveTriggerRule rule = ResolveRuleForDefect(currentDefect);
        if (!rule.isValid) return;

        if (hasTriggered && rule.triggerOnce) return;

        // 檢查目前的任務階段進度
        if (rule.targetStepIndex >= 0)
        {
            if (cachedTaskManager == null)
                cachedTaskManager = ResolveTaskManager();

            if (cachedTaskManager != null)
            {
                if (cachedTaskManager.IsTaskCompleted) return;

                int currentStep = cachedTaskManager.CurrentStepIndex;
                if (currentStep > rule.targetStepIndex) return;

                // 尚未到達指定任務階段：跳出該模式專屬的提早踩點提示，不鎖死 hasTriggered，也不推進任務
                if (currentStep >= 0 && currentStep < rule.targetStepIndex)
                {
                    if (isInitialEnter && !hasShownNotReadyInCurrentStay)
                    {
                        TryShowNotReadyDialogue(rule);
                    }
                    return;
                }
            }
        }

        // 正確到達指定任務階段：執行正式觸發
        if (DialogueManager.IsDialogueOpen) return;

        hasTriggered = true;
        rule.onPlayerEnter?.Invoke();

        if (rule.triggerDialogueOnEnter)
        {
            HandleDialogueAndTaskCompletion(rule);
        }
        else
        {
            CompleteTargetStep(rule.targetStepIndex);
        }
    }

    private ActiveTriggerRule ResolveRuleForDefect(int defectId)
    {
        DefectTriggerOverride ov = FindOverrideForDefect(defectId);
        if (ov != null)
        {
            if (!ov.enabledInThisMode)
                return new ActiveTriggerRule { isValid = false };

            return new ActiveTriggerRule
            {
                isValid = true,
                targetStepIndex = ov.targetStepIndex,
                triggerOnce = ov.triggerOnce,
                showNotReadyMessage = ov.showNotReadyMessage,
                notReadyDialogueLines = ov.notReadyDialogueLines,
                triggerDialogueOnEnter = ov.triggerDialogueOnEnter,
                completeTaskAfterDialogue = ov.completeTaskAfterDialogue,
                inlineDialogueLines = ov.inlineDialogueLines,
                onPlayerEnter = ov.onPlayerEnter
            };
        }

        // 未在覆寫清單中找到時，檢查預設規則是否接受此模式
        if (targetDefectId >= 0 && defectId != targetDefectId)
            return new ActiveTriggerRule { isValid = false };

        return new ActiveTriggerRule
        {
            isValid = true,
            targetStepIndex = targetStepIndex,
            triggerOnce = triggerOnce,
            showNotReadyMessage = showNotReadyMessage,
            notReadyDialogueLines = notReadyDialogueLines,
            triggerDialogueOnEnter = triggerDialogueOnEnter,
            completeTaskAfterDialogue = completeTaskAfterDialogue,
            inlineDialogueLines = inlineDialogueLines,
            onPlayerEnter = onPlayerEnter
        };
    }

    private DefectTriggerOverride FindOverrideForDefect(int defectId)
    {
        if (defectOverrides == null) return null;
        for (int i = 0; i < defectOverrides.Count; i++)
        {
            if (defectOverrides[i] != null && defectOverrides[i].defectId == defectId)
                return defectOverrides[i];
        }
        return null;
    }

    private void TryShowNotReadyDialogue(ActiveTriggerRule rule)
    {
        if (!rule.showNotReadyMessage) return;
        if (DialogueManager.IsDialogueOpen) return;
        if (Time.unscaledTime - lastNotReadyTime < notReadyCooldown) return;

        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        if (dlgMgr == null) return;

        hasShownNotReadyInCurrentStay = true;
        lastNotReadyTime = Time.unscaledTime;

        List<DialogueLine> linesToPlay = (rule.notReadyDialogueLines != null && rule.notReadyDialogueLines.Count > 0)
            ? rule.notReadyDialogueLines
            : new List<DialogueLine>
            {
                new DialogueLine
                {
                    speakerName = "內心獨白",
                    content = "似乎還不是來到這裡的時候，先完成目前的任務目標吧。"
                }
            };

        // 僅顯示提醒對話，結束後不呼叫 CompleteTargetStep()，也不將 hasTriggered 設為 true
        dlgMgr.StartDialogue(linesToPlay, speakerNpc: GetComponent<NPCBehaviorController>());
    }

    private void HandleDialogueAndTaskCompletion(ActiveTriggerRule rule)
    {
        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        // 1. 若此模式規則有填寫專屬的 Inline Dialogue Lines，優先播放該組台詞
        if (dlgMgr != null && rule.inlineDialogueLines != null && rule.inlineDialogueLines.Count > 0 && !DialogueManager.IsDialogueOpen)
        {
            int stepToComplete = rule.targetStepIndex;
            if (!rule.completeTaskAfterDialogue)
            {
                CompleteTargetStep(stepToComplete);
            }

            dlgMgr.StartDialogue(
                rule.inlineDialogueLines,
                onComplete: () =>
                {
                    if (rule.completeTaskAfterDialogue)
                    {
                        CompleteTargetStep(stepToComplete);
                    }
                },
                speakerNpc: GetComponent<NPCBehaviorController>()
            );
            return;
        }

        // 2. 其次檢查同物件上是否有掛載 DialogueTrigger
        DialogueTrigger existingTrigger = GetComponent<DialogueTrigger>();
        if (existingTrigger != null)
        {
            int stepToComplete = rule.targetStepIndex;
            if (rule.completeTaskAfterDialogue)
            {
                UnityAction onFinishOnce = null;
                onFinishOnce = () =>
                {
                    existingTrigger.onDialogueFinished.RemoveListener(onFinishOnce);
                    CompleteTargetStep(stepToComplete);
                };
                existingTrigger.onDialogueFinished.AddListener(onFinishOnce);
            }
            else
            {
                CompleteTargetStep(stepToComplete);
            }

            existingTrigger.TriggerDialogue();
            return;
        }

        // 3. 若未設定任何台詞則直接完成該步驟避免卡關
        CompleteTargetStep(rule.targetStepIndex);
    }

    private void CompleteTargetStep(int stepIndex)
    {
        if (cachedTaskManager == null)
            cachedTaskManager = ResolveTaskManager();

        if (cachedTaskManager != null && stepIndex >= 0)
        {
            cachedTaskManager.CompleteSpecificStep(stepIndex);
        }
    }

    public void ResetTrigger()
    {
        hasTriggered = false;
        hasShownNotReadyInCurrentStay = false;
    }

    private bool IsPlayerCollider(Collider other)
    {
        if (other.CompareTag("Player")) return true;
        if (other.GetComponentInParent<PlayerMovement>() != null) return true;
        if (other.GetComponentInParent<CharacterController>() != null) return true;
        return false;
    }

    private TaskManager ResolveTaskManager()
    {
        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            TaskManager mgr = gm.GetComponent<TaskManager>();
            if (mgr != null) return mgr;
        }
        return FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);
    }

    private Transform GetOrCreateWaypointAnchor()
    {
        Transform existing = transform.Find("Waypoint_Anchor");
        if (existing != null)
        {
            existing.localPosition = new Vector3(0f, waypointHeightOffset, 0f);
            return existing;
        }

        GameObject anchor = new GameObject("Waypoint_Anchor");
        anchor.transform.SetParent(transform, false);
        anchor.transform.localPosition = new Vector3(0f, waypointHeightOffset, 0f);
        return anchor.transform;
    }

    void OnDrawGizmos()
    {
        DrawTriggerGizmo(isSelected: false);
    }

    void OnDrawGizmosSelected()
    {
        DrawTriggerGizmo(isSelected: true);
    }

    private void DrawTriggerGizmo(bool isSelected)
    {
        Collider col = GetComponent<Collider>();
        if (col == null) return;

        Color fillColor = isSelected ? new Color(0.15f, 0.9f, 0.55f, 0.32f) : new Color(0.15f, 0.9f, 0.55f, 0.12f);
        Color wireColor = isSelected ? new Color(0.2f, 1f, 0.65f, 0.95f) : new Color(0.2f, 1f, 0.65f, 0.45f);

        Matrix4x4 oldMatrix = Gizmos.matrix;

        if (col is BoxCollider box)
        {
            Gizmos.matrix = Matrix4x4.TRS(transform.TransformPoint(box.center), transform.rotation, transform.lossyScale);
            Gizmos.color = fillColor;
            Gizmos.DrawCube(Vector3.zero, box.size);
            Gizmos.color = wireColor;
            Gizmos.DrawWireCube(Vector3.zero, box.size);
        }
        else if (col is SphereCollider sphere)
        {
            float maxScale = Mathf.Max(transform.lossyScale.x, Mathf.Max(transform.lossyScale.y, transform.lossyScale.z));
            Gizmos.matrix = Matrix4x4.TRS(transform.TransformPoint(sphere.center), transform.rotation, Vector3.one * maxScale);
            Gizmos.color = fillColor;
            Gizmos.DrawSphere(Vector3.zero, sphere.radius);
            Gizmos.color = wireColor;
            Gizmos.DrawWireSphere(Vector3.zero, sphere.radius);
        }

        Gizmos.matrix = oldMatrix;

        Vector3 anchorWorldPos = transform.TransformPoint(new Vector3(0f, waypointHeightOffset, 0f));
        Gizmos.color = new Color(1f, 0.85f, 0.2f, isSelected ? 0.95f : 0.5f);
        Gizmos.DrawLine(transform.position, anchorWorldPos);
        Gizmos.DrawWireSphere(anchorWorldPos, 0.18f);
    }
}