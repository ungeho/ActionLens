// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;
using Xunit.Abstractions;

namespace ActionLens.Core.Tests;

public class WorldPreviewTests(ITestOutputHelper output)
{
    private static readonly PreviewScene Scene = new(new(0, 10), new(-6, 5), new(7, 5));
    private static readonly Vector2 Origin = new(100, 50);
    private static readonly Vector2 Size = new(1920, 1080);
    private static readonly WorldPose South = new(new(10, 5, -20), 0);

    private static readonly IReadOnlyDictionary<uint, ActionEffects> Effects = JsonDocument
        .Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "action_effects_2026.11.25.json")))
        .RootElement.GetProperty("actions").EnumerateArray().ToDictionary(
            e => e.GetProperty("id").GetUInt32(),
            e => new ActionEffects(
                [], e.GetProperty("ranges").Deserialize<List<RangeEffect>>(ActionDiagnostics.JsonOptions)!,
                e.GetProperty("followUp").Deserialize<FollowUpEffects>(ActionDiagnostics.JsonOptions), null, []));

    private static ActionPreview Preview(uint id, PreviewScene? scene = null, int level = 100, uint job = 24)
    {
        var area = AreaTestData.Resolve(id, level);
        return ActionPreviewBuilder.Build(area, Effects[id], PreviewRange.Of(area.Raw, job), scene ?? Scene);
    }

    private static ActionPreview Preview(AreaEffect effect)
    {
        var area = AreaTestData.Resolve(16535);
        return ActionPreviewBuilder.Build(area with { Effects = [effect] }, null, PreviewRange.Of(area.Raw, 24), Scene);
    }

    private static WorldFigure Figure(ActionPreview preview, IReadOnlySet<int>? hidden = null, bool showRange = true) =>
        WorldFigure.Build(preview, PreviewText.World(preview, ResxLocalizer.Japanese), hidden, showRange);

    private static string RegionLabel(WorldFigure figure) => figure.Labels.First(l => !l.Text.StartsWith("仮の", StringComparison.Ordinal)).Text;

    /// <summary>自分の後ろ上から見下ろす、ゲームに近いカメラ。</summary>
    private static WorldProjection Camera(WorldPose pose, float distance = 12, float height = 8, float yaw = 0, Vector3? lookAt = null)
    {
        var heading = pose.Rotation + yaw;
        var eye = pose.Position + new Vector3(-MathF.Sin(heading) * distance, height, -MathF.Cos(heading) * distance);
        return new(View(eye, lookAt ?? pose.Position), Origin, Size);
    }

    private static Matrix4x4 View(Vector3 eye, Vector3 target) =>
        Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(0.78f, Size.X / Size.Y, 0.1f, 10000);

    private sealed class Recorder : IWorldCanvas
    {
        public List<(Vector2[] Points, Vector4 Color)> Fills { get; } = [];

        public List<Vector2[]> Patches { get; } = [];

        public List<(Vector2[] Points, bool Closed)> Lines { get; } = [];

        public List<(Vector2 Position, string Text)> Texts { get; } = [];

        public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color)
        {
            Check(points);
            Fills.Add((points.ToArray(), color));
        }

        public void FillPatch(ReadOnlySpan<Vector2> points, Vector4 color)
        {
            Check(points);
            Patches.Add(points.ToArray());
        }

        public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness)
        {
            Assert.True(points.Length >= 2 && thickness > 0);
            Bounded(points);
            Lines.Add((points.ToArray(), closed));
        }

        public void Text(Vector2 position, string text, Vector4 color) => Texts.Add((position, text));

        public Vector2 Measure(string text) => new(text.Sum(c => c < 0x80 ? 7.5f : 14), 17);

        /// <summary>ImGui の塗りつぶしは、画面上で右回りが前提。</summary>
        private static void Check(ReadOnlySpan<Vector2> points)
        {
            Assert.True(points.Length >= 3);
            Bounded(points);
            Assert.True(Area(points) > 0);
        }

        /// <summary>画面から大きく外れた値を渡さない。</summary>
        private static void Bounded(ReadOnlySpan<Vector2> points)
        {
            foreach (var p in points)
            {
                Assert.True(p.X >= Origin.X - (Size.X * 0.13f) - 20 && p.X <= Origin.X + (Size.X * 1.13f) + 20, $"X = {p.X}");
                Assert.True(p.Y >= Origin.Y - (Size.Y * 0.13f) - 20 && p.Y <= Origin.Y + (Size.Y * 1.13f) + 20, $"Y = {p.Y}");
            }
        }
    }

    /// <summary>何も確保しない描画先。</summary>
    private sealed class NullCanvas : IWorldCanvas
    {
        public int Calls { get; private set; }

        public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color) => Calls++;

        public void FillPatch(ReadOnlySpan<Vector2> points, Vector4 color) => Calls++;

        public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness) => Calls++;

        public void Text(Vector2 position, string text, Vector4 color) => Calls++;

        public Vector2 Measure(string text) => new(text.Length * 10, 17);
    }

    private static float Area(ReadOnlySpan<Vector2> points)
    {
        var sum = 0f;
        for (var i = 2; i < points.Length; i++)
        {
            Vector2 a = points[i - 1] - points[0], b = points[i] - points[0];
            sum += (a.X * b.Y) - (a.Y * b.X);
        }

        return sum / 2;
    }

    private static bool Inside(Vector2[] polygon, Vector2 p) => Enumerable.Range(0, polygon.Length).All(i =>
    {
        Vector2 a = polygon[(i + 1) % polygon.Length] - polygon[i], b = p - polygon[i];
        return (a.X * b.Y) - (a.Y * b.X) >= -0.01f;
    });

    private static Recorder Paint(WorldFigure figure, WorldPose pose, WorldProjection view)
    {
        var canvas = new Recorder();
        new WorldPainter().Paint(figure, pose, view, canvas);
        return canvas;
    }

    // ---- 位置、向き、距離 ----

    /// <summary>+X が東、+Z が南。南を向くと右は西、北を向くと右は東。</summary>
    [Theory]
    [InlineData(0, 0, 1, -1, 0)] // 南
    [InlineData(90, 1, 0, 0, 1)] // 東。右は南
    [InlineData(180, 0, -1, 1, 0)] // 北。右は東
    [InlineData(-90, -1, 0, 0, -1)] // 西。右は北
    public void Pose_MapsFrontAndRight(float degrees, float frontX, float frontZ, float rightX, float rightZ)
    {
        var pose = new WorldPose(new(10, 5, -20), degrees * MathF.PI / 180);
        Near(new(10 + (frontX * 3), 5, -20 + (frontZ * 3)), pose.ToWorld(new(0, 3)));
        Near(new(10 + (rightX * 3), 5, -20 + (rightZ * 3)), pose.ToWorld(new(3, 0)));
    }

    private static void Near(Vector3 expected, Vector3 actual) => Assert.True(Vector3.Distance(expected, actual) < 0.001f, $"{expected} / {actual}");

    [Fact]
    public void Pose_KeepsDistances_AndRoundTrips()
    {
        for (var degrees = -180; degrees <= 180; degrees += 15)
        {
            var pose = new WorldPose(new(123.4f, -7, 456.7f), degrees * MathF.PI / 180);
            foreach (var p in new GroundPoint[] { new(0, 0), new(4, 9), new(-20, 3), new(0.5f, -30) })
            {
                var world = pose.ToWorld(p);
                Assert.Equal(p.DistanceTo(default), Vector3.Distance(world, pose.Position), 0.001);
                Assert.Equal(-7, world.Y);
                Assert.True(pose.ToGround(world).DistanceTo(p) < 0.001f);

                // 高さが違っても、水平の位置だけを使う。
                Assert.True(pose.ToGround(world + new Vector3(0, 12, 0)).DistanceTo(p) < 0.001f);
            }
        }

        Assert.False(new WorldPose(new(float.NaN, 0, 0), 0).IsValid);
        Assert.False(new WorldPose(default, float.PositiveInfinity).IsValid);
    }

    /// <summary>固定した位置は、自分が動いても回ってもワールドで動かない。自分から見た距離と方向は変わる。</summary>
    [Fact]
    public void Pins_StayInTheWorld_WhileThePlayerMoves()
    {
        var pins = WorldPins.From(Scene, South);
        var moved = new WorldPose(South.Position + new Vector3(3, 2, 10), MathF.PI / 2);
        var scene = pins.ToScene(moved);
        Assert.Equal(3, scene.Target.DistanceTo(default), 0.001);
        Near(pins.Target with { Y = moved.Position.Y }, moved.ToWorld(scene.Target));
        Near(pins.Object with { Y = moved.Position.Y }, moved.ToWorld(scene.Object));

        // 離れれば射程の外になり、長方形は新しい方向を向く。
        Assert.False(Preview(86, pins.ToScene(South)).IsOutOfRange);
        var far = Preview(86, pins.ToScene(new(South.Position + new Vector3(-20, 0, 10), 0)));
        Assert.True(far.IsOutOfRange);
        var strip = Assert.IsType<GroundStrip>(far.Regions[0].Shape);
        Assert.Equal(-MathF.PI / 2, strip.Heading, 0.001); // 対象は東。南を向いているので左
    }

    // ---- 画面への変換 ----

    [Fact]
    public void Projection_MatchesTheFormulaOfWorldToScreen()
    {
        var pose = new WorldPose(new(10, 5, -20), 0.7f);
        var eye = new Vector3(4, 14, -30);
        var matrix = View(eye, pose.Position);
        var view = new WorldProjection(matrix, Origin, Size);
        foreach (var p in new GroundPoint[] { new(0, 0), new(5, 5), new(-8, 12) })
        {
            var world = pose.ToWorld(p);

            // Dalamud の GameGui.WorldToScreen と同じ式。
            var c = Vector4.Transform(new Vector4(world, 1), matrix);
            c *= MathF.Abs(1 / c.W);
            var expected = new Vector2((0.5f * Size.X * (c.X + 1)) + Origin.X, (0.5f * Size.Y * (1 - c.Y)) + Origin.Y);
            Assert.True(view.TryProject(world, out var actual));
            Assert.True(Vector2.Distance(expected, actual) < 0.01f);
        }

        Assert.True(Vector2.Distance(Origin + (Size / 2), Projected(view, pose.Position)) < 0.1f);
        Assert.False(view.TryProject(eye + (eye - pose.Position), out _)); // カメラの後ろ
    }

    private static Vector2 Projected(WorldProjection view, Vector3 world)
    {
        Assert.True(view.TryProject(world, out var at));
        return at;
    }

    /// <summary>カメラの右は、自分の後ろから見たときの自分の右。左右が反転していない。</summary>
    [Fact]
    public void Projection_FromBehind_PutsRightOnTheRight_AndFrontOnTop()
    {
        for (var degrees = 0; degrees < 360; degrees += 45)
        {
            var pose = new WorldPose(new(10, 5, -20), degrees * MathF.PI / 180);
            var view = Camera(pose);
            var self = Projected(view, pose.Position);
            Assert.True(Projected(view, pose.ToWorld(new(3, 0))).X > self.X + 50);
            Assert.True(Projected(view, pose.ToWorld(new(0, 3))).Y < self.Y - 30);
        }
    }

    [Fact]
    public void Projection_RejectsUnusableMatrices()
    {
        Assert.False(new WorldProjection(default, Origin, Size).IsUsable);
        Assert.False(new WorldProjection(View(new(0, 5, 5), default) with { M11 = float.NaN }, Origin, Size).IsUsable);
        Assert.False(new WorldProjection(View(new(0, 5, 5), default), Origin, default).IsUsable);
        Assert.True(Camera(South).IsUsable);

        var canvas = new Recorder();
        var painter = new WorldPainter();
        painter.Paint(Figure(Preview(16535)), South, new(default, Origin, Size), canvas);
        painter.Paint(Figure(Preview(16535)), new(new(float.NaN, 0, 0), 0), Camera(South), canvas);
        Assert.Empty(canvas.Lines);
        Assert.Empty(canvas.Fills);
    }

    /// <summary>図形の一部がカメラの後ろにあっても、描いた面は、地面の上の範囲と一致する。裏返らない。</summary>
    [Fact]
    public void Clipping_KeepsExactlyTheVisiblePart()
    {
        // 半径20m の円の中にカメラがある。
        var figure = Figure(Preview(new AreaEffect { Key = "primary", Shape = AreaShape.Circle, Origin = EffectOrigin.Self, Radius = 20 }), showRange: false);
        for (var degrees = 0; degrees < 360; degrees += 30)
        {
            var view = Camera(South, distance: 6, height: 3, yaw: degrees * MathF.PI / 180);
            var fill = Assert.Single(Paint(figure, South, view).Fills, f => f.Color.W is > 0.25f and < 0.27f).Points;
            var visible = 0;
            for (var x = -30f; x <= 30; x += 1.3f)
            {
                for (var y = -30f; y <= 30; y += 1.3f)
                {
                    var p = new GroundPoint(x, y);
                    var distance = p.DistanceTo(default);
                    if (MathF.Abs(distance - 20) < 0.2f || !view.TryProject(South.ToWorld(p), out var at) || !view.Contains(at))
                    {
                        continue;
                    }

                    visible++;
                    Assert.Equal(distance < 20, Inside(fill, at));
                }
            }

            Assert.True(visible > 20);
        }
    }

    /// <summary>カメラが反対を向いていれば、何も描かない。</summary>
    [Fact]
    public void Behind_TheCamera_DrawsNothing()
    {
        var eye = South.Position + new Vector3(0, 3, 60);
        var canvas = Paint(Figure(Preview(16535)), South, new(View(eye, eye + new Vector3(0, 0, 10)), Origin, Size));
        Assert.Empty(canvas.Fills);
        Assert.Empty(canvas.Lines);
        Assert.Empty(canvas.Texts);
    }

    /// <summary>カメラが面と同じ高さなら面はつぶれ、下から見れば裏返る。どちらも ImGui で描けない形を渡さない。</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(0.01f)]
    [InlineData(-4)]
    [InlineData(40)]
    public void CameraHeight_AboveLevelOrBelowThePlane_IsSafe(float height)
    {
        foreach (var id in new uint[] { 16535, 11420, 24318, 7418, 3613 })
        {
            // 記録用の描画先が、右回りと座標の範囲を確かめる。
            Paint(Figure(Preview(id)), South, Camera(South, height: height));
        }
    }

    // ---- 寸法 ----

    /// <summary>面と実線の寸法は、すべて <see cref="PreviewRegion.Shape"/> の輪郭と同じ。仮の開き角と仮の全幅は、どの技にも出ない。</summary>
    [Fact]
    public void AllActions_DrawOnlyKnownDimensions()
    {
        var kinds = new Dictionary<PreviewAccuracy, int>();
        foreach (var (id, entry) in AreaTestData.Dataset)
        {
            foreach (var level in new[] { 50, 100 })
            {
                var preview = Preview(id, level: level, job: entry.GetProperty("jobs")[0].GetUInt32());
                for (var i = 0; i < preview.Regions.Count; i++)
                {
                    var region = preview.Regions[i];
                    var others = Enumerable.Range(0, preview.Regions.Count).Where(k => k != i).ToHashSet();
                    var figure = Figure(preview, others, showRange: false);
                    kinds[region.Accuracy] = kinds.GetValueOrDefault(region.Accuracy) + 1;

                    // 正面の矢印を除く、範囲の線。
                    var solid = figure.Lines.Where(l => l.Points.Length != 3).ToList();
                    var known = region.Accuracy is PreviewAccuracy.ToScale or PreviewAccuracy.Unverified;
                    Assert.Equal(known, figure.Fills.Count > 0);
                    if (known)
                    {
                        var outline = region.Shape!.Outline(96)!.Concat((region.Shape as GroundRing)?.InnerOutline(96) ?? []).ToHashSet();
                        Assert.All(figure.Fills.SelectMany(f => f.Points), p => Assert.Contains(p, outline));
                        Assert.All(solid.SelectMany(l => l.Points), p => Assert.Contains(p, outline));
                    }

                    if (region.Accuracy == PreviewAccuracy.ToScale && !region.IsHeadingAssumed)
                    {
                        Assert.NotEmpty(solid);
                    }

                    if (region.Accuracy == PreviewAccuracy.Unverified)
                    {
                        // 未検証の部分は、必ず破線にし、文字でも書く。
                        Assert.Contains(figure.Dashes, d => d.Thickness > 2);
                        Assert.Contains("未検証", RegionLabel(figure));
                    }

                    if (region.Accuracy == PreviewAccuracy.Partial)
                    {
                        Assert.Contains("不明", RegionLabel(figure));
                        if (region.Shape is GroundSector or GroundStrip)
                        {
                            // 分かっている長さの中心線から、先端の印(左右 0.4m)より外に出ない。
                            var origin = region.Shape.Origin;
                            var heading = region.Shape is GroundSector s ? s.Heading : ((GroundStrip)region.Shape).Heading;
                            var length = region.Shape is GroundSector t ? t.Radius : ((GroundStrip)region.Shape).Length;
                            var points = solid.SelectMany(l => l.Points).Concat(figure.Dashes.Where(d => d.Thickness > 2).SelectMany(d => d.Pairs)).ToList();
                            Assert.NotEmpty(points);
                            Assert.All(points, p =>
                            {
                                float dx = p.X - origin.X, dy = p.Y - origin.Y;
                                var (sin, cos) = MathF.SinCos(heading);
                                Assert.InRange((dx * sin) + (dy * cos), -0.001f, length!.Value + 0.001f);
                                Assert.InRange(MathF.Abs((dx * cos) - (dy * sin)), 0, 0.401f);
                            });
                        }
                    }
                }

                Paint(Figure(preview), South, Camera(South));
            }
        }

        output.WriteLine(string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
        Assert.All(Enum.GetValues<PreviewAccuracy>(), a => Assert.True(kinds.GetValueOrDefault(a) > 0));
    }

    /// <summary>長方形の全幅が未検証なら、両脇だけを破線にする。</summary>
    [Fact]
    public void UnverifiedWidth_DashesOnlyTheSides()
    {
        var figure = Figure(Preview(86), showRange: false); // ドゥームスパイク
        Assert.Single(figure.Fills);
        Assert.Equal(2, figure.Dashes.Count(d => d.Thickness > 2));
        Assert.Equal(2, figure.Lines.Count(l => l.Points.Length == 2));
    }

    [Fact]
    public void AssumedHeading_IsDashed_AndLabelled()
    {
        var figure = Figure(Preview(25805), showRange: false); // サモン・イフリート
        Assert.DoesNotContain(figure.Lines, l => l.Points.Length != 3);
        Assert.Contains("向きは仮", RegionLabel(figure));
    }

    /// <summary>射程は塗らない点線で、中心は自分。効果範囲と同じ半径でも、線の種類と文字で区別できる。</summary>
    [Fact]
    public void Range_IsADottedCircleAroundThePlayer_AndCanBeHidden()
    {
        var preview = Preview(16535);
        var figure = Figure(preview);
        var range = Assert.Single(figure.Dashes, d => d.Pairs.All(p => MathF.Abs(p.DistanceTo(default) - 25) < 0.02f));
        Assert.All(range.Pairs.Chunk(2), p => Assert.True(p[0].DistanceTo(p[1]) < 0.6f));
        Assert.Contains(figure.Labels, l => l.Text == "射程25m");
        Assert.DoesNotContain(Figure(preview, showRange: false).Labels, l => l.Text == "射程25m");
        Assert.Single(figure.Fills);
    }

    [Fact]
    public void Donut_LeavesTheInsideEmpty()
    {
        var figure = Figure(Preview(11420), showRange: false); // 雷電の咆哮。8〜20m
        var view = Camera(South, distance: 30, height: 30);
        var canvas = Paint(figure, South, view);
        for (var degrees = 0; degrees < 360; degrees += 7)
        {
            foreach (var (distance, expected) in new[] { (0f, false), (4, false), (7.9f, false), (8.2f, true), (14, true), (19.9f, true), (20.3f, false) })
            {
                var at = Projected(view, South.ToWorld(default(GroundPoint).Move(degrees * MathF.PI / 180, distance)));
                Assert.Equal(expected, canvas.Patches.Any(p => Inside(p, at)));
            }
        }

        Assert.Equal(2, figure.Lines.Count(l => l.Closed));
    }

    [Fact]
    public void MultipleRegions_UseTheirCategoryColors_AndCanBeHidden()
    {
        var preview = Preview(24318); // プネウマ
        var figure = Figure(preview);
        Assert.Equal(2, figure.Fills.Count);
        var colors = preview.Regions.Select(r => EffectPalette.Color(r.Effect!.Categories[0])).ToList();
        Assert.Equal(2, colors.Distinct().Count());
        Assert.All(colors, c => Assert.Contains(figure.Fills, f => f.Color with { W = 1 } == c with { W = 1 }));
        Assert.Single(Figure(preview, new HashSet<int> { 0 }).Fills);
    }

    /// <summary>仮の対象や位置には、必ず「仮の」と書く。</summary>
    [Theory]
    [InlineData(16535, "仮の対象")]
    [InlineData(7439, "仮の位置")] // アーサリースター
    [InlineData(8324, "仮の設置物・ペット")] // ステラデトネーション
    [InlineData(16015, "仮の味方")] // 癒やしのワルツ
    public void Anchors_AreLabelledAsVirtual(uint id, string label) => Assert.Contains(Figure(Preview(id)).Labels, l => l.Text == label);

    /// <summary>標準の位置で、画面に入る文字は、印やほかの文字と重ならない。</summary>
    [Theory]
    [InlineData(14, 10)]
    [InlineData(34, 26)]
    public void Labels_DoNotOverlap(float distance, float height)
    {
        var problems = new List<string>();
        var view = Camera(South, distance, height, 0.3f);
        foreach (var id in AreaTestData.Dataset.Keys)
        {
            var figure = Figure(Preview(id));
            var canvas = Paint(figure, South, view);
            var boxes = canvas.Texts.Select(t => (t.Text, Min: t.Position, Max: t.Position + canvas.Measure(t.Text)))
                .Concat(figure.Markers.Select(m => Projected(view, South.ToWorld(m.At))).Where(view.Contains).Select(m => (Text: "印", Min: m - new Vector2(8), Max: m + new Vector2(8)))).ToList();
            for (var i = 0; i < boxes.Count; i++)
            {
                for (var k = 0; k < i; k++)
                {
                    var (a, b) = (boxes[k], boxes[i]);
                    if ((a.Text != "印" || b.Text != "印") && a.Min.X < b.Max.X && a.Max.X > b.Min.X && a.Min.Y < b.Max.Y && a.Max.Y > b.Min.Y)
                    {
                        problems.Add($"{id}: {a.Text} と {b.Text}");
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, $"{problems.Count} 件\n{string.Join('\n', problems.Take(10))}");
    }

    // ---- 開始と終了 ----

    private static readonly WorldPreviewState Free = new(true, false, false, false, false, false, false, false, 134, true);

    public static TheoryData<WorldPreviewStop> Stops =>
    [
        WorldPreviewStop.NoCharacter, WorldPreviewStop.AreaChange, WorldPreviewStop.Combat, WorldPreviewStop.Duty, WorldPreviewStop.Pvp,
        WorldPreviewStop.Cutscene, WorldPreviewStop.GroupPose, WorldPreviewStop.Unconscious, WorldPreviewStop.Place,
    ];

    private static WorldPreviewState Blocked(WorldPreviewStop reason) => reason switch
    {
        WorldPreviewStop.NoCharacter => Free with { HasCharacter = false },
        WorldPreviewStop.AreaChange => Free with { IsChangingArea = true },
        WorldPreviewStop.Combat => Free with { InCombat = true },
        WorldPreviewStop.Duty => Free with { InDuty = true },
        WorldPreviewStop.Pvp => Free with { InPvp = true },
        WorldPreviewStop.Cutscene => Free with { InCutscene = true },
        WorldPreviewStop.GroupPose => Free with { InGroupPose = true },
        WorldPreviewStop.Unconscious => Free with { IsUnconscious = true },
        _ => Free with { IsPlaceAllowed = false },
    };

    [Fact]
    public void Session_IsOffUntilTheUserStartsIt()
    {
        var session = new WorldPreviewSession();
        Assert.False(session.IsOn);
        Assert.False(session.Update(Free));
        Assert.Equal(WorldPreviewStop.None, session.Start(Free));
        Assert.True(session.Update(Free));
        session.Stop(WorldPreviewStop.User);
        Assert.False(session.Update(Free));
    }

    /// <summary>条件を外れたフレームで消え、条件が戻っても、自動では再開しない。</summary>
    [Theory]
    [MemberData(nameof(Stops))]
    public void Session_EndsWhenBlocked_AndDoesNotResume(WorldPreviewStop reason)
    {
        var session = new WorldPreviewSession();
        Assert.Equal(reason, session.Start(Blocked(reason)));
        Assert.False(session.IsOn);

        session.Start(Free);
        Assert.False(session.Update(Blocked(reason)));
        Assert.Equal(reason, session.LastStop);
        Assert.False(session.Update(Free));
        Assert.True(session.Start(Free) == WorldPreviewStop.None && session.Update(Free));
    }

    [Fact]
    public void Session_EndsWhenTheTerritoryChanges_EvenIfTheLoadingWasMissed()
    {
        var session = new WorldPreviewSession();
        session.Start(Free);
        Assert.False(session.Update(Free with { Territory = 135 }));
        Assert.Equal(WorldPreviewStop.AreaChange, session.LastStop);
    }

    [Theory]
    [InlineData(0, 0, true)] // 街
    [InlineData(1, 0, true)] // フィールド
    [InlineData(13, 0, true)] // ハウジングエリア
    [InlineData(3, 2, false)] // ダンジョン
    [InlineData(1, 5, false)]
    [InlineData(31, 0, false)] // ContentFinderCondition のないディープダンジョン
    [InlineData(28, 0, false)] // 同じく PvP
    [InlineData(999, 0, false)]
    public void Place_AllowsOnlyKnownKinds(uint use, uint content, bool allowed) => Assert.Equal(allowed, WorldPreviewState.IsAllowedPlace(use, content));

    // ---- 描画方式 ----

    /// <summary>面と線をほかの方式で描くときは、印と文字だけを、同じ位置に描く。</summary>
    [Fact]
    public void Paint_WithoutShapes_KeepsMarkersAndLabels()
    {
        var figure = Figure(Preview(24318));
        var view = Camera(South, 25, 20);
        Recorder all = Paint(figure, South, view), rest = new();
        new WorldPainter().Paint(figure, South, view, rest, shapes: false);
        Assert.Equal(all.Texts, rest.Texts);
        Assert.NotEmpty(rest.Texts);
        Assert.Empty(rest.Patches);

        Recorder none = new();
        new WorldPainter().Paint(figure with { Fills = [], Lines = [], Dashes = [] }, South, view, none);
        Assert.Equal(none.Fills.Count, rest.Fills.Count);
        Assert.Equal(none.Lines.Count, rest.Lines.Count);
        Assert.True(rest.Lines.Count < all.Lines.Count);
    }

    /// <summary>射程の円は使い回すが、射程ごとに正しい大きさになる。</summary>
    [Fact]
    public void RangeCircle_IsSharedPerRange()
    {
        WorldDashes Circle(uint id) => Figure(Preview(id)).Dashes.First(d => d.Pairs.Length > 200);
        Assert.Same(Circle(16535), Circle(16535));
        foreach (var id in new uint[] { 16535, 24318, 7439, 16499 })
        {
            var range = Preview(id).Range.Meters!.Value;
            Assert.All(Circle(id).Pairs, p => Assert.InRange(p.DistanceTo(GroundPoint.Origin), (range * MathF.Cos(MathF.PI / 96)) - 0.01f, range + 0.01f));
        }
    }

    // ---- 性能 ----

    /// <summary>描画はメモリを確保しない。</summary>
    [Fact]
    public void Paint_AllocatesNothing()
    {
        var painter = new WorldPainter();
        var canvas = new NullCanvas();
        var figures = new uint[] { 16535, 11420, 24318, 7418, 86, 16015, 25862, 34581 }.Select(id => Figure(Preview(id))).ToArray();
        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var pose = South with { Rotation = i * 0.01f };
                var view = Camera(pose, distance: 3 + (i % 20), height: 2, yaw: i * 0.05f);
                foreach (var figure in figures)
                {
                    painter.Paint(figure, pose, view, canvas);
                }
            }
        }

        Frames(300);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        Frames(500);
        var elapsed = Stopwatch.GetElapsedTime(start);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        output.WriteLine($"1回の描画 {elapsed.TotalMilliseconds / (500 * figures.Length):0.0000}ms(ImGui の処理を除く)");

        // 位置を固定したまま自分が動くと、毎フレーム作り直す。
        var content = Preview(24318);
        before = GC.GetAllocatedBytesForCurrentThread();
        start = Stopwatch.GetTimestamp();
        for (var i = 0; i < 200; i++)
        {
            var placed = ActionPreviewBuilder.Build(content.Area, content.Effects, content.Range, Scene with { Target = new(0, 5 + (i * 0.01f)) });
            Figure(placed);
        }

        // 文字を使い回す、プラグインでの作り直し。
        var labels = PreviewText.World(content, ResxLocalizer.Japanese);
        WorldFigure.Build(content, labels);
        var begin = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            WorldFigure.Build(ActionPreviewBuilder.Build(content.Area, content.Effects, content.Range, Scene with { Target = new(0, 5 + (i * 0.01f)) }), labels);
        }

        var rebuilt = (GC.GetAllocatedBytesForCurrentThread() - begin) / 100;
        before += GC.GetAllocatedBytesForCurrentThread() - begin;
        output.WriteLine($"文字を使い回した作り直し {rebuilt}バイト");
        Assert.InRange(rebuilt, 1, 25_000);

        output.WriteLine($"図形の作り直し {Stopwatch.GetElapsedTime(start).TotalMilliseconds / 200:0.000}ms、{(GC.GetAllocatedBytesForCurrentThread() - before) / 200}バイト");
        var calls = AreaTestData.Dataset.Keys.Select(id =>
        {
            var counter = new NullCanvas();
            painter.Paint(Figure(Preview(id)), South, Camera(South, 60, 60), counter);
            return (counter.Calls, id);
        }).Max();
        output.WriteLine($"描画の命令の最大 {calls.Calls} 回(ID {calls.id})");
        Assert.True(calls.Calls < 1200);
    }

    // ---- 文字 ----

    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void WindowKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        string[] keys = ["Show", "ShowHelp", "Pin", "PinHelp", "Limits", "Partial", "Cost", "Blocked", "Stopped"];
        Assert.All(keys.Concat(Enum.GetNames<WorldPreviewStop>().Where(n => n is not ("None" or "User")).Select(n => $"Stop.{n}")), k => Assert.NotEmpty(loc.Get($"Preview.World.{k}")));
        string[] surface = ["Surface", "SurfaceHelp", "SurfaceLimits", "Visibility.Unknown", "Visibility.Visible", "Visibility.NoSurface", "Visibility.Masked",
            "Failure.Device", "Failure.Shader", "Failure.Depth", "Failure.GameImage", "Failure.Resource"];
        Assert.All(surface, k => Assert.NotEmpty(loc.Get($"Preview.World.{k}")));
        Assert.All(new[] { "World", "Copy", "Copied", "CopyFailed" }, k => Assert.NotEmpty(loc.Get($"Config.Command.{k}")));

        // コマンドの一覧、チャットのヘルプ、プレビューの説明で、使える条件を同じ言い方にする。
        var condition = file == "Strings.ja.resx" ? "非戦闘状態かつコンテンツ外" : "only out of combat and outside duties";
        Assert.All(new[] { "Config.Command.World", "Command.Help", "Preview.World.ShowHelp" }, k => Assert.Contains(condition, loc.Get(k)));
    }
}
