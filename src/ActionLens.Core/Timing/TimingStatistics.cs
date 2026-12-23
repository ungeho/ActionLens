// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Timing;

/// <summary>中央値、最小値、最大値、件数。</summary>
public sealed record TimingSummary(int Count, double Median, double Minimum, double Maximum)
{
    public static TimingSummary? Of(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0)
        {
            return null;
        }

        var middle = sorted.Count / 2;
        return new(sorted.Count, sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2, sorted[0], sorted[^1]);
    }
}

/// <summary>ヒットボックスを除いた距離の区分。5m ごと。</summary>
public readonly record struct DistanceBand(int? Lower) : IComparable<DistanceBand>
{
    public const int Width = 5;

    public static DistanceBand Of(DistanceSample? distance) => new(distance == null ? null : (int)(distance.Edge / Width) * Width);

    public int CompareTo(DistanceBand other) => (Lower ?? int.MaxValue).CompareTo(other.Lower ?? int.MaxValue);

    public override string ToString() => Lower is { } l ? string.Create(CultureInfo.InvariantCulture, $"{l}-{l + Width}m") : "?";
}

/// <summary>同じアクション、同じ距離の区分の集計。</summary>
/// <param name="Excluded">時刻か対応付けが不確かで、値を使わなかった測定の数。</param>
public sealed record TimingGroup(
    uint ActionId, string? ActionName, DistanceBand Band, TimingSummary? RequestToEffect, TimingSummary? EffectToApplied, TimingSummary? RequestToApplied, int Excluded);

/// <summary>同じ移動スキル、要求した時点の同じ距離の区分の集計。</summary>
/// <param name="WithoutResult">動いたうち、効果の適用(EffectResult)を観測しなかった測定の数。移動の測定としては正常で、除外には含めない。</param>
/// <param name="Stationary">使用は認められ、動かなかった測定の数。除外には含めない。</param>
/// <param name="Excluded">開始か完了が不確かか、ほかの移動が混ざっていて、値を使わなかった測定の数。</param>
/// <param name="RequestToMoved">開始した位置から 0.1m 離れるまで。</param>
/// <param name="Uncertainty">開始を見つけた確認と、その直前の確認との間隔。</param>
public sealed record MovementGroup(
    uint ActionId, string? ActionName, DistanceBand Band, TimingSummary? InputToStart, TimingSummary? RequestToStart, TimingSummary? EffectToStart, TimingSummary? Duration,
    TimingSummary? RequestToEnd, TimingSummary? EndToApplied, TimingSummary? Distance, TimingSummary? Uncertainty, TimingSummary? RequestToMoved, int BeforeEffect, int SameFrame, int AfterEffect, int WithoutResult, int Stationary, int Excluded);

/// <summary>停止位置の集計。ヒットボックスの半径の組み合わせが違えば分ける。固定の距離か、半径の合計かを区別するため。</summary>
/// <param name="ToTargetEdge">自分の中心から、対象の外縁まで。</param>
/// <param name="Gap">自分の外縁から、対象の外縁まで。</param>
public sealed record StopGroup(
    uint ActionId, string? ActionName, MovementKind? Kind, TimingTargetKind? TargetKind, double SelfRadius, double TargetRadius,
    TimingSummary Center, TimingSummary ToTargetEdge, TimingSummary Gap);

/// <summary>動かなかった使用の集計。距離は要求した時点のもの。</summary>
/// <param name="ToTargetEdge">自分の中心から、対象の外縁まで。負なら、自分の中心が対象のヒットボックスの中にある。</param>
/// <param name="Gap">自分の外縁から、対象の外縁まで。負なら重なっている。</param>
public sealed record StationaryGroup(
    uint ActionId, string? ActionName, double SelfRadius, double TargetRadius, TimingSummary Center, TimingSummary ToTargetEdge, TimingSummary Gap, TimingSummary? RequestToApplied);

/// <summary>計測の集計。1回の使用から、先頭の対象の1件だけを使う(範囲攻撃で件数を水増ししない)。</summary>
public static class TimingAggregator
{
    /// <param name="byDistance">false なら、距離で分けずにまとめる。</param>
    public static IReadOnlyList<TimingGroup> Aggregate(IEnumerable<ActionMeasurement> measurements, bool byDistance = true) => measurements
        .Where(m => m.Targets.Count > 0 && m.Status != MeasurementStatus.Interrupted)
        .GroupBy(m => (m.ActionId, Band: byDistance ? DistanceBand.Of(m.Targets[0].Distance) : default))
        .OrderBy(g => g.Key.ActionId).ThenBy(g => g.Key.Band)
        .Select(g =>
        {
            var used = g.Where(m => m.IsReliable && m.Targets[0].AppliedMs != null).ToList();
            return new TimingGroup(
                g.Key.ActionId, g.First().ActionName, g.Key.Band,
                TimingSummary.Of(used.Select(m => m.RequestToEffectMs!.Value)),
                TimingSummary.Of(used.Select(m => m.EffectToAppliedMs(m.Targets[0])!.Value)),
                TimingSummary.Of(used.Select(m => m.RequestToAppliedMs(m.Targets[0])!.Value)),
                g.Count() - used.Count);
        }).ToList();

    /// <summary>移動スキルの集計。距離は、ActionEffect の時点ではすでに動いていることがあるので、要求した時点のもので分ける。</summary>
    public static IReadOnlyList<MovementGroup> AggregateMovement(IEnumerable<ActionMeasurement> measurements) => measurements
        .Where(m => m.Movement != null)
        .GroupBy(m => (m.ActionId, Band: DistanceBand.Of(m.Distance)))
        .OrderBy(g => g.Key.ActionId).ThenBy(g => g.Key.Band)
        .Select(g =>
        {
            var used = g.Where(m => m.Movement!.IsReliable).ToList();
            return new MovementGroup(
                g.Key.ActionId, g.First().ActionName, g.Key.Band,
                Of(m => MoveStart(m) - m.TimeOf(TimelineEventKind.Input), m => m.Input == TimingInputOrigin.Direct),
                Of(m => MoveStart(m) - m.TimeOf(TimelineEventKind.Request)), Of(m => MoveStart(m) - m.TimeOf(TimelineEventKind.EffectReceived)),
                Of(m => m.Movement!.DurationMs), Of(m => MoveEnd(m) - m.TimeOf(TimelineEventKind.Request)),
                Of(m => m.Targets.FirstOrDefault()?.AppliedMs - MoveEnd(m)), Of(m => m.Movement!.Distance), Of(m => m.Movement!.Start?.UncertaintyMs),
                Of(m => m.Movement!.Moved?.Ms - m.TimeOf(TimelineEventKind.Request)),
                Count(MovementOrder.BeforeEffect), Count(MovementOrder.SameFrame), Count(MovementOrder.AfterEffect),
                used.Count(m => m.Targets.All(t => t.AppliedMs == null)),
                g.Count(m => m.Movement!.IsStationary), g.Count(m => m.Movement is { IsReliable: false, IsStationary: false }));

            TimingSummary? Of(Func<ActionMeasurement, double?> value, Func<ActionMeasurement, bool>? filter = null) =>
                TimingSummary.Of(used.Where(filter ?? (_ => true)).Select(value).OfType<double>());

            int Count(MovementOrder order) => used.Count(m => m.Movement!.Order == order);
        }).ToList();

    /// <summary>対象が動かなかった使用の停止位置。</summary>
    public static IReadOnlyList<StopGroup> AggregateStops(IEnumerable<ActionMeasurement> measurements) => measurements
        .Where(m => m.Movement is { IsReliable: true, AtEnd: not null } v && m.Distance != null && !v.Issues.Contains(MovementIssue.TargetMoved))
        .GroupBy(m => (m.ActionId, m.ActionName, m.Movement!.Kind, m.Movement.TargetKind, m.Distance!.SelfRadius, m.Distance.TargetRadius))
        .OrderBy(g => g.Key.ActionId).ThenBy(g => g.Key.TargetRadius)
        .Select(g => new StopGroup(
            g.Key.ActionId, g.Key.ActionName, g.Key.Kind, g.Key.TargetKind, g.Key.SelfRadius, g.Key.TargetRadius,
            TimingSummary.Of(g.Select(m => m.Movement!.AtEnd!.Center))!, TimingSummary.Of(g.Select(m => m.Movement!.AtEnd!.ToTargetEdge))!,
            TimingSummary.Of(g.Select(m => m.Movement!.AtEnd!.Gap))!)).ToList();

    public static IReadOnlyList<StationaryGroup> AggregateStationary(IEnumerable<ActionMeasurement> measurements) => measurements
        .Where(m => m.Movement is { IsStationary: true, AtRequest: not null } && m.Distance != null)
        .GroupBy(m => (m.ActionId, m.ActionName, m.Distance!.SelfRadius, m.Distance.TargetRadius))
        .OrderBy(g => g.Key.ActionId).ThenBy(g => g.Key.TargetRadius)
        .Select(g => new StationaryGroup(
            g.Key.ActionId, g.Key.ActionName, g.Key.SelfRadius, g.Key.TargetRadius,
            TimingSummary.Of(g.Select(m => m.Movement!.AtRequest!.Center))!, TimingSummary.Of(g.Select(m => m.Movement!.AtRequest!.ToTargetEdge))!,
            TimingSummary.Of(g.Select(m => m.Movement!.AtRequest!.Gap))!,
            TimingSummary.Of(g.Select(m => m.Targets.FirstOrDefault()?.AppliedMs - m.TimeOf(TimelineEventKind.Request)).OfType<double>()))).ToList();

    public static double? MoveStart(ActionMeasurement m) => m.Movement?.Start?.Ms;

    public static double? MoveEnd(ActionMeasurement m) => m.Movement?.End?.Ms;

    /// <summary>範囲攻撃1回の中での、最初と最後の適用の差。2体以上で観測できた使用だけ。</summary>
    public static double? SpreadMs(ActionMeasurement m)
    {
        var applied = m.Targets.Select(t => t.AppliedMs).OfType<double>().ToList();
        return applied.Count > 1 ? applied.Max() - applied.Min() : null;
    }
}
