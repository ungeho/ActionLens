// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Comparison;

/// <summary>比べる側(範囲など)から見た結果。</summary>
public enum ComparisonOutcome
{
    Lower,
    Equal,
    Higher,
}

public enum ComparisonStatus
{
    /// <summary>理論値どうしを、そのまま比べられる。</summary>
    Comparable,

    /// <summary>計算はできるが、時間などの条件が違うので、値だけでは優劣を言えない。</summary>
    Conditional,

    /// <summary>計算できない。数値も推奨も出さない。</summary>
    Indeterminate,
}

public enum ComparisonReason
{
    /// <summary>このレベルでは習得していない。</summary>
    NotLearnedAtLevel,

    /// <summary>ジョブクエスト等が未完了で、習得していない。</summary>
    NotUnlocked,

    /// <summary>ゲームデータにアクションがない。</summary>
    ActionNotFound,

    /// <summary>無条件の威力・回復力を1つに決められない。</summary>
    NoUniquePotency,

    /// <summary>威力に関わる行のうち、解釈できないものがある。</summary>
    UnsupportedEffect,

    /// <summary>単体か範囲かが分からない。</summary>
    UnknownArea,

    /// <summary>リキャストタイムが違う。</summary>
    DifferentRecast,

    /// <summary>GCD を共有しないアクションを含む。</summary>
    NotGlobalCooldown,

    /// <summary>リキャストを共有するはずのアクションが、共有していない。</summary>
    RecastNotShared,

    /// <summary>手順の GCD 数が違う。</summary>
    DifferentGcdCount,
}

/// <param name="Detail">どのアクションのことか。特定できない場合は 0。</param>
public sealed record ReasonEntry(ComparisonReason Reason, uint Detail = 0);

/// <summary>計算に使った、手順の1段階。</summary>
/// <param name="Component">使った値。威力を持たない手順(リリーの消費など)では null。</param>
/// <param name="Recast100ms">シートの値(リキャストグループの時間)。GCD の技では GCD の間隔、固有のリキャストを持つ技ではその時間。</param>
public sealed record ResolvedStep(uint ActionId, int Count, PotencyComponent? Component, bool HitsMultipleTargets, int Recast100ms)
{
    /// <summary>特性などを反映した現在のリキャスト(ミリ秒)。ゲームから読んだ値で、<see cref="Recast100ms"/> と同じグループの時間。読めなければ null。</summary>
    public int? CurrentRecastMs { get; init; }

    /// <summary>GCD を消費するか(2つ目のリキャストグループも見る)。</summary>
    public bool ConsumesGcd { get; init; }

    /// <summary>GCD の間隔の基礎値。固有のリキャストを持つ技では 2.5秒とみなす。GCD を消費しなければ null。</summary>
    public int? GcdRecast100ms { get; init; }

    /// <summary>技固有のリキャスト(チャージ式ならチャージ1回の回復時間)。なければ null。</summary>
    public int? OwnRecast100ms { get; init; }

    /// <summary>最大チャージ数。チャージ式でなければ 0。</summary>
    public int MaxCharges { get; init; }

    /// <summary>現在の GCD の間隔(ミリ秒)。固有のリキャストを持つ技では、読める値が固有のリキャストなので null。</summary>
    public int? CurrentGcdMs { get; init; }
}

public sealed record ComparisonRow(int Targets, decimal Baseline, decimal Candidate)
{
    public ComparisonOutcome Outcome =>
        Candidate > Baseline ? ComparisonOutcome.Higher
        : Candidate == Baseline ? ComparisonOutcome.Equal
        : ComparisonOutcome.Lower;
}

/// <summary>対象数ごとの結果。</summary>
public sealed record ComparisonTable(IReadOnlyList<ComparisonRow> Rows)
{
    public IReadOnlyList<int> EqualTargets => Rows.Where(r => r.Outcome == ComparisonOutcome.Equal).Select(r => r.Targets).ToList();

    /// <summary>比べる側が上回り始める対象数。調べた範囲で上回らなければ null。</summary>
    public int? FirstHigher => Rows.FirstOrDefault(r => r.Outcome == ComparisonOutcome.Higher)?.Targets;
}

/// <summary>追加の回復が発生する場合の結果。現在その状態かどうかは表さない。</summary>
/// <param name="BonusActionId">条件になる効果を付与するアクション。</param>
/// <param name="BonusPotency">対象1人あたりの追加回復力。</param>
public sealed record BonusScenario(
    uint BonusActionId, int BonusPotency, bool AppliesToBaseline, bool AppliesToCandidate, ComparisonTable Table);

/// <summary>条件付きの威力(状態、方向指定)を使った場合の結果。現在その条件を満たすかどうかは表さない。</summary>
/// <param name="Baseline">基準側の値。基準側にこの条件の値がなければ、無条件の値。</param>
/// <param name="Candidate">比べる側の値。扱いは <paramref name="Baseline"/> と同じ。</param>
public sealed record ConditionalVariant(
    PotencyCondition Condition, PotencyComponent Baseline, PotencyComponent Candidate, ComparisonTable Table)
{
    /// <summary>1次式による判定。探索の上限がない。</summary>
    public TargetCountTrend? Trend { get; init; }
}

public sealed record ComparisonResult(
    ComparisonRule Rule,
    int Level,
    ComparisonStatus Status,
    IReadOnlyList<ReasonEntry> Reasons,
    IReadOnlyList<ResolvedStep> Baseline,
    IReadOnlyList<ResolvedStep> Candidate,
    ComparisonTable? Table,
    BonusScenario? Bonus,
    PotencyRounding Rounding)
{
    public IReadOnlyList<ConditionalVariant> Variants { get; init; } = [];

    /// <summary>対象数についての1次式と、優劣が決まる整数の対象数。<see cref="Table"/> と同じ値で、探索の上限がない。計算できなければ null。</summary>
    public TargetCountTrend? Trend { get; init; }

    public int GcdCount => Candidate.Sum(s => s.Count);

    public int BaselineGcdCount => Baseline.Sum(s => s.Count);

    /// <summary>実戦向けの比較(リキャスト短縮、継続ダメージ)。ルールに指定がなければ null。<see cref="Trend"/>(直接威力)は変えない。</summary>
    public PracticalComparison? Practical { get; init; }
}

/// <summary>ルールに従って、理論威力・理論回復力を比べる。使うべきアクションの推奨はしない。</summary>
/// <param name="sustained">継続ダメージを含む実戦向けの比較に使う。省略すると、その比較だけを計算しない。</param>
/// <param name="combos">派生技の比較で、代わりに使える攻撃(基本コンボ)を求める。なければ、その比較は計算しない。</param>
public sealed partial class ComparisonEngine(
    ComparisonRuleSet rules, PotencyRepository potencies, AreaResolver areas, SustainedResolver? sustained = null, Combos.ComboEngine? combos = null)
{
    /// <summary>調べる対象数の上限。これを超える対象数については何も言わない。</summary>
    public const int MaximumTargets = 16;

    /// <summary>表示中のアクションに関係する比較を、すべて計算する。</summary>
    public IReadOnlyList<ComparisonResult> Compare(
        uint displayedActionId, ComparisonContext context, PotencyRounding rounding = PotencyRounding.Exact) =>
        rules.Rules
            .Where(r => r.Jobs.Contains(context.ClassJobId))
            .Where(r => (r.ShowOn ?? r.Baseline.Concat(r.Candidate).SelectMany(s => s.Series)).Contains(displayedActionId))
            .Select(r => Evaluate(r, context, rounding))
            // アップグレード前のアクションなど、現在のレベルで使わないものには出さない。
            .Where(r => r.Status == ComparisonStatus.Indeterminate
                || r.Baseline.Concat(r.Candidate).Any(s => s.ActionId == displayedActionId))
            .ToList();

    public ComparisonResult Evaluate(ComparisonRule rule, ComparisonContext context, PotencyRounding rounding = PotencyRounding.Exact)
    {
        var reasons = new List<ReasonEntry>();
        var baseline = rule.Baseline.Select(s => Resolve(s, rule, context, reasons)).OfType<ResolvedStep>().ToList();
        var candidate = rule.Candidate.Select(s => Resolve(s, rule, context, reasons)).OfType<ResolvedStep>().ToList();

        // 複数 GCD の比較では、威力のない手順(リリーの消費)があってもよい。両側とも値がないなら比べられない。
        // 継続ダメージの比較で、比べる側が継続ダメージだけの技(土遁の術)なら、直接威力 0 として比べる。
        var dotOnlyCandidate = rule.Practical is { Kind: PracticalKind.DamageOverTime } && candidate is [{ Component: null } only]
            && potencies.Get(only.ActionId, context.ClassJobId, context.Level)!.Has(PotencyKind.DamageOverTime);
        if (reasons.Count == 0 && (baseline.All(s => s.Component == null) || (candidate.All(s => s.Component == null) && !dotOnlyCandidate)))
        {
            reasons.Add(new(ComparisonReason.NoUniquePotency));
        }

        if (reasons.Count > 0)
        {
            return new(rule, context.Level, ComparisonStatus.Indeterminate, reasons, baseline, candidate, null, null, rounding);
        }

        var steps = baseline.Concat(candidate).ToList();
        reasons.AddRange(CheckTiming(rule, steps));

        // 使用1回あたりの比較では、固有のリキャストが違うのは前提なので、GCD の間隔だけを比べる。
        if (rule.Scope == ComparisonScope.PerUse
                ? steps.Select(s => s.GcdRecast100ms).Distinct().Count() > 1
                : steps.Select(s => s.Recast100ms).Distinct().Count() > 1)
        {
            reasons.Add(new(ComparisonReason.DifferentRecast));
        }

        if (baseline.Sum(s => s.Count) != candidate.Sum(s => s.Count))
        {
            reasons.Add(new(ComparisonReason.DifferentGcdCount));
        }

        return new(
            rule,
            context.Level,
            reasons.Count == 0 ? ComparisonStatus.Comparable : ComparisonStatus.Conditional,
            reasons,
            baseline,
            candidate,
            BuildTable(baseline, candidate, 0, 0, rounding),
            ResolveBonus(rule, context, baseline, candidate, rounding),
            rounding)
        {
            Variants = ResolveVariants(rule, context, baseline, candidate, rounding),
            Trend = new TargetCountTrend(LinearTotal.Of(baseline, rounding), LinearTotal.Of(candidate, rounding)),
            Practical = rule.Practical is { } practical ? WithNearTie(rule, ResolvePractical(practical, rule, context, baseline[0], candidate[0], rounding)) : null,
        };
    }

    /// <summary>僅差を示すルールなら、場合ごとに僅差の対象数を加える(優劣の判定は変えない)。</summary>
    private static PracticalComparison WithNearTie(ComparisonRule rule, PracticalComparison practical) => !rule.NearTie ? practical : practical with
    {
        Scenarios = practical.Scenarios.Select(s => s with { NearTieTargets = Comparison.NearTie.Targets(s.Trend) }).ToList(),
    };

    /// <summary>根拠に応じて、同じ選択肢として扱えるかを確かめる。</summary>
    private IEnumerable<ReasonEntry> CheckTiming(ComparisonRule rule, IReadOnlyList<ResolvedStep> steps)
    {
        var facts = steps.Select(s => potencies.Catalog.Find(s.ActionId)!).ToList();
        if (rule.Basis == ComparisonBasis.SharedRecast)
        {
            return facts.Select(f => f.CooldownGroup).Distinct().Count() > 1 ? [new(ComparisonReason.RecastNotShared)] : [];
        }

        // 同じリソースを使うアビリティどうしは、GCD でなくてよい。
        return rule.Basis == ComparisonBasis.SharedResource && facts.All(f => !f.ConsumesGcd)
            ? []
            : facts.Where(f => !f.ConsumesGcd).Select(f => new ReasonEntry(ComparisonReason.NotGlobalCooldown, f.Id));
    }

    /// <summary>状態や方向指定で変わる威力ごとに、比べ直す。同じ条件が両側にあれば、両方に当てはめる。</summary>
    private IReadOnlyList<ConditionalVariant> ResolveVariants(
        ComparisonRule rule, ComparisonContext context, IReadOnlyList<ResolvedStep> baseline, IReadOnlyList<ResolvedStep> candidate, PotencyRounding rounding)
    {
        if (rule is not { Kind: ComparisonKind.TargetCount, Metric: ComparisonMetric.Damage })
        {
            return [];
        }

        var (own, other) = (Conditional(baseline[0]), Conditional(candidate[0]));
        return own.Concat(other).Select(c => c.Condition!).Distinct()
            .Select(condition =>
            {
                var b = own.FirstOrDefault(c => c.Condition == condition) ?? baseline[0].Component!;
                var a = other.FirstOrDefault(c => c.Condition == condition) ?? candidate[0].Component!;
                ResolvedStep[] left = [baseline[0] with { Component = b }];
                ResolvedStep[] right = [candidate[0] with { Component = a }];
                return new ConditionalVariant(condition, b, a, BuildTable(left, right, 0, 0, rounding))
                {
                    Trend = new TargetCountTrend(LinearTotal.Of(left, rounding), LinearTotal.Of(right, rounding)),
                };
            })
            .ToList();

        List<PotencyComponent> Conditional(ResolvedStep step) => potencies.Get(step.ActionId, context.ClassJobId, context.Level)!.Components
            .Where(c => c is { Kind: PotencyKind.Damage, IsAdditional: false, Condition.Kind: PotencyConditionKind.State or PotencyConditionKind.Positional }
                && !rule.IgnoredConditions.Contains(c.Condition.Text))
            .ToList();
    }

    /// <inheritdoc cref="ActionSeries.Select"/>
    public (ActionFacts? Action, ReasonEntry? Problem) SelectAction(IReadOnlyList<uint> series, ComparisonContext context) =>
        ActionSeries.Select(potencies.Catalog, series, context);

    private ResolvedStep? Resolve(RuleStep step, ComparisonRule rule, ComparisonContext context, List<ReasonEntry> reasons)
    {
        var (facts, problem) = SelectAction(step.Series, context);
        if (facts == null)
        {
            reasons.Add(problem!);
            return null;
        }

        var kind = rule.Metric == ComparisonMetric.Damage ? PotencyKind.Damage : PotencyKind.Heal;
        var profile = potencies.Get(facts.Id, context.ClassJobId, context.Level)!;
        if (profile.Status is PotencyStatus.Partial or PotencyStatus.Unsupported or PotencyStatus.NoDescription)
        {
            reasons.Add(new(ComparisonReason.UnsupportedEffect, facts.Id));
            return null;
        }

        var component = profile.FindPrimary(kind);

        // 継続ダメージの比較では、直接の威力がなく継続ダメージだけの技(土遁の術)も、直接威力 0 として比べる。
        var dotOnly = rule.Practical is { Kind: PracticalKind.DamageOverTime } && kind == PotencyKind.Damage
            && !profile.Has(PotencyKind.Damage) && profile.Has(PotencyKind.DamageOverTime);
        if (component == null && !dotOnly && (rule.Kind != ComparisonKind.Sequence || profile.Has(kind)))
        {
            reasons.Add(new(ComparisonReason.NoUniquePotency, facts.Id));
            return null;
        }

        var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
        if (component != null && component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special)
        {
            reasons.Add(new(ComparisonReason.UnknownArea, facts.Id));
            return null;
        }

        var multiple = component?.Falloff != null || shape != AreaShape.SingleTarget;
        var current = context.CurrentRecastMs(facts.Id);
        return new(facts.Id, step.Count, component, multiple, facts.Recast100ms)
        {
            CurrentRecastMs = current,
            ConsumesGcd = facts.ConsumesGcd,
            GcdRecast100ms = facts.GcdRecast100ms,
            OwnRecast100ms = facts.OwnRecast100ms,
            MaxCharges = facts.MaxCharges,
            CurrentGcdMs = facts.RecastIsGcd ? current : null,
        };
    }

    private static ComparisonTable BuildTable(
        IReadOnlyList<ResolvedStep> baseline, IReadOnlyList<ResolvedStep> candidate, int baselineBonus, int candidateBonus, PotencyRounding rounding)
    {
        return new(Enumerable.Range(1, MaximumTargets)
            .Select(n => new ComparisonRow(n, Sum(baseline, n, baselineBonus), Sum(candidate, n, candidateBonus)))
            .ToList());

        decimal Sum(IReadOnlyList<ResolvedStep> steps, int targets, int bonus) => steps
            .Where(s => s.Component != null)
            .Sum(s => s.Count * (PotencyCalculator.Total(s.Component!, targets, s.HitsMultipleTargets, rounding)
                + (bonus * (s.HitsMultipleTargets ? targets : 1))));
    }

    /// <summary>
    /// 追加回復の条件付きの結果を作る。対象になるアクションは、説明文に書かれた名前で判断する。
    /// </summary>
    private BonusScenario? ResolveBonus(
        ComparisonRule rule, ComparisonContext context, IReadOnlyList<ResolvedStep> baseline, IReadOnlyList<ResolvedStep> candidate, PotencyRounding rounding)
    {
        if (rule.BonusHealActionId is not { } bonusId || SelectAction([bonusId], context).Action == null
            || potencies.Get(bonusId, context.ClassJobId, context.Level) is not { Status: PotencyStatus.Parsed } profile
            || profile.Components.Where(c => c is { Kind: PotencyKind.Heal, Condition.Kind: PotencyConditionKind.Triggered }).ToList() is not [var bonus])
        {
            return null;
        }

        var appliesToBaseline = Applies(baseline);
        var appliesToCandidate = Applies(candidate);
        return appliesToBaseline || appliesToCandidate
            ? new(bonusId, bonus.Value, appliesToBaseline, appliesToCandidate,
                BuildTable(baseline, candidate, appliesToBaseline ? bonus.Value : 0, appliesToCandidate ? bonus.Value : 0, rounding))
            : null;

        bool Applies(IReadOnlyList<ResolvedStep> steps) =>
            steps.All(s => TriggerActionNames(bonus.Condition!.Text).Contains(potencies.Catalog.Find(s.ActionId)!.EnglishName));
    }

    /// <summary>「… upon receiving HP recovery via Medica, Medica III, Cure III, or Afflatus Rapture」の名前を取り出す。</summary>
    internal static IReadOnlySet<string> TriggerActionNames(string triggerText)
    {
        const string marker = " via ";
        var start = triggerText.IndexOf(marker, StringComparison.Ordinal);
        return start < 0
            ? new HashSet<string>()
            : triggerText[(start + marker.Length)..]
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(n => n.StartsWith("or ", StringComparison.Ordinal) ? n[3..] : n)
                .ToHashSet(StringComparer.Ordinal);
    }
}
