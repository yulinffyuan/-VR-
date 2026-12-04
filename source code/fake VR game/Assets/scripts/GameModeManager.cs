using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using TMPro;

public class GameModeManager : MonoBehaviour
{
    public static GameModeManager Instance { get; private set; }

    [Header("核心場景物件參考")]
    public Camera mainCamera;
    [Tooltip("包含準心、任務指引與對話框的主 Canvas")]
    public Canvas mainCanvas;
    [Tooltip("包含虛擬搖桿的 TouchUICanvas")]
    public GameObject touchUICanvas;

    [Header("控制腳本參考")]
    public MagicWindowCamera cameraScript;
    public PlayerMovement playerScript;

    [Header("VR 雙眼分屏與空間 UI 參數")]
    [Tooltip("人眼瞳距的一半（預設 0.032m = 兩眼間距 6.4cm）")]
    public float halfEyeDistance = 0.032f;
    [Tooltip("懸浮距離設為 0.45m（小於玩家碰撞半徑 0.5m），可防止貼牆時對話框被模型擋住")]
    public float vrCanvasDistance = 0.45f;

    private Camera rightEyeCamera;
    private Transform originalCanvasParent;
    private Coroutine rebuildCoroutine;
    private bool isVRModeActive = false;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (mainCanvas != null)
            originalCanvasParent = mainCanvas.transform.parent;
    }

    void Start()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        ApplyCurrentModes();
    }

    void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    void LateUpdate()
    {
        // 在 VR 雙眼分屏模式下，確保左右眼相機的瞳距偏移與 FOV（如 K 他命/蘑菇變焦）保持完全同步
        if (isVRModeActive && mainCamera != null && rightEyeCamera != null && rightEyeCamera.gameObject.activeSelf)
        {
            Vector3 basePos = mainCamera.transform.localPosition;
            // 若其他特效腳本（如 VisualEffectManager）重置了 localPosition.x，自動補回左眼偏移
            if (Mathf.Abs(basePos.x + halfEyeDistance) > 0.001f)
            {
                basePos.x -= halfEyeDistance;
                mainCamera.transform.localPosition = basePos;
            }

            rightEyeCamera.fieldOfView = mainCamera.fieldOfView;
            rightEyeCamera.transform.localPosition = new Vector3(
                basePos.x + (halfEyeDistance * 2f),
                basePos.y,
                basePos.z
            );
            rightEyeCamera.transform.localRotation = mainCamera.transform.localRotation;
        }
    }

    public void ApplyCurrentModes()
    {
        isVRModeActive = PlayerPrefs.GetInt("VRMode", 0) == 1;
        bool isTouch = PlayerPrefs.GetInt("TouchEnabled", 0) == 1;
        bool isDebug = PlayerPrefs.GetInt("DebugMode", 0) == 1;

        if (isVRModeActive && isTouch)
        {
            isTouch = false;
            PlayerPrefs.SetInt("TouchEnabled", 0);
            PlayerPrefs.Save();
        }

        if (mainCamera != null)
        {
            if (isVRModeActive)
            {
                mainCamera.nearClipPlane = 0.05f;
                SetupDualCameraVR(true);
                SetupCanvasForVR();
            }
            else
            {
                mainCamera.nearClipPlane = 0.1f;
                SetupDualCameraVR(false);
                SetupCanvasForFlatScreen();
            }
        }

        if (touchUICanvas != null)
            touchUICanvas.SetActive(!isVRModeActive && isTouch);

        if (cameraScript != null) cameraScript.RefreshSettings();
        if (playerScript != null) playerScript.RefreshSettings();

        if (rebuildCoroutine != null) StopCoroutine(rebuildCoroutine);
        rebuildCoroutine = StartCoroutine(RebuildTextsNextFrame());

        Debug.Log($"[GameModeManager] 模式已更新 -> VR雙眼分屏:{isVRModeActive}, 觸屏:{isTouch}, 開發者(鍵盤):{isDebug}");
    }

    private void SetupDualCameraVR(bool enable)
    {
        if (mainCamera == null) return;

        if (enable)
        {
            // 左眼負責螢幕左半邊 (X: 0 ~ 0.5)
            mainCamera.rect = new Rect(0f, 0f, 0.5f, 1f);
            mainCamera.transform.localPosition = new Vector3(-halfEyeDistance, 0f, 0f);
            mainCamera.transform.localRotation = Quaternion.identity;

            // 自動建立或啟用右眼相機，負責螢幕右半邊 (X: 0.5 ~ 1.0)
            EnsureRightEyeCamera();
            if (rightEyeCamera != null)
            {
                rightEyeCamera.gameObject.SetActive(true);
                rightEyeCamera.fieldOfView = mainCamera.fieldOfView;
                rightEyeCamera.nearClipPlane = mainCamera.nearClipPlane;
                rightEyeCamera.farClipPlane = mainCamera.farClipPlane;
                rightEyeCamera.cullingMask = mainCamera.cullingMask;
                rightEyeCamera.clearFlags = mainCamera.clearFlags;
                rightEyeCamera.backgroundColor = mainCamera.backgroundColor;
                rightEyeCamera.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                rightEyeCamera.transform.localPosition = new Vector3(halfEyeDistance, 0f, 0f);
                rightEyeCamera.transform.localRotation = Quaternion.identity;
            }
        }
        else
        {
            // 恢復全螢幕單相機
            mainCamera.rect = new Rect(0f, 0f, 1f, 1f);
            mainCamera.transform.localPosition = Vector3.zero;
            mainCamera.transform.localRotation = Quaternion.identity;

            if (rightEyeCamera != null)
                rightEyeCamera.gameObject.SetActive(false);
        }
    }

    private void EnsureRightEyeCamera()
    {
        if (rightEyeCamera != null || mainCamera == null) return;

        Transform eyeParent = mainCamera.transform.parent != null
            ? mainCamera.transform.parent
            : mainCamera.transform;

        Transform existing = eyeParent.Find("RightEyeCamera");
        if (existing != null)
        {
            rightEyeCamera = existing.GetComponent<Camera>();
        }
        else
        {
            GameObject rightObj = new GameObject("RightEyeCamera");
            rightObj.transform.SetParent(eyeParent, false);
            rightEyeCamera = rightObj.AddComponent<Camera>();
        }

        // 同步開啟 URP 後處理與 Opaque Texture，確保視知覺特效在右眼同步顯示
        var mainUrpData = mainCamera.GetUniversalAdditionalCameraData();
        var rightUrpData = rightEyeCamera.GetUniversalAdditionalCameraData();
        if (mainUrpData != null && rightUrpData != null)
        {
            rightUrpData.renderPostProcessing = mainUrpData.renderPostProcessing;
            rightUrpData.requiresColorOption = mainUrpData.requiresColorOption;
            rightUrpData.requiresDepthOption = mainUrpData.requiresDepthOption;
            rightUrpData.antialiasing = mainUrpData.antialiasing;
        }
    }

    private void SetupCanvasForVR()
    {
        if (mainCanvas == null || mainCamera == null) return;

        CanvasGroup[] groups = mainCanvas.GetComponentsInChildren<CanvasGroup>(true);
        float[] savedAlphas = new float[groups.Length];
        for (int i = 0; i < groups.Length; i++)
        {
            savedAlphas[i] = groups[i].alpha;
            if (groups[i].alpha <= 0.01f)
                groups[i].alpha = 1f;
        }

        mainCanvas.renderMode = RenderMode.WorldSpace;
        mainCanvas.worldCamera = mainCamera;
        mainCanvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                                            | AdditionalCanvasShaderChannels.Normal
                                            | AdditionalCanvasShaderChannels.Tangent;

        Transform canvasParent = mainCamera.transform.parent != null
            ? mainCamera.transform.parent
            : mainCamera.transform;

        // 依單眼半屏視口比例動態計算縮放值，確保 1920x1080 UI 完整落在左右眼視野內不裁切
        float halfScreenAspect = (Screen.height > 0) ? ((Screen.width * 0.5f) / Screen.height) : 0.888f;
        float visibleHeight = 2f * vrCanvasDistance * Mathf.Tan(mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float visibleWidthPerEye = visibleHeight * halfScreenAspect;
        float fittedScale = Mathf.Min((visibleWidthPerEye * 0.86f) / 1920f, (visibleHeight * 0.86f) / 1080f);

        RectTransform rect = mainCanvas.GetComponent<RectTransform>();
        rect.SetParent(canvasParent, false);
        rect.sizeDelta = new Vector2(1920f, 1080f);
        rect.localPosition = new Vector3(0f, 0f, vrCanvasDistance);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * fittedScale;

        mainCanvas.enabled = false;
        mainCanvas.enabled = true;
        Canvas.ForceUpdateCanvases();

        for (int i = 0; i < groups.Length; i++)
            groups[i].alpha = savedAlphas[i];
    }

    private void SetupCanvasForFlatScreen()
    {
        if (mainCanvas == null) return;

        RectTransform rect = mainCanvas.GetComponent<RectTransform>();
        Transform eyeParent = mainCamera != null ? mainCamera.transform.parent : null;

        if (originalCanvasParent != null && originalCanvasParent != mainCamera.transform && originalCanvasParent != eyeParent)
            rect.SetParent(originalCanvasParent, false);
        else
            rect.SetParent(null, false);

        mainCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rect.localPosition = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;

        mainCanvas.enabled = false;
        mainCanvas.enabled = true;
        Canvas.ForceUpdateCanvases();
    }

    private IEnumerator RebuildTextsNextFrame()
    {
        yield return null;
        RebuildAllTMPTexts();
    }

    public void RebuildAllTMPTexts()
    {
        if (mainCanvas != null)
        {
            mainCanvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1
                                                 | AdditionalCanvasShaderChannels.Normal
                                                 | AdditionalCanvasShaderChannels.Tangent;
        }

        Canvas.ForceUpdateCanvases();

        TMP_Text[] allTexts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allTexts.Length; i++)
        {
            TMP_Text tmp = allTexts[i];
            if (tmp == null) continue;

            tmp.UpdateMeshPadding();
            tmp.ForceMeshUpdate(true, true);
        }
    }
}