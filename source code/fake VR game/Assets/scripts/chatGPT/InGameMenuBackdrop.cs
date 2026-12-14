using UnityEngine;
using UnityEngine.UI;

/// <summary>只延伸遊戲內選單的純色底圖，讓雙眼視口都能完整覆蓋。</summary>
[RequireComponent(typeof(Image))]
public sealed class InGameMenuBackdrop : BaseMeshEffect
{
    protected override void OnEnable()
    {
        base.OnEnable();
        // 對話開啟時會調整繪製順序。暫停與設定須能擋住其按鈕。
        if (Application.isPlaying) transform.SetAsLastSibling();
    }

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || !graphic.canvas) return;
        var canvas = graphic.canvas.rootCanvas;
        var eye = canvas.worldCamera;
        if (canvas.renderMode != RenderMode.WorldSpace || !eye) return;

        // 左右相機對稱，畫布在兩眼中間。以較遠的視口邊界決定兩側的延伸量。
        var rect = graphic.rectTransform;
        var center = rect.rect.center;
        float depth = eye.WorldToViewportPoint(rect.TransformPoint(center)).z;
        if (depth <= 0f) return;
        Vector2 min = rect.InverseTransformPoint(eye.ViewportToWorldPoint(new Vector3(0f, 0f, depth)));
        Vector2 max = rect.InverseTransformPoint(eye.ViewportToWorldPoint(new Vector3(1f, 1f, depth)));
        Vector2 extent = Vector2.Max(center - min, max - center) * 1.02f;

        var v = new UIVertex();
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref v, i);
            v.position.x = center.x + Mathf.Sign(v.position.x - center.x) * extent.x;
            v.position.y = center.y + Mathf.Sign(v.position.y - center.y) * extent.y;
            mesh.SetUIVertex(v, i);
        }
    }
}
