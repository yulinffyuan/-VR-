using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;

[System.Serializable]
public class MushroomStagePreset
{
    [Tooltip("階段名稱")]
    public string stageTitle = "階段 I：色彩飽和躍升";

    [Header("色彩飽和度與呼吸節奏（第一階段主打）")]
    [Tooltip("整體視角色彩飽和度增量（0 為原色，+55 ~ +85 呈現極度鮮豔濃郁的迷幻色彩）")]
    [Range(-100f, 100f)]
    public float saturation = 58f;
    [Tooltip("色相流動速度（基礎約 0.5）")]
    public float hueSpeed = 0.85f;
    [Tooltip("環境呼吸頻率（基礎約 2.0）")]
    public float breatheSpeed = 2.4f;
    [Tooltip("呼吸視角縮放幅度（若 VisualEffectManager 支援此欄位則同步增強）")]
    public float fovAmplitude = 4.2f;

    [Header("視覺殘影拖尾（第二階段起開啟）")]
    [Tooltip("視覺殘影強度（0 = 無殘影；0.72 = 明顯的多重殘影拖尾；0.92 = 強烈持久殘影）")]
    [Range(0f, 1f)]
    public float afterimageIntensity = 0f;

    [Header("視野扭曲與迷幻濾鏡強度（第三、四階段逐步加劇）")]
    [Tooltip("基礎視野畸變強度（正值為中心凸起放大扭曲，負值為向內凹陷拉扯）")]
    [Range(-1f, 1f)]
    public float lensDistortionIntensity = 0.14f;
    [Tooltip("視野波浪蠕動幅度（讓牆壁與地磚隨時間產生液態彎曲）")]
    [Range(0f, 0.4f)]
    public float distortionWaveAmplitude = 0.04f;
    [Tooltip("畫面縮放補償（畸變變強時略微縮小至 0.88~0.98，避免螢幕四角出現黑邊）")]
    [Range(0.75f, 1.05f)]
    public float lensScale = 0.98f;
    [Tooltip("邊緣色散強度")]
    [Range(0f, 1f)]
    public float chromaticAberration = 0.45f;
    [Tooltip("泛光邊界消融強度")]
    [Range(0f, 5f)]
    public float bloomIntensity = 1.5f;

    [Header("完成本階段後的對話與配音（可留空）")]
    public List<DialogueLine> stageDialogue = new List<DialogueLine>();
}

// 沿用場景既有的腳本 GUID、四段濾鏡、語音與事件引用。
public class PsychedelicMushroomManager : MonoBehaviour
{
    [System.Serializable]
    public sealed class PaintingSettings
    {
        public string prompt = "仔細觀察";
        [Range(.2f, 10)] public float gazeSeconds = 3;
        [Range(0, .1f)] public float breath = .036f;
        [Range(.1f, 4)] public float breathSpeed = 1.55f;
        [Range(0, .08f)] public float paintDrift = .019f;
        [Range(0, 1)] public float idleStrength = .14f;
    }

    [System.Serializable]
    public sealed class TrailSettings
    {
        public string prompt = "觸碰圖案";
        [Tooltip("三個必經點與互動圖案的世界 X 座標，由東向西依序遞減。")]
        public Vector3 checkpoints = new Vector3(-36, -42, -48);
        public float sealX = -51.4f;
        [Range(.6f, 2)] public float sealRadius = 1.25f;
        [Range(.4f, 2.2f)] public float halfWidth = 1.28f;
        [Range(.3f, 3)] public float patternDensity = 1.15f;
        [Range(1, 12)] public float spreadSpeed = 5;
        [Range(0, 1)] public float opacity = .88f;
        [Min(0)] public float guideDelay = 6;
        public Color amber = new Color(1,.65f,.055f);
        public Color azure = new Color(.02f,.68f,1);
    }

    [System.Serializable]
    public sealed class PassageSettings
    {
        [Tooltip("西廊世界 X 座標，開始位置須在地紋之後，結束位置在獅子畫之前。")]
        public float startX = -54, endX = -82;
        [Range(0, 1.5f)] public float flowSpeed = .8f;
        [Range(0, 1)] public float contrast = .54f;
        [Range(0, .85f)] public float recession = .56f;
        [Range(0, 1)] public float vrStrength = .48f;
    }

    [System.Serializable]
    public sealed class FinaleSettings
    {
        public string prompt = "觸碰畫作";
        [Range(2, 24)] public float floodSeconds = 8;
        [Range(0, .09f)] public float maneMotion = .046f;
        [Range(.1f, 4)] public float speed = 1.4f;
        [Range(0, 1)] public float eyeStability = .98f;
        [Range(0, 1)] public float coverage = .89f;
        [Range(.4f, 2)] public float ribbonDensity = 1;
    }

    [Header("LSD｜西廊場景綁定")]
    public SpriteRenderer abstractPainting, lionPainting;
    public MeshFilter passageMesh;
    public GazeInteractor gaze;
    public Shader galleryShader;
    public VisualEffectManager visualEffectManager;
    public TextMeshProUGUI progressPromptText;
    [InspectorName("I　畫作呼吸")] public PaintingSettings painting = new();
    [InspectorName("II　地面幻紋")] public TrailSettings trail = new();
    [InspectorName("III　長廊延伸")] public PassageSettings passage = new();
    [InspectorName("IV　色彩回流")] public FinaleSettings finale = new();

    [Header("LSD｜進場與效能")]
    [Tooltip("進場時套用第一階段的比例。首次凝視時平滑上升至完整強度。")]
    [Range(0f, .6f)] public float entryIntensity = .25f;
    [Tooltip("僅縮小殘影歷史緩衝，不改變主畫面解析度。0.5 表示寬高各半，1 為原解析度。")]
    [Range(.35f, 1f)] public float historyScale = .5f;

    [Header("各階段全域濾鏡及對話｜依序 I 到 IV")]
    [Range(.1f, 6)] public float stageTransitionSpeed = 1.6f;
    public List<MushroomStagePreset> stagePresets = new();
    [Header("選填音效與事件")]
    public AudioSource audioSource;
    [InspectorName("互動音效")] public AudioClip collectClip;
    [InspectorName("階段音效")] public AudioClip stageUpClip;
    public UnityEvent onStageIncreased;
    [InspectorName("完成展演")] public UnityEvent onAllMushroomsCollected;

    internal const int Mode = 6;
    private TaskManager tasks;
    private LsdGalleryVisuals visuals;
    private Transform eye, waypoint;
    private InteractableObject art, seal, lion;
    private BoxCollider artBox, sealBox;
    private bool ready;
    private float attention;
    private int currentStageIndex = -1, checkpoint, lastProgress = -1;
    private bool observing, speaking, flooding, committed;
    private float watched, trailTime, idle, flow, lastX, flood, activation;
    private int Step => tasks ? tasks.CurrentStepIndex : -1;
    private float Center => lionPainting.transform.position.z;
    private bool VR => GameModeManager.Instance && GameModeManager.Instance.RightEyeCamera;
    private bool InHall => Mathf.Abs(eye.position.z - Center) < 2.46f;
    private bool Blocked => Time.timeScale <= 0 || speaking || DialogueManager.IsDialogueOpen;

    private void Awake()
    {
        // 保留原場景的四個舊物件與引用，所有模式均停用舊採集互動。
        foreach (Transform child in transform) child.gameObject.SetActive(false);
        if (progressPromptText) progressPromptText.text = "";
        if (PlayerPrefs.GetInt("SelectedDefect", 0) != Mode) enabled = false;
        else if (visualEffectManager) visualEffectManager.GalleryWeight = entryIntensity;
    }

    private void Start()
    {
        tasks = TaskManager.Instance;
        if (!gaze) gaze = FindAnyObjectByType<GazeInteractor>(FindObjectsInactive.Include);
        if (!tasks || !gaze || !abstractPainting || !lionPainting || !passageMesh ||
            !galleryShader || !visualEffectManager || stagePresets.Count != 4)
        {
            Debug.LogError("LSD 西廊缺少場景引用或四段設定。", this);
            enabled = false;
            return;
        }
        eye = gaze.transform;
        lastX = eye.position.x;
        visualEffectManager.GalleryWeight = entryIntensity;
        CacheBaselineVisualSettings();
        visuals = new LsdGalleryVisuals(this);
        waypoint = new GameObject("LSD 導引").transform;
        waypoint.SetParent(transform, false);
        art = MakeTarget("抽象畫", abstractPainting.bounds.center,
            abstractPainting.bounds.size + new Vector3(0,0,.05f), painting.prompt);
        artBox = art.GetComponent<BoxCollider>();
        lion = MakeTarget("獅子畫", lionPainting.bounds.center,
            lionPainting.bounds.size + new Vector3(.05f,0,0), finale.prompt);
        seal = MakeTarget("地紋中心", new Vector3(trail.sealX, -.01f, Center),
            new Vector3(2*trail.sealRadius,.04f,2*trail.sealRadius), trail.prompt);
        sealBox = seal.GetComponent<BoxCollider>();
    }

    private InteractableObject MakeTarget(string label, Vector3 center, Vector3 size, string prompt)
    {
        var obj = new GameObject(label);
        obj.layer = LayerMask.NameToLayer("Interactable");
        obj.transform.SetParent(transform, false);
        obj.transform.position = center;
        obj.AddComponent<BoxCollider>().size = size;
        var target = obj.AddComponent<InteractableObject>();
        target.defaultPrompt = prompt;
        target.RuntimeInteraction = Interact;
        obj.SetActive(false);
        return target;
    }

    private void Enter(int index)
    {
        idle = 0;
        lastProgress = -1;
        if (progressPromptText) progressPromptText.text = "";
        if (index == 0)
        {
            art.gameObject.SetActive(true);
            Guide(art.transform.position + Vector3.up * 1.45f);
        }
        else if (index == 1)
        {
            Guide(null);
            SetStage(1);
        }
        else if (index == 2)
            Guide(new Vector3(passage.startX,1.45f,Center));
        else if (index == 3)
        {
            lion.gameObject.SetActive(true);
            Guide(lion.transform.position + Vector3.up * 1.6f);
        }
    }

    private void Guide(Vector3? position)
    {
        var step = tasks.GetCurrentStepData();
        if (step == null) return;
        if (position.HasValue) waypoint.position = position.Value;
        step.waypointTarget = position.HasValue ? waypoint : null;
        step.showThroughWallGuide = position.HasValue;
    }

    private void Interact(InteractableObject target)
    {
        if (Blocked || !DialogueManager.CanStartNewDialogue || !InHall) return;
        if (Step == 0 && target == art && !observing)
        {
            observing = true;
            art.SetInteractable(false);
            Guide(null);
            SetStage(0);
        }
        else if (Step == 1 && target == seal && checkpoint == 3)
        {
            seal.gameObject.SetActive(false);
            Guide(null);
            Speak(1);
        }
        else if (Step == 3 && target == lion && !flooding)
        {
            lion.gameObject.SetActive(false);
            flooding = true;
            Guide(null);
            SetStage(3);
        }
        else return;
        PlaySound(collectClip);
    }

    private void SetStage(int index)
    {
        currentStageIndex = index;
        PlaySound(stageUpClip);
        onStageIncreased?.Invoke();
    }

    private void Speak(int index)
    {
        if (speaking || committed || Step != index) return;
        speaking = true;
        if (progressPromptText) progressPromptText.text = "";
        void Finish()
        {
            if (!this || !enabled || !tasks || Step != index) return;
            speaking = false;
            if (index == 3) committed = true;
            tasks.CompleteGalleryStep(index);
            if (index < 3) Enter(index + 1);
            else onAllMushroomsCollected?.Invoke();
        }
        var lines = stagePresets[index].stageDialogue;
        if (lines != null && lines.Count > 0 && DialogueManager.Instance)
            DialogueManager.Instance.StartDialogue(lines, Finish);
        else Finish();
    }

    private void Update()
    {
        if (visuals == null || !eye || !tasks) return;
        // 場景物件的 Start 順序不固定，等 TaskManager 載入本次任務再註冊第一個導引。
        if (!ready)
        {
            if (tasks.GetCurrentStepData() == null) return;
            Enter(0);
            ready = true;
        }
        float dt = Time.deltaTime;
        float x = eye.position.x;
        float travel = Mathf.Clamp(lastX - x, 0, 12 * dt);
        float previousX = lastX;
        lastX = x;
        if (dt <= 0) return;
        if (!Blocked && Step >= 0)
        {
            switch (Step)
            {
                case 0:
                    if (!observing) break;
                    bool focused = InHall && artBox.Raycast(new Ray(eye.position,eye.forward), out _, gaze.interactDistance + gaze.gazeRadius);
                    if (focused) watched += dt;
                    attention = Mathf.MoveTowards(attention, focused ? 1 : 0, dt * 2);
                    activation = Mathf.Clamp01(watched / Mathf.Max(.2f,painting.gazeSeconds));
                    int percent = Mathf.FloorToInt(activation*100);
                    if (progressPromptText && lastProgress != percent)
                        progressPromptText.SetText("凝視畫作　{0}%", percent);
                    lastProgress = percent;
                    if (focused) { idle = 0; Guide(null); }
                    else if ((idle += dt) > 2f) Guide(art.transform.position + Vector3.up * 1.45f);
                    if (activation >= 1 && DialogueManager.CanStartNewDialogue)
                    {
                        art.gameObject.SetActive(false);
                        Guide(null);
                        Speak(0);
                    }
                    break;
                case 1: UpdateTrail(dt, previousX, x); break;
                case 2:
                    if (!InHall)
                    {
                        Guide(new Vector3(passage.startX,1.45f,Center));
                        break;
                    }
                    if (x <= passage.startX && currentStageIndex < 2) SetStage(2);
                    if (currentStageIndex == 2)
                    {
                        Guide(null);
                        flow += travel * passage.flowSpeed;
                        if (x <= passage.endX && DialogueManager.CanStartNewDialogue) Speak(2);
                    }
                    break;
                case 3:
                    if (!flooding) break;
                    flood = Mathf.Min(1, flood + dt / Mathf.Max(2,finale.floodSeconds));
                    if (flood >= 1 && DialogueManager.CanStartNewDialogue) Speak(3);
                    break;
            }
        }
        if (currentStageIndex >= 1) trailTime += dt;
        bool vr = VR;
        float strength = vr ? passage.vrStrength : 1;
        float along = Mathf.InverseLerp(passage.startX, passage.endX, x);
        float stretch = Step == 2 && currentStageIndex == 2 && InHall ?
            Mathf.SmoothStep(0,1,along*2) * Mathf.SmoothStep(0,1,(1-along)*4) * strength : 0;
        // 先以低權重套用 I 的濾鏡。凝視進度只改變權重，不會提早觸發任務或對話。
        visualEffectManager.GalleryWeight = currentStageIndex < 1
            ? Mathf.SmoothStep(entryIntensity, 1, activation) : 1;
        VisualAfterimageRenderFeature.prepareHistory = visualEffectManager.GalleryActive;
        VisualAfterimageRenderFeature.historyScale = historyScale;
        float localStrength = currentStageIndex < 1 ? activation * attention : 1;
        visuals.Draw(eye.position, localStrength, trailTime, flow, stretch, flood, visualEffectManager.GalleryActive);
        if (!visualEffectManager.GalleryActive) return;
        ReadStage(Mathf.Max(0, currentStageIndex));
        targetFovAmplitude *= vr ? 0 : 1;
        targetDistortionIntensity *= strength;
        targetDistortionWave *= strength;
        targetAfterimage *= vr ? .72f : 1;
        BlendVisuals();
    }

    private void UpdateTrail(float dt, float previousX, float x)
    {
        idle += dt;
        Vector3 center = new Vector3(trail.sealX,-.01f,Center);
        Vector3 size = new Vector3(2*trail.sealRadius,.04f,2*trail.sealRadius);
        if (seal.transform.position != center) seal.transform.position = center;
        if (sealBox.size != size) sealBox.size = size;
        // 走廊狹窄，跨過剖面即算通過。衝刺或低幀率也不漏算，教室內不計。
        while (checkpoint < 3 && InHall && Mathf.Min(previousX,x) <= trail.checkpoints[checkpoint]
               && Mathf.Max(previousX,x) >= trail.checkpoints[checkpoint] - .6f)
        {
            checkpoint++;
            idle = 0;
        }
        if (checkpoint == 3 && trailTime * trail.spreadSpeed >= abstractPainting.transform.position.x - trail.sealX + .8f)
        {
            if (!seal.gameObject.activeSelf) seal.gameObject.SetActive(true);
            Guide(center + Vector3.up * .65f);
        }
        else if (checkpoint < 3 && idle >= trail.guideDelay)
            Guide(new Vector3(trail.checkpoints[checkpoint],.55f,Center));
        else Guide(null);
    }

    private void OnValidate()
    {
        if (trail == null || passage == null) return;
        var points = trail.checkpoints;
        points.x = Mathf.Clamp(points.x,-46,-33);
        points.y = Mathf.Clamp(points.y,-48,points.x-.5f);
        points.z = Mathf.Clamp(points.z,-50,points.y-.5f);
        trail.checkpoints = points;
        trail.sealX = Mathf.Clamp(trail.sealX,-53,points.z-.5f);
        passage.startX = Mathf.Clamp(passage.startX,-78,trail.sealX-.5f);
        passage.endX = Mathf.Clamp(passage.endX,-87,passage.startX-2);
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource && clip) audioSource.PlayOneShot(clip);
    }

    private void OnDisable()
    {
        if (visuals == null) return;
        VisualAfterimageRenderFeature.prepareHistory = false;
        visuals.Dispose();
        visuals = null;
        if (visualEffectManager) visualEffectManager.GalleryWeight = 1;
        RestoreBaselineVisualSettings();
        if (progressPromptText) progressPromptText.text = "";
        if (waypoint) Destroy(waypoint.gameObject);
        if (art) Destroy(art.gameObject);
        if (lion) Destroy(lion.gameObject);
        if (seal) Destroy(seal.gameObject);
    }

    private float activeSaturation;
    private float activeHueSpeed;
    private float activeBreatheSpeed;
    private float activeFovAmplitude;
    private float activeAfterimage;
    private float activeDistortionIntensity;
    private float activeDistortionWave;
    private float activeLensScale = 1f;
    private float activeChromatic;
    private float activeBloom;

    // 目標數值
    private float targetSaturation;
    private float targetHueSpeed;
    private float targetBreatheSpeed;
    private float targetFovAmplitude;
    private float targetAfterimage;
    private float targetDistortionIntensity;
    private float targetDistortionWave;
    private float targetLensScale = 1f;
    private float targetChromatic;
    private float targetBloom;

    // 原始基準數值快取（離開時自動還原）
    private float baseHueSpeed;
    private float baseBreatheSpeed;
    private float baseFovAmplitude;
    private bool hasCachedBaseVfx = false;

    private ColorAdjustments shroomColorAdjustments;
    private MotionBlur shroomMotionBlur;
    private ChromaticAberration shroomChromatic;
    private LensDistortion shroomDistortion;
    private Bloom shroomBloom;

    private float origSaturation;
    private bool origSaturationOverrideState;
    private float origMotionBlurIntensity;
    private bool origMotionBlurOverrideState;
    private float origChromatic;
    private float origDistortion;
    private float origLensScale = 1f;
    private float origLensXMult = 1f;
    private float origLensYMult = 1f;
    private float origBloom;
    private bool origDistortionOverrideState;
    private bool origScaleOverrideState;
    private bool origXMultOverrideState;
    private bool origYMultOverrideState;
    private bool hasCachedVolumeOverrides = false;
    private bool origChromaticOverride, origBloomOverride;

    private void BlendVisuals()
    {
        // 指數平滑在低幀率時仍維持相同時間尺度，長幀不會一次跳完所有參數。
        float dt = 1f - Mathf.Exp(-stageTransitionSpeed * Mathf.Min(Time.deltaTime, .067f));
        activeSaturation = Mathf.Lerp(activeSaturation, targetSaturation, dt);
        activeHueSpeed = Mathf.Lerp(activeHueSpeed, targetHueSpeed, dt);
        activeBreatheSpeed = Mathf.Lerp(activeBreatheSpeed, targetBreatheSpeed, dt);
        activeFovAmplitude = Mathf.Lerp(activeFovAmplitude, targetFovAmplitude, dt);
        activeAfterimage = Mathf.Lerp(activeAfterimage, targetAfterimage, dt);
        activeDistortionIntensity = Mathf.Lerp(activeDistortionIntensity, targetDistortionIntensity, dt);
        activeDistortionWave = Mathf.Lerp(activeDistortionWave, targetDistortionWave, dt);
        activeLensScale = Mathf.Lerp(activeLensScale, targetLensScale, dt);
        activeChromatic = Mathf.Lerp(activeChromatic, targetChromatic, dt);
        activeBloom = Mathf.Lerp(activeBloom, targetBloom, dt);

        ApplyStageVisuals();
    }

    private void ReadStage(int index)
    {
        var preset = stagePresets[index];
        targetSaturation = preset.saturation;
        targetHueSpeed = preset.hueSpeed;
        targetBreatheSpeed = preset.breatheSpeed;
        targetFovAmplitude = preset.fovAmplitude;
        targetAfterimage = preset.afterimageIntensity;
        targetDistortionIntensity = preset.lensDistortionIntensity;
        targetDistortionWave = preset.distortionWaveAmplitude;
        targetLensScale = preset.lensScale;
        targetChromatic = preset.chromaticAberration;
        targetBloom = preset.bloomIntensity;
    }

    private void CacheBaselineVisualSettings()
    {
        if (visualEffectManager != null)
        {
            baseHueSpeed = visualEffectManager.shroomHueSpeed;
            baseBreatheSpeed = visualEffectManager.shroomBreatheSpeed;

            baseFovAmplitude = visualEffectManager.shroomFovAmplitude;
            hasCachedBaseVfx = true;
        }

        if (visualEffectManager != null && visualEffectManager.shroomsVolume != null && visualEffectManager.shroomsVolume.profile != null)
        {
            var profile = visualEffectManager.shroomsVolume.profile;

            if (!profile.TryGet(out shroomColorAdjustments))
            {
                shroomColorAdjustments = profile.Add<ColorAdjustments>(true);
            }

            if (shroomColorAdjustments != null)
            {
                origSaturationOverrideState = shroomColorAdjustments.saturation.overrideState;
                origSaturation = shroomColorAdjustments.saturation.value;
                shroomColorAdjustments.active = true;
                shroomColorAdjustments.saturation.overrideState = true;
            }

            if (!profile.TryGet(out shroomMotionBlur))
            {
                shroomMotionBlur = profile.Add<MotionBlur>(true);
            }

            if (shroomMotionBlur != null)
            {
                origMotionBlurOverrideState = shroomMotionBlur.intensity.overrideState;
                origMotionBlurIntensity = shroomMotionBlur.intensity.value;
                shroomMotionBlur.active = true;
                shroomMotionBlur.intensity.overrideState = true;
            }

            if (!profile.TryGet(out shroomDistortion))
            {
                shroomDistortion = profile.Add<LensDistortion>(true);
            }

            if (shroomDistortion != null)
            {
                origDistortionOverrideState = shroomDistortion.intensity.overrideState;
                origScaleOverrideState = shroomDistortion.scale.overrideState;
                origXMultOverrideState = shroomDistortion.xMultiplier.overrideState;
                origYMultOverrideState = shroomDistortion.yMultiplier.overrideState;

                origDistortion = shroomDistortion.intensity.value;
                origLensScale = shroomDistortion.scale.value;
                origLensXMult = shroomDistortion.xMultiplier.value;
                origLensYMult = shroomDistortion.yMultiplier.value;

                shroomDistortion.active = true;
                shroomDistortion.intensity.overrideState = true;
                shroomDistortion.scale.overrideState = true;
                shroomDistortion.xMultiplier.overrideState = true;
                shroomDistortion.yMultiplier.overrideState = true;
            }

            if (profile.TryGet(out shroomChromatic))
            {
                origChromaticOverride = shroomChromatic.intensity.overrideState;
                origChromatic = shroomChromatic.intensity.value;
                shroomChromatic.intensity.overrideState = true;
            }

            if (profile.TryGet(out shroomBloom))
            {
                origBloomOverride = shroomBloom.intensity.overrideState;
                origBloom = shroomBloom.intensity.value;
                shroomBloom.intensity.overrideState = true;
            }

            hasCachedVolumeOverrides = true;
        }

        activeSaturation = origSaturation;
        activeHueSpeed = baseHueSpeed;
        activeBreatheSpeed = baseBreatheSpeed;
        activeFovAmplitude = baseFovAmplitude;
        activeAfterimage = 0f;
        activeDistortionIntensity = origDistortion;
        activeDistortionWave = 0f;
        activeLensScale = origLensScale;
        activeChromatic = origChromatic;
        activeBloom = origBloom;
    }

    private void ApplyStageVisuals()
    {
        if (visualEffectManager != null && hasCachedBaseVfx)
        {
            visualEffectManager.shroomHueSpeed = activeHueSpeed;
            visualEffectManager.shroomBreatheSpeed = activeBreatheSpeed;

            visualEffectManager.shroomFovAmplitude = activeFovAmplitude;
        }

        // 套用視覺殘影（優先使用專屬 RenderGraph 殘影著色器；若尚未加入 Renderer 則自動啟用 URP MotionBlur 備援）
        float persistence = activeAfterimage * visualEffectManager.GalleryWeight;
        bool enableAfterimage = persistence > 0.01f;
        VisualAfterimageRenderFeature.isGlobalActive = enableAfterimage;
        VisualAfterimageRenderFeature.trailIntensity = persistence;
        VisualAfterimageRenderFeature.chromaticTrail = activeChromatic;

        if (hasCachedVolumeOverrides)
        {
            if (shroomColorAdjustments != null)
                shroomColorAdjustments.saturation.value = activeSaturation;

            if (shroomMotionBlur != null)
            {
                shroomMotionBlur.intensity.value = (!VisualAfterimageRenderFeature.isRendererFeaturePresent && enableAfterimage)
                    ? Mathf.Clamp01(activeAfterimage)
                    : origMotionBlurIntensity;
            }

            if (shroomDistortion != null)
            {
                float wavePulse = Mathf.Sin(visualEffectManager.BreathPhase) * activeDistortionWave;
                shroomDistortion.intensity.value = Mathf.Clamp(activeDistortionIntensity + wavePulse, -1f, 1f);
                shroomDistortion.scale.value = activeLensScale;

                float axisWarp = Mathf.Sin(visualEffectManager.BreathPhase * .75f) * (activeDistortionWave * 1.4f);
                shroomDistortion.xMultiplier.value = Mathf.Clamp(1f + axisWarp, 0.4f, 1.5f);
                shroomDistortion.yMultiplier.value = Mathf.Clamp(1f - axisWarp, 0.4f, 1.5f);
            }

            if (shroomChromatic != null)
                shroomChromatic.intensity.value = activeChromatic;

            if (shroomBloom != null)
                shroomBloom.intensity.value = activeBloom;
        }
    }

    private void RestoreBaselineVisualSettings()
    {
        VisualAfterimageRenderFeature.isGlobalActive = false;
        VisualAfterimageRenderFeature.trailIntensity = 0f;

        if (visualEffectManager != null && hasCachedBaseVfx)
        {
            visualEffectManager.shroomHueSpeed = baseHueSpeed;
            visualEffectManager.shroomBreatheSpeed = baseBreatheSpeed;

            visualEffectManager.shroomFovAmplitude = baseFovAmplitude;
        }

        if (hasCachedVolumeOverrides)
        {
            if (shroomColorAdjustments != null)
            {
                shroomColorAdjustments.saturation.value = origSaturation;
                shroomColorAdjustments.saturation.overrideState = origSaturationOverrideState;
            }

            if (shroomMotionBlur != null)
            {
                shroomMotionBlur.intensity.value = origMotionBlurIntensity;
                shroomMotionBlur.intensity.overrideState = origMotionBlurOverrideState;
            }

            if (shroomDistortion != null)
            {
                shroomDistortion.intensity.value = origDistortion;
                shroomDistortion.scale.value = origLensScale;
                shroomDistortion.xMultiplier.value = origLensXMult;
                shroomDistortion.yMultiplier.value = origLensYMult;

                shroomDistortion.intensity.overrideState = origDistortionOverrideState;
                shroomDistortion.scale.overrideState = origScaleOverrideState;
                shroomDistortion.xMultiplier.overrideState = origXMultOverrideState;
                shroomDistortion.yMultiplier.overrideState = origYMultOverrideState;
            }

            if (shroomChromatic != null)
            {
                shroomChromatic.intensity.value = origChromatic;
                shroomChromatic.intensity.overrideState = origChromaticOverride;
            }

            if (shroomBloom != null)
            {
                shroomBloom.intensity.value = origBloom;
                shroomBloom.intensity.overrideState = origBloomOverride;
            }
        }
    }

}
