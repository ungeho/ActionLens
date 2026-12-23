// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Figures;

namespace ActionLens.Core.Tests;

public class HeaderPlannerTests
{
    // ActionDetail.uld(2026.11.25)の配置。文字の幅は、ゲームのフォントデータから求めた値。
    private const float Width = 376, Height = 180;
    private static readonly TooltipRect Icon = new(15, 11, 59, 59);
    private static readonly Vector2 DistancePosition = new(206, 38), RadiusPosition = new(288, 38);

    private static HeaderStat Stat(Vector2 position, float label, float value) =>
        new(position, 21, new(50 - label, 4.5f, 50 + value, 16.5f));

    private static List<TooltipRect> Others(float name, float category = 75, int nameLines = 1, bool cost = false)
    {
        List<TooltipRect> rects =
        [
            Icon, new(64, 27 - (8 * nameLines), 64 + name, 27 + (8 * nameLines)), new(64, 42, 64 + category, 54),
            new(14, 60, 128, 105), new(130, 60, 244, 105), new(15, 106, 361, 110),
        ];
        if (cost)
        {
            rects.Add(new(246, 60, 360, 105));
        }

        return rects;
    }

    private static HeaderPlan Plan(
        float name, float label = 24, float value = 29, float width = Width, float category = 75, int lines = 1, bool cost = false) =>
        HeaderPlanner.Plan(
            width, Height, Icon, Stat(DistancePosition, label, value), Stat(RadiusPosition, label, 22), Others(name, category, lines, cost));

    [Fact]
    public void PutsALargeFigureAtTheRightEdge_AndStacksTheStats()
    {
        var plan = Plan(60);
        Assert.Equal(HeaderArrangement.Stacked, plan.Arrangement);
        Assert.Equal(new FigurePlacement(FigureSlot.Header, 317, 13, 44), plan.Figure);
        Assert.Equal(plan.Distance!.Value.X, plan.Radius!.Value.X);
        Assert.Equal(38, plan.Radius.Value.Y);
        Assert.Equal(17, plan.Distance.Value.Y);
    }

    [Theory]
    [InlineData(15)] // 0m
    [InlineData(22)] // 8m
    [InlineData(29)] // 25m
    public void PositionDoesNotShiftWithTheNumberOfDigits(float value) => Assert.Equal(Plan(60).Radius, Plan(60, value: value).Radius);

    [Fact]
    public void WiderValue_MovesAwayFromTheFigure()
    {
        var plan = Plan(60, value: 37); // 100m
        Assert.True(plan.Distance!.Value.X + 50 + 37 <= plan.Figure!.Value.Left - HeaderPlanner.TextGap);
    }

    /// <summary>日本語と英語で最も長い名前。</summary>
    [Theory]
    [InlineData(207, 24, 53)] // シングル・スタンダードフィニッシュ
    [InlineData(191, 44, 76)] // Quadruple Technical Finish
    public void LongestNames_KeepTheLargeFigure(float name, float label, float category)
    {
        var plan = Plan(name, label, category: category);
        Assert.Equal(HeaderArrangement.Inline, plan.Arrangement);
        Assert.Equal(44, plan.Figure!.Value.Size);
        Assert.Equal(38, plan.Distance!.Value.Y);
        Assert.Equal(38, plan.Radius!.Value.Y);
    }

    [Fact]
    public void VeryLongName_KeepsTheStandardLayout()
    {
        var plan = Plan(290);
        Assert.Equal(HeaderArrangement.Standard, plan.Arrangement);
        Assert.Null(plan.Distance);
        Assert.Null(plan.Radius);
        Assert.Equal(FigureSlot.CostColumn, plan.Figure!.Value.Slot);
        Assert.Null(Plan(290, cost: true).Figure);
    }

    [Fact]
    public void NothingOverlaps()
    {
        foreach (var width in new[] { 300f, 340f, Width, 460f })
        {
            for (var name = 0; name <= 306; name += 3)
            {
                foreach (var (label, value) in new[] { (24f, 15f), (24f, 37f), (45f, 29f), (50f, 60f) })
                {
                    foreach (var category in new[] { 24f, 75f, 112f })
                    {
                        foreach (var lines in new[] { 1, 2 })
                        {
                            var distance = Stat(DistancePosition, label, value);
                            var radius = Stat(RadiusPosition, label, 22);
                            var others = Others(name, category, lines, cost: true);
                            var plan = HeaderPlanner.Plan(width, Height, Icon, distance, radius, others);
                            if (plan.Figure is not { } f)
                            {
                                Assert.Equal(HeaderArrangement.Standard, plan.Arrangement);
                                continue;
                            }

                            var figure = new TooltipRect(f.Left, f.Top, f.Left + f.Size, f.Top + f.Size);
                            var d = distance.TextAt(plan.Distance ?? distance.Position);
                            var r = radius.TextAt(plan.Radius ?? radius.Position);
                            Assert.DoesNotContain(others, o => o.Overlaps(figure));
                            Assert.False(figure.Overlaps(d) || figure.Overlaps(r));
                            Assert.True(figure.Right <= width && figure.Bottom <= 106);
                            if (plan.Arrangement != HeaderArrangement.Standard)
                            {
                                Assert.DoesNotContain(others, o => o.Overlaps(d) || o.Overlaps(r));
                                Assert.False(d.Overlaps(r));
                            }
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void FollowsTheWidthAndTheIcon()
    {
        Assert.Equal(460 - 15 - 44, Plan(60, width: 460).Figure!.Value.Left);

        var larger = new TooltipRect(10, 5, 66, 61);
        var plan = HeaderPlanner.Plan(Width, Height, larger, Stat(DistancePosition, 24, 22), Stat(RadiusPosition, 24, 22), [larger]);
        Assert.Equal(new FigurePlacement(FigureSlot.Header, Width - 10 - 56, 5, 56), plan.Figure);
    }

    [Fact]
    public void WithoutStats_OnlyPlacesTheFigure()
    {
        var plan = HeaderPlanner.Plan(Width, Height, Icon, null, null, Others(60));
        Assert.Equal(44, plan.Figure!.Value.Size);
        Assert.Null(plan.Distance);
        Assert.Null(plan.Radius);
    }

    /// <summary>ノードの構造が想定と違うときは、もとの位置のまま空きを探す。</summary>
    [Fact]
    public void WithoutIcon_FallsBackToTheStandardLayout()
    {
        var plan = HeaderPlanner.Plan(Width, Height, null, Stat(DistancePosition, 24, 22), Stat(RadiusPosition, 24, 22), Others(60));
        Assert.Equal(HeaderArrangement.Standard, plan.Arrangement);
        Assert.Null(plan.Distance);
        Assert.InRange(plan.Figure!.Value.Size, FigurePlacer.MinSize, FigurePlacer.MaxSize);
    }
}

public class MovedNodeTests
{
    private static readonly Vector2 Original = new(206, 38), Target = new(233, 17);

    [Fact]
    public void MovesOnce_AndRestores()
    {
        var node = new MovedNode();
        Assert.Equal(Original, node.GetOriginal(Original));
        Assert.Equal(Target, node.MoveTo(Target, Original));
        Assert.Null(node.MoveTo(Target, Target)); // 毎フレーム書き込まない
        Assert.Equal(Original, node.GetOriginal(Target)); // 動かした後も、もとの位置をもとに計算する
        Assert.Equal(Original, node.MoveTo(null, Target));
        Assert.Null(node.MoveTo(null, Original));
    }

    [Fact]
    public void RestoresAfterMovingSeveralTimes()
    {
        var node = new MovedNode();
        node.MoveTo(Target, Original);
        node.MoveTo(new Vector2(151, 38), Target);
        Assert.Equal(Original, node.MoveTo(null, new Vector2(151, 38)));
    }

    /// <summary>addon の作り直しや、ほかのプラグインによる変更。</summary>
    [Fact]
    public void AdoptsAPositionSetBySomeoneElse()
    {
        var node = new MovedNode();
        node.MoveTo(Target, Original);
        var other = new Vector2(200, 40);
        Assert.Equal(other, node.GetOriginal(other));
        Assert.Null(node.MoveTo(null, other));
    }

    [Fact]
    public void NeverMoved_IsLeftAlone() => Assert.Null(new MovedNode().MoveTo(null, Original));
}
