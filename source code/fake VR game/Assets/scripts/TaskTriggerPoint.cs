using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Collider))]
public class TaskTriggerPoint : MonoBehaviour
{
    [Header("1. 任務與空間導引連動")]
    [Tooltip("勾選後，遊戲啟動時會自動將此觸發點註冊為 TaskManager 對應步驟的導引目標")]
    public bool autoBindToTaskManager = true;
    [Tooltip("對應的視知覺障礙編號（0:正常, 1:色盲, 2:近視, 3:偏頭痛, 4:K他命, 5:遠視, 6:蘑菇, 7:ReversePhi, 8:黃斑部；設為 -1 則不限模式皆可觸發）")]
    public int targetDefectId = 2;
    [Tooltip("對應 TaskManager 中該模式的第幾個步驟（0 = 第一步，1 = 第二步）")]
    public int targetStepIndex = 0;
    [Tooltip("是否啟用隔牆導引標記追蹤此位置")]
    public bool showThroughWallGuide = true;
    [Tooltip("導引標記相對於觸發點中心的懸浮高度（公尺），避免圖示貼在地板上")]
    public float waypointHeightOffset = 1.2f;

    [Header("2. 觸發條件設定")]
    [Tooltip("勾選後，在正確步驟完成觸發一次後即失效，不會重複觸發")]
    public bool triggerOnce = true;

    [Header("3. 未到達任務階段時的提早觸發提示")]
    [Tooltip("勾選後，若玩家在尚未到達 Target Step Index 前就進入此區域，會跳出提示訊息且不推進任務")]
    public bool showNotReadyMessage = true;
    [Tooltip("提早踩點時播放的台詞（若留空，會自動顯示預設的內心獨白提醒）")]
    public List<DialogueLine> notReadyDialogueLines = new List<DialogueLine>();
    [Tooltip("提早觸發提示的冷卻秒數，避免玩家站在感應區邊緣時連續彈出對話")]
    public float notReadyCooldown = 3f;

    [Header("4. 到達正確任務階段時的對話設定")]
    [Tooltip("勾選後，玩家在正確任務階段踏入此區域時會自動彈出對話框")]
    public bool triggerDialogueOnEnter = false;
    [Tooltip("勾選後，會等玩家看完並關閉對話框才推進任務步驟；取消勾選則踏入瞬間立即完成任務")]
    public bool completeTaskAfterDialogue = true;
    [Tooltip("直接在此填寫到達時播放的台詞（若同物件上有掛載 DialogueTrigger 則會優先使用 DialogueTrigger 的設定）")]
    public List<DialogueLine> inlineDialogueLines = new List<DialogueLine>();

    [Header("5. 額外自訂事件（選填，僅在正確任務階段觸發）")]
    public UnityEvent onPlayerEnter;

    private bool hasTriggered = false;
    private bool hasShownNotReadyInCurrentStay = false;
    private float lastNotReadyTime = -999f;
    private TaskManager cachedTaskManager;

    void Awake()
    {
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;

        cachedTaskManager = ResolveTaskManager();

        if (autoBindToTaskManager && targetDefectId >= 0)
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
        if (targetDefectId < 0) return;

        Transform anchor = GetOrCreateWaypointAnchor();

        for (int i = 0; i < cachedTaskManager.taskProfiles.Count; i++)
        {
            var profile = cachedTaskManager.taskProfiles[i];
            if (profile != null && profile.defectId == targetDefectId)
            {
                if (profile.steps != null && targetStepIndex >= 0 && targetStepIndex < profile.steps.Count && profile.steps[targetStepIndex] != null)
                {
                    profile.steps[targetStepIndex].waypointTarget = anchor;
                    profile.steps[targetStepIndex].showThroughWallGuide = showThroughWallGuide;
                    Debug.Log($"[TaskTriggerPoint] 已將「{gameObject.name}」設為模式 {targetDefectId} 步驟 {targetStepIndex} 的任務導引點。");
                }
                else
                {
                    Debug.LogWarning($"[TaskTriggerPoint] Target Step Index ({targetStepIndex}) 超出模式 {targetDefectId} 的步驟數量。");
                }
                break;
            }
        }

#if UNITY_EDITOR
        if (isEditorPreview && !Application.isPlaying && cachedTaskManager != null)
        {
            EditorUtility.SetDirty(cachedTaskManager);
        }
#endif
    }

    void OnTriggerEnter(Collider other)
    {
        EvaluatePlayerPresence(other, isInitialEnter: true);
    }

    void OnTriggerStay(Collider other)
    {
        // 若玩家先提早走進區域，並於停留期間完成前置步驟，當步驟推進至 targetStepIndex 且對話框關閉時可立即補觸發
        EvaluatePlayerPresence(other, isInitialEnter: false);
    }

    void OnTriggerExit(Collider other)
    {
        if (!IsPlayerCollider(other)) return;
        hasShownNotReadyInCurrentStay = false;
    }

    private void EvaluatePlayerPresence(Collider other, bool isInitialEnter)
    {
        if (hasTriggered && triggerOnce) return;
        if (!IsPlayerCollider(other)) return;

        // 1. 檢查是否符合指定的視知覺障礙模式
        if (targetDefectId >= 0)
        {
            int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
            if (currentDefect != targetDefectId) return;
        }

        // 2. 檢查目前的任務階段進度
        if (targetStepIndex >= 0)
        {
            if (cachedTaskManager == null)
                cachedTaskManager = ResolveTaskManager();

            if (cachedTaskManager != null)
            {
                // 若整個任務已全數完成，或玩家已經過了此步驟，直接忽略
                if (cachedTaskManager.IsTaskCompleted) return;

                int currentStep = cachedTaskManager.CurrentStepIndex;
                if (currentStep > targetStepIndex) return;

                // 尚未到達指定任務階段：跳出提早踩點提示，絕不鎖死 hasTriggered，也不推進任務
                if (currentStep >= 0 && currentStep < targetStepIndex)
                {
                    if (isInitialEnter && !hasShownNotReadyInCurrentStay)
                    {
                        TryShowNotReadyDialogue();
                    }
                    return;
                }
            }
        }

        // 3. 正確到達指定任務階段：執行正式觸發
        if (DialogueManager.IsDialogueOpen) return;

        hasTriggered = true;
        onPlayerEnter?.Invoke();

        if (triggerDialogueOnEnter)
        {
            HandleDialogueAndTaskCompletion();
        }
        else
        {
            CompleteTargetStep();
        }
    }

    private void TryShowNotReadyDialogue()
    {
        if (!showNotReadyMessage) return;
        if (DialogueManager.IsDialogueOpen) return;
        if (Time.unscaledTime - lastNotReadyTime < notReadyCooldown) return;

        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        if (dlgMgr == null) return;

        hasShownNotReadyInCurrentStay = true;
        lastNotReadyTime = Time.unscaledTime;

        List<DialogueLine> linesToPlay = (notReadyDialogueLines != null && notReadyDialogueLines.Count > 0)
            ? notReadyDialogueLines
            : new List<DialogueLine>
            {
                new DialogueLine
                {
                    speakerName = "內心獨白",
                    content = "似乎還不是來到這裡的時候，先完成目前的任務目標吧。"
                }
            };

        // 僅顯示提醒對話，結束後不呼叫 CompleteTargetStep()，也不將 hasTriggered 設為 true
        dlgMgr.StartDialogue(linesToPlay);
    }

    private void HandleDialogueAndTaskCompletion()
    {
        DialogueTrigger existingTrigger = GetComponent<DialogueTrigger>();
        if (existingTrigger != null)
        {
            if (completeTaskAfterDialogue)
            {
                UnityAction onFinishOnce = null;
                onFinishOnce = () =>
                {
                    existingTrigger.onDialogueFinished.RemoveListener(onFinishOnce);
                    CompleteTargetStep();
                };
                existingTrigger.onDialogueFinished.AddListener(onFinishOnce);
            }
            else
            {
                CompleteTargetStep();
            }

            existingTrigger.TriggerDialogue();
            return;
        }

        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        if (dlgMgr != null && inlineDialogueLines != null && inlineDialogueLines.Count > 0 && !DialogueManager.IsDialogueOpen)
        {
            if (!completeTaskAfterDialogue)
            {
                CompleteTargetStep();
            }

            dlgMgr.StartDialogue(
                inlineDialogueLines,
                onComplete: () =>
                {
                    if (completeTaskAfterDialogue)
                    {
                        CompleteTargetStep();
                    }
                }
            );
        }
        else
        {
            CompleteTargetStep();
        }
    }

    private void CompleteTargetStep()
    {
        if (cachedTaskManager == null)
            cachedTaskManager = ResolveTaskManager();

        if (cachedTaskManager != null && targetStepIndex >= 0)
        {
            cachedTaskManager.CompleteSpecificStep(targetStepIndex);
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