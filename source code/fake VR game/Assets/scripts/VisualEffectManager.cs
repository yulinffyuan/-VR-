using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.InputSystem;

public class VisualEffectManager : MonoBehaviour
{
    [Header("Volume 參考")]
    public Volume colorBlindVolume;
    public Volume myopiaVolume;
    public Volume migraineVolume;
    public Volume ketamineVolume;
    public Volume hyperopiaVolume;
    public Volume shroomsVolume;
    public Volume macularVolume;

    [Header("3D 遮罩與 VR 層級參考")]
    public GameObject migraineMaskObject;
    public MacularScotomaController macularScotoma;
    public Camera mainCamera;

    [Tooltip("Main Camera 的父物件，承接 K他命無重力飄浮位移（留空會自動抓取）")]
    public Transform cameraPivot;
    [Tooltip("最外層玩家根物件，透過縮放改變 VR 瞳距與身高比例（留空會自動抓取）")]
    public Transform playerBase;

    [Header("一般切換設定")]
    public float transitionSpeed = 2.0f;

    [Header("K他命解離參數（VR 雙眼適配版）")]
    [Tooltip("身體意象縮放幅度（0.35 代表在 0.65 倍～1.35 倍體型間變化）")]
    public float ketamineScaleAmplitude = 0.35f;
    [Tooltip("身體變大變小的呼吸速率")]
    public float ketamineScaleSpeed = 0.5f;
    [Tooltip("上下飄浮的公尺數")]
    public float floatAmplitude = 0.25f;
    [Tooltip("飄浮的速率")]
    public float floatSpeed = 1.2f;

    [Header("致幻蘑菇奇幻參數")]
    public float shroomHueSpeed = 0.5f;
    public float shroomBreatheSpeed = 2.0f;
    [Tooltip("呼吸時環境微幅縮放的幅度")]
    public float shroomScaleAmplitude = 0.05f;

    private bool isColorBlindActive = false;
    private bool isMyopiaActive = false;
    private bool isMigraineActive = false;
    private bool isKetamineActive = false;
    private bool isHyperopiaActive = false;
    private bool isShroomsActive = false;
    private bool isMacularActive = false;

    private float macularWeight = 0f;
    private ColorAdjustments shroomsColor;

    // 記錄初始位置與縮放，避免漂浮或縮放後偏離原始身高
    private Vector3 initialPivotLocalPos;
    private Vector3 initialPlayerScale = Vector3.one;

    void Start()
    {
        // 自動解析 CameraPivot 與 PlayerBase 階層
        if (cameraPivot == null && mainCamera != null)
        {
            cameraPivot = mainCamera.transform.parent;
        }
        if (playerBase == null && cameraPivot != null)
        {
            playerBase = cameraPivot.parent;
        }

        if (cameraPivot != null)
        {
            initialPivotLocalPos = cameraPivot.localPosition;
        }
        if (playerBase != null)
        {
            initialPlayerScale = playerBase.localScale;
        }

        // 1. 初始化所有濾鏡權重
        if (colorBlindVolume != null) colorBlindVolume.weight = 0f;
        if (myopiaVolume != null) myopiaVolume.weight = 0f;
        if (migraineVolume != null) migraineVolume.weight = 0f;
        if (ketamineVolume != null) ketamineVolume.weight = 0f;
        if (hyperopiaVolume != null) hyperopiaVolume.weight = 0f;
        if (macularVolume != null) macularVolume.weight = 0f;

        if (shroomsVolume != null)
        {
            shroomsVolume.weight = 0f;
            shroomsVolume.profile.TryGet(out shroomsColor);
        }

        if (migraineMaskObject != null) migraineMaskObject.SetActive(false);
        if (macularScotoma != null) macularScotoma.SetIntensity(0f);

        ReversePhiRenderFeature.isGlobalActive = false;

        // 2. 讀取選單選擇的視知覺模式 (0 = 正常)
        int selectedDefect = PlayerPrefs.GetInt("SelectedDefect", 0);
        Debug.Log("遊戲開始，載入障礙模式：" + selectedDefect);

        switch (selectedDefect)
        {
            case 1: isColorBlindActive = true; break;
            case 2: isMyopiaActive = true; break;
            case 3:
                isMigraineActive = true;
                if (migraineMaskObject != null) migraineMaskObject.SetActive(true);
                break;
            case 4: isKetamineActive = true; break;
            case 5: isHyperopiaActive = true; break;
            case 6: isShroomsActive = true; break;
            case 7: ReversePhiRenderFeature.isGlobalActive = true; break;
            case 8: isMacularActive = true; break;
        }
    }

    void OnDisable()
    {
        ReversePhiRenderFeature.isGlobalActive = false;
    }

    void Update()
    {
        // 1. 一般 Volume 權重漸變
        UpdateVolumeWeight(colorBlindVolume, isColorBlindActive);
        UpdateVolumeWeight(myopiaVolume, isMyopiaActive);
        UpdateVolumeWeight(migraineVolume, isMigraineActive);
        UpdateVolumeWeight(hyperopiaVolume, isHyperopiaActive);
        UpdateVolumeWeight(shroomsVolume, isShroomsActive);

        // 2. 黃斑部病變漸變
        float targetMacular = isMacularActive ? 1.0f : 0.0f;
        macularWeight = Mathf.MoveTowards(macularWeight, targetMacular, transitionSpeed * Time.deltaTime);
        if (macularVolume != null) macularVolume.weight = macularWeight;
        if (macularScotoma != null) macularScotoma.SetIntensity(macularWeight);

        // 3. VR 空間位移（CameraPivot）與身體尺度縮放（PlayerBase）
        float scaleMultiplierOffset = 0f;
        Vector3 floatOffset = Vector3.zero;

        // 【K他命解離邏輯】
        if (ketamineVolume != null)
        {
            float targetKWeight = isKetamineActive ? 1.0f : 0.0f;
            ketamineVolume.weight = Mathf.MoveTowards(ketamineVolume.weight, targetKWeight, transitionSpeed * Time.deltaTime);

            if (ketamineVolume.weight > 0.01f)
            {
                // A. 巨視/微視症：透過改變 PlayerBase 縮放來動態改變雙眼瞳距與身高比例
                scaleMultiplierOffset += Mathf.Sin(Time.time * ketamineScaleSpeed) * ketamineScaleAmplitude * ketamineVolume.weight;

                // B. 無重力飄浮感：套用至父物件 CameraPivot，不與 Main Camera 頭部追蹤衝突
                float floatY = Mathf.Sin(Time.time * floatSpeed) * floatAmplitude * ketamineVolume.weight;
                float floatX = Mathf.Cos(Time.time * floatSpeed * 0.7f) * (floatAmplitude * 0.6f) * ketamineVolume.weight;
                floatOffset = new Vector3(floatX, floatY, 0f);
            }
        }

        // 【致幻蘑菇邏輯】
        if (shroomsVolume != null && shroomsVolume.weight > 0.01f)
        {
            scaleMultiplierOffset += Mathf.Sin(Time.time * shroomBreatheSpeed) * shroomScaleAmplitude * shroomsVolume.weight;

            if (shroomsColor != null)
            {
                shroomsColor.hueShift.value = Mathf.Sin(Time.time * shroomHueSpeed) * 180f * shroomsVolume.weight;
            }
        }
        else if (shroomsColor != null)
        {
            shroomsColor.hueShift.value = 0f;
        }

        // 套用位移與縮放（暫停時不覆寫）
        if (Time.timeScale > 0f)
        {
            if (cameraPivot != null)
            {
                cameraPivot.localPosition = initialPivotLocalPos + floatOffset;
            }

            if (playerBase != null)
            {
                float finalScale = Mathf.Max(0.3f, 1.0f + scaleMultiplierOffset);
                playerBase.localScale = initialPlayerScale * finalScale;
            }
        }

        // 【Debug 測試快捷鍵】
        if (Keyboard.current != null)
        {
            if (Keyboard.current.cKey.wasPressedThisFrame) ToggleColorBlind();
            if (Keyboard.current.mKey.wasPressedThisFrame) ToggleMyopia();
            if (Keyboard.current.vKey.wasPressedThisFrame) ToggleMigraineAura();
            if (Keyboard.current.kKey.wasPressedThisFrame) ToggleKetamine();
            if (Keyboard.current.hKey.wasPressedThisFrame) ToggleHyperopia();
            if (Keyboard.current.iKey.wasPressedThisFrame) ToggleShrooms();
            if (Keyboard.current.pKey.wasPressedThisFrame) ToggleReversePhi();
            if (Keyboard.current.bKey.wasPressedThisFrame) ToggleMacularDegeneration();
        }
    }

    private void UpdateVolumeWeight(Volume vol, bool isActive)
    {
        if (vol != null)
        {
            float targetWeight = isActive ? 1.0f : 0.0f;
            vol.weight = Mathf.MoveTowards(vol.weight, targetWeight, transitionSpeed * Time.deltaTime);
        }
    }

    public void ToggleColorBlind() => isColorBlindActive = !isColorBlindActive;
    public void ToggleMyopia() => isMyopiaActive = !isMyopiaActive;
    public void ToggleHyperopia() => isHyperopiaActive = !isHyperopiaActive;
    public void ToggleKetamine() => isKetamineActive = !isKetamineActive;
    public void ToggleShrooms() => isShroomsActive = !isShroomsActive;
    public void ToggleReversePhi() => ReversePhiRenderFeature.isGlobalActive = !ReversePhiRenderFeature.isGlobalActive;
    public void ToggleMacularDegeneration() => isMacularActive = !isMacularActive;

    public void ToggleMigraineAura()
    {
        isMigraineActive = !isMigraineActive;
        if (migraineMaskObject != null) migraineMaskObject.SetActive(isMigraineActive);
    }

    public void ResetAllEffects()
    {
        isColorBlindActive = false;
        isMyopiaActive = false;
        isMigraineActive = false;
        isKetamineActive = false;
        isHyperopiaActive = false;
        isShroomsActive = false;
        isMacularActive = false;
        macularWeight = 0f;
        ReversePhiRenderFeature.isGlobalActive = false;

        if (migraineMaskObject != null) migraineMaskObject.SetActive(false);
        if (macularScotoma != null) macularScotoma.SetIntensity(0f);

        if (cameraPivot != null) cameraPivot.localPosition = initialPivotLocalPos;
        if (playerBase != null) playerBase.localScale = initialPlayerScale;
    }
}