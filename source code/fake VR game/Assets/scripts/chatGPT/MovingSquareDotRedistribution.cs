using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays a white field of black dots. A square window follows the horizontal
/// midline, and the dots inside it are redistributed at a fixed rate as the
/// window advances from left to right and wraps back to the start.
/// </summary>
[DisallowMultipleComponent]
public class MovingSquareDotRedistribution : MonoBehaviour
{
    [Header("Display surface")]
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private RawImage optionalRawImage;
    [SerializeField, Min(128)] private int textureWidth = 512;
    [SerializeField, Min(128)] private int textureHeight = 256;

    [Header("Dot field")]
    [SerializeField, Min(1)] private int totalDotCount = 1800;
    [SerializeField, Range(1, 6)] private int dotRadiusPixels = 1;
    [SerializeField] private int randomSeed = 2026;

    [Header("Moving redistribution window")]
    [SerializeField, Range(32, 256)] private int squareSizePixels = 128;
    [SerializeField, Min(1)] private int scanStepPixels = 8;
    [SerializeField, Min(0.05f)] private float redistributionsPerSecond = 1f;
    [SerializeField] private Color32 windowBorderColor = new Color32(90, 90, 90, 255);

    private Texture2D displayTexture;
    private Material runtimeMaterial;
    private Color32[] pixels;
    private int squareSize;
    private int currentWindowX;
    private int frameIndex;
    private float frameTimer;
    private bool isPaused;
    private int lastRenderedDotCount = -1;
    private int lastRenderedSeed = int.MinValue;

    public int CurrentFrameIndex => frameIndex;
    public int CurrentWindowStartX => currentWindowX;
    public bool IsPaused => isPaused;
    public float FrameDurationSeconds => 1f / Mathf.Max(0.05f, redistributionsPerSecond);

    private void Start()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<Renderer>();

        InitializeDisplay();
        RedistributeDotsInWindow();
        RenderTexture();
    }

    private void OnDestroy()
    {
        if (runtimeMaterial != null)
            Destroy(runtimeMaterial);
        if (displayTexture != null)
            Destroy(displayTexture);
    }

    private void Update()
    {
        if (displayTexture == null)
            return;

        if (totalDotCount != lastRenderedDotCount || randomSeed != lastRenderedSeed)
        {
            GenerateInitialDotField();
            RedistributeDotsInWindow();
            RenderTexture();
        }

        if (isPaused || Time.timeScale <= 0f)
            return;

        float interval = FrameDurationSeconds;
        frameTimer += Time.deltaTime;
        while (frameTimer >= interval)
        {
            frameTimer -= interval;
            AdvanceWindow();
            frameIndex++;
            RedistributeDotsInWindow();
            RenderTexture();
        }
    }

    private void InitializeDisplay()
    {
        textureWidth = Mathf.Max(128, textureWidth);
        textureHeight = Mathf.Max(128, textureHeight);
        squareSize = Mathf.Clamp(squareSizePixels, 32, Mathf.Min(256, textureWidth, textureHeight));

        displayTexture = new Texture2D(textureWidth, textureHeight, TextureFormat.RGBA32, false)
        {
            name = "Moving Square Dot Redistribution Texture",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Point
        };

        pixels = new Color32[textureWidth * textureHeight];
        GenerateInitialDotField();

        if (targetRenderer != null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Texture");

            runtimeMaterial = shader != null
                ? new Material(shader)
                : (targetRenderer.sharedMaterial != null ? new Material(targetRenderer.sharedMaterial) : null);

            if (runtimeMaterial != null)
            {
                SetTextureOnMaterial(displayTexture);
                targetRenderer.material = runtimeMaterial;
            }
        }

        if (optionalRawImage != null)
            optionalRawImage.texture = displayTexture;
    }

    private void SetTextureOnMaterial(Texture texture)
    {
        runtimeMaterial.mainTexture = texture;
        if (runtimeMaterial.HasProperty("_BaseMap"))
            runtimeMaterial.SetTexture("_BaseMap", texture);
        if (runtimeMaterial.HasProperty("_BaseColor"))
            runtimeMaterial.SetColor("_BaseColor", Color.white);
        if (runtimeMaterial.HasProperty("_Color"))
            runtimeMaterial.SetColor("_Color", Color.white);
        if (runtimeMaterial.HasProperty("_Cull"))
            runtimeMaterial.SetFloat("_Cull", 0f);
    }

    private void GenerateInitialDotField()
    {
        if (pixels == null)
            return;

        Color32 white = new Color32(255, 255, 255, 255);
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = white;

        System.Random random = new System.Random(randomSeed);
        DistributeDots(pixels, random, totalDotCount,
            0, 0, textureWidth, textureHeight, clipToSquare: false);

        lastRenderedDotCount = totalDotCount;
        lastRenderedSeed = randomSeed;
    }

    private void RedistributeDotsInWindow()
    {
        int yStart = (textureHeight - squareSize) / 2;
        Color32 white = new Color32(255, 255, 255, 255);

        // Clear only the active square. Previously visited patches remain as static dot fields.
        for (int y = yStart; y < yStart + squareSize; y++)
        {
            int row = y * textureWidth + currentWindowX;
            for (int x = 0; x < squareSize; x++)
                pixels[row + x] = white;
        }

        float areaRatio = (squareSize * squareSize) / (float)(textureWidth * textureHeight);
        int windowDotCount = Mathf.Max(1, Mathf.RoundToInt(totalDotCount * areaRatio));
        int seed = unchecked(randomSeed + frameIndex * 7919 + currentWindowX * 104729);
        System.Random random = new System.Random(seed);

        DistributeDots(pixels, random, windowDotCount,
            currentWindowX, yStart, squareSize, squareSize, clipToSquare: true);
    }

    /// <summary>
    /// Uses a jittered grid so points stay evenly spread while each point is still
    /// randomly repositioned within its cell.
    /// </summary>
    private void DistributeDots(Color32[] target, System.Random random, int count,
        int regionX, int regionY, int regionWidth, int regionHeight, bool clipToSquare)
    {
        if (count <= 0 || regionWidth <= 0 || regionHeight <= 0)
            return;

        int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count * (regionWidth / (float)regionHeight))));
        int rows = Mathf.CeilToInt(count / (float)columns);
        float cellWidth = regionWidth / (float)columns;
        float cellHeight = regionHeight / (float)rows;
        int dotIndex = 0;

        for (int row = 0; row < rows && dotIndex < count; row++)
        {
            for (int column = 0; column < columns && dotIndex < count; column++)
            {
                int centerX = regionX + Mathf.Clamp(Mathf.FloorToInt((column + (float)random.NextDouble()) * cellWidth), 0, regionWidth - 1);
                int centerY = regionY + Mathf.Clamp(Mathf.FloorToInt((row + (float)random.NextDouble()) * cellHeight), 0, regionHeight - 1);
                DrawDot(target, centerX, centerY, regionX, regionY, regionWidth, regionHeight, clipToSquare);
                dotIndex++;
            }
        }
    }

    private void DrawDot(Color32[] target, int centerX, int centerY,
        int regionX, int regionY, int regionWidth, int regionHeight, bool clipToSquare)
    {
        int radius = Mathf.Max(1, dotRadiusPixels);
        int radiusSquared = radius * radius;

        for (int dy = -radius; dy <= radius; dy++)
        {
            int y = centerY + dy;
            if (y < 0 || y >= textureHeight) continue;
            if (clipToSquare && (y < regionY || y >= regionY + regionHeight)) continue;

            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dy * dy > radiusSquared) continue;
                int x = centerX + dx;
                if (x < 0 || x >= textureWidth) continue;
                if (clipToSquare && (x < regionX || x >= regionX + regionWidth)) continue;
                target[y * textureWidth + x] = Color.black;
            }
        }
    }

    private void AdvanceWindow()
    {
        int maxX = Mathf.Max(0, textureWidth - squareSize);
        int nextX = currentWindowX + Mathf.Max(1, scanStepPixels);
        currentWindowX = nextX > maxX
            ? (currentWindowX < maxX ? maxX : 0)
            : nextX;
    }

    private void RenderTexture()
    {
        if (displayTexture == null || pixels == null)
            return;

        int yStart = (textureHeight - squareSize) / 2;
        for (int i = 0; i < squareSize; i++)
        {
            pixels[yStart * textureWidth + currentWindowX + i] = windowBorderColor;
            pixels[(yStart + squareSize - 1) * textureWidth + currentWindowX + i] = windowBorderColor;
            pixels[(yStart + i) * textureWidth + currentWindowX] = windowBorderColor;
            pixels[(yStart + i) * textureWidth + currentWindowX + squareSize - 1] = windowBorderColor;
        }

        displayTexture.SetPixels32(pixels);
        displayTexture.Apply(false, false);
    }

    public void TogglePause()
    {
        isPaused = !isPaused;
    }

    public void ResetScan()
    {
        currentWindowX = 0;
        frameIndex = 0;
        frameTimer = 0f;
        GenerateInitialDotField();
        RedistributeDotsInWindow();
        RenderTexture();
    }
}
