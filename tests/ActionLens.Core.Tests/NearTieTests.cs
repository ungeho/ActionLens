// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>僅差の判定(差が大きいほうの2%以下。同威力は含めない)。表示の補足だけに使い、優劣の判定は変えない。</summary>
public sealed class NearTieTests
{
    [Theory]
    [InlineData(100, 98, true)] // ちょうど2%
    [InlineData(98, 100, true)]
    [InlineData(100, 97.99, false)]
    [InlineData(1443.33, 1440, true)]
    [InlineData(518.33, 510, true)]
    [InlineData(560, 540, false)] // 3.6%
    [InlineData(100, 100, false)] // 同威力は僅差ではない
    [InlineData(0, 0, false)]
    [InlineData(0, 1, false)]
    public void IsNear(double a, double b, bool expected) => Assert.Equal(expected, NearTie.IsNear((decimal)a, (decimal)b));

    /// <summary>1次式の比較: 同威力の対象数は僅差に含めない。範囲が上回る対象数でも、差が小さければ僅差。</summary>
    [Fact]
    public void Targets_ExcludesEqualAndKeepsBothSides()
    {
        // 単体 300、範囲 100N: 3体で同威力、2体 200 対 300 は 33%、4体 400 対 300 も差が大きい。
        Assert.Empty(NearTie.Targets(new TargetCountTrend(new LinearTotal(300, 0), new LinearTotal(0, 100))));

        // 単体 1000、範囲 335N: 3体 1005 対 1000(0.5%、範囲が上回る)だけが僅差。
        Assert.Equal([3], NearTie.Targets(new TargetCountTrend(new LinearTotal(1000, 0), new LinearTotal(0, 335))));
    }

    /// <summary>コンボの比較は、割り切れない平均でも丸める前の値で判定する。</summary>
    [Fact]
    public void Targets_ComboTable_UsesUnroundedAverages()
    {
        var table = new ComboTable([new ComboRow(1, 9330, 18, 1020, 2), new ComboRow(2, 9000, 18, 1000, 2)]);
        // 1体 518.33 対 510(1.6%)、2体 500 対 500(同威力)。
        Assert.Equal([1], NearTie.Targets(table));
    }

    [Fact]
    public void Text_JapaneseAndEnglish()
    {
        Assert.Equal(string.Empty, NearTieText.Of(ResxLocalizer.Japanese, null));
        Assert.Equal(string.Empty, NearTieText.Of(ResxLocalizer.Japanese, []));
        Assert.Equal("（3体では僅差）", NearTieText.Of(ResxLocalizer.Japanese, [3]));
        Assert.Equal("（3・4体では僅差）", NearTieText.Of(ResxLocalizer.Japanese, [3, 4]));
        Assert.Equal(" (close at 1 target)", NearTieText.Of(ResxLocalizer.English, [1]));
        Assert.Equal(" (close at 3, 4 targets)", NearTieText.Of(ResxLocalizer.English, [3, 4]));
    }
}
