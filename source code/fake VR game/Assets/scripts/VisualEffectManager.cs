using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.InputSystem;

public class VisualEffectManager : MonoBehaviour
{
    public static bool IsParanoidGlobalActive { get; private set; } = false;
    public static bool IsPsychosisGlobalActive { get; private set; } = false;

    public const int CannabisDefectId = 4;
    public const int GroupDefectId = 9;
    internal ParanoidHeartbeatController GroupHeartbeat { get; set; }
    public const int PsychosisDefectId = 10;

    [Header("Volume 參考")]
    public Volume colorBlindVolume;
    public Volume myopiaVolume;
    public Volume migraineVolume;
    public Volume hyperopiaVolume;
    public Volume shroomsVolume;
    public Volume macularVolume;
    [Tooltip("被害妄想症 Volume（請掛載 Vignette 四周變暗 + Color Adjustments 飽和度降低）")]
    public Volume paranoidVolume;

    [Header("里多克現象｜模式 11")]
    [SerializeField] private RiddochModeController riddoch;
    private bool riddochActive;

    [Header("同時失認症｜模式 12")]
    [SerializeField] private SimultanagnosiaController simultanagnosia;
    private bool simultanagnosiaActive;

    [Header("同側偏盲｜模式 13")]
    [SerializeField] private HomonymousHemianopiaController hemianopia;
    private bool hemianopiaActive;

    [Header("大麻模式")]
    [SerializeField] private CannabisPerceptionController cannabis;

    [Header("思覺失調模式")]
    [SerializeField] private LostUsbTaskController lostUsbTask;

    [Header("3D 遮罩與相機參考")]
    public GameObject migraineMaskObject;
    [Tooltip("請將 Main Camera 底下的 MacularScotomaMask 拖曳到此欄位")]
    public MacularScotomaController macularScotoma;
    [Tooltip("請將 Main Camera 拖曳到此欄位，用於控制 FOV 與飄浮位移")]
    public Camera mainCamera;

    [Header("一般切換設定")]
    public float transitionSpeed = 2.0f;

    [Header("遠視光學模糊參數（遠近皆模糊，看近比看遠更模糊）")]
    [Tooltip("遠處基礎模糊半徑（以 1080p 螢幕高度為基準像素，數值大於 0 可讓看遠也看不清楚）")]
    [Range(0f, 30f)]
    public float hyperopiaFarBlurRadius = 5.5f;
    [Tooltip("近處最大模糊半徑（以 1080p 螢幕高度為基準像素，需大於遠處半徑以呈現近處更不清楚）")]
    [Range(0f, 40f)]
    public float hyperopiaNearBlurRadius = 19.0f;
    [Tooltip("達到最大近處模糊的距離（公尺）")]
    [Min(0.1f)]
    public float hyperopiaNearDistance = 1.0f;
    [Tooltip("趨近遠處基礎模糊的距離（公尺）")]
    [Min(0.5f)]
    public float hyperopiaFarDistance = 14.0f;

    [Header("基準視角")]
    public float baseFOV = 60f;

    [Header("LSD 感官參數")]
    public float shroomHueSpeed = 0.5f;
    public float shroomBreatheSpeed = 2.0f;
    public float shroomFovAmplitude = 3f;

    [Header("被害妄想症階段性視覺參數（寧靜狀態消散暗角，但保留低飽和度）")]
    [Tooltip("全階段皆維持的低飽和度數值（寧靜狀態也不會恢復彩色）")]
    [Range(-100f, 0f)]
    public float paranoidBaseSaturation = -65f;
    [Tooltip("一般／加重階段的四周暗角強度（進遊戲即可見）")]
    [Range(0f, 1f)]
    public float paranoidNormalVignette = 0.58f;
    [Tooltip("四周暗角平滑度")]
    [Range(0.05f, 1f)]
    public float paranoidVignetteSmoothness = 0.42f;
    [Tooltip("嚴重階段（事件回歸）的四周暗角強度")]
    [Range(0f, 1f)]
    public float paranoidSevereVignette = 0.74f;
    [Tooltip("一般／加重階段的曝光壓暗程度")]
    public float paranoidNormalExposure = -0.35f;
    [Tooltip("嚴重階段的曝光壓暗程度")]
    public float paranoidSevereExposure = -0.65f;

    private bool isColorBlindActive = false;
    private bool isMyopiaActive = false;
    private bool isMigraineActive = false;
    private bool isCannabisActive = false;
    private bool isHyperopiaActive = false;
    internal bool GalleryActive => isShroomsActive;
    internal float BreathPhase { get; private set; }
    private float huePhase;
    internal float GalleryWeight { get; set; } = 1f;
    private bool isShroomsActive = false;
    private bool isAkinetopsiaActive = false;
    private bool useObjectSampling;
    internal bool MotionSampling => useObjectSampling && isAkinetopsiaActive;
    private bool isMacularActive = false;
    private bool isParanoidActive = false;
    private bool isPsychosisActive = false;
    private bool psychosisComponentsActive;
    private bool psychosisComponentsInitialized;

    private float hyperopiaWeight = 0f;
    private float akinetopsiaWeight = 0f;
    private float macularWeight = 0f;
    private ColorAdjustments shroomsColor;
    private HyperopiaBlurPass hyperopiaBlurPass;
    private Material hyperopiaBlurMaterial;

    private Vignette paranoidVignetteComp;
    private ColorAdjustments paranoidColorComp;
    private float currentParanoidVignette = 0f;
    private float currentParanoidExposure = 0f;

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        if (riddochActive && riddoch) riddoch.enabled = true;
        if (simultanagnosiaActive && simultanagnosia) simultanagnosia.enabled = true;
        if (hemianopiaActive && hemianopia) hemianopia.enabled = true;
    }

    void Start()
    {
        if (colorBlindVolume != null) colorBlindVolume.weight = 0f;
        if (myopiaVolume != null) myopiaVolume.weight = 0f;
        if (migraineVolume != null) migraineVolume.weight = 0f;
        hyperopiaWeight = 0f;
        if (hyperopiaVolume != null) hyperopiaVolume.weight = 0f;
        if (macularVolume != null) macularVolume.weight = 0f;

        if (paranoidVolume != null)
        {
            paranoidVolume.weight = 0f;
            if (paranoidVolume.profile != null)
            {
                if (!paranoidVolume.profile.TryGet(out paranoidVignetteComp))
                    paranoidVignetteComp = paranoidVolume.profile.Add<Vignette>(true);

                if (!paranoidVolume.profile.TryGet(out paranoidColorComp))
                    paranoidColorComp = paranoidVolume.profile.Add<ColorAdjustments>(true);
            }
        }

        if (shroomsVolume != null)
        {
            shroomsVolume.weight = 0f;
            if (shroomsVolume.profile != null)
                shroomsVolume.profile.TryGet(out shroomsColor);
        }

        if (migraineMaskObject != null) migraineMaskObject.SetActive(false);
        if (macularScotoma != null) macularScotoma.SetIntensity(0f);

        AkinetopsiaRenderFeature.isGlobalActive = false;
        AkinetopsiaRenderFeature.effectIntensity = 0f;
        IsParanoidGlobalActive = false;
        IsPsychosisGlobalActive = false;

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
            case CannabisDefectId: isCannabisActive = true; break;
            case 5: isHyperopiaActive = true; break;
            case 6:
                isShroomsActive = true;
                if (shroomsVolume) shroomsVolume.weight = GalleryWeight;
                break;
            case HomonymousHemianopiaController.Mode:
                hemianopiaActive = true;
                if (hemianopia) hemianopia.enabled = true;
                break;
            case SimultanagnosiaController.Mode:
                simultanagnosiaActive = true;
                if (simultanagnosia) simultanagnosia.enabled = true;
                break;
            case RiddochModeController.Mode:
                riddochActive = true;
                if (riddoch) riddoch.enabled = true;
                break;
            case AkinetopsiaMode.Mode:
                useObjectSampling = true;
                isAkinetopsiaActive = true;
                break;
            case 8: isMacularActive = true; break;
            case GroupDefectId:
                isParanoidActive = true;
                IsParanoidGlobalActive = true;
                // 進遊戲時立即設定初始四周暗角與低飽和度，避免第一幀全亮
                currentParanoidVignette = .19f;
                currentParanoidExposure = -.06f;
                if (paranoidVolume != null) paranoidVolume.weight = 1f;
                ApplyParanoidOverridesImmediate();
                break;
            case PsychosisDefectId:
                isPsychosisActive = true;
                IsPsychosisGlobalActive = true;
                break;
        }

        ApplyPsychosisModeState(isPsychosisActive);
        if (cannabis && cannabis.enabled != isCannabisActive) cannabis.enabled = isCannabisActive;
    }

    void OnDisable()
    {
        if (riddoch) riddoch.enabled = false;
        if (simultanagnosia) simultanagnosia.enabled = false;
        if (hemianopia) hemianopia.enabled = false;
        if (cannabis) cannabis.enabled = false;
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        hyperopiaWeight = 0f;
        IsParanoidGlobalActive = false;
        IsPsychosisGlobalActive = false;
        ApplyPsychosisModeState(false);
        AkinetopsiaRenderFeature.isGlobalActive = false;
        AkinetopsiaRenderFeature.effectIntensity = 0f;
        VisualAfterimageRenderFeature.prepareHistory = false;
        VisualAfterimageRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.trailIntensity = 0f;
    }

    void OnDestroy()
    {
        if (hyperopiaBlurMaterial != null)
        {
            CoreUtils.Destroy(hyperopiaBlurMaterial);
            hyperopiaBlurMaterial = null;
        }
    }

    void Update()
    {
        IsParanoidGlobalActive = isParanoidActive;
        IsPsychosisGlobalActive = isPsychosisActive;
        ApplyPsychosisModeState(isPsychosisActive);
        if (cannabis && cannabis.enabled != isCannabisActive) cannabis.enabled = isCannabisActive;

        UpdateVolumeWeight(colorBlindVolume, isColorBlindActive);
        UpdateVolumeWeight(myopiaVolume, isMyopiaActive);
        UpdateVolumeWeight(migraineVolume, isMigraineActive);
        float targetHyperopia = isHyperopiaActive ? 1.0f : 0.0f;
        hyperopiaWeight = Mathf.MoveTowards(hyperopiaWeight, targetHyperopia, transitionSpeed * Time.deltaTime);
        if (hyperopiaVolume != null) hyperopiaVolume.weight = hyperopiaWeight;
        UpdateVolumeWeight(shroomsVolume, isShroomsActive, GalleryWeight);
        UpdateVolumeWeight(paranoidVolume, isParanoidActive);

        if (PerceptualAudioManager.Instance != null)
        {
            if (isParanoidActive)
                PerceptualAudioManager.Instance.SetDefectId(9);
            else if (isPsychosisActive)
                PerceptualAudioManager.Instance.SetDefectId(PsychosisDefectId);
            else if (isCannabisActive)
                PerceptualAudioManager.Instance.SetDefectId(4);
            else if (isShroomsActive)
                PerceptualAudioManager.Instance.SetDefectId(6);
            else if (isMigraineActive)
                PerceptualAudioManager.Instance.SetDefectId(3);
            else
                PerceptualAudioManager.Instance.SetDefectId(0);
        }

        UpdateParanoidVisualStages();

        // 模式 7 保留即時相機。其他模式的開發用 P 鍵仍可測試原來的全畫面特效。
        float targetAkinetopsia = isAkinetopsiaActive && !useObjectSampling ? 1.0f : 0.0f;
        akinetopsiaWeight = Mathf.MoveTowards(akinetopsiaWeight, targetAkinetopsia, transitionSpeed * Time.deltaTime);
        AkinetopsiaRenderFeature.isGlobalActive = akinetopsiaWeight > 0.01f;
        AkinetopsiaRenderFeature.effectIntensity = akinetopsiaWeight;

        float targetMacular = isMacularActive ? 1.0f : 0.0f;
        macularWeight = Mathf.MoveTowards(macularWeight, targetMacular, transitionSpeed * Time.deltaTime);
        if (macularVolume != null) macularVolume.weight = macularWeight;
        if (macularScotoma != null) macularScotoma.SetIntensity(macularWeight);

        float currentTargetFOV = baseFOV;
        Vector3 currentLocalPos = Vector3.zero;

        if (!isShroomsActive)
        {
            VisualAfterimageRenderFeature.isGlobalActive = false;
            VisualAfterimageRenderFeature.trailIntensity = 0f;
        }

        if (shroomsVolume != null && shroomsVolume.weight > 0.01f)
        {
            // 速度切換時持續累加相位。使用整局時間乘新速度會把色相和形變瞬間跳到別處。
            float dt = Mathf.Min(Time.deltaTime, .067f);
            BreathPhase = Mathf.Repeat(BreathPhase + dt * shroomBreatheSpeed, 8 * Mathf.PI);
            huePhase = Mathf.Repeat(huePhase + dt * shroomHueSpeed, 2 * Mathf.PI);
            currentTargetFOV += Mathf.Sin(BreathPhase) * shroomFovAmplitude * shroomsVolume.weight;

            if (shroomsColor != null)
            {
                shroomsColor.hueShift.value = Mathf.Sin(huePhase) * 180f * shroomsVolume.weight;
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
            if (Keyboard.current.kKey.wasPressedThisFrame) ToggleCannabis();
            if (Keyboard.current.hKey.wasPressedThisFrame) ToggleHyperopia();
            if (Keyboard.current.sKey.wasPressedThisFrame && PlayerPrefs.GetInt("SelectedDefect", 0) != PsychedelicMushroomManager.Mode) ToggleShrooms();
            if (Keyboard.current.pKey.wasPressedThisFrame) ToggleAkinetopsia();
            if (Keyboard.current.bKey.wasPressedThisFrame) ToggleMacularDegeneration();
            if (Keyboard.current.oKey.wasPressedThisFrame) ToggleParanoid();
        }
    }

    private void UpdateParanoidVisualStages()
    {
        if (paranoidVolume == null || !isParanoidActive) return;
        if (GroupHeartbeat)
        {
            currentParanoidVignette = GroupHeartbeat.Vignette;
            currentParanoidExposure = -.06f - .22f * GroupHeartbeat.Intensity;
            ApplyParanoidOverridesImmediate();
            return;
        }

        PerceptualAudioManager.ParanoidWhisperStage stage = (PerceptualAudioManager.Instance != null)
            ? PerceptualAudioManager.Instance.CurrentWhisperStage
            : PerceptualAudioManager.ParanoidWhisperStage.Mild;

        float targetVignette;
        float targetExposure;

        switch (stage)
        {
            case PerceptualAudioManager.ParanoidWhisperStage.Muted:
                // 完成第 6 階段後的寧靜狀態：四周暗角與曝光壓抑完全消散，但保留低飽和度
                targetVignette = 0f;
                targetExposure = 0f;
                break;

            case PerceptualAudioManager.ParanoidWhisperStage.Severe:
                // 嚴重狀態（事件腳本回歸）：暗角強烈收緊並帶微幅心跳脈動
                float pulse = Mathf.Sin(Time.time * 3.2f) * 0.035f;
                targetVignette = Mathf.Clamp01(paranoidSevereVignette + pulse);
                targetExposure = paranoidSevereExposure;
                break;

            case PerceptualAudioManager.ParanoidWhisperStage.Mild:
            case PerceptualAudioManager.ParanoidWhisperStage.Escalating:
            default:
                targetVignette = paranoidNormalVignette;
                targetExposure = paranoidNormalExposure;
                break;
        }

        float step = transitionSpeed * 0.65f * Time.deltaTime;
        currentParanoidVignette = Mathf.MoveTowards(currentParanoidVignette, targetVignette, step);
        currentParanoidExposure = Mathf.MoveTowards(currentParanoidExposure, targetExposure, step);

        ApplyParanoidOverridesImmediate();
    }

    private void ApplyPsychosisModeState(bool active)
    {
        if (psychosisComponentsInitialized && psychosisComponentsActive == active) return;
        psychosisComponentsActive = active;
        psychosisComponentsInitialized = true;
        if (lostUsbTask != null)
            lostUsbTask.enabled = active && PlayerPrefs.GetInt("SelectedDefect", 0) == PsychosisDefectId;
    }

    private void ApplyParanoidOverridesImmediate()
    {
        if (paranoidVignetteComp != null)
        {
            paranoidVignetteComp.color.Override(Color.black);
            paranoidVignetteComp.intensity.Override(currentParanoidVignette);
            paranoidVignetteComp.smoothness.Override(paranoidVignetteSmoothness);
        }

        if (paranoidColorComp != null)
        {
            paranoidColorComp.saturation.Override(GroupHeartbeat ? -12f - 22f * GroupHeartbeat.Intensity : paranoidBaseSaturation);
            paranoidColorComp.postExposure.Override(currentParanoidExposure);
        }
    }

    private bool EnsureHyperopiaPass()
    {
        if (hyperopiaBlurMaterial == null)
        {
            Shader shader = Resources.Load<Shader>("Shaders/HyperopiaBlur");
            if (shader == null)
                shader = Shader.Find("Hidden/Custom/HyperopiaBlur");
            if (shader == null)
                return false;

            hyperopiaBlurMaterial = CoreUtils.CreateEngineMaterial(shader);
        }

        if (hyperopiaBlurPass == null)
            hyperopiaBlurPass = new HyperopiaBlurPass();

        return hyperopiaBlurMaterial != null;
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (hyperopiaWeight <= 0.001f || camera == null || camera.cameraType != CameraType.Game)
            return;

        if (mainCamera != null && camera != mainCamera && !camera.stereoEnabled)
            return;

        if (!EnsureHyperopiaPass())
            return;

        float farRadius = Mathf.Max(0f, hyperopiaFarBlurRadius);
        float nearRadius = Mathf.Max(farRadius, hyperopiaNearBlurRadius);
        float nearDist = Mathf.Max(0.1f, hyperopiaNearDistance);
        float farDist = Mathf.Max(nearDist + 0.1f, hyperopiaFarDistance);

        hyperopiaBlurPass.Setup(
            hyperopiaBlurMaterial,
            hyperopiaWeight,
            farRadius,
            nearRadius,
            nearDist,
            farDist);

        UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
        if (cameraData != null && cameraData.scriptableRenderer != null)
        {
            cameraData.scriptableRenderer.EnqueuePass(hyperopiaBlurPass);
        }
    }

    private void UpdateVolumeWeight(Volume vol, bool isActive, float intensity = 1f)
    {
        if (vol != null)
        {
            float targetWeight = isActive ? intensity : 0.0f;
            vol.weight = Mathf.MoveTowards(vol.weight, targetWeight, transitionSpeed * Time.deltaTime);
        }
    }

    public void ToggleColorBlind() => isColorBlindActive = !isColorBlindActive;
    public void ToggleMyopia() => isMyopiaActive = !isMyopiaActive;
    public void ToggleHyperopia() => isHyperopiaActive = !isHyperopiaActive;
    public void ToggleCannabis() => isCannabisActive = !isCannabisActive;
    public void ToggleShrooms() => isShroomsActive = !isShroomsActive;
    public void ToggleAkinetopsia() => isAkinetopsiaActive = !isAkinetopsiaActive;
    public void ToggleMacularDegeneration() => isMacularActive = !isMacularActive;
    public void ToggleParanoid() => isParanoidActive = !isParanoidActive;
    public void TogglePsychosis() => isPsychosisActive = !isPsychosisActive;

    public void ToggleMigraineAura()
    {
        isMigraineActive = !isMigraineActive;
        if (migraineMaskObject != null) migraineMaskObject.SetActive(isMigraineActive);
    }

    public void ResetAllEffects()
    {
        riddochActive = false;
        simultanagnosiaActive = false;
        hemianopiaActive = false;
        if (riddoch) riddoch.enabled = false;
        if (simultanagnosia) simultanagnosia.enabled = false;
        if (hemianopia) hemianopia.enabled = false;
        isColorBlindActive = false;
        isMyopiaActive = false;
        isMigraineActive = false;
        isCannabisActive = false;
        if (cannabis) cannabis.enabled = false;
        isHyperopiaActive = false;
        isShroomsActive = false;
        isAkinetopsiaActive = false;
        isMacularActive = false;
        isParanoidActive = false;
        isPsychosisActive = false;
        IsParanoidGlobalActive = false;
        IsPsychosisGlobalActive = false;
        ApplyPsychosisModeState(false);
        hyperopiaWeight = 0f;
        if (hyperopiaVolume != null) hyperopiaVolume.weight = 0f;
        akinetopsiaWeight = 0f;
        macularWeight = 0f;
        currentParanoidVignette = 0f;
        currentParanoidExposure = 0f;
        AkinetopsiaRenderFeature.isGlobalActive = false;
        AkinetopsiaRenderFeature.effectIntensity = 0f;
        VisualAfterimageRenderFeature.prepareHistory = false;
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
