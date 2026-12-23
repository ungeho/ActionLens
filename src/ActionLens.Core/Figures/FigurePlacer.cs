// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Figures;

/// <summary>Tooltip の中の矩形。単位は UI 倍率をかける前の座標で、左上が原点。</summary>
public readonly record struct TooltipRect(float Left, float Top, float Right, float Bottom)
{
    public bool IsEmpty => Right <= Left || Bottom <= Top;

    public bool Overlaps(TooltipRect other) =>
        Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;
}

public enum FigureSlot
{
    /// <summary>右上。「距離」「範囲」の上。</summary>
    Header,

    /// <summary>キャスト・リキャストの右。MP などのコストがないときだけ空く。</summary>
    CostColumn,
}

public readonly record struct FigurePlacement(FigureSlot Slot, float Left, float Top, float Size);

/// <summary>既存の表示と重ならない、図形の位置と大きさを決める。</summary>
/// <remarks>
/// 基準の位置はゲーム 2026.11.25 の ActionDetail.uld(幅 376)による。
/// 実際に空いているかは、表示中の要素の矩形で毎回確かめるので、配置が変わっても文字を隠さない。
/// </remarks>
public static class FigurePlacer
{
    /// <summary>これより小さいと形を見分けにくいので、表示しない。</summary>
    public const float MinSize = 24f;

    public const float MaxSize = 42f;

    private const float RightMargin = 15f;
    private const float BottomMargin = 8f;
    private const float Gap = 2f;

    /// <summary>空きがなければ null。</summary>
    /// <param name="width">Tooltip の幅。</param>
    /// <param name="height">Tooltip の高さ。</param>
    /// <param name="obstacles">表示中の文字やアイコンの矩形。</param>
    public static FigurePlacement? Place(float width, float height, IReadOnlyList<TooltipRect> obstacles) =>
        Fit(FigureSlot.Header, 9f, 59f, width, height, obstacles)
        ?? Fit(FigureSlot.CostColumn, 61f, 104f, width, height, obstacles);

    private static FigurePlacement? Fit(
        FigureSlot slot, float top, float bottom, float width, float height, IReadOnlyList<TooltipRect> obstacles)
    {
        var right = width - RightMargin;
        for (var size = MathF.Min(MaxSize, MathF.Min(bottom, height - BottomMargin) - top); size >= MinSize; size--)
        {
            var area = new TooltipRect(right - size - Gap, top - Gap, right + Gap, top + size + Gap);
            var free = area.Left >= 0;
            for (var i = 0; free && i < obstacles.Count; i++)
            {
                free = obstacles[i].IsEmpty || !area.Overlaps(obstacles[i]);
            }

            if (free)
            {
                return new(slot, right - size, top, size);
            }
        }

        return null;
    }
}
