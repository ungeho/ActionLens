// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;

namespace ActionLens.Core.Previews;

/// <summary>文字も描ける描画先。</summary>
public interface IPreviewCanvas : IFigureCanvas
{
    /// <param name="position">文字の左上。</param>
    void Text(Vector2 position, string text, Vector4 color);

    Vector2 Measure(string text);
}

/// <summary>図に添える文字。翻訳は <see cref="PreviewText"/> が行う。</summary>
/// <param name="Regions"><see cref="ActionPreview.Regions"/> と同じ順。</param>
/// <param name="Range">射程の円に添える文字。</param>
public sealed record PreviewLabels(IReadOnlyList<string> Regions, string Range, Func<float, string> Meters);

/// <summary>プレビューを、上から見た図として描く。</summary>
/// <remarks>
/// 寸法が分かる部分だけを縮尺どおりに描く。塗りつぶしは寸法がすべてある範囲だけに使い、
/// 不明な寸法を含む範囲は、仮の形を破線の輪郭と斜線で描いて、色を見なくても区別できるようにする。
/// 仮の大きさは描画だけで使い、<see cref="ActionPreview"/> には入れない。
/// </remarks>
public static class PreviewPainter
{
    /// <summary>開き角が不明な扇形を描くときの、仮の角度。実際の角度ではない。</summary>
    public const float PlaceholderAngle = 60;

    private const float PlaceholderWidth = 4;
    private const float PlaceholderPixels = 26;
    private const float MarkerScale = 105;

    private static readonly Vector4 Background = new(0.09f, 0.09f, 0.10f, 0.96f);
    private static readonly Vector4 GridColor = new(1, 1, 1, 0.09f);
    private static readonly Vector4 AxisColor = new(1, 1, 1, 0.22f);
    private static readonly Vector4 GridText = new(0.72f, 0.72f, 0.72f, 1);
    private static readonly Vector4 RangeColor = new(0.94f, 0.94f, 0.94f, 0.85f);
    private static readonly Vector4 LabelBack = new(0.05f, 0.05f, 0.05f, 0.78f);

    /// <param name="hidden">描かない範囲の番号。</param>
    /// <param name="scale">線と印の大きさの倍率(UI の倍率)。</param>
    public static void Paint(
        ActionPreview preview, PreviewLabels labels, PreviewViewport view, IPreviewCanvas canvas,
        IReadOnlySet<int>? hidden = null, bool showRange = true, float scale = 1)
    {
        Vector2 min = view.Origin, max = view.Origin + view.Size;
        canvas.FillConvex([min, new(max.X, min.Y), max, new(min.X, max.Y)], Background);
        Grid(view, labels, canvas, scale);

        // 大きい範囲から描き、内側の小さい範囲を上にする。
        var shown = preview.Regions.Select((region, index) => (region, index)).Where(r => hidden?.Contains(r.index) != true)
            .OrderByDescending(r => Extent(r.region)).ToList();
        foreach (var (region, _) in shown)
        {
            Region(region, preview, view, canvas, scale);
        }

        List<(Vector2 Min, Vector2 Max)> taken = [];
        var range = preview.Range.Meters is > 0 and { } r && showRange ? r : (float?)null;
        if (range is { } meters)
        {
            // 射程は塗らず、細かい点線の円にして、効果範囲の輪郭と区別する。
            FigurePainter.Dash(Screen(GroundCircle.Points(GroundPoint.Origin, meters, 128), view), true, canvas, RangeColor, 1.2f * scale, 2 * scale, 5 * scale);
        }

        var self = view.ToScreen(GroundPoint.Origin);
        if (preview.UsesTarget)
        {
            FigurePainter.Dash([self, view.ToScreen(preview.Scene.Target)], false, canvas, RangeColor with { W = 0.45f }, scale, 3 * scale, 4 * scale);
        }

        Facing(self, canvas, scale);
        foreach (var anchor in preview.Anchors)
        {
            var kind = anchor switch
            {
                PreviewAnchor.Ground => MarkerKind.Ground,
                PreviewAnchor.Object => MarkerKind.Object,
                PreviewAnchor.LinkedAlly => MarkerKind.Ally,
                _ => preview.TargetsEnemy ? MarkerKind.Enemy : MarkerKind.Ally,
            };
            Mark(kind, view.ToScreen(preview.Scene.At(anchor)), canvas, scale, taken);
        }

        Mark(MarkerKind.Self, self, canvas, scale, taken);

        foreach (var (region, index) in shown)
        {
            if (region.Accuracy != PreviewAccuracy.NotDrawn)
            {
                Label(labels.Regions[index], Places(region, preview, view, canvas.Measure("0").Y, scale), EffectPalette.Color(Main(region)), view, canvas, taken);
            }
        }

        if (range is { } shownRange)
        {
            // 円の線の上。重なるなら、円のすぐ外側。
            var half = (canvas.Measure(labels.Range) / 2) + new Vector2(8 * scale);
            float[] degrees = [225, 135, 315, 45, 180, 90, 270, 0];
            var on = degrees.Select(d => view.ToScreen(GroundPoint.Origin.Move(d * MathF.PI / 180, shownRange))).Where(p => Inside(p, view)).ToList();
            if (on.Count > 0)
            {
                var outside = degrees.Select(d => view.ToScreen(GroundPoint.Origin.Move(d * MathF.PI / 180, shownRange)) + (new Vector2(MathF.Sin(d * MathF.PI / 180), -MathF.Cos(d * MathF.PI / 180)) * half));
                Label(labels.Range, on.Concat(outside.Where(p => Inside(p, view))), RangeColor, view, canvas, taken);
            }
        }
    }

    /// <summary>主な分類。色を決める。</summary>
    private static EffectCategory Main(PreviewRegion region) => region.Effect?.Categories[0] ?? EffectCategory.Unknown;

    private static float Extent(PreviewRegion region) => region.Shape?.Bounds is { } b ? b.Max.X - b.Min.X : 0;

    private static Vector2[] Screen(IEnumerable<GroundPoint> points, PreviewViewport view) => points.Select(view.ToScreen).ToArray();

    private static void Grid(PreviewViewport view, PreviewLabels labels, IPreviewCanvas canvas, float scale)
    {
        Vector2 min = view.Origin, max = view.Origin + view.Size;
        GroundPoint from = view.ToGround(new(min.X, max.Y)), to = view.ToGround(new(max.X, min.Y));
        var step = view.GridStep;
        var height = canvas.Measure("0").Y;
        for (var i = (int)MathF.Ceiling(from.X / step); i * step <= to.X; i++)
        {
            var x = view.ToScreen(new(i * step, 0)).X;
            canvas.Polyline([new(x, min.Y), new(x, max.Y)], false, i == 0 ? AxisColor : GridColor, scale);
        }

        for (var i = (int)MathF.Ceiling(from.Y / step); i * step <= to.Y; i++)
        {
            var y = view.ToScreen(new(0, i * step)).Y;
            canvas.Polyline([new(min.X, y), new(max.X, y)], false, i == 0 ? AxisColor : GridColor, scale);
        }

        // 目盛りの数字は、自分からの距離。文字が重なる間隔なら間引く。
        var margin = 3 * scale;
        var end = min.X;
        for (var i = (int)MathF.Ceiling(from.X / step); i * step <= to.X; i++)
        {
            var text = labels.Meters(MathF.Abs(i * step));
            var width = canvas.Measure(text).X;
            var x = view.ToScreen(new(i * step, 0)).X - (width / 2);
            if (x >= end + (margin * 2) && x + width <= max.X)
            {
                canvas.Text(new(x, max.Y - height - margin), text, GridText);
                end = x + width;
            }
        }

        var top = max.Y - (height * 1.5f);
        for (var i = (int)MathF.Ceiling(from.Y / step); i * step <= to.Y; i++)
        {
            var y = view.ToScreen(new(0, i * step)).Y - (height / 2);
            if (y + height <= top && y >= min.Y)
            {
                canvas.Text(new(min.X + margin, y), labels.Meters(MathF.Abs(i * step)), GridText);
                top = y - margin;
            }
        }
    }

    private static void Region(PreviewRegion region, ActionPreview preview, PreviewViewport view, IPreviewCanvas canvas, float scale)
    {
        var color = EffectPalette.Color(Main(region));
        if (region.Accuracy == PreviewAccuracy.SingleTarget)
        {
            // 単体は寸法がない。印を囲む、縮尺に関係のない大きさの円で示す。
            canvas.Polyline(ScreenCircle(view.ToScreen(preview.Scene.At(region.Anchor)), 13 * scale), true, color, 2 * scale);
            return;
        }

        if (region.Shape is not { } shape)
        {
            return;
        }

        // 形状か発生位置が確かでなければ、寸法があっても全体を破線にする。
        var area = region.Area;
        bool Uncertain(params AreaField[] fields) => fields.Any(f => area.MissingFields.Contains(f) || area.UnverifiedFields.Contains(f));
        var whole = Uncertain(AreaField.Shape, AreaField.Origin);
        var at = view.ToScreen(shape.Origin);
        void Line(ReadOnlySpan<Vector2> points, bool closed, bool dashed)
        {
            if (dashed)
            {
                FigurePainter.Dash(points, closed, canvas, color, 2.2f * scale, 8 * scale, 5 * scale);
            }
            else
            {
                canvas.Polyline(points, closed, color, 2.2f * scale);
            }
        }

        switch (shape)
        {
            case GroundCircle { Radius: { } radius }:
            {
                var points = Screen(GroundCircle.Points(shape.Origin, radius, 96), view);
                Fill(points, canvas, color);
                Line(points, true, whole || Uncertain(AreaField.Radius));
                break;
            }

            case GroundRing { InnerRadius: { } inner, OuterRadius: { } outer }:
                canvas.Polyline(Screen(GroundCircle.Points(shape.Origin, (inner + outer) / 2, 96), view), true, color with { W = 0.24f }, (outer - inner) * view.PixelsPerMeter);
                Line(Screen(GroundCircle.Points(shape.Origin, outer, 96), view), true, whole || Uncertain(AreaField.OuterRadius));
                Line(Screen(GroundCircle.Points(shape.Origin, inner, 96), view), true, whole || Uncertain(AreaField.InnerRadius));
                break;

            case GroundRing { OuterRadius: { } outer }:
                // 内側の大きさが分からないので、塗らずに外側の輪郭だけを描く。
                Line(Screen(GroundCircle.Points(shape.Origin, outer, 96), view), true, whole || Uncertain(AreaField.OuterRadius));
                break;

            case GroundSector { Radius: { } radius, AngleDegrees: var angle } sector:
            {
                var points = Screen(GroundSector.Points(sector.Origin, sector.Heading, radius, angle ?? PlaceholderAngle, 96), view);
                if (angle == null)
                {
                    Hatch(points, canvas, color, scale);
                    Line(points, true, true);

                    // 確かなのは、中心線の方向の長さだけ。
                    var tip = view.ToScreen(sector.Origin.Move(sector.Heading, radius));
                    var side = Vector2.Normalize(new Vector2(-(tip - at).Y, (tip - at).X)) * 7 * scale;
                    Line([at, tip], false, whole || Uncertain(AreaField.Radius));
                    canvas.Polyline([tip - side, tip + side], false, color, 2.2f * scale);
                    break;
                }

                // 180度を超える扇形は凸でないので、分けて塗る。
                var parts = angle > 180 ? 3 : 1;
                for (var i = 0; i < parts; i++)
                {
                    var part = angle.Value / parts;
                    var heading = sector.Heading + ((i - ((parts - 1) / 2f)) * part * MathF.PI / 180);
                    Fill(Screen(GroundSector.Points(sector.Origin, heading, radius, part, 96), view), canvas, color);
                }

                Line(points, true, whole || Uncertain(AreaField.Radius, AreaField.ConeAngle));
                break;
            }

            case GroundStrip { Length: { } length, Width: var width } strip:
            {
                var points = Screen(GroundStrip.Points(strip.Origin, strip.Heading, length, width ?? PlaceholderWidth), view);
                if (width == null)
                {
                    Hatch(points, canvas, color, scale);
                }
                else
                {
                    Fill(points, canvas, color);
                }

                // 幅が確かでないときは両脇を、長さが確かでないときは先端を破線にする。
                Line([points[0], points[1]], false, whole || Uncertain(AreaField.Width));
                Line([points[3], points[2]], false, whole || Uncertain(AreaField.Width));
                Line([points[1], points[2]], false, whole || Uncertain(AreaField.Length));
                Line([points[0], points[3]], false, whole || width == null);
                break;
            }

            default:
            {
                // 大きさがまったく分からない。縮尺に関係のない、仮の円。
                var points = ScreenCircle(at, PlaceholderPixels * scale);
                Hatch(points, canvas, color, scale);
                Line(points, true, true);
                break;
            }
        }
    }

    private static void Fill(ReadOnlySpan<Vector2> points, IPreviewCanvas canvas, Vector4 color) => canvas.FillConvex(points, color with { W = 0.24f });

    /// <summary>凸多角形の中を斜線で埋める。</summary>
    private static void Hatch(ReadOnlySpan<Vector2> points, IPreviewCanvas canvas, Vector4 color, float scale)
    {
        var step = 9 * scale;
        float low = float.MaxValue, high = float.MinValue;
        foreach (var p in points)
        {
            low = MathF.Min(low, p.X + p.Y);
            high = MathF.Max(high, p.X + p.Y);
        }

        Span<Vector2> line = stackalloc Vector2[2];
        for (var level = low + (step / 2); level < high; level += step)
        {
            var count = 0;
            for (var i = 0; i < points.Length && count < 2; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % points.Length];
                float da = a.X + a.Y - level, db = b.X + b.Y - level;
                if (da < 0 != db < 0)
                {
                    line[count++] = Vector2.Lerp(a, b, da / (da - db));
                }
            }

            if (count == 2)
            {
                canvas.Polyline(line, false, color with { W = 0.38f }, scale);
            }
        }
    }

    private static Vector2[] ScreenCircle(Vector2 center, float radius) =>
        [.. Enumerable.Range(0, 48).Select(i => center + (new Vector2(MathF.Sin(MathF.Tau * i / 48), -MathF.Cos(MathF.Tau * i / 48)) * radius))];

    /// <summary>自分の正面を示す、小さな山形。</summary>
    private static void Facing(Vector2 self, IPreviewCanvas canvas, float scale) =>
        canvas.Polyline([self + (new Vector2(-6, -11) * scale), self + (new Vector2(0, -17) * scale), self + (new Vector2(6, -11) * scale)], false, RangeColor, 2 * scale);

    private static void Mark(MarkerKind kind, Vector2 at, IPreviewCanvas canvas, float scale, List<(Vector2 Min, Vector2 Max)> taken)
    {
        FigurePainter.Marker(new(kind, default), at, canvas, MarkerScale * scale, 1);

        // 地面の十字は大きい。自分には、正面を示す山形も含める。
        var r = (kind == MarkerKind.Ground ? 14 : 11) * scale;
        taken.Add((at - new Vector2(r, kind == MarkerKind.Self ? 19 * scale : r), at + new Vector2(r)));
    }

    private static bool Inside(Vector2 p, PreviewViewport view) =>
        p.X >= view.Origin.X && p.X <= view.Origin.X + view.Size.X && p.Y >= view.Origin.Y && p.Y <= view.Origin.Y + view.Size.Y;

    /// <summary>範囲の文字を置く候補。輪郭のすぐ外側の上、下、右、左の順。</summary>
    /// <param name="line">文字の高さ。</param>
    private static IEnumerable<Vector2> Places(PreviewRegion region, ActionPreview preview, PreviewViewport view, float line, float scale)
    {
        // 文字が輪郭を隠さない距離。
        var gap = (line / 2) + (6 * scale);
        if (region.Shape is GroundSector { Radius: { } radius } sector)
        {
            var tip = sector.Origin.Move(sector.Heading, radius);
            return [view.ToScreen(tip.Move(sector.Heading, gap / view.PixelsPerMeter)), view.ToScreen(tip.Move(sector.Heading, 2.5f * gap / view.PixelsPerMeter)), view.ToScreen(sector.Origin.Move(sector.Heading, -2.5f * gap / view.PixelsPerMeter)), view.ToScreen(sector.Origin.Move(sector.Heading, radius / 2))];
        }

        if (region.Shape is GroundStrip { Length: { } length } strip)
        {
            return [view.ToScreen(strip.Origin.Move(strip.Heading, length + (gap / view.PixelsPerMeter))), view.ToScreen(strip.Origin.Move(strip.Heading, length * 0.7f)), view.ToScreen(strip.Origin.Move(strip.Heading, length * 0.4f)), view.ToScreen(strip.Origin.Move(strip.Heading, -2.5f * gap / view.PixelsPerMeter))];
        }

        var center = view.ToScreen(region.Shape?.Origin ?? preview.Scene.At(region.Anchor));
        var r = gap + region.Shape switch
        {
            GroundCircle { Radius: { } value } => value * view.PixelsPerMeter,
            GroundRing { OuterRadius: { } value } => value * view.PixelsPerMeter,
            null => 14 * scale,
            _ => PlaceholderPixels * scale,
        };
        return [center - new Vector2(0, r), center + new Vector2(0, r), center + new Vector2(r, 0), center - new Vector2(r, 0), center - new Vector2(0, r + (2 * gap)), center + new Vector2(0, r + (2 * gap))];
    }

    /// <summary>
    /// 文字を、印やほかの文字と重ならない最初の候補に置く。候補がすべて重なるなら、最初の候補に近い空きを描画領域の全体から探す。
    /// 空きがなければ、重なりが最も小さい所に置く。
    /// </summary>
    private static void Label(
        string text, IEnumerable<Vector2> places, Vector4 color, PreviewViewport view, IPreviewCanvas canvas, List<(Vector2 Min, Vector2 Max)> taken)
    {
        var size = canvas.Measure(text);
        Vector2 pad = new(4, 2), min = view.Origin, max = view.Origin + view.Size;
        var candidates = places.Select(p => Clamp(p - (size / 2))).ToList();
        var first = candidates[0];
        var at = candidates.Concat(Nearby()).FirstOrDefault(c => Overlap(c) <= 0, new(float.NaN));
        if (float.IsNaN(at.X))
        {
            at = candidates.Concat(Nearby()).MinBy(Overlap);
        }

        Vector2 a = at - pad, b = at + size + pad;
        canvas.FillConvex([a, new(b.X, a.Y), b, new(a.X, b.Y)], LabelBack);
        canvas.Text(at, text, color);
        taken.Add((a, b));

        // 描画領域と、下端の目盛りにかからないようにする。領域が文字より狭ければ左上に合わせる。
        Vector2 Clamp(Vector2 p) => new(
            MathF.Max(min.X + pad.X, MathF.Min(p.X, max.X - size.X - pad.X)),
            MathF.Max(min.Y + pad.Y, MathF.Min(p.Y, max.Y - (size.Y * 2) - (pad.Y * 3))));

        float Overlap(Vector2 c)
        {
            var sum = 0f;
            foreach (var t in taken)
            {
                var o = Vector2.Min(c + size + pad, t.Max) - Vector2.Max(c - pad, t.Min);
                sum += o.X > 0 && o.Y > 0 ? o.X * o.Y : 0;
            }

            return sum;
        }

        IEnumerable<Vector2> Nearby()
        {
            var step = size.Y / 2;
            Vector2 from = Clamp(min), to = Clamp(max);
            List<Vector2> all = [];
            for (var y = from.Y; y <= to.Y; y += step)
            {
                for (var x = from.X; x <= to.X; x += step)
                {
                    all.Add(new(x, y));
                }
            }

            return all.OrderBy(p => Vector2.DistanceSquared(p, first));
        }
    }
}
