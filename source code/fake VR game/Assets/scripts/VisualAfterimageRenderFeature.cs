using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class VisualAfterimageRenderFeature : ScriptableRendererFeature
{
    public static bool isGlobalActive;
    public static float trailIntensity;
    public static float chromaticTrail = .5f;
    public static bool isRendererFeaturePresent;
    internal static bool prepareHistory;
    internal static float historyScale = .5f;

    // 手機雙眼模式使用兩台相機，各自保留歷史，避免左右眼互寫或反覆重配。
    private sealed class AfterimagePass : ScriptableRenderPass
    {
        private static readonly int Persistence = Shader.PropertyToID("_TrailPersistence");
        private static readonly int Chromatic = Shader.PropertyToID("_ChromaticTrail");
        private static readonly int HistoryTex = Shader.PropertyToID("_HistoryTex");
        private readonly Material material;
        private RTHandle history;
        private bool prepared;
        private int lastFrame = -2;
        private float strength, chromatic;
        private bool priming;

        internal AfterimagePass(Material blend)
        {
            material = blend;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        internal bool Setup(RenderTextureDescriptor desc, Settings settings, bool active)
        {
            float scale = Mathf.Clamp(historyScale, .35f, 1);
            int width = Mathf.Max(1, Mathf.RoundToInt(desc.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(desc.height * scale));
            if (history == null || !history.rt || history.rt.width != width ||
                history.rt.height != height || history.rt.graphicsFormat != desc.graphicsFormat)
            {
                history?.Release();
                history = RTHandles.Alloc(width, height, colorFormat: desc.graphicsFormat,
                    filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: "VisualAfterimageHistory");
                prepared = false;
                lastFrame = -2;
            }

            priming = !active;
            if (priming)
            {
                lastFrame = -2;
                if (prepared) return false;
            }
            strength = active && lastFrame == Time.frameCount - 1
                ? Mathf.Clamp(trailIntensity * settings.maxPersistence, 0f, .9f) : 0f;
            chromatic = settings.chromaticStrength * chromaticTrail;
            return true;
        }

        internal void Release()
        {
            history?.Release();
            history = null;
        }

        private sealed class PassData
        {
            internal TextureHandle source;
            internal Texture previous;
            internal Material material;
            internal float persistence, chromatic;
        }

        private sealed class CopyData
        {
            internal TextureHandle source;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;
            var source = resources.activeColorTexture;
            var saved = graph.ImportTexture(history);
            var output = saved;
            if (!priming)
            {
                var desc = graph.GetTextureDesc(source);
                desc.clearBuffer = false;
                desc.name = "VisualAfterimageBlend";
                output = graph.CreateTexture(desc);
            }

            // 進場只執行一次縮小版暖機，不顯示殘影。第一次正式混合也不採用先前的舊畫面。
            using (var builder = graph.AddRasterRenderPass<PassData>(
                priming ? "VisualAfterimage_Prime" : "VisualAfterimage_Blend", out var data))
            {
                data.source = source;
                data.previous = strength > 0 ? (Texture)history.rt : Texture2D.blackTexture;
                data.material = material;
                data.persistence = strength;
                data.chromatic = chromatic;
                builder.UseTexture(source, AccessFlags.Read);
                if (strength > 0) builder.UseTexture(saved, AccessFlags.Read);
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext ctx) =>
                {
                    pass.material.SetFloat(Persistence, pass.persistence);
                    pass.material.SetFloat(Chromatic, pass.chromatic);
                    pass.material.SetTexture(HistoryTex, pass.previous);
                    Blitter.BlitTexture(ctx.cmd, pass.source, new Vector4(1,1,0,0), pass.material, 0);
                });
            }
            prepared = true;
            if (priming) return;

            // 交給 URP 後續處理直接讀取全解析度混合圖，省去原本整張拷回的 Apply。
            resources.cameraColor = output;
            using (var builder = graph.AddRasterRenderPass<CopyData>("VisualAfterimage_SaveHistory", out var data))
            {
                data.source = output;
                builder.UseTexture(output, AccessFlags.Read);
                builder.SetRenderAttachment(saved, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (CopyData pass, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, pass.source, new Vector4(1,1,0,0), 0, true));
            }
            lastFrame = Time.frameCount;
        }
    }

    [System.Serializable]
    public class Settings
    {
        public Shader shader;
        [Tooltip("殘影衰減上限（0.88 約可保留 0.4 ~ 0.6 秒的連續殘影拖尾）")]
        [Range(0.5f, 0.92f)] public float maxPersistence = 0.88f;
        [Tooltip("殘影邊緣的迷幻色散偏移倍率")]
        [Range(0f, 2f)] public float chromaticStrength = 1.0f;
    }

    public Settings settings = new Settings();
    private readonly Dictionary<Camera, AfterimagePass> passes = new();
    private Material material;

    public override void Create()
    {
        ReleasePasses();
        if (material) CoreUtils.Destroy(material);
        material = settings.shader ? CoreUtils.CreateEngineMaterial(settings.shader) : null;
        isRendererFeaturePresent = material != null;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (!material) return;
        isRendererFeaturePresent = true;
        bool active = isGlobalActive && trailIntensity > .001f;
        if (!active && !prepareHistory)
        {
            if (passes.Count > 0) ReleasePasses();
            return;
        }
        var cameraData = renderingData.cameraData;
        var camera = cameraData.camera;
        if (camera.cameraType != CameraType.Game || cameraData.renderType != CameraRenderType.Base ||
            !cameraData.resolveFinalTarget) return;

        if (!passes.TryGetValue(camera, out var pass))
        {
            pass = new AfterimagePass(material);
            passes.Add(camera, pass);
        }
        if (pass.Setup(cameraData.cameraTargetDescriptor, settings, active))
            renderer.EnqueuePass(pass);
    }

    private void ReleasePasses()
    {
        foreach (var pass in passes.Values) pass.Release();
        passes.Clear();
    }

    protected override void Dispose(bool disposing)
    {
        isRendererFeaturePresent = false;
        ReleasePasses();
        if (material) CoreUtils.Destroy(material);
        material = null;
    }
}
