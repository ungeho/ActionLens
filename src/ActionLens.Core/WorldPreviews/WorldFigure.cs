// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Collections.Concurrent;
using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;
using ActionLens.Core.Previews;

namespace ActionLens.Core.WorldPreviews;

/// <summary>地面の上の、凸の面。</summary>
/// <param name="IsPatch">隣の面と辺を共有する。縁をぼかすと継ぎ目が見えるので、ぼかさずに塗る。</param>
public sealed record WorldFill(GroundPoint[] Points, Vector4 Color, bool IsPatch);

/// <summary>地面の上の、つながった線。</summary>
public sealed record WorldLine(GroundPoint[] Points, bool Closed, Vector4 Color, float Thickness);

/// <summary>破線。2点ずつが1本の線分。</summary>
public sealed record WorldDashes(GroundPoint[] Pairs, Vector4 Color, float Thickness);

/// <param name="SingleTarget">単体を示す、縮尺と無関係の円の色。なければ囲まない。</param>
public sealed record WorldMarker(MarkerKind Kind, GroundPoint At, Vector4? SingleTarget);

/// <param name="Places">置く位置の候補。</param>
/// <param name="OffsetLines">位置からどれだけ下げるか(行数)。</param>
public sealed record WorldLabel(string Text, GroundPoint[] Places, Vector4 Color, float OffsetLines);

/// <summary>ワールド上の表示に添える文字。</summary>
/// <param name="Regions"><see cref="ActionPreview.Regions"/> と同じ順。不明・未検証の項目も書く。</param>
public sealed record WorldLabels(IReadOnlyList<string> Regions, string Range, Func<PreviewAnchor, string> Anchor);

/// <summary>地面の上に描く図形。自分から見た座標(m)なので、自分やカメラが動いても作り直さない。</summary>
/// <remarks>
/// 寸法は <see cref="PreviewRegion.Shape"/> だけから得る。2D のプレビューが図のために使う、仮の開き角や仮の全幅は使わない。
/// 不明な寸法があれば面を描かず、分かっている長さの中心線か、輪郭だけを描く。
/// </remarks>
public sealed record WorldFigure(
    IReadOnlyList<WorldFill> Fills, IReadOnlyList<WorldLine> Lines, IReadOnlyList<WorldDashes> Dashes, IReadOnlyList<WorldMarker> Markers,
    IReadOnlyList<WorldLabel> Labels)
{
    /// <summary>1つの面の頂点の最大数。</summary>
    public const int MaxVertices = Segments + 2;

    private const int Segments = 96;
    private const float FillAlpha = 0.26f;
    private const float LineWidth = 2.6f;

    // 破線の長さ(m)。画面の長さで決めると、カメラを動かしたときに破線が流れて見える。
    private const float Dash = 0.55f;
    private const float Gap = 0.35f;
    private const float Dot = 0.18f;
    private const float DotGap = 0.42f;

    // 射程 100m の円などで、線の数が増えすぎないようにする。
    private const int MaxDashes = 260;

    private static readonly Vector4 RangeColor = new(0.94f, 0.94f, 0.94f, 0.85f);

    // 射程の円は、自分から見れば常に同じ。固定した位置で歩く間の作り直しで、最も大きいので使い回す。射程の種類は、ゲームのデータで数十まで。
    private static readonly ConcurrentDictionary<float, WorldDashes> RangeCircles = new();

    /// <param name="hidden">描かない範囲の番号。</param>
    public static WorldFigure Build(ActionPreview preview, WorldLabels labels, IReadOnlySet<int>? hidden = null, bool showRange = true)
    {
        List<WorldFill> fills = [];
        List<WorldLine> lines = [];
        List<WorldDashes> dashes = [];
        List<WorldMarker> markers = [];
        List<WorldLabel> texts = [];

        // 印に添える短い文字は動かせないので、先に置く。
        texts.AddRange(preview.Anchors.Select(a => new WorldLabel(labels.Anchor(a), [preview.Scene.At(a)], RangeColor, 1.4f)));
        var regions = preview.Regions.Select((region, index) => (region, index)).Where(r => hidden?.Contains(r.index) != true && r.region.Accuracy != PreviewAccuracy.NotDrawn)
            .OrderByDescending(r => r.region.Shape?.Bounds is { } b ? b.Max.X - b.Min.X : 0).ToList();
        foreach (var (region, index) in regions)
        {
            var color = EffectPalette.Color(region.Effect?.Categories[0] ?? EffectCategory.Unknown);
            if (region.Shape is { } shape)
            {
                Add(region, shape, color);
            }

            texts.Add(new(labels.Regions[index], Places(region, preview.Scene), color, region.Accuracy == PreviewAccuracy.SingleTarget ? 2.6f : 0));
        }

        if (showRange && preview.Range.Meters is > 0 and { } range)
        {
            // 射程は塗らず、細かい点線にして、効果範囲の輪郭と区別する。
            dashes.Add(RangeCircles.GetOrAdd(range, static r => Dashed(GroundCircle.Points(GroundPoint.Origin, r, Segments), true, RangeColor, 1.8f, Dot, DotGap)));
            texts.Add(new(labels.Range, Around(GroundPoint.Origin, range, 45), RangeColor, 0));
        }

        if (preview.UsesTarget)
        {
            dashes.Add(Dashed([GroundPoint.Origin, preview.Scene.Target], false, RangeColor with { W = 0.5f }, 1.4f, Dot, DotGap));
        }

        // 自分の正面を示す矢印。寸法ではない。
        lines.Add(new([new(-0.3f, 0.9f), new(0, 1.3f), new(0.3f, 0.9f)], false, RangeColor, 2));

        foreach (var anchor in preview.Anchors)
        {
            var kind = anchor switch
            {
                PreviewAnchor.Ground => MarkerKind.Ground,
                PreviewAnchor.Object => MarkerKind.Object,
                PreviewAnchor.LinkedAlly => MarkerKind.Ally,
                _ => preview.TargetsEnemy ? MarkerKind.Enemy : MarkerKind.Ally,
            };
            var at = preview.Scene.At(anchor);
            markers.Add(new(kind, at, Single(anchor)));
        }

        markers.Add(new(MarkerKind.Self, GroundPoint.Origin, Single(PreviewAnchor.Self)));
        return new(fills, lines, dashes, markers, texts);

        Vector4? Single(PreviewAnchor anchor) => regions.Where(r => r.region.Accuracy == PreviewAccuracy.SingleTarget && r.region.Anchor == anchor)
            .Select(r => (Vector4?)EffectPalette.Color(r.region.Effect?.Categories[0] ?? EffectCategory.Unknown)).FirstOrDefault();

        void Add(PreviewRegion region, GroundShape shape, Vector4 color)
        {
            var area = region.Area;
            bool Uncertain(params AreaField[] fields) => fields.Any(f => area.MissingFields.Contains(f) || area.UnverifiedFields.Contains(f));

            // 形状、発生位置、向きのどれかが確かでなければ、寸法があっても全体を破線にする。
            var whole = region.IsHeadingAssumed || Uncertain(AreaField.Shape, AreaField.Origin);
            void Line(IReadOnlyList<GroundPoint> points, bool closed, params AreaField[] fields)
            {
                if (whole || Uncertain(fields))
                {
                    dashes.Add(Dashed(points, closed, color, LineWidth, Dash, Gap));
                }
                else
                {
                    lines.Add(new(points as GroundPoint[] ?? [.. points], closed, color, LineWidth));
                }
            }

            // 長さだけが分かるときの中心線。先端の短い線は、そこで終わることを示すだけ。
            void Center(GroundPoint from, float heading, float length, AreaField field)
            {
                var tip = from.Move(heading, length);
                Line([from, tip], false, field);
                Line([tip.Move(heading - (MathF.PI / 2), 0.4f), tip.Move(heading + (MathF.PI / 2), 0.4f)], false, field);
            }

            void Fill(IReadOnlyList<GroundPoint> points, bool isPatch = false) => fills.Add(new(points as GroundPoint[] ?? [.. points], color with { W = FillAlpha }, isPatch));

            switch (shape)
            {
                case GroundCircle circle when circle.Outline(Segments) is { } outline:
                    GroundPoint[] points = [.. outline];
                    Fill(points);
                    Line(points, true, AreaField.Radius);
                    break;

                case GroundRing ring when ring.Outline(Segments) is { } outer && ring.InnerOutline(Segments) is { } inner:
                    // 内側は塗らない。
                    for (var i = 0; i < Segments; i++)
                    {
                        var next = (i + 1) % Segments;
                        Fill([outer[i], outer[next], inner[next], inner[i]], isPatch: true);
                    }

                    Line(outer, true, AreaField.OuterRadius);
                    Line(inner, true, AreaField.InnerRadius);
                    break;

                case GroundRing { OuterRadius: { } radius }:
                    Line(GroundCircle.Points(shape.Origin, radius, Segments), true, AreaField.OuterRadius);
                    break;

                case GroundSector { Radius: { } radius, AngleDegrees: { } angle } sector:
                    // 180度を超える扇形は凸でないので、分けて塗る。
                    var parts = angle > 180 ? 3 : 1;
                    for (var i = 0; i < parts; i++)
                    {
                        var heading = sector.Heading + ((i - ((parts - 1) / 2f)) * angle / parts * MathF.PI / 180);
                        Fill(GroundSector.Points(sector.Origin, heading, radius, angle / parts, Segments), parts > 1);
                    }

                    Line(sector.Outline(Segments)!, true, AreaField.Radius, AreaField.ConeAngle);
                    break;

                case GroundSector { Radius: { } radius } sector:
                    Center(sector.Origin, sector.Heading, radius, AreaField.Radius);
                    break;

                case GroundStrip strip when strip.Outline() is { } p:
                    Fill(p);
                    Line([p[0], p[1]], false, AreaField.Width);
                    Line([p[3], p[2]], false, AreaField.Width);
                    Line([p[1], p[2]], false, AreaField.Length);
                    Line([p[0], p[3]], false);
                    break;

                case GroundStrip { Length: { } length } strip:
                    Center(strip.Origin, strip.Heading, length, AreaField.Length);
                    break;
            }
        }

        static WorldDashes Dashed(IReadOnlyList<GroundPoint> points, bool closed, Vector4 color, float thickness, float dash, float gap)
        {
            var count = closed ? points.Count : points.Count - 1;
            var sum = 0.0;
            for (var i = 0; i < count; i++)
            {
                sum += points[i].DistanceTo(points[(i + 1) % points.Count]);
            }

            var total = (float)sum;
            var stretch = MathF.Max(1, total / ((dash + gap) * MaxDashes));
            List<GroundPoint> pairs = new((((int)(total / ((dash + gap) * stretch)) + 1) * 2) + (count * 2));
            var on = true;
            var left = dash * stretch;
            for (var i = 0; i < count; i++)
            {
                GroundPoint from = points[i], to = points[(i + 1) % points.Count];
                var length = from.DistanceTo(to);
                for (var position = 0f; position < length;)
                {
                    var step = MathF.Min(left, length - position);
                    if (on)
                    {
                        pairs.Add(Lerp(from, to, position / length));
                        pairs.Add(Lerp(from, to, (position + step) / length));
                    }

                    position += step;
                    left -= step;
                    if (left <= 0.0005f)
                    {
                        on = !on;
                        left = (on ? dash : gap) * stretch;
                    }
                }
            }

            return new([.. pairs], color, thickness);
        }
    }

    private static GroundPoint Lerp(GroundPoint a, GroundPoint b, float t) => new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));

    private static GroundPoint[] Around(GroundPoint center, float radius, float start) =>
        [.. new[] { 0f, 180, 90, 270, 45, 135, 225, 315 }.Select(d => center.Move((d + start) * MathF.PI / 180, radius))];

    private static GroundPoint[] Places(PreviewRegion region, PreviewScene scene) => region.Shape switch
    {
        GroundCircle { Radius: { } r } c => [.. Around(c.Origin, r, 0), c.Origin],
        GroundRing { OuterRadius: { } r } c => [.. Around(c.Origin, r, 0), c.Origin],
        GroundSector { Radius: { } r } s => [s.Origin.Move(s.Heading, r), s.Origin.Move(s.Heading, r * 0.7f), s.Origin.Move(s.Heading, r * 0.4f)],
        GroundStrip { Length: { } l } s => [s.Origin.Move(s.Heading, l), s.Origin.Move(s.Heading, l * 0.7f), s.Origin.Move(s.Heading, l * 0.4f)],
        { } other => [other.Origin],
        _ => [scene.At(region.Anchor)],
    };
}
