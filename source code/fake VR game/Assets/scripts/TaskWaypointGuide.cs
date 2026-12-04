using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class TaskWaypointGuide : MonoBehaviour
{
    public static TaskWaypointGuide Instance { get; private set; }

    [Header("全域總開關（可隨時在程式或 Inspector 切換）")]
    [Tooltip("關閉後，無論當前任務步驟是否有設定導引目標，都會強制隱藏導引物")]
    public bool isGuideMasterEnabled = true;

    [Header("相機與 UI 參考")]
    [Tooltip("請拖入 Main Camera")]
    public Camera mainCamera;
    [Tooltip("請拖入 Canvas 下的 WaypointGuide_Root")]
    public RectTransform markerRect;
    public CanvasGroup markerCanvasGroup;
    [Tooltip("方向指示箭頭（當目標在畫面外時會自動旋轉指向目標方向）")]
    public RectTransform directionArrow;
    public TextMeshProUGUI distanceText;

    [Header("顯示與邊界參數")]
    [Tooltip("螢幕邊緣安全留白（像素），避免標記貼到 VR 鏡片最邊緣")]
    public float screenEdgeMargin = 75f;
    [Tooltip("當玩家距離目標小於此公尺數時自動淡出，避免擋住準心互動")]
    public float hideNearDistance = 1.3f;
    public float fadeSpeed = 10f;

    [Header("手動覆寫目標（選填，優先權高於 TaskManager）")]
    public Transform manualOverrideTarget;

    private Canvas parentCanvas;
    private RectTransform canvasRect;
    private float targetAlpha = 0f;
    private bool wasVisibleLastFrame = false;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CacheCanvasReferences();

        if (markerCanvasGroup != null)
        {
            markerCanvasGroup.alpha = 0f;
            markerCanvasGroup.blocksRaycasts = false;
            markerCanvasGroup.interactable = false;
        }
    }

    void Start()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;

        CacheCanvasReferences();
    }

    private void CacheCanvasReferences()
    {
        if (markerRect != null && parentCanvas == null)
        {
            parentCanvas = markerRect.GetComponentInParent<Canvas>();
            if (parentCanvas != null)
            {
                canvasRect = parentCanvas.GetComponent<RectTransform>();
            }
        }
    }

    void Update()
    {
        // Debug 模式下按 G 鍵可隨時開關隔牆導引物
        if (PlayerPrefs.GetInt("DebugMode", 0) == 1 && Keyboard.current != null)
        {
            if (Keyboard.current.gKey.wasPressedThisFrame)
            {
                ToggleGuide();
            }
        }

        UpdateWaypointProjection();
    }

    private void UpdateWaypointProjection()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (parentCanvas == null || canvasRect == null) CacheCanvasReferences();
        if (mainCamera == null || markerRect == null || canvasRect == null) return;

        Transform activeTarget = ResolveCurrentTarget();

        if (!isGuideMasterEnabled || activeTarget == null || Time.timeScale == 0f)
        {
            targetAlpha = 0f;
            wasVisibleLastFrame = false;
            ApplySmoothAlpha();
            return;
        }

        // 1. 計算玩家與目標的實際距離
        float distance = Vector3.Distance(mainCamera.transform.position, activeTarget.position);
        if (distanceText != null)
        {
            distanceText.text = $"{distance:F1} m";
        }

        // 靠近目標時自動淡出，讓玩家看清物體並對準準心
        bool shouldShow = distance > hideNearDistance;
        targetAlpha = shouldShow ? 1f : 0f;
        ApplySmoothAlpha();

        // 剛顯示時刷新一次距離文字網格，確保 World Space 模式下字體清晰
        if (shouldShow && !wasVisibleLastFrame && distanceText != null)
        {
            distanceText.UpdateMeshPadding();
            distanceText.ForceMeshUpdate(true, true);
        }
        wasVisibleLastFrame = shouldShow;

        // 2. 依據目前 Canvas 渲染模式選擇對應的投影演算法
        if (parentCanvas.renderMode == RenderMode.WorldSpace)
        {
            ProjectOntoWorldSpaceVRCanvas(activeTarget.position);
        }
        else
        {
            ProjectOntoOverlayCanvas(activeTarget.position);
        }
    }

    /// <summary>
    /// VR 雙眼分屏模式：直接從雙眼中心節點將 3D 目標投射到 1920x1080 世界空間畫布平面上，
    /// 不受 Camera.rect 半屏寬度與 FOV 影響，且自動限制在單眼可視安全框內
    /// </summary>
    private void ProjectOntoWorldSpaceVRCanvas(Vector3 targetWorldPos)
    {
        Transform eyeCenter = canvasRect.parent != null ? canvasRect.parent : mainCamera.transform;
        Vector3 dirInEyeSpace = eyeCenter.InverseTransformPoint(targetWorldPos);

        float halfW = Mathf.Max(100f, (canvasRect.rect.width * 0.5f) - screenEdgeMargin);
        float halfH = Mathf.Max(100f, (canvasRect.rect.height * 0.5f) - screenEdgeMargin);

        float planeZ = Mathf.Max(0.05f, canvasRect.localPosition.z);
        float scaleX = Mathf.Max(0.00001f, canvasRect.localScale.x);
        float scaleY = Mathf.Max(0.00001f, canvasRect.localScale.y);

        bool isBehind = dirInEyeSpace.z <= 0.01f;
        Vector2 projectedCanvasPos;

        if (!isBehind)
        {
            // 計算視線射線與前方浮動 HUD 平面的交點，並換算為 1920x1080 局部像素座標
            float t = planeZ / dirInEyeSpace.z;
            projectedCanvasPos = new Vector2(
                (dirInEyeSpace.x * t) / scaleX,
                (dirInEyeSpace.y * t) / scaleY
            );
        }
        else
        {
            // 目標在背後時，依 3D 空間中的左右上下方位推向畫布邊緣
            Vector2 xyDir = new Vector2(dirInEyeSpace.x, dirInEyeSpace.y);
            if (xyDir.sqrMagnitude < 0.0001f) xyDir = Vector2.down;
            projectedCanvasPos = xyDir.normalized * Mathf.Max(halfW, halfH) * 2f;
        }

        bool isOffScreen = isBehind
                           || Mathf.Abs(projectedCanvasPos.x) > halfW
                           || Mathf.Abs(projectedCanvasPos.y) > halfH;

        if (isOffScreen)
        {
            Vector2 dirFromCenter = projectedCanvasPos.normalized;
            if (dirFromCenter.sqrMagnitude < 0.001f) dirFromCenter = Vector2.down;

            float factorX = Mathf.Abs(dirFromCenter.x) > 0.001f ? halfW / Mathf.Abs(dirFromCenter.x) : float.MaxValue;
            float factorY = Mathf.Abs(dirFromCenter.y) > 0.001f ? halfH / Mathf.Abs(dirFromCenter.y) : float.MaxValue;
            float factor = Mathf.Min(factorX, factorY);

            projectedCanvasPos = dirFromCenter * factor;

            if (directionArrow != null)
            {
                float angle = Mathf.Atan2(dirFromCenter.y, dirFromCenter.x) * Mathf.Rad2Deg;
                directionArrow.localRotation = Quaternion.Euler(0f, 0f, angle + 90f);
            }
        }
        else
        {
            if (directionArrow != null)
            {
                directionArrow.localRotation = Quaternion.identity;
            }
        }

        markerRect.anchoredPosition = projectedCanvasPos;

        // 微幅浮於底板前方，避免在 3D 空間中與其他 UI 元件發生深度重疊閃爍
        Vector3 lp = markerRect.localPosition;
        markerRect.localPosition = new Vector3(lp.x, lp.y, -2f);
    }

    /// <summary>
    /// 一般平面 / 觸屏模式：使用全螢幕 ScreenSpaceOverlay 投影
    /// </summary>
    private void ProjectOntoOverlayCanvas(Vector3 targetWorldPos)
    {
        Vector3 screenPos = mainCamera.WorldToScreenPoint(targetWorldPos);
        bool isBehindCamera = screenPos.z < 0f;

        if (isBehindCamera)
        {
            screenPos.x = Screen.width - screenPos.x;
            screenPos.y = Screen.height - screenPos.y;
        }

        float minX = screenEdgeMargin;
        float maxX = Screen.width - screenEdgeMargin;
        float minY = screenEdgeMargin;
        float maxY = Screen.height - screenEdgeMargin;

        bool isOffScreen = isBehindCamera
                           || screenPos.x < minX || screenPos.x > maxX
                           || screenPos.y < minY || screenPos.y > maxY;

        Vector3 clampedScreenPos = screenPos;
        if (isOffScreen)
        {
            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 dirFromCenter = (new Vector2(screenPos.x, screenPos.y) - screenCenter).normalized;
            if (dirFromCenter.sqrMagnitude < 0.001f) dirFromCenter = Vector2.down;

            float halfW = (maxX - minX) * 0.5f;
            float halfH = (maxY - minY) * 0.5f;

            float scaleX = Mathf.Abs(dirFromCenter.x) > 0.001f ? halfW / Mathf.Abs(dirFromCenter.x) : float.MaxValue;
            float scaleY = Mathf.Abs(dirFromCenter.y) > 0.001f ? halfH / Mathf.Abs(dirFromCenter.y) : float.MaxValue;
            float scale = Mathf.Min(scaleX, scaleY);

            Vector2 edgePos = screenCenter + dirFromCenter * scale;
            clampedScreenPos.x = edgePos.x;
            clampedScreenPos.y = edgePos.y;

            if (directionArrow != null)
            {
                float angle = Mathf.Atan2(dirFromCenter.y, dirFromCenter.x) * Mathf.Rad2Deg;
                directionArrow.localRotation = Quaternion.Euler(0f, 0f, angle + 90f);
            }
        }
        else
        {
            if (directionArrow != null)
            {
                directionArrow.localRotation = Quaternion.identity;
            }
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, clampedScreenPos, null, out Vector2 localPoint))
        {
            markerRect.anchoredPosition = localPoint;
        }
    }

    private Transform ResolveCurrentTarget()
    {
        if (manualOverrideTarget != null)
            return manualOverrideTarget;

        if (TaskManager.Instance != null)
        {
            TaskStepData step = TaskManager.Instance.GetCurrentStepData();
            if (step != null && step.showThroughWallGuide && step.waypointTarget != null)
            {
                return step.waypointTarget;
            }
        }

        return null;
    }

    private void ApplySmoothAlpha()
    {
        if (markerCanvasGroup == null) return;
        markerCanvasGroup.alpha = Mathf.MoveTowards(markerCanvasGroup.alpha, targetAlpha, fadeSpeed * Time.deltaTime);
    }

    // --- 外部隨時開關與動態指定接口 ---

    public void SetGuideEnabled(bool enabled)
    {
        isGuideMasterEnabled = enabled;
    }

    public void ToggleGuide()
    {
        isGuideMasterEnabled = !isGuideMasterEnabled;
        Debug.Log($"[TaskWaypointGuide] 隔牆空間導引已{(isGuideMasterEnabled ? "開啟" : "關閉")}");
    }

    public void SetManualTarget(Transform newTarget)
    {
        manualOverrideTarget = newTarget;
    }

    public void ClearManualTarget()
    {
        manualOverrideTarget = null;
    }
}