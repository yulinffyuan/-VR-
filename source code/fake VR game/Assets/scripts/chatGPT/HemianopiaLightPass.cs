using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// 只為模式 13 的主眼插入一次低頻取樣，不更改 PC / Mobile 的共用 Renderer。
internal sealed class HemianopiaLightPass : ScriptableRenderPass
{
    private sealed class Data
    {
        internal Material material;
        internal TextureHandle source;
    }

    private readonly Material material;
    private RTHandle average;
    private float previousTime, side;
    public bool Ready { get; private set; }

    internal HemianopiaLightPass(Material mat)
    {
        renderPassEvent = RenderPassEvent.AfterRenderingSkybox;
        requiresIntermediateTexture = true;
        material = mat;
    }

    internal void Sample(Camera camera, float sign, float speed, float hz)
    {
        if (average == null)
        {
            average = RTHandles.Alloc(1, 1, colorFormat: GraphicsFormat.R8G8B8A8_UNorm,
                name: "Hemianopia visible field average");
            material.SetTexture("_Average", average.rt);
        }
        float now = Time.unscaledTime;
        float dt = now - previousTime;
        if (side != sign || !average.rt.IsCreated()) Reset();
        if (Ready && dt < 1f / Mathf.Max(1, hz)) return;
        side = sign;
        previousTime = now;
        material.SetFloat("_Blend", Ready ? 1f - Mathf.Exp(-speed * dt) : 1f);
        camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer context)
    {
        var resources = context.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer || average == null) return;
        var target = graph.ImportTexture(average);
        using var builder = graph.AddRasterRenderPass<Data>("Hemianopia / visible light", out var data);
        data.material = material;
        data.source = resources.activeColorTexture;
        builder.UseTexture(data.source);
        builder.SetRenderAttachment(target, 0, Ready ? AccessFlags.ReadWrite : AccessFlags.WriteAll);
        // 後續透明物件透過材質讀取常駐的 1×1 貼圖，不做 CPU 讀回。
        builder.AllowPassCulling(false);
        builder.AllowGlobalStateModification(true);
        builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
            Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 1));
        Ready = true;
    }

    internal void Reset() => Ready = false;

    internal void Dispose()
    {
        average?.Release();
        average = null;
        Reset();
    }
}
