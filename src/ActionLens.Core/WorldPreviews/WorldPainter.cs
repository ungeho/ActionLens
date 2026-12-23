// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Figures;
using ActionLens.Core.Previews;

namespace ActionLens.Core.WorldPreviews;

/// <summary>ワールド上の表示の描画先。座標は画面のピクセル。</summary>
public interface IWorldCanvas : IPreviewCanvas
{
    /// <summary>隣と辺を共有する面を、縁をぼかさずに塗る。</summary>
    /// <param name="points">画面上で時計回りの凸多角形。</param>
    void FillPatch(ReadOnlySpan<Vector2> points, Vector4 color);
}

/// <summary><see cref="WorldFigure"/> を画面に描く。毎フレーム呼ぶので、作業用の領域を使い回し、メモリを確保しない。</summary>
public sealed class WorldPainter
{
    private const float MarkerSize = 105;
    private const int MaxLabels = 24;
    private static readonly Vector4 LabelBack = new(0.05f, 0.05f, 0.05f, 0.72f);

    private readonly Vector4[] first = new Vector4[WorldFigure.MaxVertices + WorldProjection.ExtraVertices];
    private readonly Vector4[] second = new Vector4[WorldFigure.MaxVertices + WorldProjection.ExtraVertices];
    private readonly Vector2[] screen = new Vector2[WorldFigure.MaxVertices + WorldProjection.ExtraVertices];
    private readonly (Vector2 Min, Vector2 Max)[] taken = new (Vector2, Vector2)[MaxLabels];
    private readonly Vector2[] pair = new Vector2[2];

    // 候補の位置から上下にずらす量(行数)。
    private static readonly float[] Shifts = [0, 1.4f, -1.4f, 2.8f, -2.8f];

    /// <param name="scale">線と印の大きさの倍率(UI の倍率)。</param>
    /// <param name="shapes">面と線も描く。ほかの方式で描いたときは、印と文字だけを描く。</param>
    public void Paint(WorldFigure figure, WorldPose pose, in WorldProjection view, IWorldCanvas canvas, float scale = 1, bool shapes = true)
    {
        if (!pose.IsValid || !view.IsUsable)
        {
            return;
        }

        if (shapes)
        {
            Shapes(figure, pose, view, canvas, scale);
        }

        // 列挙子を確保しないよう、添字で回す。
        var count = 0;
        for (var i = 0; i < figure.Markers.Count; i++)
        {
            Marker(figure.Markers[i], pose, view, canvas, scale, ref count);
        }

        for (var i = 0; i < figure.Labels.Count; i++)
        {
            Label(figure.Labels[i], pose, view, canvas, ref count);
        }
    }

    private void Shapes(WorldFigure figure, WorldPose pose, in WorldProjection view, IWorldCanvas canvas, float scale)
    {
        for (var i = 0; i < figure.Fills.Count; i++)
        {
            Fill(figure.Fills[i], pose, view, canvas);
        }

        for (var i = 0; i < figure.Lines.Count; i++)
        {
            Line(figure.Lines[i], pose, view, canvas, scale);
        }

        for (var i = 0; i < figure.Dashes.Count; i++)
        {
            var dashes = figure.Dashes[i];
            for (var p = 0; p + 1 < dashes.Pairs.Length; p += 2)
            {
                Vector4 a = view.ToClip(pose.ToWorld(dashes.Pairs[p])), b = view.ToClip(pose.ToWorld(dashes.Pairs[p + 1]));
                if (WorldProjection.ClipLine(ref a, ref b, out _, out _))
                {
                    pair[0] = view.ToScreen(a);
                    pair[1] = view.ToScreen(b);
                    canvas.Polyline(pair, false, dashes.Color, dashes.Thickness * scale);
                }
            }
        }
    }

    private void Marker(WorldMarker marker, WorldPose pose, in WorldProjection view, IWorldCanvas canvas, float scale, ref int count)
    {
        if (!view.TryProject(pose.ToWorld(marker.At), out var at) || !view.Contains(at))
        {
            return;
        }

        if (marker.SingleTarget is { } color)
        {
            for (var k = 0; k < 24; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / 24);
                screen[k] = at + (new Vector2(cos, sin) * 13 * scale);
            }

            canvas.Polyline(screen.AsSpan(0, 24), true, color, 2 * scale);
        }

        FigurePainter.Marker(marker.Kind, at, canvas, MarkerSize * scale);
        if (count < MaxLabels)
        {
            taken[count++] = (at - new Vector2(11 * scale), at + new Vector2(11 * scale));
        }
    }

    private void Fill(WorldFill fill, WorldPose pose, in WorldProjection view, IWorldCanvas canvas)
    {
        Span<Vector4> polygon = first, scratch = second;
        for (var i = 0; i < fill.Points.Length; i++)
        {
            polygon[i] = view.ToClip(pose.ToWorld(fill.Points[i]));
        }

        var count = WorldProjection.ClipPolygon(ref polygon, ref scratch, fill.Points.Length);
        var area = 0f;
        for (var i = 0; i < count; i++)
        {
            screen[i] = view.ToScreen(polygon[i]);
            if (i >= 2)
            {
                Vector2 a = screen[i - 1] - screen[0], b = screen[i] - screen[0];
                area += (a.X * b.Y) - (a.Y * b.X);
            }
        }

        // 面を真横から見ていれば、つぶれて見えない。
        if (!(MathF.Abs(area) >= 0.5f))
        {
            return;
        }

        // ImGui の塗りつぶしは、画面上で右回りが前提。面を下から見ると逆になる。
        var points = screen.AsSpan(0, count);
        if (area < 0)
        {
            points.Reverse();
        }

        if (fill.IsPatch)
        {
            canvas.FillPatch(points, fill.Color);
        }
        else
        {
            canvas.FillConvex(points, fill.Color);
        }
    }

    private void Line(WorldLine line, WorldPose pose, in WorldProjection view, IWorldCanvas canvas, float scale)
    {
        var points = line.Points;
        var segments = line.Closed ? points.Length : points.Length - 1;
        var count = 0;
        var cut = false;
        for (var i = 0; i < segments; i++)
        {
            Vector4 a = view.ToClip(pose.ToWorld(points[i])), b = view.ToClip(pose.ToWorld(points[(i + 1) % points.Length]));
            var visible = WorldProjection.ClipLine(ref a, ref b, out var startCut, out var endCut);
            cut |= !visible || startCut || endCut;
            if (!visible || startCut)
            {
                Flush();
            }

            if (!visible)
            {
                continue;
            }

            if (count == 0)
            {
                screen[count++] = view.ToScreen(a);
            }

            screen[count++] = view.ToScreen(b);
            if (endCut)
            {
                Flush();
            }
        }

        if (line.Closed && !cut)
        {
            canvas.Polyline(screen.AsSpan(0, points.Length), true, line.Color, line.Thickness * scale);
            return;
        }

        Flush();

        void Flush()
        {
            if (count >= 2)
            {
                canvas.Polyline(screen.AsSpan(0, count), false, line.Color, line.Thickness * scale);
            }

            count = 0;
        }
    }

    /// <summary>画面に入り、印やほかの文字と重ならない最初の候補に置く。すべて重なるなら、候補を上下にずらす。なければ、画面に入る最初の候補に置く。</summary>
    private void Label(WorldLabel label, WorldPose pose, in WorldProjection view, IWorldCanvas canvas, ref int count)
    {
        if (label.Text.Length == 0)
        {
            return;
        }

        var size = canvas.Measure(label.Text);
        Vector2 pad = new(4, 2);
        Vector2? best = null;
        var found = false;
        for (var i = 0; i < label.Places.Length * Shifts.Length && !found; i++)
        {
            if (!view.TryProject(pose.ToWorld(label.Places[i % label.Places.Length]), out var at))
            {
                continue;
            }

            at += new Vector2(-size.X / 2, (label.OffsetLines - 0.5f + Shifts[i / label.Places.Length]) * size.Y);
            if (!view.Contains(at - pad) || !view.Contains(at + size + pad))
            {
                continue;
            }

            best ??= at;
            if (!Overlaps(at - pad, at + size + pad, count))
            {
                best = at;
                found = true;
            }
        }

        if (best is not { } place)
        {
            return;
        }

        Vector2 min = place - pad, max = place + size + pad;
        screen[0] = min;
        screen[1] = new(max.X, min.Y);
        screen[2] = max;
        screen[3] = new(min.X, max.Y);
        canvas.FillConvex(screen.AsSpan(0, 4), LabelBack);
        canvas.Text(place, label.Text, label.Color);
        if (count < MaxLabels)
        {
            taken[count++] = (min, max);
        }
    }

    private bool Overlaps(Vector2 min, Vector2 max, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (min.X < taken[i].Max.X && max.X > taken[i].Min.X && min.Y < taken[i].Max.Y && max.Y > taken[i].Min.Y)
            {
                return true;
            }
        }

        return false;
    }
}
