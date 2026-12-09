using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class ReversePhiRenderFeature : ScriptableRendererFeature
{
    public static bool isGlobalActive = false;
    public static float CurrentFlipFrequency { get; private set; } = 10f;

    class ReversePhiPass : ScriptableRenderPass
    {
        public Material material;
        public float blend;
        public float flipFrequency;
        public float sampleRadius;

        private RTHandle heldFrameHandle;
        private int lastTickIndex = -1;
        private bool hasValidHeldFrame = false;

        public ReversePhiPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public void ResetHoldState()
        {
            lastTickIndex = -1;
            hasValidHeldFrame = false;
        }

        public void Dispose()
        {
            heldFrameHandle?.Release();
            heldFrameHandle = null;
            hasValidHeldFrame = false;
        }

        class ReversePhiPassData
        {
            public RTHandle rawHeldHandle;
            public Material material;
            public float blend;
            public float polaritySign;
            public float sampleRadius;
        }

        class CopyPassData
        {
            public TextureHandle source;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null || !isGlobalActive)
            {
                ResetHoldState();
                return;
            }

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.cameraType != CameraType.Game) return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle activeColor = resourceData.activeColorTexture;
            var desc = cameraData.cameraTargetDescriptor;

            if (heldFrameHandle == null || heldFrameHandle.rt == null ||
                heldFrameHandle.rt.width != desc.width || heldFrameHandle.rt.height != desc.height)
            {
                heldFrameHandle?.Release();
                heldFrameHandle = RTHandles.Alloc(
                    desc.width,
                    desc.height,
                    colorFormat: desc.graphicsFormat,
                    name: "ReversePhiHeldFrame"
                );
                hasValidHeldFrame = false;
            }

            TextureHandle heldTexture = renderGraph.ImportTexture(heldFrameHandle);

            // 以固定時間頻率（預設 10 Hz）進行時間採樣保持，消除翻轉間隔期間的連續右移殘留
            int currentTick = Mathf.FloorToInt(Time.time * Mathf.Max(1f, flipFrequency));
            bool shouldCaptureNewFrame = !hasValidHeldFrame || (currentTick != lastTickIndex) || (Time.timeScale == 0f);

            if (shouldCaptureNewFrame)
            {
                lastTickIndex = currentTick;
                hasValidHeldFrame = true;

                using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("ReversePhi_CaptureHeldFrame", out var passData))
                {
                    passData.source = activeColor;
                    builder.UseTexture(passData.source, AccessFlags.Read);
                    builder.SetRenderAttachment(heldTexture, 0);

                    builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                    {
                        Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                    });
                }
            }

            TextureDesc tempDesc = new TextureDesc(desc.width, desc.height);
            tempDesc.colorFormat = desc.graphicsFormat;
            tempDesc.name = "ReversePhiTemp";
            TextureHandle tempTexture = renderGraph.CreateTexture(tempDesc);

            // 暫停選單開啟時維持正極性方便閱讀，遊玩中每一步交替翻轉 +1 / -1
            float polaritySign = (Time.timeScale > 0f && ((currentTick & 1) == 1)) ? -1f : 1f;

            using (var builder = renderGraph.AddRasterRenderPass<ReversePhiPassData>("ReversePhi_LocalContrast", out var passData))
            {
                passData.rawHeldHandle = heldFrameHandle;
                passData.material = material;
                passData.blend = blend;
                passData.polaritySign = polaritySign;
                passData.sampleRadius = sampleRadius;

                builder.UseTexture(heldTexture, AccessFlags.Read);
                builder.SetRenderAttachment(tempTexture, 0);

                builder.SetRenderFunc((ReversePhiPassData data, RasterGraphContext context) =>
                {
                    data.material.SetFloat("_Blend", data.blend);
                    data.material.SetFloat("_PolaritySign", data.polaritySign);
                    data.material.SetFloat("_SampleRadius", data.sampleRadius);
                    data.material.SetTexture("_HeldTex", data.rawHeldHandle);

                    Blitter.BlitTexture(context.cmd, data.rawHeldHandle, new Vector4(1, 1, 0, 0), data.material, 0);
                });
            }

            using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("ReversePhi_ApplyToScreen", out var passData))
            {
                passData.source = tempTexture;
                builder.UseTexture(passData.source, AccessFlags.Read);
                builder.SetRenderAttachment(activeColor, 0);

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
        [Tooltip("局部對比極性反轉強度（預設 1.0，完整呈現 Reverse-Phi 逆向運動）")]
        [Range(0f, 1f)] public float blend = 1.0f;
        [Tooltip("每秒時間採樣與極性翻轉次數（預設 10.0 Hz，搭配展示牆 2.5 週期/秒剛好達成每步 1/4 週期逆向錯覺）")]
        [Range(4f, 16f)] public float flipFrequency = 10.0f;
        [Tooltip("局部平均亮度採樣半徑（螢幕比例，預設 0.065 覆蓋完整黑白條紋週期）")]
        [Range(0.02f, 0.12f)] public float sampleRadius = 0.065f;
    }

    public Settings settings = new Settings();
    private ReversePhiPass pass;
    private Material material;

    public override void Create()
    {
        if (settings.shader == null) return;
        material = CoreUtils.CreateEngineMaterial(settings.shader);
        pass = new ReversePhiPass
        {
            material = this.material,
            blend = settings.blend,
            flipFrequency = settings.flipFrequency,
            sampleRadius = settings.sampleRadius
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        CurrentFlipFrequency = settings.flipFrequency;
        if (material == null || !isGlobalActive) return;

        pass.blend = settings.blend;
        pass.flipFrequency = settings.flipFrequency;
        pass.sampleRadius = settings.sampleRadius;
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        if (material != null) CoreUtils.Destroy(material);
        pass?.Dispose();
    }
}