using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public class HyperopiaBlurPass : ScriptableRenderPass
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int FarBlurRadiusId = Shader.PropertyToID("_FarBlurRadius");
    private static readonly int NearBlurRadiusId = Shader.PropertyToID("_NearBlurRadius");
    private static readonly int NearDistanceId = Shader.PropertyToID("_NearDistance");
    private static readonly int FarDistanceId = Shader.PropertyToID("_FarDistance");
    private static readonly int DepthTexId = Shader.PropertyToID("_HyperopiaDepthTex");

    private Material material;
    private float intensity;
    private float farBlurRadius;
    private float nearBlurRadius;
    private float nearDistance;
    private float farDistance;

    public HyperopiaBlurPass()
    {
        renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        requiresIntermediateTexture = true;
        ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    public void Setup(
        Material blurMaterial,
        float effectIntensity,
        float farRadius,
        float nearRadius,
        float nearDist,
        float farDist)
    {
        material = blurMaterial;
        intensity = effectIntensity;
        farBlurRadius = farRadius;
        nearBlurRadius = nearRadius;
        nearDistance = nearDist;
        farDistance = farDist;
    }

    private class BlurPassData
    {
        public TextureHandle source;
        public TextureHandle depthTexture;
        public Material material;
        public float intensity;
        public float farBlurRadius;
        public float nearBlurRadius;
        public float nearDistance;
        public float farDistance;
        public int shaderPassIndex;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (material == null || intensity <= 0.001f)
            return;

        UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
        if (cameraData.cameraType != CameraType.Game || cameraData.renderType != CameraRenderType.Base)
            return;

        UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
        if (resourceData.isActiveTargetBackBuffer || !resourceData.activeColorTexture.IsValid())
            return;

        TextureHandle depthTexture = resourceData.cameraDepthTexture;
        if (!depthTexture.IsValid())
            return;

        TextureHandle activeColor = resourceData.activeColorTexture;
        TextureDesc tempDesc = activeColor.GetDescriptor(renderGraph);
        tempDesc.depthBufferBits = 0;
        tempDesc.clearBuffer = false;
        tempDesc.name = "HyperopiaBlurTemp";
        TextureHandle tempColor = renderGraph.CreateTexture(tempDesc);

        AddBlurPass(renderGraph, "HyperopiaBlur_Horizontal", activeColor, tempColor, depthTexture, 0);
        AddBlurPass(renderGraph, "HyperopiaBlur_Vertical", tempColor, activeColor, depthTexture, 1);
    }

    private void AddBlurPass(
        RenderGraph renderGraph,
        string passName,
        TextureHandle source,
        TextureHandle destination,
        TextureHandle depthTexture,
        int shaderPassIndex)
    {
        using (var builder = renderGraph.AddRasterRenderPass<BlurPassData>(passName, out var passData))
        {
            passData.source = source;
            passData.depthTexture = depthTexture;
            passData.material = material;
            passData.intensity = intensity;
            passData.farBlurRadius = farBlurRadius;
            passData.nearBlurRadius = nearBlurRadius;
            passData.nearDistance = nearDistance;
            passData.farDistance = farDistance;
            passData.shaderPassIndex = shaderPassIndex;

            builder.UseTexture(passData.source, AccessFlags.Read);
            builder.UseTexture(passData.depthTexture, AccessFlags.Read);
            builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

            builder.SetRenderFunc(static (BlurPassData data, RasterGraphContext context) =>
            {
                data.material.SetFloat(IntensityId, data.intensity);
                data.material.SetFloat(FarBlurRadiusId, data.farBlurRadius);
                data.material.SetFloat(NearBlurRadiusId, data.nearBlurRadius);
                data.material.SetFloat(NearDistanceId, data.nearDistance);
                data.material.SetFloat(FarDistanceId, data.farDistance);
                data.material.SetTexture(DepthTexId, data.depthTexture);

                Blitter.BlitTexture(context.cmd, data.source, new Vector4(1f, 1f, 0f, 0f), data.material, data.shaderPassIndex);
            });
        }
    }
}
