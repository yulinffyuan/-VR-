using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class TaskWaypointGuide : MonoBehaviour
{
    public static TaskWaypointGuide Instance { get; private set; }

    private class MarkerSlot
    {
        public RectTransform rect;
        public CanvasGroup canvasGroup;
        public RectTransform arrow;
        public TextMeshProUGUI distText;
        public float currentAlpha;
        public bool wasVisibleLastFrame;
    }

    [Header("全域總開關（可隨時在程式或 Inspector 切換）")]
    [Tooltip("關閉後，無論當前任務步驟是否有設定導引目標，都會強制隱藏所有導引物")]
    public bool isGuideMasterEnabled = true;

    [Header("相機與 UI 模板參考")]
    [Tooltip("請拖入 Main Camera")]
    public Camera mainCamera;
    [Tooltip("請拖入 Canvas 下的 WaypointGuide_Root（當有多個目標時會自動以此為模板複製）")]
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

    private readonly List<MarkerSlot> markerPool = new List<MarkerSlot>();
    private readonly List<Transform> additionalTargets = new List<Transform>();
    private readonly List<Transform> resolvedTargetBuffer = new List<Transform>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CacheCanvasReferences();
        InitializePrimarySlot();
    }

    void Start()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;

        CacheCanvasReferences();
        InitializePrimarySlot();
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

    private void InitializePrimarySlot()
    {
        if (markerPool.Count > 0 || markerRect == null) return;

        if (markerCanvasGroup == null)
            markerCanvasGroup = markerRect.GetComponent<CanvasGroup>();

        if (markerCanvasGroup != null)
        {
            markerCanvasGroup.alpha = 0f;
            markerCanvasGroup.blocksRaycasts = false;
            markerCanvasGroup.interactable = false;
        }

        markerPool.Add(new MarkerSlot
        {
            rect = markerRect,
            canvasGroup = markerCanvasGroup,
            arrow = directionArrow,
            distText = distanceText,
            currentAlpha = 0f,
            wasVisibleLastFrame = false
        });
    }

    void Update()
    {
        if (PlayerPrefs.GetInt("DebugMode", 0) == 1 && Keyboard.current != null)
        {
            if (Keyboard.current.gKey.wasPressedThisFrame)
            {
                ToggleGuide();
            }
        }

        UpdateAllWaypointProjections();
    }

    private void UpdateAllWaypointProjections()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (parentCanvas == null || canvasRect == null) CacheCanvasReferences();
        if (markerPool.Count == 0) InitializePrimarySlot();
        if (mainCamera == null || markerRect == null || canvasRect == null) return;

        BuildActiveTargetList();

        // 確保物件池中有足夠的導引圖示可用
        while (markerPool.Count < resolvedTargetBuffer.Count)
        {
            MarkerSlot cloned = CreateClonedMarkerSlot(markerPool.Count);
            if (cloned == null) break;
            markerPool.Add(cloned);
        }

        bool canShowAny = isGuideMasterEnabled && Time.timeScale > 0f && !DialogueManager.IsDialogueOpen;

        for (int i = 0; i < markerPool.Count; i++)
        {
            MarkerSlot slot = markerPool[i];
            if (slot == null || slot.rect == null) continue;

            Transform target = (canShowAny && i < resolvedTargetBuffer.Count) ? resolvedTargetBuffer[i] : null;

            if (target == null)
            {
                slot.wasVisibleLastFrame = false;
                slot.currentAlpha = Mathf.MoveTowards(slot.currentAlpha, 0f, fadeSpeed * Time.deltaTime);
                if (slot.canvasGroup != null)
                    slot.canvasGroup.alpha = slot.currentAlpha;

                // 額外複製出來的圖示在完全淡出後自動關閉，節省效能
                if (i > 0 && slot.currentAlpha <= 0.005f && slot.rect.gameObject.activeSelf)
                {
                    slot.rect.gameObject.SetActive(false);
                }
                continue;
            }

            if (!slot.rect.gameObject.activeSelf)
                slot.rect.gameObject.SetActive(true);

            // 1. 計算玩家與該目標的實際距離
            float distance = Vector3.Distance(mainCamera.transform.position, target.position);
            if (slot.distText != null)
            {
                slot.distText.text = $"{distance:F1} m";
            }

            // 靠近該目標時自動淡出，避免擋住準心瞄準
            bool shouldShow = distance > hideNearDistance;
            float targetAlpha = shouldShow ? 1f : 0f;
            var riddoch = TaskManager.Instance ? TaskManager.Instance.RiddochTask : null;
            if (riddoch && shouldShow)
            {
                targetAlpha = riddoch.GuideAlpha(target, distance);
                shouldShow = targetAlpha > .001f;
            }
            slot.currentAlpha = Mathf.MoveTowards(slot.currentAlpha, targetAlpha, fadeSpeed * Time.deltaTime);
            if (slot.canvasGroup != null)
                slot.canvasGroup.alpha = slot.currentAlpha;

            if (shouldShow && !slot.wasVisibleLastFrame && slot.distText != null)
            {
                slot.distText.UpdateMeshPadding();
                slot.distText.ForceMeshUpdate(true, true);
            }
            slot.wasVisibleLastFrame = shouldShow;

            // 2. 依據 Canvas 渲染模式投影該目標位置
            if (parentCanvas.renderMode == RenderMode.WorldSpace)
            {
                ProjectOntoWorldSpaceVRCanvas(slot, target.position);
            }
            else
            {
                ProjectOntoOverlayCanvas(slot, target.position);
            }
        }
    }

    private MarkerSlot CreateClonedMarkerSlot(int index)
    {
        if (markerRect == null) return null;

        GameObject cloneObj = Instantiate(markerRect.gameObject, markerRect.parent);
        cloneObj.name = $"{markerRect.gameObject.name}_Clone_{index}";
        cloneObj.transform.SetSiblingIndex(markerRect.GetSiblingIndex() + index);

        RectTransform cloneRect = cloneObj.GetComponent<RectTransform>();
        CanvasGroup cloneGroup = cloneObj.GetComponent<CanvasGroup>();
        if (cloneGroup == null)
            cloneGroup = cloneObj.AddComponent<CanvasGroup>();

        cloneGroup.alpha = 0f;
        cloneGroup.blocksRaycasts = false;
        cloneGroup.interactable = false;

        RectTransform cloneArrow = null;
        if (directionArrow != null)
        {
            Transform foundArrow = FindDeepChildByName(cloneObj.transform, directionArrow.name);
            if (foundArrow != null) cloneArrow = foundArrow.GetComponent<RectTransform>();
        }

        TextMeshProUGUI cloneDistText = null;
        if (distanceText != null)
        {
            Transform foundText = FindDeepChildByName(cloneObj.transform, distanceText.name);
            if (foundText != null) cloneDistText = foundText.GetComponent<TextMeshProUGUI>();
        }
        if (cloneDistText == null)
        {
            cloneDistText = cloneObj.GetComponentInChildren<TextMeshProUGUI>(true);
        }

        return new MarkerSlot
        {
            rect = cloneRect,
            canvasGroup = cloneGroup,
            arrow = cloneArrow,
            distText = cloneDistText,
            currentAlpha = 0f,
            wasVisibleLastFrame = false
        };
    }

    private Transform FindDeepChildByName(Transform parent, string targetName)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == targetName) return child;
            Transform nested = FindDeepChildByName(child, targetName);
            if (nested != null) return nested;
        }
        return null;
    }

    private void BuildActiveTargetList()
    {
        resolvedTargetBuffer.Clear();

        if (manualOverrideTarget != null)
        {
            resolvedTargetBuffer.Add(manualOverrideTarget);
        }
        else if (TaskManager.Instance != null)
        {
            TaskStepData step = TaskManager.Instance.GetCurrentStepData();
            if (step != null && step.showThroughWallGuide && step.waypointTarget != null)
            {
                resolvedTargetBuffer.Add(step.waypointTarget);
            }
        }

        for (int i = 0; i < additionalTargets.Count; i++)
        {
            Transform extra = additionalTargets[i];
            if (extra != null && extra.gameObject.activeInHierarchy && !resolvedTargetBuffer.Contains(extra))
            {
                resolvedTargetBuffer.Add(extra);
            }
        }
    }

    private void ProjectOntoWorldSpaceVRCanvas(MarkerSlot slot, Vector3 targetWorldPos)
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
            float t = planeZ / dirInEyeSpace.z;
            projectedCanvasPos = new Vector2(
                (dirInEyeSpace.x * t) / scaleX,
                (dirInEyeSpace.y * t) / scaleY
            );
        }
        else
        {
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

            if (slot.arrow != null)
            {
                float angle = Mathf.Atan2(dirFromCenter.y, dirFromCenter.x) * Mathf.Rad2Deg;
                slot.arrow.localRotation = Quaternion.Euler(0f, 0f, angle + 90f);
            }
        }
        else
        {
            if (slot.arrow != null)
            {
                slot.arrow.localRotation = Quaternion.identity;
            }
        }

        PlaceMarker(slot, projectedCanvasPos, isOffScreen);

        Vector3 lp = slot.rect.localPosition;
        slot.rect.localPosition = new Vector3(lp.x, lp.y, -2f);
    }

    private void ProjectOntoOverlayCanvas(MarkerSlot slot, Vector3 targetWorldPos)
    {
        Vector3 screenPos = mainCamera.WorldToScreenPoint(targetWorldPos);
        bool isBehindCamera = screenPos.z < 0f;

        if (isBehindCamera)
        {
            screenPos.x = Screen.width - screenPos.x;
            screenPos.y = Screen.height - screenPos.y;
        }

        // 平面模式先把 Canvas 留白換成螢幕像素，讓距離標籤在高解析度也能完整顯示。
        float margin = screenEdgeMargin * parentCanvas.scaleFactor;
        float minX = margin;
        float maxX = Screen.width - margin;
        float minY = margin;
        float maxY = Screen.height - margin;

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

            if (slot.arrow != null)
            {
                float angle = Mathf.Atan2(dirFromCenter.y, dirFromCenter.x) * Mathf.Rad2Deg;
                slot.arrow.localRotation = Quaternion.Euler(0f, 0f, angle + 90f);
            }
        }
        else
        {
            if (slot.arrow != null)
            {
                slot.arrow.localRotation = Quaternion.identity;
            }
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, clampedScreenPos, null, out Vector2 localPoint))
        {
            PlaceMarker(slot, localPoint, isOffScreen);
        }
    }

    private void PlaceMarker(MarkerSlot slot, Vector2 point, bool isOffScreen)
    {
        // 任務卡與標記共用 Canvas。依卡片換行後的實際大小與 VR 縮放避開文字。
        var tasks = TaskManager.Instance;
        var panel = tasks != null ? tasks.panelCanvasGroup : null;
        if (panel != null && panel.isActiveAndEnabled && panel.alpha > 0f &&
            panel.transform is RectTransform card && card.parent == canvasRect)
        {
            Vector2 origin = card.localPosition;
            Vector2 min = origin + Vector2.Scale(card.rect.min, card.localScale);
            Vector2 max = origin + Vector2.Scale(card.rect.max, card.localScale);
            float gap = screenEdgeMargin;
            if (point.x > min.x - gap && point.x < max.x + gap &&
                point.y > min.y - gap && point.y < max.y + gap)
            {
                point.x = max.x + gap;
                if (!isOffScreen && slot.arrow != null)
                    slot.arrow.localRotation = Quaternion.Euler(0f, 0f, -90f);
            }
        }
        slot.rect.anchoredPosition = point;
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

    /// <summary>
    /// 同時註冊多個額外導引目標（例如 4 朵致幻蘑菇同時顯示導引圖示）
    /// </summary>
    public void SetAdditionalTargets(IEnumerable<Transform> targets)
    {
        additionalTargets.Clear();
        if (targets == null) return;

        foreach (Transform t in targets)
        {
            if (t != null && !additionalTargets.Contains(t))
            {
                additionalTargets.Add(t);
            }
        }
    }

    public void ClearAdditionalTargets()
    {
        additionalTargets.Clear();
    }
}
