// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Previews;
using ActionLens.Core.Ranges;

namespace ActionLens.Core.Tests;

public class PreviewTests
{
    private static readonly PreviewScene Scene = new(new(0, 10), new(-6, 5), new(7, 5));

    /// <summary>tools/ActionEffectReport が Lv100 の説明文から出力した、全アクションの効果。</summary>
    private static readonly IReadOnlyDictionary<uint, ActionEffects> Effects = JsonDocument
        .Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "action_effects_2026.11.25.json")))
        .RootElement.GetProperty("actions").EnumerateArray().ToDictionary(
            e => e.GetProperty("id").GetUInt32(),
            e => new ActionEffects(
                [], e.GetProperty("ranges").Deserialize<List<RangeEffect>>(ActionDiagnostics.JsonOptions)!,
                e.GetProperty("followUp").Deserialize<FollowUpEffects>(ActionDiagnostics.JsonOptions), null, []));

    private static ActionPreview Build(uint id, uint job = 24, int level = 100, PreviewScene? scene = null)
    {
        var area = AreaTestData.Resolve(id, level);
        return ActionPreviewBuilder.Build(area, Effects[id], PreviewRange.Of(area.Raw, job), scene ?? Scene);
    }

    private static ActionPreview Build(AreaEffect effect, sbyte range = 25)
    {
        var area = AreaTestData.Resolve(16535);
        area = area with { Effects = [effect], Raw = area.Raw with { Range = range } };
        return ActionPreviewBuilder.Build(area, null, PreviewRange.Of(area.Raw, 24), Scene);
    }

    private static Recorder Paint(ActionPreview preview, IReadOnlySet<int>? hidden = null, bool showRange = true, float? span = null, Vector2? size = null)
    {
        var canvas = new Recorder();
        PreviewPainter.Paint(
            preview, PreviewText.Labels(preview, ResxLocalizer.Japanese),
            PreviewViewport.Fit(preview, new(100, 50), size ?? new(400, 300), span, showRange), canvas, hidden, showRange);
        return canvas;
    }

    /// <summary>描画の命令を記録し、ImGui で描けない値を見つける。</summary>
    private sealed class Recorder : IPreviewCanvas
    {
        public List<(Vector2[] Points, Vector4 Color)> Fills { get; } = [];

        public List<(Vector2[] Points, bool Closed, Vector4 Color, float Thickness)> Lines { get; } = [];

        public List<(Vector2 Position, string Text)> Texts { get; } = [];

        public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color)
        {
            var p = points.ToArray();
            Assert.True(p.Length >= 3);
            Assert.All(p, x => Assert.True(float.IsFinite(x.X) && float.IsFinite(x.Y)));

            // ImGui の塗りつぶしは、画面上で右回りの凸多角形が前提。
            for (var i = 0; i < p.Length; i++)
            {
                Vector2 a = p[(i + 1) % p.Length] - p[i], b = p[(i + 2) % p.Length] - p[(i + 1) % p.Length];
                Assert.True((a.X * b.Y) - (a.Y * b.X) >= -0.05f);
            }

            Fills.Add((p, color));
        }

        public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness)
        {
            Assert.True(points.Length >= 2 && thickness > 0);
            foreach (var p in points)
            {
                Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y));
            }

            Lines.Add((points.ToArray(), closed, color, thickness));
        }

        public void Text(Vector2 position, string text, Vector4 color) => Texts.Add((position, text));

        /// <summary>全角 14、半角 7.5 ピクセルとする概算。</summary>
        public Vector2 Measure(string text) => new(text.Sum(c => c < 0x80 ? 7.5f : 14), 17);
    }

    // ---- 寸法と座標 ----

    [Fact]
    public void Ground_HeadingIsClockwiseFromFront()
    {
        var right = GroundPoint.Origin.Move(MathF.PI / 2, 3);
        Assert.Equal(3, right.X, 0.001);
        Assert.Equal(0, right.Y, 0.001);
        Assert.Equal(MathF.PI / 2, GroundPoint.Origin.HeadingTo(right)!.Value, 0.001);
        Assert.Null(right.HeadingTo(right));
    }

    [Fact]
    public void Shapes_HaveOutlinesInMeters_OnlyWhenEveryDimensionIsKnown()
    {
        Assert.All(new GroundCircle(new(1, 2), 5).Outline()!, p => Assert.Equal(5, p.DistanceTo(new(1, 2)), 0.001));

        var ring = new GroundRing(default, 8, 20);
        Assert.All(ring.Outline()!, p => Assert.Equal(20, p.DistanceTo(default), 0.001));
        Assert.All(ring.InnerOutline()!, p => Assert.Equal(8, p.DistanceTo(default), 0.001));

        var strip = new GroundStrip(default, 0, 10, 4).Outline()!;
        Assert.Equal(4, strip[1].DistanceTo(strip[2]), 0.001);
        Assert.Equal(10, strip[0].DistanceTo(strip[1]), 0.001);

        var sector = new GroundSector(default, 0, 12, 90).Outline()!;
        Assert.Equal(-MathF.PI / 4, GroundPoint.Origin.HeadingTo(sector[1])!.Value, 0.001);
        Assert.Equal(MathF.PI / 4, GroundPoint.Origin.HeadingTo(sector[^1])!.Value, 0.001);

        Assert.Null(new GroundCircle(default, null).Outline());
        Assert.Null(new GroundRing(default, null, 20).Outline());
        Assert.Null(new GroundRing(default, 8, null).InnerOutline());
        Assert.Null(new GroundStrip(default, 0, 10, null).Outline());
        Assert.Null(new GroundSector(default, 0, 12, null).Outline());
    }

    // ---- 発生位置と形状 ----

    [Theory]
    [InlineData(25860, typeof(GroundCircle), PreviewAnchor.Self, PreviewAccuracy.ToScale)] // ホーリガ
    [InlineData(16535, typeof(GroundCircle), PreviewAnchor.Target, PreviewAccuracy.ToScale)] // ハート・オブ・ミゼリ
    [InlineData(3569, typeof(GroundCircle), PreviewAnchor.Ground, PreviewAccuracy.ToScale)] // アサイラム
    [InlineData(25862, typeof(GroundCircle), PreviewAnchor.Ground, PreviewAccuracy.ToScale)] // リタージー・オブ・ベル(指定した位置に置く)
    [InlineData(8324, typeof(GroundCircle), PreviewAnchor.Object, PreviewAccuracy.ToScale)] // ステラデトネーション
    [InlineData(25805, typeof(GroundSector), PreviewAnchor.Object, PreviewAccuracy.Partial)] // サモン・イフリート
    [InlineData(7418, typeof(GroundSector), PreviewAnchor.Self, PreviewAccuracy.Partial)] // フレイムスロアー
    [InlineData(86, typeof(GroundStrip), PreviewAnchor.Self, PreviewAccuracy.Unverified)] // ドゥームスパイク
    [InlineData(34581, typeof(GroundStrip), PreviewAnchor.Self, PreviewAccuracy.Partial)] // アポカリュプシス
    [InlineData(11420, typeof(GroundRing), PreviewAnchor.Self, PreviewAccuracy.ToScale)] // 雷電の咆哮
    [InlineData(2270, typeof(GroundCircle), PreviewAnchor.Self, PreviewAccuracy.Unverified)] // 土遁の術
    [InlineData(9, null, PreviewAnchor.Target, PreviewAccuracy.SingleTarget)] // ファストブレード
    [InlineData(24403, null, PreviewAnchor.None, PreviewAccuracy.NotDrawn)] // リターン
    public void RepresentativeActions(uint id, Type? shape, PreviewAnchor anchor, PreviewAccuracy accuracy)
    {
        var region = Assert.Single(Build(id).Regions);
        Assert.Equal(shape, region.Shape?.GetType());
        Assert.Equal((anchor, accuracy), (region.Anchor, region.Accuracy));
        if (region.Shape != null)
        {
            Assert.Equal(Scene.At(anchor), region.Shape.Origin);
        }
    }

    [Fact]
    public void Dimensions_ComeFromTheAreaResult_AndUnknownOnesStayUnknown()
    {
        foreach (var id in AreaTestData.Dataset.Keys)
        {
            foreach (var region in Build(id).Regions)
            {
                var area = region.Area;
                switch (region.Shape)
                {
                    case GroundCircle c: Assert.Equal(area.Radius, c.Radius); break;
                    case GroundRing r: Assert.Equal((area.InnerRadius, area.OuterRadius), (r.InnerRadius, r.OuterRadius)); break;
                    case GroundSector s: Assert.Equal((area.Radius, area.ConeAngle), (s.Radius, s.AngleDegrees)); break;
                    case GroundStrip s: Assert.Equal((area.Length, area.Width), (s.Length, s.Width)); break;
                }

                // 輪郭を実寸で求められるのは、寸法がすべて分かるときだけ。
                Assert.Equal(region.Accuracy is PreviewAccuracy.ToScale or PreviewAccuracy.Unverified, region.Shape?.Outline() != null);
                Assert.Equal(region.Accuracy == PreviewAccuracy.ToScale, region.Shape != null && area.MissingFields.Count + area.UnverifiedFields.Count == 0);
            }
        }
    }

    [Fact]
    public void Heading_FollowsTheTarget_TheFront_OrTheBack()
    {
        var scene = Scene with { Target = new(10, 0) };
        Assert.Equal(MathF.PI / 2, ((GroundStrip)Build(86, scene: scene).Regions[0].Shape!).Heading, 0.001);
        Assert.Equal(0, ((GroundSector)Build(7418, scene: scene).Regions[0].Shape!).Heading);

        var pet = Build(25805, scene: scene).Regions[0];
        Assert.True(pet.IsHeadingAssumed);
        Assert.Equal(scene.Object.HeadingTo(scene.Target)!.Value, ((GroundSector)pet.Shape!).Heading, 0.001);

        var back = Build(new AreaEffect { Shape = AreaShape.Cone, Origin = EffectOrigin.SelfBack, Radius = 8, ConeAngle = 90 });
        Assert.Equal(MathF.PI, ((GroundSector)back.Regions[0].Shape!).Heading, 0.001);

        // 自分と対象が重なっても、向きを決められる。
        Assert.Equal(0, ((GroundStrip)Build(86, scene: Scene with { Target = default }).Regions[0].Shape!).Heading);
    }

    [Fact]
    public void SeveralRanges_KeepTheirOwnEffects()
    {
        var pneuma = Build(24318, 40);
        Assert.Equal([typeof(GroundStrip), typeof(GroundCircle)], pneuma.Regions.Select(r => r.Shape!.GetType()));
        Assert.Equal([EffectCategory.Attack, EffectCategory.Recovery], pneuma.Regions.Select(r => r.Effect!.Categories[0]));

        var waltz = Build(16015, 38);
        Assert.Equal([PreviewAnchor.Self, PreviewAnchor.LinkedAlly], waltz.Regions.Select(r => r.Anchor));

        var temperance = Build(16536);
        Assert.Contains(temperance.Regions, r => r.Accuracy == PreviewAccuracy.SingleTarget);
        Assert.Contains(temperance.Regions, r => r.Shape is GroundCircle { Radius: 50 });
    }

    // ---- 射程 ----

    [Theory]
    [InlineData(9u, 19u, 3f)] // ファストブレード
    [InlineData(97u, 23u, 25f)] // ヘヴィショット
    [InlineData(25862u, 24u, 30f)]
    [InlineData(25860u, 24u, 0f)]
    public void Range_ComesFromTheSheet_OrTheWeaponOfTheJob(uint id, uint job, float expected) =>
        Assert.Equal(expected, Build(id, job).Range.Meters);

    /// <summary>主武器で決まる射程が、tools/ActionRangeReport の、武器のデータから求めた結果と、全アクション・全ジョブで合う。</summary>
    [Fact]
    public void WeaponRange_MatchesTheWeaponData()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "action_ranges_2026.11.25.json")));
        var ranges = document.RootElement.GetProperty("actions").EnumerateArray().Where(e => e.GetProperty("rawRange").GetInt32() == -1).ToList();
        Assert.Equal(194, ranges.Count);
        foreach (var action in ranges)
        {
            Assert.All(action.GetProperty("jobs").EnumerateArray(), job => Assert.Equal(
                action.GetProperty("expectedRange").GetInt32(), PreviewRange.Of(AreaTestData.MakeRaw(1, -1), job.GetUInt32()).Meters));
        }
    }

    [Fact]
    public void OutOfRange_IsReported_OnlyWhenATargetIsUsed()
    {
        Assert.False(Build(16535).IsOutOfRange);
        Assert.True(Build(16535, scene: Scene with { Target = new(0, 26) }).IsOutOfRange);
        Assert.False(Build(25860, scene: Scene with { Target = new(0, 26) }).IsOutOfRange);
        Assert.True(PreviewScene.Default(3).Target.DistanceTo(default) <= 3);
    }

    // ---- レベルとアクションの切り替え ----

    [Fact]
    public void LevelSync_ChangesTheRegion()
    {
        Assert.Equal(PreviewAccuracy.SingleTarget, Build(25806, 27, 49).Regions[0].Accuracy); // サモン・タイタン
        Assert.Equal(5, ((GroundCircle)Build(25806, 27).Regions[0].Shape!).Radius);
    }

    [Fact]
    public void SwitchingActions_LeavesNothingFromThePreviousOne()
    {
        var before = Paint(Build(25860));
        Paint(Build(24318, 40));
        var after = Paint(Build(25860));
        Assert.Equal(before.Texts, after.Texts);
        Assert.Equal(before.Lines.Select(l => (l.Color, l.Points.Length, l.Points[0])), after.Lines.Select(l => (l.Color, l.Points.Length, l.Points[0])));
    }

    // ---- 全アクション ----

    /// <summary>全戦闘ジョブの全アクションを、レベルと大きさを変えて生成し、両方の言語の文章を作り、描く。</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(70)]
    [InlineData(90)]
    [InlineData(100)]
    public void EveryActionOfEveryJob_CanBePreviewed(int level)
    {
        var jobs = new HashSet<uint>();
        foreach (var (id, entry) in AreaTestData.Dataset)
        {
            foreach (var job in entry.GetProperty("jobs").EnumerateArray().Select(j => j.GetUInt32()))
            {
                jobs.Add(job);
            }

            var preview = Build(id, entry.GetProperty("jobs")[0].GetUInt32(), level);
            Assert.Equal(preview.Area.Effects.Count, preview.Regions.Count);
            Assert.NotNull(preview.Range.Meters);
            foreach (var loc in new[] { ResxLocalizer.Japanese, ResxLocalizer.English })
            {
                for (var i = 0; i < preview.Regions.Count; i++)
                {
                    var text = PreviewText.Region(preview, i, loc);
                    Assert.All([text.Title, text.Effects, text.Accuracy], t => Assert.True(t.Length > 0 && !t.Contains('{')));
                }

                Assert.DoesNotContain("{", string.Concat(PreviewText.Notes(preview, loc)) + PreviewText.Range(preview, loc) + PreviewText.Distance(preview, loc), StringComparison.Ordinal);
            }

            var view = PreviewViewport.Fit(preview, new(100, 50), new(400, 300));
            Assert.All(preview.Regions.Where(r => r.Shape != null).SelectMany(r => new[] { r.Shape!.Bounds.Min, r.Shape.Bounds.Max }).Concat(preview.Anchors.Select(preview.Scene.At)), p =>
            {
                var at = view.ToScreen(p);
                Assert.True(at.X is >= 100 and <= 500 && at.Y is >= 50 and <= 350, $"{id}: {at}");
            });

            var canvas = Paint(preview);
            Assert.Equal(
                preview.Regions.Count(r => r.Accuracy != PreviewAccuracy.NotDrawn),
                canvas.Texts.Count(t => PreviewText.Labels(preview, ResxLocalizer.Japanese).Regions.Contains(t.Text)));
        }

        // 戦闘クラス・ジョブは 32 種類。
        Assert.Equal(32, jobs.Count);
    }

    // ---- 縮尺 ----

    /// <summary>縦も横も、どの技も、同じ縮尺で描く。</summary>
    [Fact]
    public void FixedSpan_UsesTheSameScaleForEveryAction()
    {
        float Width(uint id, uint job)
        {
            var category = EffectPalette.Color(Build(id, job).Regions[0].Effect!.Categories[0]);
            var points = Paint(Build(id, job), span: 40).Lines.Single(l => l.Closed && l.Color == category).Points;
            Assert.Equal(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y), 0.01);
            return points.Max(p => p.X) - points.Min(p => p.X);
        }

        // 短い辺 300 ピクセルに 40m。
        Assert.Equal(2 * 8 * 7.5f, Width(25860, 24), 0.01);
        Assert.Equal(2 * 5 * 7.5f, Width(16535, 24), 0.01);
    }

    [Fact]
    public void Viewport_RoundTrips()
    {
        var view = PreviewViewport.Fit(Build(24318, 40), new(100, 50), new(400, 300));
        var at = view.ToGround(view.ToScreen(new(3, -7)));
        Assert.Equal(3, at.X, 0.001);
        Assert.Equal(-7, at.Y, 0.001);
        Assert.Contains(view.Span, PreviewViewport.Spans);
    }

    [Fact]
    public void Grid_IsLabeledInMeters()
    {
        var texts = Paint(Build(25860), span: 20).Texts.Select(t => t.Text).ToList();
        Assert.Contains("0m", texts);
        Assert.Contains("4m", texts);
        Assert.DoesNotContain("3m", texts);
    }

    /// <summary>設定値は短い辺(画面では縦)の長さ。横には、同じ縮尺でより長い距離が入る。</summary>
    [Fact]
    public void Span_IsTheHeight_AndTheWidthShowsMore()
    {
        var view = PreviewViewport.Fit(Build(25860), default, new(600, 400), 40);
        Assert.Equal(new(60, 40), view.Meters);
        Assert.Equal("表示中: 横 約60m × 縦 40m。目盛りは5mごと（縦横同じ縮尺）", PreviewText.Extent(view, ResxLocalizer.Japanese));
    }

    // ---- ドラッグ ----

    /// <summary>
    /// 印の端をつかみ、図の外まで動かす。途中で図の大きさが変わり、範囲がはみ出しても、縮尺と中心は変わらず、
    /// 印はつかんだ位置のずれを保ってカーソルに付いていく。
    /// </summary>
    [Theory]
    [InlineData(16535, PreviewAnchor.Target, null)] // ハート・オブ・ミゼリ
    [InlineData(16535, PreviewAnchor.Target, 40f)]
    [InlineData(25862, PreviewAnchor.Ground, null)] // リタージー・オブ・ベル
    [InlineData(8324, PreviewAnchor.Object, null)] // ステラデトネーション
    [InlineData(16015, PreviewAnchor.LinkedAlly, null)] // 癒やしのワルツ
    public void Drag_KeepsTheMarkerUnderTheCursor(uint id, PreviewAnchor anchor, float? span)
    {
        Vector2 origin = new(100, 50), size = new(600, 400);
        var navigator = new PreviewNavigator();
        var preview = Build(id);
        var start = navigator.View(preview, origin, size, span, true);
        var marker = start.ToScreen(preview.Scene.At(anchor));
        var offset = new Vector2(5, -4);
        navigator.Press(preview, marker + offset, 16);
        Assert.Equal(anchor, navigator.Dragging);

        // 押しただけでは動かない。
        Assert.Equal(preview.Scene, navigator.Move(preview.Scene, marker + offset));

        for (var i = 1; i <= 60; i++)
        {
            var mouse = marker + offset + (new Vector2(7, -9) * i);
            var view = navigator.View(preview, origin, size - new Vector2(i % 2 * 18, i % 3), span, true);
            Assert.Equal(start, view);
            preview = Build(id, scene: navigator.Move(preview.Scene, mouse));
            var expected = Vector2.Clamp(mouse - offset, origin, origin + size);
            Assert.True(Vector2.Distance(expected, view.ToScreen(preview.Scene.At(anchor))) < 0.01f);
        }
    }

    /// <summary>離した後は、内容が収まっていれば縮尺を変えない。はみ出したときだけ、すべて入る縮尺にする。固定した縮尺は変えない。</summary>
    [Fact]
    public void Release_RefitsOnlyWhenSomethingNoLongerFits()
    {
        Vector2 size = new(600, 400);
        ActionPreview Drag(PreviewNavigator navigator, Vector2 delta, float? span)
        {
            var preview = Build(16535);
            var view = navigator.View(preview, default, size, span, true);
            var at = view.ToScreen(preview.Scene.Target);
            navigator.Press(preview, at, 16);
            preview = Build(16535, scene: navigator.Move(preview.Scene, at + delta));
            navigator.Release();
            return preview;
        }

        var near = new PreviewNavigator();
        var preview = Drag(near, new(40, 60), null);
        var held = near.Current;
        Assert.Equal(held, near.View(preview, default, size, null, true));

        var far = new PreviewNavigator();
        preview = Drag(far, new(290, 0), null);
        held = far.Current;
        Assert.False(held!.Contains(preview));
        Assert.NotEqual(held, far.View(preview, default, size, null, true));
        Assert.True(far.Current!.Contains(preview));

        var fixedSpan = new PreviewNavigator();
        preview = Drag(fixedSpan, new(290, 0), 60);
        held = fixedSpan.Current;
        Assert.Equal(held, fixedSpan.View(preview, default, size, 60, true));

        // 縮尺の設定を変えたときと、技を変えたときは決め直す。
        Assert.Equal(20, fixedSpan.View(preview, default, size, 20, true).Span);
        fixedSpan.Reset();
        Assert.Equal(PreviewViewport.Fit(preview, default, size), fixedSpan.View(preview, default, size, null, true));
    }

    [Fact]
    public void Press_AwayFromMarkers_DragsNothing()
    {
        var navigator = new PreviewNavigator();
        var preview = Build(16535);
        var view = navigator.View(preview, default, new(600, 400), null, true);
        navigator.Press(preview, view.ToScreen(GroundPoint.Origin), 16); // 自分は動かせない
        Assert.Equal(PreviewAnchor.None, navigator.Dragging);
        Assert.Equal(preview.Scene, navigator.Move(preview.Scene, new(1, 1)));
    }

    // ---- 不明・未検証の描き分け ----

    /// <summary>塗りつぶすのは、寸法がすべてある範囲だけ。仮の形は塗らず、実線の輪郭も使わない。</summary>
    [Theory]
    [InlineData(25860, 1, true)] // ホーリガ
    [InlineData(2270, 1, false)] // 土遁の術(未検証)
    [InlineData(7418, 0, false)] // フレイムスロアー(開き角が不明)
    [InlineData(34581, 0, false)] // アポカリュプシス(全幅が不明)
    [InlineData(25805, 0, false)] // サモン・イフリート
    public void UnknownDimensions_AreNeitherFilledNorSolid(uint id, int fills, bool solid)
    {
        var preview = Build(id, 31);
        var color = EffectPalette.Color(preview.Regions[0].Effect!.Categories[0]);
        var canvas = Paint(preview);
        bool Same(Vector4 c) => (c.X, c.Y, c.Z) == (color.X, color.Y, color.Z);
        Assert.Equal(fills, canvas.Fills.Count(f => Same(f.Color)));
        Assert.Equal(solid, canvas.Lines.Any(l => l.Closed && Same(l.Color)));
    }

    [Fact]
    public void UnknownDonutAndCircle_AreDrawnWithoutAFill()
    {
        foreach (var effect in new[]
        {
            new AreaEffect { Shape = AreaShape.Donut, Origin = EffectOrigin.Self, OuterRadius = 20 },
            new AreaEffect { Shape = AreaShape.Donut, Origin = EffectOrigin.Self },
            new AreaEffect { Shape = AreaShape.Circle, Origin = EffectOrigin.Target },
            new AreaEffect { Shape = AreaShape.Rectangle, Origin = EffectOrigin.SelfTowardTarget, Width = 4 },
            new AreaEffect { Shape = AreaShape.Cone, Origin = EffectOrigin.SelfFront, ConeAngle = 90 },
        })
        {
            var preview = Build(effect);
            Assert.Equal(PreviewAccuracy.Partial, preview.Regions[0].Accuracy);
            var color = EffectPalette.Color(EffectCategory.Unknown);
            var canvas = Paint(preview);
            Assert.DoesNotContain(canvas.Fills, f => (f.Color.X, f.Color.Y, f.Color.Z) == (color.X, color.Y, color.Z));

            // 外側半径だけが分かるドーナツは、外側の輪郭だけが確か。
            Assert.Equal(effect.OuterRadius != null, canvas.Lines.Any(l => l.Closed && l.Color == color));
        }
    }

    [Fact]
    public void WideCone_IsFilledInConvexParts()
    {
        var preview = Build(new AreaEffect { Shape = AreaShape.Cone, Origin = EffectOrigin.SelfFront, Radius = 10, ConeAngle = 270 });
        Assert.Equal(PreviewAccuracy.ToScale, preview.Regions[0].Accuracy);
        var color = EffectPalette.Color(EffectCategory.Unknown);
        Assert.Equal(3, Paint(preview).Fills.Count(f => f.Color.X == color.X && f.Color.W < 0.5f));
    }

    // ---- 文字の配置 ----

    /// <summary>
    /// 範囲と射程の文字が、位置の印やほかの文字と重ならない。全アクションを、対象の位置、図の大きさ(下は最小の大きさ)、言語を変えて調べる。
    /// </summary>
    [Theory]
    [InlineData("Strings.ja.resx", 640, 420)]
    [InlineData("Strings.ja.resx", 330, 238)]
    [InlineData("Strings.resx", 640, 420)]
    [InlineData("Strings.resx", 330, 238)]
    public void Labels_DoNotCoverMarkersOrOtherLabels(string file, float width, float height)
    {
        var loc = new ResxLocalizer(file);
        PreviewScene[] scenes =
        [
            Scene, Scene with { Target = new(0, 2) }, Scene with { Target = new(9, -6) }, Scene with { Target = new(-20, 20) },
            new(new(1, 1), new(2, 3), new(-2, 2)),
        ];
        var problems = new List<string>();
        foreach (var (id, entry) in AreaTestData.Dataset)
        {
            foreach (var scene in scenes)
            {
                var preview = Build(id, entry.GetProperty("jobs")[0].GetUInt32(), scene: scene);
                var labels = PreviewText.Labels(preview, loc);
                var view = PreviewViewport.Fit(preview, new(100, 50), new(width, height));
                var canvas = new Recorder();
                PreviewPainter.Paint(preview, labels, view, canvas);
                var texts = canvas.Texts.TakeLast(preview.Regions.Count(r => r.Accuracy != PreviewAccuracy.NotDrawn) + (preview.Range.Meters > 0 ? 1 : 0))
                    .Where(t => labels.Regions.Contains(t.Text) || t.Text == labels.Range)
                    .Select(t => (t.Text, Min: t.Position, Max: t.Position + canvas.Measure(t.Text))).ToList();
                var marks = preview.Anchors.Select(preview.Scene.At).Append(GroundPoint.Origin).Select(view.ToScreen)
                    .Select(m => (Text: "印", Min: m - new Vector2(8), Max: m + new Vector2(8))).ToList();
                for (var i = 0; i < texts.Count; i++)
                {
                    problems.AddRange(marks.Concat(texts.Take(i))
                        .Where(o => o.Min.X < texts[i].Max.X && o.Max.X > texts[i].Min.X && o.Min.Y < texts[i].Max.Y && o.Max.Y > texts[i].Min.Y)
                        .Select(o => $"{id} 対象{scene.Target}: {texts[i].Text} と {o.Text}"));
                }
            }
        }

        Assert.True(problems.Count == 0, $"{problems.Count} 件\n{string.Join('\n', problems.Take(12))}");
    }

    // ---- 射程と範囲の表示の切り替え ----

    [Fact]
    public void RangeCircle_IsDotted_AndCanBeHidden()
    {
        var preview = Build(16535);
        Assert.Contains(Paint(preview).Texts, t => t.Text == "射程25m");
        Assert.DoesNotContain(Paint(preview, showRange: false).Texts, t => t.Text == "射程25m");

        // 射程の円は塗らず、閉じた実線にもしない。閉じた線は、効果範囲の1つだけ。
        Assert.Single(Paint(preview).Lines, l => l.Closed && l.Points.Length > 40);
        Assert.DoesNotContain(Paint(Build(25860)).Texts, t => t.Text.StartsWith("射程", StringComparison.Ordinal));
    }

    [Fact]
    public void HiddenRegions_AreNotDrawn()
    {
        var preview = Build(3613, 33);
        var labels = PreviewText.Labels(preview, ResxLocalizer.Japanese).Regions;
        var texts = Paint(preview, new HashSet<int> { 0 }).Texts.Select(t => t.Text).ToList();
        Assert.DoesNotContain(labels[0], texts);
        Assert.Contains(labels[1], texts);
    }

    // ---- 文章 ----

    [Fact]
    public void Text_SeparatesRangeFromArea_AndNamesUnknownDimensions()
    {
        var loc = ResxLocalizer.Japanese;
        var preview = Build(24318, 40);
        Assert.StartsWith("射程: 25m", PreviewText.Range(preview, loc));
        Assert.Equal("範囲1: 対象方向への長方形・長さ25m・全幅4m(未検証)", PreviewText.Region(preview, 0, loc).Title);
        Assert.Equal("回復・維持支援(味方)", PreviewText.Region(preview, 1, loc).Effects);
        Assert.Contains("全幅", PreviewText.Region(preview, 0, loc).Accuracy);
        Assert.Contains("扇の開き角", PreviewText.Region(Build(7418, 31), 0, loc).Accuracy);
        Assert.Contains(PreviewText.Notes(preview, loc), n => n.Contains("ヒットボックス"));
        Assert.Contains(PreviewText.Notes(Build(24403, 40), loc), n => n.Contains("移動先"));
        Assert.EndsWith("射程の外", PreviewText.Distance(Build(16535, scene: Scene with { Target = new(0, 26) }), loc));
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.ja.resx")]
    public void RequiredKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        string[] window =
        [
            .. new[]
            {
                "Title", "Job", "Level", "Search", "Scale", "ScaleAuto", "ShowRange", "Follow", "FollowHelp", "Reset", "DragHint", "ScaleHelp", "Selected", "SelectedNotListed", "SelectedFiltered", "Legend", "Select", "NoMatch",
                "Failed", "Regions", "Notes", "Sources",
            }.Select(k => $"Preview.{k}"),
            "Config.OpenPreview", "Config.OpenPreviewShort", "Config.Command.Preview",
        ];
        Assert.All(PreviewText.RequiredKeys.Concat(window), key => Assert.NotEmpty(loc.Get(key)));
    }
}
