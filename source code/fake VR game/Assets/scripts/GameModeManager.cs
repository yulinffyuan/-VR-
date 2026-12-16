using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using TMPro;

public class GameModeManager : MonoBehaviour
{
    public static GameModeManager Instance { get; private set; }

    private struct PanelSnapshot
    {
        public bool captured;
        public Vector2 anchoredPos;
        public Vector2 sizeDelta;
        public Vector3 localScale;
    }

    [Header("核心場景物件參考（遊戲場景由 Inspector 綁定，選單場景會自動偵測）")]
    public Camera mainCamera;
    [Tooltip("包含準心、任務指引與對話框的主 Canvas")]
    public Canvas mainCanvas;
    [Tooltip("包含虛擬搖桿的 TouchUICanvas")]
    public GameObject touchUICanvas;

    [Header("控制腳本參考")]
    public MagicWindowCamera cameraScript;
    public PlayerMovement playerScript;

    [Header("VR 雙眼分屏與空間 UI 參數")]
    [Tooltip("人眼瞳距的一半（預設 0.032m = 兩眼間距 6.4cm）")]
    public float halfEyeDistance = 0.032f;
    [Tooltip("遊戲內懸浮距離（0.45m 小於碰撞半徑，防止貼牆穿模）")]
    public float vrCanvasDistance = 0.45f;
    [Tooltip("主選單與障礙選擇選單的懸浮距離（稍遠一點閱讀更舒適）")]
    public float vrMenuCanvasDistance = 0.55f;

    [Header("VR 專屬：對話框 (DialoguePanel) 大小與位置微調（不影響觸屏模式）")]
    [Tooltip("留空會自動在主 Canvas 下尋找名為 DialoguePanel 的物件")]
    public RectTransform dialoguePanel;
    [Tooltip("VR 模式下對話框的整體縮放倍率（建議 1.15 ~ 1.35，放大文字更易閱讀）")]
    [Range(0.5f, 2.0f)]
    public float vrDialogueScale = 1.2f;
    [Tooltip("VR 模式下對話框的位置偏移（例如 Y 設為 35 可讓視線不用壓太低）")]
    public Vector2 vrDialoguePosOffset = new Vector2(0f, 35f);
    [Tooltip("VR 模式下對話框的指定寬高（設為 0 則沿用原本平面模式的寬高）")]
    public Vector2 vrDialogueSizeOverride = Vector2.zero;

    [Header("VR 專屬：任務指引 (TaskGuidancePanel) 大小與位置微調（不影響觸屏模式）")]
    [Tooltip("留空會自動在主 Canvas 下尋找名為 TaskGuidancePanel 的物件")]
    public RectTransform taskGuidancePanel;
    [Tooltip("VR 模式下任務面板的整體縮放倍率（建議 1.1 ~ 1.3）")]
    [Range(0.5f, 2.0f)]
    public float vrTaskPanelScale = 1.15f;
    [Tooltip("VR 模式下任務面板的位置偏移（例如 X 設為 55 可避開 VR 鏡片左側邊緣模糊區）")]
    public Vector2 vrTaskPanelPosOffset = new Vector2(55f, 0f);
    [Tooltip("VR 模式下任務面板的指定寬度（設為 0 則沿用原本寬度，高度仍依內容自動伸縮）")]
    public float vrTaskPanelWidthOverride = 0f;

    private Camera rightEyeCamera;
    public Camera RightEyeCamera => isVRModeActive ? rightEyeCamera : null;
    private GameObject menuEyeRig;
    private Transform originalCanvasParent;
    private Coroutine rebuildCoroutine;
    private bool isVRModeActive = false;

    private PanelSnapshot dialogueSnapshot;
    private PanelSnapshot taskSnapshot;

    private static void EnsureDefaultModePrefs()
    {
        // 新玩家首次啟動時（尚未有任何模式紀錄），預設開啟觸屏模式
        if (!PlayerPrefs.HasKey("TouchEnabled") && PlayerPrefs.GetInt("VRMode", 0) == 0)
        {
            PlayerPrefs.SetInt("TouchEnabled", 1);
            PlayerPrefs.Save();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsurePersistentManager()
    {
        EnsureDefaultModePrefs();

        if (Instance == null)
        {
            GameObject host = new GameObject("[GameModeManager_Persistent]");
            DontDestroyOnLoad(host);
            host.AddComponent<GameModeManager>();
        }
    }

    void Awake()
    {
        EnsureDefaultModePrefs();

        if (Instance != null && Instance != this)
        {
            Instance.AbsorbSceneReferences(this);
            Destroy(this);
            return;
        }

        if (GetComponents<Component>().Length > 2)
        {
            GameObject host = new GameObject("[GameModeManager_Persistent]");
            DontDestroyOnLoad(host);
            GameModeManager persistent = host.AddComponent<GameModeManager>();
            persistent.AbsorbSceneReferences(this);
            Destroy(this);
            return;
        }

        Instance = this;
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
    }

    void OnEnable()
    {
        if (Instance == this)
            SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void Start()
    {
        if (Instance != this) return;
        BindCurrentSceneDefaults();
        CaptureSubPanelSnapshots();
        ApplyCurrentModes();
    }

    // 支援在 Play 執行期間直接於 Inspector 拖曳調整 VR 面板大小與位置並即時預覽
    void OnValidate()
    {
        if (Application.isPlaying && Instance == this && isVRModeActive)
        {
            ApplyVRSubPanelOverrides();
            RebuildAllTMPTexts();
        }
    }

    private void AbsorbSceneReferences(GameModeManager sceneMgr)
    {
        halfEyeDistance = sceneMgr.halfEyeDistance;
        vrCanvasDistance = sceneMgr.vrCanvasDistance;
        vrMenuCanvasDistance = sceneMgr.vrMenuCanvasDistance;

        vrDialogueScale = sceneMgr.vrDialogueScale;
        vrDialoguePosOffset = sceneMgr.vrDialoguePosOffset;
        vrDialogueSizeOverride = sceneMgr.vrDialogueSizeOverride;

        vrTaskPanelScale = sceneMgr.vrTaskPanelScale;
        vrTaskPanelPosOffset = sceneMgr.vrTaskPanelPosOffset;
        vrTaskPanelWidthOverride = sceneMgr.vrTaskPanelWidthOverride;

        mainCamera = sceneMgr.mainCamera != null ? sceneMgr.mainCamera : Camera.main;
        mainCanvas = sceneMgr.mainCanvas != null ? sceneMgr.mainCanvas : FindPrimarySceneCanvas();
        touchUICanvas = sceneMgr.touchUICanvas;
        cameraScript = sceneMgr.cameraScript;
        playerScript = sceneMgr.playerScript;

        dialoguePanel = sceneMgr.dialoguePanel;
        taskGuidancePanel = sceneMgr.taskGuidancePanel;
        dialogueSnapshot.captured = false;
        taskSnapshot.captured = false;

        rightEyeCamera = null;
        menuEyeRig = null;
        originalCanvasParent = mainCanvas != null ? mainCanvas.transform.parent : null;

        BindCurrentSceneDefaults();
        CaptureSubPanelSnapshots();
        ApplyCurrentModes();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        rightEyeCamera = null;
        menuEyeRig = null;
        dialoguePanel = null;
        taskGuidancePanel = null;
        touchUICanvas = null;
        dialogueSnapshot.captured = false;
        taskSnapshot.captured = false;

        BindCurrentSceneDefaults();
        CaptureSubPanelSnapshots();
        ApplyCurrentModes();

        if (rebuildCoroutine != null) StopCoroutine(rebuildCoroutine);
        rebuildCoroutine = StartCoroutine(DelayedSceneVRRefresh());
    }

    private void BindCurrentSceneDefaults()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;

        if (mainCanvas == null)
        {
            mainCanvas = FindPrimarySceneCanvas();
            originalCanvasParent = mainCanvas != null ? mainCanvas.transform.parent : null;
        }

        if (touchUICanvas == null)
        {
            TouchUIManager touchMgr = FindAnyObjectByType<TouchUIManager>(FindObjectsInactive.Include);
            if (touchMgr != null) touchUICanvas = touchMgr.gameObject;
        }

        if (mainCanvas != null)
        {
            if (dialoguePanel == null)
            {
                Transform foundDialogue = mainCanvas.transform.Find("DialoguePanel");
                if (foundDialogue != null) dialoguePanel = foundDialogue.GetComponent<RectTransform>();
            }

            if (taskGuidancePanel == null)
            {
                Transform foundTask = mainCanvas.transform.Find("TaskGuidancePanel");
                if (foundTask != null) taskGuidancePanel = foundTask.GetComponent<RectTransform>();
            }
        }
    }

    private void CaptureSubPanelSnapshots()
    {
        if (!dialogueSnapshot.captured && dialoguePanel != null)
        {
            Vector3 currentScale = dialoguePanel.localScale;
            dialogueSnapshot = new PanelSnapshot
            {
                captured = true,
                anchoredPos = dialoguePanel.anchoredPosition,
                sizeDelta = dialoguePanel.sizeDelta,
                localScale = currentScale.sqrMagnitude > 0.001f ? currentScale : Vector3.one
            };
        }

        if (!taskSnapshot.captured && taskGuidancePanel != null)
        {
            Vector3 currentScale = taskGuidancePanel.localScale;
            taskSnapshot = new PanelSnapshot
            {
                captured = true,
                anchoredPos = taskGuidancePanel.anchoredPosition,
                sizeDelta = taskGuidancePanel.sizeDelta,
                localScale = currentScale.sqrMagnitude > 0.001f ? currentScale : Vector3.one
            };
        }
    }

    private Canvas FindPrimarySceneCanvas()
    {
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas c = canvases[i];
            if (c != null && c.isRootCanvas && c.name != "TouchUICanvas" && c.GetComponent<TouchUIManager>() == null)
            {
                return c;
            }
        }
        return canvases.Length > 0 ? canvases[0] : null;
    }

    void LateUpdate()
    {
        if (isVRModeActive && mainCamera != null && rightEyeCamera != null && rightEyeCamera.gameObject.activeSelf)
        {
            Vector3 basePos = mainCamera.transform.localPosition;
            if (Mathf.Abs(basePos.x + halfEyeDistance) > 0.001f)
            {
                basePos.x -= halfEyeDistance;
                mainCamera.transform.localPosition = basePos;
            }

            rightEyeCamera.fieldOfView = mainCamera.fieldOfView;
            rightEyeCamera.transform.localPosition = new Vector3(
                basePos.x + (halfEyeDistance * 2f),
                basePos.y,
                basePos.z
            );
            rightEyeCamera.transform.localRotation = mainCamera.transform.localRotation;
        }
    }

    /// <summary>
    /// 供 DialogueManager 在開啟對話時查詢當前模式應有的對話框目標縮放值
    /// </summary>
    public Vector3 GetDialoguePanelTargetScale()
    {
        Vector3 baseScale = dialogueSnapshot.captured ? dialogueSnapshot.localScale : Vector3.one;
        return isVRModeActive ? baseScale * vrDialogueScale : baseScale;
    }

    public void ApplyCurrentModes()
    {
        EnsureDefaultModePrefs();
        BindCurrentSceneDefaults();
        CaptureSubPanelSnapshots();

        isVRModeActive = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool isTouch = PlayerPrefs.GetInt("TouchEnabled", 1) == 1;
        bool isDebug = PlayerPrefs.GetInt("DebugMode", 0) == 1;

        if (isVRModeActive && isTouch)
        {
            isTouch = false;
            PlayerPrefs.SetInt("TouchEnabled", 0);
            PlayerPrefs.Save();
        }

        if (mainCamera != null)
        {
            if (isVRModeActive)
            {
                mainCamera.nearClipPlane = 0.05f;
                SetupDualCameraVR(true);
                SetupCanvasForVR();
                ApplyVRSubPanelOverrides();
            }
            else
            {
                mainCamera.nearClipPlane = 0.1f;
                SetupDualCameraVR(false);
                SetupCanvasForFlatScreen();
                RestoreFlatScreenSubPanels();
            }
        }

        // 若暫停選單、設定介面或對話框正開啟中，暫時停用觸屏搖桿避免遮擋介面
        if (touchUICanvas != null)
        {
            bool isBlockedByUI = PauseMenuManager.IsMenuOpen ||
                                 DialogueManager.IsDialogueOpen ||
                                 Time.timeScale == 0f;
            touchUICanvas.SetActive(!isVRModeActive && isTouch && !isBlockedByUI);
        }

        if (cameraScript != null) cameraScript.RefreshSettings();
        if (playerScript != null) playerScript.RefreshSettings();

        if (rebuildCoroutine != null) StopCoroutine(rebuildCoroutine);
        rebuildCoroutine = StartCoroutine(RebuildTextsNextFrame());

        Debug.Log($"[GameModeManager] 場景「{SceneManager.GetActiveScene().name}」模式套用 -> VR:{isVRModeActive}, 觸屏:{isTouch}, 開發者:{isDebug}");
    }

    private void ApplyVRSubPanelOverrides()
    {
        if (dialoguePanel != null && dialogueSnapshot.captured)
        {
            dialoguePanel.anchoredPosition = dialogueSnapshot.anchoredPos + vrDialoguePosOffset;
            dialoguePanel.sizeDelta = new Vector2(
                vrDialogueSizeOverride.x > 10f ? vrDialogueSizeOverride.x : dialogueSnapshot.sizeDelta.x,
                vrDialogueSizeOverride.y > 10f ? vrDialogueSizeOverride.y : dialogueSnapshot.sizeDelta.y
            );

            bool isCurrentlyHidden = dialoguePanel.localScale.sqrMagnitude < 0.001f
                                     && (DialogueManager.Instance == null || !DialogueManager.IsDialogueOpen);
            if (!isCurrentlyHidden)
            {
                dialoguePanel.localScale = dialogueSnapshot.localScale * vrDialogueScale;
            }
        }

        if (taskGuidancePanel != null && taskSnapshot.captured)
        {
            taskGuidancePanel.anchoredPosition = taskSnapshot.anchoredPos + vrTaskPanelPosOffset;
            float targetWidth = vrTaskPanelWidthOverride > 10f ? vrTaskPanelWidthOverride : taskSnapshot.sizeDelta.x;
            taskGuidancePanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            taskGuidancePanel.localScale = taskSnapshot.localScale * vrTaskPanelScale;
            LayoutRebuilder.ForceRebuildLayoutImmediate(taskGuidancePanel);
        }
    }

    private void RestoreFlatScreenSubPanels()
    {
        if (dialoguePanel != null && dialogueSnapshot.captured)
        {
            dialoguePanel.anchoredPosition = dialogueSnapshot.anchoredPos;
            dialoguePanel.sizeDelta = dialogueSnapshot.sizeDelta;

            bool isCurrentlyHidden = dialoguePanel.localScale.sqrMagnitude < 0.001f
                                     && (DialogueManager.Instance == null || !DialogueManager.IsDialogueOpen);
            if (!isCurrentlyHidden)
            {
                dialoguePanel.localScale = dialogueSnapshot.localScale;
            }
        }

        if (taskGuidancePanel != null && taskSnapshot.captured)
        {
            taskGuidancePanel.anchoredPosition = taskSnapshot.anchoredPos;
            taskGuidancePanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, taskSnapshot.sizeDelta.x);
            taskGuidancePanel.localScale = taskSnapshot.localScale;
            LayoutRebuilder.ForceRebuildLayoutImmediate(taskGuidancePanel);
        }
    }

    private Transform GetOrCreateEyeParent()
    {
        if (mainCamera == null) return null;

        // 遊戲主場景優先向 MagicWindowCamera 取得最內層的 PitchContainer，
        // 確保右眼相機與 VR Canvas 會跟著右蘑菇頭 / 方向鍵的 Yaw 與 Pitch 同步轉動
        if (cameraScript == null)
            cameraScript = mainCamera.GetComponent<MagicWindowCamera>();

        if (cameraScript != null)
            return cameraScript.EnsureCameraRig();

        if (mainCamera.transform.parent != null)
            return mainCamera.transform.parent;

        if (menuEyeRig == null)
        {
            menuEyeRig = new GameObject("VREyeRig");
            menuEyeRig.transform.position = mainCamera.transform.position;
            menuEyeRig.transform.rotation = mainCamera.transform.rotation;
            mainCamera.transform.SetParent(menuEyeRig.transform, true);
        }

        return menuEyeRig.transform;
    }

    private void SetupDualCameraVR(bool enable)
    {
        if (mainCamera == null) return;

        if (enable)
        {
            Transform eyeParent = GetOrCreateEyeParent();

            mainCamera.rect = new Rect(0f, 0f, 0.5f, 1f);
            mainCamera.transform.localPosition = new Vector3(-halfEyeDistance, 0f, 0f);
            mainCamera.transform.localRotation = Quaternion.identity;

            EnsureRightEyeCamera(eyeParent);
            if (rightEyeCamera != null)
            {
                rightEyeCamera.gameObject.SetActive(true);
                rightEyeCamera.fieldOfView = mainCamera.fieldOfView;
                rightEyeCamera.nearClipPlane = mainCamera.nearClipPlane;
                rightEyeCamera.farClipPlane = mainCamera.farClipPlane;
                rightEyeCamera.cullingMask = mainCamera.cullingMask;
                rightEyeCamera.clearFlags = mainCamera.clearFlags;
                rightEyeCamera.backgroundColor = mainCamera.backgroundColor;
                rightEyeCamera.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                rightEyeCamera.transform.localPosition = new Vector3(halfEyeDistance, 0f, 0f);
                rightEyeCamera.transform.localRotation = Quaternion.identity;
            }
        }
        else
        {
            mainCamera.rect = new Rect(0f, 0f, 1f, 1f);
            mainCamera.transform.localPosition = Vector3.zero;
            mainCamera.transform.localRotation = Quaternion.identity;

            if (rightEyeCamera != null)
                rightEyeCamera.gameObject.SetActive(false);
        }
    }

    private void EnsureRightEyeCamera(Transform eyeParent)
    {
        if (rightEyeCamera != null || mainCamera == null || eyeParent == null) return;

        Transform existing = eyeParent.Find("RightEyeCamera");
        if (existing != null)
        {
            rightEyeCamera = existing.GetComponent<Camera>();
        }
        else
        {
            GameObject rightObj = new GameObject("RightEyeCamera");
            rightObj.transform.SetParent(eyeParent, false);
            rightEyeCamera = rightObj.AddComponent<Camera>();
        }

        var mainUrpData = mainCamera.GetUniversalAdditionalCameraData();
        var rightUrpData = rightEyeCamera.GetUniversalAdditionalCameraData();
        if (mainUrpData != null && rightUrpData != null)
        {
            rightUrpData.renderPostProcessing = mainUrpData.renderPostProcessing;
            rightUrpData.requiresColorOption = mainUrpData.requiresColorOption;
            rightUrpData.requiresDepthOption = mainUrpData.requiresDepthOption;
            rightUrpData.antialiasing = mainUrpData.antialiasing;
        }
    }

    private void SetupCanvasForVR()
    {
        if (mainCanvas == null || mainCamera == null) return;

        CanvasGroup[] groups = mainCanvas.GetComponentsInChildren<CanvasGroup>(true);
        float[] savedAlphas = new float[groups.Length];
        for (int i = 0; i < groups.Length; i++)
        {
            savedAlphas[i] = groups[i].alpha;
            if (groups[i].alpha <= 0.01f)
                groups[i].alpha = 1f;
        }

        mainCanvas.renderMode = RenderMode.WorldSpace;
        mainCanvas.worldCamera = mainCamera;
        mainCanvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                                            | AdditionalCanvasShaderChannels.Normal
                                            | AdditionalCanvasShaderChannels.Tangent;

        Transform canvasParent = GetOrCreateEyeParent();

        bool isMenuScene = (cameraScript == null && playerScript == null);
        float targetDistance = isMenuScene ? vrMenuCanvasDistance : vrCanvasDistance;

        float halfScreenAspect = (Screen.height > 0) ? ((Screen.width * 0.5f) / Screen.height) : 0.888f;
        float visibleHeight = 2f * targetDistance * Mathf.Tan(mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float visibleWidthPerEye = visibleHeight * halfScreenAspect;
        float fittedScale = Mathf.Min((visibleWidthPerEye * 0.86f) / 1920f, (visibleHeight * 0.86f) / 1080f);

        RectTransform rect = mainCanvas.GetComponent<RectTransform>();
        rect.SetParent(canvasParent, false);
        rect.sizeDelta = new Vector2(1920f, 1080f);
        rect.localPosition = new Vector3(0f, 0f, targetDistance);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * fittedScale;

        mainCanvas.enabled = false;
        mainCanvas.enabled = true;
        Canvas.ForceUpdateCanvases();

        for (int i = 0; i < groups.Length; i++)
            groups[i].alpha = savedAlphas[i];
    }

    private void SetupCanvasForFlatScreen()
    {
        if (mainCanvas == null) return;

        RectTransform rect = mainCanvas.GetComponent<RectTransform>();
        Transform eyeParent = mainCamera != null ? mainCamera.transform.parent : null;

        if (originalCanvasParent != null && originalCanvasParent != mainCamera.transform && originalCanvasParent != eyeParent)
            rect.SetParent(originalCanvasParent, false);
        else
            rect.SetParent(null, false);

        mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rect.localPosition = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;

        mainCanvas.enabled = false;
        mainCanvas.enabled = true;
        Canvas.ForceUpdateCanvases();
    }

    private IEnumerator DelayedSceneVRRefresh()
    {
        yield return null;
        if (isVRModeActive && mainCanvas != null)
        {
            SetupCanvasForVR();
            ApplyVRSubPanelOverrides();
        }
        RebuildAllTMPTexts();
    }

    private IEnumerator RebuildTextsNextFrame()
    {
        yield return null;
        RebuildAllTMPTexts();
    }

    public void RebuildAllTMPTexts()
    {
        if (mainCanvas != null)
        {
            mainCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1
                                                 | AdditionalCanvasShaderChannels.Normal
                                                 | AdditionalCanvasShaderChannels.Tangent;
        }

        Canvas.ForceUpdateCanvases();

        TMP_Text[] allTexts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allTexts.Length; i++)
        {
            TMP_Text tmp = allTexts[i];
            if (tmp == null) continue;

            tmp.UpdateMeshPadding();
            tmp.ForceMeshUpdate(true, true);
        }
    }
}
