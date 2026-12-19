using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// 共用對話卡的 Canvas、字型與圓角。環境字幕不攔截輸入；選項使用既有對話鎖。
public sealed class DialogueChoicePanel : MonoBehaviour
{
    private DialogueManager dialogue;
    private RectTransform root, overlay, card, caption;
    private Sprite rounded;
    private TMP_Text subtitle, heading;
    private Button agree, rest;
    private Action<bool> selected;
    private float unlockAt;
    private CursorLockMode oldLock;
    private bool oldVisible;
    private static readonly Color Navy = new Color32(32, 57, 82, 255);
    private static readonly Color Cream = new Color32(255, 250, 242, 255);

    internal void Initialize(DialogueManager manager)
    {
        dialogue = manager;
        var panel = dialogue.dialogueCanvasGroup;
        root = (RectTransform)panel.transform.parent;
        rounded = panel.GetComponent<Image>().sprite;
        var font = Resources.Load<TMP_FontAsset>("GroupTC");
        if (font)
        {
            dialogue.dialogueBodyText.font = font;
            if (dialogue.speakerNameText) dialogue.speakerNameText.font = font;
            var tasks = TaskManager.Instance;
            if (tasks && tasks.taskStepsText) tasks.taskStepsText.font = font;
            if (tasks && tasks.taskTitleText) tasks.taskTitleText.font = font;
        }
        caption = Box(root, "GroupSubtitle", new Color32(25, 48, 68, 230), 1060, 110, 0, 0);
        caption.SetSiblingIndex(panel.transform.GetSiblingIndex());
        caption.anchorMin = caption.anchorMax = new Vector2(.5f, .20f);
        subtitle = Label(caption, 34, Cream);
        caption.gameObject.SetActive(false);

        overlay = Box(root, "GroupChoice", new Color32(11, 29, 46, 72), 0, 0, 0, 0);
        overlay.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
        overlay.anchorMin = Vector2.zero;
        overlay.anchorMax = Vector2.one;
        overlay.GetComponent<Image>().raycastTarget = true;
        overlay.GetComponent<Image>().sprite = null;
        card = Box(overlay, "WarmCard", Cream, 1080, 390, 0, 0);
        var badge = Box(card, "Question", Navy, 424, 82, -266, 186);
        heading = Label(badge, 35, Cream);
        var skin = panel.GetComponent<DialogueCardView>();
        if (skin && skin.ThoughtIcon)
        {
            var glyph = Box(badge, "Thought", new Color32(153,231,216,255), 48, 48, -158, 0).GetComponent<Image>();
            glyph.type = Image.Type.Simple;
            glyph.sprite = skin.ThoughtIcon;
            glyph.preserveAspect = true;
            heading.rectTransform.offsetMin = new Vector2(72,6);
        }
        var stripes = panel.transform.Find("GalleryStripes");
        if (stripes && stripes.TryGetComponent(out Image design))
        {
            var image = Box(card, "Stripes", Color.white, 172, 66, 431, 162).GetComponent<Image>();
            image.type = Image.Type.Simple;
            image.sprite = design.sprite;
            image.preserveAspect = true;
        }
        agree = Choice("Accompany", 20, true);
        rest = Choice("Rest", -99, false);
        var nav = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = rest, selectOnUp = rest };
        agree.navigation = nav;
        nav.selectOnDown = nav.selectOnUp = agree;
        rest.navigation = nav;
        overlay.gameObject.SetActive(false);
    }

    private RectTransform Box(Transform parent, string title, Color color, float w, float h, float x, float y)
    {
        var go = new GameObject(title, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.sizeDelta = new Vector2(w,h);
        r.anchoredPosition = new Vector2(x,y);
        var img = go.GetComponent<Image>();
        img.sprite = rounded;
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        return r;
    }

    private TMP_Text Label(Transform parent, float size, Color color)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<TextMeshProUGUI>();
        text.raycastTarget = false;
        text.font = dialogue.dialogueBodyText.font;
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = 20;
        text.enableAutoSizing = true;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(22,6);
        text.rectTransform.offsetMax = new Vector2(-22,-6);
        return text;
    }

    private Button Choice(string title, float y, bool answer)
    {
        var r = Box(card, title, Color.white, 956, 99, 0, y);
        var b = r.gameObject.AddComponent<Button>();
        b.targetGraphic = r.GetComponent<Image>();
        b.targetGraphic.raycastTarget = true;
        var colors = b.colors;
        colors.normalColor = new Color32(229,239,237,255);
        colors.highlightedColor = colors.selectedColor = new Color32(153,231,216,255);
        colors.pressedColor = new Color32(114,205,188,255);
        b.colors = colors;
        Label(r, 37, Navy);
        b.onClick.AddListener(() => Pick(answer));
        return b;
    }

    internal void Subtitle(string line)
    {
        caption.gameObject.SetActive(!string.IsNullOrEmpty(line));
        subtitle.text = line ?? "";
    }

    internal void Ask(ParanoidDialogueDatabase.Route route, Action<bool> callback)
    {
        Subtitle(null);
        selected = callback;
        unlockAt = Time.unscaledTime + .22f;
        heading.text = route.question;
        agree.GetComponentInChildren<TMP_Text>(true).text = route.yes;
        rest.GetComponentInChildren<TMP_Text>(true).text = route.wait;
        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        dialogue.SetNoteOpen(true);
        overlay.gameObject.SetActive(true);
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(agree.gameObject);
    }

    private void Pick(bool answer)
    {
        if (selected == null || PauseMenuManager.IsMenuOpen || Time.timeScale <= 0 || Time.unscaledTime < unlockAt) return;
        var callback = selected;
        Hide();
        callback(answer);
    }

    private void Hide()
    {
        if (selected == null) return;
        selected = null;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        if (overlay) overlay.gameObject.SetActive(false);
        if (dialogue && dialogue.dialogueCanvasGroup) dialogue.SetNoteOpen(false);
        Cursor.lockState = oldLock;
        Cursor.visible = oldVisible;
    }

    private void LateUpdate()
    {
        if (!root) return;
        // VR 使用 World Space，延伸底色以蓋住左右眼視口邊緣。
        bool vr = PlayerPrefs.GetInt("VRMode", 0) == 1;
        overlay.sizeDelta = vr ? root.rect.size * 3 : Vector2.zero;
        float scale = Mathf.Min(vr ? 1.24f : 1f, Mathf.Min(root.rect.width * .88f / 1080, root.rect.height * .72f / 440));
        caption.localScale = card.localScale = Vector3.one * scale;
        if (selected == null || PauseMenuManager.IsMenuOpen || !EventSystem.current) return;
        var target = EventSystem.current.currentSelectedGameObject;
        if (target != agree.gameObject && target != rest.gameObject)
            EventSystem.current.SetSelectedGameObject(agree.gameObject);
        if (Keyboard.current?.eKey.wasPressedThisFrame == true) Pick(target != rest.gameObject);
    }

    private void OnDisable() { Hide(); }
    private void OnDestroy()
    {
        if (overlay) Destroy(overlay.gameObject);
        if (caption) Destroy(caption.gameObject);
    }
}
