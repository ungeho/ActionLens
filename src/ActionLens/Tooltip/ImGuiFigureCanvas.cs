// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Figures;
using Dalamud.Bindings.ImGui;

namespace ActionLens.Tooltip;

/// <summary>ImGui の描画リストに模式図を描く。テクスチャは使わない。</summary>
internal sealed unsafe class ImGuiFigureCanvas : IFigureCanvas
{
    /// <summary>描画の間だけ設定する。描画リストはフレームごとに無効になる。</summary>
    public ImDrawListPtr DrawList { get; set; }

    public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color)
    {
        fixed (Vector2* p = points)
        {
            DrawList.AddConvexPolyFilled(p, points.Length, ImGui.ColorConvertFloat4ToU32(color));
        }
    }

    public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness)
    {
        fixed (Vector2* p = points)
        {
            DrawList.AddPolyline(
                p, points.Length, ImGui.ColorConvertFloat4ToU32(color), closed ? ImDrawFlags.Closed : ImDrawFlags.None, thickness);
        }
    }
}
