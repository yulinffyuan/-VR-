using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class VisualAfterimageRenderFeature : ScriptableRendererFeature
{
    public static bool isGlobalActive = false;
    public static float trailIntensity = 0f;
    public static float chromaticTrail = 0.5f;
    public static bool isRendererFeaturePresent = false;

    class AfterimagePass : ScriptableRenderPass
    {
        public Material material;
        public float maxPersistence;
        public float chromaticStrength;

        private RTHandle historyHandle;
        private bool hasValidHistory = false;

        public AfterimagePass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public void Dispose()
        {
            historyHandle?.Release();
            historyHandle = null;
            hasValidHistory = false;
        }

        class PassData
        {
            public TextureHandle source;
            public RTHandle rawHistoryHandle;
            public Material material;
            public float persistence;
            public float chromatic;
        }

        class CopyPassData
        {
            public TextureHandle source;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null || !isGlobalActive || trailIntensity <= 0.001f)
            {
                hasValidHistory = false;
                return;
            }

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

            TextureHandle activeColor = resourceData.activeColorTexture;
            var desc = cameraData.cameraTargetDescriptor;

            if (historyHandle == null || historyHandle.rt == null ||
                historyHandle.rt.width != desc.width || historyHandle.rt.height != desc.height)
            {
                historyHandle?.Release();
                historyHandle = RTHandles.Alloc(
                    desc.width,
                    desc.height,
                    colorFormat: desc.graphicsFormat,
                    name: "VisualAfterimageHistory"
                );
                hasValidHistory = false;
            }

            TextureHandle historyTexture = renderGraph.ImportTexture(historyHandle);

            TextureDesc tempDesc = new TextureDesc(desc.width, desc.height);
            tempDesc.colorFormat = desc.graphicsFormat;
            tempDesc.name = "VisualAfterimageTemp";
            TextureHandle tempTexture = renderGraph.CreateTexture(tempDesc);

            // 首幀啟動時先寫入乾淨歷史畫面，避免混合到未初始化緩衝區造成閃黑
            float effectivePersistence = hasValidHistory
                ? Mathf.Clamp(trailIntensity * maxPersistence, 0f, 0.90f)
                : 0f;
            hasValidHistory = true;

            // 1. 將當前畫面與歷史殘影緩衝區混合
            using (var builder = renderGraph.AddRasterRenderPass<PassData>("VisualAfterimage_Blend", out var passData))
            {
                passData.source = activeColor;
                passData.rawHistoryHandle = historyHandle;
                passData.material = material;
                passData.persistence = effectivePersistence;
                passData.chromatic = chromaticStrength * chromaticTrail;

                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.UseTexture(historyTexture, AccessFlags.Read);
                builder.SetRenderAttachment(tempTexture, 0);

                builder.SetRenderFunc((PassData data, RasterGraphContext context) =>
                {
                    data.material.SetFloat("_TrailPersistence", data.persistence);
                    data.material.SetFloat("_ChromaticTrail", data.chromatic);
                    data.material.SetTexture("_HistoryTex", data.rawHistoryHandle);

                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), data.material, 0);
                });
            }

            // 2. 輸出混合結果到主螢幕
            using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("VisualAfterimage_Apply", out var passData))
            {
                passData.source = tempTexture;
                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.SetRenderAttachment(activeColor, 0);

                builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                });
            }

            // 3. 儲存混合後的畫面供下一幀延續指數衰減殘影拖尾
            using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("VisualAfterimage_SaveHistory", out var passData))
            {
                passData.source = tempTexture;
                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.SetRenderAttachment(historyTexture, 0);

                builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                });
            }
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
    private AfterimagePass pass;
    private Material material;

    public override void Create()
    {
        isRendererFeaturePresent = true;
        if (settings.shader == null) return;
        material = CoreUtils.CreateEngineMaterial(settings.shader);
        pass = new AfterimagePass
        {
            material = this.material,
            maxPersistence = settings.maxPersistence,
            chromaticStrength = settings.chromaticStrength
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        isRendererFeaturePresent = true;
        if (material == null || !isGlobalActive || trailIntensity <= 0.001f) return;

        pass.maxPersistence = settings.maxPersistence;
        pass.chromaticStrength = settings.chromaticStrength;
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        isRendererFeaturePresent = false;
        if (material != null) CoreUtils.Destroy(material);
        pass?.Dispose();
    }
}