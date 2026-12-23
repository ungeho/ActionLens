// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Runtime.InteropServices;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;

namespace ActionLens.Graphics;

/// <summary>GPU に渡す、三角形または線分。座標は <see cref="WorldFigure"/> のまま(自分から見た m)。</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct WorldInstance(Vector2 A, Vector2 B, Vector2 C, Vector4 Color, float Width);

/// <summary><see cref="WorldFigure"/> の面と線を、GPU に渡す形に並べる。寸法や分類は扱わず、点をそのまま写す。</summary>
public sealed class WorldMesh
{
    private readonly List<WorldInstance> instances = [];
    private readonly List<int> fillEnds = [];

    public ReadOnlySpan<WorldInstance> Instances => CollectionsMarshal.AsSpan(instances);

    /// <summary>面のまとまりごとの、三角形の終わり。1つのまとまりの中では、重なっても1回だけ塗る。</summary>
    public IReadOnlyList<int> FillEnds => fillEnds;

    /// <summary>線分の始まり。面の終わりでもある。</summary>
    public int LineStart { get; private set; }

    public void Build(WorldFigure figure)
    {
        instances.Clear();
        fillEnds.Clear();
        for (var i = 0; i < figure.Fills.Count; i++)
        {
            var fill = figure.Fills[i];
            for (var p = 2; p < fill.Points.Length; p++)
            {
                Triangle(fill.Points[0], fill.Points[p - 1], fill.Points[p], fill.Color);
            }

            // 辺を共有する面は、1つの範囲を分けたもの。
            if (i + 1 == figure.Fills.Count || !fill.IsPatch || !figure.Fills[i + 1].IsPatch || figure.Fills[i + 1].Color != fill.Color)
            {
                fillEnds.Add(instances.Count);
            }
        }

        LineStart = instances.Count;
        foreach (var line in figure.Lines)
        {
            var count = line.Closed ? line.Points.Length : line.Points.Length - 1;
            for (var i = 0; i < count; i++)
            {
                Segment(line.Points[i], line.Points[(i + 1) % line.Points.Length], line.Color, line.Thickness);
            }
        }

        foreach (var dashes in figure.Dashes)
        {
            for (var i = 0; i + 1 < dashes.Pairs.Length; i += 2)
            {
                Segment(dashes.Pairs[i], dashes.Pairs[i + 1], dashes.Color, dashes.Thickness);
            }
        }
    }

    private void Triangle(GroundPoint a, GroundPoint b, GroundPoint c, Vector4 color)
    {
        // 裏の面だけを描くので、回る向きをそろえる。
        var area = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (area != 0)
        {
            instances.Add(area > 0 ? new(At(a), At(b), At(c), color, 0) : new(At(a), At(c), At(b), color, 0));
        }
    }

    private void Segment(GroundPoint a, GroundPoint b, Vector4 color, float width) => instances.Add(new(At(a), At(b), default, color, width));

    private static Vector2 At(GroundPoint p) => new(p.X, p.Y);
}
