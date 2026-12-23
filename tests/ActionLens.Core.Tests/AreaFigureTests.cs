// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;

namespace ActionLens.Core.Tests;

public class AreaFigureTests
{
    [Theory]
    [InlineData(25860, FigureKind.SelfCircle, new[] { MarkerKind.Self })] // ホーリガ
    [InlineData(16535, FigureKind.TargetCircle, new[] { MarkerKind.Enemy, MarkerKind.Self })] // ハート・オブ・ミゼリ
    [InlineData(86, FigureKind.Rectangle, new[] { MarkerKind.Enemy, MarkerKind.Self })] // ドゥームスパイク
    [InlineData(7418, FigureKind.Cone, new[] { MarkerKind.Self })] // フレイムスロアー
    [InlineData(16015, FigureKind.Multiple, new[] { MarkerKind.Ally, MarkerKind.Self })] // 癒やしのワルツ
    [InlineData(25862, FigureKind.GroundCircle, new[] { MarkerKind.Ground, MarkerKind.Self })] // リタージー・オブ・ベル
    [InlineData(11420, FigureKind.Donut, new[] { MarkerKind.Self })] // 雷電の咆哮
    [InlineData(9, FigureKind.SingleTarget, new[] { MarkerKind.Enemy, MarkerKind.Self })] // ファストブレード
    [InlineData(27, FigureKind.SingleTarget, new[] { MarkerKind.Ally, MarkerKind.Self })] // かばう
    [InlineData(2270, FigureKind.PlacedCircle, new[] { MarkerKind.Ground, MarkerKind.Self })] // 土遁の術
    [InlineData(24318, FigureKind.Multiple, new[] { MarkerKind.Enemy, MarkerKind.Self })] // プネウマ
    public void RepresentativeActions(uint id, FigureKind kind, MarkerKind[] markers)
    {
        var figure = Build(id);
        Assert.Equal(kind, figure.Kind);
        Assert.Equal(markers.Order(), figure.Elements.OfType<FigureMarker>().Select(m => m.Kind).Order());
    }

    [Fact]
    public void EveryClassifiedAction_HasAFigure_ExceptMovement()
    {
        var missing = AreaTestData.Dataset.Keys.Where(id => AreaFigureBuilder.Build(AreaTestData.Resolve(id)) == null).ToList();

        // 縮地、ラインズステップ、ルーム、リターン、クラウドスキム。移動するだけで範囲がない。
        Assert.Equal(new uint[] { 2262, 7419, 11401, 24403, 44898 }, missing.Order());
    }

    [Fact]
    public void AllFigures_StayInsideTheFrame_AndFillsAreClockwiseConvex()
    {
        foreach (var id in AreaTestData.Dataset.Keys)
        {
            if (AreaFigureBuilder.Build(AreaTestData.Resolve(id)) is not { } figure)
            {
                continue;
            }

            var points = figure.Elements.SelectMany(e => e switch
            {
                FigureFill f => f.Points,
                FigureStroke s => s.Points,
                FigureMarker m => [m.Position],
                _ => Enumerable.Empty<Vector2>(),
            });
            Assert.All(points, p => Assert.True(p.X is >= 2 and <= 98 && p.Y is >= 2 and <= 98, $"{id}: {p}"));

            foreach (var fill in figure.Elements.OfType<FigureFill>())
            {
                var n = fill.Points.Count;
                for (var i = 0; i < n; i++)
                {
                    Vector2 a = fill.Points[(i + 1) % n] - fill.Points[i], b = fill.Points[(i + 2) % n] - fill.Points[(i + 1) % n];
                    Assert.True((a.X * b.Y) - (a.Y * b.X) > 0, $"{id}: 時計回りの凸多角形ではない");
                }
            }
        }
    }

    [Fact]
    public void SelfAndTargetCircles_DifferInPosition_NotOnlyInColor()
    {
        FigureMarker Self(AreaFigure f) => f.Elements.OfType<FigureMarker>().Single(m => m.Kind == MarkerKind.Self);
        bool SelfIsInside(AreaFigure f)
        {
            var circle = f.Elements.OfType<FigureFill>().Single().Points;
            var center = circle.Aggregate(Vector2.Add) / circle.Count;
            return Vector2.Distance(center, Self(f).Position) < Vector2.Distance(center, circle[0]);
        }

        Assert.True(SelfIsInside(Build(25860)));
        Assert.False(SelfIsInside(Build(16535)));
    }

    /// <summary>全扇形の開き角は不明。角度の違いを描き分けず、両脇を破線にする。</summary>
    [Fact]
    public void Cones_UseOneSymbolAngle_WithDashedSides()
    {
        var cones = AreaTestData.Dataset.Keys.Select(id => AreaTestData.Resolve(id))
            .Where(a => a.Effects is [{ Shape: AreaShape.Cone, Origin: not EffectOrigin.SelfBack }])
            .ToList();
        Assert.True(cones.Count > 30);
        var fills = cones.Select(c => string.Join(' ', AreaFigureBuilder.Build(c)!.Elements.OfType<FigureFill>().Single().Points));
        Assert.Single(fills.Distinct());
        Assert.All(cones, c => Assert.All(Outlines(AreaFigureBuilder.Build(c)!).Where(s => s.Points.Count == 2), s => Assert.True(s.Dashed)));
    }

    [Fact]
    public void KnownConeAngle_MakesTheSidesSolid_WithoutChangingTheSymbol()
    {
        AreaFigure Cone(float? angle) => BuildFrom(new AreaEffect { Shape = AreaShape.Cone, Origin = EffectOrigin.SelfFront, Radius = 8, ConeAngle = angle });

        Assert.Contains(Outlines(Cone(null)), s => s.Dashed);
        Assert.DoesNotContain(Outlines(Cone(120)), s => s.Dashed);
        Assert.Equal(Outlines(Cone(null))[0].Points, Outlines(Cone(120))[0].Points);
    }

    [Fact]
    public void UnverifiedWidth_DashesOnlyTheSides()
    {
        var outlines = Outlines(Build(86));
        Assert.Equal([true, true, false, false], outlines.Select(s => s.Dashed));
    }

    [Theory]
    [InlineData(AreaShape.Unknown, EffectOrigin.Self)]
    [InlineData(AreaShape.Circle, EffectOrigin.Unknown)]
    [InlineData(AreaShape.Special, EffectOrigin.Ground)]
    [InlineData(AreaShape.Rectangle, EffectOrigin.Target)] // 描き方を決めていない組み合わせ
    [InlineData(AreaShape.Circle, EffectOrigin.Multiple)]
    public void UndeterminedOrUnsupported_HasNoFigure(AreaShape shape, EffectOrigin origin) =>
        Assert.Null(AreaFigureBuilder.Build(Info(new AreaEffect { Shape = shape, Origin = origin, Radius = 5 })));

    [Fact]
    public void PartlyUnknownMultipleEffects_HaveNoFigure() =>
        Assert.Null(AreaFigureBuilder.Build(Info(
            new AreaEffect { Shape = AreaShape.Circle, Origin = EffectOrigin.Self, Radius = 5 },
            new AreaEffect { Key = "x", Shape = AreaShape.Unknown, Origin = EffectOrigin.Target })));

    [Fact]
    public void BackwardCone_ShowsFacing()
    {
        var figure = Build(7385); // パッセージ・オブ・アームズ
        var self = figure.Elements.OfType<FigureMarker>().Single().Position;
        Assert.All(figure.Elements.OfType<FigureFill>().Single().Points, p => Assert.True(p.Y >= self.Y));
        Assert.All(figure.Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Facing).SelectMany(s => s.Points), p => Assert.True(p.Y <= self.Y));
    }

    [Theory]
    [InlineData(18)]
    [InlineData(30)]
    [InlineData(96)]
    public void Painter_StaysInsideTheGivenSquare_AndDoesNotAllocate(float size)
    {
        var figures = AreaTestData.Dataset.Keys.Select(id => AreaFigureBuilder.Build(AreaTestData.Resolve(id))).OfType<AreaFigure>()
            .DistinctBy(f => (f.Kind, f.Elements.Count))
            .Concat(AreaTestData.Dataset.Keys.Select(id => BuildCompound(AreaTestData.Resolve(id))).OfType<AreaFigure>().DistinctBy(f => (f.Kind, f.Elements.Count)))
            .ToList();
        var canvas = new BoundsCanvas();
        foreach (var figure in figures)
        {
            FigurePainter.Paint(figure, canvas, new Vector2(100, 200), size, 0.5f);
        }

        Assert.True(canvas.Min.X >= 100 && canvas.Min.Y >= 200 && canvas.Max.X <= 100 + size && canvas.Max.Y <= 200 + size, $"{canvas.Min} {canvas.Max}");
        Assert.True(canvas.MaxAlpha <= 0.5f);

        // JIT などの実行環境が、まれに一度だけメモリを確保する。描画処理の確保なら毎回現れるので、最小値で判定する。
        var least = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
            {
                FigurePainter.Paint(figures[i % figures.Count], canvas, Vector2.Zero, size);
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, least);
    }

    /// <summary>すべての範囲が3種類の効果を持つとした図形。</summary>
    private static AreaFigure? BuildCompound(ActionAreaInfo area) => AreaFigureBuilder.Build(area, new ActionEffects([], area.Effects.Select(e => new RangeEffect(
        e.Key,
        [new(EffectKind.Damage, EffectRecipient.Enemy), new(EffectKind.Heal, EffectRecipient.Ally), new(EffectKind.Stun, EffectRecipient.Enemy)],
        RangeEffectBasis.Mapped,
        [])).ToList()));

    private static AreaFigure Build(uint id) => AreaFigureBuilder.Build(AreaTestData.Resolve(id))!;

    private static AreaFigure BuildFrom(AreaEffect effect) => AreaFigureBuilder.Build(Info(effect))!;

    private static ActionAreaInfo Info(params AreaEffect[] effects) =>
        new(AreaTestData.MakeRaw(2), effects[0], effects, CorrectionState.None, [], [], []);

    private static List<FigureStroke> Outlines(AreaFigure figure) =>
        figure.Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Outline).ToList();

    private sealed class BoundsCanvas : IFigureCanvas
    {
        public Vector2 Min { get; private set; } = new(float.MaxValue);

        public Vector2 Max { get; private set; } = new(float.MinValue);

        public float MaxAlpha { get; private set; }

        public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color) => Add(points, color);

        public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness) => Add(points, color);

        private void Add(ReadOnlySpan<Vector2> points, Vector4 color)
        {
            foreach (var p in points)
            {
                Min = Vector2.Min(Min, p);
                Max = Vector2.Max(Max, p);
            }

            MaxAlpha = MathF.Max(MaxAlpha, color.W);
        }
    }
}

public class FigurePlacerTests
{
    // ActionDetail.uld(2026.11.25)の配置。文字の矩形の幅と高さは想定値。
    private static readonly TooltipRect Icon = new(15, 11, 59, 59);
    private static readonly TooltipRect Category = new(64, 42, 130, 54);
    private static readonly TooltipRect RangeLabel = new(230, 42, 256, 54);
    private static readonly TooltipRect RangeValue = new(256, 42, 276, 54);
    private static readonly TooltipRect RadiusLabel = new(312, 42, 338, 54);
    private static readonly TooltipRect RadiusValue = new(338, 42, 358, 54);
    private static readonly TooltipRect Cast = new(14, 60, 128, 105);
    private static readonly TooltipRect Recast = new(130, 60, 244, 105);
    private static readonly TooltipRect Cost = new(246, 60, 360, 105);
    private static readonly TooltipRect Separator = new(15, 106, 361, 110);

    private static List<TooltipRect> Layout(float nameWidth, bool cost = false, int nameLines = 1)
    {
        List<TooltipRect> rects =
        [
            Icon, new(64, 27 - (8 * nameLines), 64 + nameWidth, 27 + (8 * nameLines)),
            Category, RangeLabel, RangeValue, RadiusLabel, RadiusValue, Cast, Recast, Separator,
        ];
        if (cost)
        {
            rects.Add(Cost);
        }

        return rects;
    }

    [Fact]
    public void ShortName_UsesTheTopRight()
    {
        var place = FigurePlacer.Place(376, 180, Layout(100))!.Value;
        Assert.Equal(FigureSlot.Header, place.Slot);
        Assert.True(place.Size >= 28);
        Assert.Equal(361, place.Left + place.Size);
    }

    [Fact]
    public void LongName_MovesToTheEmptyCostColumn()
    {
        var place = FigurePlacer.Place(376, 180, Layout(300))!.Value;
        Assert.Equal(FigureSlot.CostColumn, place.Slot);
    }

    [Fact]
    public void LongNameWithCost_IsHidden() => Assert.Null(FigurePlacer.Place(376, 180, Layout(300, cost: true)));

    [Fact]
    public void NeverOverlapsAnything()
    {
        for (var name = 0; name <= 306; name += 3)
        {
            foreach (var cost in new[] { false, true })
            {
                foreach (var lines in new[] { 1, 2 })
                {
                    foreach (var width in new[] { 300f, 376f, 460f })
                    {
                        var layout = Layout(name, cost, lines);
                        if (FigurePlacer.Place(width, 180, layout) is { } p)
                        {
                            var rect = new TooltipRect(p.Left, p.Top, p.Left + p.Size, p.Top + p.Size);
                            Assert.DoesNotContain(layout, o => o.Overlaps(rect));
                            Assert.InRange(p.Size, FigurePlacer.MinSize, FigurePlacer.MaxSize);
                            Assert.True(rect.Left >= 0 && rect.Right <= width && rect.Bottom <= 180);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void TooSmallTooltip_IsHidden()
    {
        Assert.Null(FigurePlacer.Place(376, 36, []));
        Assert.Null(FigurePlacer.Place(30, 180, []));
    }
}
