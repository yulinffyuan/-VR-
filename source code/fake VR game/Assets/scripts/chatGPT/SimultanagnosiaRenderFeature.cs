using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class SimultanagnosiaRenderFeature : ScriptableRendererFeature
{
    public Shader shader;
    private Material material;
    private AttentionPass pass;

    public override void Create()
    {
        CoreUtils.Destroy(material);
        material = shader ? CoreUtils.CreateEngineMaterial(shader) : null;
        pass = material ? new AttentionPass(material) : null;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
    {
        var mode = SimultanagnosiaController.Active;
        Camera cam = data.cameraData.camera;
        if (mode && pass != null && cam.cameraType == CameraType.Game && mode.Observes(cam))
            renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    private sealed class AttentionPass : ScriptableRenderPass
    {
        private readonly Material material;
        private static readonly int Fog = Shader.PropertyToID("_SimFog");
        private static readonly int Params = Shader.PropertyToID("_SimParams");
        private static readonly int Shape = Shader.PropertyToID("_SimShape");
        private static readonly int Mask = Shader.PropertyToID("_SimAttentionMask");
        private static readonly Vector4 Scale = new(1, 1, 0, 0);

        internal AttentionPass(Material mat)
        {
            material = mat;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        private sealed class Data
        {
            internal Material mat;
            internal TextureHandle source;
            internal SimultanagnosiaController.Group group;
            internal int layers;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer context)
        {
            var mode = SimultanagnosiaController.Active;
            var res = context.Get<UniversalResourceData>();
            if (!mode || res.isActiveTargetBackBuffer) return;
            var source = res.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            int width = Mathf.Max(1, Mathf.RoundToInt(desc.width * mode.maskResolution));
            int height = Mathf.Max(1, Mathf.RoundToInt(desc.height * mode.maskResolution));
            var mask = graph.CreateTexture(new TextureDesc(width, height)
            {
                name = "Simultanagnosia environment and object",
                colorFormat = GraphicsFormat.R8G8B8A8_UNorm,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            });
            var tint = mode.backgroundColor;
            material.SetVector(Fog, QualitySettings.activeColorSpace == ColorSpace.Linear ? tint.linear : tint);
            material.SetVector(Params, new Vector4(mode.backgroundVisibility, mode.environmentContrast,
                mode.navigationAssistance, mode.FocusWeight));
            material.SetVector(Shape, new Vector4(1f / width, 1f / height, mode.peripheralBlur, mode.depthTolerance));
            using (var builder = graph.AddRasterRenderPass<Data>("Simultanagnosia / object mask", out var data))
            {
                data.source = source;
                data.mat = material;
                data.layers = context.Get<UniversalCameraData>().camera.cullingMask;
                data.group = mode.Focus;
                builder.UseTexture(source);
                builder.UseTexture(res.cameraDepthTexture);
                builder.SetRenderAttachment(mask, 0, AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(mask, Mask);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    Blitter.BlitTexture(ctx.cmd, d.source, Scale, d.mat, 0);
                    if (d.group == null) return;
                    foreach (var part in d.group.parts)
                    {
                        var renderer = part.renderer;
                        if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                            renderer.forceRenderingOff || (d.layers & (1 << renderer.gameObject.layer)) == 0) continue;
                        for (int sub = 0; sub < part.submeshes; sub++)
                            ctx.cmd.DrawRenderer(renderer, d.mat, sub, 1);
                    }
                });
            }
            desc.name = "Simultanagnosia composite";
            desc.clearBuffer = false;
            var output = graph.CreateTexture(desc);
            using (var builder = graph.AddRasterRenderPass<Data>("Simultanagnosia / composite", out var data))
            {
                data.source = source;
                data.mat = material;
                builder.UseTexture(source);
                builder.UseTexture(mask);
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, d.source, Scale, d.mat, 2));
            }
            res.cameraColor = output;
        }
    }
}
