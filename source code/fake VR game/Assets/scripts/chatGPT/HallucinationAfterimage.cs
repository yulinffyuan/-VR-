using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>只拍下撲到眼前的幻覺。兩眼共用這張透明的定格影像，不取用全螢幕歷史畫面。</summary>
internal sealed class HallucinationAfterimage : IDisposable
{
    private readonly RenderTexture portrait;
    private readonly Material echo;
    private readonly Mesh quad;
    private readonly float sizeAtUnitDistance;

    public HallucinationAfterimage(GameObject body, Shader shader, Camera camera, Vector3 center)
    {
        // 方形取景略大於畫面高度，讓殘影左右錯開時仍有餘裕。
        float halfSize = 1.4f * Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad);
        sizeAtUnitDistance = 2f * halfSize;
        Matrix4x4 projection = Matrix4x4.Perspective(2f * Mathf.Atan(halfSize) * Mathf.Rad2Deg,
            1f, camera.nearClipPlane, camera.farClipPlane);
        Matrix4x4 view = Matrix4x4.TRS(center, camera.transform.rotation, new Vector3(1f, 1f, -1f)).inverse;
        portrait = RenderTexture.GetTemporary(512, 512, 16, RenderTextureFormat.ARGB32);
        portrait.wrapMode = TextureWrapMode.Clamp;
        portrait.filterMode = FilterMode.Bilinear;
        Capture(body, shader, GL.GetGPUProjectionMatrix(projection, true) * view);
        echo = new Material(shader) { name = "Hallucination echo" };
        echo.SetTexture("_Portrait", portrait);
        quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
    }

    private void Capture(GameObject body, Shader shader, Matrix4x4 viewProjection)
    {
        var materials = new Dictionary<Material, Material>();
        using var commands = new CommandBuffer { name = "Capture hallucination" };
        commands.SetRenderTarget(portrait);
        commands.ClearRenderTarget(true, true, Color.clear);
        foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is SpriteRenderer || renderer is SkinnedMeshRenderer || renderer is MeshRenderer))
                continue;
            Material[] sources = renderer.sharedMaterials;
            for (int i = 0; i < sources.Length; i++)
            {
                Material source = sources[i];
                if (source == null) continue;
                if (!materials.TryGetValue(source, out Material capture))
                {
                    capture = new Material(shader);
                    capture.SetMatrix("_PortraitVP", viewProjection);
                    if (renderer is SpriteRenderer sprite && sprite.sprite != null)
                        capture.mainTexture = sprite.sprite.texture;
                    else if (source.HasProperty("_BaseMap") || source.HasProperty("_MainTex"))
                    {
                        capture.mainTexture = source.mainTexture;
                        capture.mainTextureScale = source.mainTextureScale;
                        capture.mainTextureOffset = source.mainTextureOffset;
                    }
                    if (source.HasProperty("_BaseColor")) capture.SetColor("_Tint", source.GetColor("_BaseColor"));
                    else if (source.HasProperty("_Color")) capture.SetColor("_Tint", source.GetColor("_Color"));
                    materials.Add(source, capture);
                }
                commands.DrawRenderer(renderer, capture, i, 0);
            }
        }
        Graphics.ExecuteCommandBuffer(commands);
        foreach (Material capture in materials.Values) UnityEngine.Object.Destroy(capture);
    }

    public void Draw(Vector3 center, Quaternion rotation, float distance, float fade, float strength, bool duringImpact)
    {
        echo.SetVector("_Echo", new Vector4(fade, strength, duringImpact ? 1f : 0f, 0f));
        Vector3 position = center + rotation * Vector3.forward * distance;
        float size = distance * sizeAtUnitDistance;
        Graphics.RenderMesh(new RenderParams(echo), quad, 0,
            Matrix4x4.TRS(position, rotation, new Vector3(size, size, 1f)));
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(echo);
        RenderTexture.ReleaseTemporary(portrait);
    }
}
