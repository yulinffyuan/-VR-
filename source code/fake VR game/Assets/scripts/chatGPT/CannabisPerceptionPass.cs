using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// 放在透明物件之前，讓 World Space 的雙眼介面與字幕維持清晰。
internal sealed class CannabisPerceptionPass : ScriptableRenderPass
{
    private readonly Material material;

    public CannabisPerceptionPass(Material material)
    {
        this.material = material;
        renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
        requiresIntermediateTexture = true;
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
    {
        var resources = frameData.Get<UniversalResourceData>();
        if (!material || resources.isActiveTargetBackBuffer) return;
        var source = resources.activeColorTexture;
        if (!source.IsValid()) return;
        var desc = graph.GetTextureDesc(source);
        desc.name = "CannabisPerceptionColor";
        desc.clearBuffer = false;
        var result = graph.CreateTexture(desc);
        var blit = new RenderGraphUtils.BlitMaterialParameters(source, result, material, 0);
        graph.AddBlitPass(blit, passName: "CannabisPerception");
        resources.cameraColor = result;
    }
}
