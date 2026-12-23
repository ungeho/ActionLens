// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Timing;

namespace ActionLens.Core.Tests;

public class DelayTicksTests
{
    /// <summary>実測の中央値(トマホーク、シールドロブ、アンメンド)。</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(701, 16)]
    [InlineData(717, 16)]
    [InlineData(888, 20)]
    [InlineData(980, 22)]
    public void Of_RoundsToTheServerPeriod(double ms, int expected) => Assert.Equal(expected, DelayTicks.Of(ms));

    [Theory]
    [InlineData(0, 0, 0, DelayStatus.NotObserved)]
    [InlineData(9, 0, 0, DelayStatus.TooFew)]
    [InlineData(5, 4, 5, DelayStatus.TooFew)]
    [InlineData(10, 0, 0, DelayStatus.Constant)]
    [InlineData(9, 1, 1, DelayStatus.TwoAdjacent)]
    [InlineData(181, 1, 3, DelayStatus.Varied)]
    public void Classify_NeedsEnoughAndAdjacentTicks(int count, int others, int apart, DelayStatus expected) =>
        Assert.Equal(expected, DelayTicks.Classify([.. Enumerable.Repeat(14, count), .. Enumerable.Repeat(14 + apart, others)]));
}
