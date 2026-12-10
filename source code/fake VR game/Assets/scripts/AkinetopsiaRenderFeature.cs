using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

public class AkinetopsiaRenderFeature : ScriptableRendererFeature
{
    public static bool isGlobalActive = false;
    public static float effectIntensity = 1.0f;

    class AkinetopsiaPass : ScriptableRenderPass
    {
        public Material material;
        public float freezeInterval;
        public float ghostTrailWeight;

        private RTHandle frozenFrameRT;
        private RTHandle ghostFrameRT;
        private float holdTimer = 0f;
        private bool hasInitializedFrames = false;
        private int lastProcessedFrame = -1;

        public AkinetopsiaPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public void ResetBuffers()
        {
            holdTimer = 0f;
            hasInitializedFrames = false;
        }

        public void Dispose()
        {
            frozenFrameRT?.Release();
            frozenFrameRT = null;

            ghostFrameRT?.Release();
            ghostFrameRT = null;

            hasInitializedFrames = false;
        }

        class CopyPassData
        {
            public TextureHandle source;
        }

        class AkinetopsiaPassData
        {
            public RTHandle rawFrozenHandle;
            public RTHandle rawGhostHandle;
            public Material material;
            public float intensity;
            public float ghostWeight;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null || !isGlobalActive || effectIntensity <= 0.01f)
            {
                ResetBuffers();
                return;
            }

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (cameraData.cameraType != CameraType.Game) return;

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle activeColor = resourceData.activeColorTexture;
            var desc = cameraData.cameraTargetDescriptor;

            // 1. 配置或重建雙緩衝 RTHandle（當前定格 ＋ 上一格殘影）
            bool needAlloc = (frozenFrameRT == null || frozenFrameRT.rt == null ||
                              frozenFrameRT.rt.width != desc.width || frozenFrameRT.rt.height != desc.height);
            if (needAlloc)
            {
                frozenFrameRT?.Release();
                ghostFrameRT?.Release();

                frozenFrameRT = RTHandles.Alloc(desc.width, desc.height, colorFormat: desc.graphicsFormat, name: "AkinetopsiaFrozenFrame");
                ghostFrameRT = RTHandles.Alloc(desc.width, desc.height, colorFormat: desc.graphicsFormat, name: "AkinetopsiaGhostFrame");
                hasInitializedFrames = false;
            }

            TextureHandle frozenHandle = renderGraph.ImportTexture(frozenFrameRT);
            TextureHandle ghostHandle = renderGraph.ImportTexture(ghostFrameRT);

            // 2. 計算時間間隔，判斷這一幀是否要推進到下一個「時間定格切片」
            bool shouldCaptureNewSlice = false;
            if (lastProcessedFrame != Time.frameCount)
            {
                lastProcessedFrame = Time.frameCount;

                // 暫停或對話期間維持即時更新，避免選單卡住
                if (!hasInitializedFrames || Time.timeScale == 0f || DialogueManager.IsDialogueOpen)
                {
                    shouldCaptureNewSlice = true;
                    holdTimer = 0f;
                }
                else
                {
                    holdTimer += Time.deltaTime;
                    float interval = Mathf.Max(0.06f, freezeInterval);
                    if (holdTimer >= interval)
                    {
                        holdTimer -= interval;
                        shouldCaptureNewSlice = true;
                    }
                }
            }

            if (shouldCaptureNewSlice)
            {
                if (!hasInitializedFrames)
                {
                    // 首幀初始化：同時寫入兩張緩衝
                    using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("Akinetopsia_InitFrozen", out var passData))
                    {
                        passData.source = activeColor;
                        builder.UseTexture(passData.source, AccessFlags.Read);
                        builder.SetRenderAttachment(frozenHandle, 0);
                        builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                        {
                            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                        });
                    }
                    using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("Akinetopsia_InitGhost", out var passData))
                    {
                        passData.source = activeColor;
                        builder.UseTexture(passData.source, AccessFlags.Read);
                        builder.SetRenderAttachment(ghostHandle, 0);
                        builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                        {
                            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                        });
                    }
                    hasInitializedFrames = true;
                }
                else
                {
                    // 先把原本的「當前定格」備份成「上一格殘影」
                    using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("Akinetopsia_ShiftToGhost", out var passData))
                    {
                        passData.source = frozenHandle;
                        builder.UseTexture(passData.source, AccessFlags.Read);
                        builder.SetRenderAttachment(ghostHandle, 0);
                        builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                        {
                            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                        });
                    }

                    // 再擷取最新的螢幕畫面作為新的「當前定格」
                    using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("Akinetopsia_CaptureNewSlice", out var passData))
                    {
                        passData.source = activeColor;
                        builder.UseTexture(passData.source, AccessFlags.Read);
                        builder.SetRenderAttachment(frozenHandle, 0);
                        builder.SetRenderFunc((CopyPassData data, RasterGraphContext context) =>
                        {
                            Blitter.BlitTexture(context.cmd, data.source, new Vector4(1, 1, 0, 0), 0, false);
                        });
                    }
                }
            }

            // 3. 將定格畫面與多重曝光殘影合成輸出至螢幕
            TextureDesc tempDesc = new TextureDesc(desc.width, desc.height);
            tempDesc.colorFormat = desc.graphicsFormat;
            tempDesc.name = "AkinetopsiaCompositeTemp";
            TextureHandle tempTexture = renderGraph.CreateTexture(tempDesc);

            using (var builder = renderGraph.AddRasterRenderPass<AkinetopsiaPassData>("Akinetopsia_Composite", out var passData))
            {
                passData.rawFrozenHandle = frozenFrameRT;
                passData.rawGhostHandle = ghostFrameRT;
                passData.material = material;
                passData.intensity = effectIntensity;
                passData.ghostWeight = (Time.timeScale == 0f || DialogueManager.IsDialogueOpen) ? 0f : ghostTrailWeight;

                builder.UseTexture(frozenHandle, AccessFlags.Read);
                builder.UseTexture(ghostHandle, AccessFlags.Read);
                builder.SetRenderAttachment(tempTexture, 0);

                builder.SetRenderFunc((AkinetopsiaPassData data, RasterGraphContext context) =>
                {
                    data.material.SetFloat("_Intensity", data.intensity);
                    data.material.SetFloat("_GhostWeight", data.ghostWeight);
                    data.material.SetTexture("_FrozenFrameTex", data.rawFrozenHandle);
                    data.material.SetTexture("_GhostFrameTex", data.rawGhostHandle);

                    Blitter.BlitTexture(context.cmd, data.rawFrozenHandle, new Vector4(1, 1, 0, 0), data.material, 0);
                });
            }

            using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>("Akinetopsia_ApplyToScreen", out var passData))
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
        [Tooltip("大腦每幾秒更新一次視覺位置（預設 0.22 秒 ≈ 4.5 FPS，數值越大跳格越劇烈）")]
        [Range(0.08f, 0.50f)]
        public float freezeInterval = 0.22f;

        [Tooltip("上一格定格殘影的疊加濃度（預設 0.28，模擬移動物體的多重曝光殘留）")]
        [Range(0f, 0.5f)]
        public float ghostTrailWeight = 0.28f;
    }

    public Settings settings = new Settings();
    private AkinetopsiaPass pass;
    private Material material;

    public override void Create()
    {
        if (settings.shader == null) return;
        material = CoreUtils.CreateEngineMaterial(settings.shader);
        pass = new AkinetopsiaPass
        {
            material = this.material,
            freezeInterval = settings.freezeInterval,
            ghostTrailWeight = settings.ghostTrailWeight
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null || !isGlobalActive || effectIntensity <= 0.01f) return;

        pass.freezeInterval = settings.freezeInterval;
        pass.ghostTrailWeight = settings.ghostTrailWeight;
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        if (material != null) CoreUtils.Destroy(material);
        pass?.Dispose();
    }
}