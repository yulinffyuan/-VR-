using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 紙條與對話共用主畫布，沿用平面和雙眼模式的畫布定位。
public sealed class WrittenNotePanel : MonoBehaviour
{
    private static readonly Color Ink = new Color32(30, 55, 78, 255);
    private static readonly Color Teal = new Color32(12, 106, 98, 255);
    private static readonly Color Paper = new Color32(255, 248, 229, 255);
    private DialogueManager dialogue;
    private RectTransform sheet, card, reviewRow, touchTarget;
    private TMP_Text reviewLabel, closeLabel;
    private InputAction reviewAction;
    private bool available;
    private float openedAt;
    private readonly Vector3[] corners = new Vector3[4];
    public bool IsOpen => sheet && sheet.gameObject.activeSelf;

    internal void Initialize(PlayerMovement player, string student)
    {
        dialogue = DialogueManager.Instance;
        var tasks = TaskManager.Instance;
        reviewAction = player.moveAction?.action?.actionMap?.FindAction("ReviewNote");
        reviewAction?.Enable();

        var panel = dialogue.dialogueCanvasGroup.transform;
        var shade = Block("WrittenNote", panel.parent, new Color32(11, 30, 50, 156), 0, 0, 1, 1);
        shade.raycastTarget = true;
        sheet = shade.rectTransform;
        sheet.SetSiblingIndex(panel.GetSiblingIndex() + 1);
        sheet.gameObject.SetActive(false);

        card = Block("Paper", sheet, Paper, .5f, .5f, .5f, .5f).rectTransform;
        card.sizeDelta = new Vector2(736, 480);
        Block("Binding", card, Teal, 0, .975f, 1, 1);
        Block("Margin", card, new Color32(231, 167, 119, 180), .07f, 0, .073f, .975f);
        Label(card, "櫃檯女孩的紙條", 32, Teal, .77f, .93f);
        Block("Line", card, new Color32(161, 191, 181, 255), .11f, .75f, .91f, .754f);
        Label(card, "展覽用隨身碟", 36, Ink, .59f, .74f);
        Label(card, student, 66, Teal, .39f, .6f);
        Label(card, "座位的抽屜裡", 36, Ink, .26f, .4f);
        var close = Block("Close", card, Teal, .27f, .06f, .73f, .22f);
        closeLabel = Label(close.transform, "收起紙條", 30, Color.white, 0, 1);
        MakeButton(close, Close);

        var row = Block("ReviewNote", tasks.panelCanvasGroup.transform,
            new Color32(255, 231, 190, 255), 0, 0, 1, 0);
        reviewRow = row.rectTransform;
        var layout = row.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = layout.minHeight = 64;
        reviewLabel = Label(row.transform, "查看紙條", 28, Ink, 0, 1);
        row.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
        MakeButton(row, Review);
        reviewRow.gameObject.SetActive(false);

        // 觸控搖桿覆蓋左側畫面，因此按鈕的點擊區放在同一個觸控畫布的最上層。
        if (dialogue.touchUICanvas)
        {
            var hit = Block("ReviewNoteTouch", dialogue.touchUICanvas.transform, Color.clear, .5f, .5f, .5f, .5f);
            touchTarget = hit.rectTransform;
            MakeButton(hit, Review);
            hit.gameObject.SetActive(false);
        }
    }

    private static Image Block(string title, Transform parent, Color color, float x1, float y1, float x2, float y2)
    {
        var go = new GameObject(title, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(x1, y1);
        rect.anchorMax = new Vector2(x2, y2);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return image;
    }

    private TMP_Text Label(Transform parent, string value, int size, Color color, float bottom, float top)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        var label = go.GetComponent<TextMeshProUGUI>();
        label.font = dialogue.dialogueBodyText.font;
        label.text = value;
        label.color = color;
        label.raycastTarget = false;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        var rect = label.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0, bottom);
        rect.anchorMax = new Vector2(1, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return label;
    }

    private static void MakeButton(Image image, UnityEngine.Events.UnityAction callback)
    {
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(callback);
    }

    internal void SetAvailable(bool value)
    {
        available = value;
        if (!available)
        {
            Hide();
            SetButtonVisible(false);
        }
    }

    private void Review()
    {
        if (available && DialogueManager.CanStartNewDialogue && !PauseMenuManager.IsMenuOpen) Show();
    }

    internal void Show()
    {
        if (!available || DialogueManager.IsDialogueOpen || !isActiveAndEnabled) return;
        openedAt = Time.unscaledTime;
        sheet.gameObject.SetActive(true);
        dialogue.SetNoteOpen(true);
        SetButtonVisible(false);
    }

    private void Close()
    {
        if (!PauseMenuManager.IsMenuOpen && Time.unscaledTime - openedAt >= .22f) Hide();
    }

    private void Hide()
    {
        if (!IsOpen) return;
        sheet.gameObject.SetActive(false);
        if (dialogue) dialogue.SetNoteOpen(false);
    }

    private void Update()
    {
        if (!available || Time.timeScale <= 0f || PauseMenuManager.IsMenuOpen) return;
        bool toggle = reviewAction != null && reviewAction.WasPressedThisFrame();
        if (IsOpen)
        {
            if (toggle || Keyboard.current?.eKey.wasPressedThisFrame == true ||
                Gamepad.current?.buttonSouth.wasPressedThisFrame == true) Close();
        }
        else if (toggle) Review();
    }

    private void LateUpdate()
    {
        if (!available) return;
        bool touch = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;
        bool vr = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool visible = !DialogueManager.IsDialogueOpen && !PauseMenuManager.IsMenuOpen;
        SetButtonVisible(visible);
        if (IsOpen)
        {
            closeLabel.text = vr ? "A   收起紙條" : touch ? "收起紙條" : "E   收起紙條";
            // 雙眼畫布只覆蓋視野中央。放大紙條，並讓襯底延伸到單眼邊緣。
            var screen = (RectTransform)sheet.parent;
            Vector2 padding = vr ? screen.rect.size * 2f : Vector2.zero;
            if (sheet.sizeDelta != padding) sheet.sizeDelta = padding;
            float fit = Mathf.Min(screen.rect.width / 796f, screen.rect.height / 540f);
            card.localScale = Vector3.one * Mathf.Min(vr ? 1.4f : 1f, fit);
        }
        if (!visible) return;
        reviewLabel.text = vr ? "Y   查看紙條" : touch ? "查看紙條" : "Tab   查看紙條";
        if (!touchTarget || !touchTarget.gameObject.activeInHierarchy) return;
        reviewRow.GetWorldCorners(corners);
        var parent = touchTarget.parent;
        Vector3 lo = parent.InverseTransformPoint(corners[0]);
        Vector3 hi = parent.InverseTransformPoint(corners[2]);
        touchTarget.localPosition = (lo + hi) * .5f;
        touchTarget.sizeDelta = hi - lo;
    }

    private void SetButtonVisible(bool visible)
    {
        if (reviewRow) reviewRow.gameObject.SetActive(visible);
        if (touchTarget) touchTarget.gameObject.SetActive(visible);
    }

    private void OnEnable() => reviewAction?.Enable();

    private void OnDisable()
    {
        Hide();
        SetButtonVisible(false);
        reviewAction?.Disable();
    }

    private void OnDestroy()
    {
        if (sheet) Destroy(sheet.gameObject);
        if (reviewRow) Destroy(reviewRow.gameObject);
        if (touchTarget) Destroy(touchTarget.gameObject);
    }
}
