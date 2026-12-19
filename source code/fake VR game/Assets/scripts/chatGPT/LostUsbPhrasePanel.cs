using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Events;

// 在原本的主畫布上顯示。雙眼模式沿用 GameModeManager 的 World Space 畫布。
[DisallowMultipleComponent]
public sealed class LostUsbPhrasePanel : MonoBehaviour
{
    private static readonly Color Ink = new Color32(25, 52, 75, 255);
    private static readonly Color Navy = new Color32(32, 57, 82, 255);
    private static readonly Color Teal = new Color32(17, 109, 98, 255);
    private static readonly Color Mint = new Color32(153, 231, 216, 255);
    private static readonly Color Paper = new Color32(255, 250, 242, 255);
    private static readonly Color Line = new Color32(196, 214, 212, 255);
    private static readonly Color Selected = new Color32(211, 240, 231, 255);
    private static readonly Color Muted = new Color32(77, 102, 117, 255);
    private const float Width = 1420, Pad = 56, Inside = Width - 2 * Pad;
    private const int Columns = 3;

    private DialogueManager dialogue;
    private DialogueCardView skin;
    private Sprite rounded;
    private RectTransform screen, shade, card, editor, preview, strip, bank;
    private Button motionToggle;
    private Canvas canvas;
    private bool floating;
    private float relinkAt;
    private readonly List<(Button button, Vector2 center)> navPoints = new();
    private TMP_Text badge, intent, sentence, hint;
    private Image icon, divider, background;
    private TMP_Text slot;
    private Button history, undo, send, help, edit, next;
    private readonly List<Button> choices = new();
    private readonly List<Button> picked = new();
    private readonly List<Button> controls = new();
    private LostUsbPhraseRound round;
    private Action replay, assist, submit;
    private bool reviewing;
    private int lastClick;
    private CursorLockMode savedLock;
    private bool savedVisible;
    private bool Open => shade && shade.gameObject.activeSelf;

    internal void Initialize(DialogueManager manager)
    {
        dialogue = manager;
        var panel = manager.dialogueCanvasGroup;
        screen = (RectTransform)panel.transform.parent;
        canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
        skin = panel.GetComponent<DialogueCardView>();
        rounded = panel.GetComponent<Image>().sprite;
        shade = Block("PhrasePuzzle", screen, Color.clear, false).rectTransform;
        shade.SetSiblingIndex(panel.transform.GetSiblingIndex() + 1);
        shade.GetComponent<Image>().raycastTarget = true;
        shade.gameObject.SetActive(false);
        Stretch(shade);
        background = Block("Dim", shade, new Color32(11, 29, 46, 66), false);
        Stretch(background.rectTransform);

        card = Block("WarmCard", shade, Paper).rectTransform;
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, 0);
        card.GetComponent<Image>().pixelsPerUnitMultiplier = .8f;
        var stripes = panel.transform.Find("GalleryStripes");
        if (stripes) Art(card, stripes.GetComponent<Image>().sprite, Width - 190, 0, 180, 70, Color.white);
        var nameplate = Block("Speaker", card, Navy).rectTransform;
        Place(nameplate, Pad, -38, 270, 76);
        icon = Art(nameplate, skin.ThoughtIcon, 30, 16, 44, 44, Mint);
        badge = Text(nameplate, 35, Paper);
        Place(badge.rectTransform, 84, 0, 162, 76);

        history = Control("History", shade, "剛才的對話", Navy, Paper, () => Exit(replay));
        Glyph(history, skin.SpeechIcon, Mint, 30);
        editor = Block("Compose", card, Color.clear, false).rectTransform;
        Stretch(editor);
        intent = Text(editor, 37, Ink, TextAlignmentOptions.MidlineLeft);
        Place(intent.rectTransform, Pad, 49, Inside, 67);
        strip = Block("Sentence", editor, new Color32(236, 244, 238, 255)).rectTransform;
        var blank = Block("NextPiece", strip, new Color32(251, 253, 249, 255));
        OutlineTile(blank);
        slot = Text(blank.transform, 32, Teal);
        slot.text = "…";
        Stretch(slot.rectTransform);
        hint = Text(editor, 27, Muted, TextAlignmentOptions.MidlineLeft);
        undo = Control("Undo", editor, "收回上一段", Paper, Teal, () => Toggle(round.Picks[round.Picks.Count-1]));
        motionToggle = Control("PauseDrift", editor, "暫停浮動", Paper, Teal, ToggleMotion);
        // 任務欄的字型包含這個按鍵的完整字形，沿用相同的字重。
        var guideText = TaskManager.Instance ? TaskManager.Instance.taskStepsText : null;
        if (guideText && guideText.font) Caption(motionToggle).font = guideText.font;
        bank = Block("Fragments", editor, new Color32(239, 244, 235, 255)).rectTransform;
        divider = Block("Line", editor, Line, false);
        help = Control("Help", editor, "請她幫忙", new Color32(255, 233, 205, 255),
            new Color32(133, 72, 31, 255), () => Exit(assist));
        Glyph(help, skin.SpeechIcon, new Color32(143, 79, 34, 255), 35);
        send = Control("Speak", editor, "說出口", Teal, Color.white, Review);
        Glyph(send, skin.NextIcon, Color.white, 32, true);

        preview = Block("Preview", card, Color.clear, false).rectTransform;
        Stretch(preview);
        sentence = Text(preview, 38, Ink, TextAlignmentOptions.MidlineLeft);
        sentence.richText = false;
        Place(sentence.rectTransform, Pad, 54, Inside, 118);
        Place(Block("Line", preview, Line, false).rectTransform, Pad, 186, Inside, 2);
        edit = Control("Edit", preview, "再整理一下", Paper, Teal, Edit);
        Place(Rect(edit), Pad, 203, 250, 76);
        next = Control("Continue", preview, "繼續", Teal, Color.white, () => Exit(submit));
        Glyph(next, skin.NextIcon, Color.white, 32, true);
        Place(Rect(next), Width-Pad-212, 203, 212, 76);
    }

    internal void Show(LostUsbPhraseRound value, Action onHistory, Action onHelp, Action onSubmit, bool hasHelp)
    {
        round = value;
        replay = onHistory;
        assist = onHelp;
        submit = onSubmit;
        savedLock = Cursor.lockState;
        savedVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        lastClick = Time.frameCount;
        dialogue.SetNoteOpen(true);
        shade.gameObject.SetActive(true);
        Caption(help).text = replay == null ? "回到拼句" : hasHelp ? "請她幫忙" : "看看提示";
        intent.text = value.Intent;
        while (choices.Count < value.Pieces.Length)
        {
            int index = choices.Count;
            var choice = Control("Piece" + index, bank, "", Color.white, Ink, () => Toggle(index));
            Glyph(choice, skin.CheckIcon, Teal, 29);
            OutlineTile(choice.image);
            choices.Add(choice);
            // 每個片段有固定的索引，即使字串重複也能個別收回。
            picked.Add(Control("Picked" + index, strip, "", Selected, Teal, () => Toggle(index)));
        }
        Edit();
    }

    private static void OutlineTile(Image image)
    {
        var edge = image.gameObject.AddComponent<UnityEngine.UI.Outline>();
        edge.effectColor = new Color32(97, 140, 148, 140);
        edge.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private void Edit()
    {
        if (reviewing && PerceptualAudioManager.Instance) PerceptualAudioManager.Instance.StopNpcVoice();
        reviewing = false;
        history.gameObject.SetActive(replay != null);
        editor.gameObject.SetActive(true);
        preview.gameObject.SetActive(false);
        badge.text = "整理思緒";
        icon.sprite = skin.ThoughtIcon;
        Refresh();
        Select(AvailablePiece());
    }

    private Button AvailablePiece(int near = -1)
    {
        if (near >= 0 && choices[near].isActiveAndEnabled) return choices[near];
        Button best = send;
        float distance = float.PositiveInfinity;
        foreach (var button in choices)
        {
            if (!button.isActiveAndEnabled) continue;
            if (near < 0) return button;
            float d = (Rect(button).anchoredPosition - Rect(choices[near]).anchoredPosition).sqrMagnitude;
            if (d < distance) { best = button; distance = d; }
        }
        return best;
    }

    private void Toggle(int index)
    {
        round.Toggle(index);
        Refresh();
        Select(AvailablePiece(index));
    }

    private void ToggleMotion()
    {
        round.Motion.Paused = !round.Motion.Paused;
        Caption(motionToggle).text = round.Motion.Paused ? "繼續浮動" : "暫停浮動";
    }

    private void Refresh()
    {
        int count = round.Pieces.Length;
        floating = round.Motion.Settings.enabled;
        float x = 18, y = 14;
        for (int i = 0; i < choices.Count; i++)
        {
            choices[i].gameObject.SetActive(i < count && (!floating || !round.Picks.Contains(i)));
            picked[i].gameObject.SetActive(false);
        }
        foreach (int index in round.Picks)
        {
            var token = picked[index];
            token.gameObject.SetActive(true);
            var label = Caption(token);
            FitLabel(label, 12, 12);
            label.text = round.Pieces[index] + "  ×";
            float w = Mathf.Clamp(label.GetPreferredValues(label.text, Mathf.Infinity, Mathf.Infinity).x + 54, 112, Inside - 36);
            if (x + w > Inside - 17) { x = 18; y += 76; }
            Place(Rect(token), x, y, w, 66);
            x += w + 14;
        }
        bool emptyBank = floating && round.Picks.Count == 0;
        slot.transform.parent.gameObject.SetActive(!emptyBank && round.Picks.Count < count && !round.Accepted && x + 102 < Inside);
        Place((RectTransform)slot.transform.parent, x, y, 86, 66);
        float slotHeight = y + 80;
        Place(strip, Pad, 127, Inside, slotHeight);
        hint.gameObject.SetActive(!floating || emptyBank);
        hint.text = emptyBank ? "點選片段，幫我把話說完……" :
            round.Picks.Count == 0 ? "點選片段，開始整理" : "點選已拼好的片段可以收回";
        float top = 127 + slotHeight;
        if (emptyBank) Place(hint.rectTransform, Pad + 28, 127, Inside - 56, slotHeight);
        else Place(hint.rectTransform, Pad, top, Inside - 276, 75);
        motionToggle.gameObject.SetActive(floating);
        Caption(motionToggle).text = round.Motion.Paused ? "繼續浮動" : "暫停浮動";
        Place(Rect(motionToggle), Pad, top + 3, 200, 69);
        Place(Rect(undo), Width-Pad-242, top+3, 242, 69);
        undo.interactable = send.interactable = round.Picks.Count > 0;
        top += 77;
        var motion = round.Motion;
        Vector2[] sizes = floating && motion.NeedsLayout ? new Vector2[count] : null;
        for (int i = 0; i < count; i++)
        {
            var button = choices[i];
            bool marked = !floating && round.Picks.Contains(i);
            var label = Caption(button);
            label.text = round.Pieces[i];
            label.color = marked ? Teal : Ink;
            button.image.color = marked ? new Color32(229, 243, 236, 255) : Color.white;
            button.transform.Find("Glyph").gameObject.SetActive(marked);
            FitLabel(label, marked ? 54 : 12, 12);
            if (sizes != null)
            {
                float preferred = label.GetPreferredValues(label.text, Mathf.Infinity, Mathf.Infinity).x;
                sizes[i] = new Vector2(Mathf.Clamp(preferred + 74, 162, 450), 82);
            }
        }
        if (sizes != null) motion.Arrange(Inside, sizes);
        top += LayoutPieces(top);
        Place(divider.rectTransform, Pad, top, Inside, 2);
        Place(Rect(help), Pad, top+22, 272, 84);
        Place(Rect(send), Width-Pad-274, top+22, 274, 84);
        card.sizeDelta = new Vector2(Width, top + 132);
        Layout();
        NavigationLinks();
    }

    private float LayoutPieces(float top)
    {
        int count = round.Pieces.Length;
        const float gap = 16, row = 79;
        int columns = Mathf.Min(count, Columns);
        float cell = (Inside - (columns - 1) * gap) / columns;
        float height = floating ? round.Motion.Height : ((count + columns - 1) / columns) * (row + gap) - gap;
        bank.GetComponent<Image>().enabled = floating;
        Place(bank, Pad, top, Inside, height);
        for (int i = 0; i < count; i++)
        {
            var rect = Rect(choices[i]);
            if (floating)
            {
                var tile = round.Motion.Tiles[i];
                rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
                rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = tile.Size;
                rect.localRotation = Quaternion.Euler(0, 0, tile.Angle);
                rect.anchoredPosition = new Vector2(tile.Center.x, -tile.Center.y);
            }
            else
            {
                rect.localRotation = Quaternion.identity;
                Place(rect, (cell + gap) * (i % columns), (row + gap) * (i / columns), cell, row);
            }
        }
        return height + 22;
    }

    private void UpdateMotion(GameObject selected)
    {
        var motion = round.Motion;
        var config = motion.Settings;
        if (floating != config.enabled || (floating && motion.NeedsLayout)) Refresh();
        if (!floating || motion.Paused) return;

        var pointer = new Vector2(-1000, -1000);
        if (config.freezeOnFocus && Mouse.current != null && !PlayerTouching())
        {
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(bank, Mouse.current.position.ReadValue(),
                camera, out var local)) pointer = new Vector2(local.x, -local.y);
        }
        for (int i = 0; i < motion.Tiles.Length; i++)
        {
            var button = choices[i];
            var tile = motion.Tiles[i];
            Vector2 delta = pointer - tile.Center;
            bool near = Mathf.Abs(delta.x) < tile.HalfBounds.x + 22 && Mathf.Abs(delta.y) < tile.HalfBounds.y + 22;
            tile.Pinned = !button.isActiveAndEnabled || button.IsPressed() ||
                (config.freezeOnFocus && (button.IsHighlighted() || selected == button.gameObject || near));
        }
        motion.Step(Time.deltaTime, round.Progress);
        for (int i = 0; i < motion.Tiles.Length; i++)
        {
            var tile = motion.Tiles[i];
            var rect = Rect(choices[i]);
            var position = new Vector2(tile.Center.x, -tile.Center.y);
            if (rect.anchoredPosition != position) rect.anchoredPosition = position;
        }
        if (Time.unscaledTime >= relinkAt) NavigationLinks();
    }

    private static bool PlayerTouching() => Touchscreen.current?.primaryTouch.press.isPressed == true;

    private void Review()
    {
        reviewing = true;
        editor.gameObject.SetActive(false);
        history.gameObject.SetActive(false);
        preview.gameObject.SetActive(true);
        badge.text = round.Speaker;
        icon.sprite = skin.SpeechIcon;
        sentence.text = round.Sentence.TrimEnd('，', ',');
        if (round.Accepted && round.Voice && PerceptualAudioManager.Instance)
            PerceptualAudioManager.Instance.PlayNpcVoice(round.Voice);
        card.sizeDelta = new Vector2(Width, 304);
        Layout();
        NavigationLinks();
        Select(next);
    }

    private void Layout()
    {
        bool vr = PlayerPrefs.GetInt("VRMode", 0) == 1;
        Vector2 area = screen.rect.size;
        // World Space 畫布只覆蓋中央，遮罩要延伸至兩眼邊緣。
        background.rectTransform.sizeDelta = vr ? area * 3 : Vector2.zero;
        float scale = Mathf.Min(area.x * .92f / Width, area.y * .84f / (card.sizeDelta.y + 40));
        scale = Mathf.Min(scale, vr ? 1.24f : 1f);
        card.localScale = Vector3.one * scale;
        card.anchoredPosition = new Vector2(0, 30 * scale);
        Place(Rect(history), 44, 35, 300, 76);
    }

    // 把導覽限制在拼句面板。EventSystem 負責方向鍵、手把搖桿及 Submit（A / Enter）。
    private void NavigationLinks()
    {
        relinkAt = Time.unscaledTime + .12f;
        navPoints.Clear();
        foreach (var b in controls)
        {
            if (!b.isActiveAndEnabled || !b.interactable) continue;
            var r = Rect(b);
            navPoints.Add((b, shade.InverseTransformPoint(r.TransformPoint(r.rect.center))));
        }

        // 依目前位置分行。左右能依閱讀順序遍歷所有片段，避免不規則分布造成手把死角。
        navPoints.Sort((a, b) => b.center.y.CompareTo(a.center.y));
        for (int start = 0; start < navPoints.Count;)
        {
            int end = start + 1;
            float row = navPoints[start].center.y - 64 * card.localScale.y;
            while (end < navPoints.Count && navPoints[end].center.y > row) end++;
            navPoints.Sort(start, end - start, ByX);
            start = end;
        }
        for (int i = 0; i < navPoints.Count; i++)
        {
            var point = navPoints[i];
            point.button.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = i == 0 ? null : navPoints[i-1].button,
                selectOnRight = i + 1 < navPoints.Count ? navPoints[i+1].button : null,
                selectOnUp = VerticalNeighbor(point.center, 1),
                selectOnDown = VerticalNeighbor(point.center, -1)
            };
        }
    }

    private static readonly IComparer<(Button button, Vector2 center)> ByX =
        Comparer<(Button button, Vector2 center)>.Create((a,b) => a.center.x.CompareTo(b.center.x));

    private Button VerticalNeighbor(Vector2 center, int sign)
    {
        Button best = null;
        float score = 0;
        foreach (var other in navPoints)
        {
            Vector2 delta = other.center - center;
            float forward = delta.y * sign;
            if (forward <= 1) continue;
            float weight = forward / (delta.sqrMagnitude + 4 * delta.x * delta.x);
            if (weight <= score) continue;
            score = weight;
            best = other.button;
        }
        return best;
    }

    private void Select(Button btn)
    {
        if (EventSystem.current && !EventSystem.current.alreadySelecting)
            EventSystem.current.SetSelectedGameObject(btn ? btn.gameObject : null);
    }

    private void LateUpdate()
    {
        if (!Open || PauseMenuManager.IsMenuOpen || Time.timeScale <= 0) return;
        Layout();
        var events = EventSystem.current;
        if (!reviewing) UpdateMotion(events ? events.currentSelectedGameObject : null);
        if (!events) return;
        var selected = events.currentSelectedGameObject;
        if (!selected || !selected.activeInHierarchy || !selected.transform.IsChildOf(shade))
        {
            Select(reviewing ? next : AvailablePiece());
            selected = events.currentSelectedGameObject;
        }
        if (!selected || !selected.transform.IsChildOf(shade)) return;
        if (Keyboard.current?.eKey.wasPressedThisFrame == true && selected.TryGetComponent<Button>(out var b) && b.IsInteractable())
            b.onClick.Invoke();
    }

    private void Exit(Action callback)
    {
        Hide();
        callback?.Invoke();
    }

    internal void Hide()
    {
        if (!Open) return;
        if (reviewing && PerceptualAudioManager.Instance) PerceptualAudioManager.Instance.StopNpcVoice();
        reviewing = false;
        if (EventSystem.current && EventSystem.current.currentSelectedGameObject &&
            EventSystem.current.currentSelectedGameObject.transform.IsChildOf(shade)) Select(null);
        shade.gameObject.SetActive(false);
        if (dialogue) dialogue.SetNoteOpen(false);
        Cursor.lockState = savedLock;
        Cursor.visible = savedVisible;
        replay = assist = submit = null;
        round = null;
    }

    private void OnDisable() => Hide();
    private void OnDestroy() { if (shade) Destroy(shade.gameObject); }

    private static RectTransform Rect(Button b) => (RectTransform)b.transform;
    private static TMP_Text Caption(Button b) => b.transform.GetChild(0).GetComponent<TMP_Text>();

    private static void Place(RectTransform r, float left, float top, float width, float height)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
        r.anchoredPosition = new Vector2(left, -top);
        r.sizeDelta = new Vector2(width, height);
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    private Image Block(string title, Transform parent, Color color, bool curve = true)
    {
        var go = new GameObject(title, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        if (curve) { img.sprite = rounded; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.45f; }
        return img;
    }

    private Image Art(Transform parent, Sprite sprite, float x, float y, float w, float h, Color tint)
    {
        var image = Block("Glyph", parent, tint, false);
        image.sprite = sprite;
        image.preserveAspect = true;
        Place(image.rectTransform, x, y, w, h);
        return image;
    }

    // TMP 在停用的父物件下初始化時可能覆寫尺寸。重用按鍵時一併重設兩側邊距。
    private static void FitLabel(TMP_Text label, float left, float right)
    {
        var r = label.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(left, 2);
        r.offsetMax = new Vector2(-right, -2);
    }

    private void Glyph(Button button, Sprite sprite, Color color, float size, bool right = false)
    {
        var r = Art(button.transform, sprite, 0, 0, size, size, color).rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(right ? 1 : 0, .5f);
        r.pivot = new Vector2(.5f, .5f);
        r.anchoredPosition = new Vector2(right ? -43 : 36, 0);
        FitLabel(Caption(button), right ? 12 : 56, right ? 48 : 12);
    }

    private TMP_Text Text(Transform parent, int size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Midline)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TextMeshProUGUI>();
        label.font = dialogue.dialogueBodyText.font;
        label.alignment = align;
        label.color = color;
        label.fontSize = label.fontSizeMax = size;
        label.fontSizeMin = 18;
        label.enableAutoSizing = true;
        label.raycastTarget = false;
        return label;
    }

    private Button Control(string title, Transform parent, string value, Color fill, Color color, UnityAction pressed)
    {
        var face = Block(title, parent, fill);
        face.raycastTarget = true;
        var button = face.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        var colors = button.colors;
        colors.highlightedColor = new Color32(213, 242, 236, 255);
        colors.selectedColor = new Color32(161, 222, 212, 255);
        colors.pressedColor = new Color32(131, 197, 183, 255);
        colors.disabledColor = new Color32(220, 220, 220, 130);
        colors.fadeDuration = .07f;
        button.colors = colors;
        var label = Text(face.transform, 32, color);
        label.richText = false;
        label.text = value;
        FitLabel(label, 12, 12);
        button.onClick.AddListener(() =>
        {
            if (!Open || !button.isActiveAndEnabled || !button.IsInteractable() ||
                PauseMenuManager.IsMenuOpen || Time.timeScale <= 0 || lastClick == Time.frameCount) return;
            lastClick = Time.frameCount;
            pressed();
        });
        controls.Add(button);
        return button;
    }
}
