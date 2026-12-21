using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class KineticStripeDisplay : MonoBehaviour
{
    [Header("1. 刺激板外觀設定（上方 + 凝視十字 ＋ 疏密光柵）")]
    [Tooltip("在 X ∈ [-2, +2] 內重複的基礎光柵週期數（預設 9 週期）")]
    [Range(4, 20)]
    public int stripeCyclesCount = 9;

    [Tooltip("光柵對比度幅度（預設 0.85）")]
    [Range(0.2f, 1.0f)]
    public float gratingContrast = 0.85f;

    [Tooltip("邊緣平滑度（預設 0.36）")]
    [Range(0.05f, 0.85f)]
    public float edgeSoftness = 0.36f;

    [Space(4)]
    [Tooltip("空間頻率調製幅度（還原左右寬、中央較密的疏密分佈）")]
    [Range(0f, 0.45f)]
    public float spatialModulationDepth = 0.26f;

    [Tooltip("勾選後，在刺激板頂端顯示白色凝視區與中央「+」字準星")]
    public bool showFixationCrossHeader = true;

    [Header("2. 四幀序列與閃現幀率設定（2 幀右移 ＋ 2 幀雙極反轉，5~10 FPS）")]
    [Tooltip("序列播放幀率（建議 5 ~ 10 FPS，預設 8 FPS）")]
    [Range(5f, 100f)]
    public float playbackFPS = 8f;

    [Tooltip("每步向右移動的週期量（預設 0.40 週期，可在 Inspector 滑桿 0.05 ~ 3.00 之間自由控制）")]
    [Range(0.05f, 3.00f)]
    public float rightStepCycles = 0.40f;

    [Tooltip("勾選後，序列的第 3、4 幀會執行雙極反轉（黑白互換）；取消則全部維持正極性連續向右")]
    public bool enableBipolarInversionPair = true;

    [Header("3. 互動問答與控制台按鈕連動")]
    public bool actualDirectionIsRight = true;
    public bool completeTaskOnCorrectAnswer = true;

    public List<DialogueLine> correctAnswerDialogue = new List<DialogueLine>
    {
        new DialogueLine { speakerName = "動力藝術組學長", content = "完全正確！這組序列先連續兩幀往<color=#5CE67A>右</color>移動，接著兩幀做<color=#FFD659>雙極反轉</color>並繼續往右移動，以 5～10 FPS 閃現時，視覺皮質對同極性邊緣的解碼會與單純向右位移產生明顯差異！" },
        new DialogueLine { speakerName = "觀察筆記", content = "【知覺解析：序列交替與雙極反轉】透過「右移影格組」與「反轉影格組」在 5～10 FPS 下的交替呈現，可以直接觀察時間極性反轉如何干擾運動整合與時空軌跡。" }
    };

    public List<DialogueLine> wrongAnswerDialogue = new List<DialogueLine>
    {
        new DialogueLine { speakerName = "動力藝術組學長", content = "盯住上方白色區域的<color=#FFD659>「+」十字準星</color>，並對照右側 x-t 圖中每一步的色塊變化，再重新判斷一次吧！" }
    };

    public UnityEvent onAnsweredCorrectly;

    private Renderer targetRenderer;
    private Material runtimeMat;
    private Texture2D displayTexture;
    private Color32[] pixelBuffer;

    private const int TexWidth = 512;
    private const int TexHeight = 256;

    private int totalFrameIndex = 0;
    private float frameTimer = 0f;
    private bool isPaused = false;
    private bool isSolved = false;

    private int lastRenderedFrame = -999;
    private bool lastRenderedBipolar = true;
    private bool lastRenderedPaused = false;
    private float lastRenderedStepCycles = -999f;

    internal float motionSampleHz;
    private float nextSample;
    public int CurrentFrameIndex => motionSampleHz > 0 && lastRenderedFrame >= 0
        ? lastRenderedFrame : totalFrameIndex;
    public float FrameTimer => frameTimer;
    public float FrameDurationSeconds => 1f / Mathf.Clamp(playbackFPS, 5f, 10f);
    public bool IsPaused => isPaused;
    public bool IsBipolarInversionEnabled => enableBipolarInversionPair;

    void Start()
    {
        targetRenderer = GetComponent<Renderer>();
        InitializeDisplayTexture();
        RenderStimulusTexture(force: true);
    }

    void OnDestroy()
    {
        if (runtimeMat != null) Destroy(runtimeMat);
        if (displayTexture != null) Destroy(displayTexture);
    }

    private void InitializeDisplayTexture()
    {
        displayTexture = new Texture2D(TexWidth, TexHeight, TextureFormat.RGBA32, false);
        displayTexture.wrapMode = TextureWrapMode.Clamp;
        displayTexture.filterMode = FilterMode.Bilinear;

        pixelBuffer = new Color32[TexWidth * TexHeight];

        if (targetRenderer != null)
        {
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            if (unlitShader == null) unlitShader = Shader.Find("Unlit/Texture");

            if (unlitShader != null)
                runtimeMat = new Material(unlitShader);
            else if (targetRenderer.sharedMaterial != null)
                runtimeMat = new Material(targetRenderer.sharedMaterial);

            if (runtimeMat != null)
            {
                runtimeMat.mainTexture = displayTexture;
                runtimeMat.mainTextureScale = Vector2.one;
                runtimeMat.mainTextureOffset = Vector2.zero;

                if (runtimeMat.HasProperty("_BaseMap"))
                {
                    runtimeMat.SetTexture("_BaseMap", displayTexture);
                    runtimeMat.SetTextureScale("_BaseMap", Vector2.one);
                    runtimeMat.SetTextureOffset("_BaseMap", Vector2.zero);
                }

                if (runtimeMat.HasProperty("_BaseColor"))
                    runtimeMat.SetColor("_BaseColor", Color.white);
                if (runtimeMat.HasProperty("_Color"))
                    runtimeMat.SetColor("_Color", Color.white);

                if (runtimeMat.HasProperty("_Cull"))
                    runtimeMat.SetFloat("_Cull", 0f);

                targetRenderer.material = runtimeMat;
            }
        }
    }

    void Update()
    {
        if (!isPaused && Time.timeScale > 0f)
        {
            float fps = Mathf.Clamp(playbackFPS, 5f, 10f);
            float frameInterval = 1f / fps;
            frameTimer += Time.deltaTime;
            while (frameTimer >= frameInterval)
            {
                frameTimer -= frameInterval;
                totalFrameIndex++;
            }
        }

        // 當使用者在 Inspector 拖曳 Right Step Cycles 或其他參數時，立即強制重繪
        bool paramChanged = !Mathf.Approximately(rightStepCycles, lastRenderedStepCycles) ||
                            enableBipolarInversionPair != lastRenderedBipolar ||
                            isPaused != lastRenderedPaused;

        if (paramChanged || motionSampleHz <= 0 ||
            AkinetopsiaMode.Due(Time.time, motionSampleHz, ref nextSample))
            RenderStimulusTexture(force: paramChanged);
    }

    public void GetSequenceFrameState(int absFrame, out int rightDisplacementStep, out bool isBipolarInverted)
    {
        int wrappedFrame = Mathf.Max(0, absFrame);
        rightDisplacementStep = wrappedFrame;
        int slotInFour = wrappedFrame % 4;
        isBipolarInverted = enableBipolarInversionPair && (slotInFour >= 2);
    }

    private void RenderStimulusTexture(bool force)
    {
        if (displayTexture == null || pixelBuffer == null) return;

        if (!force &&
            totalFrameIndex == lastRenderedFrame &&
            enableBipolarInversionPair == lastRenderedBipolar &&
            isPaused == lastRenderedPaused &&
            Mathf.Approximately(rightStepCycles, lastRenderedStepCycles))
        {
            return;
        }

        lastRenderedFrame = totalFrameIndex;
        lastRenderedBipolar = enableBipolarInversionPair;
        lastRenderedPaused = isPaused;
        lastRenderedStepCycles = rightStepCycles;

        int headerHeight = showFixationCrossHeader ? Mathf.RoundToInt(TexHeight * 0.17f) : 0;
        int gratingHeight = TexHeight - headerHeight;

        GetSequenceFrameState(totalFrameIndex, out int dispStep, out bool invertPolarity);

        Color32[] gratingRow = new Color32[TexWidth];
        for (int x = 0; x < TexWidth; x++)
        {
            float lum = EvaluateLuminanceAtFrame((x + 0.5f) / TexWidth, dispStep, invertPolarity);
            byte gray = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 255f), 0, 255);
            gratingRow[x] = new Color32(gray, gray, gray, 255);
        }

        for (int y = 0; y < gratingHeight; y++)
        {
            System.Array.Copy(gratingRow, 0, pixelBuffer, y * TexWidth, TexWidth);
        }

        if (headerHeight > 0)
        {
            Color32 headerBg = new Color32(246, 248, 250, 255);
            Color32 dividerCol = new Color32(215, 220, 226, 255);
            Color32 crossCol = new Color32(55, 65, 78, 255);

            for (int y = gratingHeight; y < TexHeight; y++)
            {
                int rowStart = y * TexWidth;
                Color32 rowFill = (y == gratingHeight) ? dividerCol : headerBg;
                for (int x = 0; x < TexWidth; x++)
                    pixelBuffer[rowStart + x] = rowFill;
            }

            int cx = TexWidth / 2;
            int cy = gratingHeight + headerHeight / 2;
            int armLen = Mathf.Max(6, headerHeight / 4);

            for (int dx = -armLen; dx <= armLen; dx++)
            {
                pixelBuffer[cy * TexWidth + (cx + dx)] = crossCol;
                pixelBuffer[(cy - 1) * TexWidth + (cx + dx)] = crossCol;
            }
            for (int dy = -armLen; dy <= armLen; dy++)
            {
                pixelBuffer[(cy + dy) * TexWidth + cx] = crossCol;
                pixelBuffer[(cy + dy) * TexWidth + (cx - 1)] = crossCol;
            }
        }

        if (isPaused)
        {
            DrawPauseBadgeOverlay(TexWidth / 2, gratingHeight / 2, Mathf.RoundToInt(gratingHeight * 0.22f));
        }

        displayTexture.SetPixels32(pixelBuffer);
        displayTexture.Apply(false);
    }

    public float EvaluateLuminanceAtFrame(float normX, int rightDisplacementStep, bool invertPolarity)
    {
        float xDeg = Mathf.Lerp(-2f, 2f, normX);

        float baseCycles = (xDeg + 2.0f) * (stripeCyclesCount / 4.0f) - 0.04f;
        float modAngle = 2f * Mathf.PI * (xDeg + 0.35f) / 2.6f;
        float modulatedCycles = baseCycles - spatialModulationDepth * Mathf.Sin(modAngle);

        // 向右移動（+X）：相位隨位移步數往負方向推進
        float totalPhaseCycles = modulatedCycles - rightDisplacementStep * rightStepCycles;

        float wave = Mathf.Cos(totalPhaseCycles * 2f * Mathf.PI) + 0.14f;
        float k = 1.0f / Mathf.Max(0.12f, edgeSoftness * 0.55f);
        float shaped = (float)System.Math.Tanh(wave * k);

        if (invertPolarity)
            shaped = -shaped;

        float normalizedSignal = gratingContrast * shaped;
        return Mathf.Clamp01(0.56f + 0.44f * normalizedSignal);
    }

    private void DrawPauseBadgeOverlay(int cx, int cy, int radius)
    {
        int rSq = radius * radius;
        int barHalfW = Mathf.Max(2, radius / 7);
        int barOffset = Mathf.Max(4, radius / 3);
        int barHalfH = Mathf.RoundToInt(radius * 0.45f);

        for (int dy = -radius; dy <= radius; dy++)
        {
            int py = cy + dy;
            if (py < 0 || py >= TexHeight) continue;

            for (int dx = -radius; dx <= radius; dx++)
            {
                int px = cx + dx;
                if (px < 0 || px >= TexWidth) continue;

                int distSq = dx * dx + dy * dy;
                if (distSq > rSq) continue;

                int idx = py * TexWidth + px;
                Color32 src = pixelBuffer[idx];
                byte r = (byte)(src.r * 0.45f + 22);
                byte g = (byte)(src.g * 0.45f + 22);
                byte b = (byte)(src.b * 0.45f + 24);
                pixelBuffer[idx] = new Color32(r, g, b, 255);

                bool inLeftBar = Mathf.Abs(dx + barOffset) <= barHalfW && Mathf.Abs(dy) <= barHalfH;
                bool inRightBar = Mathf.Abs(dx - barOffset) <= barHalfW && Mathf.Abs(dy) <= barHalfH;
                if (inLeftBar || inRightBar)
                {
                    bool onBorder = Mathf.Abs(Mathf.Abs(dx + barOffset) - barHalfW) == 0 ||
                                    Mathf.Abs(Mathf.Abs(dx - barOffset) - barHalfW) == 0 ||
                                    Mathf.Abs(Mathf.Abs(dy) - barHalfH) == 0;
                    if (onBorder)
                        pixelBuffer[idx] = new Color32(250, 250, 250, 255);
                }
            }
        }
    }

    // --- 供程式碼或按鈕呼叫的即時控制方法 ---

    public void SetRightStepCycles(float newCycles)
    {
        rightStepCycles = Mathf.Clamp(newCycles, 0.05f, 1.00f);
        RenderStimulusTexture(force: true);
    }

    public void IncreaseRightStepAmplitude(float delta = 0.05f)
    {
        SetRightStepCycles(rightStepCycles + delta);
    }

    public void DecreaseRightStepAmplitude(float delta = 0.05f)
    {
        SetRightStepCycles(rightStepCycles - delta);
    }

    public void ToggleReversePhiContrast()
    {
        enableBipolarInversionPair = !enableBipolarInversionPair;
        RenderStimulusTexture(force: true);
    }

    public void TogglePause()
    {
        isPaused = !isPaused;
        RenderStimulusTexture(force: true);
    }

    public void SubmitAnswerLeft()
    {
        EvaluatePlayerAnswer(guessedRight: false);
    }

    public void SubmitAnswerRight()
    {
        EvaluatePlayerAnswer(guessedRight: true);
    }

    private void EvaluatePlayerAnswer(bool guessedRight)
    {
        if (DialogueManager.IsDialogueOpen) return;

        bool isCorrect = (guessedRight == actualDirectionIsRight);

        if (isCorrect)
        {
            TriggerDialogueSafe(correctAnswerDialogue, () =>
            {
                if (!isSolved)
                {
                    isSolved = true;
                    if (completeTaskOnCorrectAnswer)
                    {
                        TaskManager mgr = TaskManager.Instance != null
                            ? TaskManager.Instance
                            : FindAnyObjectByType<TaskManager>(FindObjectsInactive.Include);
                        if (mgr != null) mgr.CompleteCurrentStep();
                    }
                    onAnsweredCorrectly?.Invoke();
                }
            });
        }
        else
        {
            TriggerDialogueSafe(wrongAnswerDialogue, null);
        }
    }

    private void TriggerDialogueSafe(List<DialogueLine> lines, System.Action onComplete)
    {
        DialogueManager dlgMgr = DialogueManager.Instance != null
            ? DialogueManager.Instance
            : FindAnyObjectByType<DialogueManager>(FindObjectsInactive.Include);

        if (dlgMgr != null && lines != null && lines.Count > 0)
            dlgMgr.StartDialogue(lines, onComplete);
        else
            onComplete?.Invoke();
    }
}