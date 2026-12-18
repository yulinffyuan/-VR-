using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>暖白對話卡的外觀與排版。對話順序、語音及輸入仍由 DialogueManager 控制。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class DialogueCardView : MonoBehaviour
{
    [Header("姓名牌與內文")]
    [SerializeField] private Image speakerIcon;
    [SerializeField] private Sprite speech;
    [SerializeField] private Sprite thought;
    [SerializeField] private TextMeshProUGUI body;
    [SerializeField] private float minHeight = 272f;
    [SerializeField] private float maxHeight = 438f;

    [Header("頁碼與操作提示")]
    [SerializeField] private TMP_Text currentPage;
    [SerializeField] private TMP_Text totalPages;
    [SerializeField] private RectTransform keyCap;
    [SerializeField] private TMP_Text keyText;
    [SerializeField] private GameObject mouseHint;
    [SerializeField] private Image actionIcon;
    [SerializeField] private Sprite skip;
    [SerializeField] private Sprite next;
    [SerializeField] private Sprite finish;

    // 讓任務的對話延伸介面沿用同一套圖示。
    internal Sprite ThoughtIcon => thought;
    internal Sprite SpeechIcon => speech;
    internal Sprite NextIcon => next;
    internal Sprite CheckIcon => finish;

    private bool layoutDirty;

    public void ShowLine(TMP_Text speaker, int index, int count)
    {
        currentPage.text = index.ToString("D2");
        totalPages.text = count.ToString("D2");

        if (speaker != null && speaker.gameObject.activeInHierarchy)
        {
            speakerIcon.sprite = speaker.text.Trim() == "內心獨白" ? thought : speech;
            var badge = (RectTransform)speakerIcon.transform.parent;
            float width = speaker.GetPreferredValues(speaker.text).x + 115f;
            badge.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Clamp(width, 182f, 860f));
        }

        FitHeight();
    }

    // 在整句文字送入 TMP 後一次量測，避免打字過程中卡片上下移動。
    private void FitHeight()
    {
        var rect = (RectTransform)transform;
        float width = body.rectTransform.rect.width;
        if (width <= 0f) return;

        float textHeight = body.GetPreferredValues(body.text, width, Mathf.Infinity).y;
        float padding = -body.rectTransform.sizeDelta.y;
        float height = Mathf.Clamp(Mathf.Ceil(textHeight + padding + 4f), minHeight, maxHeight);
        if (!Mathf.Approximately(rect.rect.height, height))
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        layoutDirty = false;
    }

    // 切換雙眼畫布時 GameModeManager 會重新套用寬高。
    private void OnRectTransformDimensionsChange() => layoutDirty = true;

    private void LateUpdate()
    {
        if (layoutDirty && DialogueManager.IsDialogueOpen) FitHeight();
    }

    public void SetHint(TMP_Text action, bool typing, bool last, bool touch, bool gamepad)
    {
        string key = touch ? "點擊" : gamepad ? "A" : "E";
        if (keyText.text != key)
        {
            keyText.text = key;
            mouseHint.SetActive(key == "E");
            keyCap.anchoredPosition = new Vector2(key == "E" ? -254f : touch ? -177f : -158f, 0f);
            keyCap.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, touch ? 86f : 52f);
        }

        action.text = typing ? "略過" : last ? "結束" : "繼續";
        actionIcon.sprite = typing ? skip : last ? finish : next;
    }

    // 僅調整原稿中的亮色標記。紅、綠兩種任務線索保留各自的色相。
    public string ForLightBackground(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("<color=")) return text;
        return text.Replace("<color=#FFD659>", "<color=#106D60>")
                   .Replace("<color=#5CE67A>", "<color=#12754F>")
                   .Replace("<color=green>", "<color=#12754F>")
                   .Replace("<color=#FF5C5C>", "<color=#B53232>")
                   .Replace("<color=red>", "<color=#B53232>");
    }
}
