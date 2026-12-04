using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.OnScreen;

public class DynamicVirtualJoystick : OnScreenControl, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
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
    private CanvasGroup bgCanvasGroup;
    private Vector2 defaultRestingPos;
    private Vector2 pointerDownLocalPos;
    private bool isDragging = false;

    void Awake()
    {
        touchZoneRect = GetComponent<RectTransform>();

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

    public void OnPointerDown(PointerEventData eventData)
    {
        if (touchZoneRect == null || joystickBG == null) return;

        isDragging = true;

        // 將手指按下的螢幕座標換算為感應區內的局部座標，讓搖桿底盤瞬間吸附到手指位置
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            touchZoneRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            pointerDownLocalPos = localPoint;
            joystickBG.anchoredPosition = localPoint;
        }

        if (knob != null)
            knob.anchoredPosition = Vector2.zero;

        if (bgCanvasGroup != null)
            bgCanvasGroup.alpha = activeAlpha;

        SendValueToControl(Vector2.zero);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || touchZoneRect == null) return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            touchZoneRect, eventData.position, eventData.pressEventCamera, out Vector2 currentLocalPos))
        {
            Vector2 delta = currentLocalPos - pointerDownLocalPos;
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

    public void OnPointerUp(PointerEventData eventData)
    {
        ResetJoystick();
    }

    private void ResetJoystick()
    {
        isDragging = false;
        SendValueToControl(Vector2.zero);

        if (knob != null)
            knob.anchoredPosition = Vector2.zero;

        if (joystickBG != null)
            joystickBG.anchoredPosition = defaultRestingPos;

        if (bgCanvasGroup != null)
            bgCanvasGroup.alpha = idleAlpha;
    }
}