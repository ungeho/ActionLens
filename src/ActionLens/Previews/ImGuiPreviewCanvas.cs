// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Previews;
using ActionLens.Tooltip;
using Dalamud.Bindings.ImGui;

namespace ActionLens.Previews;

/// <summary>ImGui の描画リストにプレビューを描く。図形は Tooltip と同じ処理を使う。</summary>
internal sealed class ImGuiPreviewCanvas : IPreviewCanvas
{
    private readonly ImGuiFigureCanvas shapes = new();

    /// <summary>描画の間だけ設定する。描画リストはフレームごとに無効になる。</summary>
    public ImDrawListPtr DrawList
    {
        get => shapes.DrawList;
        set => shapes.DrawList = value;
    }

    public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color) => shapes.FillConvex(points, color);

    public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness) => shapes.Polyline(points, closed, color, thickness);

    public void Text(Vector2 position, string text, Vector4 color) =>
        DrawList.AddText(new(MathF.Round(position.X), MathF.Round(position.Y)), ImGui.ColorConvertFloat4ToU32(color), text);

    public Vector2 Measure(string text) => ImGui.CalcTextSize(text);
}
