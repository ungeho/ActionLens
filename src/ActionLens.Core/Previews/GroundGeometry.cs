// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Previews;

/// <summary>地面の上の位置(メートル)。自分の位置を原点、自分の右を +X、自分の正面を +Y とする。</summary>
/// <remarks>
/// 模式図(<see cref="Figures.AreaFigure"/>)の 0〜100 の座標や、画面のピクセルと混同しないよう、専用の型にする。
/// 高さは持たない。ワールド上の位置への変換は、使う側が自分の位置と向きから行う。
/// </remarks>
public readonly record struct GroundPoint(float X, float Y)
{
    public static GroundPoint Origin => default;

    public float DistanceTo(GroundPoint other) => MathF.Sqrt(((other.X - X) * (other.X - X)) + ((other.Y - Y) * (other.Y - Y)));

    /// <summary>向き(<see cref="HeadingTo"/>)の方向に、<paramref name="distance"/> メートル離れた位置。</summary>
    public GroundPoint Move(float heading, float distance)
    {
        var (sin, cos) = MathF.SinCos(heading);
        return new(X + (sin * distance), Y + (cos * distance));
    }

    /// <summary>相手への向き(ラジアン)。正面が 0 で、右回りが正。同じ位置なら null。</summary>
    public float? HeadingTo(GroundPoint other) => DistanceTo(other) < 0.001f ? null : MathF.Atan2(other.X - X, other.Y - Y);
}

/// <summary>地面の上の形。寸法はメートルと度。分からない寸法は null のままにし、仮の値を入れない。</summary>
public abstract record GroundShape(GroundPoint Origin)
{
    /// <summary>寸法がすべて分かるときの輪郭。1つでも分からなければ null。</summary>
    /// <param name="segments">円を何本の線で近似するか。</param>
    public abstract IReadOnlyList<GroundPoint>? Outline(int segments = 64);

    /// <summary>
    /// 寸法から分かる範囲で、形が必ず収まる四角の、向かい合う2つの角。
    /// 開き角が分からない扇形は、その半径の円が収まる大きさになる。
    /// </summary>
    public abstract (GroundPoint Min, GroundPoint Max) Bounds { get; }

    protected static (GroundPoint Min, GroundPoint Max) Around(GroundPoint center, float radius) =>
        (new(center.X - radius, center.Y - radius), new(center.X + radius, center.Y + radius));
}

/// <summary>円。</summary>
public sealed record GroundCircle(GroundPoint Origin, float? Radius) : GroundShape(Origin)
{
    public override (GroundPoint Min, GroundPoint Max) Bounds => Around(Origin, Radius ?? 0);

    public override IReadOnlyList<GroundPoint>? Outline(int segments = 64) => Radius is { } r ? Points(Origin, r, segments) : null;

    internal static IReadOnlyList<GroundPoint> Points(GroundPoint center, float radius, int segments) =>
        [.. Enumerable.Range(0, segments).Select(i => center.Move(MathF.Tau * i / segments, radius))];
}

/// <summary>ドーナツ形。</summary>
public sealed record GroundRing(GroundPoint Origin, float? InnerRadius, float? OuterRadius) : GroundShape(Origin)
{
    public override (GroundPoint Min, GroundPoint Max) Bounds => Around(Origin, OuterRadius ?? InnerRadius ?? 0);

    /// <summary>外側の輪郭。内側は <see cref="InnerOutline"/>。</summary>
    public override IReadOnlyList<GroundPoint>? Outline(int segments = 64) =>
        OuterRadius is { } r && InnerRadius != null ? GroundCircle.Points(Origin, r, segments) : null;

    public IReadOnlyList<GroundPoint>? InnerOutline(int segments = 64) =>
        InnerRadius is { } r && OuterRadius != null ? GroundCircle.Points(Origin, r, segments) : null;
}

/// <summary>扇形。</summary>
/// <param name="Heading">中心線の向き(ラジアン)。</param>
/// <param name="AngleDegrees">全体の開き角(度)。</param>
public sealed record GroundSector(GroundPoint Origin, float Heading, float? Radius, float? AngleDegrees) : GroundShape(Origin)
{
    public override (GroundPoint Min, GroundPoint Max) Bounds => Around(Origin, Radius ?? 0);

    /// <summary>頂点から始まり、弧を左から右へ進む。</summary>
    public override IReadOnlyList<GroundPoint>? Outline(int segments = 64) =>
        Radius is { } r && AngleDegrees is { } angle ? Points(Origin, Heading, r, angle, segments) : null;

    internal static IReadOnlyList<GroundPoint> Points(GroundPoint apex, float heading, float radius, float angleDegrees, int segments)
    {
        var angle = angleDegrees * MathF.PI / 180;
        var count = Math.Max(2, (int)MathF.Ceiling(segments * angle / MathF.Tau));
        return [apex, .. Enumerable.Range(0, count + 1).Select(i => apex.Move(heading - (angle / 2) + (angle * i / count), radius))];
    }
}

/// <summary>長方形。<see cref="GroundShape.Origin"/> は、手前の辺の中央。</summary>
/// <param name="Heading">伸びる向き(ラジアン)。</param>
/// <param name="Width">全幅。</param>
public sealed record GroundStrip(GroundPoint Origin, float Heading, float? Length, float? Width) : GroundShape(Origin)
{
    public override (GroundPoint Min, GroundPoint Max) Bounds
    {
        get
        {
            var corners = Points(Origin, Heading, Length ?? 0, Width ?? 0);
            return (new(corners.Min(p => p.X), corners.Min(p => p.Y)), new(corners.Max(p => p.X), corners.Max(p => p.Y)));
        }
    }

    public override IReadOnlyList<GroundPoint>? Outline(int segments = 64) =>
        Length is { } length && Width is { } width ? Points(Origin, Heading, length, width) : null;

    /// <summary>手前の左、奥の左、奥の右、手前の右。</summary>
    internal static IReadOnlyList<GroundPoint> Points(GroundPoint origin, float heading, float length, float width)
    {
        var left = origin.Move(heading - (MathF.PI / 2), width / 2);
        var right = origin.Move(heading + (MathF.PI / 2), width / 2);
        return [left, left.Move(heading, length), right.Move(heading, length), right];
    }
}
