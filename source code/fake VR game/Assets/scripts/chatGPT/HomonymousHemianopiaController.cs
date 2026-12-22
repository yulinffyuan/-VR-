using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 模式 13。以鏡頭中心近似注視方向，兩眼共用同一缺損側與環境色。
[DisallowMultipleComponent]
public sealed class HomonymousHemianopiaController : MonoBehaviour
{
    public const int Mode = 13;
    public enum FieldSide { Left, Right }
    public enum FillMode { Fixed, Adaptive }

    [Header("同側偏盲｜雙眼缺損側")]
    [Tooltip("Left 遮住雙眼左半視野，Right 遮住雙眼右半視野。")]
    public FieldSide defectSide = FieldSide.Left;
    [Range(0, 1)] public float effectIntensity = 1f;
    [Tooltip("垂直分界的柔化寬度（視角度數）。0 為銳利邊界。")]
    [Range(0, 5)] public float boundarySoftness = .5f;
    [Min(0)] public float transitionDuration = .6f;

    [Header("盲側填色｜Adaptive 只取樣可見側")]
    public FillMode fillMode = FillMode.Adaptive;
    [ColorUsage(false)] public Color backgroundColor = new(.22f, .23f, .245f);
    [Range(0, 1)] public float brightnessInfluence = .35f;
    [Range(0, 1)] public float colorInfluence = .08f;
    [Range(.1f, 8)] public float adaptationSpeed = 1.5f;
    [Range(1, 30)] public float samplesPerSecond = 10f;

    [Header("展示與校對｜僅本模式生效")]
    public bool showFieldBoundary;
    [ColorUsage(false)] public Color boundaryColor = new(.2f, .9f, .8f);
    [SerializeField] private Camera view;
    [SerializeField] private Canvas interfaceCanvas;
    [SerializeField] private Shader fieldShader;

    private MeshRenderer surface;
    private Material material;
    private HemianopiaLightPass lightPass;
    private float started;
    private int savedOrder;
    private bool raised;
    private float currentInfluence;

    private void OnEnable()
    {
        if (!Application.isPlaying || PlayerPrefs.GetInt("SelectedDefect", 0) != Mode ||
            !view || !fieldShader || !interfaceCanvas)
        {
            enabled = false;
            return;
        }

        material = CoreUtils.CreateEngineMaterial(fieldShader);
        lightPass = new HemianopiaLightPass(material);
        // URP 的透明物件排序先畫展品，再畫遮罩，最後才是 VR 世界畫布。
        var quad = new GameObject("同側偏盲｜視野遮罩", typeof(MeshFilter), typeof(MeshRenderer));
        quad.transform.SetParent(view.transform, false);
        quad.transform.localPosition = Vector3.forward * Mathf.Max(1f, view.nearClipPlane + .1f);
        quad.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        surface = quad.GetComponent<MeshRenderer>();
        surface.enabled = false;
        surface.sharedMaterial = material;
        surface.sortingOrder = 30000;
        surface.shadowCastingMode = ShadowCastingMode.Off;
        surface.receiveShadows = false;
        surface.allowOcclusionWhenDynamic = false;
        surface.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        started = Time.unscaledTime;
        RenderPipelineManager.beginCameraRendering += PrepareEye;
        RenderPipelineManager.endCameraRendering += FinishEye;
    }

    private void PrepareEye(ScriptableRenderContext context, Camera eye)
    {
        if (!surface || !view || !interfaceCanvas || eye.cameraType != CameraType.Game) return;
        bool primary = eye == view;
        if (!primary && (!GameModeManager.Instance || eye != GameModeManager.Instance.RightEyeCamera)) return;

        bool worldUI = interfaceCanvas.renderMode == RenderMode.WorldSpace;
        if (worldUI && !raised)
        {
            savedOrder = interfaceCanvas.sortingOrder;
            interfaceCanvas.sortingOrder = surface.sortingOrder + 1;
            raised = true;
        }
        else if (!worldUI) RestoreCanvas();

        float sign = defectSide == FieldSide.Left ? -1 : 1;
        float fade = transitionDuration > 0 ? Mathf.SmoothStep(0, 1, (Time.unscaledTime - started) / transitionDuration) : 1;
        float strength = effectIntensity * fade;
        if (strength <= 0) return;
        // 由每眼投影矩陣把角度換成該眼的 UV 寬度，與整個分屏的寬度無關。
        float width = Mathf.Abs(eye.projectionMatrix.m00) * Mathf.Tan(.5f * boundarySoftness * Mathf.Deg2Rad);
        bool adaptive = fillMode == FillMode.Adaptive && brightnessInfluence > 0;
        if (primary)
        {
            if (adaptive)
                lightPass.Sample(view, sign, adaptationSpeed, samplesPerSecond);
            else lightPass.Reset();
            currentInfluence = adaptive && lightPass.Ready ? brightnessInfluence : 0;
        }
        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        material.SetVector("_Fill", linear ? backgroundColor.linear : backgroundColor);
        material.SetVector("_Guide", linear ? boundaryColor.linear : boundaryColor);
        material.SetVector("_Field", new Vector4(sign, width, strength, showFieldBoundary ? 1 : 0));
        material.SetVector("_Adapt", new Vector4(currentInfluence,
            colorInfluence, 0, 0));
        surface.enabled = true;
    }

    private void FinishEye(ScriptableRenderContext context, Camera eye)
    {
        if (surface) surface.enabled = false;
    }

    private void RestoreCanvas()
    {
        if (raised && interfaceCanvas) interfaceCanvas.sortingOrder = savedOrder;
        raised = false;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= PrepareEye;
        RenderPipelineManager.endCameraRendering -= FinishEye;
        RestoreCanvas();
        if (surface)
        {
            surface.enabled = false;
            Destroy(surface.gameObject);
        }
        lightPass?.Dispose();
        lightPass = null;
        CoreUtils.Destroy(material);
    }
}
