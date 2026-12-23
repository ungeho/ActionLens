// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class TooltipDrawStateTests
{
    private static readonly TooltipDrawState Shown = new(3, 0, 0x14, 0x04, IsUiHidden: false, IgnoresUiHidden: false);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)] // 表示の途中
    [InlineData(3, true)] // 表示中
    [InlineData(4, true)] // 消える途中
    [InlineData(5, false)] // 非表示
    [InlineData(6, false)]
    [InlineData(7, false)]
    public void FollowsTheShowAndHideTransitions(byte state, bool drawn) =>
        Assert.Equal(drawn, (Shown with { VisibilityState = state }).IsDrawn);

    /// <summary>状態は「表示中」のまま、HUD の表示設定などで描画の対象から外れている。</summary>
    [Theory]
    [InlineData(0x0001, false)]
    [InlineData(0x0800, false)]
    [InlineData(0x8001, false)]
    [InlineData(0x1000, true)]
    [InlineData(0x8000, true)]
    public void IsNotDrawn_WhenHiddenByFlags(ushort flags, bool drawn) =>
        Assert.Equal(drawn, (Shown with { VisibilityFlags = flags }).IsDrawn);

    [Theory]
    [InlineData(0x10, 0x04)]
    [InlineData(0x04, 0x04)]
    [InlineData(0x14, 0x00)]
    public void IsNotDrawn_UntilReady(byte flags1A0, byte flags1A2) =>
        Assert.False((Shown with { Flags1A0 = flags1A0, Flags1A2 = flags1A2 }).IsDrawn);

    [Fact]
    public void FollowsTheWholeUiBeingHidden()
    {
        Assert.False((Shown with { IsUiHidden = true }).IsDrawn);
        Assert.True((Shown with { IsUiHidden = true, IgnoresUiHidden = true }).IsDrawn);
    }
}
