using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.OnScreen;

public class DynamicVirtualJoystick : OnScreenControl, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    /// <summary>
    /// 供 MagicWindowCamera 查詢目前正被左側搖桿鎖定的手指 ID，避免轉視角搶奪同一根手指
    /// </summary>
    public static int ActiveJoystickTouchId { get; private set; } = -1;

    [Header("搖桿視覺元件參考")]
    [Tooltip("搖桿外圈底盤 (LeftJoystick_BG)")]
    public RectTransform joystickBG;
    [Tooltip("搖桿中心圓頭 (Knob)")]
    public RectTransform knob;

    [Header("手感與範圍設定")]
    [Tooltip("搖桿頭可拖曳的最大半徑（像素）")]
    public float movementRange = 75f;
    [Tooltip("中心死區比例（0 ~ 1），避免手指輕微抖動造成誤觸移動")]
    [Range(0f, 0.4f)]
    public float deadZone = 0.1f;

    [Header("視覺透明度回饋")]
    [Tooltip("未觸碰時的待機透明度（設為 0 則完全隱藏，按下才浮現）")]
    [Range(0f, 1f)]
    public float idleAlpha = 0.35f;
    [Tooltip("手指按住拖曳時的透明度")]
    [Range(0f, 1f)]
    public float activeAlpha = 0.85f;

    [InputControl(layout = "Vector2")]
    [SerializeField]
    private string m_ControlPath = "<Gamepad>/leftStick";

    protected override string controlPathInternal
    {
        get => m_ControlPath;
        set => m_ControlPath = value;
    }

    private RectTransform touchZoneRect;
    private Canvas parentCanvas;
    private CanvasGroup bgCanvasGroup;
    private Vector2 defaultRestingPos;
    private Vector2 pointerDownLocalPos;
    private TouchSprintButton sprintButton;
    internal Vector2 DesiredCenter => isDragging ? pointerDownLocalPos : defaultRestingPos;
    private static bool InputBlocked => Time.timeScale == 0f || DialogueManager.IsDialogueOpen || PauseMenuManager.IsMenuOpen;

    private bool isDragging = false;
    private int activeTouchId = -1;
    private int activePointerId = int.MinValue;

    void Awake()
    {
        touchZoneRect = GetComponent<RectTransform>();
        parentCanvas = GetComponentInParent<Canvas>();
        sprintButton = GetComponent<TouchSprintButton>();

        if (joystickBG != null)
        {
            defaultRestingPos = joystickBG.anchoredPosition;
            bgCanvasGroup = joystickBG.GetComponent<CanvasGroup>();
            if (bgCanvasGroup == null)
            {
                bgCanvasGroup = joystickBG.gameObject.AddComponent<CanvasGroup>();
            }
            // 關閉搖桿圖示自身的射線偵測，統一由外層大範圍感應區接收觸控
            bgCanvasGroup.blocksRaycasts = false;
            bgCanvasGroup.alpha = idleAlpha;
        }

        if (knob != null)
        {
            knob.anchoredPosition = Vector2.zero;
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        // 防呆：當對話開啟或暫停隱藏 TouchUICanvas 時，強制歸零移動訊號避免角色卡死暴走
        ResetJoystick();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused && isDragging) ResetJoystick();
    }

    void Update()
    {
        if (touchZoneRect == null || joystickBG == null) return;

        // 暫停或對話期間強制歸零搖桿狀態
        if (InputBlocked)
        {
            if (isDragging) ResetJoystick();
            return;
        }

        // 手機／平板多點觸控直讀：即使右手已先按住螢幕轉動視角，左手按下左側感應區也能零延遲獨立啟動
        if (Touchscreen.current != null && Touchscreen.current.touches.Count > 0)
        {
            UpdateTouchscreenMultiTouch();
        }
    }

    private void UpdateTouchscreenMultiTouch()
    {
        var touches = Touchscreen.current.touches;
        Camera eventCam = GetCanvasEventCamera();

        // 1. 若搖桿已鎖定某根手指，持續追蹤該手指直到它真正離開螢幕
        if (activeTouchId != -1)
        {
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.touchId.ReadValue() != activeTouchId) continue;

                if (t.press.isPressed)
                {
                    UpdateDragFromScreenPos(t.position.ReadValue(), eventCam);
                    return;
                }
                break;
            }

            // 該手指已放開，重置搖桿
            ResetJoystick();
            return;
        }

        // 2. 搖桿目前閒置：從所有按下的手指中尋找起始點落在左側感應區且未被視角佔用的新手指
        for (int i = 0; i < touches.Count; i++)
        {
            var t = touches[i];
            // 只接手新按下的手指，恢復遊戲時不可把仍按著的暫停鍵或衝刺鍵當成搖桿。
            if (!t.press.isPressed || !t.press.wasPressedThisFrame) continue;

            int tid = t.touchId.ReadValue();
            if (tid == MagicWindowCamera.ActiveLookTouchId) continue;

            Vector2 startPos = t.startPosition.ReadValue();
            if (!RectTransformUtility.RectangleContainsScreenPoint(touchZoneRect, startPos, eventCam))
                continue;

            // 若該位置有其他可點擊按鈕（如暫停鈕或滑桿），禮讓給按鈕優先處理
            if (IsScreenPointOverInteractiveControl(startPos))
                continue;

            BeginJoystickDrag(tid, int.MinValue, startPos, t.position.ReadValue(), eventCam);
            break;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (InputBlocked || touchZoneRect == null || joystickBG == null) return;

        // 已有手指正在操控搖桿時，忽略第二根手指的誤觸，防止中心點跳動
        if (isDragging) return;

        Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : GetCanvasEventCamera();

        // 若目前為觸控螢幕輸入，同步綁定對應的硬體 touchId
        if (Touchscreen.current != null && Touchscreen.current.touches.Count > 0)
        {
            var touches = Touchscreen.current.touches;
            int matchedTouchId = -1;
            float bestDistSq = float.MaxValue;
            Vector2 matchedStartPos = eventData.position;

            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (!t.press.isPressed) continue;

                int tid = t.touchId.ReadValue();
                if (tid == MagicWindowCamera.ActiveLookTouchId) continue;

                float distSq = (t.position.ReadValue() - eventData.position).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    matchedTouchId = tid;
                    matchedStartPos = t.startPosition.ReadValue();
                }
            }

            if (matchedTouchId != -1)
            {
                BeginJoystickDrag(matchedTouchId, eventData.pointerId, matchedStartPos, eventData.position, cam);
            }
            return;
        }

        // 電腦滑鼠左鍵測試模式
        BeginJoystickDrag(-1, eventData.pointerId, eventData.position, eventData.position, cam);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || touchZoneRect == null) return;

        // 觸控螢幕模式由 UpdateTouchscreenMultiTouch 依 touchId 逐幀更新，避免多指事件錯亂
        if (activeTouchId != -1) return;

        if (eventData.pointerId != activePointerId) return;

        Camera cam = eventData.pressEventCamera != null ? eventData.pressEventCamera : GetCanvasEventCamera();
        UpdateDragFromScreenPos(eventData.position, cam);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!isDragging) return;

        if (activeTouchId != -1)
        {
            // 確認鎖定的那根手指確實已經放開，避免其他手指離開螢幕時誤關搖桿
            if (Touchscreen.current != null)
            {
                var touches = Touchscreen.current.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    if (touches[i].touchId.ReadValue() == activeTouchId && touches[i].press.isPressed)
                        return;
                }
            }
        }
        else if (eventData.pointerId != activePointerId)
        {
            return;
        }

        ResetJoystick();
    }

    private void BeginJoystickDrag(int touchId, int pointerId, Vector2 anchorScreenPos, Vector2 currentScreenPos, Camera cam)
    {
        isDragging = true;
        activeTouchId = touchId;
        activePointerId = pointerId;
        ActiveJoystickTouchId = touchId;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            touchZoneRect, anchorScreenPos, cam, out Vector2 localAnchor))
        {
            pointerDownLocalPos = localAnchor;
            if (sprintButton == null) joystickBG.anchoredPosition = localAnchor;
            else sprintButton.Layout();
        }

        if (bgCanvasGroup != null)
            bgCanvasGroup.alpha = activeAlpha;

        UpdateDragFromScreenPos(currentScreenPos, cam);
    }

    private void UpdateDragFromScreenPos(Vector2 screenPos, Camera cam)
    {
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            touchZoneRect, screenPos, cam, out Vector2 currentLocalPos))
        {
            // 用原始觸點判斷上推，底盤避讓任務卡時不可改變移動向量。
            Vector2 delta = (currentLocalPos - pointerDownLocalPos) / Mathf.Max(0.01f, joystickBG.localScale.x);
            if (sprintButton != null) sprintButton.UpdateGesture(delta);
            Vector2 clampedDelta = Vector2.ClampMagnitude(delta, movementRange);

            if (knob != null)
                knob.anchoredPosition = clampedDelta;

            Vector2 normalizedInput = clampedDelta / movementRange;
            if (normalizedInput.magnitude < deadZone)
            {
                normalizedInput = Vector2.zero;
            }

            SendValueToControl(normalizedInput);
        }
    }

    private Camera GetCanvasEventCamera()
    {
        if (parentCanvas == null)
            parentCanvas = GetComponentInParent<Canvas>();

        if (parentCanvas == null || parentCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            return null;

        return parentCanvas.worldCamera;
    }

    private bool IsScreenPointOverInteractiveControl(Vector2 screenPos)
    {
        if (EventSystem.current == null) return false;

        PointerEventData ped = new PointerEventData(EventSystem.current) { position = screenPos };
        var results = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(ped, results);

        for (int i = 0; i < results.Count; i++)
        {
            GameObject hitObj = results[i].gameObject;
            if (hitObj == null || hitObj == gameObject)
                continue;

            if (hitObj.GetComponentInParent<Selectable>() != null)
                return true;
        }
        return false;
    }

    private void ResetJoystick()
    {
        isDragging = false;
        activeTouchId = -1;
        activePointerId = int.MinValue;
        ActiveJoystickTouchId = -1;
        if (sprintButton != null) sprintButton.ResetState();

        SendValueToControl(Vector2.zero);

        if (knob != null)
            knob.anchoredPosition = Vector2.zero;

        if (joystickBG != null)
            joystickBG.anchoredPosition = defaultRestingPos;

        if (bgCanvasGroup != null)
            bgCanvasGroup.alpha = idleAlpha;
    }
}
