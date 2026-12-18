using System;
using TMPro;
using UnityEngine;

// 將較淡的姓名放在原字幕的字格上。原句仍只排一次，名字長度不同也不推動後半句。
internal sealed class DialogueNameOverlap
{
    private readonly string heard, spoken;
    private readonly float startTime, duration, opacity;
    private readonly PerceptualAudioManager audio;
    private TextMeshProUGUI body, layer;
    private float measuredSize, naturalWidth;

    internal int First { get; private set; }
    internal int End { get; private set; }
    internal bool Waiting => Progress < 0f;

    // 未掛錄音時以遊戲時間計時，暫停選單也會暫停重疊。已排程的聲音結束後不再啟動靜音計時。
    private float Progress => audio ? audio.NameOverlapProgress ?? 1f : (Time.time - startTime) / duration;

    internal DialogueNameOverlap(string heard, string spoken, float start, float duration, float opacity)
    {
        this.heard = heard;
        this.spoken = spoken;
        this.duration = Mathf.Max(0.1f, duration);
        this.opacity = Mathf.Clamp01(opacity);
        startTime = Time.time + Mathf.Clamp(start, 0f, 3f);
        var manager = PerceptualAudioManager.Instance;
        if (manager && manager.NameOverlapProgress.HasValue) audio = manager;
    }

    internal bool Bind(TextMeshProUGUI text)
    {
        const string tag = "<nobr>";
        int marker = text.text.IndexOf(tag + heard + "</nobr>", StringComparison.Ordinal);
        if (marker < 0) return false;

        // TMP 的原字串索引包含富文字標記，maxVisibleCharacters 只計算實際字元。
        int start = marker + tag.Length;
        var info = text.textInfo;
        int i = 0;
        while (i < info.characterCount && info.characterInfo[i].index < start) i++;
        if (i == info.characterCount || info.characterInfo[i].index != start) return false;
        First = i;
        while (i < info.characterCount && info.characterInfo[i].index < start + heard.Length) i++;
        End = i;
        body = text;
        return true;
    }

    internal bool Refresh()
    {
        if (!body || !body.isActiveAndEnabled || End > body.textInfo.characterCount) return false;
        float t = Progress;
        if (t >= 1f) return false;
        if (t < 0f || body.maxVisibleCharacters < End) return true;

        var first = body.textInfo.characterInfo[First];
        var last = body.textInfo.characterInfo[End - 1];
        if (first.lineNumber != last.lineNumber || first.pointSize <= 0f) return false;
        if (!layer)
        {
            var obj = new GameObject("OverlappingNameText", typeof(RectTransform));
            obj.layer = body.gameObject.layer;
            obj.transform.SetParent(body.transform, false);
            layer = obj.AddComponent<TextMeshProUGUI>();
            layer.raycastTarget = false;
            layer.font = body.font;
            layer.fontSharedMaterial = body.fontSharedMaterial;
            layer.fontStyle = body.fontStyle;
            layer.characterSpacing = body.characterSpacing;
            layer.alignment = TextAlignmentOptions.Baseline;
            layer.textWrappingMode = TextWrappingModes.NoWrap;
            layer.overflowMode = TextOverflowModes.Overflow;
            layer.richText = false;
            layer.color = new Color32(23, 102, 105, 255);
            layer.text = spoken;
        }

        // 直接使用正文的局部座標，雙眼畫布與觸控模式改變縮放時仍貼齊姓名。
        if (!Mathf.Approximately(measuredSize, first.pointSize))
        {
            layer.fontSize = measuredSize = first.pointSize;
            naturalWidth = Mathf.Max(1f, layer.GetPreferredValues(spoken).x);
        }
        float width = last.xAdvance - first.origin;
        var rect = layer.rectTransform;
        rect.localScale = new Vector3(width / naturalWidth, 1f, 1f);
        rect.localPosition = new Vector3(first.origin + width * 0.5f + measuredSize * 0.06f,
            first.baseLine + measuredSize * 0.18f, 0f);
        layer.alpha = opacity * Mathf.SmoothStep(0f, 1f, Mathf.Min(t / 0.09f, (1f - t) / 0.23f));
        return true;
    }

    internal void Clear()
    {
        if (!layer) return;
        layer.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(layer.gameObject);
    }
}
