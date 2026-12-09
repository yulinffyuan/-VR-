using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;

[System.Serializable]
public class MushroomStagePreset
{
    [Tooltip("階段名稱（顯示於進度提示中）")]
    public string stageTitle = "階段 I：色彩飽和躍升";

    [Header("色彩飽和度與呼吸節奏（第一階段主打）")]
    [Tooltip("整體視角色彩飽和度增量（0 為原色，+55 ~ +85 呈現極度鮮豔濃郁的迷幻色彩）")]
    [Range(-100f, 100f)]
    public float saturation = 58f;
    [Tooltip("色相流動速度（基礎約 0.5）")]
    public float hueSpeed = 0.85f;
    [Tooltip("環境呼吸頻率（基礎約 2.0）")]
    public float breatheSpeed = 2.4f;
    [Tooltip("呼吸視角縮放幅度（若 VisualEffectManager 支援此欄位則同步增強）")]
    public float fovAmplitude = 4.2f;

    [Header("視覺殘影拖尾（第二階段起開啟）")]
    [Tooltip("視覺殘影強度（0 = 無殘影；0.72 = 明顯的多重殘影拖尾；0.92 = 強烈持久殘影）")]
    [Range(0f, 1f)]
    public float afterimageIntensity = 0f;

    [Header("視野扭曲與迷幻濾鏡強度（第三、四階段逐步加劇）")]
    [Tooltip("基礎視野畸變強度（正值為中心凸起放大扭曲，負值為向內凹陷拉扯）")]
    [Range(-1f, 1f)]
    public float lensDistortionIntensity = 0.14f;
    [Tooltip("視野波浪蠕動幅度（讓牆壁與地磚隨時間產生液態彎曲）")]
    [Range(0f, 0.4f)]
    public float distortionWaveAmplitude = 0.04f;
    [Tooltip("畫面縮放補償（畸變變強時略微縮小至 0.88~0.98，避免螢幕四角出現黑邊）")]
    [Range(0.75f, 1.05f)]
    public float lensScale = 0.98f;
    [Tooltip("邊緣色散強度")]
    [Range(0f, 1f)]
    public float chromaticAberration = 0.45f;
    [Tooltip("泛光邊界消融強度")]
    [Range(0f, 5f)]
    public float bloomIntensity = 1.5f;

    [Header("選填：進入此階段時彈出的囈語對話（第 4 階段建議留空，改用下方全部完成對話）")]
    public List<DialogueLine> stageDialogue = new List<DialogueLine>();
}

public class PsychedelicMushroomManager : MonoBehaviour
{
    [Header("1. 模式與蘑菇物件清單")]
    [Tooltip("對應的視知覺障礙編號（預設 6 = 致幻蘑菇；非此模式時所有蘑菇自動隱藏）")]
    public int shroomDefectId = 6;

    [Tooltip("勾選後，自動將此物件底下的所有『直接子物件』視為可採集的蘑菇")]
    public bool autoCollectChildMushrooms = true;

    [Tooltip("若未勾選自動抓取子物件，可手動將場景中的 4 朵蘑菇拖入此清單")]
    public List<GameObject> mushroomObjects = new List<GameObject>();

    [Header("2. 任務導引標示設定（連動 TaskManager 與 TaskWaypointGuide）")]
    [Tooltip("勾選後，會在蘑菇上方顯示空間導引標示")]
    public bool enableWaypointGuide = true;

    [Tooltip("勾選後，所有未採集的蘑菇（4 朵）會同時顯示各自獨立的導引圖示與距離")]
    public bool showAllMushroomsSimultaneously = true;

    [Tooltip("對應 TaskManager 中致幻蘑菇模式的第幾個步驟（0 = 第 1 步，1 = 第 2 步）")]
    public int targetStepIndex = 0;

    [Tooltip("勾選後，導引標示可穿透牆壁顯示並附帶距離公尺數")]
    public bool showThroughWallGuide = true;

    [Tooltip("（僅在取消勾選「同時顯示全部」時生效）勾選後自動追蹤距離最近的蘑菇")]
    public bool trackNearestMushroom = true;

    [Tooltip("導引標記懸浮在每朵蘑菇上方的高度（公尺），避免圖示貼在地板上")]
    public float waypointHeightOffset = 0.6f;

    [Header("3. 互動與碰撞容錯設定")]
    [Tooltip("準心對準蘑菇時顯示的互動文字")]
    public string collectPromptText = "採集蘑菇";
    [Tooltip("自動生成的碰撞器放大倍率（方便手機觸屏與 VR 瞄準較小的蘑菇）")]
    [Range(1.0f, 2.5f)]
    public float colliderScaleMultiplier = 1.4f;

    [Header("4. 四階段漸進加重設定（每吃一朵加重一階）")]
    [Tooltip("需要採集的蘑菇總數（預設 4 朵，對應下方 4 個漸進加重階段）")]
    public int totalRequiredCount = 4;

    [Tooltip("切換到下一階段時的視覺平滑過渡速度")]
    public float stageTransitionSpeed = 1.6f;

    [Tooltip("第 1 ~ 4 階段的漸進加重參數（吃第 1 朵套用 Element 0，吃第 4 朵套用 Element 3）")]
    public List<MushroomStagePreset> stagePresets = new List<MushroomStagePreset>
    {
        new MushroomStagePreset
        {
            stageTitle = "階段 I：色彩飽和躍升",
            saturation = 58f,
            hueSpeed = 0.85f,
            breatheSpeed = 2.4f,
            fovAmplitude = 4.2f,
            afterimageIntensity = 0f,
            lensDistortionIntensity = 0.14f,
            distortionWaveAmplitude = 0.04f,
            lensScale = 0.98f,
            chromaticAberration = 0.45f,
            bloomIntensity = 1.5f
        },
        new MushroomStagePreset
        {
            stageTitle = "階段 II：視覺殘影浮現",
            saturation = 68f,
            hueSpeed = 1.25f,
            breatheSpeed = 3.0f,
            fovAmplitude = 5.8f,
            afterimageIntensity = 0.74f,
            lensDistortionIntensity = 0.28f,
            distortionWaveAmplitude = 0.09f,
            lensScale = 0.95f,
            chromaticAberration = 0.70f,
            bloomIntensity = 2.0f
        },
        new MushroomStagePreset
        {
            stageTitle = "階段 III：空間扭曲加劇",
            saturation = 78f,
            hueSpeed = 1.70f,
            breatheSpeed = 3.6f,
            fovAmplitude = 7.5f,
            afterimageIntensity = 0.85f,
            lensDistortionIntensity = 0.46f,
            distortionWaveAmplitude = 0.15f,
            lensScale = 0.91f,
            chromaticAberration = 0.90f,
            bloomIntensity = 2.5f
        },
        new MushroomStagePreset
        {
            stageTitle = "階段 IV：深層迷幻",
            saturation = 88f,
            hueSpeed = 2.20f,
            breatheSpeed = 4.2f,
            fovAmplitude = 9.5f,
            afterimageIntensity = 0.94f,
            lensDistortionIntensity = 0.62f,
            distortionWaveAmplitude = 0.20f,
            lensScale = 0.88f,
            chromaticAberration = 1.00f,
            bloomIntensity = 3.1f
        }
    };

    [Header("5. 視覺管理器參考（留空會自動尋找）")]
    public VisualEffectManager visualEffectManager;

    [Header("6. 進度提示、音效與完成任務設定")]
    public TextMeshProUGUI progressPromptText;
    public AudioSource audioSource;
    public AudioClip collectClip;
    public AudioClip stageUpClip;

    [Tooltip("採集滿全部 4 朵蘑菇時，自動彈出的完成對話")]
    public List<DialogueLine> onAllCollectedDialogue = new List<DialogueLine>();

    [Tooltip("勾選後，收齊全部蘑菇時自動推進 TaskManager 對應步驟")]
    public bool completeTaskOnAllCollected = true;
    public UnityEvent onStageIncreased;
    public UnityEvent onAllMushroomsCollected;

    private int collectedCount = 0;
    private int currentStageIndex = -1;
    private bool isAllCompleted = false;

    private readonly Dictionary<GameObject, Transform> mushroomAnchors = new Dictionary<GameObject, Transform>();
    private readonly List<Transform> activeAnchorBuffer = new List<Transform>();
    private TaskManager cachedTaskManager;
    private TaskWaypointGuide cachedWaypointGuide;
    private Transform playerReference;

    // 當前平滑插值中的視覺數值
    private float activeSaturation;
    private float activeHueSpeed;
    private float activeBreatheSpeed;
    private float activeFovAmplitude;
    private float activeAfterimage;
    private float activeDistortionIntensity;
    private float activeDistortionWave;
    private float activeLensScale = 1f;
    private float activeChromatic;
    private float activeBloom;

    // 目標數值
    private float targetSaturation;
    private float targetHueSpeed;
    private float targetBreatheSpeed;
    private float targetFovAmplitude;
    private float targetAfterimage;
    private float targetDistortionIntensity;
    private float targetDistortionWave;
    private float targetLensScale = 1f;
    private float targetChromatic;
    private float targetBloom;

    // 原始基準數值快取（離開時自動還原）
    private float baseHueSpeed;
    private float baseBreatheSpeed;
    private float baseFovAmplitude;
    private FieldInfo fovAmplitudeField;
    private bool hasCachedBaseVfx = false;

    private ColorAdjustments shroomColorAdjustments;
    private MotionBlur shroomMotionBlur;
    private ChromaticAberration shroomChromatic;
    private LensDistortion shroomDistortion;
    private Bloom shroomBloom;

    private float origSaturation;
    private bool origSaturationOverrideState;
    private float origMotionBlurIntensity;
    private bool origMotionBlurOverrideState;
    private float origChromatic;
    private float origDistortion;
    private float origLensScale = 1f;
    private float origLensXMult = 1f;
    private float origLensYMult = 1f;
    private float origBloom;
    private bool origDistortionOverrideState;
    private bool origScaleOverrideState;
    private bool origXMultOverrideState;
    private bool origYMultOverrideState;
    private bool hasCachedVolumeOverrides = false;

    [ContextMenu("套用預設四階段飽和度與殘影數值")]
    public void ApplyDefaultStageCurves()
    {
        if (stagePresets == null || stagePresets.Count < 4) return;

        stagePresets[0].stageTitle = "階段 I：色彩飽和躍升";
        stagePresets[0].saturation = 58f;
        stagePresets[0].afterimageIntensity = 0f;

        stagePresets[1].stageTitle = "階段 II：視覺殘影浮現";
        stagePresets[1].saturation = 68f;
        stagePresets[1].afterimageIntensity = 0.74f;

        stagePresets[2].stageTitle = "階段 III：空間扭曲加劇";
        stagePresets[2].saturation = 78f;
        stagePresets[2].afterimageIntensity = 0.85f;

        stagePresets[3].stageTitle = "階段 IV：深層迷幻";
        stagePresets[3].saturation = 88f;
        stagePresets[3].afterimageIntensity = 0.94f;
    }

    void Awake()
    {
        CollectMushroomList();

        int currentDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
        bool isTargetMode = (currentDefect == shroomDefectId);

        VisualAfterimageRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.trailIntensity = 0f;

        if (!isTargetMode)
        {
            SetAllMushroomsActive(false);
            if (progressPromptText != null)
                progressPromptText.text = string.Empty;
            enabled = false;
            return;
        }

        SetAllMushroomsActive(true);
        PrepareMushroomAnchors();
        SetupMushroomsInteractable();

        cachedTaskManager = ResolveTaskManager();
        cachedWaypointGuide = ResolveWaypointGuide();
        SyncActiveMushroomWaypoints();
    }

    void Start()
    {
        if (visualEffectManager == null)
            visualEffectManager = FindAnyObjectByType<VisualEffectManager>(FindObjectsInactive.Include);

        if (Camera.main != null)
            playerReference = Camera.main.transform;
        else
        {
            PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
            if (pm != null) playerReference = pm.transform;
        }

        CacheBaselineVisualSettings();
        SyncActiveMushroomWaypoints();
        UpdateProgressUI();
    }

    void Update()
    {
        if (enableWaypointGuide && !isAllCompleted)
        {
            SyncActiveMushroomWaypoints();
        }

        if (currentStageIndex < 0) return;

        float dt = stageTransitionSpeed * Time.deltaTime;
        activeSaturation = Mathf.Lerp(activeSaturation, targetSaturation, dt);
        activeHueSpeed = Mathf.Lerp(activeHueSpeed, targetHueSpeed, dt);
        activeBreatheSpeed = Mathf.Lerp(activeBreatheSpeed, targetBreatheSpeed, dt);
        activeFovAmplitude = Mathf.Lerp(activeFovAmplitude, targetFovAmplitude, dt);
        activeAfterimage = Mathf.Lerp(activeAfterimage, targetAfterimage, dt);
        activeDistortionIntensity = Mathf.Lerp(activeDistortionIntensity, targetDistortionIntensity, dt);
        activeDistortionWave = Mathf.Lerp(activeDistortionWave, targetDistortionWave, dt);
        activeLensScale = Mathf.Lerp(activeLensScale, targetLensScale, dt);
        activeChromatic = Mathf.Lerp(activeChromatic, targetChromatic, dt);
        activeBloom = Mathf.Lerp(activeBloom, targetBloom, dt);

        ApplyStageVisuals();
    }

    void OnDisable()
    {
        RestoreBaselineVisualSettings();

        if (cachedWaypointGuide != null)
            cachedWaypointGuide.ClearAdditionalTargets();
    }

    private void CollectMushroomList()
    {
        if (!autoCollectChildMushrooms) return;

        mushroomObjects.Clear();
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject childObj = transform.GetChild(i).gameObject;
            if (childObj != null)
                mushroomObjects.Add(childObj);
        }
    }

    private void SetAllMushroomsActive(bool active)
    {
        for (int i = 0; i < mushroomObjects.Count; i++)
        {
            if (mushroomObjects[i] != null)
                mushroomObjects[i].SetActive(active);
        }
    }

    private void PrepareMushroomAnchors()
    {
        mushroomAnchors.Clear();
        for (int i = 0; i < mushroomObjects.Count; i++)
        {
            GameObject mush = mushroomObjects[i];
            if (mush == null) continue;

            Transform anchor = GetOrCreateWaypointAnchor(mush.transform);
            mushroomAnchors[mush] = anchor;
        }
    }

    private Transform GetOrCreateWaypointAnchor(Transform parentMushroom)
    {
        Transform existing = parentMushroom.Find("Waypoint_Anchor");
        if (existing != null)
        {
            existing.localPosition = new Vector3(0f, waypointHeightOffset, 0f);
            return existing;
        }

        GameObject anchorObj = new GameObject("Waypoint_Anchor");
        anchorObj.transform.SetParent(parentMushroom, false);
        anchorObj.transform.localPosition = new Vector3(0f, waypointHeightOffset, 0f);
        return anchorObj.transform;
    }

    public void SyncActiveMushroomWaypoints()
    {
        if (cachedTaskManager == null)
            cachedTaskManager = ResolveTaskManager();
        if (cachedWaypointGuide == null)
            cachedWaypointGuide = ResolveWaypointGuide();

        bool isStepReached = (cachedTaskManager == null || targetStepIndex < 0) ||
                             (!cachedTaskManager.IsTaskCompleted && cachedTaskManager.CurrentStepIndex == targetStepIndex);

        bool shouldDisplayNow = enableWaypointGuide && showThroughWallGuide && !isAllCompleted && isStepReached;

        Transform primaryAnchor = shouldDisplayNow ? GetPrimaryRemainingMushroomAnchor() : null;

        if (cachedTaskManager != null && cachedTaskManager.taskProfiles != null)
        {
            for (int i = 0; i < cachedTaskManager.taskProfiles.Count; i++)
            {
                var profile = cachedTaskManager.taskProfiles[i];
                if (profile != null && profile.defectId == shroomDefectId)
                {
                    if (profile.steps != null && targetStepIndex >= 0 && targetStepIndex < profile.steps.Count && profile.steps[targetStepIndex] != null)
                    {
                        profile.steps[targetStepIndex].waypointTarget = primaryAnchor;
                        profile.steps[targetStepIndex].showThroughWallGuide = shouldDisplayNow && (primaryAnchor != null);
                    }
                    break;
                }
            }
        }

        if (cachedWaypointGuide != null)
        {
            if (shouldDisplayNow && showAllMushroomsSimultaneously)
            {
                CollectAllRemainingAnchors(activeAnchorBuffer);
                cachedWaypointGuide.SetAdditionalTargets(activeAnchorBuffer);
            }
            else
            {
                cachedWaypointGuide.ClearAdditionalTargets();
            }
        }
    }

    private void CollectAllRemainingAnchors(List<Transform> results)
    {
        results.Clear();
        for (int i = 0; i < mushroomObjects.Count; i++)
        {
            GameObject mush = mushroomObjects[i];
            if (mush == null || !mush.activeSelf) continue;

            if (!mushroomAnchors.TryGetValue(mush, out Transform anchor) || anchor == null)
            {
                anchor = GetOrCreateWaypointAnchor(mush.transform);
                mushroomAnchors[mush] = anchor;
            }
            results.Add(anchor);
        }
    }

    private Transform GetPrimaryRemainingMushroomAnchor()
    {
        GameObject bestMushroom = null;
        float bestDistSqr = float.MaxValue;

        Vector3 refPos = playerReference != null
            ? playerReference.position
            : (Camera.main != null ? Camera.main.transform.position : transform.position);

        for (int i = 0; i < mushroomObjects.Count; i++)
        {
            GameObject mush = mushroomObjects[i];
            if (mush == null || !mush.activeSelf) continue;

            if (showAllMushroomsSimultaneously || !trackNearestMushroom)
            {
                bestMushroom = mush;
                break;
            }

            float dSqr = (mush.transform.position - refPos).sqrMagnitude;
            if (dSqr < bestDistSqr)
            {
                bestDistSqr = dSqr;
                bestMushroom = mush;
            }
        }

        if (bestMushroom == null) return null;

        if (mushroomAnchors.TryGetValue(bestMushroom, out Transform cachedAnchor) && cachedAnchor != null)
            return cachedAnchor;

        Transform created = GetOrCreateWaypointAnchor(bestMushroom.transform);
        mushroomAnchors[bestMushroom] = created;
        return created;
    }

    private TaskManager ResolveTaskManager()
    {
        if (TaskManager.Instance != null) return TaskManager.Instance;

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            TaskManager mgr = gm.GetComponent<TaskManager>();
            if (mgr != null) return mgr;
        }
        return FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);
    }

    private TaskWaypointGuide ResolveWaypointGuide()
    {
        if (TaskWaypointGuide.Instance != null) return TaskWaypointGuide.Instance;

        GameObject gm = GameObject.Find("GameManager");
        if (gm != null)
        {
            TaskWaypointGuide guide = gm.GetComponent<TaskWaypointGuide>();
            if (guide != null) return guide;
        }
        return FindAnyObjectByType<TaskWaypointGuide>(FindObjectsInactive.Include);
    }

    private void SetupMushroomsInteractable()
    {
        int interactableLayer = LayerMask.NameToLayer("Interactable");

        for (int i = 0; i < mushroomObjects.Count; i++)
        {
            GameObject mush = mushroomObjects[i];
            if (mush == null) continue;

            if (interactableLayer != -1)
                SetLayerRecursively(mush, interactableLayer);

            if (!HasNonTriggerCollider(mush))
            {
                Bounds bounds = CalculateRendererBounds(mush);
                SphereCollider sphere = mush.AddComponent<SphereCollider>();
                sphere.isTrigger = false;
                sphere.center = mush.transform.InverseTransformPoint(bounds.center);
                float maxAxis = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
                sphere.radius = Mathf.Max(0.15f, (maxAxis * 0.5f) * colliderScaleMultiplier);
            }

            InteractableObject interactable = mush.GetComponent<InteractableObject>();
            if (interactable == null)
                interactable = mush.AddComponent<InteractableObject>();

            interactable.isInteractable = true;
            interactable.defaultPrompt = string.IsNullOrWhiteSpace(collectPromptText) ? "採集蘑菇" : collectPromptText;

            if (interactable.onInteract == null)
                interactable.onInteract = new UnityEvent();

            GameObject capturedMush = mush;
            interactable.onInteract.AddListener(() => CollectSingleMushroom(capturedMush));
        }
    }

    public void CollectSingleMushroom(GameObject mushroom)
    {
        if (mushroom == null || !mushroom.activeSelf) return;

        InteractableObject interactable = mushroom.GetComponent<InteractableObject>();
        if (interactable != null)
            interactable.SetInteractable(false);

        mushroom.SetActive(false);
        collectedCount++;

        PlaySound(collectClip);
        SyncActiveMushroomWaypoints();

        MushroomStagePreset activePreset = AdvanceToStageForCount(collectedCount);

        UpdateProgressUI();
        PlaySound(stageUpClip);
        onStageIncreased?.Invoke();

        string stageName = activePreset != null ? activePreset.stageTitle : $"第 {collectedCount} 階段";
        Debug.Log($"[PsychedelicMushroomManager] 已採集第 {collectedCount}/{totalRequiredCount} 朵蘑菇，進入「{stageName}」");

        if (!isAllCompleted && totalRequiredCount > 0 && collectedCount >= totalRequiredCount)
        {
            isAllCompleted = true;
            SyncActiveMushroomWaypoints();
            HandleAllMushroomsCollected();
            return;
        }

        if (activePreset != null && activePreset.stageDialogue != null && activePreset.stageDialogue.Count > 0)
        {
            TriggerDialogueSafe(activePreset.stageDialogue, null);
        }
    }

    private MushroomStagePreset AdvanceToStageForCount(int count)
    {
        if (stagePresets == null || stagePresets.Count == 0)
            return null;

        int nextStage = Mathf.Clamp(count - 1, 0, stagePresets.Count - 1);
        currentStageIndex = nextStage;

        MushroomStagePreset preset = stagePresets[currentStageIndex];
        if (preset == null) return null;

        targetSaturation = preset.saturation;
        targetHueSpeed = preset.hueSpeed;
        targetBreatheSpeed = preset.breatheSpeed;
        targetFovAmplitude = preset.fovAmplitude;
        targetAfterimage = preset.afterimageIntensity;
        targetDistortionIntensity = preset.lensDistortionIntensity;
        targetDistortionWave = preset.distortionWaveAmplitude;
        targetLensScale = preset.lensScale;
        targetChromatic = preset.chromaticAberration;
        targetBloom = preset.bloomIntensity;

        return preset;
    }

    private void HandleAllMushroomsCollected()
    {
        if (progressPromptText != null)
            progressPromptText.text = $"✔ 已收集全部蘑菇（{collectedCount} / {totalRequiredCount}）";

        if (onAllCollectedDialogue != null && onAllCollectedDialogue.Count > 0)
        {
            TriggerDialogueSafe(onAllCollectedDialogue, FinalizeTaskCompletion);
        }
        else
        {
            FinalizeTaskCompletion();
        }
    }

    private void FinalizeTaskCompletion()
    {
        if (completeTaskOnAllCollected)
        {
            if (cachedTaskManager == null)
                cachedTaskManager = ResolveTaskManager();

            if (cachedTaskManager != null)
            {
                if (targetStepIndex >= 0)
                    cachedTaskManager.CompleteSpecificStep(targetStepIndex);
                else
                    cachedTaskManager.CompleteCurrentStep();
            }
        }

        onAllMushroomsCollected?.Invoke();
    }

    private void CacheBaselineVisualSettings()
    {
        if (visualEffectManager != null)
        {
            baseHueSpeed = visualEffectManager.shroomHueSpeed;
            baseBreatheSpeed = visualEffectManager.shroomBreatheSpeed;

            fovAmplitudeField = typeof(VisualEffectManager).GetField(
                "shroomFovAmplitude",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            );
            if (fovAmplitudeField != null && fovAmplitudeField.FieldType == typeof(float))
            {
                baseFovAmplitude = (float)fovAmplitudeField.GetValue(visualEffectManager);
            }

            hasCachedBaseVfx = true;
        }

        if (visualEffectManager != null && visualEffectManager.shroomsVolume != null && visualEffectManager.shroomsVolume.profile != null)
        {
            var profile = visualEffectManager.shroomsVolume.profile;

            if (!profile.TryGet(out shroomColorAdjustments))
            {
                shroomColorAdjustments = profile.Add<ColorAdjustments>(true);
            }

            if (shroomColorAdjustments != null)
            {
                origSaturationOverrideState = shroomColorAdjustments.saturation.overrideState;
                origSaturation = shroomColorAdjustments.saturation.value;
                shroomColorAdjustments.active = true;
                shroomColorAdjustments.saturation.overrideState = true;
            }

            if (!profile.TryGet(out shroomMotionBlur))
            {
                shroomMotionBlur = profile.Add<MotionBlur>(true);
            }

            if (shroomMotionBlur != null)
            {
                origMotionBlurOverrideState = shroomMotionBlur.intensity.overrideState;
                origMotionBlurIntensity = shroomMotionBlur.intensity.value;
                shroomMotionBlur.active = true;
                shroomMotionBlur.intensity.overrideState = true;
            }

            if (!profile.TryGet(out shroomDistortion))
            {
                shroomDistortion = profile.Add<LensDistortion>(true);
            }

            if (shroomDistortion != null)
            {
                origDistortionOverrideState = shroomDistortion.intensity.overrideState;
                origScaleOverrideState = shroomDistortion.scale.overrideState;
                origXMultOverrideState = shroomDistortion.xMultiplier.overrideState;
                origYMultOverrideState = shroomDistortion.yMultiplier.overrideState;

                origDistortion = shroomDistortion.intensity.value;
                origLensScale = shroomDistortion.scale.value;
                origLensXMult = shroomDistortion.xMultiplier.value;
                origLensYMult = shroomDistortion.yMultiplier.value;

                shroomDistortion.active = true;
                shroomDistortion.intensity.overrideState = true;
                shroomDistortion.scale.overrideState = true;
                shroomDistortion.xMultiplier.overrideState = true;
                shroomDistortion.yMultiplier.overrideState = true;
            }

            if (profile.TryGet(out shroomChromatic))
            {
                origChromatic = shroomChromatic.intensity.value;
                shroomChromatic.intensity.overrideState = true;
            }

            if (profile.TryGet(out shroomBloom))
            {
                origBloom = shroomBloom.intensity.value;
                shroomBloom.intensity.overrideState = true;
            }

            hasCachedVolumeOverrides = true;
        }

        activeSaturation = origSaturation;
        activeHueSpeed = baseHueSpeed;
        activeBreatheSpeed = baseBreatheSpeed;
        activeFovAmplitude = baseFovAmplitude;
        activeAfterimage = 0f;
        activeDistortionIntensity = origDistortion;
        activeDistortionWave = 0f;
        activeLensScale = origLensScale;
        activeChromatic = origChromatic;
        activeBloom = origBloom;
    }

    private void ApplyStageVisuals()
    {
        if (visualEffectManager != null && hasCachedBaseVfx)
        {
            visualEffectManager.shroomHueSpeed = activeHueSpeed;
            visualEffectManager.shroomBreatheSpeed = activeBreatheSpeed;

            if (fovAmplitudeField != null)
            {
                fovAmplitudeField.SetValue(visualEffectManager, activeFovAmplitude);
            }
        }

        // 套用視覺殘影（優先使用專屬 RenderGraph 殘影著色器；若尚未加入 Renderer 則自動啟用 URP MotionBlur 備援）
        bool enableAfterimage = activeAfterimage > 0.01f;
        VisualAfterimageRenderFeature.isGlobalActive = enableAfterimage;
        VisualAfterimageRenderFeature.trailIntensity = activeAfterimage;
        VisualAfterimageRenderFeature.chromaticTrail = activeChromatic;

        if (hasCachedVolumeOverrides)
        {
            if (shroomColorAdjustments != null)
                shroomColorAdjustments.saturation.value = activeSaturation;

            if (shroomMotionBlur != null)
            {
                shroomMotionBlur.intensity.value = (!VisualAfterimageRenderFeature.isRendererFeaturePresent && enableAfterimage)
                    ? Mathf.Clamp01(activeAfterimage)
                    : origMotionBlurIntensity;
            }

            if (shroomDistortion != null)
            {
                float wavePulse = Mathf.Sin(Time.time * activeBreatheSpeed) * activeDistortionWave;
                shroomDistortion.intensity.value = Mathf.Clamp(activeDistortionIntensity + wavePulse, -1f, 1f);
                shroomDistortion.scale.value = activeLensScale;

                float axisWarp = Mathf.Sin(Time.time * (activeBreatheSpeed * 0.75f)) * (activeDistortionWave * 1.4f);
                shroomDistortion.xMultiplier.value = Mathf.Clamp(1f + axisWarp, 0.4f, 1.5f);
                shroomDistortion.yMultiplier.value = Mathf.Clamp(1f - axisWarp, 0.4f, 1.5f);
            }

            if (shroomChromatic != null)
                shroomChromatic.intensity.value = activeChromatic;

            if (shroomBloom != null)
                shroomBloom.intensity.value = activeBloom;
        }
    }

    private void RestoreBaselineVisualSettings()
    {
        VisualAfterimageRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.trailIntensity = 0f;

        if (visualEffectManager != null && hasCachedBaseVfx)
        {
            visualEffectManager.shroomHueSpeed = baseHueSpeed;
            visualEffectManager.shroomBreatheSpeed = baseBreatheSpeed;

            if (fovAmplitudeField != null)
            {
                fovAmplitudeField.SetValue(visualEffectManager, baseFovAmplitude);
            }
        }

        if (hasCachedVolumeOverrides)
        {
            if (shroomColorAdjustments != null)
            {
                shroomColorAdjustments.saturation.value = origSaturation;
                shroomColorAdjustments.saturation.overrideState = origSaturationOverrideState;
            }

            if (shroomMotionBlur != null)
            {
                shroomMotionBlur.intensity.value = origMotionBlurIntensity;
                shroomMotionBlur.intensity.overrideState = origMotionBlurOverrideState;
            }

            if (shroomDistortion != null)
            {
                shroomDistortion.intensity.value = origDistortion;
                shroomDistortion.scale.value = origLensScale;
                shroomDistortion.xMultiplier.value = origLensXMult;
                shroomDistortion.yMultiplier.value = origLensYMult;

                shroomDistortion.intensity.overrideState = origDistortionOverrideState;
                shroomDistortion.scale.overrideState = origScaleOverrideState;
                shroomDistortion.xMultiplier.overrideState = origXMultOverrideState;
                shroomDistortion.yMultiplier.overrideState = origYMultOverrideState;
            }

            if (shroomChromatic != null)
                shroomChromatic.intensity.value = origChromatic;

            if (shroomBloom != null)
                shroomBloom.intensity.value = origBloom;
        }
    }

    private void TriggerDialogueSafe(List<DialogueLine> lines, System.Action onComplete)
    {
        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        if (dlgMgr != null && !DialogueManager.IsDialogueOpen)
            dlgMgr.StartDialogue(lines, onComplete);
        else
            onComplete?.Invoke();
    }

    private void UpdateProgressUI()
    {
        if (progressPromptText == null) return;

        if (currentStageIndex >= 0 && stagePresets != null && currentStageIndex < stagePresets.Count && stagePresets[currentStageIndex] != null)
        {
            string title = stagePresets[currentStageIndex].stageTitle;
            progressPromptText.text = $"【{title}】已採集蘑菇：{collectedCount} / {totalRequiredCount}";
        }
        else
        {
            progressPromptText.text = $"已採集蘑菇：{collectedCount} / {totalRequiredCount}";
        }
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip);
    }

    private bool HasNonTriggerCollider(GameObject root)
    {
        Collider[] cols = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null && cols[i].enabled && !cols[i].isTrigger)
                return true;
        }
        return false;
    }

    private void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
            SetLayerRecursively(child.gameObject, layer);
    }

    private Bounds CalculateRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(root.transform.position + Vector3.up * 0.2f, Vector3.one * 0.4f);

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            b.Encapsulate(renderers[i].bounds);
        return b;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null) continue;
            Vector3 anchorPos = child.TransformPoint(new Vector3(0f, waypointHeightOffset, 0f));
            Gizmos.DrawLine(child.position, anchorPos);
            Gizmos.DrawWireSphere(anchorPos, 0.14f);
        }
    }
}