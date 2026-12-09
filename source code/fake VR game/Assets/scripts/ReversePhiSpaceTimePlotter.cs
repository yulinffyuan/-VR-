using UnityEngine;
using UnityEngine.UI;

public class ReversePhiSpaceTimePlotter : MonoBehaviour
{
    [Header("1. 資料來源（拖入掛有 KineticStripeDisplay 的刺激展示板）")]
    public KineticStripeDisplay targetStripeDisplay;

    [Header("2. 圖表更新模式")]
    [Tooltip("勾選後，隨影格播放即時向下捲動；取消勾選則固定顯示前 8 幀序列")]
    public bool liveScrollWithStimulus = true;

    [Tooltip("是否繪製每幀之間的細微水平分隔線")]
    public bool showStepSeamLines = true;

    [Header("3. 選填：同步顯示在 UI RawImage 上")]
    public RawImage optionalRawImage;

    private Texture2D plotTexture;
    private Material runtimeMat;
    private Renderer targetRenderer;
    private Color32[] pixelBuffer;

    private const int TexW = 540;
    private const int TexH = 360;

    private const int PlotLeft = 60;
    private const int PlotRight = 460;
    private const int PlotBottom = 42;
    private const int PlotTop = 342;

    private const int ColorbarLeft = 476;
    private const int ColorbarRight = 494;

    private int lastFrameIndex = -999;
    private bool lastBipolarState = true;
    private float lastStepCycles = -999f;
    private bool lastScrollState = true;

    void Start()
    {
        if (targetStripeDisplay == null)
            targetStripeDisplay = FindAnyObjectByType<KineticStripeDisplay>(FindObjectsInactive.Include);

        targetRenderer = GetComponent<Renderer>();
        InitializePlotTexture();
        RenderSpaceTimeDiagram(force: true);
    }

    void OnDestroy()
    {
        if (runtimeMat != null) Destroy(runtimeMat);
        if (plotTexture != null) Destroy(plotTexture);
    }

    private void InitializePlotTexture()
    {
        plotTexture = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false);
        plotTexture.wrapMode = TextureWrapMode.Clamp;
        plotTexture.filterMode = FilterMode.Bilinear;

        pixelBuffer = new Color32[TexW * TexH];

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
                runtimeMat.mainTexture = plotTexture;
                runtimeMat.mainTextureScale = Vector2.one;
                runtimeMat.mainTextureOffset = Vector2.zero;

                if (runtimeMat.HasProperty("_BaseMap"))
                {
                    runtimeMat.SetTexture("_BaseMap", plotTexture);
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

        if (optionalRawImage != null)
        {
            optionalRawImage.texture = plotTexture;
        }
    }

    void LateUpdate()
    {
        RenderSpaceTimeDiagram(force: false);
    }

    private void RenderSpaceTimeDiagram(bool force)
    {
        if (plotTexture == null || pixelBuffer == null) return;

        int curFrame = (targetStripeDisplay != null) ? targetStripeDisplay.CurrentFrameIndex : 0;
        bool curBipolar = (targetStripeDisplay != null) ? targetStripeDisplay.IsBipolarInversionEnabled : true;
        float curStepCycles = (targetStripeDisplay != null) ? targetStripeDisplay.rightStepCycles : 0.25f;

        if (!force &&
            curFrame == lastFrameIndex &&
            curBipolar == lastBipolarState &&
            Mathf.Approximately(curStepCycles, lastStepCycles) &&
            liveScrollWithStimulus == lastScrollState)
        {
            return;
        }

        lastFrameIndex = curFrame;
        lastBipolarState = curBipolar;
        lastStepCycles = curStepCycles;
        lastScrollState = liveScrollWithStimulus;

        Color32 whiteBg = new Color32(255, 255, 255, 255);
        for (int i = 0; i < pixelBuffer.Length; i++)
            pixelBuffer[i] = whiteBg;

        int plotW = PlotRight - PlotLeft;
        int plotH = PlotTop - PlotBottom;

        float frameDur = (targetStripeDisplay != null) ? targetStripeDisplay.FrameDurationSeconds : 0.125f;
        int topRowFrame = liveScrollWithStimulus ? curFrame : 0;

        for (int py = PlotBottom; py < PlotTop; py++)
        {
            int rowStart = py * TexW;

            float normalizedDown = (float)(PlotTop - 1 - py) / Mathf.Max(1, plotH - 1);
            float framesFromTop = normalizedDown * 8f;
            int frameBand = Mathf.Clamp(Mathf.FloorToInt(framesFromTop), 0, 7);
            float fracInBand = framesFromTop - frameBand;

            int absFrame = liveScrollWithStimulus ? Mathf.Max(0, topRowFrame - frameBand) : frameBand;
            bool isSeamLine = showStepSeamLines && frameBand > 0 && fracInBand < 0.032f;

            int dispStep = absFrame;
            bool invertPolarity = curBipolar && ((absFrame % 4) >= 2);

            for (int px = PlotLeft; px < PlotRight; px++)
            {
                float normX = (float)(px - PlotLeft + 0.5f) / plotW;

                float lum = (targetStripeDisplay != null)
                    ? targetStripeDisplay.EvaluateLuminanceAtFrame(normX, dispStep, invertPolarity)
                    : FallbackEvaluateLuminance(normX, dispStep, invertPolarity, curStepCycles);

                if (isSeamLine)
                    lum = Mathf.Lerp(lum, 0.58f, 0.55f);

                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 255f), 0, 255);
                pixelBuffer[rowStart + px] = new Color32(g, g, g, 255);
            }
        }

        Color32 axisColor = new Color32(75, 82, 92, 255);
        DrawRectOutline(PlotLeft - 1, PlotBottom - 1, PlotRight, PlotTop, axisColor);

        int frameMs = Mathf.RoundToInt(frameDur * 1000f);
        for (int i = 0; i <= 8; i++)
        {
            int tickY = Mathf.RoundToInt(Mathf.Lerp(PlotTop - 1, PlotBottom, i / 8f));
            DrawHorizontalLine(PlotLeft - 5, PlotLeft - 1, tickY, axisColor);

            string label = (i * frameMs).ToString();
            DrawPixelTextRightAligned(PlotLeft - 8, tickY - 3, label, axisColor);
        }

        string[] xLabels = { "-2", "-1", "0", "1", "2" };
        for (int i = 0; i <= 4; i++)
        {
            int tickX = Mathf.RoundToInt(Mathf.Lerp(PlotLeft, PlotRight - 1, i / 4f));
            DrawVerticalLine(tickX, PlotBottom - 5, PlotBottom - 1, axisColor);
            DrawPixelTextCentered(tickX, PlotBottom - 15, xLabels[i], axisColor);
        }

        for (int py = PlotBottom; py < PlotTop; py++)
        {
            float t = (float)(py - PlotBottom) / Mathf.Max(1, plotH - 1);
            float lum = Mathf.Lerp(0.18f, 0.96f, t);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(lum * 255f), 0, 255);
            Color32 barCol = new Color32(g, g, g, 255);

            int rowStart = py * TexW;
            for (int px = ColorbarLeft; px < ColorbarRight; px++)
                pixelBuffer[rowStart + px] = barCol;
        }
        DrawRectOutline(ColorbarLeft - 1, PlotBottom - 1, ColorbarRight, PlotTop, axisColor);

        int cbTopTickY = Mathf.RoundToInt(Mathf.Lerp(PlotBottom, PlotTop - 1, 0.90f));
        int cbMidTickY = (PlotBottom + PlotTop) / 2;
        int cbBotTickY = Mathf.RoundToInt(Mathf.Lerp(PlotBottom, PlotTop - 1, 0.10f));

        DrawHorizontalLine(ColorbarRight, ColorbarRight + 4, cbTopTickY, axisColor);
        DrawHorizontalLine(ColorbarRight, ColorbarRight + 4, cbMidTickY, axisColor);
        DrawHorizontalLine(ColorbarRight, ColorbarRight + 4, cbBotTickY, axisColor);

        DrawPixelTextLeftAligned(ColorbarRight + 7, cbTopTickY - 3, "+0.8", axisColor);
        DrawPixelTextLeftAligned(ColorbarRight + 7, cbMidTickY - 3, "0", axisColor);
        DrawPixelTextLeftAligned(ColorbarRight + 7, cbBotTickY - 3, "-0.8", axisColor);

        plotTexture.SetPixels32(pixelBuffer);
        plotTexture.Apply(false);
    }

    private float FallbackEvaluateLuminance(float normX, int dispStep, bool invertPolarity, float stepCycles)
    {
        float xDeg = Mathf.Lerp(-2f, 2f, normX);
        float baseCycles = (xDeg + 2.0f) * (9f / 4.0f) - 0.04f;
        float modAngle = 2f * Mathf.PI * (xDeg + 0.35f) / 2.6f;
        float modulatedCycles = baseCycles - 0.26f * Mathf.Sin(modAngle);
        float wave = Mathf.Cos((modulatedCycles - dispStep * stepCycles) * 2f * Mathf.PI) + 0.14f;
        float shaped = (float)System.Math.Tanh(wave * 5.0f);
        if (invertPolarity) shaped = -shaped;
        return Mathf.Clamp01(0.56f + 0.44f * (0.85f * shaped));
    }

    private void DrawRectOutline(int x0, int y0, int x1, int y1, Color32 col)
    {
        DrawHorizontalLine(x0, x1, y0, col);
        DrawHorizontalLine(x0, x1, y1, col);
        DrawVerticalLine(x0, y0, y1, col);
        DrawVerticalLine(x1, y0, y1, col);
    }

    private void DrawHorizontalLine(int x0, int x1, int y, Color32 col)
    {
        if (y < 0 || y >= TexH) return;
        int start = Mathf.Max(0, Mathf.Min(x0, x1));
        int end = Mathf.Min(TexW - 1, Mathf.Max(x0, x1));
        int rowStart = y * TexW;
        for (int x = start; x <= end; x++)
            pixelBuffer[rowStart + x] = col;
    }

    private void DrawVerticalLine(int x, int y0, int y1, Color32 col)
    {
        if (x < 0 || x >= TexW) return;
        int start = Mathf.Max(0, Mathf.Min(y0, y1));
        int end = Mathf.Min(TexH - 1, Mathf.Max(y0, y1));
        for (int y = start; y <= end; y++)
            pixelBuffer[y * TexW + x] = col;
    }

    private void DrawPixelTextLeftAligned(int startX, int startY, string text, Color32 col)
    {
        int cursorX = startX;
        for (int i = 0; i < text.Length; i++)
        {
            DrawGlyph5x7(cursorX, startY, text[i], col);
            cursorX += 6;
        }
    }

    private void DrawPixelTextRightAligned(int rightX, int startY, string text, Color32 col)
    {
        int totalW = text.Length * 6 - 1;
        DrawPixelTextLeftAligned(rightX - totalW, startY, text, col);
    }

    private void DrawPixelTextCentered(int centerX, int startY, string text, Color32 col)
    {
        int totalW = text.Length * 6 - 1;
        DrawPixelTextLeftAligned(centerX - totalW / 2, startY, text, col);
    }

    private void DrawGlyph5x7(int gx, int gy, char ch, Color32 col)
    {
        byte[] rows = GetGlyphRows(ch);
        if (rows == null) return;

        for (int r = 0; r < 7; r++)
        {
            int py = gy + (6 - r);
            if (py < 0 || py >= TexH) continue;

            byte bits = rows[r];
            for (int c = 0; c < 5; c++)
            {
                if ((bits & (1 << (4 - c))) != 0)
                {
                    int px = gx + c;
                    if (px >= 0 && px < TexW)
                        pixelBuffer[py * TexW + px] = col;
                }
            }
        }
    }

    private static byte[] GetGlyphRows(char ch)
    {
        switch (ch)
        {
            case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
            case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
            case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
            case '3': return new byte[] { 0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E };
            case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
            case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
            case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
            case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
            case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
            case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
            case '-': return new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 };
            case '+': return new byte[] { 0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00 };
            case '.': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C };
            default:  return null;
        }
    }
}