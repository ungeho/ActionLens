// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Previews;

/// <summary>メートルの座標と画面のピクセルの対応。縦も横も、どの範囲も同じ縮尺にする。</summary>
/// <param name="Origin">描画領域の左上(ピクセル)。</param>
/// <param name="Size">描画領域の大きさ(ピクセル)。</param>
/// <param name="Center">描画領域の中央に置く位置(m)。</param>
/// <param name="Span">描画領域の短い辺に入る長さ(m)。プレビューの画面は必ず横長か正方形なので、縦の長さになる。</param>
public sealed record PreviewViewport(Vector2 Origin, Vector2 Size, GroundPoint Center, float Span)
{
    /// <summary>選べる縮尺(短い辺に入る長さ、m)。自動でもこの中から選ぶので、大きさの近い技は同じ縮尺になる。</summary>
    public static IReadOnlyList<float> Spans { get; } = [10, 20, 40, 60, 80, 120, 240];

    // 射程がこれより長いと、範囲が小さくなりすぎるので、自動の縮尺では射程の円を無視する(幻影野槌の 100m など)。
    private const float MaxFittedRange = 40;

    public float PixelsPerMeter => MathF.Min(Size.X, Size.Y) / Span;

    /// <summary>描画領域の全体に入る、横(X)と縦(Y)の長さ(m)。</summary>
    public Vector2 Meters => Size / PixelsPerMeter;

    /// <summary>目盛りの間隔(m)。</summary>
    public float GridStep => Span switch { <= 10 => 1, <= 20 => 2, <= 40 => 5, <= 80 => 10, _ => 20 };

    /// <summary>正面(+Y)を画面の上にする。</summary>
    public Vector2 ToScreen(GroundPoint p) =>
        Origin + (Size / 2) + (new Vector2(p.X - Center.X, Center.Y - p.Y) * PixelsPerMeter);

    public GroundPoint ToGround(Vector2 screen)
    {
        var d = (screen - Origin - (Size / 2)) / PixelsPerMeter;
        return new(Center.X + d.X, Center.Y - d.Y);
    }

    /// <summary>範囲と位置の印がすべて入るようにする。</summary>
    /// <param name="span">縮尺を固定するときの長さ。null なら自動。</param>
    /// <param name="includeRange">射程の円も入れる。</param>
    public static PreviewViewport Fit(ActionPreview preview, Vector2 origin, Vector2 size, float? span = null, bool includeRange = true)
    {
        var (min, max) = Extent(preview, includeRange);

        // 端の線と文字が切れないよう、余白を足す。
        var needed = MathF.Max(max.X - min.X, max.Y - min.Y) * 1.14f;
        return new(origin, size, new((min.X + max.X) / 2, (min.Y + max.Y) / 2), span ?? Spans.FirstOrDefault(s => s >= needed, MathF.Max(needed, Spans[^1])));
    }

    /// <summary>範囲と位置の印が、すべて描画領域に入っているか。</summary>
    public bool Contains(ActionPreview preview, bool includeRange = true)
    {
        var (min, max) = Extent(preview, includeRange);
        Vector2 a = ToScreen(new(min.X, max.Y)), b = ToScreen(new(max.X, min.Y));
        return a.X >= Origin.X && a.Y >= Origin.Y && b.X <= Origin.X + Size.X && b.Y <= Origin.Y + Size.Y;
    }

    private static (GroundPoint Min, GroundPoint Max) Extent(ActionPreview preview, bool includeRange)
    {
        var points = preview.Anchors.Select(preview.Scene.At).Append(GroundPoint.Origin).ToList();
        foreach (var region in preview.Regions)
        {
            if (region.Shape is { } shape)
            {
                points.Add(shape.Bounds.Min);
                points.Add(shape.Bounds.Max);
            }
        }

        if (includeRange && preview.Range.Meters is > 0 and <= MaxFittedRange and { } range)
        {
            points.Add(new(-range, -range));
            points.Add(new(range, range));
        }

        return (new(points.Min(p => p.X), points.Min(p => p.Y)), new(points.Max(p => p.X), points.Max(p => p.Y)));
    }
}
