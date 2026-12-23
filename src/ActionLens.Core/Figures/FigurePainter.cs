// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Figures;

/// <summary>描画先。ImGui や SVG など、描画方法ごとに実装する。座標は描画先のピクセル。</summary>
public interface IFigureCanvas
{
    /// <param name="points">画面上で時計回りの凸多角形。</param>
    /// <param name="color">RGBA(0〜1)。</param>
    void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color);

    void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness);
}

/// <summary>模式図を、指定した位置と大きさで描く。</summary>
public static class FigurePainter
{
    private const int MaxPoints = 64;
    private const float FillAlpha = 0.34f;

    private static readonly Vector4 Background = Rgb(0x1C1C1C, 0.72f);
    private static readonly Vector4 Border = Rgb(0x9A9A9A, 0.45f);
    private static readonly Vector4 GuideColor = Rgb(0xF0F0F0, 0.8f);
    private static readonly Vector4 EnmityColor = Rgb(0xFF4F4A, 1f);
    private static readonly Vector4 MarkerEdge = Rgb(0x101010, 0.85f);

    /// <param name="origin">左上。</param>
    /// <param name="size">一辺の長さ。</param>
    /// <param name="alpha">全体の不透明度(0〜1)。</param>
    public static void Paint(AreaFigure figure, IFigureCanvas canvas, Vector2 origin, float size, float alpha = 1f)
    {
        Span<Vector2> frame = [origin, origin + new Vector2(size, 0), origin + new Vector2(size), origin + new Vector2(0, size)];
        canvas.FillConvex(frame, Fade(Background, alpha));
        canvas.Polyline(frame, true, Fade(Border, alpha), 1);

        var scale = size / AreaFigure.Extent;
        Span<Vector2> buffer = stackalloc Vector2[MaxPoints];

        // 要素の順に関わらず、塗り、線、印の順に重ねる。
        // 毎フレーム呼ばれるので、列挙子を確保しないよう添字で回す。
        var elements = figure.Elements;
        for (var i = 0; i < elements.Count; i++)
        {
            switch (elements[i])
            {
                case FigureFill fill:
                    canvas.FillConvex(Transform(fill.Points, buffer, origin, scale), EffectPalette.Color(fill.Category, FillAlpha * alpha));
                    break;
                case FigureBand band:
                    canvas.Polyline(Transform(band.Points, buffer, origin, scale), true, EffectPalette.Color(band.Category, FillAlpha * alpha), band.Width * scale);
                    break;
            }
        }

        for (var i = 0; i < elements.Count; i++)
        {
            if (elements[i] is FigureStroke stroke)
            {
                Stroke(stroke, Transform(stroke.Points, buffer, origin, scale), canvas, size, alpha);
            }
        }

        for (var i = 0; i < elements.Count; i++)
        {
            if (elements[i] is FigureSolid solid)
            {
                canvas.FillConvex(Transform(solid.Points, buffer, origin, scale), EffectPalette.Color(solid.Category, alpha));
            }
        }

        for (var i = 0; i < elements.Count; i++)
        {
            if (elements[i] is FigureMarker marker)
            {
                Marker(marker, origin + (marker.Position * scale), canvas, size, alpha);
            }
        }
    }

    private static Span<Vector2> Transform(IReadOnlyList<Vector2> points, Span<Vector2> buffer, Vector2 origin, float scale)
    {
        for (var i = 0; i < points.Count; i++)
        {
            buffer[i] = origin + (points[i] * scale);
        }

        return buffer[..points.Count];
    }

    private static void Stroke(FigureStroke stroke, ReadOnlySpan<Vector2> points, IFigureCanvas canvas, float size, float alpha)
    {
        var outline = stroke.Kind == StrokeKind.Outline;
        var color = stroke.Kind switch
        {
            StrokeKind.Outline or StrokeKind.Symbol or StrokeKind.Trigger => EffectPalette.Color(stroke.Category, alpha),

            // 敵の印と同じ赤。6つの分類の色は使わない。
            StrokeKind.Enmity => Fade(EnmityColor, alpha),
            _ => Fade(GuideColor, alpha),
        };
        var thickness = stroke.Width > 0 ? stroke.Width * size / AreaFigure.Extent
            : stroke.Kind switch
            {
                StrokeKind.Outline => MathF.Max(1.5f, size * 0.03f),
                StrokeKind.Motion or StrokeKind.Enmity or StrokeKind.Cancel => MathF.Max(1.7f, size * 0.055f),
                StrokeKind.Symbol => MathF.Max(1.3f, size * 0.04f),
                StrokeKind.Trigger => MathF.Max(1f, size * 0.022f),
                StrokeKind.Letter => MathF.Max(1.2f, size * 0.045f),
                _ => MathF.Max(1f, size * 0.02f),
            };
        if (stroke.Kind == StrokeKind.Cancel)
        {
            // 下の記号から浮かせて、打ち消しと分かるようにする。
            canvas.Polyline(points, false, Fade(MarkerEdge, alpha), thickness * 2.4f);
        }

        if (!stroke.Dashed)
        {
            canvas.Polyline(points, stroke.Closed, color, thickness);
            return;
        }

        // 補助線は、不確かさを示す輪郭の破線と紛れないよう、細かい点線にする。
        var (dash, gap) = outline
            ? (MathF.Max(3f, size * 0.09f), MathF.Max(2.2f, size * 0.07f))
            : (MathF.Max(1.5f, size * 0.035f), MathF.Max(2f, size * 0.045f));
        Dash(points, stroke.Closed, canvas, color, thickness, dash * stroke.DashScale, gap * stroke.DashScale);
    }

    internal static void Dash(
        ReadOnlySpan<Vector2> points, bool closed, IFigureCanvas canvas, Vector4 color, float thickness, float dash, float gap)
    {
        var on = true;
        var left = dash;
        Span<Vector2> piece = stackalloc Vector2[2];
        for (var i = 0; i < (closed ? points.Length : points.Length - 1); i++)
        {
            var from = points[i];
            var to = points[(i + 1) % points.Length];
            var length = Vector2.Distance(from, to);
            for (var position = 0f; position < length;)
            {
                var step = MathF.Min(left, length - position);
                if (on)
                {
                    piece[0] = Vector2.Lerp(from, to, position / length);
                    piece[1] = Vector2.Lerp(from, to, (position + step) / length);
                    canvas.Polyline(piece, false, color, thickness);
                }

                position += step;
                left -= step;
                if (left <= 0.001f)
                {
                    on = !on;
                    left = on ? dash : gap;
                }
            }
        }
    }

    /// <param name="size">印を描く図形の一辺。印の大きさはこれに比例する。</param>
    internal static void Marker(FigureMarker marker, Vector2 center, IFigureCanvas canvas, float size, float alpha) =>
        Marker(marker.Kind, center, canvas, size, alpha, marker.Role);

    internal static void Marker(MarkerKind kind, Vector2 center, IFigureCanvas canvas, float size, float alpha = 1, MarkerRole role = MarkerRole.Position)
    {
        // 小さい図形でも形が分かるよう、印の大きさには下限がある。
        var r = role == MarkerRole.Recipient ? MathF.Max(1.9f, size * 0.048f) : MathF.Max(2.4f, size * 0.065f);
        var edge = Fade(MarkerEdge, alpha);
        if (kind == MarkerKind.Ground)
        {
            var arm = r * 1.9f;
            Span<Vector2> horizontal = [center - new Vector2(arm, 0), center + new Vector2(arm, 0)];
            Span<Vector2> vertical = [center - new Vector2(0, arm), center + new Vector2(0, arm)];
            var width = MathF.Max(1.4f, size * 0.035f);
            canvas.Polyline(horizontal, false, edge, width + 2f);
            canvas.Polyline(vertical, false, edge, width + 2f);
            canvas.Polyline(horizontal, false, Fade(Rgb(0xFFFFFF, 1), alpha), width);
            canvas.Polyline(vertical, false, Fade(Rgb(0xFFFFFF, 1), alpha), width);
            return;
        }

        Span<Vector2> points = stackalloc Vector2[16];
        Vector4 color;
        switch (kind)
        {
            case MarkerKind.Enemy:
                points = Corners(points, center, r * 1.45f, 4, -90);
                color = Rgb(0xFF4F4A, 1);
                break;
            case MarkerKind.Ally:
                points = Corners(points, center, r * 1.35f, 4, -135);
                color = Rgb(0xC6F56F, 1);
                break;
            case MarkerKind.Object:
                points = Corners(points, center, r * 1.5f, 3, -90);
                color = Rgb(0xE8E8E8, 1);
                break;
            default:
                points = Corners(points, center, r, 16, 0);
                color = Rgb(0x6FE09A, 1);
                break;
        }

        canvas.FillConvex(points, Fade(color, alpha));
        canvas.Polyline(points, true, edge, 1);
    }

    private static Span<Vector2> Corners(Span<Vector2> buffer, Vector2 center, float radius, int count, float startDegrees)
    {
        for (var i = 0; i < count; i++)
        {
            var (sin, cos) = MathF.SinCos((startDegrees + (360f * i / count)) * MathF.PI / 180);
            buffer[i] = center + (new Vector2(cos, sin) * radius);
        }

        return buffer[..count];
    }

    private static Vector4 Rgb(int rgb, float alpha) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

    private static Vector4 Fade(Vector4 color, float alpha) => color with { W = color.W * alpha };
}
