using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// 模式 6 專用的執行期材質。使用現成網格，走廊窗洞和教室入口不需要另做遮罩。
internal sealed class LsdGalleryVisuals : IDisposable
{
    private readonly PsychedelicMushroomManager route;
    private readonly Material paint, lion, corridor, originalPaint, originalLion;
    private readonly MeshRenderer surface;
    private readonly MeshFilter copy;
    private float time;
    private bool applied;
    private static readonly int Motion = Shader.PropertyToID("_Motion");
    private static readonly int Reach = Shader.PropertyToID("_Reach");
    private static readonly int Layout = Shader.PropertyToID("_Layout");
    private static readonly int Trail = Shader.PropertyToID("_Trail");
    private static readonly int Wash = Shader.PropertyToID("_Wash");
    private static readonly int Amber = Shader.PropertyToID("_Amber");
    private static readonly int Azure = Shader.PropertyToID("_Azure");

    internal LsdGalleryVisuals(PsychedelicMushroomManager owner)
    {
        route = owner;
        originalPaint = owner.abstractPainting.sharedMaterial;
        originalLion = owner.lionPainting.sharedMaterial;
        paint = Make("I Painting", 0);
        lion = Make("IV Lion", 1);
        corridor = Make("II–IV Passage", 2);
        var go = new GameObject("LSD 西廊表面");
        go.transform.SetParent(owner.passageMesh.transform, false);
        copy = go.AddComponent<MeshFilter>();
        surface = go.AddComponent<MeshRenderer>();
        surface.shadowCastingMode = ShadowCastingMode.Off;
        surface.receiveShadows = false;
        surface.enabled = false;
        // 在第一次互動之前綁定整個西廊，避免顯示地紋的當幀才配置陣列。
        BindMesh();
        // 結尾的彩色紋理由這幅畫本身取色。
        corridor.SetTexture("_MainTex", owner.lionPainting.sprite.texture);
    }

    private void BindMesh()
    {
        var mesh = route.passageMesh.sharedMesh;
        if (!mesh) return;
        copy.sharedMesh = mesh;
        var materials = new Material[mesh.subMeshCount];
        for (int i = 0; i < materials.Length; i++) materials[i] = corridor;
        surface.sharedMaterials = materials;
    }

    private Material Make(string label, int kind)
    {
        var material = new Material(route.galleryShader) { name = "LSD " + label };
        material.SetFloat("_Kind", kind);
        // 先畫牆面，再疊掛畫。兩者均不寫入原材質資產。
        material.renderQueue = kind == 2 ? 2980 : 2990;
        return material;
    }

    private void SetPaintings(bool active)
    {
        if (applied == active) return;
        applied = active;
        if (route.abstractPainting) route.abstractPainting.sharedMaterial = active ? paint : originalPaint;
        if (route.lionPainting) route.lionPainting.sharedMaterial = active ? lion : originalLion;
    }

    internal void Draw(Vector3 eye, float gaze, float trailAge, float flow, float stretch,
        float flood, bool active)
    {
        SetPaintings(active);
        bool visible = active && trailAge > 0;
        if (surface.enabled != visible) surface.enabled = visible;
        if (!active) return;
        time += Mathf.Min(Time.deltaTime, .067f);
        var p = route.painting;
        var t = route.trail;
        var h = route.passage;
        var f = route.finale;
        var start = route.abstractPainting.bounds.center;
        var end = route.lionPainting.bounds.center;
        float near = 1 - Mathf.SmoothStep(0, 1, Vector3.Distance(eye,end) / 15);
        paint.SetVector(Motion, new Vector4(time*p.breathSpeed, p.breath, p.paintDrift,
            Mathf.Lerp(p.idleStrength, 1, gaze)));
        lion.SetVector(Motion, new Vector4(time*f.speed, f.maneMotion, f.eyeStability,
            Mathf.Clamp01(.07f + near*.62f + flood*2)));
        lion.SetVector(Reach, new Vector4(stretch*h.recession, flood, 0, 0));
        if (!surface.enabled) return;
        if (copy.sharedMesh != route.passageMesh.sharedMesh) BindMesh();
        corridor.SetColor(Amber,t.amber);
        corridor.SetColor(Azure,t.azure);
        corridor.SetVector(Layout,new Vector4(start.x,start.z,end.x,end.z));
        corridor.SetVector(Trail,new Vector4(t.sealX, t.halfWidth,t.patternDensity,t.opacity));
        corridor.SetVector(Motion,new Vector4(time,trailAge*t.spreadSpeed,t.sealRadius,start.y));
        corridor.SetVector(Reach,new Vector4(h.startX,h.endX,flow,stretch*h.contrast));
        corridor.SetVector(Wash,new Vector4(flood,f.coverage,f.ribbonDensity,f.speed));
    }

    public void Dispose()
    {
        SetPaintings(false);
        if (surface) Object.Destroy(surface.gameObject);
        Object.Destroy(paint);
        Object.Destroy(lion);
        Object.Destroy(corridor);
    }
}
