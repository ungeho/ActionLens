// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Diagnostics;

/// <summary>性能解析の診断情報。比較の根拠をたどれるよう、計算に使った値も入れる。</summary>
/// <param name="Healing">HP回復量とバリア量の推定。計算の入力、倍率、最小・最大、未検証の条件を含む。表示の設定にかかわらず出力する。</param>
/// <param name="SourceLanguage">解析した説明文の言語。クライアントの言語にかかわらず英語。</param>
public sealed record PerformanceDiagnostic(
    string SourceLanguage,
    int ClassJobId,
    int Level,
    PotencyStatus Status,
    bool HasUnlockCondition,
    bool? IsUnlocked,
    string RawDescription,
    string EvaluatedDescription,
    IReadOnlyList<PotencyComponentDiagnostic> Components,
    IReadOnlyList<DescriptionLine> UnsupportedLines,
    IReadOnlyList<ComparisonDiagnostic> Comparisons,
    TimelineDiagnostic Timeline,
    HealEstimate? Healing,
    IReadOnlyList<ComboDiagnostic> Combos)
{
    /// <summary>通常の範囲攻撃を 1.00 とした相対威力。対象のルールがない技では空。</summary>
    public IReadOnlyList<RelativeDiagnostic> Relative { get; init; } = [];

    /// <summary>現在の速度を反映した相当威力。<see cref="TimelineDiagnostic.Sustained"/> と同じ順。表示の設定にかかわらず出力する。</summary>
    public IReadOnlyList<SpeedAdjustedEffect> Speed { get; init; } = [];

    public static PerformanceDiagnostic From(PerformanceInfo info) => new(
        "en",
        info.Profile.ClassJobId,
        info.Profile.Level,
        info.Profile.Status,
        info.HasUnlockCondition,
        info.IsUnlocked,
        info.Profile.RawDescription,
        info.Profile.EvaluatedDescription,
        info.Profile.Components.Select(PotencyComponentDiagnostic.From).ToList(),
        info.Profile.Unsupported.ToList(),
        info.Comparisons.Select(ComparisonDiagnostic.From).ToList(),
        TimelineDiagnostic.From(info.Timeline),
        info.Healing,
        info.Combos.Select(ComboDiagnostic.From).ToList())
    {
        Relative = info.Relative.Select(RelativeDiagnostic.From).ToList(),
        Speed = info.Speed,
    };
}

/// <summary>相対威力。対象数ごとの値(1〜16体)、1次式、時間の根拠、前提と制約を残す。倍率は小数第4位まで。</summary>
/// <param name="BaselineUses">同じ時間に基準を使える回数。</param>
public sealed record RelativeDiagnostic(
    string RuleId,
    uint ActionId,
    uint BaselineActionId,
    IReadOnlyList<RelativeReason> Reasons,
    RelativeTimeBasis Basis,
    RelativeTimeSource TimeSource,
    decimal BaselineUses,
    decimal? BaselineGcdSeconds,
    decimal? ActionSeconds,
    bool ConsumesGcd,
    int? OwnRecast100ms,
    int MaxCharges,
    LinearDiagnostic BaselinePerUse,
    IReadOnlyList<RelativeScenarioDiagnostic> Scenarios,
    IReadOnlyList<RelativeConstraint> Constraints,
    Sourced<TickCount>? Ticks,
    Sourced<decimal>? TickInterval,
    string Evidence)
{
    /// <summary>基準がコンボなら、その1周。</summary>
    public RelativeBaselineComboDiagnostic? BaselineCombo { get; init; }

    /// <summary>直前に使う必要がある技。</summary>
    public IReadOnlyList<uint> After { get; init; } = [];

    /// <summary>倍率に含めない追加攻撃。</summary>
    public IReadOnlyList<RelativeOmission> Omitted { get; init; } = [];

    /// <summary>属性状態の中での比較なら、補正と行動時間の内訳。</summary>
    public RelativeStateInfo? State { get; init; }

    /// <summary>属性状態の中での比較なら、最大より少ないスタック数での結果(多い順)。まとめずに、スタック数ごとの全項目を残す。</summary>
    public IReadOnlyList<RelativeDiagnostic> LowerStacks { get; init; } = [];

    /// <summary>別の存在が攻撃する技なら、その種類、補正の概算(資料ごと)、根拠。倍率には掛けていない。</summary>
    public RelativePetInfo? Pet { get; init; }

    /// <summary>この技の指示で実行される攻撃。なければ 0。</summary>
    public uint OrderedActionId { get; init; }

    public static RelativeDiagnostic From(RelativePotencyResult r) => new(
        r.Rule.Id, r.ActionId, r.BaselineActionId, r.Reasons, r.Basis, r.TimeSource, decimal.Round(r.BaselineUses, 4), r.BaselineGcdSeconds, r.ActionSeconds,
        r.ConsumesGcd, r.OwnRecast100ms, r.MaxCharges, LinearDiagnostic.From(r.BaselinePerUse),
        r.Scenarios.Select(RelativeScenarioDiagnostic.From).ToList(), r.Constraints, r.Ticks, r.TickInterval, r.Rule.Evidence)
    {
        BaselineCombo = r.BaselineCombo is { } c ? new(c.ComboId, c.Steps, c.GcdCount, LinearDiagnostic.From(c.Cycle), c.Assumptions) : null,
        After = r.After,
        Omitted = r.Omitted,
        State = r.State,
        Pet = r.Pet,
        OrderedActionId = r.OrderedActionId,
        LowerStacks = r.LowerStacks.Select(From).ToList(),
    };
}

/// <param name="Cycle">1周の合計(丸めない)。</param>
public sealed record RelativeBaselineComboDiagnostic(
    string ComboId, IReadOnlyList<uint> Steps, int GcdCount, LinearDiagnostic Cycle, IReadOnlyList<Combos.ComboAssumption> Assumptions);

/// <param name="Asymptote">対象が多いときに近づく倍率。</param>
public sealed record RelativeScenarioDiagnostic(
    RelativeScenarioKind Kind, LinearDiagnostic Action, LinearDiagnostic Baseline, decimal? DirectMain, decimal? DirectAdditional, decimal? PerTick, int? Ticks,
    Sustained.ValueBasis? TickBasis, bool Constant, decimal? Asymptote, IReadOnlyList<RelativeRowDiagnostic> Rows)
{
    /// <summary>条件付きの威力なら、その条件(英語の説明文と数)。</summary>
    public RelativeScenarioCondition? Condition { get; init; }

    /// <summary>自動的に続く攻撃の合計なら、順番どおりの内訳。</summary>
    public IReadOnlyList<RelativeHit> Hits { get; init; } = [];

    public static RelativeScenarioDiagnostic From(RelativeScenario s) => new(
        s.Kind, LinearDiagnostic.From(s.Action), LinearDiagnostic.From(s.Baseline), s.DirectMain, s.DirectAdditional, s.PerTick, s.Ticks, s.TickBasis, s.IsConstant,
        s.Asymptote is { } a ? decimal.Round(a, 4) : null,
        s.Rows.Select(r => new RelativeRowDiagnostic(r.Targets, r.Action, r.Baseline, decimal.Round(r.Ratio, 4))).ToList())
    {
        Condition = s.Condition,
        Hits = s.Hits,
    };
}

public sealed record RelativeRowDiagnostic(int Targets, decimal Action, decimal Baseline, decimal Ratio);

/// <summary>着弾と継続効果。値ごとに根拠(basis)と出典(source)を持つ。不明な値は null。</summary>
/// <param name="Parts">HP換算に使う単位。実行主体、補正、tick の種別、乱数の規則を別々に持つ。</param>
public sealed record TimelineDiagnostic(
    IReadOnlyList<ValuePart> Parts,
    IReadOnlyList<SustainedDiagnostic> Sustained,
    IReadOnlyList<CombinedDiagnostic> Combined,
    IReadOnlyList<VarianceDiagnostic> Variances,
    IReadOnlyList<string> Issues)
{
    public static TimelineDiagnostic From(PotencyTimeline t) => new(
        t.Parts,
        t.Sustained.Select(SustainedDiagnostic.From).ToList(),
        t.Combined.Select(c => new CombinedDiagnostic(c.Immediate.Value, c.Immediate.Condition, c.Sustained.Component.Value, c.Total)).ToList(),
        t.Parts.Select(p => p.Variance).Distinct().Select(r => new VarianceDiagnostic(r, VarianceRules.HalfWidthPercent(r))).ToList(),
        t.Issues);
}

public sealed record SustainedDiagnostic(
    PotencyKind Kind,
    int PerTick,
    PotencyCondition? Condition,
    TickDelivery Delivery,
    SustainedActivation Activation,
    SustainedTermination Termination,
    Sourced<decimal>? IntervalSeconds,
    Sourced<int>? DurationSeconds,
    Sourced<TickCount>? Ticks,
    Sourced<EffectActor> Actor,
    IReadOnlyList<SelfModifier> Modifiers,
    PotencyTotal? BaseTotal,
    PotencyTotal? ModifiedTotal,
    IReadOnlyList<ExclusiveDiagnostic> ExclusiveUses)
{
    public static SustainedDiagnostic From(SustainedEffect s) => new(
        s.Component.Kind, s.Component.Value, s.Component.Condition, s.Delivery, s.Activation, s.Termination, s.IntervalSeconds,
        s.DurationSeconds, s.Ticks, s.Actor, s.Modifiers, s.BaseTotal, s.ModifiedTotal,
        s.ExclusiveUses.Select(e => new ExclusiveDiagnostic(e.Ticks, e.Finisher.Value, e.Total)).ToList());
}

public sealed record CombinedDiagnostic(int Immediate, PotencyCondition? ImmediateCondition, int PerTick, PotencyTotal Total);

public sealed record ExclusiveDiagnostic(Sourced<int> Ticks, int FinisherPotency, PotencyTotal Total);

/// <param name="HalfWidthPercent">乱数の幅(±%)。確定した値ではない。不明なら null。</param>
public sealed record VarianceDiagnostic(VarianceRule Rule, Sourced<decimal>? HalfWidthPercent);

/// <param name="FalloffText">説明文の減衰の表現。</param>
/// <param name="HitsInTotal">値を多段攻撃の合計とみなした場合の回数。個別の例外だけが持つ。</param>
/// <param name="GrantedByActionId">別のアクションの効果中に攻撃回数が変わる値のとき、その効果のアクション。</param>
/// <param name="MainTargetTotal">直接効果(威力・回復力)の、主対象への1回の使用の合計(1回分×攻撃回数。合計とみなした値はそのまま)。ほかの種類では null。</param>
/// <param name="RemainingRatio">正規化した、追加対象に残る割合。</param>
public sealed record PotencyComponentDiagnostic(
    PotencyKind Kind,
    int Value,
    PotencyCondition? Condition,
    bool IsAdditional,
    int Hits,
    int? HitsInTotal,
    string? FalloffText,
    FalloffForm? FalloffForm,
    decimal? RemainingRatio,
    bool FalloffInherited,
    int? DurationSeconds,
    BarrierBasis? BarrierBasis,
    string SourceLine,
    uint? GrantedByActionId,
    decimal? MainTargetTotal)
{
    public static PotencyComponentDiagnostic From(PotencyComponent c) => new(
        c.Kind, c.Value, c.Condition, c.IsAdditional, c.Hits, c.HitsInTotal, c.Falloff?.OriginalText, c.Falloff?.Form, c.Falloff?.RemainingRatio,
        c.FalloffInherited, c.DurationSeconds, c.BarrierBasis, c.SourceLine, c.GrantedByActionId,
        c.Kind is PotencyKind.Damage or PotencyKind.Heal && c.BarrierBasis == null ? PotencyCalculator.MainTarget(c) : null);
}

public sealed record ComparisonDiagnostic(
    string RuleId,
    ComparisonKind Kind,
    ComparisonMetric Metric,
    ComparisonStatus Status,
    IReadOnlyList<RuleCondition> Conditions,
    IReadOnlyList<ReasonEntry> Reasons,
    PotencyRounding Rounding,
    IReadOnlyList<StepDiagnostic> Baseline,
    IReadOnlyList<StepDiagnostic> Candidate,
    TableDiagnostic? Result,
    BonusDiagnostic? BonusScenario,
    ComparisonBasis? Basis,
    IReadOnlyList<VariantDiagnostic> Variants,
    ComparisonScope Scope,
    ComparisonPairing Pairing,
    IReadOnlyList<RuleNote> Notes,
    TrendDiagnostic? Linear)
{
    /// <summary>実戦向けの比較。ルールに指定がなければ出力しない(ほかの比較の出力を変えない)。</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PracticalDiagnostic? Practical { get; init; }

    public static ComparisonDiagnostic From(ComparisonResult r) => new(
        r.Rule.Id, r.Rule.Kind, r.Rule.Metric, r.Status, r.Rule.Conditions, r.Reasons, r.Rounding,
        r.Baseline.Select(StepDiagnostic.From).ToList(),
        r.Candidate.Select(StepDiagnostic.From).ToList(),
        r.Table == null ? null : TableDiagnostic.From(r.Table),
        r.Bonus is { } b
            ? new(b.BonusActionId, b.BonusPotency, b.AppliesToBaseline, b.AppliesToCandidate, TableDiagnostic.From(b.Table))
            : null,
        r.Rule.Basis,
        r.Variants.Select(v => new VariantDiagnostic(v.Condition, v.Baseline.Value, v.Candidate.Value, TableDiagnostic.From(v.Table))).ToList(),
        r.Rule.Scope,
        r.Rule.Pairing,
        r.Rule.Notes,
        r.Trend is { } t ? TrendDiagnostic.From(t, r.BaselineGcdCount, r.GcdCount) : null)
    {
        Practical = r.Practical is { } p ? PracticalDiagnostic.From(p) : null,
    };
}

/// <summary>実戦向けの比較。<see cref="Scenarios"/> の先頭が通常表示に使う場合。直接威力の結果は <see cref="ComparisonDiagnostic.Linear"/> のまま。</summary>
public sealed record PracticalDiagnostic(
    PracticalKind Kind, IReadOnlyList<PracticalReason> Reasons, IReadOnlyList<PracticalScenarioDiagnostic> Scenarios,
    RecastReductionDiagnostic? Reduction, DamageOverTimeDiagnostic? DamageOverTime, FollowUpDetail? FollowUp, IReadOnlyList<ExtraDiagnostic> Extras)
{
    public static PracticalDiagnostic From(PracticalComparison p) => new(
        p.Kind, p.Reasons,
        p.Scenarios.Select(s => new PracticalScenarioDiagnostic(s.Kind, TrendDiagnostic.From(s.Trend, 1, 1), s.State, s.Potencies?.Baseline, s.Potencies?.Candidate) { NearTieTargets = s.NearTieTargets }).ToList(),
        p.Reduction is { } r
            ? new(r.StateActionId, r.StateBonus, r.BonusOnBaseline, r.BonusOnCandidate,
                r.Reduced.Select(a => new ReducedActionDiagnostic(a.ActionId, a.Potency, a.RemainingRatio, a.HitsMultipleTargets, a.Recast100ms, a.ReductionSeconds, a.UsesPerBaseline, LinearDiagnostic.From(a.PerUse))).ToList(),
                PracticalComparison.UtilizationSteps.Select(u => new UtilizationDiagnostic(u, r.TrendAt(u).FirstHigher)).ToList())
            : null,
        p.DamageOverTime is { } d
            ? new(d.ActionId, d.PerTick, d.Ticks.Value, d.Ticks.Basis, d.Ticks.Source, d.Requirements, d.DirectOnlyFrom, d.EstimatedTicks, d.GuaranteedTicks, d.UpperFirstHigher)
            : null,
        p.FollowUp,
        p.Extras.Select(x => new ExtraDiagnostic(x.ActionId, x.RequiresActionId, x.Potency, x.HitsMultipleTargets, x.OnBaseline, x.OnCandidate, x.OnFiller, x.EnabledByCandidate)).ToList());
}

/// <summary>条件付きの追加攻撃(土遁の術の効果中の幻影野槌など)。回数は固定しない。</summary>
public sealed record ExtraDiagnostic(
    uint ActionId, uint RequiresActionId, int Potency, bool HitsMultipleTargets, bool OnBaseline, bool OnCandidate, bool OnFiller, bool EnabledByCandidate);

/// <param name="State">効果中の比較なら、その状態。</param>
public sealed record PracticalScenarioDiagnostic(PracticalScenarioKind Kind, TrendDiagnostic Linear, PracticalState? State, int? BaselinePotency, int? CandidatePotency)
{
    /// <summary>僅差の対象数(差が大きいほうの2%以下。同威力は含めない)。ルールで指定しなければ null。優劣の判定は <see cref="Linear"/> のまま。</summary>
    public IReadOnlyList<int>? NearTieTargets { get; init; }
}

/// <param name="Utilization">活用率(0〜1)ごとの、範囲が上回り始める対象数。</param>
public sealed record RecastReductionDiagnostic(
    uint? StateActionId, int StateBonus, bool BonusOnBaseline, bool BonusOnCandidate, IReadOnlyList<ReducedActionDiagnostic> Reduced,
    IReadOnlyList<UtilizationDiagnostic> Utilization);

public sealed record ReducedActionDiagnostic(
    uint ActionId, int Potency, decimal? RemainingRatio, bool HitsMultipleTargets, int Recast100ms, int ReductionSeconds, decimal UsesPerBaseline, LinearDiagnostic PerUse);

public sealed record UtilizationDiagnostic(decimal Rate, int? FirstHigher);

/// <param name="TickBasis">回数の根拠(説明文・実測・資料・仮定)。</param>
/// <param name="EstimatedTicks">継続時間 ÷ 間隔の見積もり(推定)。回数が実測でなく、見積もりと違うときだけ値がある。</param>
/// <param name="GuaranteedTicks">結論に使った回数(見積もりがあれば、少ないほう)。</param>
/// <param name="UpperFirstHigher">多いほうの回数の場合に、範囲が上回り始める対象数。</param>
public sealed record DamageOverTimeDiagnostic(
    uint ActionId, int PerTick, Sustained.TickCount Ticks, Sustained.ValueBasis TickBasis, string TickSource, IReadOnlyList<TickRequirement> Requirements, int? DirectOnlyFrom,
    int? EstimatedTicks, int GuaranteedTicks, int? UpperFirstHigher);

/// <param name="Recast100ms">シートの値(リキャストグループの時間)。</param>
/// <param name="CurrentRecastMs">ゲームから読んだ現在の値(同じグループの時間)。読めなければ null。</param>
/// <param name="Additional">減衰後の追加対象1体の値(回数を含む)。単体なら 0。</param>
/// <param name="GcdRecast100ms">GCD の間隔の基礎値。固有のリキャストを持つ技では 2.5秒とみなした値。</param>
/// <param name="OwnRecast100ms">技固有のリキャスト。なければ null。</param>
public sealed record StepDiagnostic(
    uint ActionId, int Count, int? Potency, decimal? RemainingRatio, bool HitsMultipleTargets, int Recast100ms, int? CurrentRecastMs,
    decimal? Main, decimal? Additional, bool ConsumesGcd, int? GcdRecast100ms, int? OwnRecast100ms, int MaxCharges, int? CurrentGcdMs)
{
    public static StepDiagnostic From(ResolvedStep s) =>
        new(s.ActionId, s.Count, s.Component?.Value, s.Component?.Falloff?.RemainingRatio, s.HitsMultipleTargets, s.Recast100ms, s.CurrentRecastMs,
            s.Component is { } c ? PotencyCalculator.MainTarget(c) : null,
            s.Component is { } a ? (s.HitsMultipleTargets ? PotencyCalculator.AdditionalTarget(a) : 0m) : null,
            s.ConsumesGcd, s.GcdRecast100ms, s.OwnRecast100ms, s.MaxCharges, s.CurrentGcdMs);
}

/// <summary>対象数ごとの値(1〜16体)。</summary>
public sealed record TableDiagnostic(IReadOnlyList<int> EqualTargets, int? FirstHigher, IReadOnlyList<ComparisonRow> Rows)
{
    public static TableDiagnostic From(ComparisonTable t) => new(t.EqualTargets, t.FirstHigher, t.Rows.ToList());
}

/// <summary>合計 = intercept + slope × 対象数。</summary>
public sealed record LinearDiagnostic(decimal Intercept, decimal Slope)
{
    public static LinearDiagnostic From(LinearTotal t) => new(t.Intercept, t.Slope);
}

/// <summary>1次式による対象数の判定。比べる側から見た結果で、探索の上限はない。</summary>
/// <param name="Crossover">差が 0 になる対象数(実数)。傾きが等しければ null。</param>
/// <param name="BaselinePerGcd">基準側を GCD 数で割った値。</param>
public sealed record TrendDiagnostic(
    LinearDiagnostic Baseline, LinearDiagnostic Candidate, LinearDiagnostic Difference, decimal? Crossover, int? EqualAt, bool EqualEverywhere,
    TargetRange? Higher, TargetRange? Lower, bool Reverses, int BaselineGcdCount, int CandidateGcdCount,
    LinearDiagnostic BaselinePerGcd, LinearDiagnostic CandidatePerGcd)
{
    public static TrendDiagnostic From(TargetCountTrend t, int baselineGcds, int candidateGcds) => new(
        LinearDiagnostic.From(t.Baseline), LinearDiagnostic.From(t.Candidate), LinearDiagnostic.From(t.Difference), t.Crossover, t.EqualAt,
        t.EqualEverywhere, t.Higher, t.Lower, t.Reverses, baselineGcds, candidateGcds,
        LinearDiagnostic.From(t.Baseline.Divide(baselineGcds)), LinearDiagnostic.From(t.Candidate.Divide(candidateGcds)));
}

/// <summary>状態や方向指定による威力を使った場合の結果。</summary>
public sealed record VariantDiagnostic(PotencyCondition Condition, int Baseline, int Candidate, TableDiagnostic Result);

public sealed record BonusDiagnostic(
    uint ActionId, int Potency, bool AppliesToBaseline, bool AppliesToCandidate, TableDiagnostic Result);
