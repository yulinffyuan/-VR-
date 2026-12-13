using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives the fixed world-space focus for the room and image flow materials.
/// The focus does not follow the player camera.
/// </summary>
[DisallowMultipleComponent]
public class ForwardPerspectiveFlowDisplay : MonoBehaviour
{
    [Header("Display surface")]
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private RawImage optionalRawImage;
    [Tooltip("Optional hallway image. If empty, the image already assigned to the material's Hallway Image slot is used.")]
    [SerializeField] private Texture2D sourceImage;
    [SerializeField, Min(128)] private int textureWidth = 512;
    [SerializeField, Min(128)] private int textureHeight = 512;

    [Header("Fixed world-space vanishing point")]
    [SerializeField, Range(2, 48)] private int raysPerEdge = 14;
    [SerializeField] private Vector2 vanishingPoint = new Vector2(0.5f, 0.5f);
    [Tooltip("Assign a stationary Transform at the front of the exhibit. This point is world-fixed and never follows the player camera.")]
    [SerializeField] private Transform sharedWorldVanishingPoint;
    [SerializeField, Min(0f)] private float emissionCircleRadius = 0.25f;
    [Tooltip("Local width and height of the surface mesh before its Transform scale. Unity Quad is 1 x 1; Unity Plane is 10 x 10.")]
    [SerializeField] private Vector2 surfaceLocalSize = Vector2.one;
    [SerializeField] private bool showGuideRays = true;
    [SerializeField] private Color32 guideRayColor = new Color32(210, 210, 210, 255);

    [Header("Forward flow")]
    [SerializeField, Range(1, 8)] private int particlesPerRay = 3;
    [SerializeField, Min(0.05f)] private float flowSpeed = 0.55f;
    [SerializeField, Range(1, 8)] private int particleMinRadius = 1;
    [SerializeField, Range(1, 16)] private int particleMaxRadius = 5;
    [SerializeField, Min(0f)] private float maxStreakLengthPixels = 18f;
    [SerializeField, Min(1f)] private float redrawFPS = 30f;
    [SerializeField] private Color32 particleColor = new Color32(15, 15, 15, 255);
    [SerializeField] private bool showCenterMarker = true;

    private struct FlowRay
    {
        public float directionX;
        public float directionY;
        public float length;
    }

    private Texture2D displayTexture;
    private Material runtimeMaterial;
    private Color32[] backgroundPixels;
    private Color32[] framePixels;
    private FlowRay[] rays;
    private int centerX;
    private int centerY;
    private float elapsedTime;
    private float frameTimer;
    private bool isPaused;
    private bool isUsingRoomWorldSpaceMaterial;
    private bool isUsingImageFlowMaterial;
    private MaterialPropertyBlock roomMaterialProperties;
    private static readonly int RoomVanishingPointId = Shader.PropertyToID("_VanishingPoint");
    private static readonly int RoomRadiusId = Shader.PropertyToID("_RoomRadius");
    private static readonly int OriginRadiusId = Shader.PropertyToID("_OriginRadius");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int FocusUVId = Shader.PropertyToID("_FocusUV");
    private static readonly int ImageAspectId = Shader.PropertyToID("_ImageAspect");

    public float ElapsedTime => elapsedTime;
    public bool IsPaused => isPaused;

    private void Start()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<Renderer>();

        InitializeDisplay();
        if (isUsingRoomWorldSpaceMaterial)
        {
            UpdateRoomWorldVanishingPoint();
            return;
        }
        if (isUsingImageFlowMaterial)
        {
            UpdateImageFlowMaterial();
            return;
        }

        UpdateProjectedVanishingPoint();
        RebuildPerspectiveRaysAndBackground();
        RenderFrame();
    }

    private void Update()
    {
        if (isUsingRoomWorldSpaceMaterial)
        {
            UpdateRoomWorldVanishingPoint();
            return;
        }
        if (isUsingImageFlowMaterial)
        {
            UpdateImageFlowMaterial();
            return;
        }

        if (displayTexture == null || isPaused || Time.timeScale <= 0f)
            return;

        elapsedTime += Time.deltaTime;
        frameTimer += Time.deltaTime;
        float frameInterval = 1f / Mathf.Max(1f, redrawFPS);
        if (frameTimer >= frameInterval)
        {
            frameTimer %= frameInterval;
            if (UpdateProjectedVanishingPoint())
                RebuildPerspectiveRaysAndBackground();
            RenderFrame();
        }
    }

    private void UpdateRoomWorldVanishingPoint()
    {
        if (targetRenderer == null || sharedWorldVanishingPoint == null)
            return;

        if (roomMaterialProperties == null)
            roomMaterialProperties = new MaterialPropertyBlock();

        targetRenderer.GetPropertyBlock(roomMaterialProperties);
        // Use only the assigned stationary world point; never substitute the player camera.
        roomMaterialProperties.SetVector(RoomVanishingPointId, sharedWorldVanishingPoint.position);
        roomMaterialProperties.SetFloat(OriginRadiusId, Mathf.Max(0f, emissionCircleRadius));
        Bounds bounds = targetRenderer.bounds;
        float roomRadius = Vector3.Distance(sharedWorldVanishingPoint.position, bounds.center) + bounds.extents.magnitude;
        roomMaterialProperties.SetFloat(RoomRadiusId, Mathf.Max(roomRadius, 0.1f));
        targetRenderer.SetPropertyBlock(roomMaterialProperties);
    }

    private void UpdateImageFlowMaterial()
    {
        if (targetRenderer == null || targetRenderer.sharedMaterial == null)
            return;

        if (roomMaterialProperties == null)
            roomMaterialProperties = new MaterialPropertyBlock();

        targetRenderer.GetPropertyBlock(roomMaterialProperties);

        Texture image = sourceImage != null
            ? sourceImage
            : targetRenderer.sharedMaterial.GetTexture(BaseMapId);
        if (sourceImage != null)
            roomMaterialProperties.SetTexture(BaseMapId, sourceImage);

        Vector2 focus = vanishingPoint;
        Bounds localBounds = GetTargetLocalBounds();
        if (sharedWorldVanishingPoint != null)
        {
            Vector3 localPoint = targetRenderer.transform.InverseTransformPoint(sharedWorldVanishingPoint.position);
            focus.x = Mathf.InverseLerp(localBounds.min.x, localBounds.max.x, localPoint.x);
            focus.y = Mathf.InverseLerp(localBounds.min.y, localBounds.max.y, localPoint.y);
        }

        float panelWorldHeight = Mathf.Max(0.001f, localBounds.size.y * Mathf.Abs(targetRenderer.transform.lossyScale.y));
        float radiusInImageHeights = Mathf.Max(0f, emissionCircleRadius) / panelWorldHeight;
        float imageAspect = image != null && image.height > 0
            ? (float)image.width / image.height
            : 16f / 9f;

        roomMaterialProperties.SetVector(FocusUVId, new Vector4(focus.x, focus.y, 0f, 0f));
        roomMaterialProperties.SetFloat(OriginRadiusId, radiusInImageHeights);
        roomMaterialProperties.SetFloat(ImageAspectId, imageAspect);
        targetRenderer.SetPropertyBlock(roomMaterialProperties);
    }

    private Bounds GetTargetLocalBounds()
    {
        MeshFilter meshFilter = targetRenderer != null ? targetRenderer.GetComponent<MeshFilter>() : null;
        if (meshFilter != null && meshFilter.sharedMesh != null)
            return meshFilter.sharedMesh.bounds;

        return new Bounds(Vector3.zero, Vector3.one);
    }

    private void OnDrawGizmosSelected()
    {
        if (sharedWorldVanishingPoint == null)
            return;

        const int segments = 48;
        float radius = Mathf.Max(0f, emissionCircleRadius);
        if (radius <= 0f)
            return;

        Matrix4x4 ringTransform = Matrix4x4.TRS(
            sharedWorldVanishingPoint.position,
            sharedWorldVanishingPoint.rotation,
            Vector3.one);
        Gizmos.color = Color.black;
        Vector3 previous = ringTransform.MultiplyPoint3x4(new Vector3(radius, 0f, 0f));
        for (int i = 1; i <= segments; i++)
        {
            float angle = i * (Mathf.PI * 2f / segments);
            Vector3 next = ringTransform.MultiplyPoint3x4(new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    private void OnDestroy()
    {
        if (runtimeMaterial != null)
            Destroy(runtimeMaterial);
        if (displayTexture != null)
            Destroy(displayTexture);
    }

    private void InitializeDisplay()
    {
        if (targetRenderer != null && targetRenderer.sharedMaterial != null
            && targetRenderer.sharedMaterial.shader != null
            && targetRenderer.sharedMaterial.shader.name == "ChatGPT/Forward Perspective Flow Room")
        {
            isUsingRoomWorldSpaceMaterial = true;
            return;
        }

        if (targetRenderer != null && targetRenderer.sharedMaterial != null
            && targetRenderer.sharedMaterial.shader != null
            && targetRenderer.sharedMaterial.shader.name == "ChatGPT/Forward Perspective Flow Image")
        {
            isUsingImageFlowMaterial = true;
            return;
        }

        textureWidth = Mathf.Max(128, textureWidth);
        textureHeight = Mathf.Max(128, textureHeight);

        displayTexture = new Texture2D(textureWidth, textureHeight, TextureFormat.RGBA32, false)
        {
            name = "Forward Perspective Flow Texture",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Point
        };

        backgroundPixels = new Color32[textureWidth * textureHeight];
        framePixels = new Color32[textureWidth * textureHeight];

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
                runtimeMaterial.mainTexture = displayTexture;
                if (runtimeMaterial.HasProperty("_BaseMap"))
                    runtimeMaterial.SetTexture("_BaseMap", displayTexture);
                if (runtimeMaterial.HasProperty("_BaseColor"))
                    runtimeMaterial.SetColor("_BaseColor", Color.white);
                if (runtimeMaterial.HasProperty("_Color"))
                    runtimeMaterial.SetColor("_Color", Color.white);
                if (runtimeMaterial.HasProperty("_Cull"))
                    runtimeMaterial.SetFloat("_Cull", 0f);
                targetRenderer.material = runtimeMaterial;
            }
        }

        if (optionalRawImage != null)
            optionalRawImage.texture = displayTexture;
    }

    private bool UpdateProjectedVanishingPoint()
    {
        int projectedX;
        int projectedY;
        if (sharedWorldVanishingPoint == null)
        {
            projectedX = Mathf.RoundToInt(vanishingPoint.x * (textureWidth - 1));
            projectedY = Mathf.RoundToInt(vanishingPoint.y * (textureHeight - 1));
        }
        else
        {
            // Project the shared world point onto this surface's local XY plane,
            // then map its local coordinates into this surface's generated texture.
            Vector3 localPoint = transform.InverseTransformPoint(sharedWorldVanishingPoint.position);
            float localWidth = Mathf.Max(0.001f, surfaceLocalSize.x);
            float localHeight = Mathf.Max(0.001f, surfaceLocalSize.y);
            float normalizedX = localPoint.x / localWidth + 0.5f;
            float normalizedY = localPoint.y / localHeight + 0.5f;
            projectedX = Mathf.RoundToInt(normalizedX * (textureWidth - 1));
            projectedY = Mathf.RoundToInt(normalizedY * (textureHeight - 1));
        }

        if (projectedX == centerX && projectedY == centerY)
            return false;

        centerX = projectedX;
        centerY = projectedY;
        return true;
    }

    private void RebuildPerspectiveRaysAndBackground()
    {
        Fill(backgroundPixels, Color.white);
        BuildPerspectiveRays();

        if (!showGuideRays)
            return;

        for (int i = 0; i < rays.Length; i++)
        {
            int endX = Mathf.RoundToInt(centerX + rays[i].directionX * rays[i].length);
            int endY = Mathf.RoundToInt(centerY + rays[i].directionY * rays[i].length);
            DrawLine(backgroundPixels, centerX, centerY, endX, endY, guideRayColor);
        }
    }

    private void BuildPerspectiveRays()
    {
        int rayCount = Mathf.Max(8, raysPerEdge * 4);
        rays = new FlowRay[rayCount];
        int index = 0;

        // Rays terminate at evenly spaced points along each edge, avoiding exact corner duplicates.
        for (int i = 0; i < raysPerEdge; i++)
        {
            float t = (i + 0.5f) / raysPerEdge;
            AddRay(ref index, Mathf.RoundToInt(t * (textureWidth - 1)), 0);
            AddRay(ref index, Mathf.RoundToInt(t * (textureWidth - 1)), textureHeight - 1);
            AddRay(ref index, 0, Mathf.RoundToInt(t * (textureHeight - 1)));
            AddRay(ref index, textureWidth - 1, Mathf.RoundToInt(t * (textureHeight - 1)));
        }
    }

    private void AddRay(ref int index, int edgeX, int edgeY)
    {
        float dx = edgeX - centerX;
        float dy = edgeY - centerY;
        float length = Mathf.Sqrt(dx * dx + dy * dy);
        if (length < 0.001f)
            return;

        rays[index++] = new FlowRay
        {
            directionX = dx / length,
            directionY = dy / length,
            length = length
        };
    }

    private void RenderFrame()
    {
        if (displayTexture == null || framePixels == null || rays == null)
            return;

        System.Array.Copy(backgroundPixels, framePixels, backgroundPixels.Length);

        for (int rayIndex = 0; rayIndex < rays.Length; rayIndex++)
        {
            FlowRay ray = rays[rayIndex];
            for (int particleIndex = 0; particleIndex < particlesPerRay; particleIndex++)
            {
                float phase = Mathf.Repeat(elapsedTime * flowSpeed + particleIndex / (float)particlesPerRay, 1f);
                // Squared progress makes particles accelerate as they approach the screen edges.
                float progress = phase * phase;
                float distance = progress * ray.length;
                int x = Mathf.RoundToInt(centerX + ray.directionX * distance);
                int y = Mathf.RoundToInt(centerY + ray.directionY * distance);
                int radius = Mathf.RoundToInt(Mathf.Lerp(particleMinRadius, particleMaxRadius, progress));

                float streakLength = maxStreakLengthPixels * progress;
                int tailX = Mathf.RoundToInt(x - ray.directionX * streakLength);
                int tailY = Mathf.RoundToInt(y - ray.directionY * streakLength);
                DrawLine(framePixels, tailX, tailY, x, y, particleColor);
                DrawDisc(framePixels, x, y, radius, particleColor);
            }
        }

        if (showCenterMarker)
        {
            DrawDisc(framePixels, centerX, centerY, 2, Color.black);
            DrawLine(framePixels, centerX - 7, centerY, centerX + 7, centerY, Color.black);
            DrawLine(framePixels, centerX, centerY - 7, centerX, centerY + 7, Color.black);
        }

        displayTexture.SetPixels32(framePixels);
        displayTexture.Apply(false, false);
    }

    private static void Fill(Color32[] pixels, Color color)
    {
        Color32 color32 = color;
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = color32;
    }

    private void DrawLine(Color32[] pixels, int x0, int y0, int x1, int y1, Color color)
    {
        Color32 color32 = color;
        int dx = Mathf.Abs(x1 - x0);
        int sx = x0 < x1 ? 1 : -1;
        int dy = -Mathf.Abs(y1 - y0);
        int sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;

        while (true)
        {
            if (x0 >= 0 && x0 < textureWidth && y0 >= 0 && y0 < textureHeight)
                pixels[y0 * textureWidth + x0] = color32;
            if (x0 == x1 && y0 == y1)
                break;

            int twiceError = 2 * error;
            if (twiceError >= dy)
            {
                error += dy;
                x0 += sx;
            }
            if (twiceError <= dx)
            {
                error += dx;
                y0 += sy;
            }
        }
    }

    private void DrawDisc(Color32[] pixels, int centerX, int centerY, int radius, Color color)
    {
        Color32 color32 = color;
        int radiusSquared = radius * radius;
        for (int y = -radius; y <= radius; y++)
        {
            int py = centerY + y;
            if (py < 0 || py >= textureHeight) continue;
            for (int x = -radius; x <= radius; x++)
            {
                if (x * x + y * y > radiusSquared) continue;
                int px = centerX + x;
                if (px >= 0 && px < textureWidth)
                    pixels[py * textureWidth + px] = color32;
            }
        }
    }

    public void TogglePause()
    {
        isPaused = !isPaused;
    }

    public void ResetFlow()
    {
        elapsedTime = 0f;
        frameTimer = 0f;
        RenderFrame();
    }
}
