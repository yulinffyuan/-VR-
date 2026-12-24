using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.InputSystem;
using TMPro;

public enum DefectMediaType
{
    Image,
    Video
}

public enum DefectMediaAlignment
{
    Center = 0,
    Left = 1,
    Right = 2
}

[System.Serializable]
public class DefectMediaItem
{
    [Tooltip("媒體類型（若只拖入圖片或影片其中一項，程式也會自動辨識）")]
    public DefectMediaType type = DefectMediaType.Image;
    public Sprite image;
    public VideoClip video;
    [Tooltip("選填（WebGL 專用覆蓋）：StreamingAssets 內的相對路徑（如 Videos/demo.mp4）或完整網址；留空時會自動對應上方 Video 檔")]
    public string webGLVideoUrl;
    [Tooltip("選填：顯示在此圖片或影片下方的簡短圖說")]
    public string caption;

    [Header("個別尺寸設定（0 = 沿用浮動視窗預設）")]
    [Tooltip("此圖片／影片的寬度比例（0 = 沿用浮動視窗預設；0.1 ~ 1.0 = 佔浮窗內容寬度的比例，會自動維持原長寬比）")]
    [Range(0f, 1f)]
    public float widthScale = 0f;
    [Tooltip("單獨覆蓋此項目的最大顯示高度上限（像素；0 = 沿用浮動視窗預設，調大可放大顯示）")]
    [Min(0f)]
    public float maxHeight = 0f;
    [Tooltip("進階：直接指定像素寬高（任一邊填 0 則依原長寬比自動計算；若寬度超過浮窗會自動等比縮小避免超出視窗）")]
    public Vector2 fixedSize = Vector2.zero;
}

[System.Serializable]
public class DefectInfoData
{
    public string title;
    public string subtitle;

    [Header("多媒體展示清單（可按 + 新增多張圖片或影片）")]
    public List<DefectMediaItem> mediaItems = new List<DefectMediaItem>();

    [HideInInspector] public Sprite previewImage;
    [HideInInspector] public VideoClip previewVideo;

    [Header("區塊小標題與內文（內文行首加 '## ' 可建立段落小標題）")]
    public string descriptionHeading = "▎ 生理與知覺機制";
    [TextArea(3, 8)] public string description;

    public string tipsHeading = "▎ 體驗觀察重點";
    [TextArea(2, 5)] public string experienceTips;
}

[RequireComponent(typeof(CanvasGroup))]
public class DefectInfoPanel : MonoBehaviour
{
    private class MediaSlotInstance
    {
        public GameObject rootObj;
        public LayoutElement layoutElement;
        public RectTransform mediaFrameRect;
        public Image imageView;
        public AspectRatioFitter imageFitter;
        public RawImage videoView;
        public AspectRatioFitter videoFitter;
        public VideoPlayer videoPlayer;
        public AudioSource audioSource;
        public RenderTexture renderTexture;
        public TextMeshProUGUI captionText;
        public RectTransform zoomBadgeRect;
        public TextMeshProUGUI zoomBadgeText;
        public MediaSlotClickHandler clickHandler;
        public DefectMediaItem currentItem;
        public bool isVideo;
        public float aspectRatio = 16f / 9f;
        public int mediaIndex = -1;
        public int playbackGeneration;
        public bool mutedByAutoplayPolicy;
        public Coroutine autoplayWatchdog;
    }

    [System.Serializable]
    private class WebGLVideoManifestEntry
    {
        public string clipName;
        public string assetPath;
        public string relativePath;
    }

    [System.Serializable]
    private class WebGLVideoManifest
    {
        public List<WebGLVideoManifestEntry> entries = new List<WebGLVideoManifestEntry>();
    }

    private static Dictionary<string, string> webGLVideoMap;
    private static bool hasBrowserUserGesture;

    private sealed class MediaSlotClickHandler : MonoBehaviour, IPointerClickHandler
    {
        private System.Action<int> onClicked;
        private int mediaIndex;

        public void Bind(int index, System.Action<int> callback)
        {
            mediaIndex = index;
            onClicked = callback;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging) return;
            if (Vector2.Distance(eventData.pressPosition, eventData.position) > 18f) return;
            onClicked?.Invoke(mediaIndex);
        }
    }

    [Header("UI 文字參考")]
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI subtitleText;
    public TextMeshProUGUI descriptionText;
    public TextMeshProUGUI tipsText;

    [Header("模式選單外觀")]
    [SerializeField] private RectTransform selectionArrow;
    [SerializeField] private Color focusBackground = new Color32(144, 227, 215, 255);
    [SerializeField] private Color focusText = new Color32(16, 41, 59, 255);
    [SerializeField] private bool formatBilingualTitle;
    [SerializeField] private Color englishTitleColor = new Color32(135, 84, 56, 255);
    [SerializeField] private Button closeButton;

    private Image focusedImage;
    private TextMeshProUGUI focusedLabel;
    private Color originalBackground;
    private Color originalText;

    [Header("多媒體展示設定")]
    [Tooltip("若有舊版單一 MediaContainer 可拖入，啟動時會自動隱藏改由多媒體清單接管")]
    public GameObject legacyMediaContainer;
    [Tooltip("單張圖片／影片的預設最大顯示高度上限（像素）")]
    [Min(40f)]
    public float maxMediaHeight = 360f;
    [Tooltip("影片專用的預設最大高度上限（像素；0 = 跟隨上方的 Max Media Height）")]
    [Min(0f)]
    public float defaultVideoMaxHeight = 0f;
    [Tooltip("圖片／影片的預設寬度比例（相對於浮窗內容寬度，0.2 ~ 1.0）")]
    [Range(0.2f, 1f)]
    public float defaultMediaWidthScale = 1f;
    [Tooltip("當圖片／影片寬度小於浮窗時的水平對齊方式")]
    public DefectMediaAlignment mediaAlignment = DefectMediaAlignment.Center;
    [Tooltip("左右內距總和 (例如 Left 20 + Right 20 = 40)，用於計算精準長寬比")]
    public float horizontalPadding = 40f;
    [Tooltip("浮動視窗影片播放音量（0 = 靜音，1 = 原音量）")]
    [Range(0f, 1f)]
    public float videoVolume = 1f;
    public float captionFontSize = 22f;
    public Color captionColor = new Color(0.82f, 0.85f, 0.9f, 1f);

    [Header("小標題樣式設定")]
    public Color sectionHeadingColor = new Color(1f, 0.82f, 0.4f);
    public Color inlineHeadingColor = new Color(0.55f, 0.85f, 1f);

    [Header("框內文字滾動參考")]
    public ScrollRect textScrollRect;

    [Header("智慧寬高與邊距設定")]
    public float preferredWidth = 420f;
    public float minSideWidth = 150f;
    public float maxHeight = 450f;
    public float outerVerticalPadding = 40f;
    public float buttonSpacing = 16f;
    public float screenMargin = 20f;

    [Header("文本滾動速度（像素）")]
    public float mouseWheelPixels = 80f;
    public float rightStickPixelsPerSec = 420f;
    [Tooltip("捲動阻尼平滑速度，數值越大跟手越快")]
    public float scrollSmoothSpeed = 18f;

    [Header("動畫設定")]
    public float fadeDuration = 0.15f;

    private CanvasGroup canvasGroup;
    private RectTransform rectTransform;
    private RectTransform parentRect;
    private Coroutine animCoroutine;
    private readonly Vector3[] btnWorldCorners = new Vector3[4];
    private readonly List<MediaSlotInstance> mediaPool = new List<MediaSlotInstance>();
    private readonly List<DefectMediaLightbox.MediaEntry> activeMediaEntries = new List<DefectMediaLightbox.MediaEntry>();
    private DefectMediaLightbox mediaLightbox;
    private DefectInfoData currentInfoData;
    private RectTransform currentTargetButton;
    private float currentFinalWidth;
    private float currentContentWidth;
    private float currentClampedMaxHeight;
    private bool pendingMediaLayoutRefresh;

    // 直接以局部像素控制捲動位置（0 = 最頂端，maxScrollY = 最底端），徹底避開 WorldSpace 畫布下 ScrollRect 的浮點數回彈問題
    private float targetScrollY = 0f;
    private float currentScrollY = 0f;
    private bool isManualScrolling = false;

    void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        rectTransform = GetComponent<RectTransform>();
        parentRect = rectTransform.parent as RectTransform;

        if (textScrollRect == null)
            textScrollRect = GetComponentInChildren<ScrollRect>(true);

        if (textScrollRect != null)
        {
            textScrollRect.movementType = ScrollRect.MovementType.Clamped;
            textScrollRect.inertia = false;
        }

        ContentSizeFitter selfFitter = GetComponent<ContentSizeFitter>();
        if (selfFitter != null) selfFitter.enabled = false;

        if (legacyMediaContainer != null)
            legacyMediaContainer.SetActive(false);

        rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);

        ForceWrap(titleText);
        ForceWrap(subtitleText);
        ForceWrap(descriptionText);
        ForceWrap(tipsText);

        if (closeButton != null) closeButton.onClick.AddListener(HideInfo);
        if (formatBilingualTitle && titleText != null) titleText.textWrappingMode = TextWrappingModes.NoWrap;

        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;
    }

    void OnDisable()
    {
        StopAllMediaVideos();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying && currentInfoData != null)
        {
            pendingMediaLayoutRefresh = true;
        }
    }
#endif

    public void RequestMediaLayoutRefresh(DefectInfoData sourceData = null)
    {
        if (currentInfoData == null) return;
        if (sourceData != null && !ReferenceEquals(sourceData, currentInfoData)) return;
        pendingMediaLayoutRefresh = true;
    }

    void OnDestroy()
    {
        if (closeButton != null) closeButton.onClick.RemoveListener(HideInfo);

        for (int i = 0; i < mediaPool.Count; i++)
        {
            if (mediaPool[i].renderTexture != null)
            {
                mediaPool[i].renderTexture.Release();
                Destroy(mediaPool[i].renderTexture);
            }
        }
    }

    void Update()
    {
        TrackBrowserUserGesture();

        if (pendingMediaLayoutRefresh)
        {
            pendingMediaLayoutRefresh = false;
            RefreshActiveMediaLayout();
        }

        // 放大檢視燈箱開啟中（或本幀剛關閉）時，暫停底層浮窗的 Esc 關閉與捲動操作
        if (mediaLightbox != null && (mediaLightbox.IsOpen || mediaLightbox.LastClosedFrame == Time.frameCount))
            return;

        if (closeButton != null && canvasGroup.alpha > 0f && Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
            HideInfo();

        if (canvasGroup.alpha >= 0.1f && activeMediaEntries.Count > 0)
        {
            bool openWithGamepad = Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame;
            bool openWithKey = Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
            if (openWithGamepad || openWithKey)
            {
                OpenMediaLightbox(0);
                return;
            }
        }

        if (canvasGroup.alpha < 0.1f || textScrollRect == null) return;

        RectTransform content = textScrollRect.content;
        RectTransform viewport = textScrollRect.viewport != null
            ? textScrollRect.viewport
            : textScrollRect.GetComponent<RectTransform>();

        if (content == null || viewport == null) return;

        float contentHeight = content.rect.height;
        float viewportHeight = viewport.rect.height;

        // 若 WorldSpace 畫布剛切換完成導致高度尚未更新，主動重建一次佈局
        if (contentHeight <= 1f || viewportHeight <= 1f)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            contentHeight = content.rect.height;
            viewportHeight = viewport.rect.height;
        }

        float maxScrollY = Mathf.Max(0f, contentHeight - viewportHeight);
        if (maxScrollY <= 1f)
        {
            targetScrollY = 0f;
            currentScrollY = 0f;
            isManualScrolling = false;
            return;
        }

        float scrollDeltaPixels = 0f;

        // 1. 滑鼠滾輪（向下滾動 wheelY < 0 -> 增加 targetScrollY 往下看）
        if (Mouse.current != null)
        {
            float wheelY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(wheelY) > 0.01f)
            {
                scrollDeltaPixels -= Mathf.Sign(wheelY) * mouseWheelPixels;
            }
        }

        // 2. 手把右蘑菇頭（往下推 stickY < 0 -> 增加 targetScrollY 往下看）
        if (Gamepad.current != null)
        {
            float stickY = Gamepad.current.rightStick.ReadValue().y;
            if (Mathf.Abs(stickY) > 0.12f)
            {
                float normalizedStick = (Mathf.Abs(stickY) - 0.12f) / 0.88f;
                scrollDeltaPixels -= Mathf.Sign(stickY) * normalizedStick * rightStickPixelsPerSec * Time.unscaledDeltaTime;
            }
        }

        // 3. 除錯模式鍵盤輔助（PageUp / PageDown 可測試長文捲動）
        bool allowDebugKeys = PlayerPrefs.GetInt("DebugMode", 0) == 1;
#if UNITY_EDITOR
        allowDebugKeys = true;
#endif
        if (allowDebugKeys && Keyboard.current != null)
        {
            if (Keyboard.current.pageDownKey.isPressed)
                scrollDeltaPixels += rightStickPixelsPerSec * Time.unscaledDeltaTime;
            if (Keyboard.current.pageUpKey.isPressed)
                scrollDeltaPixels -= rightStickPixelsPerSec * Time.unscaledDeltaTime;
        }

        if (Mathf.Abs(scrollDeltaPixels) > 0.001f)
        {
            isManualScrolling = true;
            targetScrollY = Mathf.Clamp(targetScrollY + scrollDeltaPixels, 0f, maxScrollY);
        }
        else if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            // 若玩家在平面模式下直接用滑鼠拖曳捲動條，同步追蹤目前位置
            isManualScrolling = false;
            currentScrollY = Mathf.Clamp(content.anchoredPosition.y, 0f, maxScrollY);
            targetScrollY = currentScrollY;
        }

        if (isManualScrolling)
        {
            targetScrollY = Mathf.Clamp(targetScrollY, 0f, maxScrollY);
            float t = 1f - Mathf.Exp(-scrollSmoothSpeed * Time.unscaledDeltaTime);
            currentScrollY = Mathf.Lerp(currentScrollY, targetScrollY, t);
        }
    }

    void LateUpdate()
    {
        // 在 ScrollRect.LateUpdate() 之後強制寫入局部像素座標，防止 VR WorldSpace 畫布下發生邊界回彈
        if (canvasGroup.alpha >= 0.1f && isManualScrolling && textScrollRect != null && textScrollRect.content != null)
        {
            textScrollRect.StopMovement();
            Vector2 pos = textScrollRect.content.anchoredPosition;
            pos.y = currentScrollY;
            textScrollRect.content.anchoredPosition = pos;
        }
    }

    private void ForceWrap(TextMeshProUGUI tmp)
    {
        if (tmp == null) return;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.richText = true;
    }

    // 共用同一支箭頭，讓選取提示跟隨浮窗的來源，無須更動 Button 的選取或點擊事件。
    private void HighlightSource(RectTransform target)
    {
        if (selectionArrow == null || (focusedImage != null && focusedImage.transform == target)) return;
        if (focusedImage != null) focusedImage.color = originalBackground;
        if (focusedLabel != null) focusedLabel.color = originalText;

        focusedImage = target.GetComponent<Image>();
        focusedLabel = target.GetComponentInChildren<TextMeshProUGUI>();
        if (focusedImage != null)
        {
            originalBackground = focusedImage.color;
            focusedImage.color = focusBackground;
        }
        if (focusedLabel != null)
        {
            originalText = focusedLabel.color;
            focusedLabel.color = focusText;
        }
        selectionArrow.SetParent(target, false);
        selectionArrow.gameObject.SetActive(true);
    }

    private string FormatTitle(string title)
    {
        if (!formatBilingualTitle || string.IsNullOrEmpty(title)) return title;
        int split = title.LastIndexOf(" (", System.StringComparison.Ordinal);
        if (split <= 0 || !title.EndsWith(")")) return title;

        string english = title.Substring(split + 2, title.Length - split - 3);
        string hex = ColorUtility.ToHtmlStringRGB(englishTitleColor);
        return $"<b>{title.Substring(0, split)}</b>  <size=70%><i><color=#{hex}>{english}</color></i></size>";
    }

    private void HideInfo()
    {
        if (mediaLightbox != null && mediaLightbox.IsOpen)
            mediaLightbox.Close();
        StopAllMediaVideos();
        currentInfoData = null;
        currentTargetButton = null;
        pendingMediaLayoutRefresh = false;
        if (animCoroutine != null) StopCoroutine(animCoroutine);
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;
    }

    private void StopAllMediaVideos()
    {
        for (int i = 0; i < mediaPool.Count; i++)
        {
            MediaSlotInstance slot = mediaPool[i];
            slot.playbackGeneration++;
            slot.mutedByAutoplayPolicy = false;
            if (slot.autoplayWatchdog != null)
            {
                StopCoroutine(slot.autoplayWatchdog);
                slot.autoplayWatchdog = null;
            }
            if (slot.videoPlayer != null && (slot.videoPlayer.isPlaying || slot.videoPlayer.isPrepared))
                slot.videoPlayer.Stop();
            if (slot.audioSource != null && slot.audioSource.isPlaying)
                slot.audioSource.Stop();
        }
    }

    private static void ClearRenderTexture(RenderTexture rt)
    {
        if (rt == null) return;
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = prev;
    }

    private static void EnsureWebGLVideoMapLoaded()
    {
        if (webGLVideoMap != null) return;
        webGLVideoMap = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);

        TextAsset manifestAsset = Resources.Load<TextAsset>("WebGLVideoManifest");
        if (manifestAsset == null || string.IsNullOrWhiteSpace(manifestAsset.text)) return;

        WebGLVideoManifest manifest = JsonUtility.FromJson<WebGLVideoManifest>(manifestAsset.text);
        if (manifest == null || manifest.entries == null) return;

        for (int i = 0; i < manifest.entries.Count; i++)
        {
            var entry = manifest.entries[i];
            if (entry != null && !string.IsNullOrWhiteSpace(entry.clipName) && !string.IsNullOrWhiteSpace(entry.relativePath))
            {
                webGLVideoMap[entry.clipName] = entry.relativePath;
            }
        }
    }

    private static string CombineStreamingAssetsUrl(string relativePath)
    {
        string normalized = relativePath.Replace('\\', '/').TrimStart('/');
        string[] segments = normalized.Split('/');
        for (int i = 0; i < segments.Length; i++)
            segments[i] = System.Uri.EscapeDataString(segments[i]);

        string encodedRelative = string.Join("/", segments);
        string baseUrl = Application.streamingAssetsPath.Replace('\\', '/').TrimEnd('/');
        return $"{baseUrl}/{encodedRelative}";
    }

    private static string ResolveWebGLVideoUrl(DefectMediaItem item)
    {
        if (item == null) return null;

        if (!string.IsNullOrWhiteSpace(item.webGLVideoUrl))
        {
            string raw = item.webGLVideoUrl.Trim();
            if (raw.StartsWith("http://", System.StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("https://", System.StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("blob:", System.StringComparison.OrdinalIgnoreCase) ||
                raw.StartsWith("data:", System.StringComparison.OrdinalIgnoreCase))
            {
                return raw;
            }
            return CombineStreamingAssetsUrl(raw);
        }

        if (item.video == null) return null;

        EnsureWebGLVideoMapLoaded();
        if (webGLVideoMap != null && webGLVideoMap.TryGetValue(item.video.name, out string mappedRelative))
        {
            return CombineStreamingAssetsUrl(mappedRelative);
        }

        return CombineStreamingAssetsUrl($"Videos/{item.video.name}.mp4");
    }

    private void TrackBrowserUserGesture()
    {
        bool pressed =
            (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) ||
            (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) ||
            (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) ||
            (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.buttonNorth.wasPressedThisFrame || Gamepad.current.buttonEast.wasPressedThisFrame || Gamepad.current.buttonWest.wasPressedThisFrame));

        if (!pressed) return;

        hasBrowserUserGesture = true;
        TryUnmuteAutoplayMutedVideos();
    }

    private void TryUnmuteAutoplayMutedVideos()
    {
        float vol = Mathf.Clamp01(videoVolume);
        for (int i = 0; i < mediaPool.Count; i++)
        {
            MediaSlotInstance slot = mediaPool[i];
            if (!slot.mutedByAutoplayPolicy || slot.videoPlayer == null || !slot.rootObj.activeInHierarchy)
                continue;

            slot.mutedByAutoplayPolicy = false;
            if (slot.videoPlayer.audioOutputMode == VideoAudioOutputMode.Direct && slot.videoPlayer.isPrepared)
            {
                slot.videoPlayer.SetDirectAudioMute(0, false);
                slot.videoPlayer.SetDirectAudioVolume(0, vol);
            }
        }
    }

    private void OnSlotVideoPrepared(MediaSlotInstance slot, VideoPlayer vp)
    {
        if (slot == null || vp == null || !slot.rootObj.activeInHierarchy) return;

        if (vp.width > 0 && vp.height > 0)
        {
            float preparedAspect = Mathf.Max(0.2f, (float)vp.width / vp.height);
            bool aspectChanged = Mathf.Abs(slot.aspectRatio - preparedAspect) > 0.01f;
            slot.aspectRatio = preparedAspect;

            if (slot.videoFitter != null)
                slot.videoFitter.aspectRatio = preparedAspect;

            if (slot.mediaIndex >= 0 && slot.mediaIndex < activeMediaEntries.Count)
            {
                DefectMediaLightbox.MediaEntry entry = activeMediaEntries[slot.mediaIndex];
                entry.aspectRatio = preparedAspect;
                activeMediaEntries[slot.mediaIndex] = entry;
            }

            if (aspectChanged && currentContentWidth > 1f)
            {
                pendingMediaLayoutRefresh = true;
            }
        }

        if (slot.videoView != null && slot.renderTexture != null)
            slot.videoView.texture = slot.renderTexture;

        if (vp.audioOutputMode == VideoAudioOutputMode.Direct)
        {
            vp.SetDirectAudioMute(0, slot.mutedByAutoplayPolicy);
            vp.SetDirectAudioVolume(0, Mathf.Clamp01(videoVolume));
        }

        vp.Play();

#if UNITY_WEBGL && !UNITY_EDITOR
        if (!slot.mutedByAutoplayPolicy)
        {
            if (slot.autoplayWatchdog != null)
                StopCoroutine(slot.autoplayWatchdog);
            slot.autoplayWatchdog = StartCoroutine(WebGLAutoplayFallback(slot, slot.playbackGeneration));
        }
#endif
    }

    private void OnSlotVideoError(MediaSlotInstance slot, VideoPlayer vp, string message)
    {
        Debug.LogWarning($"[DefectInfoPanel] 影片載入或播放失敗 ({vp?.url}): {message}");
    }

    private IEnumerator WebGLAutoplayFallback(MediaSlotInstance slot, int generation)
    {
        yield return new WaitForSecondsRealtime(0.55f);

        if (slot == null || slot.playbackGeneration != generation || !slot.rootObj.activeInHierarchy || slot.videoPlayer == null)
            yield break;

        VideoPlayer vp = slot.videoPlayer;
        if (!vp.isPlaying || (vp.frame <= 0 && vp.time <= 0.01))
        {
            // 瀏覽器擋下未互動前的有聲自動播放時，自動改以靜音啟動讓畫面正常顯示，並在下次點擊時恢復聲音
            slot.mutedByAutoplayPolicy = true;
            vp.SetDirectAudioMute(0, true);
            vp.Play();
        }
        slot.autoplayWatchdog = null;
    }

    private void ConfigureAndPlayVideo(MediaSlotInstance slot, DefectMediaItem item)
    {
        VideoPlayer vp = slot.videoPlayer;
        slot.playbackGeneration++;
        slot.mutedByAutoplayPolicy = false;
        if (slot.autoplayWatchdog != null)
        {
            StopCoroutine(slot.autoplayWatchdog);
            slot.autoplayWatchdog = null;
        }

        vp.Stop();
        if (slot.audioSource != null)
            slot.audioSource.Stop();

        ClearRenderTexture(slot.renderTexture);
        vp.targetTexture = slot.renderTexture;
        slot.videoView.texture = slot.renderTexture;

        float vol = Mathf.Clamp01(videoVolume);

#if UNITY_WEBGL && !UNITY_EDITOR
        string webUrl = ResolveWebGLVideoUrl(item);
        if (string.IsNullOrEmpty(webUrl))
        {
            Debug.LogWarning("[DefectInfoPanel] WebGL 找不到對應的 StreamingAssets 影片網址，請確認已執行 Tools/Sync WebGL Videos 或重新建置 WebGL。");
            return;
        }

        vp.clip = null;
        vp.source = VideoSource.Url;
        vp.url = webUrl;
        vp.audioOutputMode = VideoAudioOutputMode.Direct;
        vp.controlledAudioTrackCount = 1;
        vp.EnableAudioTrack(0, true);

        bool startMuted = !hasBrowserUserGesture;
        slot.mutedByAutoplayPolicy = startMuted;
        vp.Prepare();
#else
        if (item.video != null)
        {
            vp.source = VideoSource.VideoClip;
            vp.clip = item.video;

            bool hasAudio = item.video.audioTrackCount > 0;
            if (hasAudio && slot.audioSource != null)
            {
                vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
                vp.EnableAudioTrack(0, true);
                vp.SetTargetAudioSource(0, slot.audioSource);
                slot.audioSource.mute = false;
                slot.audioSource.volume = vol;
            }
            else
            {
                vp.audioOutputMode = VideoAudioOutputMode.None;
            }

            vp.Play();
        }
        else if (!string.IsNullOrWhiteSpace(item.webGLVideoUrl))
        {
            vp.clip = null;
            vp.source = VideoSource.Url;
            vp.url = ResolveWebGLVideoUrl(item);
            if (slot.audioSource != null)
            {
                vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
                vp.controlledAudioTrackCount = 1;
                vp.EnableAudioTrack(0, true);
                vp.SetTargetAudioSource(0, slot.audioSource);
                slot.audioSource.mute = false;
                slot.audioSource.volume = vol;
            }
            else
            {
                vp.audioOutputMode = VideoAudioOutputMode.Direct;
            }
            vp.Prepare();
        }
#endif
    }

    private void OpenMediaLightbox(int mediaIndex)
    {
        if (activeMediaEntries.Count == 0 || canvasGroup.alpha < 0.1f) return;
        if (parentRect == null) parentRect = rectTransform.parent as RectTransform;
        if (parentRect == null) return;

        if (mediaLightbox == null)
        {
            mediaLightbox = GetComponent<DefectMediaLightbox>();
            if (mediaLightbox == null)
                mediaLightbox = gameObject.AddComponent<DefectMediaLightbox>();

            TMP_FontAsset font = descriptionText != null ? descriptionText.font : (titleText != null ? titleText.font : null);
            Material fontMat = descriptionText != null ? descriptionText.fontSharedMaterial : (titleText != null ? titleText.fontSharedMaterial : null);
            mediaLightbox.Initialize(parentRect, font, fontMat);
        }

        mediaLightbox.Open(activeMediaEntries, mediaIndex);
    }

    public void ShowInfo(DefectInfoData data, RectTransform targetButton)
    {
        if (data == null || targetButton == null) return;
        if (mediaLightbox != null && mediaLightbox.IsOpen)
            mediaLightbox.Close();
        if (parentRect == null) parentRect = rectTransform.parent as RectTransform;
        if (parentRect == null) return;

        // 1. 填入標題與格式化小標題內文
        HighlightSource(targetButton);
        if (titleText != null) titleText.text = FormatTitle(data.title);
        if (subtitleText != null) subtitleText.text = data.subtitle;
        if (descriptionText != null) descriptionText.text = FormatRichSection(data.descriptionHeading, data.description);
        if (tipsText != null) tipsText.text = FormatRichSection(data.tipsHeading, data.experienceTips);

        // 2. 取得按鈕四邊座標（相對於主 Canvas 的局部座標，平面與 VR WorldSpace 皆通用）
        targetButton.GetWorldCorners(btnWorldCorners);
        float btnMinX = float.MaxValue, btnMaxX = float.MinValue;
        float btnMinY = float.MaxValue, btnMaxY = float.MinValue;

        for (int i = 0; i < 4; i++)
        {
            Vector3 lp = parentRect.InverseTransformPoint(btnWorldCorners[i]);
            if (lp.x < btnMinX) btnMinX = lp.x;
            if (lp.x > btnMaxX) btnMaxX = lp.x;
            if (lp.y < btnMinY) btnMinY = lp.y;
            if (lp.y > btnMaxY) btnMaxY = lp.y;
        }

        Rect bounds = parentRect.rect;
        float minX = bounds.xMin + screenMargin;
        float maxX = bounds.xMax - screenMargin;
        float minY = bounds.yMin + screenMargin;
        float maxY = bounds.yMax - screenMargin;

        float spaceToMaxX = maxX - (btnMaxX + buttonSpacing);
        float spaceToMinX = (btnMinX - buttonSpacing) - minX;

        bool placeTowardMaxX = spaceToMaxX >= spaceToMinX;
        float availableW = placeTowardMaxX ? spaceToMaxX : spaceToMinX;

        float finalWidth = Mathf.Clamp(availableW, minSideWidth, preferredWidth);
        if (availableW < minSideWidth) finalWidth = Mathf.Max(80f, availableW);

        // 3. 依當前寬度建立並更新所有多媒體項目
        currentInfoData = data;
        currentTargetButton = targetButton;
        currentFinalWidth = finalWidth;
        currentContentWidth = Mathf.Max(80f, finalWidth - horizontalPadding);
        UpdateMultipleMediaDisplays(data, currentContentWidth);

        // 4. 計算並限制外框總高度
        float maxScreenHeight = Mathf.Max(150f, maxY - minY);
        float clampedMaxH = Mathf.Min(maxHeight, maxScreenHeight);
        currentClampedMaxHeight = clampedMaxH;
        float finalHeight = ApplyWidthAndGetClampedHeight(finalWidth, clampedMaxH);

        float targetX = placeTowardMaxX
            ? btnMaxX + buttonSpacing + finalWidth * 0.5f
            : btnMinX - buttonSpacing - finalWidth * 0.5f;

        float btnCenterY = (btnMinY + btnMaxY) * 0.5f;
        float halfH = finalHeight * 0.5f;
        float targetY = (minY + halfH <= maxY - halfH)
            ? Mathf.Clamp(btnCenterY, minY + halfH, maxY - halfH)
            : (minY + maxY) * 0.5f;

        rectTransform.localPosition = new Vector3(targetX, targetY, -2f);

        // 重置捲動狀態回最頂端
        targetScrollY = 0f;
        currentScrollY = 0f;
        isManualScrolling = true;

        if (textScrollRect != null && textScrollRect.content != null)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(textScrollRect.content);
            textScrollRect.StopMovement();
            textScrollRect.content.anchoredPosition = new Vector2(textScrollRect.content.anchoredPosition.x, 0f);
            textScrollRect.verticalNormalizedPosition = 1f;
        }

        // 選單中僅關閉按鈕與可點擊媒體接收點擊，避免文字與裝飾擋住原本的選項。
        bool allowPanelInteraction = closeButton != null || activeMediaEntries.Count > 0;
        canvasGroup.blocksRaycasts = allowPanelInteraction;
        canvasGroup.interactable = allowPanelInteraction;
        if (animCoroutine != null) StopCoroutine(animCoroutine);
        animCoroutine = StartCoroutine(FadeIn());
        StartCoroutine(ResetScrollTopNextFrame());
    }

    private void UpdateMultipleMediaDisplays(DefectInfoData data, float contentWidth)
    {
        activeMediaEntries.Clear();
        StopAllMediaVideos();

        for (int i = 0; i < mediaPool.Count; i++)
        {
            mediaPool[i].rootObj.SetActive(false);
        }

        if (textScrollRect == null || textScrollRect.content == null) return;

        List<DefectMediaItem> validItems = new List<DefectMediaItem>();
        if (data.mediaItems != null && data.mediaItems.Count > 0)
        {
            for (int i = 0; i < data.mediaItems.Count; i++)
            {
                var item = data.mediaItems[i];
                if (item != null && (item.image != null || item.video != null || !string.IsNullOrWhiteSpace(item.webGLVideoUrl)))
                    validItems.Add(item);
            }
        }
        else if (data.previewVideo != null || data.previewImage != null)
        {
            validItems.Add(new DefectMediaItem
            {
                type = data.previewVideo != null ? DefectMediaType.Video : DefectMediaType.Image,
                image = data.previewImage,
                video = data.previewVideo
            });
        }

        if (validItems.Count == 0) return;

        float safeWidth = Mathf.Max(80f, contentWidth);

        for (int i = 0; i < validItems.Count; i++)
        {
            DefectMediaItem item = validItems[i];
            MediaSlotInstance slot = GetOrCreateMediaSlot(i, textScrollRect.content);

            slot.rootObj.SetActive(true);
            slot.rootObj.transform.SetSiblingIndex(i);

            bool hasVideoSource = item.video != null || !string.IsNullOrWhiteSpace(item.webGLVideoUrl);
            bool useVideo = (item.type == DefectMediaType.Video && hasVideoSource)
                            || (hasVideoSource && item.image == null);

            float aspect = 16f / 9f;

            if (useVideo)
            {
                slot.imageView.gameObject.SetActive(false);
                slot.videoView.gameObject.SetActive(true);

                int vidW = (item.video != null && item.video.width > 0) ? (int)item.video.width : 1280;
                int vidH = (item.video != null && item.video.height > 0) ? (int)item.video.height : 720;
                aspect = Mathf.Max(0.2f, (float)vidW / vidH);

                if (slot.renderTexture == null || slot.renderTexture.width != vidW || slot.renderTexture.height != vidH)
                {
                    if (slot.renderTexture != null)
                    {
                        slot.renderTexture.Release();
                        Destroy(slot.renderTexture);
                    }
                    slot.renderTexture = new RenderTexture(vidW, vidH, 0, RenderTextureFormat.ARGB32);
                    slot.renderTexture.Create();
                }

                slot.videoFitter.aspectRatio = aspect;
                ConfigureAndPlayVideo(slot, item);
            }
            else
            {
                slot.videoView.gameObject.SetActive(false);
                slot.imageView.gameObject.SetActive(true);
                slot.imageView.sprite = item.image;
                slot.imageView.preserveAspect = true;

                if (item.image.rect.height > 0f)
                    aspect = Mathf.Max(0.2f, item.image.rect.width / item.image.rect.height);

                slot.imageFitter.aspectRatio = aspect;
            }

            slot.currentItem = item;
            slot.isVideo = useVideo;
            slot.aspectRatio = aspect;
            slot.mediaIndex = i;

            ApplySlotLayout(slot, safeWidth);

            if (slot.zoomBadgeText != null)
            {
                bool useGamepadHint = Gamepad.current != null && PlayerPrefs.GetInt("TouchEnabled", 0) == 0 && !Application.isMobilePlatform;
                slot.zoomBadgeText.text = useGamepadHint ? "點擊 / Y 放大" : "點擊放大";
            }

            if (slot.clickHandler != null)
                slot.clickHandler.Bind(i, OpenMediaLightbox);

            activeMediaEntries.Add(new DefectMediaLightbox.MediaEntry
            {
                isVideo = useVideo,
                sprite = useVideo ? null : item.image,
                videoTexture = useVideo ? slot.renderTexture : null,
                aspectRatio = aspect,
                caption = item.caption
            });
        }
    }

    private Vector2 CalculateMediaDisplaySize(DefectMediaItem item, bool useVideo, float aspect, float safeContentWidth)
    {
        float safeAspect = Mathf.Max(0.2f, aspect);
        float panelScale = defaultMediaWidthScale > 0.01f ? Mathf.Clamp(defaultMediaWidthScale, 0.1f, 1f) : 1f;
        float panelMaxH = Mathf.Max(40f, maxMediaHeight);
        if (useVideo && defaultVideoMaxHeight > 0.01f)
            panelMaxH = Mathf.Max(40f, defaultVideoMaxHeight);

        float itemScale = (item != null && item.widthScale > 0.001f)
            ? Mathf.Clamp(item.widthScale, 0.1f, 1f)
            : panelScale;
        float itemMaxH = (item != null && item.maxHeight > 0.001f)
            ? Mathf.Max(40f, item.maxHeight)
            : panelMaxH;

        Vector2 fixedSize = item != null ? item.fixedSize : Vector2.zero;
        bool hasFixedW = fixedSize.x > 0.001f;
        bool hasFixedH = fixedSize.y > 0.001f;

        float targetW;
        float targetH;

        if (hasFixedW || hasFixedH)
        {
            if (hasFixedW && hasFixedH)
            {
                float boxW = Mathf.Min(Mathf.Max(40f, fixedSize.x), safeContentWidth);
                float boxH = Mathf.Max(40f, fixedSize.y);
                if (boxW / safeAspect <= boxH)
                {
                    targetW = boxW;
                    targetH = boxW / safeAspect;
                }
                else
                {
                    targetH = boxH;
                    targetW = boxH * safeAspect;
                }
            }
            else if (hasFixedW)
            {
                targetW = Mathf.Min(Mathf.Max(40f, fixedSize.x), safeContentWidth);
                targetH = targetW / safeAspect;
                if (item != null && item.maxHeight > 0.001f && targetH > itemMaxH)
                {
                    targetH = itemMaxH;
                    targetW = targetH * safeAspect;
                }
            }
            else
            {
                targetH = Mathf.Max(40f, fixedSize.y);
                targetW = targetH * safeAspect;
                if (targetW > safeContentWidth)
                {
                    targetW = safeContentWidth;
                    targetH = targetW / safeAspect;
                }
            }
        }
        else
        {
            targetW = safeContentWidth * itemScale;
            targetH = targetW / safeAspect;
            if (targetH > itemMaxH)
            {
                targetH = itemMaxH;
                targetW = targetH * safeAspect;
            }
        }

        targetW = Mathf.Clamp(targetW, 40f, safeContentWidth);
        targetH = Mathf.Max(40f, targetH);
        return new Vector2(targetW, targetH);
    }

    private void ApplySlotLayout(MediaSlotInstance slot, float safeWidth)
    {
        if (slot == null || !slot.rootObj.activeSelf) return;

        Vector2 mediaSize = CalculateMediaDisplaySize(slot.currentItem, slot.isVideo, slot.aspectRatio, safeWidth);
        float finalMediaWidth = mediaSize.x;
        float finalMediaHeight = mediaSize.y;

        bool hasCaption = slot.currentItem != null && !string.IsNullOrWhiteSpace(slot.currentItem.caption);
        float captionHeight = 0f;

        if (hasCaption)
        {
            slot.captionText.gameObject.SetActive(true);
            slot.captionText.fontSize = captionFontSize;
            slot.captionText.color = captionColor;
            slot.captionText.text = slot.currentItem.caption;
            slot.captionText.ForceMeshUpdate();
            captionHeight = slot.captionText.GetPreferredValues(safeWidth, 0f).y + 8f;
            slot.captionText.rectTransform.sizeDelta = new Vector2(0f, captionHeight);
        }
        else
        {
            slot.captionText.gameObject.SetActive(false);
        }

        float alignX = mediaAlignment == DefectMediaAlignment.Left ? 0f
            : (mediaAlignment == DefectMediaAlignment.Right ? 1f : 0.5f);

        slot.mediaFrameRect.anchorMin = new Vector2(alignX, 1f);
        slot.mediaFrameRect.anchorMax = new Vector2(alignX, 1f);
        slot.mediaFrameRect.pivot = new Vector2(alignX, 1f);
        slot.mediaFrameRect.anchoredPosition = Vector2.zero;
        slot.mediaFrameRect.sizeDelta = new Vector2(finalMediaWidth, finalMediaHeight);

        if (slot.zoomBadgeRect != null)
        {
            float badgeScale = Mathf.Clamp(finalMediaWidth / 240f, 0.55f, 1f);
            slot.zoomBadgeRect.localScale = new Vector3(badgeScale, badgeScale, 1f);
        }

        slot.layoutElement.preferredHeight = finalMediaHeight + captionHeight;
    }

    public void RefreshActiveMediaLayout()
    {
        if (currentInfoData == null || canvasGroup == null || canvasGroup.alpha < 0.01f)
            return;

        if (parentRect == null) parentRect = rectTransform.parent as RectTransform;

        float widthToUse = currentFinalWidth;
        float clampedMaxH = currentClampedMaxHeight;
        bool hasRepositionInfo = false;
        bool placeTowardMaxX = true;
        float btnMinX = 0f, btnMaxX = 0f, btnMinY = 0f, btnMaxY = 0f;
        float minY = 0f, maxY = 0f;

        if (parentRect != null)
        {
            Rect bounds = parentRect.rect;
            minY = bounds.yMin + screenMargin;
            maxY = bounds.yMax - screenMargin;
            float maxScreenHeight = Mathf.Max(150f, maxY - minY);
            clampedMaxH = Mathf.Min(maxHeight, maxScreenHeight);

            if (currentTargetButton != null)
            {
                currentTargetButton.GetWorldCorners(btnWorldCorners);
                btnMinX = float.MaxValue; btnMaxX = float.MinValue;
                btnMinY = float.MaxValue; btnMaxY = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 lp = parentRect.InverseTransformPoint(btnWorldCorners[i]);
                    if (lp.x < btnMinX) btnMinX = lp.x;
                    if (lp.x > btnMaxX) btnMaxX = lp.x;
                    if (lp.y < btnMinY) btnMinY = lp.y;
                    if (lp.y > btnMaxY) btnMaxY = lp.y;
                }

                float minX = bounds.xMin + screenMargin;
                float maxX = bounds.xMax - screenMargin;
                float spaceToMaxX = maxX - (btnMaxX + buttonSpacing);
                float spaceToMinX = (btnMinX - buttonSpacing) - minX;
                placeTowardMaxX = spaceToMaxX >= spaceToMinX;
                float availableW = placeTowardMaxX ? spaceToMaxX : spaceToMinX;

                widthToUse = Mathf.Clamp(availableW, minSideWidth, preferredWidth);
                if (availableW < minSideWidth) widthToUse = Mathf.Max(80f, availableW);
                hasRepositionInfo = true;
            }
        }

        currentFinalWidth = Mathf.Max(80f, widthToUse);
        currentContentWidth = Mathf.Max(80f, currentFinalWidth - horizontalPadding);
        currentClampedMaxHeight = Mathf.Max(150f, clampedMaxH);

        for (int i = 0; i < mediaPool.Count; i++)
        {
            if (mediaPool[i].rootObj != null && mediaPool[i].rootObj.activeSelf)
            {
                ApplySlotLayout(mediaPool[i], currentContentWidth);
            }
        }

        float finalHeight = ApplyWidthAndGetClampedHeight(currentFinalWidth, currentClampedMaxHeight);

        if (hasRepositionInfo)
        {
            float targetX = placeTowardMaxX
                ? btnMaxX + buttonSpacing + currentFinalWidth * 0.5f
                : btnMinX - buttonSpacing - currentFinalWidth * 0.5f;

            float btnCenterY = (btnMinY + btnMaxY) * 0.5f;
            float halfH = finalHeight * 0.5f;
            float targetY = (minY + halfH <= maxY - halfH)
                ? Mathf.Clamp(btnCenterY, minY + halfH, maxY - halfH)
                : (minY + maxY) * 0.5f;

            rectTransform.localPosition = new Vector3(targetX, targetY, -2f);
        }

        if (textScrollRect != null && textScrollRect.content != null)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(textScrollRect.content);

            RectTransform viewport = textScrollRect.viewport != null
                ? textScrollRect.viewport
                : textScrollRect.GetComponent<RectTransform>();
            if (viewport != null)
            {
                float maxScrollY = Mathf.Max(0f, textScrollRect.content.rect.height - viewport.rect.height);
                targetScrollY = Mathf.Clamp(targetScrollY, 0f, maxScrollY);
                currentScrollY = Mathf.Clamp(currentScrollY, 0f, maxScrollY);
            }
        }
    }

    private MediaSlotInstance GetOrCreateMediaSlot(int index, RectTransform parentContent)
    {
        if (index < mediaPool.Count)
            return mediaPool[index];

        GameObject slotObj = new GameObject($"MediaSlot_{index}", typeof(RectTransform), typeof(LayoutElement));
        slotObj.transform.SetParent(parentContent, false);
        LayoutElement le = slotObj.GetComponent<LayoutElement>();

        GameObject frameObj = new GameObject("MediaFrame", typeof(RectTransform), typeof(Image));
        frameObj.transform.SetParent(slotObj.transform, false);
        RectTransform frameRect = frameObj.GetComponent<RectTransform>();
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.offsetMin = Vector2.zero;
        frameRect.offsetMax = Vector2.zero;

        Image frameHit = frameObj.GetComponent<Image>();
        frameHit.color = Color.clear;
        frameHit.maskable = true;
        frameHit.raycastTarget = true;
        MediaSlotClickHandler frameClick = frameObj.AddComponent<MediaSlotClickHandler>();

        GameObject imgObj = new GameObject("ImageView", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
        imgObj.transform.SetParent(frameRect, false);
        RectTransform imgRect = imgObj.GetComponent<RectTransform>();
        imgRect.anchorMin = Vector2.zero;
        imgRect.anchorMax = Vector2.one;
        imgRect.offsetMin = Vector2.zero;
        imgRect.offsetMax = Vector2.zero;

        Image img = imgObj.GetComponent<Image>();
        img.preserveAspect = true;
        img.maskable = true;
        img.raycastTarget = false;

        AspectRatioFitter imgFitter = imgObj.GetComponent<AspectRatioFitter>();
        imgFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

        GameObject vidObj = new GameObject("VideoView", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter), typeof(VideoPlayer), typeof(AudioSource));
        vidObj.transform.SetParent(frameRect, false);
        RectTransform vidRect = vidObj.GetComponent<RectTransform>();
        vidRect.anchorMin = Vector2.zero;
        vidRect.anchorMax = Vector2.one;
        vidRect.offsetMin = Vector2.zero;
        vidRect.offsetMax = Vector2.zero;

        RawImage rawImg = vidObj.GetComponent<RawImage>();
        rawImg.maskable = true;
        rawImg.raycastTarget = false;

        GameObject badgeObj = new GameObject("ZoomBadge", typeof(RectTransform), typeof(Image));
        badgeObj.transform.SetParent(frameRect, false);
        RectTransform badgeRect = badgeObj.GetComponent<RectTransform>();
        badgeRect.anchorMin = new Vector2(1f, 0f);
        badgeRect.anchorMax = new Vector2(1f, 0f);
        badgeRect.pivot = new Vector2(1f, 0f);
        badgeRect.anchoredPosition = new Vector2(-10f, 10f);
        badgeRect.sizeDelta = new Vector2(138f, 34f);

        Image badgeBg = badgeObj.GetComponent<Image>();
        badgeBg.color = new Color32(14, 28, 42, 188);
        badgeBg.maskable = true;
        badgeBg.raycastTarget = false;

        GameObject badgeTextObj = new GameObject("BadgeLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        badgeTextObj.transform.SetParent(badgeRect, false);
        RectTransform badgeTextRect = badgeTextObj.GetComponent<RectTransform>();
        badgeTextRect.anchorMin = Vector2.zero;
        badgeTextRect.anchorMax = Vector2.one;
        badgeTextRect.offsetMin = Vector2.zero;
        badgeTextRect.offsetMax = Vector2.zero;

        TextMeshProUGUI badgeTmp = badgeTextObj.GetComponent<TextMeshProUGUI>();
        if (descriptionText != null && descriptionText.font != null)
        {
            badgeTmp.font = descriptionText.font;
            badgeTmp.fontSharedMaterial = descriptionText.fontSharedMaterial;
        }
        badgeTmp.text = "點擊放大";
        badgeTmp.fontSize = 18f;
        badgeTmp.color = new Color32(246, 244, 238, 255);
        badgeTmp.alignment = TextAlignmentOptions.Center;
        badgeTmp.textWrappingMode = TextWrappingModes.NoWrap;
        badgeTmp.maskable = true;
        badgeTmp.raycastTarget = false;

        AspectRatioFitter vidFitter = vidObj.GetComponent<AspectRatioFitter>();
        vidFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

        AudioSource audioSrc = vidObj.GetComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.loop = false;
        audioSrc.spatialBlend = 0f;
        audioSrc.volume = Mathf.Clamp01(videoVolume);

        VideoPlayer vp = vidObj.GetComponent<VideoPlayer>();
        vp.playOnAwake = false;
        vp.isLooping = true;
        vp.skipOnDrop = true;
        vp.waitForFirstFrame = false;
        vp.source = VideoSource.VideoClip;
        vp.renderMode = VideoRenderMode.RenderTexture;
#if UNITY_WEBGL && !UNITY_EDITOR
        vp.audioOutputMode = VideoAudioOutputMode.Direct;
#else
        vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
#endif

        GameObject capObj = new GameObject("CaptionText", typeof(RectTransform), typeof(TextMeshProUGUI));
        capObj.transform.SetParent(slotObj.transform, false);
        RectTransform capRect = capObj.GetComponent<RectTransform>();
        capRect.anchorMin = new Vector2(0f, 0f);
        capRect.anchorMax = new Vector2(1f, 0f);
        capRect.pivot = new Vector2(0.5f, 0f);
        capRect.anchoredPosition = Vector2.zero;

        TextMeshProUGUI capTmp = capObj.GetComponent<TextMeshProUGUI>();
        if (descriptionText != null && descriptionText.font != null)
        {
            capTmp.font = descriptionText.font;
            capTmp.fontSharedMaterial = descriptionText.fontSharedMaterial;
        }
        capTmp.fontSize = captionFontSize;
        capTmp.color = captionColor;
        capTmp.alignment = TextAlignmentOptions.Center;
        capTmp.textWrappingMode = TextWrappingModes.Normal;
        capTmp.maskable = true;
        capTmp.raycastTarget = false;

        var instance = new MediaSlotInstance
        {
            rootObj = slotObj,
            layoutElement = le,
            mediaFrameRect = frameRect,
            imageView = img,
            imageFitter = imgFitter,
            videoView = rawImg,
            videoFitter = vidFitter,
            videoPlayer = vp,
            audioSource = audioSrc,
            captionText = capTmp,
            zoomBadgeRect = badgeRect,
            zoomBadgeText = badgeTmp,
            clickHandler = frameClick
        };

        vp.prepareCompleted += preparedVp => OnSlotVideoPrepared(instance, preparedVp);
        vp.errorReceived += (errorVp, msg) => OnSlotVideoError(instance, errorVp, msg);

        mediaPool.Add(instance);
        return instance;
    }

    private string FormatRichSection(string sectionHeading, string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return string.Empty;

        string secHex = ColorUtility.ToHtmlStringRGB(sectionHeadingColor);
        string subHex = ColorUtility.ToHtmlStringRGB(inlineHeadingColor);
        StringBuilder sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(sectionHeading))
        {
            sb.AppendLine($"<size=115%><b><color=#{secHex}>{sectionHeading}</color></b></size>");
        }

        string[] lines = rawBody.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (line.StartsWith("## "))
            {
                string subTitle = line.Substring(3);
                if (i > 0) sb.AppendLine();
                sb.AppendLine($"<size=108%><b><color=#{subHex}>● {subTitle}</color></b></size>");
            }
            else
            {
                sb.AppendLine(line);
            }
        }

        return sb.ToString().TrimEnd();
    }

    private float ApplyWidthAndGetClampedHeight(float width, float maxAllowedHeight)
    {
        rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        Canvas.ForceUpdateCanvases();

        if (textScrollRect != null && textScrollRect.content != null)
        {
            RectTransform content = textScrollRect.content;
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);

            if (titleText != null) titleText.ForceMeshUpdate();
            if (subtitleText != null) subtitleText.ForceMeshUpdate();
            if (descriptionText != null) descriptionText.ForceMeshUpdate();
            if (tipsText != null) tipsText.ForceMeshUpdate();

            LayoutRebuilder.ForceRebuildLayoutImmediate(content);

            float desiredHeight = content.rect.height + outerVerticalPadding;
            float finalHeight = Mathf.Min(desiredHeight, maxAllowedHeight);
            rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, finalHeight);
            return finalHeight;
        }

        float fallbackHeight = Mathf.Min(rectTransform.rect.height, maxAllowedHeight);
        rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, fallbackHeight);
        return fallbackHeight;
    }

    private IEnumerator ResetScrollTopNextFrame()
    {
        yield return null;
        targetScrollY = 0f;
        currentScrollY = 0f;
        isManualScrolling = true;

        if (textScrollRect != null && textScrollRect.content != null)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(textScrollRect.content);
            textScrollRect.StopMovement();
            textScrollRect.content.anchoredPosition = new Vector2(textScrollRect.content.anchoredPosition.x, 0f);
        }
    }

    private IEnumerator FadeIn()
    {
        float elapsed = 0f;
        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Clamp01(elapsed / fadeDuration);
            yield return null;
        }
        canvasGroup.alpha = 1f;
    }
}
