using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// 科普浮窗的圖片與影片全螢幕放大檢視燈箱（Lightbox）。
/// 完整支援 PC（滑鼠滾輪／拖曳／雙擊／鍵盤）、手機（雙指捏合／單指拖曳／雙擊／觸控鈕）
/// 與手柄（LT/RT 或右搖桿縮放、左搖桿平移、LB/RB 換頁、X 重設、B/Y 關閉）。
/// </summary>
public sealed class DefectMediaLightbox : MonoBehaviour
{
    public struct MediaEntry
    {
        public bool isVideo;
        public Sprite sprite;
        public Texture videoTexture;
        public float aspectRatio;
        public string caption;
    }

    private enum InputHintMode
    {
        Desktop,
        Touch,
        Gamepad
    }

    private static readonly Color BackdropColor = new Color32(10, 18, 28, 224);
    private static readonly Color BarColor = new Color32(18, 34, 48, 232);
    private static readonly Color ButtonBgColor = new Color32(34, 62, 84, 240);
    private static readonly Color CloseBgColor = new Color32(158, 62, 54, 242);
    private static readonly Color TextLight = new Color32(246, 244, 238, 255);
    private static readonly Color TextMuted = new Color32(204, 216, 226, 255);

    private const float MinZoom = 0.5f;
    private const float MaxZoom = 4.0f;
    private const float DoubleTapThreshold = 0.32f;

    private RectTransform canvasRoot;
    private TMP_FontAsset uiFont;
    private Material uiFontMaterial;

    private RectTransform overlayRect;
    private RectTransform stageRect;
    private RectTransform mediaHolderRect;
    private Image fullImage;
    private RawImage fullVideo;
    private TextMeshProUGUI counterText;
    private TextMeshProUGUI zoomText;
    private TextMeshProUGUI captionText;
    private TextMeshProUGUI hintText;
    private GameObject prevButtonObj;
    private GameObject nextButtonObj;

    private readonly List<MediaEntry> entries = new List<MediaEntry>();
    private int currentIndex;
    private float currentZoom = 1f;
    private float targetZoom = 1f;
    private Vector2 panOffset;
    private Vector2 baseFittedSize = new Vector2(1280f, 720f);

    private GameObject previousSelectedObject;
    private float openedTime;
    private float lastTapTime = -10f;
    private Vector2 lastTapScreenPos;
    private bool isPointerDragging;
    private int activeDragPointerId = int.MinValue;
    private Vector2 lastPointerLocalPos;
    private bool isPinching;
    private float lastPinchDistance;
    private InputHintMode hintMode = InputHintMode.Desktop;

    public bool IsOpen => overlayRect != null && overlayRect.gameObject.activeSelf;
    public int LastClosedFrame { get; private set; } = -1;

    public void Initialize(RectTransform targetCanvasRoot, TMP_FontAsset font, Material fontMaterial)
    {
        canvasRoot = targetCanvasRoot;
        uiFont = font;
        uiFontMaterial = fontMaterial;
        hintMode = DetectDefaultHintMode();
    }

    public void Open(IReadOnlyList<MediaEntry> mediaList, int startIndex)
    {
        if (mediaList == null || mediaList.Count == 0 || canvasRoot == null)
            return;

        EnsureUI();
        entries.Clear();
        for (int i = 0; i < mediaList.Count; i++)
            entries.Add(mediaList[i]);

        currentIndex = Mathf.Clamp(startIndex, 0, entries.Count - 1);
        openedTime = Time.unscaledTime;
        isPointerDragging = false;
        activeDragPointerId = int.MinValue;
        isPinching = false;

        if (EventSystem.current != null)
        {
            previousSelectedObject = EventSystem.current.currentSelectedGameObject;
            EventSystem.current.SetSelectedGameObject(null);
        }
        else
        {
            previousSelectedObject = null;
        }

        overlayRect.SetAsLastSibling();
        overlayRect.gameObject.SetActive(true);

        ApplyCurrentEntry(resetZoom: true);
        RefreshHintText();
    }

    public void Close()
    {
        if (!IsOpen) return;

        LastClosedFrame = Time.frameCount;
        overlayRect.gameObject.SetActive(false);
        isPointerDragging = false;
        activeDragPointerId = int.MinValue;
        isPinching = false;

        if (EventSystem.current != null && previousSelectedObject != null && previousSelectedObject.activeInHierarchy)
        {
            EventSystem.current.SetSelectedGameObject(previousSelectedObject);
        }
        previousSelectedObject = null;
    }

    private void OnDestroy()
    {
        if (overlayRect != null)
            Destroy(overlayRect.gameObject);
    }

    private void Update()
    {
        if (!IsOpen) return;

        UpdateHintModeFromActiveInput();

        // 避免打開當幀重複觸發關閉鍵
        bool canAcceptCloseShortcut = Time.unscaledTime - openedTime >= 0.12f;

        if (HandleKeyboardInput(canAcceptCloseShortcut)) return;
        if (HandleGamepadInput(canAcceptCloseShortcut)) return;
        HandleTouchPinchInput();
        HandleMouseWheelInput();

        float smoothT = 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime);
        if (Mathf.Abs(currentZoom - targetZoom) > 0.0005f)
        {
            currentZoom = Mathf.Lerp(currentZoom, targetZoom, smoothT);
            ApplyTransform();
        }
    }

    private bool HandleKeyboardInput(bool canClose)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return false;

        if (canClose && kb.escapeKey.wasPressedThisFrame)
        {
            Close();
            return true;
        }

        if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame)
            StepZoom(0.25f);
        else if (kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame)
            StepZoom(-0.25f);
        else if (kb.rKey.wasPressedThisFrame || kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame)
            ResetView();

        if (entries.Count > 1)
        {
            if (kb.leftArrowKey.wasPressedThisFrame)
                SwitchMedia(-1);
            else if (kb.rightArrowKey.wasPressedThisFrame)
                SwitchMedia(1);
        }

        return false;
    }

    private bool HandleGamepadInput(bool canClose)
    {
        Gamepad gp = Gamepad.current;
        if (gp == null) return false;

        if (canClose && (gp.buttonEast.wasPressedThisFrame || gp.buttonNorth.wasPressedThisFrame))
        {
            Close();
            return true;
        }

        if (gp.buttonWest.wasPressedThisFrame || gp.rightStickButton.wasPressedThisFrame)
            ResetView();

        if (entries.Count > 1)
        {
            if (gp.leftShoulder.wasPressedThisFrame)
                SwitchMedia(-1);
            else if (gp.rightShoulder.wasPressedThisFrame)
                SwitchMedia(1);
        }

        // RT / LT 或右搖桿上下進行平滑縮放
        float zoomAxis = gp.rightTrigger.ReadValue() - gp.leftTrigger.ReadValue();
        float rightY = gp.rightStick.ReadValue().y;
        if (Mathf.Abs(rightY) > 0.16f)
        {
            float normalized = (Mathf.Abs(rightY) - 0.16f) / 0.84f;
            zoomAxis += Mathf.Sign(rightY) * normalized;
        }

        if (Mathf.Abs(zoomAxis) > 0.05f)
        {
            targetZoom = Mathf.Clamp(targetZoom * Mathf.Exp(zoomAxis * 1.15f * Time.unscaledDeltaTime), MinZoom, MaxZoom);
        }

        // 左搖桿或十字鍵在放大時平移畫面
        Vector2 panInput = gp.leftStick.ReadValue();
        if (panInput.magnitude < 0.16f)
            panInput = gp.dpad.ReadValue();

        if (panInput.magnitude >= 0.16f && currentZoom > 1.01f)
        {
            float panSpeed = 760f * Time.unscaledDeltaTime;
            panOffset -= panInput * panSpeed;
            ClampPanOffset();
            ApplyTransform();
        }

        return false;
    }

    private void HandleMouseWheelInput()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        float wheelY = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(wheelY) > 0.01f)
        {
            StepZoom(Mathf.Sign(wheelY) * 0.22f);
        }
    }

    private void HandleTouchPinchInput()
    {
        Touchscreen ts = Touchscreen.current;
        if (ts == null)
        {
            isPinching = false;
            return;
        }

        TouchControl first = null;
        TouchControl second = null;
        var touches = ts.touches;
        for (int i = 0; i < touches.Count; i++)
        {
            TouchControl t = touches[i];
            if (!t.press.isPressed) continue;

            if (first == null) first = t;
            else if (second == null)
            {
                second = t;
                break;
            }
        }

        if (first != null && second != null)
        {
            float dist = Vector2.Distance(first.position.ReadValue(), second.position.ReadValue());
            if (!isPinching)
            {
                isPinching = true;
                isPointerDragging = false;
                activeDragPointerId = int.MinValue;
                lastPinchDistance = dist;
            }
            else if (lastPinchDistance > 10f && dist > 10f)
            {
                float ratio = dist / lastPinchDistance;
                targetZoom = Mathf.Clamp(targetZoom * ratio, MinZoom, MaxZoom);
                currentZoom = targetZoom;
                lastPinchDistance = dist;
                ClampPanOffset();
                ApplyTransform();
            }
        }
        else if (isPinching)
        {
            isPinching = false;
            isPointerDragging = false;
            activeDragPointerId = int.MinValue;
        }
    }

    private void StepZoom(float delta)
    {
        targetZoom = Mathf.Clamp(targetZoom + delta, MinZoom, MaxZoom);
        if (targetZoom <= 1.01f)
            panOffset = Vector2.zero;
        ApplyTransform();
    }

    private void ToggleDoubleTapZoom()
    {
        if (targetZoom > 1.25f)
        {
            ResetView();
        }
        else
        {
            targetZoom = 2.0f;
            ApplyTransform();
        }
    }

    private void ResetView()
    {
        targetZoom = 1f;
        currentZoom = 1f;
        panOffset = Vector2.zero;
        ApplyTransform();
    }

    private void SwitchMedia(int delta)
    {
        if (entries.Count <= 1) return;
        currentIndex = (currentIndex + delta + entries.Count) % entries.Count;
        ApplyCurrentEntry(resetZoom: true);
    }

    private void ApplyCurrentEntry(bool resetZoom)
    {
        if (entries.Count == 0) return;

        MediaEntry entry = entries[currentIndex];
        float aspect = Mathf.Max(0.2f, entry.aspectRatio);

        if (entry.isVideo && entry.videoTexture != null)
        {
            fullImage.gameObject.SetActive(false);
            fullVideo.gameObject.SetActive(true);
            fullVideo.texture = entry.videoTexture;
        }
        else
        {
            fullVideo.gameObject.SetActive(false);
            fullImage.gameObject.SetActive(true);
            fullImage.sprite = entry.sprite;
            fullImage.preserveAspect = true;
        }

        Canvas.ForceUpdateCanvases();
        Vector2 stageSize = stageRect.rect.size;
        if (stageSize.x < 100f || stageSize.y < 100f)
            stageSize = new Vector2(1720f, 820f);

        float maxW = stageSize.x * 0.94f;
        float maxH = stageSize.y * 0.94f;
        float fitW = maxW;
        float fitH = fitW / aspect;
        if (fitH > maxH)
        {
            fitH = maxH;
            fitW = fitH * aspect;
        }

        baseFittedSize = new Vector2(fitW, fitH);
        mediaHolderRect.sizeDelta = baseFittedSize;

        if (resetZoom)
        {
            currentZoom = 1f;
            targetZoom = 1f;
            panOffset = Vector2.zero;
        }

        bool hasMultiple = entries.Count > 1;
        prevButtonObj.SetActive(hasMultiple);
        nextButtonObj.SetActive(hasMultiple);
        counterText.gameObject.SetActive(hasMultiple);
        if (hasMultiple)
            counterText.text = $"{currentIndex + 1} / {entries.Count}";

        bool hasCaption = !string.IsNullOrWhiteSpace(entry.caption);
        captionText.gameObject.SetActive(hasCaption);
        captionText.text = hasCaption ? entry.caption : string.Empty;

        ApplyTransform();
    }

    private void ClampPanOffset()
    {
        if (stageRect == null) return;
        Vector2 stageSize = stageRect.rect.size;
        Vector2 scaledSize = baseFittedSize * currentZoom;
        float maxX = Mathf.Max(0f, (scaledSize.x - stageSize.x) * 0.5f + 60f);
        float maxY = Mathf.Max(0f, (scaledSize.y - stageSize.y) * 0.5f + 60f);

        if (currentZoom <= 1.01f)
        {
            panOffset = Vector2.zero;
            return;
        }

        panOffset.x = Mathf.Clamp(panOffset.x, -maxX, maxX);
        panOffset.y = Mathf.Clamp(panOffset.y, -maxY, maxY);
    }

    private void ApplyTransform()
    {
        if (mediaHolderRect == null) return;
        ClampPanOffset();
        mediaHolderRect.localScale = Vector3.one * currentZoom;
        mediaHolderRect.anchoredPosition = panOffset;

        if (zoomText != null)
            zoomText.text = $"{Mathf.RoundToInt(targetZoom * 100f)}%";
    }

    private void OnStagePointerDown(PointerEventData eventData)
    {
        if (isPinching) return;
        if (Touchscreen.current != null && IsMultiTouchActive()) return;

        activeDragPointerId = eventData.pointerId;
        isPointerDragging = false;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            stageRect, eventData.position, eventData.pressEventCamera, out lastPointerLocalPos);
    }

    private void OnStageDrag(PointerEventData eventData)
    {
        if (isPinching || eventData.pointerId != activeDragPointerId) return;
        if (Touchscreen.current != null && IsMultiTouchActive()) return;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                stageRect, eventData.position, eventData.pressEventCamera, out Vector2 currentLocal))
        {
            Vector2 delta = currentLocal - lastPointerLocalPos;
            if (delta.sqrMagnitude > 4f)
                isPointerDragging = true;

            lastPointerLocalPos = currentLocal;

            if (currentZoom > 1.01f)
            {
                panOffset += delta;
                ClampPanOffset();
                ApplyTransform();
            }
        }
    }

    private void OnStagePointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activeDragPointerId) return;
        activeDragPointerId = int.MinValue;

        if (isPinching || isPointerDragging)
        {
            isPointerDragging = false;
            return;
        }

        bool hitMedia = RectTransformUtility.RectangleContainsScreenPoint(
            mediaHolderRect, eventData.position, eventData.pressEventCamera);

        if (hitMedia)
        {
            float now = Time.unscaledTime;
            if (now - lastTapTime <= DoubleTapThreshold &&
                Vector2.Distance(eventData.position, lastTapScreenPos) <= 48f)
            {
                lastTapTime = -10f;
                ToggleDoubleTapZoom();
            }
            else
            {
                lastTapTime = now;
                lastTapScreenPos = eventData.position;
            }
        }
        else if (Time.unscaledTime - openedTime >= 0.15f)
        {
            Close();
        }
    }

    private static bool IsMultiTouchActive()
    {
        Touchscreen ts = Touchscreen.current;
        if (ts == null) return false;
        int pressed = 0;
        var touches = ts.touches;
        for (int i = 0; i < touches.Count; i++)
        {
            if (touches[i].press.isPressed && ++pressed >= 2)
                return true;
        }
        return false;
    }

    private InputHintMode DetectDefaultHintMode()
    {
        if (Gamepad.current != null && PlayerPrefs.GetInt("TouchEnabled", 0) == 0 && Application.isConsolePlatform)
            return InputHintMode.Gamepad;
        if (PlayerPrefs.GetInt("TouchEnabled", 0) == 1 || Application.isMobilePlatform)
            return InputHintMode.Touch;
        return InputHintMode.Desktop;
    }

    private void UpdateHintModeFromActiveInput()
    {
        InputHintMode next = hintMode;

        if (Gamepad.current != null &&
            (Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.08f ||
             Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.08f ||
             Gamepad.current.leftTrigger.ReadValue() > 0.1f ||
             Gamepad.current.rightTrigger.ReadValue() > 0.1f ||
             Gamepad.current.buttonEast.wasPressedThisFrame ||
             Gamepad.current.buttonWest.wasPressedThisFrame ||
             Gamepad.current.leftShoulder.wasPressedThisFrame ||
             Gamepad.current.rightShoulder.wasPressedThisFrame))
        {
            next = InputHintMode.Gamepad;
        }
        else if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
        {
            next = InputHintMode.Touch;
        }
        else if ((Mouse.current != null &&
                  (Mouse.current.leftButton.wasPressedThisFrame || Mathf.Abs(Mouse.current.scroll.ReadValue().y) > 0.01f)) ||
                 (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame))
        {
            next = InputHintMode.Desktop;
        }

        if (next != hintMode)
        {
            hintMode = next;
            RefreshHintText();
        }
    }

    private void RefreshHintText()
    {
        if (hintText == null) return;
        string pageHint = entries.Count > 1
            ? (hintMode == InputHintMode.Gamepad ? " | LB/RB 換頁" : hintMode == InputHintMode.Desktop ? " | 左/右鍵 換頁" : " | 左右鈕換頁")
            : string.Empty;

        switch (hintMode)
        {
            case InputHintMode.Touch:
                hintText.text = $"雙指縮放 | 單指拖曳 | 雙擊 2x{pageHint} | 點空白處關閉";
                break;
            case InputHintMode.Gamepad:
                hintText.text = $"LT/RT 或右搖桿縮放 | 左搖桿平移 | X 重設{pageHint} | B 關閉";
                break;
            default:
                hintText.text = $"滾輪縮放 | 拖曳平移 | 雙擊 2x | R 重設{pageHint} | Esc 關閉";
                break;
        }
    }

    private void EnsureUI()
    {
        if (overlayRect != null) return;

        // 1. 全螢幕半透明遮罩（掛在主 Canvas 下，平面與 VR WorldSpace 皆適用）
        GameObject rootObj = new GameObject("MediaLightboxOverlay", typeof(RectTransform), typeof(Image));
        rootObj.layer = canvasRoot.gameObject.layer;
        overlayRect = rootObj.GetComponent<RectTransform>();
        overlayRect.SetParent(canvasRoot, false);
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image backdrop = rootObj.GetComponent<Image>();
        backdrop.color = BackdropColor;
        backdrop.raycastTarget = true;

        // 2. 中央媒體顯示與手勢互動舞台（避開上下工具列）
        GameObject stageObj = new GameObject("MediaStage", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        stageObj.layer = rootObj.layer;
        stageRect = stageObj.GetComponent<RectTransform>();
        stageRect.SetParent(overlayRect, false);
        stageRect.anchorMin = Vector2.zero;
        stageRect.anchorMax = Vector2.one;
        stageRect.offsetMin = new Vector2(28f, 152f);
        stageRect.offsetMax = new Vector2(-28f, -92f);

        Image stageHit = stageObj.GetComponent<Image>();
        stageHit.color = Color.clear;
        stageHit.raycastTarget = true;

        StagePointerHandler stageHandler = stageObj.AddComponent<StagePointerHandler>();
        stageHandler.Bind(OnStagePointerDown, OnStageDrag, OnStagePointerUp);

        GameObject holderObj = new GameObject("MediaHolder", typeof(RectTransform));
        holderObj.layer = rootObj.layer;
        mediaHolderRect = holderObj.GetComponent<RectTransform>();
        mediaHolderRect.SetParent(stageRect, false);
        mediaHolderRect.anchorMin = new Vector2(0.5f, 0.5f);
        mediaHolderRect.anchorMax = new Vector2(0.5f, 0.5f);
        mediaHolderRect.pivot = new Vector2(0.5f, 0.5f);
        mediaHolderRect.anchoredPosition = Vector2.zero;

        GameObject imgObj = new GameObject("FullImage", typeof(RectTransform), typeof(Image));
        imgObj.layer = rootObj.layer;
        RectTransform imgRect = imgObj.GetComponent<RectTransform>();
        imgRect.SetParent(mediaHolderRect, false);
        StretchFull(imgRect);
        fullImage = imgObj.GetComponent<Image>();
        fullImage.preserveAspect = true;
        fullImage.raycastTarget = false;

        GameObject vidObj = new GameObject("FullVideo", typeof(RectTransform), typeof(RawImage));
        vidObj.layer = rootObj.layer;
        RectTransform vidRect = vidObj.GetComponent<RectTransform>();
        vidRect.SetParent(mediaHolderRect, false);
        StretchFull(vidRect);
        fullVideo = vidObj.GetComponent<RawImage>();
        fullVideo.raycastTarget = false;

        // 3. 頂部資訊列（頁碼與右上角關閉鈕）
        GameObject topBarObj = new GameObject("TopBar", typeof(RectTransform));
        topBarObj.layer = rootObj.layer;
        RectTransform topBar = topBarObj.GetComponent<RectTransform>();
        topBar.SetParent(overlayRect, false);
        topBar.anchorMin = new Vector2(0f, 1f);
        topBar.anchorMax = new Vector2(1f, 1f);
        topBar.pivot = new Vector2(0.5f, 1f);
        topBar.anchoredPosition = Vector2.zero;
        topBar.sizeDelta = new Vector2(0f, 92f);

        counterText = CreateLabel("CounterText", topBar, string.Empty, 28f, TextLight, TextAlignmentOptions.MidlineLeft);
        RectTransform counterRect = counterText.rectTransform;
        counterRect.anchorMin = new Vector2(0f, 0f);
        counterRect.anchorMax = new Vector2(0f, 1f);
        counterRect.pivot = new Vector2(0f, 0.5f);
        counterRect.anchoredPosition = new Vector2(36f, 0f);
        counterRect.sizeDelta = new Vector2(220f, 0f);

        Button closeBtn = CreateToolbarButton("CloseButton", topBar, "× 關閉", 28f, CloseBgColor, new Vector2(150f, 62f), Close);
        RectTransform closeRect = closeBtn.GetComponent<RectTransform>();
        closeRect.anchorMin = new Vector2(1f, 0.5f);
        closeRect.anchorMax = new Vector2(1f, 0.5f);
        closeRect.pivot = new Vector2(1f, 0.5f);
        closeRect.anchoredPosition = new Vector2(-28f, 0f);

        // 4. 底部控制列（圖說、縮放／換頁按鈕、平台操作提示）
        GameObject bottomBarObj = new GameObject("BottomBar", typeof(RectTransform), typeof(Image));
        bottomBarObj.layer = rootObj.layer;
        RectTransform bottomBar = bottomBarObj.GetComponent<RectTransform>();
        bottomBar.SetParent(overlayRect, false);
        bottomBar.anchorMin = new Vector2(0f, 0f);
        bottomBar.anchorMax = new Vector2(1f, 0f);
        bottomBar.pivot = new Vector2(0.5f, 0f);
        bottomBar.anchoredPosition = Vector2.zero;
        bottomBar.sizeDelta = new Vector2(0f, 152f);
        bottomBarObj.GetComponent<Image>().color = BarColor;

        captionText = CreateLabel("CaptionText", bottomBar, string.Empty, 24f, TextLight, TextAlignmentOptions.Center);
        RectTransform capRect = captionText.rectTransform;
        capRect.anchorMin = new Vector2(0f, 1f);
        capRect.anchorMax = new Vector2(1f, 1f);
        capRect.pivot = new Vector2(0.5f, 1f);
        capRect.anchoredPosition = new Vector2(0f, -6f);
        capRect.sizeDelta = new Vector2(-64f, 34f);

        GameObject btnRowObj = new GameObject("ControlsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        btnRowObj.layer = rootObj.layer;
        RectTransform btnRow = btnRowObj.GetComponent<RectTransform>();
        btnRow.SetParent(bottomBar, false);
        btnRow.anchorMin = new Vector2(0.5f, 0.5f);
        btnRow.anchorMax = new Vector2(0.5f, 0.5f);
        btnRow.pivot = new Vector2(0.5f, 0.5f);
        btnRow.anchoredPosition = new Vector2(0f, 2f);
        btnRow.sizeDelta = new Vector2(760f, 66f);

        HorizontalLayoutGroup rowLayout = btnRowObj.GetComponent<HorizontalLayoutGroup>();
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.spacing = 14f;
        rowLayout.childControlWidth = false;
        rowLayout.childControlHeight = false;
        rowLayout.childForceExpandWidth = false;
        rowLayout.childForceExpandHeight = false;

        Button prevBtn = CreateToolbarButton("PrevButton", btnRow, "<", 32f, ButtonBgColor, new Vector2(72f, 58f), () => SwitchMedia(-1));
        prevButtonObj = prevBtn.gameObject;

        CreateToolbarButton("ZoomOutButton", btnRow, "-", 36f, ButtonBgColor, new Vector2(78f, 58f), () => StepZoom(-0.25f));
        Button resetBtn = CreateToolbarButton("ResetZoomButton", btnRow, "100%", 26f, ButtonBgColor, new Vector2(132f, 58f), ResetView);
        zoomText = resetBtn.GetComponentInChildren<TextMeshProUGUI>();
        CreateToolbarButton("ZoomInButton", btnRow, "+", 36f, ButtonBgColor, new Vector2(78f, 58f), () => StepZoom(0.25f));

        Button nextBtn = CreateToolbarButton("NextButton", btnRow, ">", 32f, ButtonBgColor, new Vector2(72f, 58f), () => SwitchMedia(1));
        nextButtonObj = nextBtn.gameObject;

        hintText = CreateLabel("HintText", bottomBar, string.Empty, 20f, TextMuted, TextAlignmentOptions.Center);
        RectTransform hintRect = hintText.rectTransform;
        hintRect.anchorMin = new Vector2(0f, 0f);
        hintRect.anchorMax = new Vector2(1f, 0f);
        hintRect.pivot = new Vector2(0.5f, 0f);
        hintRect.anchoredPosition = new Vector2(0f, 8f);
        hintRect.sizeDelta = new Vector2(-48f, 30f);

        overlayRect.gameObject.SetActive(false);
    }

    private TextMeshProUGUI CreateLabel(
        string name,
        Transform parent,
        string content,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (uiFont != null)
        {
            tmp.font = uiFont;
            if (uiFontMaterial != null)
                tmp.fontSharedMaterial = uiFontMaterial;
        }
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Ellipsis;
        tmp.raycastTarget = false;
        return tmp;
    }

    private Button CreateToolbarButton(
        string name,
        Transform parent,
        string label,
        float fontSize,
        Color bgColor,
        Vector2 size,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = size;

        Image bg = go.GetComponent<Image>();
        bg.color = bgColor;
        bg.raycastTarget = true;

        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        btn.onClick.AddListener(onClick);

        TextMeshProUGUI tmp = CreateLabel("Label", rect, label, fontSize, TextLight, TextAlignmentOptions.Center);
        StretchFull(tmp.rectTransform);
        return btn;
    }

    private static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private sealed class StagePointerHandler : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private System.Action<PointerEventData> onDown;
        private System.Action<PointerEventData> onDrag;
        private System.Action<PointerEventData> onUp;

        public void Bind(
            System.Action<PointerEventData> down,
            System.Action<PointerEventData> drag,
            System.Action<PointerEventData> up)
        {
            onDown = down;
            onDrag = drag;
            onUp = up;
        }

        public void OnPointerDown(PointerEventData eventData) => onDown?.Invoke(eventData);
        public void OnDrag(PointerEventData eventData) => onDrag?.Invoke(eventData);
        public void OnPointerUp(PointerEventData eventData) => onUp?.Invoke(eventData);
    }
}
