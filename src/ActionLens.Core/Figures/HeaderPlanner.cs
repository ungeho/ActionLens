// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Figures;

/// <summary>「距離」または「範囲」の1組(見出しと値)。座標は Tooltip の中のもの。</summary>
/// <param name="Position">ゲームが置いた、もとの位置。</param>
/// <param name="Height">組の高さ。上下に並べるときの行の間隔に使う。</param>
/// <param name="Text">見出しと値の文字が実際に占める範囲。<paramref name="Position"/> からの相対。</param>
public readonly record struct HeaderStat(Vector2 Position, float Height, TooltipRect Text)
{
    public TooltipRect TextAt(Vector2 position) =>
        new(position.X + Text.Left, position.Y + Text.Top, position.X + Text.Right, position.Y + Text.Bottom);
}

public enum HeaderArrangement
{
    /// <summary>ゲームの標準のまま。</summary>
    Standard,

    /// <summary>図形の左に、距離と範囲を上下に並べる。</summary>
    Stacked,

    /// <summary>名前が長く、上の行と重なるとき。図形の左の下の行に、距離と範囲を横に並べる。</summary>
    Inline,
}

/// <param name="Figure">図形の位置と大きさ。空きがなければ null。</param>
/// <param name="Distance">「距離」を置く位置。動かさないなら null。</param>
/// <param name="Radius">「範囲」を置く位置。動かさないなら null。</param>
public readonly record struct HeaderPlan(HeaderArrangement Arrangement, FigurePlacement? Figure, Vector2? Distance, Vector2? Radius);

/// <summary>図形を右端に大きく置き、距離と範囲をその左に寄せる配置を決める。</summary>
/// <remarks>
/// 座標は、表示中のノードから読んだ矩形をもとに毎回求める。図形はアイコンに、行の高さは標準の行にそろえる。
/// 文字と重なる配置は採らない。どの配置も使えなければ、標準の配置と <see cref="FigurePlacer"/> の小さな図形に戻す。
/// </remarks>
public static class HeaderPlanner
{
    /// <summary>アイコンの大きさが想定と違っても、図形を極端な大きさにしない。</summary>
    public const float MaxSize = 64f;

    /// <summary>距離・範囲の文字と図形の間隔。</summary>
    public const float TextGap = 5f;

    private const float ColumnGap = 6f;

    /// <summary>値の桁数が変わっても位置が揺れないよう、この幅までは同じ位置に置く(2桁の距離が収まる幅)。</summary>
    private const float StatWidth = 79f;

    /// <param name="width">Tooltip の幅。</param>
    /// <param name="height">Tooltip の高さ。</param>
    /// <param name="icon">アクションアイコンの矩形。分からなければ null。</param>
    /// <param name="distance">「距離」。非表示なら null。</param>
    /// <param name="radius">「範囲」。非表示なら null。</param>
    /// <param name="obstacles">距離と範囲を除く、表示中の文字や部品の矩形。アイコンを含む。</param>
    public static HeaderPlan Plan(
        float width, float height, TooltipRect? icon, HeaderStat? distance, HeaderStat? radius, IReadOnlyList<TooltipRect> obstacles)
    {
        if (icon is { IsEmpty: false } i && PlaceBesideIcon(width, height, i) is { } figure)
        {
            foreach (var arrangement in (ReadOnlySpan<HeaderArrangement>)[HeaderArrangement.Stacked, HeaderArrangement.Inline])
            {
                if (TryArrange(arrangement, figure, distance, radius, obstacles) is { } plan)
                {
                    return plan;
                }
            }
        }

        List<TooltipRect> all = [.. obstacles];
        if (distance is { } d)
        {
            all.Add(d.TextAt(d.Position));
        }

        if (radius is { } r)
        {
            all.Add(r.TextAt(r.Position));
        }

        return new(HeaderArrangement.Standard, FigurePlacer.Place(width, height, all), null, null);
    }

    /// <summary>アイコンと左右対称の位置に、同じ大きさで置く。</summary>
    private static FigurePlacement? PlaceBesideIcon(float width, float height, TooltipRect icon)
    {
        var size = MathF.Min(MaxSize, MathF.Min(icon.Right - icon.Left, icon.Bottom - icon.Top));
        var left = width - icon.Left - size;
        var top = icon.Top + ((icon.Bottom - icon.Top - size) / 2);
        return size >= FigurePlacer.MinSize && icon.Left >= 0 && left > icon.Right && top >= 0 && top + size <= height
            ? new(FigureSlot.Header, left, top, size)
            : null;
    }

    private static HeaderPlan? TryArrange(
        HeaderArrangement arrangement, FigurePlacement figure, HeaderStat? distance, HeaderStat? radius, IReadOnlyList<TooltipRect> obstacles)
    {
        // 見出しと値の列をそろえるため、2組は同じ X に置く。
        var textRight = MathF.Max(StatWidth, MathF.Max(distance?.Text.Right ?? 0, radius?.Text.Right ?? 0));
        var x = figure.Left - TextGap - textRight;
        Vector2? distanceAt = null, radiusAt = null;
        if (radius is { } r)
        {
            radiusAt = new(x, r.Position.Y);
        }

        if (distance is { } d)
        {
            // 下の行は標準の高さのまま。上の行は、その1行分だけ上。どちらか1組だけなら動かす高さはない。
            distanceAt = radius is not { } below ? new(x, d.Position.Y)
                : arrangement == HeaderArrangement.Stacked ? new(x, below.Position.Y - d.Height)
                : new(x + below.Text.Left - ColumnGap - d.Text.Right, d.Position.Y);
        }

        var figureRect = new TooltipRect(figure.Left - 2, figure.Top, figure.Left + figure.Size, figure.Top + figure.Size);
        return IsFree(figureRect, obstacles)
            && (distanceAt is not { } at1 || IsFree(WithMargin(distance!.Value.TextAt(at1)), obstacles))
            && (radiusAt is not { } at2 || IsFree(WithMargin(radius!.Value.TextAt(at2)), obstacles))
                ? new(arrangement, figure, distanceAt, radiusAt)
                : null;
    }

    /// <summary>左の名前や種別と、くっついて見えないようにする。</summary>
    private static TooltipRect WithMargin(TooltipRect text) => text with { Left = text.Left - 4 };

    private static bool IsFree(TooltipRect area, IReadOnlyList<TooltipRect> obstacles)
    {
        if (area.Left < 0 || area.Top < 0)
        {
            return false;
        }

        for (var i = 0; i < obstacles.Count; i++)
        {
            if (!obstacles[i].IsEmpty && area.Overlaps(obstacles[i]))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>動かしたノードの、もとの位置を覚える。</summary>
/// <remarks>
/// ゲームは Tooltip の内容を更新しても、距離と範囲の位置を戻さない。そのため、動かした側がもとに戻す必要がある。
/// 現在の位置が、最後に自分が置いた位置と違うときは、addon が作り直されたか、ほかのプラグインが動かしたとみなし、
/// その位置を新しい「もとの位置」とする。他者が置いた位置を、自分の古い値で上書きしない。
/// </remarks>
public sealed class MovedNode
{
    private Vector2 original;
    private Vector2? placed;

    /// <summary>もとの位置。</summary>
    public Vector2 GetOriginal(Vector2 current)
    {
        if (placed != current)
        {
            placed = null;
            original = current;
        }

        return original;
    }

    /// <summary>次に置くべき位置。null を渡すと、もとの位置に戻す。変える必要がなければ null を返す。</summary>
    public Vector2? MoveTo(Vector2? target, Vector2 current)
    {
        var position = target ?? GetOriginal(current);
        if (target != null)
        {
            GetOriginal(current);
        }

        placed = target;
        return position == current ? null : position;
    }

    /// <summary>addon が破棄されたときに呼ぶ。</summary>
    public void Forget() => placed = null;
}
