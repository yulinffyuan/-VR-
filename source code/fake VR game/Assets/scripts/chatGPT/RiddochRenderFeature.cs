using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Experimental.Rendering;

public sealed class RiddochRenderFeature : ScriptableRendererFeature
{
    public Shader shader;
    private Material material;
    private MotionPass pass;

    public override void Create()
    {
        if (material) CoreUtils.Destroy(material);
        material = shader ? CoreUtils.CreateEngineMaterial(shader) : null;
        pass = material ? new MotionPass(material) : null;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var mode = RiddochModeController.Active;
        var cam = renderingData.cameraData.camera;
        if (mode && pass != null && cam.cameraType == CameraType.Game && mode.Observes(cam))
            renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        if (material) CoreUtils.Destroy(material);
        material = null;
        pass = null;
    }

    private sealed class MotionPass : ScriptableRenderPass
    {
        private readonly Material material;
        private static readonly int Background = Shader.PropertyToID("_Background");
        private static readonly int Tint = Shader.PropertyToID("_MotionTint");
        private static readonly int MaskInfo = Shader.PropertyToID("_MaskInfo");
        private static readonly int Response = Shader.PropertyToID("_Response");
        private static readonly int Assistance = Shader.PropertyToID("_Assistance");

        public MotionPass(Material value)
        {
            material = value;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Color);
        }

        private sealed class Data
        {
            internal Mesh mesh;
            internal Material mat;
            internal TextureHandle mask;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var mode = RiddochModeController.Active;
            var res = frameData.Get<UniversalResourceData>();
            if (!mode || res.isActiveTargetBackBuffer) return;
            var desc = graph.GetTextureDesc(res.activeColorTexture);
            int w = Mathf.Max(1, Mathf.RoundToInt(desc.width * mode.maskScale));
            int h = Mathf.Max(1, Mathf.RoundToInt(desc.height * mode.maskScale));
            var mask = graph.CreateTexture(new TextureDesc(w, h)
            {
                name = "Riddoch low resolution mask",
                colorFormat = GraphicsFormat.R8G8B8A8_UNorm,
                clearBuffer = true, clearColor = Color.clear,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            });
            // 這兩個顏色是常數緩衝區向量，需自行將 Inspector 的 sRGB 色票轉至工作色域。
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            material.SetVector(Background, linear ? mode.background.linear : mode.background);
            material.SetVector(Tint, linear ? mode.motionColor.linear : mode.motionColor);
            material.SetVector(MaskInfo, new Vector4(1f/w, 1f/h, mode.softness, mode.brightness));
            material.SetVector(Response, new Vector4(mode.contrastSensitivity, mode.contrastFloor,
                mode.colorRetention, 0));
            material.SetVector(Assistance, new Vector4(mode.Navigation, mode.proximityHint, mode.warningDistance, 0));
            using (var builder = graph.AddRasterRenderPass<Data>("Riddoch / motion and depth", out var data))
            {
                data.mesh = mode.Mask;
                data.mat = material;
                builder.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                builder.UseTexture(res.cameraOpaqueTexture, AccessFlags.Read);
                builder.SetRenderAttachment(mask, 0, AccessFlags.Write);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                {
                    // 用低解析度深度樣本提供微弱的近牆感，永遠不把場景原圖送到螢幕。
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.mat, 0, MeshTopology.Triangles, 3, 1);
                    if (d.mesh && d.mesh.vertexCount > 0)
                        ctx.cmd.DrawMesh(d.mesh, Matrix4x4.identity, d.mat, 0, 1);
                });
            }
            desc.name = "Riddoch composite";
            desc.clearBuffer = false;
            var output = graph.CreateTexture(desc);
            using (var builder = graph.AddRasterRenderPass<Data>("Riddoch / soft composite", out var data))
            {
                data.mat = material;
                data.mask = mask;
                builder.UseTexture(mask, AccessFlags.Read);
                builder.SetRenderAttachment(output, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, d.mask, new Vector4(1,1,0,0), d.mat, 2));
            }
            res.cameraColor = output;
        }
    }
}
