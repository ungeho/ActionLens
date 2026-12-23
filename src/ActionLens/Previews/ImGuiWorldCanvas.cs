// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.WorldPreviews;
using ActionLens.Tooltip;
using Dalamud.Bindings.ImGui;

namespace ActionLens.Previews;

/// <summary>ImGui の描画リストに、ワールド上の表示を描く。</summary>
internal sealed unsafe class ImGuiWorldCanvas : IWorldCanvas
{
    private readonly ImGuiFigureCanvas shapes = new();

    /// <summary>描画の間だけ設定する。描画リストはフレームごとに無効になる。</summary>
    public ImDrawListPtr DrawList
    {
        get => shapes.DrawList;
        set => shapes.DrawList = value;
    }

    public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color) => shapes.FillConvex(points, color);

    public void FillPatch(ReadOnlySpan<Vector2> points, Vector4 color)
    {
        // 縁をぼかす処理は、面を少し広げる。隣の面と重なって継ぎ目が濃く見えるので、この間だけ止める。
        var flags = DrawList.Handle->Flags;
        DrawList.Handle->Flags = flags & ~ImDrawListFlags.AntiAliasedFill;
        shapes.FillConvex(points, color);
        DrawList.Handle->Flags = flags;
    }

    public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness) => shapes.Polyline(points, closed, color, thickness);

    public void Text(Vector2 position, string text, Vector4 color) =>
        DrawList.AddText(new(MathF.Round(position.X), MathF.Round(position.Y)), ImGui.ColorConvertFloat4ToU32(color), text);

    public Vector2 Measure(string text) => ImGui.CalcTextSize(text);
}
