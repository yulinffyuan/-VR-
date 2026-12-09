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

    [Header("3D 遮罩與相機參考")]
    public GameObject migraineMaskObject;
    [Tooltip("請將 Main Camera 底下的 MacularScotomaMask 拖曳到此欄位")]
    public MacularScotomaController macularScotoma;
    [Tooltip("請將 Main Camera 拖曳到此欄位，用於控制 FOV 與飄浮位移")]
    public Camera mainCamera;

    [Header("一般切換設定")]
    public float transitionSpeed = 2.0f;

    [Header("K他命解離參數")]
    public float baseFOV = 60f;
    public float maxFovShift = 25f;
    public float ketamineFovSpeed = 0.5f;
    public float floatAmplitude = 0.25f;
    public float floatSpeed = 1.2f;

    [Space(6)]
    public bool enableKetamineAfterimage = true;
    [Range(0f, 1f)]
    public float ketamineAfterimageIntensity = 0.78f;
    [Range(0f, 1.5f)]
    public float ketamineAfterimageChromatic = 0.2f;

    [Header("致幻蘑菇奇幻參數")]
    public float shroomHueSpeed = 0.5f;
    public float shroomBreatheSpeed = 2.0f;
    public float shroomFovAmplitude = 3f;

    private bool isColorBlindActive = false;
    private bool isMyopiaActive = false;
    private bool isMigraineActive = false;
    private bool isKetamineActive = false;
    private bool isHyperopiaActive = false;
    private bool isShroomsActive = false;
    private bool isMacularActive = false;

    private float ketamineWeight = 0f;
    private float macularWeight = 0f;
    private ColorAdjustments shroomsColor;

    void Start()
    {
        if (colorBlindVolume != null) colorBlindVolume.weight = 0f;
        if (myopiaVolume != null) myopiaVolume.weight = 0f;
        if (migraineVolume != null) migraineVolume.weight = 0f;
        if (ketamineVolume != null) ketamineVolume.weight = 0f;
        if (hyperopiaVolume != null) hyperopiaVolume.weight = 0f;
        if (macularVolume != null) macularVolume.weight = 0f;

        if (shroomsVolume != null)
        {
            shroomsVolume.weight = 0f;
            if (shroomsVolume.profile != null)
                shroomsVolume.profile.TryGet(out shroomsColor);
        }

        if (migraineMaskObject != null) migraineMaskObject.SetActive(false);
        if (macularScotoma != null) macularScotoma.SetIntensity(0f);

        ReversePhiRenderFeature.isGlobalActive = false;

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
            case 8: isMacularActive = true; break;
        }
    }

    void OnDisable()
    {
        ReversePhiRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.trailIntensity = 0f;
    }

    void Update()
    {
        UpdateVolumeWeight(colorBlindVolume, isColorBlindActive);
        UpdateVolumeWeight(myopiaVolume, isMyopiaActive);
        UpdateVolumeWeight(migraineVolume, isMigraineActive);
        UpdateVolumeWeight(hyperopiaVolume, isHyperopiaActive);
        UpdateVolumeWeight(shroomsVolume, isShroomsActive);

        float targetMacular = isMacularActive ? 1.0f : 0.0f;
        macularWeight = Mathf.MoveTowards(macularWeight, targetMacular, transitionSpeed * Time.deltaTime);
        if (macularVolume != null) macularVolume.weight = macularWeight;
        if (macularScotoma != null) macularScotoma.SetIntensity(macularWeight);

        float currentTargetFOV = baseFOV;
        Vector3 currentLocalPos = Vector3.zero;

        float targetKWeight = isKetamineActive ? 1.0f : 0.0f;
        ketamineWeight = Mathf.MoveTowards(ketamineWeight, targetKWeight, transitionSpeed * Time.deltaTime);
        if (ketamineVolume != null)
            ketamineVolume.weight = ketamineWeight;

        if (ketamineWeight > 0.01f)
        {
            currentTargetFOV += Mathf.Sin(Time.time * ketamineFovSpeed) * maxFovShift * ketamineWeight;

            float floatY = Mathf.Sin(Time.time * floatSpeed) * floatAmplitude * ketamineWeight;
            float floatX = Mathf.Cos(Time.time * floatSpeed * 0.7f) * (floatAmplitude * 0.6f) * ketamineWeight;
            currentLocalPos = new Vector3(floatX, floatY, 0f);

            if (enableKetamineAfterimage && !isShroomsActive)
            {
                VisualAfterimageRenderFeature.isGlobalActive = true;
                VisualAfterimageRenderFeature.trailIntensity = ketamineAfterimageIntensity * ketamineWeight;
                VisualAfterimageRenderFeature.chromaticTrail = ketamineAfterimageChromatic;
            }
        }
        else if (!isShroomsActive)
        {
            VisualAfterimageRenderFeature.isGlobalActive = false;
            VisualAfterimageRenderFeature.trailIntensity = 0f;
        }

        if (shroomsVolume != null && shroomsVolume.weight > 0.01f)
        {
            currentTargetFOV += Mathf.Sin(Time.time * shroomBreatheSpeed) * shroomFovAmplitude * shroomsVolume.weight;

            if (shroomsColor != null)
            {
                shroomsColor.hueShift.value = Mathf.Sin(Time.time * shroomHueSpeed) * 180f * shroomsVolume.weight;
            }
        }
        else if (shroomsColor != null)
        {
            shroomsColor.hueShift.value = 0f;
        }

        if (mainCamera != null && Time.timeScale > 0f)
        {
            mainCamera.fieldOfView = currentTargetFOV;
            mainCamera.transform.localPosition = currentLocalPos;
        }

        bool allowDebugHotkeys = PlayerPrefs.GetInt("DebugMode", 0) == 1;
        if (allowDebugHotkeys && Keyboard.current != null)
        {
            if (Keyboard.current.cKey.wasPressedThisFrame) ToggleColorBlind();
            if (Keyboard.current.mKey.wasPressedThisFrame) ToggleMyopia();
            if (Keyboard.current.vKey.wasPressedThisFrame) ToggleMigraineAura();
            if (Keyboard.current.kKey.wasPressedThisFrame) ToggleKetamine();
            if (Keyboard.current.hKey.wasPressedThisFrame) ToggleHyperopia();
            if (Keyboard.current.sKey.wasPressedThisFrame) ToggleShrooms();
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
        ketamineWeight = 0f;
        macularWeight = 0f;
        ReversePhiRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.trailIntensity = 0f;

        if (migraineMaskObject != null) migraineMaskObject.SetActive(false);
        if (macularScotoma != null) macularScotoma.SetIntensity(0f);

        if (mainCamera != null)
        {
            mainCamera.fieldOfView = baseFOV;
            mainCamera.transform.localPosition = Vector3.zero;
        }
    }
}