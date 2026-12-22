using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using TMPro;

[System.Serializable]
public class TaskStepData
{
    [TextArea(1, 3)]
    [Tooltip("顯示在左中側面板的步驟描述")]
    public string stepDescription;

    [Header("連動場景互動物件（選填）")]
    [Tooltip("進入此步驟時，自動啟用並更新提示文字的目標物件")]
    public InteractableObject targetInteractable;
    [Tooltip("進入此步驟時，覆寫該物件在準心旁顯示的互動文字（留空則用物件預設值）")]
    public string overrideInteractPrompt;

    [Header("隔牆空間導引設定")]
    public Transform waypointTarget;
    [Tooltip("勾選後，此步驟會顯示可隔牆看到的導引標記；若要考驗純視覺辨識（如色盲找筆）請取消勾選")]
    public bool showThroughWallGuide = false;

    [Header("完成此步驟時觸發的事件")]
    public UnityEvent onStepCompleted;
}

[System.Serializable]
public class DefectTaskProfile
{
    [Tooltip("對應 SelectedDefect 編號（0 正常、1 色盲、2 近視、3 偏頭痛、4 大麻、5 遠視、6 LSD、7 運動盲、8 黃斑部、9 被害妄想、10 思覺失調症、11 里多克現象、12 同時失認症、13 同側偏盲）")]
    public int defectId;
    public string modeDisplayName;
    public string taskTitle;
    [TextArea(2, 4)]
    public string taskHint;
    public List<TaskStepData> steps = new List<TaskStepData>();
}

public class TaskManager : MonoBehaviour
{
    internal RiddochTaskController RiddochTask { get; private set; }
    public static TaskManager Instance { get; private set; }

    // 供 TaskTriggerPoint 查詢目前進行到第幾個步驟（若全數完成則回傳 -1）
    public int CurrentStepIndex => isTaskCompleted ? -1 : currentStepIndex;
    public bool IsTaskCompleted => isTaskCompleted;

    [Header("左中側任務指引 UI 參考")]
    public CanvasGroup panelCanvasGroup;
    public TextMeshProUGUI modeTagText;
    public TextMeshProUGUI taskTitleText;
    public TextMeshProUGUI taskStepsText;
    public TextMeshProUGUI taskHintText;

    [Header("步驟狀態顏色設定")]
    public Color activeStepColor = new Color(1f, 0.84f, 0.35f);    // 進行中：暖金黃
    public Color pendingStepColor = new Color(0.85f, 0.88f, 0.92f); // 未完成：柔和白
    public Color completedStepColor = new Color(0.55f, 0.6f, 0.65f); // 已完成：灰階劃線
    public Color allClearColor = new Color(0.35f, 0.95f, 0.55f);    // 全部完成：亮綠

    [Header("9 種視知覺專屬任務配置（可在右上角選單一鍵填入預設範本）")]
    public List<DefectTaskProfile> taskProfiles = new List<DefectTaskProfile>();

    [Header("全域事件")]
    public UnityEvent onAllStepsCompleted;

    private DefectTaskProfile activeProfile;
    private int currentStepIndex = 0;
    private bool isTaskCompleted = false;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        int selectedDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
        LoadTaskForDefect(selectedDefect);
    }

    void Update()
    {
        // Debug 模式下按 N 鍵可快速推進一個任務步驟方便測試
        if (PlayerPrefs.GetInt("DebugMode", 0) == 1 && Keyboard.current != null)
        {
            if (Keyboard.current.nKey.wasPressedThisFrame)
            {
                CompleteCurrentStep();
            }
        }
    }

    /// <summary>
    /// 依據障礙編號載入對應的生活化任務
    /// </summary>
    public void LoadTaskForDefect(int defectId)
    {
        // 舊座位與觸發區在 Awake 綁定完成後，才建立本局專屬任務與導引點。
        RiddochTask = defectId == RiddochModeController.Mode ? GetComponent<RiddochTaskController>() : null;
        if (RiddochTask) activeProfile = RiddochTask.CreateProfile();
        else if (defectId == HomonymousHemianopiaController.Mode)
            activeProfile = GetComponent<HemianopiaTaskController>()?.CreateProfile();
        else if (defectId == SimultanagnosiaController.Mode)
            activeProfile = GetComponent<SimultanagnosiaTaskController>()?.CreateProfile();
        else if (defectId == VisualEffectManager.GroupDefectId)
        {
            var group = GetComponent<ParanoidGroupTaskController>();
            if (!group) group = gameObject.AddComponent<ParanoidGroupTaskController>();
            activeProfile = group.Begin(this);
        }
        else activeProfile = taskProfiles.Find(profile => profile.defectId == defectId);

        if (activeProfile == null)
        {
            RefreshPanelVisibility();
            Debug.LogWarning($"[TaskManager] 找不到 defectId = {defectId} 的任務配置，已隱藏任務面板。");
            return;
        }

        currentStepIndex = 0;
        isTaskCompleted = false;

        RefreshPanelVisibility();
        ActivateStep(0);
        RefreshTaskUI();
    }

    // 長對話會佔用任務卡的空間。僅切換可見度，保留目前的步驟及進度。
    public void RefreshPanelVisibility()
    {
        if (panelCanvasGroup != null)
            panelCanvasGroup.alpha = activeProfile != null && !DialogueManager.IsDialogueOpen ? 1f : 0f;
    }

    private void ActivateStep(int index)
    {
        if (activeProfile == null || index < 0 || index >= activeProfile.steps.Count) return;

        TaskStepData step = activeProfile.steps[index];
        if (step.targetInteractable != null)
        {
            step.targetInteractable.SetInteractable(true);
            if (!string.IsNullOrEmpty(step.overrideInteractPrompt))
            {
                step.targetInteractable.SetRuntimePrompt(step.overrideInteractPrompt);
            }
        }
    }

    /// <summary>
    /// 完成當前正在進行的步驟（可直接綁定到 InteractableObject 的 OnInteract 事件）
    /// </summary>
    public void CompleteCurrentStep()
    {
        // 下列情境由專屬控制器推進，通用展品和舊觸發器不能跳過對話。
        if (activeProfile?.defectId == HomonymousHemianopiaController.Mode ||
            activeProfile?.defectId == SimultanagnosiaController.Mode ||
            activeProfile?.defectId == RiddochModeController.Mode ||
            activeProfile?.defectId == AkinetopsiaMode.Mode ||
            activeProfile?.defectId == PsychedelicMushroomManager.Mode ||
            activeProfile?.defectId == VisualEffectManager.PsychosisDefectId ||
            activeProfile?.defectId == VisualEffectManager.GroupDefectId) return;
        AdvanceStep();
    }

    internal void CompleteHemianopiaStep(int expectedStep)
    {
        if (activeProfile?.defectId == HomonymousHemianopiaController.Mode && CurrentStepIndex == expectedStep)
            AdvanceStep();
    }

    internal void CompleteSurveyStep(int expectedStep)
    {
        if (activeProfile?.defectId == SimultanagnosiaController.Mode && CurrentStepIndex == expectedStep)
            AdvanceStep();
    }

    internal void CompleteRiddochStep(int expectedStep)
    {
        if (activeProfile?.defectId != RiddochModeController.Mode || CurrentStepIndex != expectedStep) return;
        AdvanceStep();
        RefreshPanelVisibility();
    }

    internal void CompletePracticeStep(int expectedStep)
    {
        if (activeProfile?.defectId == AkinetopsiaMode.Mode && CurrentStepIndex == expectedStep)
            AdvanceStep();
    }

    internal void CompleteGalleryStep(int expectedStep)
    {
        if (activeProfile?.defectId == PsychedelicMushroomManager.Mode && CurrentStepIndex == expectedStep)
            AdvanceStep();
    }

    internal void CompleteGroupStep(int expectedStep)
    {
        if (activeProfile?.defectId == VisualEffectManager.GroupDefectId && CurrentStepIndex == expectedStep)
            AdvanceStep();
    }

    internal void CompleteUsbStep(int expectedStep)
    {
        if (activeProfile?.defectId == VisualEffectManager.PsychosisDefectId && CurrentStepIndex == expectedStep)
            AdvanceStep();
    }

    private void AdvanceStep()
    {
        if (activeProfile == null || isTaskCompleted) return;

        if (currentStepIndex >= 0 && currentStepIndex < activeProfile.steps.Count)
        {
            TaskStepData finishedStep = activeProfile.steps[currentStepIndex];
            finishedStep.onStepCompleted?.Invoke();
        }

        currentStepIndex++;

        if (currentStepIndex >= activeProfile.steps.Count)
        {
            isTaskCompleted = true;
            Debug.Log($"[TaskManager] 任務全數完成：{activeProfile.taskTitle}");
            onAllStepsCompleted?.Invoke();
        }
        else
        {
            ActivateStep(currentStepIndex);
        }

        RefreshTaskUI();
    }

    /// <summary>
    /// 指定完成特定編號的步驟（防呆：只有當玩家正好處於該步驟時才會推進）
    /// </summary>
    public void CompleteSpecificStep(int stepIndex)
    {
        if (stepIndex == currentStepIndex)
        {
            CompleteCurrentStep();
        }
    }

    /// <summary>
    /// 取得當前步驟設定（供隔牆空間導引系統讀取）
    /// </summary>
    public TaskStepData GetCurrentStepData()
    {
        if (activeProfile == null || isTaskCompleted) return null;
        if (currentStepIndex < 0 || currentStepIndex >= activeProfile.steps.Count) return null;
        return activeProfile.steps[currentStepIndex];
    }

    internal const string CompletionHint = "你已完成此視知覺體驗目標！可繼續在館內自由觀察，或按 Start 鍵切換其他體驗。";

    public void RefreshTaskUI()
    {
        if (activeProfile == null) return;

        if (panelCanvasGroup != null && panelCanvasGroup.TryGetComponent(out TaskGuideView guide) && guide.enabled)
        {
            guide.Refresh(this, activeProfile, currentStepIndex, isTaskCompleted);
            return;
        }

        if (modeTagText != null)
            modeTagText.text = $"【體驗模式：{activeProfile.modeDisplayName}】";

        if (taskTitleText != null)
        {
            if (isTaskCompleted)
            {
                string clearHex = ColorUtility.ToHtmlStringRGB(allClearColor);
                taskTitleText.text = $"<color=#{clearHex}>✔ {activeProfile.taskTitle}（已完成）</color>";
            }
            else
            {
                taskTitleText.text = activeProfile.taskTitle;
            }
        }

        if (taskStepsText != null)
        {
            string activeHex = ColorUtility.ToHtmlStringRGB(activeStepColor);
            string doneHex = ColorUtility.ToHtmlStringRGB(completedStepColor);

            StringBuilder sb = new StringBuilder();
            int visible = isTaskCompleted ? activeProfile.steps.Count : Mathf.Min(currentStepIndex + 1, activeProfile.steps.Count);
            for (int i = 0; i < visible; i++)
            {
                string desc = activeProfile.steps[i].stepDescription;
                if (i < currentStepIndex)
                {
                    sb.AppendLine($"<color=#{doneHex}>☑ <s>{desc}</s></color>");
                }
                else
                {
                    sb.AppendLine($"<color=#{activeHex}>▶ <b>{desc}</b></color>");
                }
            }
            taskStepsText.text = sb.ToString().TrimEnd();
        }

        if (taskHintText != null)
        {
            if (isTaskCompleted)
            {
                taskHintText.text = CompletionHint;
            }
            else
            {
                taskHintText.text = string.IsNullOrWhiteSpace(activeProfile.taskHint)
                    ? string.Empty
                    : $"💡 {activeProfile.taskHint}";
            }
        }
    }

    /// <summary>
    /// 在 Inspector 點擊右上角齒輪/三點選單執行，即可一鍵生成 9 種視知覺生活化任務範本
    /// </summary>
    [ContextMenu("一鍵填入 9 種視知覺生活化預設任務")]
    public void PopulateDefaultLifestyleTasks()
    {
        taskProfiles = new List<DefectTaskProfile>
        {
            new DefectTaskProfile
            {
                defectId = 0,
                modeDisplayName = "正常視覺 (基準對照)",
                taskTitle = "展館報到與空間導覽",
                taskHint = "留意大廳遠處文字與桌上物件的清晰度，作為後續體驗障礙的基準對照。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "前往大廳櫃檯與接待人員／簽到簿互動報到", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "前往閱讀桌檢視展館導覽手冊與色卡基準", showThroughWallGuide = true }
                }
            },
            new DefectTaskProfile
            {
                defectId = 1,
                modeDisplayName = "紅綠色盲",
                taskTitle = "尋找你的指定座位",
                taskHint = "紅綠色盲會讓純紅與純綠褪為相近的土黃灰階，請仔細比對桌上文具的明暗差異。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "前往大廳櫃檯查看座位表（提示：你的桌上放著『紅色原子筆』與『綠色書本』）", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "在閱讀區多張書桌中，找出放有紅色原子筆的座位並拿取確認", showThroughWallGuide = false }
                }
            },
            new DefectTaskProfile
            {
                defectId = 2,
                modeDisplayName = "近視",
                taskTitle = "確認遠處看板的開放時段",
                taskHint = "遠處光線無法聚焦於視網膜上，試著走近展示牆縮短觀察距離。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "站在大廳中央嘗試辨識遠處牆上發光螢幕的展廳時刻表", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "走近發光螢幕直到看清文字，並與螢幕旁的報到機互動", showThroughWallGuide = true }
                }
            },
            new DefectTaskProfile
            {
                defectId = 3,
                modeDisplayName = "偏頭痛預兆",
                taskTitle = "閃爍盲點下的尋路與休息",
                taskHint = "視野中央或側邊出現閃爍暗點時，可轉動頭部利用周邊餘光確認動線。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "在鋸齒閃光與盲點干擾下，前往大廳櫃檯領取舒緩眼罩", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "前往光線柔和的第三展示間休憩區坐下休息", showThroughWallGuide = true }
                }
            },
            new DefectTaskProfile
            {
                defectId = 4,
                modeDisplayName = "大麻",
                taskTitle = "幫忙歸還筆袋",
                taskHint = "跟著任務標記前往目標，靠近後按下互動鍵。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "與櫃台人員對話", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "前往展間尋找雕像旁的同學", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "與雕像旁的同學對話並協助接球", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "將筆袋還給在走廊上閒逛的女孩", showThroughWallGuide = true }
                }
            },
            new DefectTaskProfile
            {
                defectId = 5,
                modeDisplayName = "遠視",
                taskTitle = "閱讀近距離展品說明卡",
                taskHint = "距離過近時水晶體調節力不足會使文字糊成一團，試著往後退幾步拉開距離。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "前往櫃檯或展示桌拿取近距離展品說明卡", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "退後至約 1.5 公尺處看清卡片內容，並按下桌邊確認鈕", showThroughWallGuide = false }
                }
            },
            new DefectTaskProfile
            {
                defectId = 6,
                modeDisplayName = "LSD",
                taskTitle = "畫裡的長廊",
                taskHint = "若感到不適，請停止體驗並休息。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "觀察西廊的抽象畫，保持凝視" },
                    new TaskStepData { stepDescription = "沿地紋前進，觸碰圖案中心" },
                    new TaskStepData { stepDescription = "經過教室，走向長廊盡頭" },
                    new TaskStepData { stepDescription = "觸碰獅子畫，回頭看看長廊" }
                }
            },
            new DefectTaskProfile
            {
                defectId = AkinetopsiaMode.Mode,
                modeDisplayName = "運動盲",
                taskTitle = "接球練習",
                taskHint = "球靠近時按下互動鍵。漏接可以再試。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "找雕像旁的同學練習接球", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "接住同學拋來的球" }
                }
            },
            new DefectTaskProfile
            {
                defectId = 8,
                modeDisplayName = "黃斑部病變",
                taskTitle = "利用『偏心注視』辨識中心盲區",
                taskHint = "直視正中央會被灰暗盲點與扭曲遮蔽，請微微偏轉視角，用餘光看清目標。",
                steps = new List<TaskStepData>
                {
                    new TaskStepData { stepDescription = "前往掛有視力表與導覽海報的展間牆面", showThroughWallGuide = true },
                    new TaskStepData { stepDescription = "利用餘光避開中心暗點，辨識海報旁的正確指示開關並互動", showThroughWallGuide = false }
                }
            }
        };

        Debug.Log("[TaskManager] 已成功填入 9 種視知覺生活化任務範本！");
    }
}
