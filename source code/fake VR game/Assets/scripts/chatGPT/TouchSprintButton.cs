using UnityEngine;
using UnityEngine.UI;

/// <summary>跟隨左搖桿的衝刺鍵。位移使用手指起點，避讓只影響顯示。</summary>
[RequireComponent(typeof(DynamicVirtualJoystick))]
[DisallowMultipleComponent]
public sealed class TouchSprintButton : MonoBehaviour
{
    [Header("觸屏介面")]
    [SerializeField] private CanvasGroup taskPanel;
    [SerializeField] private RectTransform pauseButton;
    [SerializeField] private Sprite idleSprite;
    [SerializeField] private Sprite readySprite;
    [SerializeField] private Sprite sprintSprite;
    [SerializeField] private Sprite sprintArc;
    [SerializeField, Min(0f)] private float padding = 16f;

    [Header("上推與回拉（相對於底盤半徑）")]
    [SerializeField, Range(1.05f, 1.8f)] private float engageRadius = 1.25f;
    [SerializeField, Range(0.45f, 1f)] private float releaseRadius = 0.8f;

    public bool SprintRequested { get; private set; }
    private bool available = true, armed;
    private DynamicVirtualJoystick joystick;
    private RectTransform zone, baseRect;
    private Image badge, arc;
    private readonly Vector3[] corners = new Vector3[4];

    private void Awake()
    {
        joystick = GetComponent<DynamicVirtualJoystick>();
        zone = (RectTransform)transform;
        baseRect = joystick.joystickBG;

        // 底盤 CanvasGroup 不接收射線，按鍵與底盤平行，拖過按鍵不會中斷原來的手指。
        badge = CreateImage("SprintButton", zone, idleSprite);
        badge.rectTransform.pivot = new Vector2(0.5f, 0f);
        badge.rectTransform.sizeDelta = new Vector2(156f, 194f);
        var button = badge.gameObject.AddComponent<Button>();
        button.targetGraphic = badge;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(Toggle);
        badge.gameObject.SetActive(available);

        arc = CreateImage("SprintArc", baseRect, sprintArc);
        arc.raycastTarget = false;
        arc.rectTransform.sizeDelta = baseRect.rect.size;
        arc.transform.SetAsFirstSibling();
        arc.enabled = false;
    }

    private static Image CreateImage(string label, Transform parent, Sprite sprite)
    {
        var obj = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        obj.layer = parent.gameObject.layer;
        obj.transform.SetParent(parent, false);
        var image = obj.GetComponent<Image>();
        image.sprite = sprite;
        return image;
    }

    private void OnEnable()
    {
        // ContentSizeFitter 算完任務卡換行與高度後才排版。
        Canvas.willRenderCanvases += Layout;
        badge.gameObject.SetActive(available);
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= Layout;
        ResetState();
        if (badge != null) badge.gameObject.SetActive(false);
        if (baseRect != null) baseRect.localScale = Vector3.one;
    }

    public void SetAvailable(bool value)
    {
        available = value;
        ResetState();
        if (badge != null) badge.gameObject.SetActive(available && isActiveAndEnabled);
    }

    private void Toggle()
    {
        if (!available || Time.timeScale == 0f || DialogueManager.IsDialogueOpen || PauseMenuManager.IsMenuOpen) return;
        if (armed || SprintRequested) ResetState();
        else
        {
            armed = true;
            badge.sprite = readySprite;
        }
    }

    public void ResetState()
    {
        armed = SprintRequested = false;
        if (badge != null) badge.sprite = idleSprite;
        if (arc != null) arc.enabled = false;
    }

    internal void UpdateGesture(Vector2 delta)
    {
        if (!available || !isActiveAndEnabled) return;
        float radius = baseRect.rect.height * 0.5f;
        bool forward = delta.y > Mathf.Abs(delta.x) * 0.8f;
        // 分開啟動和解除門檻，避免手指在外圈附近抖動時反覆變速。
        bool pushedUp = delta.y >= radius * engageRadius && Mathf.Abs(delta.x) <= delta.y * 0.65f;
        if (pushedUp) armed = false;
        bool run = pushedUp || (SprintRequested && forward && delta.y >= radius * releaseRadius);
        if (armed) run = forward && delta.y > joystick.movementRange * 0.25f;
        if (run == SprintRequested) return;
        if (run)
        {
            SprintRequested = true;
            badge.sprite = sprintSprite;
            arc.enabled = true;
        }
        else ResetState();
    }

    // 任務面板與搖桿位在不同的 Overlay Canvas，統一換算為 LeftTouchZone 的座標。
    private Rect LocalBounds(RectTransform target)
    {
        target.GetWorldCorners(corners);
        Vector2 min = zone.InverseTransformPoint(corners[0]);
        Vector2 max = zone.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    internal void Layout()
    {
        if (!isActiveAndEnabled || badge == null || baseRect == null) return;
        Rect safe = Screen.safeArea;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, safe.min, null, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, safe.max, null, out Vector2 max);
        min = Vector2.Max(zone.rect.min, min) + Vector2.one * padding;
        max = Vector2.Min(zone.rect.max, max) - Vector2.one * padding;
        if (max.x <= min.x || max.y <= min.y) return;

        Vector2 desired = joystick.DesiredCenter;
        float radius = baseRect.rect.height * 0.5f;
        float top = radius + (available ? badge.rectTransform.rect.height : 0f);
        float right = min.x, bottom = max.y;
        if (pauseButton != null && pauseButton.gameObject.activeInHierarchy)
        {
            Rect pause = LocalBounds(pauseButton);
            right = Mathf.Max(right, pause.xMax + padding);
            bottom = Mathf.Min(bottom, pause.yMin - padding);
        }
        if (taskPanel != null && taskPanel.isActiveAndEnabled && taskPanel.alpha > 0f)
        {
            Rect task = LocalBounds((RectTransform)taskPanel.transform);
            right = Mathf.Max(right, task.xMax + padding);
            bottom = Mathf.Min(bottom, task.yMin - padding);
        }

        // 優先保留左下方。任務卡過長或手指已在右側時，整組移至卡片右邊。
        float below = (bottom - min.y) / (radius + top);
        float beside = (max.x - right) / (2f * radius);
        bool useRight = beside > 0f && (desired.x >= right + radius ||
            (beside > below && (below < 0.72f || desired.y > bottom)));
        if (useRight) min.x = right;
        else max.y = bottom;
        float scale = Mathf.Min(1f, Mathf.Min((max.x - min.x) / (2f * radius), (max.y - min.y) / (radius + top)));
        scale = Mathf.Max(0f, scale);
        Vector2 center = new Vector2(
            Mathf.Clamp(desired.x, min.x + radius * scale, max.x - radius * scale),
            Mathf.Clamp(desired.y, min.y + radius * scale, max.y - top * scale));
        baseRect.localScale = badge.rectTransform.localScale = new Vector3(scale, scale, 1f);
        baseRect.anchoredPosition = center;
        badge.rectTransform.anchoredPosition = center + Vector2.up * (radius * scale);
    }
}
