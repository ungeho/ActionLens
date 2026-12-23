// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;

namespace ActionLens.Core.Diagnostics;

/// <summary>コンボどうしの比較。1手ずつの比較(comparisons)とは別の計算。</summary>
public sealed record ComboDiagnostic(
    string RuleId,
    ComboKind Kind,
    IReadOnlyList<ReasonEntry> Reasons,
    IReadOnlyList<ComboAssumption> Assumptions,
    ComboRouteDiagnostic? Area,
    IReadOnlyList<ComboPairDiagnostic> Singles,
    bool TimingUnknown)
{
    public static ComboDiagnostic From(ComboResult r) => new(
        r.Rule.Id, r.Rule.Kind, r.Reasons, r.Rule.Assumptions, r.Area == null ? null : ComboRouteDiagnostic.From(r.Area),
        r.Pairs.Select(p => new ComboPairDiagnostic(
            ComboRouteDiagnostic.From(p.Single), ComboTableDiagnostic.From(p.PerGcd)!, ComboTableDiagnostic.From(p.PerTime),
            ComboTableDiagnostic.From(p.Positional), ComboTableDiagnostic.From(p.PerTimePositional)) { Gauge = ComboGaugeDiagnostic.From(p.Gauge) }).ToList(),
        r.TimingUnknown);
}

/// <param name="TotalMs">1周の長さ。全部の技の現在のリキャストを読めればその値、読めなければシートの基礎値から求める。</param>
public sealed record ComboRouteDiagnostic(
    IReadOnlyList<ComboSegmentDiagnostic> Segments,
    int GcdCount,
    int? TotalMs,
    decimal SingleTargetTotal,
    IReadOnlyList<ResourceGain> Resources,
    IReadOnlyList<EffectGrant> Effects,
    IReadOnlyList<ComboDotDiagnostic> DamageOverTime,
    IReadOnlyList<uint> GuaranteedCritical)
{
    public static ComboRouteDiagnostic From(ComboRouteResult r) => new(
        r.Segments.Select(s => new ComboSegmentDiagnostic(s.Count, s.Steps.Select(x => new ComboStepDiagnostic(
            x.ActionId, x.Component.Value, x.Positional?.Value, x.Source, x.State, x.Bonus, x.Component.Falloff?.RemainingRatio,
            x.HitsMultipleTargets, x.Recast100ms, x.CurrentRecastMs, x.OwnRecast100ms)).ToList())).ToList(),
        r.GcdCount, r.TotalMs, r.Total(1), r.Resources, r.Effects,
        r.DamageOverTime.Select(d => new ComboDotDiagnostic(d.ActionId, d.Component.Value, d.Component.DurationSeconds, d.Total?.Maximum)).ToList(),
        r.GuaranteedCritical);
}

public sealed record ComboSegmentDiagnostic(int Count, IReadOnlyList<ComboStepDiagnostic> Steps);

/// <param name="Potency">使った威力。Bonus を含む。</param>
/// <param name="Recast100ms">GCD の間隔の基礎値(固有のリキャストを持つ技では 2.5秒とみなした値)。</param>
/// <param name="OwnRecast100ms">技固有のリキャスト(シートの値)。なければ null。</param>
public sealed record ComboStepDiagnostic(
    uint ActionId, int Potency, int? PositionalPotency, ComboValueSource Source, string? State, int Bonus, decimal? RemainingRatio,
    bool HitsMultipleTargets, int Recast100ms, int? CurrentRecastMs, int? OwnRecast100ms);

public sealed record ComboDotDiagnostic(uint ActionId, int PerTick, int? DurationSeconds, decimal? Total);

public sealed record ComboPairDiagnostic(
    ComboRouteDiagnostic Route, ComboTableDiagnostic PerGcd, ComboTableDiagnostic? PerTime, ComboTableDiagnostic? Positional, ComboTableDiagnostic? PerTimePositional)
{
    /// <summary>ゲージを含めた比較。ルールに指定のない比較には出力しない。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ComboGaugeDiagnostic? Gauge { get; init; }
}

/// <summary>
/// ゲージを含めた比較。1周は「コンボ combos 回 + 消費技 spenders 回」。消費技が GCD の技なら、消費技の GCD も数える。
/// アビリティ(<see cref="SpenderKind"/>)なら GCD は増やさない。
/// </summary>
/// <param name="SpenderAt">対象数(1〜)ごとに使う消費技。</param>
public sealed record ComboGaugeDiagnostic(
    string Resource, IReadOnlyList<GaugeReason> Reasons, int Cost, int SingleGain, int AreaGain,
    int SingleCombos, int SingleSpenders, int AreaCombos, int AreaSpenders,
    IReadOnlyList<ComboGaugeSpenderDiagnostic> Spenders, IReadOnlyList<GaugeExcluded> Excluded, ComboTableDiagnostic? Table, IReadOnlyList<uint> SpenderAt,
    GaugeSpenderKind SpenderKind)
{
    public static ComboGaugeDiagnostic? From(ComboGaugeResult? g) => g == null ? null : new(
        g.Resource, g.Reasons, g.Cost, g.SingleGain, g.AreaGain, g.SingleCombos, g.SingleSpenders, g.AreaCombos, g.AreaSpenders,
        g.Spenders.Select(s => new ComboGaugeSpenderDiagnostic(s.ActionId, s.Cost, s.Component.Value, s.HitsMultipleTargets, s.FollowUpId, s.FollowUp?.Value, s.FollowUpHitsMultipleTargets)).ToList(),
        g.Excluded, ComboTableDiagnostic.From(g.Table), g.SpenderAt, g.SpenderKind)
    {
        NearTieTargets = g.NearTieTargets,
        Extras = g.Extras.Select(x => new ComboGaugeExtraDiagnostic(
            x.ActionId, x.RequiresActionId, x.Component.Value, x.HitsMultipleTargets, x.SingleUses, x.AreaUses, ComboTableDiagnostic.From(x.Table)!, x.NearTieTargets)).ToList(),
        ExtraUnresolved = g.ExtraUnresolved,
    };

    /// <summary>僅差の対象数(差が大きいほうの2%以下。同威力は含めない)。ルールで指定しなければ null。</summary>
    public IReadOnlyList<int>? NearTieTargets { get; init; }

    /// <summary>条件付きの追加攻撃(土遁の術の効果中の幻影野槌など)を含めた比較。追加攻撃のない比較は <see cref="Table"/> のまま。</summary>
    public IReadOnlyList<ComboGaugeExtraDiagnostic> Extras { get; init; } = [];

    /// <summary>追加攻撃を指定したのに、威力か範囲を読めなかった。</summary>
    public bool ExtraUnresolved { get; init; }
}

/// <param name="SingleUses">単体コンボ1回で発生する回数。</param>
/// <param name="AreaUses">範囲コンボ1回で発生する回数。</param>
/// <param name="HitsMultipleTargets">範囲攻撃か。範囲なら、すべての敵に命中する前提。</param>
public sealed record ComboGaugeExtraDiagnostic(
    uint ActionId, uint RequiresActionId, int Potency, bool HitsMultipleTargets, int SingleUses, int AreaUses, ComboTableDiagnostic Table, IReadOnlyList<int>? NearTieTargets);

public sealed record ComboGaugeSpenderDiagnostic(uint ActionId, int Cost, int Potency, bool HitsMultipleTargets, uint? FollowUpId, int? FollowUpPotency, bool FollowUpHitsMultipleTargets);

/// <param name="Rows">合計と、割る数(GCD 数かミリ秒)。判定に使った丸め前の値。</param>
public sealed record ComboTableDiagnostic(IReadOnlyList<int> EqualTargets, int? FirstHigher, IReadOnlyList<ComboRowDiagnostic> Rows)
{
    private const int RowLimit = 8;

    public static ComboTableDiagnostic? From(ComboTable? t) => t == null ? null : new(
        t.EqualTargets, t.FirstHigher,
        t.Rows.Take(RowLimit).Select(r => new ComboRowDiagnostic(r.Targets, r.SingleTotal, r.SingleDivisor, r.AreaTotal, r.AreaDivisor, r.Outcome)).ToList());
}

public sealed record ComboRowDiagnostic(
    int Targets, decimal SingleTotal, int SingleDivisor, decimal AreaTotal, int AreaDivisor, ComparisonOutcome Outcome);
