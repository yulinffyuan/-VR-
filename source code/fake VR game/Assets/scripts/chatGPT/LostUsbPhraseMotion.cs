using UnityEngine;
using Drift = LostUsbDialogueDatabase.Drift;

// 座標以片段區的左上角為原點，向右、向下為正。每輪保留一份，回顧對話不會重抽。
internal sealed class LostUsbPhraseMotion
{
    internal sealed class Tile
    {
        public Vector2 Center, Size, HalfBounds;
        public float Angle;
        public bool Pinned;
        internal Vector2 direction;
        internal float phase, pace;
    }

    internal readonly Drift Settings;
    internal Tile[] Tiles { get; private set; }
    internal float Height { get; private set; }
    internal bool Paused;
    private Vector4 geometry;
    private Vector2 low, high;
    private float gap;
    // 不消耗遊戲共用的亂數序列，避免影響任務或座位抽選。
    private static readonly System.Random Random = new();
    private static float Unit() => (float)Random.NextDouble();
    private Vector4 Geometry => new(Settings.widthPercent, Settings.heightPercent, Settings.maxTilt, Settings.gap);
    internal bool NeedsLayout => Tiles == null || geometry != Geometry;

    internal LostUsbPhraseMotion(Drift settings) => Settings = settings;

    internal void Arrange(float width, Vector2[] sizes)
    {
        geometry = Geometry;
        gap = Mathf.Clamp(Settings.gap, 6, 50);
        int count = sizes.Length;
        Tiles = new Tile[count];
        float area = 0, widest = 0;
        var order = new int[count];
        for (int i = 0; i < count; i++)
        {
            var tile = Tiles[i] = new Tile();
            tile.Size = sizes[i];
            tile.Angle = (Unit() * 2 - 1) * Mathf.Clamp(Settings.maxTilt, 0, 12);
            float angle = Mathf.Abs(tile.Angle) * Mathf.Deg2Rad;
            var swapped = new Vector2(tile.Size.y, tile.Size.x);
            // 包含傾斜後的四個角以及按鈕外框。
            tile.HalfBounds = (tile.Size * Mathf.Cos(angle) + swapped * Mathf.Sin(angle)) * .5f + Vector2.one * 2f;
            float heading = Unit() * Mathf.PI * 2;
            tile.direction = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
            tile.phase = Unit() * Mathf.PI * 2;
            tile.pace = Unit();
            area += (tile.HalfBounds.x * 2 + gap) * (tile.HalfBounds.y * 2 + gap);
            widest = Mathf.Max(widest, tile.HalfBounds.x * 2);
            order[i] = i;
        }
        // 較長的語句先找空位，索引和答案順序不跟著變動。
        System.Array.Sort(order, (a, b) => Tiles[b].HalfBounds.x.CompareTo(Tiles[a].HalfBounds.x));
        Height = Mathf.Max(count <= 3 ? 198 : count <= 6 ? 305 : 422, area / (width * .57f));
        var span = new Vector2(width - 32, Height - 32);
        var requested = new Vector2(Mathf.Max(widest + 2, span.x * Mathf.Clamp(Settings.widthPercent, 50, 100) * .01f),
            span.y * Mathf.Clamp(Settings.heightPercent, 50, 100) * .01f);
        for (int attempt = 0; attempt < 12; attempt++)
        {
            var size = Vector2.Lerp(requested, span, Mathf.Floor(attempt / 3f) / 3f);
            low = new Vector2(16, 16) + (span - size) * .5f;
            high = low + size;
            if (Scatter(order)) return;
        }
        // 片段過長或數量過多時，以保留間距的換行排列起步，增加卡片高度再套用整體縮放。
        float x = 16, y = 16, rowHeight = 0;
        foreach (int index in order)
        {
            var tile = Tiles[index];
            var size = tile.HalfBounds * 2;
            if (x + size.x > width - 16)
            {
                x = 16;
                y += rowHeight + gap;
                rowHeight = 0;
            }
            tile.Center = new Vector2(x, y) + tile.HalfBounds;
            x += size.x + gap;
            rowHeight = Mathf.Max(rowHeight, size.y);
        }
        Height = Mathf.Max(Height, y + rowHeight + 16);
        low = new Vector2(16, 16);
        high = new Vector2(width - 16, Height - 16);
    }

    private bool Scatter(int[] order)
    {
        for (int i = 0; i < order.Length; i++)
        {
            var tile = Tiles[order[i]];
            var min = low + tile.HalfBounds;
            var max = high - tile.HalfBounds;
            if (min.x > max.x || min.y > max.y) return false;
            float best = -1;
            for (int trial = 0; trial < 96; trial++)
            {
                var candidate = new Vector2(Mathf.Lerp(min.x, max.x, Unit()), Mathf.Lerp(min.y, max.y, Unit()));
                float clearance = 80;
                for (int j = 0; j < i; j++)
                {
                    var other = Tiles[order[j]];
                    float free = Separation(candidate, tile, other);
                    if (free < gap) { clearance = -1; break; }
                    clearance = Mathf.Min(clearance, free);
                }
                if (clearance < 0) continue;
                float score = clearance + Unit() * 54;
                if (score <= best) continue;
                best = score;
                tile.Center = candidate;
            }
            if (best < 0) return false;
        }
        return true;
    }

    private static float Separation(Vector2 pos, Tile a, Tile b)
    {
        var delta = pos - b.Center;
        var extent = a.HalfBounds + b.HalfBounds;
        return Mathf.Max(Mathf.Abs(delta.x) - extent.x, Mathf.Abs(delta.y) - extent.y);
    }

    private bool Fits(Tile tile, Vector2 pos)
    {
        var min = low + tile.HalfBounds;
        var max = high - tile.HalfBounds;
        if (pos.x < min.x || pos.y < min.y || pos.x > max.x || pos.y > max.y) return false;
        foreach (var other in Tiles)
            if (tile != other && Separation(pos, tile, other) < gap) return false;
        return true;
    }

    internal void Step(float seconds, float progress)
    {
        if (Paused || seconds <= 0 || !Settings.enabled) return;
        float dt = Mathf.Min(.05f, seconds);
        float factor = Settings.slowDown ? Mathf.Lerp(1f, Settings.finalSpeedPercent * .01f, progress) : 1f;
        foreach (var tile in Tiles)
        {
            // 已選的片段在下方隱藏，但保留原空間，方便收回時回到原位。
            if (tile.Pinned) continue;
            float speed = Mathf.Lerp(Settings.minSpeed, Settings.maxSpeed, tile.pace) * factor;
            if (speed <= 0) continue;
            tile.phase += dt * .72f;
            float turn = dt * .56f * Mathf.Cos(tile.phase);
            var dir = tile.direction;
            dir = (dir + new Vector2(-dir.y, dir.x) * turn).normalized;
            var next = tile.Center;
            next.x += dir.x * speed * dt;
            if (Fits(tile, next)) tile.Center = next;
            else dir.x = -dir.x;
            next = tile.Center;
            next.y += dir.y * speed * dt;
            if (Fits(tile, next)) tile.Center = next;
            else dir.y = -dir.y;
            tile.direction = dir;
        }
    }
}
