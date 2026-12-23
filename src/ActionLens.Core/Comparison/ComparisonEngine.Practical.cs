// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Comparison;

/// <summary>実戦向けの比較(リキャスト短縮、継続ダメージ)。値はすべて、現在の有効レベルの説明文とシートから読む。</summary>
public sealed partial class ComparisonEngine
{
    private PracticalComparison ResolvePractical(
        PracticalSpec spec, ComparisonRule rule, ComparisonContext context, ResolvedStep baseline, ResolvedStep candidate, PotencyRounding rounding) =>
        spec.Kind switch
        {
            PracticalKind.RecastReduction => ResolveRecastReduction(spec, rule, context, baseline, candidate, rounding),
            PracticalKind.StateVariants => ResolveStateVariants(spec, context, baseline, candidate, rounding),
            PracticalKind.FollowUpGcd => ResolveFollowUpGcd(spec, context, baseline, candidate, rounding),
            _ => ResolveDamageOverTime(spec, context, baseline, candidate, rounding),
        };

    /// <summary>
    /// 両側の説明文にある、状態の効果中の威力で比べる(ディヴァインマイトなど)。状態はルールに書いた順(説明文で優先される順)。
    /// ルールのすべての状態について、両側の説明文に効果中の威力がなければ計算しない(片側を通常の威力で補ったり、一部の状態だけで比べたりしない)。
    /// </summary>
    private PracticalComparison ResolveStateVariants(
        PracticalSpec spec, ComparisonContext context, ResolvedStep baseline, ResolvedStep candidate, PotencyRounding rounding)
    {
        var scenarios = new List<PracticalScenario>();
        foreach (var state in spec.States)
        {
            var b = StateComponent(baseline, state.Condition);
            var c = StateComponent(candidate, state.Condition);
            if (b == null && c == null)
            {
                var notLearned = state.Source is { } source
                    && SelectAction([source], context).Problem is { Reason: ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked };
                return new(PracticalKind.StateVariants, [], [notLearned ? PracticalReason.NotApplicableAtLevel : PracticalReason.StateNotFound]);
            }

            if (b == null || c == null)
            {
                return new(PracticalKind.StateVariants, [], [PracticalReason.StateIncomplete]);
            }

            ResolvedStep[] left = [baseline with { Component = b }];
            ResolvedStep[] right = [candidate with { Component = c }];
            scenarios.Add(new(PracticalScenarioKind.StateActive, new TargetCountTrend(LinearTotal.Of(left, rounding), LinearTotal.Of(right, rounding)))
            {
                State = state,
                Potencies = (Main(left[0].Component!), Main(right[0].Component!)),
            });
        }

        return new(PracticalKind.StateVariants, scenarios, []);

        PotencyComponent? StateComponent(ResolvedStep step, string condition) => potencies.Get(step.ActionId, context.ClassJobId, context.Level)!.Components
            .FirstOrDefault(x => x is { Kind: PotencyKind.Damage, IsAdditional: false, Condition: { Kind: PotencyConditionKind.State } k } && k.Text == condition);
    }

    /// <summary>
    /// 基準側の「Reduces the recast time of both A and B by Ns」を読み、A・B の使用回数が増える分の威力を基準側に加える。
    /// 基準側を使える状態(オーバーヒートなど)が単体ウェポンスキルの威力を上げるなら、その値も加える(説明文の威力には含まれない)。
    /// </summary>
    private PracticalComparison ResolveRecastReduction(
        PracticalSpec spec, ComparisonRule rule, ComparisonContext context, ResolvedStep baseline, ResolvedStep candidate, PotencyRounding rounding)
    {
        var fail = (PracticalReason reason) => new PracticalComparison(PracticalKind.RecastReduction, [], [reason]);
        var description = potencies.Get(baseline.ActionId, context.ClassJobId, context.Level)!.EvaluatedDescription;
        if (ReductionPattern().Match(description) is not { Success: true } match)
        {
            return fail(PracticalReason.DescriptionMismatch);
        }

        var names = match.Groups["names"].Value.Split([", and ", ", ", " and "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var seconds = int.Parse(match.Groups["seconds"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var reduced = new List<ReducedAction>();
        foreach (var step in spec.ReducedActions)
        {
            // 未習得は解析の失敗と分ける(このレベルでは前提がないだけ)。
            var (found, problem) = SelectAction(step.Series, context);
            if (found == null && problem is { Reason: ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked })
            {
                return fail(PracticalReason.NotApplicableAtLevel);
            }

            if (found is not { } facts
                || potencies.Get(facts.Id, context.ClassJobId, context.Level) is not { Status: PotencyStatus.Parsed } profile
                || profile.FindPrimary(PotencyKind.Damage) is not { } component)
            {
                return fail(PracticalReason.ReducedActionUnavailable);
            }

            var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
            if (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special)
            {
                return fail(PracticalReason.ReducedActionUnavailable);
            }

            var multiple = component.Falloff != null || shape != AreaShape.SingleTarget;
            var recast = facts.OwnRecast100ms ?? facts.Recast100ms;
            if (recast <= 0)
            {
                return fail(PracticalReason.ReducedActionUnavailable);
            }

            var perUse = LinearTotal.Of([new ResolvedStep(facts.Id, 1, component, multiple, facts.Recast100ms)], rounding);
            reduced.Add(new(facts.Id, seconds, recast, Main(component), component.Falloff?.RemainingRatio, multiple, perUse));
        }

        // 説明文に書かれたアクションと、ルールのアクションが同じであることを確かめる(レベルで名前が変わる)。
        if (!names.SetEquals(reduced.Select(r => potencies.Catalog.Find(r.ActionId)!.EnglishName)))
        {
            return fail(PracticalReason.DescriptionMismatch);
        }

        var bonus = 0;
        var (onBaseline, onCandidate) = (false, false);
        if (spec.StateActionId is { } stateId)
        {
            if (SelectAction([stateId], context).Action == null
                || StateBonusPattern().Match(potencies.Get(stateId, context.ClassJobId, context.Level)!.EvaluatedDescription) is not { Success: true } state)
            {
                return fail(PracticalReason.StateBonusNotFound);
            }

            bonus = int.Parse(state.Groups["value"].Value, System.Globalization.CultureInfo.InvariantCulture);
            onBaseline = IsSingleTargetWeaponskill(baseline, context);
            onCandidate = IsSingleTargetWeaponskill(candidate, context);
        }

        var detail = new RecastReductionDetail(
            spec.StateActionId, bonus, onBaseline, onCandidate, reduced,
            LinearTotal.Of([baseline], rounding), LinearTotal.Of([candidate], rounding));
        return new(
            PracticalKind.RecastReduction,
            [
                new(PracticalScenarioKind.RecastFullUse, detail.TrendAt(1m)),
                new(PracticalScenarioKind.RecastSingleHit, detail.TrendAt(1m, abilitiesHitAll: false)),
                new(PracticalScenarioKind.RecastNoUse, detail.TrendAt(0m)),
            ],
            [])
        {
            Reduction = detail,
        };
    }

    /// <summary>
    /// 比べる側の継続ダメージを、既存の継続効果の計算(<see cref="SustainedResolver"/>)の回数で加える。
    /// 対象数ごとに、上回るのに必要な最小の回数も求める(敵が途中で倒れる場合の目安)。
    /// </summary>
    private PracticalComparison ResolveDamageOverTime(PracticalSpec spec, ComparisonContext context, ResolvedStep baseline, ResolvedStep candidate, PotencyRounding rounding)
    {
        var fail = (PracticalReason reason) => new PracticalComparison(PracticalKind.DamageOverTime, [], [reason]);
        if (sustained == null)
        {
            return fail(PracticalReason.SustainedUnavailable);
        }

        if (potencies.Get(baseline.ActionId, context.ClassJobId, context.Level)!.Has(PotencyKind.DamageOverTime))
        {
            return fail(PracticalReason.BaselineHasDamageOverTime);
        }

        var timeline = sustained.Resolve(potencies.Get(candidate.ActionId, context.ClassJobId, context.Level)!);
        if (timeline.Sustained.Where(s => s.Component.Kind == PotencyKind.DamageOverTime).ToList() is not [var effect]
            || effect.Component.Condition != null)
        {
            return fail(PracticalReason.NoSustainedEffect);
        }

        if (effect.Ticks is not { } ticks || effect.Modifiers.Count > 0 || effect.ExclusiveUses.Count > 0)
        {
            return fail(PracticalReason.UnsupportedSustained);
        }

        var perTick = effect.Component.Value;
        var (direct, other) = (LinearTotal.Of([candidate], rounding), LinearTotal.Of([baseline], rounding));

        // 継続ダメージは、直接攻撃が命中した敵すべてに付く。単体の技なら主対象だけ。
        LinearTotal WithTicks(int count) => candidate.HitsMultipleTargets
            ? new(direct.Intercept, direct.Slope + (perTick * count))
            : new(direct.Intercept + (perTick * count), direct.Slope);

        // 回数が実測でなければ、継続時間 ÷ 間隔の見積もり(推定)と比べる(土遁の術の 資料7回 と 推定6回 など)。
        // 違えば、少ないほうの回数で結論を出す(どちらも確かめていないので、多いほうを前提にしない)。
        int? estimated = effect.DurationSeconds is { } duration && effect.IntervalSeconds is { Value: > 0 } interval
            ? (int)decimal.Floor(duration.Value / interval.Value)
            : null;
        if (estimated == ticks.Value.Minimum || ticks.Basis == ValueBasis.Measured)
        {
            estimated = null;
        }

        var guaranteed = estimated is { } low ? Math.Min(low, ticks.Value.Minimum) : ticks.Value.Minimum;
        var requirements = Enumerable.Range(1, MaximumTargets).Select(n =>
        {
            // 必要な回数 t: direct(N) + t × perTick × 命中数 > other(N)。
            var per = perTick * (candidate.HitsMultipleTargets ? n : 1);
            var gap = other.At(n) - direct.At(n);
            var needed = gap < 0 ? 0 : (int)decimal.Floor(gap / per) + 1;
            int? equal = gap >= 0 && gap % per == 0 ? (int)(gap / per) : null;
            return new TickRequirement(n, needed, equal, needed <= guaranteed);
        }).ToList();

        if (ResolveExtras(spec, context, baseline, candidate, []) is not { } extras)
        {
            return fail(PracticalReason.ExtraUnresolved);
        }

        var detail = new DamageOverTimeDetail(
            candidate.ActionId, perTick, ticks, effect.IntervalSeconds, effect.DurationSeconds, requirements,
            new TargetCountTrend(other, direct).FirstHigher)
        {
            EstimatedTicks = estimated,
            UpperFirstHigher = estimated is { } e ? new TargetCountTrend(other, WithTicks(Math.Max(e, ticks.Value.Minimum))).FirstHigher : null,
        };
        return new(PracticalKind.DamageOverTime, [new(PracticalScenarioKind.FullDuration, new TargetCountTrend(other, WithTicks(guaranteed)))], [])
        {
            DamageOverTime = detail,
            Extras = extras,
        };
    }

    /// <summary>
    /// 派生技を含めて、同じ GCD 数で比べる。派生技の状態を付与する側は「本体 + 派生技1回」、もう一方は「本体 + 代わりの攻撃1GCD」。
    /// 代わりの攻撃は基本コンボの1GCDあたりの平均で、1次式には単体コンボの平均を使い、対象数ごとに範囲コンボも含めた結論と食い違わないことを確かめる。
    /// 派生技を使う側も、代わりの攻撃のほうが高い対象数ではそちらを使う(派生技の状態は近接のウェポンスキルで消えるので、両方は数えない)。
    /// </summary>
    private PracticalComparison ResolveFollowUpGcd(PracticalSpec spec, ComparisonContext context, ResolvedStep baseline, ResolvedStep candidate, PotencyRounding rounding)
    {
        var fail = (PracticalReason reason) => new PracticalComparison(PracticalKind.FollowUpGcd, [], [reason]);
        var follows = new List<(ActionFacts Facts, PotencyComponent Component, bool Multiple, string Status)>();
        foreach (var step in spec.FollowUps)
        {
            var (facts, problem) = SelectAction(step.Series, context);
            if (facts == null)
            {
                if (problem is { Reason: ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked })
                {
                    continue;
                }

                return fail(PracticalReason.FollowUpUnavailable);
            }

            var profile = potencies.Get(facts.Id, context.ClassJobId, context.Level)!;
            var status = FollowUpConditionPattern().Match(profile.EvaluatedDescription) is { Success: true } m ? m.Groups["status"].Value : null;
            var component = profile.Status == PotencyStatus.Parsed ? profile.FindPrimary(PotencyKind.Damage) : null;
            var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
            if (status == null || component == null || !facts.ConsumesGcd || (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special))
            {
                return fail(PracticalReason.FollowUpUnavailable);
            }

            follows.Add((facts, component, component.Falloff != null || shape != AreaShape.SingleTarget, status));
        }

        // 派生技をまだ習得していなければ、このレベルでは前提がない(解析の失敗ではない)。
        if (follows.Count == 0)
        {
            return fail(PracticalReason.NotApplicableAtLevel);
        }

        // どちらの側が派生技の状態を付与するか。習得済みの派生技があるのに、どちらの説明文にも付与の記載がなければ、解析の失敗として扱う。
        var statuses = follows.Select(f => f.Status).Distinct().ToList();
        bool Grants(ResolvedStep step) => statuses.Any(s => Regex.IsMatch(
            potencies.Get(step.ActionId, context.ClassJobId, context.Level)!.EvaluatedDescription, $@"Grants (?:a stack of |\d+ stacks of )?{Regex.Escape(s)}"));
        var (byBaseline, byCandidate) = (Grants(baseline), Grants(candidate));
        if (byBaseline == byCandidate)
        {
            return fail(PracticalReason.FollowUpUnavailable);
        }

        var granting = byBaseline ? baseline : candidate;
        var grantText = potencies.Get(granting.ActionId, context.ClassJobId, context.Level)!.EvaluatedDescription;
        var usable = follows.Where(f => Regex.IsMatch(grantText, $@"Grants (?:a stack of |\d+ stacks of )?{Regex.Escape(f.Status)}")).ToList();
        var follow = usable.MaxBy(f => PotencyCalculator.MainTarget(f.Component));

        // 代わりの攻撃。基本コンボを計算できなければ、派生技の比較もしない。
        if (combos?.FindRule(spec.FillerCombo ?? string.Empty) is not { } fillerRule
            || combos.Evaluate(fillerRule, context) is not { IsDetermined: true, Pairs: [{ PerTime: null } pair] } filler)
        {
            return fail(PracticalReason.FillerUnavailable);
        }

        // 派生技の GCD の間隔が、代わりの攻撃と同じでなければ、同じ GCD 数では比べられない。
        if (pair.Single.Steps.Concat(filler.Area!.Steps).Select(s => s.Recast100ms).Distinct().ToList() is not [var pace] || follow.Facts.GcdRecast100ms != pace)
        {
            return fail(PracticalReason.FollowUpUnavailable);
        }

        var single = pair.Single.Total(1) / pair.Single.GcdCount;
        var (a1, a2) = (filler.Area.Total(1) / filler.Area.GcdCount, filler.Area.Total(2) / filler.Area.GcdCount);
        var area = new LinearTotal(a1 - (a2 - a1), a2 - a1);
        // 派生技も、攻撃回数と減衰を含めた値(手順の1次式と同じ計算)。
        var followTotal = LinearTotal.Of([new ResolvedStep(follow.Facts.Id, 1, follow.Component, follow.Multiple, follow.Facts.Recast100ms)], rounding);
        var (directBaseline, directCandidate) = (LinearTotal.Of([baseline], rounding), LinearTotal.Of([candidate], rounding));

        var areaNames = filler.Area.Steps.Select(s => potencies.Catalog.Find(s.ActionId)?.EnglishName).OfType<string>().ToList();
        if (ResolveExtras(spec, context, baseline, candidate, areaNames) is not { } extras)
        {
            return fail(PracticalReason.ExtraUnresolved);
        }

        var scenarios = new List<PracticalScenario>();
        foreach (var extra in extras.Prepend(null))
        {
            var extraBaseline = extra is { OnBaseline: true } ? extra.PerUse : new LinearTotal(0, 0);
            var extraCandidate = extra is { OnCandidate: true } ? extra.PerUse : new LinearTotal(0, 0);

            // 範囲コンボで追加攻撃が発生するなら、1周に1回、代わりの攻撃に加える。
            var areaExtra = extra is { OnFiller: true } ? extra.PerUse.Divide(filler.Area.GcdCount) : new LinearTotal(0, 0);
            var constant = new LinearTotal(single, 0);
            var (b, c) = byBaseline
                ? (directBaseline + extraBaseline + followTotal, directCandidate + extraCandidate + constant)
                : (directBaseline + extraBaseline + constant, directCandidate + extraCandidate + followTotal);
            var trend = new TargetCountTrend(b, c);
            for (var n = 1; n <= MaximumTargets; n++)
            {
                var alternative = Math.Max(single, (area + areaExtra).At(n));
                var withFollow = Math.Max(followTotal.At(n), alternative);
                var (bn, cn) = byBaseline
                    ? ((directBaseline + extraBaseline).At(n) + withFollow, (directCandidate + extraCandidate).At(n) + alternative)
                    : ((directBaseline + extraBaseline).At(n) + alternative, (directCandidate + extraCandidate).At(n) + withFollow);
                if (Math.Sign(cn - bn) != Math.Sign(trend.Difference.At(n)))
                {
                    return fail(PracticalReason.FillerChangesConclusion);
                }
            }

            scenarios.Add(new(extra == null ? PracticalScenarioKind.FollowUpUsed : PracticalScenarioKind.FollowUpWithExtra, trend));
        }

        return new(PracticalKind.FollowUpGcd, scenarios, [])
        {
            FollowUp = new(byBaseline, follow.Facts.Id, Main(follow.Component), follow.Multiple, usable.Select(u => u.Facts.Id).ToList(), fillerRule.Id, single, area),
            Extras = extras,
        };
    }

    /// <summary>
    /// 条件付きの追加攻撃。追加攻撃か前提のアクションを習得していなければ含めない。習得しているのに威力を読めなければ null(計算しない)。
    /// どの技で発生するかは、追加攻撃の説明文に書かれた英語名で決める。<paramref name="fillerNames"/> は代わりの攻撃(範囲コンボ)の技の名前。
    /// </summary>
    private List<ExtraDetail>? ResolveExtras(PracticalSpec spec, ComparisonContext context, ResolvedStep baseline, ResolvedStep candidate, IReadOnlyList<string> fillerNames)
    {
        var result = new List<ExtraDetail>();
        foreach (var extra in spec.Extras)
        {
            var (facts, problem) = SelectAction(extra.Series, context);
            if (facts == null && problem is { Reason: ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked })
            {
                continue;
            }

            if (SelectAction([extra.Requires], context).Action == null)
            {
                continue;
            }

            // 追加攻撃の威力は「発生したとき」の条件付き(Triggered)なので、条件を問わず1つに決まる威力を使う。
            var profile = facts == null ? null : potencies.Get(facts.Id, context.ClassJobId, context.Level);
            var component = profile is { Status: PotencyStatus.Parsed }
                && profile.Components.Where(c => c is { Kind: PotencyKind.Damage, IsAdditional: false }).ToList() is [var single]
                ? single
                : null;
            if (facts == null || component == null)
            {
                return null;
            }

            var text = profile!.EvaluatedDescription;
            // 前提のアクションの名前(「while Doton is active」)は、発生させる技として数えない。
            bool Named(uint id) => id != extra.Requires && potencies.Catalog.Find(id)?.EnglishName is { } name
                && Regex.IsMatch(text, $@"\b{Regex.Escape(name)}\b");
            var (onBaseline, onCandidate) = (Named(baseline.ActionId), Named(candidate.ActionId));
            var onFiller = fillerNames.Any(n => Regex.IsMatch(text, $@"\b{Regex.Escape(n)}\b"));
            var enabled = candidate.ActionId == extra.Requires;
            if (!onBaseline && !onCandidate && !onFiller && !enabled)
            {
                continue;
            }

            var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
            var multiple = component.Falloff != null || shape != AreaShape.SingleTarget;
            result.Add(new(facts.Id, extra.Requires, Main(component), multiple, onBaseline, onCandidate)
            {
                OnFiller = onFiller,
                EnabledByCandidate = enabled,
                Total = LinearTotal.Of([new ResolvedStep(facts.Id, 1, component, multiple, facts.Recast100ms)], PotencyRounding.Exact),
            });
        }

        return result;
    }

    /// <summary>単体のウェポンスキルか(状態による威力の上昇の対象)。説明文の「weaponskill」で判断する。</summary>
    private bool IsSingleTargetWeaponskill(ResolvedStep step, ComparisonContext context) =>
        !step.HitsMultipleTargets
        && potencies.Get(step.ActionId, context.ClassJobId, context.Level)!.EvaluatedDescription.Contains("weaponskill", StringComparison.Ordinal);

    [GeneratedRegex(@"Reduces the recast time of (?:both )?(?<names>.+?) by (?<seconds>\d+)s")]
    private static partial Regex ReductionPattern();

    [GeneratedRegex(@"Can only be executed (?:while under the effect of|when) (?<status>.+?)\.")]
    private static partial Regex FollowUpConditionPattern();

    [GeneratedRegex(@"Increases the potency of single-target weaponskills by (?<value>\d+)")]
    private static partial Regex StateBonusPattern();

    /// <summary>主対象への1回の使用の値(攻撃回数を含む)。表示用の整数。威力は整数なので、回数を掛けても整数。</summary>
    private static int Main(PotencyComponent component) => (int)PotencyCalculator.MainTarget(component);
}
