using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
#endif

[System.Serializable]
public class DeskAutoDialogueConfig
{
    [Tooltip("準心對準桌子時顯示的互動提示文字")]
    public string interactPrompt = "檢視座位上的文具";

    [Tooltip("【未達指定步驟（偷跑）時】預設播放的提醒台詞")]
    public List<DialogueLine> defaultNotReadyLines = new List<DialogueLine>
    {
        new DialogueLine { speakerName = "內心獨白", content = "桌上擺著幾樣文具，但我還不知道自己的指定座位線索，先完成目前的任務步驟再來找吧。" }
    };

    [Tooltip("【已達指定步驟時】預設對話內容（無特定障礙覆寫時播放）")]
    public List<DialogueLine> defaultDialogueLines = new List<DialogueLine>();

    [Tooltip("選填：針對特定視知覺障礙模式的專屬兩套對話與任務 Preset（例如 Defect Id = 1 紅綠色盲）")]
    public List<DefectDialogueOverride> defectOverrides = new List<DefectDialogueOverride>();
}

[System.Serializable]
public class DeskTaskBinding
{
    [Tooltip("備註名稱（方便在 Inspector 辨識，例如：正常視覺、紅綠色盲）")]
    public string presetLabel = "模式設定";

    [Tooltip("對應 TaskManager 的障礙編號（0 = 正常視覺，1 = 紅綠色盲）")]
    public int defectId = 0;

    [Tooltip("對應此模式下的步驟索引（0 = 任務1，1 = 任務2）")]
    public int stepIndex = 0;

    [Tooltip("勾選後，此模式下會顯示導引目標圖標；取消勾選則不顯示任何導引（考驗自行辨識）")]
    public bool enableWaypointGuide = true;

    [Tooltip("當啟用導引目標時，是否允許隔牆顯示導引標記")]
    public bool showThroughWallGuide = true;
}

public class ClassroomDeskRandomizer : MonoBehaviour
{
    [Header("1. 連接 GameManager（TaskManager 與導引系統）")]
    [Tooltip("請拖入場景中的 GameManager 物件（留空會自動尋找名稱為 GameManager 的物件）")]
    public GameObject gameManager;

    [Header("2. 教室填充範圍設定（綠色框線內）")]
    [Tooltip("要自動填滿的教室區域寬度(X)與深度(Z)，單位：公尺")]
    public Vector2 roomAreaSize = new Vector2(10f, 8f);
    [Tooltip("綠色框線內縮安全邊距（避免桌子邊緣超出選取框或貼死牆壁）")]
    public float edgeMargin = 0.85f;
    [Tooltip("相對於本物件 Y 軸的地板高度微調")]
    public float floorYOffset = 0f;

    [Header("3. 數量與自然散佈程度")]
    [Tooltip("教室內的桌子總數（預設 8 張 = 1 任務桌 + 1 彩蛋桌 + 6 干擾桌）")]
    public int totalDeskCount = 8;
    [Tooltip("位置隨機偏移程度：0 = 整齊方陣填滿範圍；0.6 = 自然微亂且均勻填滿範圍")]
    [Range(0f, 0.85f)]
    public float positionJitter = 0.6f;
    [Tooltip("桌子朝向的隨機偏轉角度（0 = 整齊朝同方向；15 = 自然微幅歪斜）")]
    [Range(0f, 180f)]
    public float randomYawAngle = 15f;

    [Header("4. 三種桌子 Prefab 設定")]
    [Tooltip("【任務目標桌】永遠只會生成 1 張")]
    public GameObject targetDeskPrefab;
    [Tooltip("任務目標桌位置：留空 = 與其他桌子一起隨機填滿範圍；拖入空物件座標 = 固定在該位置")]
    public Transform fixedTargetDeskSpot;

    [Tooltip("【彩蛋桌】永遠只會生成 1 張（隨機位置）")]
    public GameObject easterEggDeskPrefab;

    [Tooltip("【干擾桌】自動補滿剩餘名額至 Total Desk Count（放入 1~6 個 Prefab 皆可自動分配）")]
    public List<GameObject> distractorDeskPrefabs = new List<GameObject>();

    [Header("5. 自動設定對話內容（三種桌子皆會自動綁定兩套對話 DialogueTrigger）")]
    [Tooltip("勾選後，會用下方設定的對話覆蓋 Prefab 原本的台詞")]
    public bool overridePrefabDialogues = true;

    public DeskAutoDialogueConfig targetDeskDialogue = new DeskAutoDialogueConfig
    {
        interactPrompt = "檢視座位上的文具",
        defaultNotReadyLines = new List<DialogueLine>
        {
            new DialogueLine { speakerName = "內心獨白", content = "桌上擺著幾樣文具，但我還不知道自己的指定座位線索，先完成目前的任務步驟再來找吧。" }
        },
        defaultDialogueLines = new List<DialogueLine>
        {
            new DialogueLine { speakerName = "觀察筆記", content = "桌上整齊放著一支<color=#FF5C5C>紅色原子筆</color>與一本<color=#5CE67A>綠色筆記本</color>，這就是我的指定座位！" }
        },
        defectOverrides = new List<DefectDialogueOverride>
        {
            new DefectDialogueOverride
            {
                defectId = 1,
                requireSpecificStep = true,
                requiredStepIndex = 1,
                notReadyLines = new List<DialogueLine>
                {
                    new DialogueLine { speakerName = "內心獨白", content = "這裡有好多張書桌，我還不確定自己的座位特徵，先去大廳櫃檯查看座位表吧。" }
                },
                targetStepLines = new List<DialogueLine>
                {
                    new DialogueLine { speakerName = "內心獨白", content = "這支筆的顏色在紅綠色盲視野下呈現暗沉的土黃褐色，與旁邊的綠書幾乎融為一體……" },
                    new DialogueLine { speakerName = "內心獨白", content = "仔細比對明暗對比後確認無誤，這就是我的指定座位！" }
                },
                taskAction = DialogueTaskActionType.CompleteSpecificStep,
                specificStepIndex = 1,
                onlyCompleteOnce = true
            }
        }
    };

    public DeskAutoDialogueConfig distractorDeskDialogue = new DeskAutoDialogueConfig
    {
        interactPrompt = "檢視座位上的文具",
        defaultNotReadyLines = new List<DialogueLine>
        {
            new DialogueLine { speakerName = "內心獨白", content = "這裡有好多張書桌，我還不知道自己的指定座位線索，先完成目前的任務步驟再來檢視吧。" }
        },
        defaultDialogueLines = new List<DialogueLine>
        {
            new DialogueLine { speakerName = "內心獨白", content = "這張桌子的筆和書本色調組合好像不太對，再看看其他座位吧。" }
        }
    };

    public DeskAutoDialogueConfig easterEggDeskDialogue = new DeskAutoDialogueConfig
    {
        interactPrompt = "翻閱角落的神秘筆記",
        defaultNotReadyLines = new List<DialogueLine>
        {
            new DialogueLine { speakerName = "內心獨白", content = "桌上似乎壓著一本筆記，不過我應該先完成目前的任務目標再來翻閱。" }
        },
        defaultDialogueLines = new List<DialogueLine>
        {
            new DialogueLine { speakerName = "展演製作彩蛋", content = "你發現了隱藏的知覺小知識：人類視網膜中負責紅綠辨識的 L 與 M 錐細胞基因都位於 X 染色體上喔！" }
        }
    };

    [Header("6. 各視覺障礙模式的任務與導引 Preset 設定")]
    [Tooltip("勾選後，每次按下 Play 都會重新洗牌桌子位置")]
    public bool randomizeOnPlay = true;

    [Tooltip("勾選後，自動將下方 Task Bindings 的步驟編號同步寫入目標桌 DialogueTrigger 的步驟門檻，防止偷跑與步驟錯位")]
    public bool syncStepGateWithTaskBindings = true;

    [Tooltip("勾選後，干擾桌與彩蛋桌也會同步套用相同的步驟門檻（未達步驟前統一播放各自的 Not Ready Lines，防止偷跑劇透）")]
    public bool syncStepGateForOtherDesks = true;

    [Tooltip("設定不同視知覺模式下的任務步驟與是否顯示導引目標（0 = 正常視覺有導引；1 = 紅綠色盲無導引）")]
    public List<DeskTaskBinding> taskBindings = new List<DeskTaskBinding>
    {
        new DeskTaskBinding
        {
            presetLabel = "正常視覺（有導引目標）",
            defectId = 0,
            stepIndex = 0,
            enableWaypointGuide = true,
            showThroughWallGuide = true
        },
        new DeskTaskBinding
        {
            presetLabel = "紅綠色盲（無導引目標）",
            defectId = 1,
            stepIndex = 1,
            enableWaypointGuide = false,
            showThroughWallGuide = false
        }
    };

    [Tooltip("導引標記懸浮在目標桌上方的高度（公尺）")]
    public float waypointHeightOffset = 1.15f;

    private readonly List<GameObject> spawnedDesks = new List<GameObject>();

    void Awake()
    {
        if (randomizeOnPlay)
        {
            GenerateClassroomLayout(isEditorPreview: false);
        }
    }

    [ContextMenu("立即自動填滿並預覽 8 張桌子")]
    public void PreviewRandomLayoutInEditor()
    {
        GenerateClassroomLayout(isEditorPreview: true);
    }

    [ContextMenu("清除已生成的桌子")]
    public void ClearSpawnedDesks()
    {
        spawnedDesks.Clear();

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (fixedTargetDeskSpot != null && child == fixedTargetDeskSpot)
                continue;

            if (Application.isPlaying)
                Destroy(child.gameObject);
            else
                DestroyImmediate(child.gameObject);
        }
    }

    private TaskManager ResolveTaskManager()
    {
        if (gameManager == null)
        {
            gameManager = GameObject.Find("GameManager");
        }

        if (gameManager != null)
        {
            TaskManager mgrOnGm = gameManager.GetComponent<TaskManager>();
            if (mgrOnGm != null) return mgrOnGm;
        }

        return FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);
    }

    public void GenerateClassroomLayout(bool isEditorPreview)
    {
        ClearSpawnedDesks();

        TaskManager taskMgr = ResolveTaskManager();

        GameObject targetDeskObj = null;
        GameObject easterEggObj = null;
        List<GameObject> distractorObjs = new List<GameObject>();

        bool hasFixedTarget = (targetDeskPrefab != null && fixedTargetDeskSpot != null);

        // 1. 任務目標桌（固定位置）
        if (hasFixedTarget)
        {
            targetDeskObj = SpawnSingleDesk(
                targetDeskPrefab,
                "Desk_Target",
                fixedTargetDeskSpot.position,
                fixedTargetDeskSpot.rotation,
                isEditorPreview
            );
        }

        // 2. 隨機桌子池
        List<(GameObject prefab, string role, int index)> randomPool = new List<(GameObject, string, int)>();

        if (targetDeskPrefab != null && !hasFixedTarget)
            randomPool.Add((targetDeskPrefab, "Target", 0));

        if (easterEggDeskPrefab != null)
            randomPool.Add((easterEggDeskPrefab, "EasterEgg", 0));

        int alreadyAccounted = (hasFixedTarget ? 1 : 0) + randomPool.Count;
        int distractorsNeeded = Mathf.Max(0, totalDeskCount - alreadyAccounted);

        List<GameObject> validDistractors = new List<GameObject>();
        if (distractorDeskPrefabs != null)
        {
            for (int i = 0; i < distractorDeskPrefabs.Count; i++)
            {
                if (distractorDeskPrefabs[i] != null)
                    validDistractors.Add(distractorDeskPrefabs[i]);
            }
        }

        if (validDistractors.Count > 0 && distractorsNeeded > 0)
        {
            ShuffleList(validDistractors);
            for (int i = 0; i < distractorsNeeded; i++)
            {
                GameObject chosenPrefab = validDistractors[i % validDistractors.Count];
                randomPool.Add((chosenPrefab, "Distractor", i + 1));
            }
        }

        if (randomPool.Count == 0 && targetDeskObj == null) return;

        ShuffleList(randomPool);

        // 3. 分層網格生成座標
        List<Vector3> spawnPositions = GenerateStratifiedPositions(
            randomPool.Count,
            hasFixedTarget ? fixedTargetDeskSpot.position : (Vector3?)null
        );

        int count = Mathf.Min(randomPool.Count, spawnPositions.Count);
        for (int i = 0; i < count; i++)
        {
            var entry = randomPool[i];
            float yaw = Random.Range(-randomYawAngle, randomYawAngle);
            Quaternion rot = transform.rotation * Quaternion.Euler(0f, yaw, 0f);

            string objName = entry.role == "Distractor"
                ? $"Desk_Distractor_{entry.index}"
                : $"Desk_{entry.role}";

            GameObject spawned = SpawnSingleDesk(entry.prefab, objName, spawnPositions[i], rot, isEditorPreview);

            if (entry.role == "Target") targetDeskObj = spawned;
            else if (entry.role == "EasterEgg") easterEggObj = spawned;
            else if (entry.role == "Distractor") distractorObjs.Add(spawned);
        }

        // 4. 綁定三種桌子的互動、兩套對話與 TaskManager 導引
        int interactableLayer = LayerMask.NameToLayer("Interactable");

        if (targetDeskObj != null)
        {
            SetupDeskComponents(
                targetDeskObj,
                interactableLayer,
                targetDeskDialogue,
                "這張桌子好像有些特別之處。",
                isTargetDesk: true,
                isEditorPreview: isEditorPreview
            );

            ConnectTargetDeskToTaskManager(targetDeskObj, taskMgr, isEditorPreview);
        }

        for (int i = 0; i < distractorObjs.Count; i++)
        {
            SetupDeskComponents(
                distractorObjs[i],
                interactableLayer,
                distractorDeskDialogue,
                "這張桌子的筆和書本色調組合好像不太對，再看看其他座位吧。",
                isTargetDesk: false,
                isEditorPreview: isEditorPreview
            );
        }

        if (easterEggObj != null)
        {
            SetupDeskComponents(
                easterEggObj,
                interactableLayer,
                easterEggDeskDialogue,
                "你發現了一個隱藏在教室角落的小彩蛋！",
                isTargetDesk: false,
                isEditorPreview: isEditorPreview
            );
        }

#if UNITY_EDITOR
        if (isEditorPreview && !Application.isPlaying)
        {
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif
    }

    public void CompleteDeskTaskForActiveDefect()
    {
        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
        int stepIdx = GetStepIndexForDefect(currentDefect);
        if (stepIdx < 0) return;

        TaskManager mgr = ResolveTaskManager();
        if (mgr != null)
        {
            mgr.CompleteSpecificStep(stepIdx);
        }
    }

    private int GetStepIndexForDefect(int defectId)
    {
        if (taskBindings == null) return -1;
        for (int i = 0; i < taskBindings.Count; i++)
        {
            if (taskBindings[i] != null && taskBindings[i].defectId == defectId)
            {
                return taskBindings[i].stepIndex;
            }
        }
        return -1;
    }

    private void ConnectTargetDeskToTaskManager(GameObject targetDesk, TaskManager taskMgr, bool isEditorPreview)
    {
        if (taskMgr == null)
        {
            Debug.LogWarning("[ClassroomDeskRandomizer] 找不到 GameManager 上的 TaskManager，無法自動連接目標桌導引！");
            return;
        }

        if (taskMgr.taskProfiles == null || taskBindings == null) return;

        Transform anchor = GetOrCreateWaypointAnchor(targetDesk.transform);
        InteractableObject targetInteractable = targetDesk.GetComponent<InteractableObject>();

        for (int b = 0; b < taskBindings.Count; b++)
        {
            DeskTaskBinding binding = taskBindings[b];
            if (binding == null) continue;

            bool foundProfile = false;
            for (int i = 0; i < taskMgr.taskProfiles.Count; i++)
            {
                if (taskMgr.taskProfiles[i] != null && taskMgr.taskProfiles[i].defectId == binding.defectId)
                {
                    foundProfile = true;
                    var steps = taskMgr.taskProfiles[i].steps;
                    if (steps != null && binding.stepIndex >= 0 && binding.stepIndex < steps.Count && steps[binding.stepIndex] != null)
                    {
                        steps[binding.stepIndex].targetInteractable = targetInteractable;

                        if (binding.enableWaypointGuide)
                        {
                            steps[binding.stepIndex].waypointTarget = anchor;
                            steps[binding.stepIndex].showThroughWallGuide = binding.showThroughWallGuide;
                        }
                        else
                        {
                            steps[binding.stepIndex].waypointTarget = null;
                            steps[binding.stepIndex].showThroughWallGuide = false;
                        }

                        string guideState = binding.enableWaypointGuide ? "有導引目標" : "無導引目標";
                        Debug.Log($"[ClassroomDeskRandomizer] 已連接目標桌「{targetDesk.name}」至模式 {binding.defectId} 步驟 {binding.stepIndex}（{guideState}）。");
                    }
                    else
                    {
                        Debug.LogWarning($"[ClassroomDeskRandomizer] 模式 {binding.defectId} 的 Step Index ({binding.stepIndex}) 超出 TaskManager 步驟範圍（目前共 {steps?.Count ?? 0} 步），請先在 TaskManager 補齊步驟！");
                    }
                    break;
                }
            }

            if (!foundProfile)
            {
                Debug.LogWarning($"[ClassroomDeskRandomizer] TaskManager 中找不到 Defect Id = {binding.defectId} 的 TaskProfile，請先在 TaskManager 新增該模式設定檔！");
            }
        }

#if UNITY_EDITOR
        if (isEditorPreview && !Application.isPlaying)
        {
            EditorUtility.SetDirty(taskMgr);
        }
#endif
    }

    private void SetupDeskComponents(
        GameObject deskObj,
        int interactableLayer,
        DeskAutoDialogueConfig dialogueConfig,
        string emergencyFallbackLine,
        bool isTargetDesk,
        bool isEditorPreview)
    {
        if (deskObj == null) return;

        if (interactableLayer != -1)
        {
            SetLayerRecursively(deskObj, interactableLayer);
        }

        // 清理子物件上可能殘留的重複 InteractableObject 與 DialogueTrigger，統一由根節點控制
        InteractableObject[] childInteractables = deskObj.GetComponentsInChildren<InteractableObject>(true);
        for (int i = 0; i < childInteractables.Length; i++)
        {
            if (childInteractables[i] != null && childInteractables[i].gameObject != deskObj)
            {
                if (Application.isPlaying) Destroy(childInteractables[i]);
                else DestroyImmediate(childInteractables[i]);
            }
        }

        DialogueTrigger[] childTriggers = deskObj.GetComponentsInChildren<DialogueTrigger>(true);
        for (int i = 0; i < childTriggers.Length; i++)
        {
            if (childTriggers[i] != null && childTriggers[i].gameObject != deskObj)
            {
                if (Application.isPlaying) Destroy(childTriggers[i]);
                else DestroyImmediate(childTriggers[i]);
            }
        }

        if (!HasValidNonTriggerCollider(deskObj))
        {
            Bounds bounds = CalculateRendererBounds(deskObj);
            BoxCollider box = deskObj.AddComponent<BoxCollider>();
            box.isTrigger = false;
            box.center = deskObj.transform.InverseTransformPoint(bounds.center);
            box.size = bounds.size;
        }

        InteractableObject interactable = deskObj.GetComponent<InteractableObject>();
        if (interactable == null) interactable = deskObj.AddComponent<InteractableObject>();
        if (interactable.onInteract == null) interactable.onInteract = new UnityEvent();
        if (interactable.defectOverrides == null) interactable.defectOverrides = new List<DefectPromptOverride>();

        interactable.isInteractable = true;

        if (dialogueConfig != null && !string.IsNullOrWhiteSpace(dialogueConfig.interactPrompt))
            interactable.defaultPrompt = dialogueConfig.interactPrompt;

        DialogueTrigger trigger = deskObj.GetComponent<DialogueTrigger>();
        if (trigger == null) trigger = deskObj.AddComponent<DialogueTrigger>();
        if (trigger.onDialogueFinished == null) trigger.onDialogueFinished = new UnityEvent();
        if (trigger.defaultNotReadyLines == null) trigger.defaultNotReadyLines = new List<DialogueLine>();
        if (trigger.defaultDialogueLines == null) trigger.defaultDialogueLines = new List<DialogueLine>();
        if (trigger.defectDialogueOverrides == null) trigger.defectDialogueOverrides = new List<DefectDialogueOverride>();

        bool hasExistingPrefabLines =
            trigger.defaultDialogueLines.Count > 0 ||
            trigger.defectDialogueOverrides.Count > 0;

        if (dialogueConfig != null && (overridePrefabDialogues || !hasExistingPrefabLines))
        {
            trigger.defaultNotReadyLines = CloneDialogueLines(dialogueConfig.defaultNotReadyLines);
            trigger.defaultDialogueLines = CloneDialogueLines(dialogueConfig.defaultDialogueLines);
            trigger.defectDialogueOverrides = CloneDefectOverrides(dialogueConfig.defectOverrides, isTargetDesk);
        }

        if (trigger.defaultDialogueLines == null || trigger.defaultDialogueLines.Count == 0)
        {
            trigger.defaultDialogueLines = new List<DialogueLine>
            {
                new DialogueLine { speakerName = "內心獨白", content = emergencyFallbackLine }
            };
        }

        // 同步 Task Bindings 的步驟門檻與兩套對話至 DialogueTrigger（目標桌可結算任務，其他桌僅防偷跑不結算）
        bool shouldSyncStepGate = isTargetDesk
            ? syncStepGateWithTaskBindings
            : (syncStepGateWithTaskBindings && syncStepGateForOtherDesks);

        if (shouldSyncStepGate)
        {
            SyncStepGatesToTrigger(trigger, dialogueConfig, isTargetDesk, emergencyFallbackLine);
        }
        else if (!isTargetDesk)
        {
            trigger.defaultRequireSpecificStep = false;
            trigger.defaultTaskAction = DialogueTaskActionType.None;
            trigger.invokeGeneralEventOnlyWhenReady = true;
        }

        if (Application.isPlaying)
        {
            if (!HasPersistentDialogueListener(interactable.onInteract, trigger))
            {
                interactable.onInteract.RemoveListener(trigger.TriggerDialogue);
                interactable.onInteract.AddListener(trigger.TriggerDialogue);
            }

            if (isTargetDesk && !syncStepGateWithTaskBindings && !HasPersistentTaskCompletionListener(trigger.onDialogueFinished))
            {
                trigger.onDialogueFinished.RemoveListener(CompleteDeskTaskForActiveDefect);
                trigger.onDialogueFinished.AddListener(CompleteDeskTaskForActiveDefect);
            }
        }
#if UNITY_EDITOR
        else if (isEditorPreview)
        {
            for (int i = interactable.onInteract.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                UnityEventTools.RemovePersistentListener(interactable.onInteract, i);
            }
            UnityEventTools.AddVoidPersistentListener(interactable.onInteract, trigger.TriggerDialogue);

            for (int i = trigger.onDialogueFinished.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                UnityEventTools.RemovePersistentListener(trigger.onDialogueFinished, i);
            }
            if (isTargetDesk && !syncStepGateWithTaskBindings)
            {
                UnityEventTools.AddVoidPersistentListener(trigger.onDialogueFinished, CompleteDeskTaskForActiveDefect);
            }

            EditorUtility.SetDirty(interactable);
            EditorUtility.SetDirty(trigger);
            EditorUtility.SetDirty(deskObj);
            PrefabUtility.RecordPrefabInstancePropertyModifications(interactable);
            PrefabUtility.RecordPrefabInstancePropertyModifications(trigger);
            PrefabUtility.RecordPrefabInstancePropertyModifications(deskObj);
        }
#endif
    }

    private void SyncStepGatesToTrigger(
        DialogueTrigger trigger,
        DeskAutoDialogueConfig dialogueConfig,
        bool isTargetDesk,
        string emergencyFallbackLine)
    {
        if (trigger == null || taskBindings == null) return;

        trigger.defaultRequireSpecificStep = false;
        trigger.defaultTaskAction = DialogueTaskActionType.None;
        trigger.invokeGeneralEventOnlyWhenReady = true;

        List<DialogueLine> fallbackNotReady = (dialogueConfig != null && dialogueConfig.defaultNotReadyLines != null && dialogueConfig.defaultNotReadyLines.Count > 0)
            ? dialogueConfig.defaultNotReadyLines
            : new List<DialogueLine>
            {
                new DialogueLine { speakerName = "內心獨白", content = "現在還不是檢視座位的時候，先完成目前的任務步驟再過來吧。" }
            };

        List<DialogueLine> fallbackTargetLines = (dialogueConfig != null && dialogueConfig.defaultDialogueLines != null && dialogueConfig.defaultDialogueLines.Count > 0)
            ? dialogueConfig.defaultDialogueLines
            : new List<DialogueLine>
            {
                new DialogueLine { speakerName = "內心獨白", content = emergencyFallbackLine }
            };

        for (int b = 0; b < taskBindings.Count; b++)
        {
            DeskTaskBinding binding = taskBindings[b];
            if (binding == null) continue;

            DefectDialogueOverride ov = null;
            for (int i = 0; i < trigger.defectDialogueOverrides.Count; i++)
            {
                if (trigger.defectDialogueOverrides[i] != null && trigger.defectDialogueOverrides[i].defectId == binding.defectId)
                {
                    ov = trigger.defectDialogueOverrides[i];
                    break;
                }
            }

            if (ov == null)
            {
                ov = new DefectDialogueOverride
                {
                    defectId = binding.defectId,
                    requireSpecificStep = true,
                    requiredStepIndex = binding.stepIndex,
                    taskAction = isTargetDesk ? DialogueTaskActionType.CompleteSpecificStep : DialogueTaskActionType.None,
                    specificStepIndex = binding.stepIndex,
                    onlyCompleteOnce = true
                };
                trigger.defectDialogueOverrides.Add(ov);
            }
            else
            {
                // 同步步驟門檻；目標桌強制綁定完成對應步驟，非目標桌若未特別設定則維持 None（不誤推任務）
                ov.requireSpecificStep = true;
                ov.requiredStepIndex = binding.stepIndex;
                if (isTargetDesk)
                {
                    ov.taskAction = DialogueTaskActionType.CompleteSpecificStep;
                    ov.specificStepIndex = binding.stepIndex;
                    ov.onlyCompleteOnce = true;
                }
            }

            if (ov.notReadyLines == null || ov.notReadyLines.Count == 0)
            {
                ov.notReadyLines = CloneDialogueLines(fallbackNotReady);
            }

            if (ov.targetStepLines == null || ov.targetStepLines.Count == 0)
            {
                ov.targetStepLines = CloneDialogueLines(fallbackTargetLines);
            }
        }
    }

    private bool HasPersistentDialogueListener(UnityEvent unityEvent, DialogueTrigger targetTrigger)
    {
        if (unityEvent == null || targetTrigger == null) return false;
        int count = unityEvent.GetPersistentEventCount();
        for (int i = 0; i < count; i++)
        {
            if (unityEvent.GetPersistentTarget(i) == targetTrigger &&
                unityEvent.GetPersistentMethodName(i) == nameof(DialogueTrigger.TriggerDialogue))
            {
                return true;
            }
        }
        return false;
    }

    private bool HasPersistentTaskCompletionListener(UnityEvent unityEvent)
    {
        if (unityEvent == null) return false;
        int count = unityEvent.GetPersistentEventCount();
        for (int i = 0; i < count; i++)
        {
            if (unityEvent.GetPersistentTarget(i) == this &&
                unityEvent.GetPersistentMethodName(i) == nameof(CompleteDeskTaskForActiveDefect))
            {
                return true;
            }
        }
        return false;
    }

    private List<Vector3> GenerateStratifiedPositions(int requiredCount, Vector3? fixedSpotWorldPos)
    {
        float usableW = Mathf.Max(1f, roomAreaSize.x - edgeMargin * 2f);
        float usableD = Mathf.Max(1f, roomAreaSize.y - edgeMargin * 2f);

        int targetGridCount = fixedSpotWorldPos.HasValue ? requiredCount + 1 : requiredCount;

        float aspect = usableW / usableD;
        int cols = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(targetGridCount * aspect)));
        int rows = Mathf.CeilToInt((float)targetGridCount / cols);

        while (cols * rows < targetGridCount)
        {
            if (usableW >= usableD) cols++;
            else rows++;
        }

        float cellW = usableW / cols;
        float cellD = usableD / rows;
        float halfW = usableW * 0.5f;
        float halfD = usableD * 0.5f;

        List<Vector3> cellPositions = new List<Vector3>(cols * rows);

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                float centerX = -halfW + (c + 0.5f) * cellW;
                float centerZ = -halfD + (r + 0.5f) * cellD;

                float jitterX = Random.Range(-0.5f, 0.5f) * cellW * positionJitter;
                float jitterZ = Random.Range(-0.5f, 0.5f) * cellD * positionJitter;

                Vector3 localPos = new Vector3(centerX + jitterX, floorYOffset, centerZ + jitterZ);
                cellPositions.Add(transform.TransformPoint(localPos));
            }
        }

        if (fixedSpotWorldPos.HasValue && cellPositions.Count > requiredCount)
        {
            int closestIdx = 0;
            float minDist = float.MaxValue;
            for (int i = 0; i < cellPositions.Count; i++)
            {
                float d = Vector3.Distance(cellPositions[i], fixedSpotWorldPos.Value);
                if (d < minDist)
                {
                    minDist = d;
                    closestIdx = i;
                }
            }
            cellPositions.RemoveAt(closestIdx);
        }

        ShuffleList(cellPositions);
        return cellPositions;
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int swapIdx = Random.Range(0, i + 1);
            T temp = list[i];
            list[i] = list[swapIdx];
            list[swapIdx] = temp;
        }
    }

    private GameObject SpawnSingleDesk(GameObject prefab, string objName, Vector3 pos, Quaternion rot, bool isEditorPreview)
    {
        GameObject instance;
#if UNITY_EDITOR
        if (isEditorPreview && !Application.isPlaying)
        {
            instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, transform);
            instance.transform.SetPositionAndRotation(pos, rot);
        }
        else
        {
            instance = Instantiate(prefab, pos, rot, transform);
        }
#else
        instance = Instantiate(prefab, pos, rot, transform);
#endif
        instance.name = objName;
        spawnedDesks.Add(instance);
        return instance;
    }

    private bool HasValidNonTriggerCollider(GameObject root)
    {
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null && colliders[i].enabled && !colliders[i].isTrigger)
                return true;
        }
        return false;
    }

    private List<DialogueLine> CloneDialogueLines(List<DialogueLine> source)
    {
        List<DialogueLine> copy = new List<DialogueLine>();
        if (source == null) return copy;

        for (int i = 0; i < source.Count; i++)
        {
            if (source[i] != null && !string.IsNullOrWhiteSpace(source[i].content))
            {
                copy.Add(new DialogueLine
                {
                    speakerName = source[i].speakerName,
                    content = source[i].content,
                    facePlayerMode = source[i].facePlayerMode,
                    talkAnimIndex = source[i].talkAnimIndex,
                    animTrigger = source[i].animTrigger
                });
            }
        }
        return copy;
    }

    private List<DefectDialogueOverride> CloneDefectOverrides(List<DefectDialogueOverride> source, bool isTargetDesk)
    {
        List<DefectDialogueOverride> copy = new List<DefectDialogueOverride>();
        if (source == null) return copy;

        for (int i = 0; i < source.Count; i++)
        {
            var src = source[i];
            if (src == null) continue;

            copy.Add(new DefectDialogueOverride
            {
                defectId = src.defectId,
                requireSpecificStep = src.requireSpecificStep,
                requiredStepIndex = src.requiredStepIndex,
                notReadyLines = CloneDialogueLines(src.notReadyLines),
                targetStepLines = CloneDialogueLines(src.targetStepLines),
                completedStepLines = CloneDialogueLines(src.completedStepLines),
                taskAction = isTargetDesk
                    ? (src.taskAction == DialogueTaskActionType.None ? DialogueTaskActionType.CompleteSpecificStep : src.taskAction)
                    : src.taskAction,
                specificStepIndex = src.specificStepIndex,
                onlyCompleteOnce = src.onlyCompleteOnce,
                onDefectDialogueFinished = src.onDefectDialogueFinished
            });
        }
        return copy;
    }

    private Transform GetOrCreateWaypointAnchor(Transform parentDesk)
    {
        Transform existing = parentDesk.Find("Waypoint_Anchor");
        if (existing != null)
        {
            existing.localPosition = new Vector3(0f, waypointHeightOffset, 0f);
            return existing;
        }

        GameObject anchor = new GameObject("Waypoint_Anchor");
        anchor.transform.SetParent(parentDesk, false);
        anchor.transform.localPosition = new Vector3(0f, waypointHeightOffset, 0f);
        return anchor.transform;
    }

    private void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }

    private Bounds CalculateRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(root.transform.position + Vector3.up * 0.5f, Vector3.one);

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b;
    }

    void OnDrawGizmosSelected()
    {
        Matrix4x4 oldMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(transform.position + transform.up * floorYOffset, transform.rotation, Vector3.one);

        Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.9f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(roomAreaSize.x, 0.08f, roomAreaSize.y));

        float innerW = Mathf.Max(0.5f, roomAreaSize.x - edgeMargin * 2f);
        float innerD = Mathf.Max(0.5f, roomAreaSize.y - edgeMargin * 2f);
        Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.65f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(innerW, 0.05f, innerD));

        Gizmos.matrix = oldMatrix;
    }
}