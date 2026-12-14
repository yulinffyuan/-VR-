using UnityEngine;

/// <summary>保留全螢幕背景，僅調整選單內容。使用 Canvas 座標，兼容雙眼的 World Space 畫布。</summary>
[RequireComponent(typeof(RectTransform))]
public sealed class MenuContentFit : MonoBehaviour
{
    [SerializeField] private RectTransform content;

    private void OnEnable() => Fit();
    private void OnRectTransformDimensionsChange() => Fit();

    private void Fit()
    {
        if (!isActiveAndEnabled || !content) return;
        Rect viewport = ((RectTransform)transform).rect;
        Vector2 size = content.rect.size;
        if (viewport.width <= 0 || viewport.height <= 0 || size.x <= 0 || size.y <= 0) return;

        float scale = Mathf.Min(viewport.height / 1080f, viewport.width * 0.9f / size.x);
        content.localScale = Vector3.one * scale;
    }
}
