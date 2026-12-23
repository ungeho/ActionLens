// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tooltip;

/// <summary>性能解析と比較の結果を、表示モードに応じた行の列に変換する。</summary>
/// <param name="loc">文言。</param>
/// <param name="actionName">Action ID から、表示言語の正式名称を引く。</param>
public sealed class PerformanceTooltipFormatter(ILocalizer loc, Func<uint, string> actionName)
{
    private const int MaximumDescriptionLength = 200;
    private const int MaximumRows = 6;

    /// <summary>通常表示で、相手の名前をまとめるまで置いておく印。表示には残らない。</summary>
    private const string OtherMarker = "\u0001";

    private readonly SustainedTooltipFormatter sustainedFormatter = new(loc);
    private readonly HealTooltipFormatter healFormatter = new(loc);
    private readonly ComboTooltipFormatter comboFormatter = new(loc, actionName);
    private readonly RelativePotencyTooltipFormatter relativeFormatter = new(loc, actionName);

    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. new[]
            {
                "CandidateEqual", "CandidateHigher", "BaselineEqual", "BaselineLower", "AlwaysHigher", "AlwaysLower", "AlwaysEqual",
                "Row", "RowTargets", "Equal", "NoEqual", "CompareLabel", "TheoryNote", "BlockHeading", "BlockHeadingMixed", "BlockHeadingPlain", "ReversesFrom", "SameTargets", "AreaHitsAll",
                "SummaryHeading.SameTargets", "SummaryHeading.AreaHitsAll", "SummaryHeading.Mixed", "SummaryHeading.None",
            }
            .SelectMany(k => Enum.GetNames<ComparisonMetric>().Select(m => $"Perf.{k}.{m}")),
        .. Keys<ComparisonOutcome>("Outcome"),
        .. Keys<RuleCondition>("Condition"),
        .. Keys<RuleNote>("Note"),
        .. Keys<ComparisonReason>("Reason"),
        .. Keys<PotencyStatus>("Status"),
        .. Keys<PotencyKind>("Kind"),
        .. Keys<PotencyConditionKind>("ConditionKind"),
        .. Keys<UnsupportedReason>("Unsupported"),
        .. Keys<BarrierBasis>("Barrier"),
        .. Keys<PotencyRounding>("Rounding"),
        .. Keys<ComparisonBasis>("Basis"),
        "Perf.Variant", "Perf.VariantEqual", "Perf.VariantHigher", "Perf.VariantLower", "Perf.VariantNever", "Perf.VariantSummary", "Perf.VariantSummaryPartial",
        "Perf.HitsInTotal", "Perf.DevHitsInTotal", "Perf.DevRecast", "Perf.DevRecastStep", "Perf.DevRecastUnknown", "Perf.DevRecastUnit",
        "Perf.Falloff", "Perf.FalloffConditional", "Perf.FalloffRatio", "Perf.FalloffRowLabel", "Perf.FalloffRow",
        "Perf.Hits.Line", "Perf.Hits.Label.Damage", "Perf.Hits.Label.Heal", "Perf.Hits.GrantedLabel", "Perf.Hits.ConditionalLabel",
        "Perf.Hits.Value", "Perf.Hits.ListedValue", "Perf.Hits.FalloffValue", "Perf.Hits.GrantedSource", "Perf.Hits.PerHitSource", "Perf.DevGrantedBy",
        "Perf.Conditional", "Perf.Indeterminate", "Perf.IndeterminateLabel", "Perf.ReasonLabel", "Perf.With", "Perf.Calculation",
        "Perf.PerTarget", "Perf.PerTargetFalloff", "Perf.Versus", "Perf.ConditionLabel", "Perf.Level", "Perf.SameRecast",
        "Perf.Bonus", "Perf.BonusOne", "Perf.BonusBoth", "Perf.List", "Perf.Step", "Perf.Plus",
        "Perf.DevStatus", "Perf.DevComponents", "Perf.DevBefore", "Perf.DevAfter", "Perf.DevRule", "Perf.DevNoRule",
        "Perf.DevUnsupported", "Perf.DevNone", "Perf.DevUnlock", "Perf.Unlocked", "Perf.NotUnlocked", "Perf.UnlockUnknown",
        "Perf.LevelOnly", "Perf.Truncated", "Perf.RowVersus", "Perf.RowOutcome",
        "Perf.ReversesLabel", "Perf.ReversesNever", "Perf.Scope.PerUse", "Perf.PerGcd", "Perf.PerGcdPrefix", "Perf.Including", "Perf.Breakdown",
        "Perf.FormulaFalloff", "Perf.FormulaPerTarget", "Perf.NameList", "Perf.Sentence", "Perf.PerUseNote", "Perf.PerUseNoteCharges",
        "Perf.DevLinear", "Perf.DevRecastGcd",
        .. Keys<PracticalScenarioKind>("Practical.Scenario"),
        .. Keys<PracticalReason>("Practical.Reason"),
        .. Keys<PracticalKind>("Practical.Suffix").Where(k => !k.EndsWith(nameof(PracticalKind.StateVariants), StringComparison.Ordinal)),
        "Perf.Practical.Suffix.DamageOverTimeEstimated", "Perf.Practical.Premise.DamageOverTimeEstimated", "Perf.Practical.UpperTicks",
        "Perf.Practical.Premise.FollowUpGcd", "Perf.Practical.TickUpper", "Perf.Practical.Targets.Single", "Perf.Practical.FollowUpNote", "Perf.Practical.ExtraEnabled", "Perf.Practical.DevFollowUp", "Perf.Practical.DevExtra",
        .. Keys<PracticalKind>("Practical.Heading"),
        .. Keys<PracticalKind>("Practical.DirectHeading"),
        .. Keys<PracticalKind>("Practical.DirectReverses"),
        "Perf.Practical.StatePrefix", "Perf.Practical.StateOr", "Perf.Practical.StateRow", "Perf.Practical.StatePotencies", "Perf.Practical.EqualAt", "Perf.Practical.AreaWinsFrom", "Perf.Practical.AreaNever",
        "Perf.Practical.DirectOnly", "Perf.Practical.Ticks", "Perf.Practical.TickItem", "Perf.Practical.TickNone",
        "Perf.Practical.TickNever", "Perf.Practical.StateBonus", "Perf.Practical.Reduction", "Perf.Practical.ReductionEach",
        "Perf.Practical.FirstTicks", "Perf.Practical.Wins", "Perf.Practical.WinsFrom", "Perf.Practical.Never", "Perf.Practical.Premise",
        "Perf.Practical.Premise.RecastReduction", "Perf.Practical.Premise.DamageOverTime", "Perf.Practical.Effects",
        "Perf.Practical.Targets.One", "Perf.Practical.Targets.Span", "Perf.Practical.Targets.From",
        "Perf.Practical.DevScenario", "Perf.Practical.DevUtilization", "Perf.Practical.DevRate", "Perf.Practical.DevReduced", "Perf.Practical.DevTicks",
        "Perf.Practical.DevDirectOnly", "Perf.Practical.DevNearTie", "Perf.Practical.SummaryCondition", "Perf.Practical.ConditionsHeading", "Perf.Practical.ConditionsColon",
        "Perf.Practical.Condition.WithExtra", "Perf.Practical.Condition.Without", "Perf.Practical.Condition.Active", "Perf.Practical.Condition.AllHit",
        .. NearTieText.RequiredKeys,
    ];

    /// <param name="showHpEstimate">HP換算の行を加えるか。ほかの行は変わらない。</param>
    /// <param name="showSpeedAdjusted">継続効果の、速度補正後の相当威力の行を加えるか。ほかの行は変わらない。</param>
    public IReadOnlyList<string> Format(TooltipDisplayMode mode, uint displayedActionId, PerformanceInfo info, bool showHpEstimate = false, bool showSpeedAdjusted = false) =>
        TooltipBlocks.Render(Lines(mode, displayedActionId, info, showHpEstimate, showSpeedAdjusted), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行。結論、比較の見出し(同じ数の敵に命中する場合)、逆転する対象数、比較できない理由、理論値の注記、
    /// 多段攻撃の合計とみなす注記は必須情報。手順ごとの式は根拠、比較条件(レベル・根拠・リキャスト)は詳しい条件、
    /// 条件付きの威力と追加の効果での結果、ルールの補足は補足。
    /// </summary>
    /// <param name="showHpEstimate">HP換算の行を加えるか。ほかの行は変わらない。</param>
    /// <param name="showSpeedAdjusted">継続効果の、速度補正後の相当威力の行を加えるか。ほかの行は変わらない。</param>
    public IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, uint displayedActionId, PerformanceInfo info, bool showHpEstimate = false, bool showSpeedAdjusted = false)
    {
        IReadOnlyList<TooltipLine> healing = showHpEstimate && info.Healing is { } estimate ? healFormatter.Lines(mode, estimate) : [];
        var lines = TooltipLine.Required(Summarize(info.Comparisons, displayedActionId, mode)).ToList();
        if (mode == TooltipDisplayMode.Normal)
        {
            lines.AddRange(comboFormatter.Lines(mode, info.Combos));
            lines.AddRange(relativeFormatter.Lines(mode, info.Relative));
            lines.AddRange(SummarizeHits(info.Profile, mode, lines));
            lines.AddRange(TooltipLine.Required(SummarizeFalloff(info.Profile)));
            lines.AddRange(sustainedFormatter.Lines(mode, info.Timeline, showSpeedAdjusted ? info.Speed : null));
            lines.AddRange(healing);
            return lines;
        }

        // 実戦向けの比較(リキャスト短縮、継続ダメージ)を先にまとめ、直接威力だけの比較はその後に、見出しで区別して書く。
        foreach (var result in info.Comparisons.Where(r => r.Trend != null && r.Practical != null))
        {
            AddPractical(lines, result);
        }

        foreach (var metric in info.Comparisons.Select(r => r.Rule.Metric).Distinct())
        {
            AddBlock(lines, info.Comparisons.Where(r => r.Rule.Metric == metric).ToList(), metric, displayedActionId);
        }

        // 開発者表示には、比較ごとの詳しい計算(対象数ごとの値、原文、比較条件の全文、1次式)も残す。
        if (mode == TooltipDisplayMode.Developer)
        {
            var details = new List<string>();
            foreach (var result in info.Comparisons)
            {
                AddDetails(details, result, displayedActionId);
                if (result.Trend is { } trend)
                {
                    details.Add(Fill(
                        "Perf.DevLinear", result.Rule.Id, Linear(trend.Baseline), Linear(trend.Candidate), Linear(trend.Difference),
                        trend.Crossover is { } x ? Number(decimal.Round(x, 4)) : loc.Get("Perf.DevNone")));
                    AddPracticalDetails(details, result);
                }
            }

            lines.AddRange(TooltipLine.Required(details));
        }

        lines.AddRange(comboFormatter.Lines(mode, info.Combos));

        // 威力の比較には、バフなどを含めない理論値という必須の注記が必ず付く(DescribeConditions)。前提が同じなので、相対威力では繰り返さない。
        var premiseStated = info.Comparisons.Any(r => r.Rule.Metric == ComparisonMetric.Damage);
        // 上の実戦向けの比較が含めた追加攻撃。相対威力は含めないので、計算範囲の違いを書く。
        var included = info.Comparisons.Where(r => r.Trend != null).SelectMany(r => r.Practical?.Extras ?? []).Select(x => x.ActionId).ToHashSet();
        lines.AddRange(relativeFormatter.Lines(mode, info.Relative, premiseStated, included));
        lines.AddRange(SummarizeHits(info.Profile, mode, lines));
        lines.AddRange(DescribeFalloffs(info.Profile));

        lines.AddRange(sustainedFormatter.Lines(mode, info.Timeline, showSpeedAdjusted ? info.Speed : null));
        lines.AddRange(healing);

        if (mode == TooltipDisplayMode.Developer)
        {
            var developer = new List<string>();
            AddDeveloperLines(developer, info);
            lines.AddRange(TooltipLine.Required(developer));
        }

        return lines;
    }

    private static IEnumerable<string> Keys<T>(string group)
        where T : struct, Enum => Enum.GetNames<T>().Select(n => $"Perf.{group}.{n}");

    /// <summary>
    /// 結論の行。条件(と比べ方)が同じ比較は1行にまとめ、結果の言い方まで同じなら相手の名前を並べる。
    /// 計算できない場合は、優劣を示す文を決して作らない。
    /// </summary>
    private List<string> Summarize(IReadOnlyList<ComparisonResult> results, uint displayedId, TooltipDisplayMode mode)
    {
        var entries = new List<(string Prefix, bool Conditional, string Template, string Other, string Suffix, ComparisonPremise? Premise, ComparisonMetric? Metric)>();
        var lines = new List<string>();
        var notes = new List<string>();
        var hasPractical = false;

        // 条件ごとに分けた実戦向けの結論の行。見出しの行(Template)の後ろに続ける。
        var attached = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var result in results)
        {
            if (result.Trend is not { } trend)
            {
                // まだ習得していないだけなら、通常表示では何も出さない。
                if (!(mode == TooltipDisplayMode.Normal && result.Reasons.All(r => r.Reason == ComparisonReason.NotLearnedAtLevel)))
                {
                    entries.Add((string.Empty, false, Fill("Perf.IndeterminateLabel", loc.Get("Perf.Indeterminate")), string.Empty, string.Empty, null, null));
                }

                continue;
            }

            // 通常表示では、比較の前提を結論の行に添える。詳細表示では、比較のまとまりの見出しに書く。
            // 前提は手順の性質で決める: 両側が範囲なら「同数の敵に命中時」、単体と範囲なら「範囲はすべての敵に命中時」(単体は1体)。
            var view = Viewpoint.For(result, displayedId);

            // 実戦向けの比較を計算できれば、結論の行にはその結果と条件を書く。直接威力の比較は、詳細表示のまとまりに残す。
            if (result.Practical is { Primary: { } primary } practical)
            {
                // 効果中の比較は、結論が同じ状態の名前を行の先頭に書き、前提はほかの比較と同じ言い方にする。
                var prefix = practical.Kind == PracticalKind.StateVariants
                    ? Fill("Perf.Practical.StatePrefix", string.Join(loc.Get("Perf.Practical.StateOr"),
                        practical.Scenarios.Where(s => s.SameConclusion(primary)).Select(s => loc.Get($"Perf.Combo.Effect.{s.State!.Effect}"))))
                    : Prefix(result);
                var practicalSuffix = practical.Kind == PracticalKind.StateVariants
                    ? (mode == TooltipDisplayMode.Normal ? PremiseSuffix(result.Premise(), result.Rule.Metric) : string.Empty)
                    : PracticalSuffix(practical);
                // 条件(土遁の術の効果中など)で、対象数か僅差の対象数が変わるなら、通常表示も条件ごとの行に分ける。
                // どちらも一致する条件だけを、1行にまとめる。
                var split = SplitsByCondition(result);
                if (split && practical.Kind == PracticalKind.StateVariants)
                {
                    // 効果中と効果なしで結論が変わる効果中の比較(乱れ撃ち): 結論が同じ状態をまとめた行と、効果なしの行。
                    var other = OtherName(view.Other);
                    var heading = Fill("Perf.Practical.ConditionsHeading", other);
                    entries.Add((string.Empty, result.Status == ComparisonStatus.Conditional, heading, other, practicalSuffix + loc.Get("Perf.Practical.ConditionsColon"), result.Premise(), result.Rule.Metric));
                    string Bullet(string label, TargetCountTrend t, IReadOnlyList<int>? near) => TooltipRow.Item(
                        "perf:summary:scenario", label, Body(result, view, view.Trend(t), variants: false).Replace(OtherMarker, other, StringComparison.Ordinal) + NearTieText.Of(loc, near));
                    var states = practical.Scenarios.GroupBy(s => (s.Trend.EqualAt, s.Trend.Higher, s.Trend.EqualEverywhere, Near: string.Join(",", s.NearTieTargets ?? [])))
                        .Select(g => Bullet(Fill("Perf.Practical.StatePrefix", string.Join(loc.Get("Perf.Practical.StateOr"), g.Select(s => loc.Get($"Perf.Combo.Effect.{s.State!.Effect}")))), g.First().Trend, g.First().NearTieTargets));
                    var without = Fill("Perf.Practical.Condition.Without", string.Join(loc.Get("Perf.NameList"), practical.Scenarios.Select(s => loc.Get($"Perf.Combo.Effect.{s.State!.Effect}"))));
                    attached[heading] = [.. states, Bullet(without, trend, null)];
                }
                else if (split)
                {
                    var other = OtherName(view.Other);
                    var heading = Fill("Perf.Practical.ConditionsHeading", other);
                    entries.Add((prefix, result.Status == ComparisonStatus.Conditional, heading, other, practicalSuffix + loc.Get("Perf.Practical.ConditionsColon"), result.Premise(), result.Rule.Metric));
                    var requires = string.Join(loc.Get("Perf.NameList"), practical.Extras.Select(x => actionName(x.RequiresActionId)).Distinct());
                    var extraNames = string.Join(loc.Get("Perf.NameList"), practical.Extras.Select(x => actionName(x.ActionId)));

                    // 通常表示はそろえずに書くので、条件の名前に前提を含める。詳細表示以降はそろえて書くので、項目名を短くし、前提は値の後ろに書く
                    // (長い項目名は、狭い幅で値の位置を右へ押し出し、値が不自然に折り返される)。
                    var bullets = practical.Scenarios.Select(s =>
                    {
                        var body = Body(result, view, view.Trend(s.Trend), variants: false).Replace(OtherMarker, other, StringComparison.Ordinal) + NearTieText.Of(loc, s.NearTieTargets);
                        var withExtra = s.Kind == PracticalScenarioKind.FollowUpWithExtra;
                        var label = !withExtra ? Fill("Perf.Practical.Condition.Without", requires)
                            : mode == TooltipDisplayMode.Normal ? Fill("Perf.Practical.Condition.WithExtra", requires, extraNames)
                            : Fill("Perf.Practical.Condition.Active", requires);
                        return TooltipRow.Item("perf:summary:scenario", label, withExtra && mode != TooltipDisplayMode.Normal ? body + Fill("Perf.Practical.Condition.AllHit", extraNames) : body);
                    });

                    // 優先する条件(効果中)を先に書く。
                    attached[heading] = [.. bullets.Reverse()];
                }
                else
                {
                    entries.Add((prefix, result.Status == ComparisonStatus.Conditional, Body(result, view, view.Trend(primary.Trend), variants: false) + NearTieText.Of(loc, primary.NearTieTargets),
                        OtherName(view.Other), practicalSuffix, result.Premise(), result.Rule.Metric));
                }

                // 条件付きの追加攻撃などで対象数が変わるなら、条件ごとの短い行を添える(結論が同じ条件はまとめて書かない)。
                if (mode == TooltipDisplayMode.Normal && practical.Kind != PracticalKind.StateVariants)
                {
                    var winner = OtherName(result.Candidate);
                    notes.AddRange(practical.Scenarios.Skip(1).Where(s => !split && !SameResult(s, primary)).Select(s => TooltipRow.Item(
                        "perf:summary:scenario", ScenarioName(s, practical), Fill("Perf.Practical.SummaryCondition", winner, Range(s.Trend.Higher)) + NearTieText.Of(loc, s.NearTieTargets))));

                    // 継続ダメージの回数の根拠が食い違い、多いほうの回数なら対象数が変わる場合も、条件ごとの行を添える。
                    if (practical.DamageOverTime is { UpperTicks: { } upper } dot && dot.UpperFirstHigher != primary.Trend.FirstHigher)
                    {
                        notes.Add(TooltipRow.Item("perf:summary:scenario", Fill("Perf.Practical.UpperTicks", upper), Fill("Perf.Practical.SummaryCondition", winner, Range(UpperRange(dot)))));
                    }
                }
                if (mode == TooltipDisplayMode.Normal && PracticalNote(practical, primary) is { } note)
                {
                    notes.Add(note);
                }

                hasPractical = true;
                continue;
            }

            // 実戦向けの比較を算出できなかった(ゲームデータの変更など)ときは、直接威力だけの結果であることを書く。
            var suffix = (mode == TooltipDisplayMode.Normal ? PremiseSuffix(result.Premise(), result.Rule.Metric) : string.Empty)
                + (result.Practical is { Failed: true } ? loc.Get("Perf.Practical.DirectOnly") : string.Empty);
            entries.Add((Prefix(result), result.Status == ComparisonStatus.Conditional, Body(result, view, view.Trend(trend)), OtherName(view.Other), suffix, result.Premise(), result.Rule.Metric));
        }

        string Join(IEnumerable<(string Prefix, bool Conditional, string Template, string Other, string Suffix, ComparisonPremise? Premise, ComparisonMetric? Metric)> group) =>
            string.Join(loc.Get("Perf.Sentence"), group.GroupBy(e => e.Template)
                .Select(g => g.Key.Replace(OtherMarker, string.Join(loc.Get("Perf.NameList"), g.Select(e => e.Other).Distinct()), StringComparison.Ordinal))
                .Distinct());

        // 通常表示で、条件(「ブラッドリリー完成時」など)の付いた結論が2行以上になるときは、前提を共通の見出しに1回だけ書き、
        // 条件ごとの行にまとめる(前提と比べる相手を行ごとに繰り返さない)。条件のない結論や、比べ方の違う比較が混ざるときは、行ごとに前提を添える。
        var rows = entries.GroupBy(e => (e.Prefix, e.Conditional)).ToList();
        // 実戦向けの結論は、行ごとに専用の条件を添えるので、共通の見出しにまとめない。
        if (mode == TooltipDisplayMode.Normal && !hasPractical && rows.Count >= 2 && entries.All(e => e.Prefix.Length > 0 && e.Metric != null)
            && entries.Select(e => e.Metric).Distinct().Count() == 1)
        {
            var metric = entries[0].Metric!.Value;
            var premises = entries.Select(e => e.Premise!.Value).Distinct().ToList();
            var heading = premises.Count > 1 && premises.Contains(ComparisonPremise.SameTargets) ? "Mixed"
                : premises.Count == 1 ? premises[0].ToString()
                : ComparisonPremise.AreaHitsAll.ToString();
            lines.Add(loc.Get($"Perf.SummaryHeading.{heading}.{metric}"));
            foreach (var row in rows)
            {
                var body = Join(row);
                lines.Add(TooltipRow.Item("perf:summary", row.Key.Prefix, row.Key.Conditional ? body + loc.Get("Perf.Conditional") : body));
            }

            return lines;
        }

        // 前提(Suffix)が違う比較は別の行にする。同じ条件(Prefix)の行は並べる。
        foreach (var group in rows.SelectMany(g => g.GroupBy(e => (g.Key.Prefix, g.Key.Conditional, e.Suffix))))
        {
            var body = Join(group) + group.Key.Suffix;
            var text = group.Key.Prefix.Length > 0 ? Fill("Perf.With", group.Key.Prefix, body) : body;
            lines.Add(group.Key.Conditional ? text + loc.Get("Perf.Conditional") : text);
            foreach (var template in group.Select(e => e.Template).Distinct())
            {
                if (attached.TryGetValue(template, out var bullets))
                {
                    lines.AddRange(bullets);
                }
            }
        }

        lines.AddRange(notes.Distinct());
        return lines;
    }

    /// <summary>
    /// 条件付きの追加攻撃の有無で、結論か僅差の対象数が変わるか。効果なしの結論も並べる効果中の比較(<see cref="PracticalSpec.CompareWithout"/>)では、
    /// 効果中と効果なし(直接威力)で結論か僅差が変わるか。変わるなら、どの表示でも結論を条件ごとの行に分け、
    /// 詳細表示の実戦向けの比較のまとまりには、結論を繰り返さない(どちらの側から見ても同じ処理)。
    /// </summary>
    private static bool SplitsByCondition(ComparisonResult result) => result.Practical switch
    {
        { Kind: PracticalKind.FollowUpGcd, Extras.Count: > 0, Primary: { } primary } p => p.Scenarios.Skip(1).Any(s => !SameResult(s, primary)),
        { Kind: PracticalKind.StateVariants, Primary: not null } p when result.Rule.Practical is { CompareWithout: true } && result.Trend is { } direct =>
            p.Scenarios.Any(s => !SameResult(s, new PracticalScenario(PracticalScenarioKind.StateActive, direct))),
        _ => false,
    };

    /// <summary>結論(同威力と上回る対象数)と、僅差の対象数がどちらも同じか。同じ条件だけを1行にまとめる。</summary>
    private static bool SameResult(PracticalScenario a, PracticalScenario b) =>
        a.SameConclusion(b) && (a.NearTieTargets ?? []).SequenceEqual(b.NearTieTargets ?? []);

    /// <summary>通常表示の結論に添える前提。対象数によらない比較(どちらも単体)では添えない。</summary>
    private string PremiseSuffix(ComparisonPremise premise, ComparisonMetric metric) => premise switch
    {
        ComparisonPremise.SameTargets => loc.Get($"Perf.SameTargets.{metric}"),
        ComparisonPremise.AreaHitsAll => loc.Get($"Perf.AreaHitsAll.{metric}"),
        _ => string.Empty,
    };

    /// <summary>行の先頭に書く条件と比べ方。条件が同じ比較は、この文字列でまとめる。</summary>
    private string Prefix(ComparisonResult result)
    {
        var parts = result.Rule.Conditions.Select(c => loc.Get($"Perf.Condition.{c}")).ToList();
        if (result.Rule.Scope == ComparisonScope.PerUse)
        {
            parts.Add(loc.Get("Perf.Scope.PerUse"));
        }

        var text = string.Join(loc.Get("Perf.List"), parts);
        var gcds = Math.Max(result.GcdCount, result.BaselineGcdCount);
        return result.Rule.Kind != ComparisonKind.Sequence || gcds <= 1 ? text
            : text.Length > 0 ? Fill("Perf.PerGcdPrefix", text, gcds)
            : Fill("Perf.PerGcd", gcds);
    }

    /// <summary>
    /// 表示中のアクションから見た結果。1次式から求めるので、16体を超える対象数でも正しい。
    /// 優劣が入れ替わる場合は、入れ替わった後の対象数を書く(既存の言い方と同じ)。
    /// </summary>
    private string Body(ComparisonResult result, Viewpoint view, TargetCountTrend trend, bool variants = true)
    {
        var metric = result.Rule.Metric;
        if (trend.EqualEverywhere)
        {
            return Fill($"Perf.AlwaysEqual.{metric}", OtherMarker);
        }

        if (trend.Higher is { From: 1, To: null })
        {
            return Fill($"Perf.AlwaysHigher.{metric}", OtherMarker);
        }

        if (trend.Lower is { From: 1, To: null })
        {
            return Fill($"Perf.AlwaysLower.{metric}", OtherMarker);
        }

        var side = view.IsCandidate ? "Candidate" : "Baseline";
        var parts = new List<string>();
        if (trend.EqualAt is { } equal)
        {
            parts.Add(Fill($"Perf.{side}Equal.{metric}", equal, OtherMarker));
        }

        // ここに来るのは、入れ替わる場合か、1体で同じでその後に差がつく場合だけ。
        var later = trend.After ?? trend.Higher ?? trend.Lower!;
        parts.Add(later == trend.Higher
            ? Fill($"Perf.CandidateHigher.{metric}", later.From, OtherMarker)
            : Fill($"Perf.BaselineLower.{metric}", later.From, OtherMarker));
        var body = string.Join(loc.Get("Perf.List"), parts);
        if (!variants)
        {
            return body;
        }

        // 状態や方向指定で威力が変わり、有利になる対象数も変わるなら、その対象数を添える。
        // 条件のどれでも同じ対象数になる場合と、一部の条件だけで変わる場合を、書き分ける。
        var first = result.Trend!.FirstHigher;
        var all = result.Variants.Select(v => v.Trend?.FirstHigher).Distinct().ToList();
        var others = all.OfType<int>().Where(n => n != first).Order().ToList();
        return body + (others.Count > 0 ? Fill(all.Count == 1 ? "Perf.VariantSummary" : "Perf.VariantSummaryPartial", string.Join("/", others)) : string.Empty);
    }

    /// <summary>相手の名前。同じアクションを繰り返す手順なら、その名前だけにする(1GCDあたりで比べるため)。</summary>
    private string OtherName(IReadOnlyList<ResolvedStep> steps) =>
        steps.Select(s => s.ActionId).Distinct().Count() == 1 ? actionName(steps[0].ActionId) : DescribeSteps(steps);

    /// <summary>
    /// 詳細表示の比較のまとまり。見出しに「同じ数の敵N体に命中する場合」を1回だけ書き、式は手順ごとに1回だけ書く。
    /// 逆転する対象数、比較できない理由を同じまとまりでそろえ、比較条件と補足はまとまりの後ろに1回だけ書く。
    /// </summary>
    private void AddBlock(List<TooltipLine> lines, IReadOnlyList<ComparisonResult> results, ComparisonMetric metric, uint displayedId)
    {
        var group = $"perf:block:{metric}";
        var comparable = results.Where(r => r.Trend != null).ToList();
        if (comparable.Count > 0)
        {
            // 見出しは比較の前提を含む必須情報。式を隠せば「逆転する対象数」の行が続くので、見出しは消えない。
            // 前提が違う比較が混ざれば、どの組にも当てはまる言い方(範囲はN体すべて、単体は1体)にする。
            // 実戦向けの比較を先に書いた場合は、このまとまりが直接威力だけの比較であることを見出しと項目名で示す。
            var direct = comparable.Select(r => r.Practical?.Kind).Distinct().ToList() is [{ } kind] ? kind : (PracticalKind?)null;
            var heading = ComparisonPremises.Combine(comparable.Select(r => r.Premise())) switch
            {
                ComparisonPremise.SameTargets => "BlockHeading",
                ComparisonPremise.AreaHitsAll => "BlockHeadingMixed",
                _ => "BlockHeadingPlain",
            };
            lines.Add(TooltipLine.Heading(direct != null ? loc.Get($"Perf.Practical.DirectHeading.{direct}") : loc.Get($"Perf.{heading}.{metric}")));
            // 表示中のアクションの側を先に、相手の側を後に書く。同じ式は1回だけ。
            var views = comparable.Select(r => (Result: r, View: Viewpoint.For(r, displayedId))).ToList();
            var sides = views.Select(x => Side(x.View.Own, x.Result.Rounding))
                .Concat(views.Select(x => Side(x.View.Other, x.Result.Rounding)))
                .Distinct()
                .ToList();

            lines.AddRange(sides.Select(s => TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(group, s.Label, s.Formula))));

            var reversals = comparable
                .Select(r => (Result: r, View: Viewpoint.For(r, displayedId)))
                .Select(x => (x.View, Trend: x.View.Trend(x.Result.Trend!)))
                .Where(x => x.Trend.Reverses)
                .Select(x => (x.View, Text: Fill($"Perf.ReversesFrom.{metric}", x.Trend.After!.From)))
                .Select(x => comparable.Count > 1 ? Fill("Perf.With", OtherName(x.View.Other), x.Text) : x.Text)
                .Distinct()
                .ToList();
            var reversal = TooltipRow.Item(
                group, loc.Get(direct != null ? $"Perf.Practical.DirectReverses.{direct}" : "Perf.ReversesLabel"), reversals.Count > 0 ? string.Join(loc.Get("Perf.List"), reversals) : loc.Get("Perf.ReversesNever"));

            // 直接威力だけの比較では、逆転する対象数は最初の結論の行に書いてある。式を隠したときだけ、見出し(比較の前提)を残すために書く。
            // 実戦向けの比較があれば、最初の結論とは別の結果なので必ず書く。
            lines.Add(direct != null ? TooltipLine.Required(reversal) : TooltipLine.OnlyWhenHidden(TooltipInfoKind.Evidence, reversal));
        }

        foreach (var result in results.Where(r => r.Reasons.Count > 0))
        {
            var reasons = DescribeReasons(result);
            lines.Add(TooltipLine.Required(TooltipRow.Item(
                group, loc.Get("Perf.ReasonLabel"), results.Count > 1 ? Fill("Perf.With", OtherName(Viewpoint.For(result, displayedId).Other), reasons) : reasons)));
        }

        lines.Add(DescribeConditions(results, metric, displayedId));
        lines.AddRange(results.SelectMany(r => Notes(r, displayedId)).DistinctBy(n => n.Text));
    }

    /// <summary>
    /// 通常表示の、実戦向けの結論に添える条件。継続ダメージは、範囲が上回り始める対象数で必要な回数を書く
    /// (その回数以上なら、それより多い対象数でも上回る)。
    /// </summary>
    private string PracticalSuffix(PracticalComparison practical) =>
        practical.DamageOverTime is { UpperTicks: { } upper } estimated
            ? Fill("Perf.Practical.Suffix.DamageOverTimeEstimated", estimated.GuaranteedTicks, upper)
        : practical.DamageOverTime is { } dot
            ? Fill("Perf.Practical.Suffix.DamageOverTime", TickText(dot.Ticks.Value), loc.Get($"Sustained.Basis.{dot.Ticks.Basis}"))
        : practical.FollowUp is { } follow
            ? Fill("Perf.Practical.Suffix.FollowUpGcd", FollowUpNames(follow))
            : loc.Get($"Perf.Practical.Suffix.{practical.Kind}");

    private string FollowUpNames(FollowUpDetail follow) => string.Join(loc.Get("Perf.Practical.StateOr"), follow.Alternatives.Select(actionName));

    /// <summary>場合の名前。条件付きの追加攻撃を含む場合は、その技と前提の技の名前を入れる。</summary>
    private string ScenarioName(PracticalScenario scenario, PracticalComparison practical) => scenario.Kind == PracticalScenarioKind.FollowUpWithExtra
        ? Fill("Perf.Practical.Scenario.FollowUpWithExtra",
            string.Join(loc.Get("Perf.NameList"), practical.Extras.Select(x => actionName(x.ActionId))),
            string.Join(loc.Get("Perf.NameList"), practical.Extras.Select(x => actionName(x.RequiresActionId)).Distinct()))
        : loc.Get($"Perf.Practical.Scenario.{scenario.Kind}");

    /// <summary>
    /// 通常表示の補足。継続ダメージがすべて入らなくても、範囲が上回り始める対象数では少ない回数で逆転するなら、その回数を書く
    /// (対象が多いほど必要な回数は減る)。
    /// </summary>
    private string? PracticalNote(PracticalComparison practical, PracticalScenario primary) =>
        practical.DamageOverTime is { } dot && primary.Trend.FirstHigher is { } n
            && dot.At(n) is { WithinGuaranteed: true, Ticks: > 0 } r && r.Ticks < dot.GuaranteedTicks
            ? Fill("Perf.Practical.FirstTicks", n, r.Ticks)
            : null;

    /// <summary>
    /// 詳細表示の、実戦向けの比較。直接威力の比較より前に、結論(範囲が上回る対象数)、前提、条件を変えた場合、継続ダメージの必要回数を
    /// 短い項目ごとに書く。式と活用率は開発者表示と診断 JSON に書く。計算できなければ理由だけを書き、優劣は書かない。
    /// </summary>
    private void AddPractical(List<TooltipLine> lines, ComparisonResult result)
    {
        const string Group = "perf:practical";
        var practical = result.Practical!;
        lines.Add(TooltipLine.Heading(loc.Get($"Perf.Practical.Heading.{practical.Kind}")));
        if (practical.Reasons.Count > 0)
        {
            lines.Add(TooltipLine.Required(TooltipRow.Item(
                Group, loc.Get("Perf.ReasonLabel"), string.Join(loc.Get("Perf.List"), practical.Reasons.Select(r => loc.Get($"Perf.Practical.Reason.{r}"))))));
            return;
        }

        // 対象数は、どの行も「範囲の側が上回る対象数」で書く(表示中のアクションによらない)。
        var area = OtherName(result.Candidate);
        if (practical.Kind == PracticalKind.StateVariants)
        {
            // 状態ごとに1行。同威力になる対象数と、上回る対象数を分けて書く。
            // 結論を条件ごとの行に分けた比較(乱れ撃ち)では、結論は前の行にあるので、ここでは両側の威力だけを書く。
            var splitStates = SplitsByCondition(result);
            foreach (var s in practical.Scenarios)
            {
                if (splitStates)
                {
                    lines.Add(TooltipLine.Required(TooltipRow.Item(Group, loc.Get($"Perf.Combo.Effect.{s.State!.Effect}"), Fill(
                        "Perf.Practical.StatePotencies", OtherName(result.Baseline), s.Potencies!.Value.Baseline, area, s.Potencies.Value.Candidate))));
                    continue;
                }

                var parts = new List<string>();
                if (s.Trend.EqualAt is { } equal)
                {
                    parts.Add(Fill("Perf.Practical.EqualAt", equal));
                }

                parts.Add(s.Trend.Higher is { } higher ? Fill("Perf.Practical.AreaWinsFrom", Range(higher), area) : Fill("Perf.Practical.AreaNever", area));
                lines.Add(TooltipLine.Required(TooltipRow.Item(Group, loc.Get($"Perf.Combo.Effect.{s.State!.Effect}"), Fill(
                    "Perf.Practical.StateRow", string.Join(loc.Get("Perf.List"), parts),
                    OtherName(result.Baseline), s.Potencies!.Value.Baseline, area, s.Potencies.Value.Candidate))));
            }

            return;
        }

        // 結論を条件ごとの行に分けた比較は、結論をまとまりの前の行に書いたので、ここでは繰り返さない(前提と含めた効果だけ)。
        var split = SplitsByCondition(result);
        // 条件を変えた場合の行が続かず、上回る対象数に上限もなければ、最初の結論の行と同じ内容なので書かない。
        var compared = practical.Scenarios.Count > 1 || practical.DamageOverTime is { UpperTicks: not null } || practical.Scenarios[0].Trend.Higher is { To: not null };
        if (!split && compared)
        {
            lines.Add(TooltipLine.Required(TooltipRow.Item(Group, Fill("Perf.Practical.Wins", area), Range(practical.Scenarios[0].Trend.Higher) + NearTieText.Of(loc, practical.Scenarios[0].NearTieTargets))));
        }

        if (practical.Reduction is { } reduction)
        {
            var names = string.Join(loc.Get("Perf.NameList"), reduction.Reduced.Select(r => actionName(r.ActionId)));
            lines.Add(TooltipLine.Required(TooltipRow.Item(Group, loc.Get("Perf.Practical.Premise"), Fill("Perf.Practical.Premise.RecastReduction", names))));
            foreach (var scenario in practical.Scenarios.Skip(1))
            {
                lines.Add(TooltipLine.Required(TooltipRow.Item(
                    Group, loc.Get($"Perf.Practical.Scenario.{scenario.Kind}"), Fill("Perf.Practical.WinsFrom", Range(scenario.Trend.Higher)))));
            }

            var effects = new List<string>();
            if (reduction.StateActionId is { } state && (reduction.BonusOnBaseline || reduction.BonusOnCandidate))
            {
                effects.Add(Fill("Perf.Practical.StateBonus", actionName(state), reduction.StateBonus));
            }

            effects.AddRange(reduction.Reduced.GroupBy(r => r.ReductionSeconds).Select(g => Fill(
                g.Count() > 1 ? "Perf.Practical.ReductionEach" : "Perf.Practical.Reduction",
                string.Join(loc.Get("Perf.NameList"), g.Select(r => actionName(r.ActionId))), g.Key)));
            lines.Add(TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(Group, loc.Get("Perf.Practical.Effects"), string.Join(loc.Get("Perf.List"), effects))));
        }

        if (practical.FollowUp is { } follow)
        {
            var (granting, other) = follow.GrantedByBaseline ? (result.Baseline, result.Candidate) : (result.Candidate, result.Baseline);
            lines.Add(TooltipLine.Required(TooltipRow.Item(Group, loc.Get("Perf.Practical.Premise"), Fill(
                "Perf.Practical.Premise.FollowUpGcd", OtherName(granting), FollowUpNames(follow), follow.FollowUpPotency, OtherName(other), Number(decimal.Round(follow.FillerSingle, 2))))));
            foreach (var scenario in practical.Scenarios.Skip(1).Where(_ => !split))
            {
                lines.Add(TooltipLine.Required(TooltipRow.Item(
                    Group, ScenarioName(scenario, practical), Fill("Perf.Practical.WinsFrom", Range(scenario.Trend.Higher)) + NearTieText.Of(loc, scenario.NearTieTargets))));
            }

            lines.Add(TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(Group, loc.Get("Perf.Practical.Effects"), loc.Get("Perf.Practical.FollowUpNote"))));
        }

        if (practical.DamageOverTime is { } dot)
        {
            lines.Add(TooltipLine.Required(TooltipRow.Item(Group, loc.Get("Perf.Practical.Premise"), dot.UpperTicks is { } upper
                ? Fill("Perf.Practical.Premise.DamageOverTimeEstimated", actionName(dot.ActionId), dot.PerTick, dot.GuaranteedTicks, dot.Ticks.Value.Minimum, dot.EstimatedTicks!.Value)
                : Fill("Perf.Practical.Premise.DamageOverTime", actionName(dot.ActionId), dot.PerTick, TickText(dot.Ticks.Value), loc.Get($"Sustained.Basis.{dot.Ticks.Basis}")))));
            if (dot.UpperTicks is { } more)
            {
                lines.Add(TooltipLine.Required(TooltipRow.Item(Group, Fill("Perf.Practical.UpperTicks", more), Fill("Perf.Practical.WinsFrom", Range(UpperRange(dot))))));
            }

            foreach (var extra in practical.Extras.Where(x => x.EnabledByCandidate))
            {
                lines.Add(TooltipLine.Of(TooltipInfoKind.Conditions, TooltipRow.Item(Group, actionName(extra.ActionId), Fill(
                    "Perf.Practical.ExtraEnabled", actionName(extra.RequiresActionId), Formula(extra.PerUse)))));
            }

            lines.Add(TooltipLine.Required(loc.Get("Perf.Practical.Ticks")));
            lines.AddRange(TickGroups(dot).Select(g => TooltipLine.Required(TooltipRow.Item(
                Group + ":ticks", TickTargets(g.From, g.To, g.Key == 0),
                g.Key < 0 ? Fill("Perf.Practical.TickNever", dot.GuaranteedTicks)
                : g.Key > UpperKey ? Fill("Perf.Practical.TickUpper", g.Key - UpperKey, dot.GuaranteedTicks)
                : g.Key == 0 ? loc.Get("Perf.Practical.TickNone")
                : Fill("Perf.Practical.TickItem", g.Key)))));
        }
    }

    /// <summary>多いほうの回数で上回る対象数(継続ダメージは対象が多いほど有利なので、上限はない)。</summary>
    private static TargetRange? UpperRange(DamageOverTimeDetail dot) => dot.UpperFirstHigher is { } from ? new TargetRange(from, null) : null;

    /// <summary>範囲の側が上回る対象数(「6体以上」「3〜5体」「上回らない」)。</summary>
    private string Range(TargetRange? range) => range is not { } r ? loc.Get("Perf.Practical.Never")
        : r.To is { } to ? (to == r.From ? (r.From == 1 ? loc.Get("Perf.Practical.Targets.Single") : Fill("Perf.Practical.Targets.One", r.From)) : Fill("Perf.Practical.Targets.Span", r.From, to))
        : Fill("Perf.Practical.Targets.From", r.From);

    private string TickTargets(int from, int to, bool open) =>
        from == to && from == 1 ? loc.Get("Perf.Practical.Targets.Single")
        : from == to ? Fill("Perf.Practical.Targets.One", from)
        : open && to == ComparisonEngine.MaximumTargets ? Fill("Perf.Practical.Targets.From", from)
        : Fill("Perf.Practical.Targets.Span", from, to);

    /// <summary>開発者表示の、実戦向けの比較の計算(場合ごとの1次式、活用率ごとの結果、必要回数の全体)。</summary>
    private void AddPracticalDetails(List<string> lines, ComparisonResult result)
    {
        if (result.Practical is not { Reasons.Count: 0 } practical)
        {
            return;
        }

        foreach (var s in practical.Scenarios)
        {
            lines.Add(Fill(
                "Perf.Practical.DevScenario", result.Rule.Id, ScenarioName(s, practical), Linear(s.Trend.Baseline), Linear(s.Trend.Candidate),
                s.Trend.Crossover is { } x ? Number(decimal.Round(x, 4)) : loc.Get("Perf.DevNone")));
            if (s.NearTieTargets is { } near)
            {
                lines.Add(Fill("Perf.Practical.DevNearTie", Number(NearTie.Threshold * 100), near.Count > 0 ? string.Join(",", near) : loc.Get("Perf.DevNone")));
            }
        }

        if (practical.Reduction is { } reduction)
        {
            lines.AddRange(reduction.Reduced.Select(r => Fill(
                "Perf.Practical.DevReduced", actionName(r.ActionId), r.Potency, Number(r.Recast100ms / 10m), r.ReductionSeconds, Number(r.UsesPerBaseline), Linear(r.PerUse))));
            lines.Add(Fill("Perf.Practical.DevUtilization", string.Join(loc.Get("Perf.List"), PracticalComparison.UtilizationSteps.Select(u =>
                Fill("Perf.Practical.DevRate", Number(u * 100), reduction.TrendAt(u).FirstHigher is { } n ? Fill("Perf.ReversesFrom.Damage", n) : loc.Get("Perf.ReversesNever"))))));
        }

        if (practical.DamageOverTime is { } dot)
        {
            lines.Add(Fill("Perf.Practical.DevTicks", string.Join(loc.Get("Perf.List"), dot.Requirements.Select(r =>
                $"{r.Targets}:{(r.WithinGuaranteed ? r.Ticks.ToString(CultureInfo.InvariantCulture) : "-")}{(r.EqualTicks is { } e ? $"(={e})" : string.Empty)}")), dot.Ticks.Source));
            lines.Add(Fill("Perf.Practical.DevDirectOnly", dot.DirectOnlyFrom is { } from ? Fill("Perf.ReversesFrom.Damage", from) : loc.Get("Perf.ReversesNever")));
        }

        if (practical.FollowUp is { } follow)
        {
            lines.Add(Fill(
                "Perf.Practical.DevFollowUp", FollowUpNames(follow), follow.FollowUpPotency, follow.FillerRuleId,
                Number(decimal.Round(follow.FillerSingle, 4)), Linear(follow.FillerArea)));
        }

        lines.AddRange(practical.Extras.Select(x => Fill(
            "Perf.Practical.DevExtra", actionName(x.ActionId), Linear(x.PerUse), actionName(x.RequiresActionId),
            string.Join(loc.Get("Perf.List"), new[] { (x.OnBaseline, "B"), (x.OnCandidate, "C"), (x.OnFiller, "F"), (x.EnabledByCandidate, "E") }.Where(t => t.Item1).Select(t => t.Item2)))));
    }

    /// <summary>多いほうの回数(<see cref="DamageOverTimeDetail.UpperTicks"/>)なら上回る対象数の、必要回数の Key に足す値。</summary>
    private const int UpperKey = 1000;

    /// <summary>
    /// 必要回数を、同じ回数の対象数でまとめる。結論に使う回数で上回らない対象数は Key = -1。
    /// ただし多いほうの回数なら上回る対象数は Key = <see cref="UpperKey"/> + 必要回数(少ないほうでは上回らないことも書く)。
    /// </summary>
    private static List<(int Key, int From, int To)> TickGroups(DamageOverTimeDetail dot)
    {
        var groups = new List<(int Key, int From, int To)>();
        foreach (var r in dot.Requirements)
        {
            var key = r.WithinGuaranteed ? r.Ticks : r.Ticks <= dot.UpperTicks ? UpperKey + r.Ticks : -1;
            if (groups.Count > 0 && groups[^1].Key == key)
            {
                groups[^1] = groups[^1] with { To = r.Targets };
            }
            else
            {
                groups.Add((key, r.Targets, r.Targets));
            }
        }

        return groups;
    }

    private string TickText(Sustained.TickCount t) => t.Minimum == t.Maximum
        ? t.Minimum.ToString(CultureInfo.InvariantCulture)
        : $"{t.Minimum.ToString(CultureInfo.InvariantCulture)}-{t.Maximum.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>手順の名前と、対象数 N の式。複数 GCD の手順は1GCDあたりに換算する。</summary>
    private (string Label, string Formula) Side(IReadOnlyList<ResolvedStep> steps, PotencyRounding rounding)
    {
        var gcds = steps.Sum(s => s.Count);
        var formula = Formula(LinearTotal.Of(steps, rounding).Divide(gcds));
        // 継続ダメージだけの技(土遁の術)は、直接威力 0 として1つのアクションで書く。
        if (steps is [{ Component: null, Count: 1 } only])
        {
            return (actionName(only.ActionId), Number(0));
        }

        if (steps.Select(s => s.ActionId).Distinct().Count() == 1 && steps[0].Component != null)
        {
            return (actionName(steps[0].ActionId), formula);
        }

        var empty = steps.Where(s => s.Component == null).ToList();
        return (Fill("Perf.PerGcd", gcds), formula + (empty.Count > 0 ? Fill("Perf.Including", DescribeSteps(empty)) : Fill("Perf.Breakdown", DescribeSteps(steps))));
    }

    /// <summary>a + b×N を、主対象と追加対象の値で書く。均一の範囲は「b×N」、単体は「a」。</summary>
    private string Formula(LinearTotal t) =>
        t.Slope == 0 ? Number(t.Intercept)
        : t.Intercept == 0 ? Fill("Perf.FormulaPerTarget", Number(t.Slope))
        : Fill("Perf.FormulaFalloff", Number(t.First), Number(t.Slope));

    private static string Linear(LinearTotal t) =>
        $"{Number(t.Intercept)}{(t.Slope < 0 ? "-" : "+")}{Number(Math.Abs(t.Slope))}N";

    /// <summary>まとまり全体の比較条件。比較ごとに同じ但し書きを繰り返さない。</summary>
    private TooltipLine DescribeConditions(IReadOnlyList<ComparisonResult> results, ComparisonMetric metric, uint displayedId)
    {
        var conditions = results.Select(r => r.Level).Distinct().Select(l => Fill("Perf.Level", l)).ToList();
        conditions.AddRange(results.Select(r => r.Rule.Basis).OfType<ComparisonBasis>().Distinct().Select(b => loc.Get($"Perf.Basis.{b}")));

        // シートの基礎値は、特性やスキルスピードで標準の Tooltip と食い違う。現在の値を読めたときだけ秒数を書く。
        // 使用1回あたりの比較では、固有のリキャストが違うのが前提なので、GCD の間隔だけを見る。
        var recasts = results.Where(r => r.Status == ComparisonStatus.Comparable)
            .SelectMany(r => r.Baseline.Concat(r.Candidate).Select(s => r.Rule.Scope == ComparisonScope.PerUse ? s.CurrentGcdMs : s.CurrentRecastMs))
            .Distinct().ToList();
        if (results.All(r => r.Status == ComparisonStatus.Comparable) && recasts is [{ } recast])
        {
            conditions.Add(Fill("Perf.SameRecast", Seconds(recast)));
        }

        // 比較条件(レベル・根拠・リキャスト)と使用1回あたりの固有のリキャストは詳しい条件、理論値の注記は必須、ルールの補足は補足。
        var sentences = new List<TooltipPart>
        {
            new(TooltipInfoKind.Conditions, Fill("Perf.With", loc.Get("Perf.ConditionLabel"), string.Join(loc.Get("Perf.List"), conditions))),
            new(TooltipInfoKind.Required, loc.Get($"Perf.TheoryNote.{metric}")),
        };
        sentences.AddRange(results.Where(r => r.Rule.Scope == ComparisonScope.PerUse)
            .SelectMany(r => r.Baseline.Concat(r.Candidate))
            .Where(s => s.OwnRecast100ms != null)
            .DistinctBy(s => s.ActionId)
            .Select(s => new TooltipPart(TooltipInfoKind.Conditions, Fill(
                s.MaxCharges > 0 ? "Perf.PerUseNoteCharges" : "Perf.PerUseNote", actionName(s.ActionId),
                s.CurrentRecastMs is { } current ? Seconds(current) : Number(s.OwnRecast100ms!.Value / 10m)))));
        sentences.AddRange(results.SelectMany(r => r.Rule.Notes).Distinct().Select(n => new TooltipPart(TooltipInfoKind.Supplement, loc.Get($"Perf.Note.{n}"))));
        return TooltipLine.Join(loc.Get("Perf.Sentence"), [.. sentences.Select(s => s with { Text = Capitalize(s.Text) })]);
    }

    /// <summary>文の始めを大文字にする(英語の文言は、一覧の中でも使うので小文字で始まるものがある)。</summary>
    private static string Capitalize(string text) => text.Length > 0 && char.IsLower(text[0]) ? char.ToUpperInvariant(text[0]) + text[1..] : text;

    /// <summary>まとまりの後ろに書く補足(多段攻撃の扱い、条件付きの威力、追加の回復)。</summary>
    /// <remarks>多段攻撃を合計とみなすことは計算の前提なので必須。条件付きの威力・追加の効果での結果は補足。</remarks>
    private IEnumerable<TooltipLine> Notes(ComparisonResult result, uint displayedId)
    {
        if (result.Table is not { } table)
        {
            yield break;
        }

        var view = Viewpoint.For(result, displayedId);
        foreach (var s in view.Own.Concat(view.Other).Where(s => s.Component?.HitsInTotal != null))
        {
            yield return TooltipLine.Required(Fill("Perf.HitsInTotal", actionName(s.ActionId), s.Component!.Value, s.Component.HitsInTotal!));
        }

        // 効果中の比較を先に書いた場合は、同じ条件付きの威力を繰り返さない。
        foreach (var v in result.Practical is { Kind: PracticalKind.StateVariants, Primary: not null } ? [] : result.Variants)
        {
            yield return TooltipLine.Of(TooltipInfoKind.Supplement, DescribeVariant(v, view));
        }

        if (result.Bonus is { } bonus)
        {
            yield return TooltipLine.Of(
                TooltipInfoKind.Supplement,
                Fill("Perf.Bonus", actionName(bonus.BonusActionId), bonus.BonusPotency, DescribeBonusTarget(result, bonus), DescribeRows(bonus.Table, view, result.Rule.Metric)));
        }
    }

    /// <summary>
    /// 開発者表示の、比較ごとの詳しい計算。比較の見出しの下に、対象数ごとの値・計算(原文を含む)・同威力になる対象数(16体まで)・
    /// 比較条件の全文を、1つのまとまりとして列をそろえて書く。補足の文は、そのまとまりの後に書く。
    /// </summary>
    private void AddDetails(List<string> lines, ComparisonResult result, uint displayedId)
    {
        var metric = result.Rule.Metric;
        var view = Viewpoint.For(result, displayedId);
        var group = $"perf:{result.Rule.Id}";
        var notes = new List<string>();
        if (result.Table is { } table)
        {
            lines.Add($"{loc.Get($"Perf.CompareLabel.{metric}")}: {Fill("Perf.Versus", DescribeSteps(view.Own), DescribeSteps(view.Other))}");

            // 対象数ごとの値は、自分・相手の数値を右揃えにして、結果の列もそろえる。
            // 計算や条件の行とは項目名の長さが大きく違うので、別のまとまりにする。
            lines.AddRange(view.Rows(table).Take(RowCount(table)).Select(r => TooltipRow.Item(
                group + ":rows", Fill($"Perf.RowTargets.{metric}", r.Targets), TooltipRow.Right(Number(r.Own)), loc.Get("Perf.RowVersus"),
                TooltipRow.Right(Number(r.Other)), Fill("Perf.RowOutcome", loc.Get($"Perf.Outcome.{r.Outcome}")))));
            lines.Add(TooltipRow.Item(group, loc.Get("Perf.Calculation"), Fill("Perf.Versus", DescribeFormula(view.Own), DescribeFormula(view.Other))));
            lines.Add(TooltipRow.Split(group, table.EqualTargets.Count > 0
                ? Fill($"Perf.Equal.{metric}", string.Join(loc.Get("Perf.List"), table.EqualTargets))
                : Fill($"Perf.NoEqual.{metric}", table.Rows.Count)));

            notes.AddRange(view.Own.Concat(view.Other).Where(s => s.Component?.HitsInTotal != null)
                .Select(s => Fill("Perf.HitsInTotal", actionName(s.ActionId), s.Component!.Value, s.Component.HitsInTotal!)));
            notes.AddRange(result.Variants.Select(v => DescribeVariant(v, view)));

            if (result.Bonus is { } bonus)
            {
                notes.Add(Fill(
                    "Perf.Bonus", actionName(bonus.BonusActionId), bonus.BonusPotency, DescribeBonusTarget(result, bonus), DescribeRows(bonus.Table, view, metric)));
            }
        }

        if (result.Reasons.Count > 0)
        {
            lines.Add(TooltipRow.Item(group, loc.Get("Perf.ReasonLabel"), DescribeReasons(result)));
        }

        var conditions = new List<string> { Fill("Perf.Level", result.Level) };
        conditions.AddRange(result.Rule.Conditions.Select(c => loc.Get($"Perf.Condition.{c}")));
        if (result.Rule.Basis is { } basis)
        {
            conditions.Add(loc.Get($"Perf.Basis.{basis}"));
        }

        // シートの基礎値は、特性やスキルスピードで標準の Tooltip と食い違う。現在の値を読めたときだけ秒数を書く。
        var recasts = result.Baseline.Concat(result.Candidate).Select(s => s.CurrentRecastMs).Distinct().ToList();
        if (result.Status == ComparisonStatus.Comparable && recasts is [{ } recast])
        {
            conditions.Add(Fill("Perf.SameRecast", Seconds(recast)));
        }

        conditions.Add(loc.Get($"Perf.TheoryNote.{metric}"));
        lines.Add(TooltipRow.Item(group, loc.Get("Perf.ConditionLabel"), string.Join(loc.Get("Perf.List"), conditions)));
        lines.AddRange(notes);
    }

    /// <summary>複数回攻撃する直接効果(1回分×回数、合計とみなした値、別の効果中に回数が変わる値)。単発の値は含めない。</summary>
    private static IEnumerable<PotencyComponent> HitComponents(PotencyProfile profile) => profile.Components
        .Where(c => c is { Kind: PotencyKind.Damage or PotencyKind.Heal, BarrierBasis: null } && (c.Hits > 1 || c.HitsInTotal != null));

    /// <summary>
    /// 複数回攻撃の合計(「合計威力：540（180×3回）」)。説明文の値が合計のときは、その旨を書き、回数を掛けない。
    /// 詳細表示以降は、回数の根拠(合計とみなす理由、回数を変える効果の説明文)を添える。合計とみなすことは計算の前提なので必須で、
    /// 比較の注記(<paramref name="written"/>)に同じ文があれば繰り返さない。単発の値には何も書かない。
    /// </summary>
    private List<TooltipLine> SummarizeHits(PotencyProfile profile, TooltipDisplayMode mode, IReadOnlyList<TooltipLine> written)
    {
        var result = new List<TooltipLine>();
        foreach (var c in HitComponents(profile))
        {
            result.Add(TooltipLine.Required(DescribeHits(c)));
            if (mode == TooltipDisplayMode.Normal)
            {
                continue;
            }

            var basis = c.HitsInTotal is { } total
                ? TooltipLine.Required(Fill("Perf.HitsInTotal", actionName(profile.ActionId), c.Value, total))
                : TooltipLine.Of(TooltipInfoKind.Evidence, c.GrantedByActionId is { } by
                    ? Fill("Perf.Hits.GrantedSource", actionName(by), c.Hits, actionName(profile.ActionId), c.Value)
                    : Fill("Perf.Hits.PerHitSource", c.Value, c.Hits));
            if (!written.Concat(result).Any(l => l.Parts.Any(p => p.Text == basis.Parts[0].Text)))
            {
                result.Add(basis);
            }
        }

        return result;
    }

    private string DescribeHits(PotencyComponent c)
    {
        var kind = c.Kind == PotencyKind.Heal ? "Heal" : "Damage";
        var label = loc.Get($"Perf.Hits.Label.{kind}");
        label = c.GrantedByActionId is { } by ? Fill("Perf.Hits.GrantedLabel", actionName(by), label)
            : c.Condition is { } condition ? Fill("Perf.Hits.ConditionalLabel", loc.Get($"Perf.ConditionKind.{condition.Kind}"), label)
            : label;
        var total = Number(PotencyCalculator.MainTarget(c));
        var value = c.HitsInTotal is { } hits ? Fill("Perf.Hits.ListedValue", total, hits)
            : c.Falloff is { } falloff
                ? Fill("Perf.Hits.FalloffValue", total, c.Value, c.Hits, Number(PotencyCalculator.AdditionalTarget(c)), Number(c.Value * falloff.RemainingRatio))
            : Fill("Perf.Hits.Value", total, c.Value, c.Hits);
        return Fill("Perf.Hits.Line", label, value);
    }

    private static IEnumerable<PotencyComponent> FalloffComponents(PotencyProfile profile) =>
        profile.Components.Where(c => c is { Kind: PotencyKind.Damage, Falloff: not null });

    /// <summary>通常表示の減衰。威力が条件しだいで決まらなければ、割合だけを書く。</summary>
    private IEnumerable<string> SummarizeFalloff(PotencyProfile profile)
    {
        if (profile.FindPrimary(PotencyKind.Damage) is { } primary)
        {
            return primary.Falloff != null ? [DescribeFalloff(primary)] : [];
        }

        // 減衰しない値も混ざるときは、どの値の減衰か分からなくなるので書かない。
        var ratios = profile.Components.Where(c => c.Kind == PotencyKind.Damage).Select(c => c.Falloff?.RemainingRatio).Distinct().ToList();
        return ratios is [{ } ratio] ? [Fill("Perf.FalloffRatio", Number(ratio * 100))] : [];
    }

    /// <summary>
    /// 詳細表示の減衰。割合と条件の種類が同じ値が2つ以上あれば(ステップの成功回数ごとの威力など)、共通の割合と条件を見出しに1回だけ書き、
    /// 値ごとの行にまとめる。割合か条件が違う値は、まとめない。
    /// </summary>
    private IEnumerable<TooltipLine> DescribeFalloffs(PotencyProfile profile)
    {
        foreach (var group in FalloffComponents(profile).GroupBy(c => (c.Falloff!.RemainingRatio, c.Condition?.Kind)))
        {
            if (group.Count() == 1)
            {
                yield return TooltipLine.Required(DescribeFalloff(group.First()));
                continue;
            }

            var heading = Fill("Perf.FalloffRatio", Number(group.Key.RemainingRatio * 100));
            yield return TooltipLine.Heading(group.Key.Kind is { } kind ? Fill("Perf.FalloffConditional", loc.Get($"Perf.ConditionKind.{kind}"), heading) : heading);
            foreach (var c in group)
            {
                yield return TooltipLine.Required(TooltipRow.Item("perf:falloff", Fill("Perf.FalloffRowLabel", Number(PotencyCalculator.MainTarget(c))), Fill(
                    "Perf.FalloffRow", Number(PotencyCalculator.AdditionalTarget(c)),
                    Number(PotencyCalculator.Total(c, 2, hitsMultipleTargets: true)), Number(PotencyCalculator.Total(c, 3, hitsMultipleTargets: true)))));
            }
        }
    }

    private string DescribeFalloff(PotencyComponent c)
    {
        var text = Fill(
            "Perf.Falloff",
            Number(PotencyCalculator.MainTarget(c)),
            Number(PotencyCalculator.AdditionalTarget(c)),
            Number(c.Falloff!.RemainingRatio * 100),
            Number(PotencyCalculator.Total(c, 2, hitsMultipleTargets: true)),
            Number(PotencyCalculator.Total(c, 3, hitsMultipleTargets: true)));
        return c.Condition is { } condition ? Fill("Perf.FalloffConditional", loc.Get($"Perf.ConditionKind.{condition.Kind}"), text) : text;
    }

    /// <summary>条件付きの威力での結果。条件の原文は英語なので、種類と値だけを書く。原文は開発者表示に出る。</summary>
    private string DescribeVariant(ConditionalVariant v, Viewpoint view)
    {
        var (own, other) = view.IsCandidate ? (v.Candidate, v.Baseline) : (v.Baseline, v.Candidate);
        var trend = v.Trend!;
        var parts = (trend.EqualAt is { } equal ? [Fill("Perf.VariantEqual", equal)] : Array.Empty<string>())
            .Append(trend.FirstHigher is { } first
                ? Fill(view.IsCandidate ? "Perf.VariantHigher" : "Perf.VariantLower", first)
                : loc.Get("Perf.VariantNever"));
        return Fill(
            "Perf.Variant", loc.Get($"Perf.ConditionKind.{v.Condition.Kind}"), Number(PotencyCalculator.MainTarget(own)),
            Number(PotencyCalculator.MainTarget(other)), string.Join(loc.Get("Perf.List"), parts));
    }

    private void AddDeveloperLines(List<string> lines, PerformanceInfo info)
    {
        var profile = info.Profile;
        var unlock = !info.HasUnlockCondition ? "Perf.LevelOnly"
            : info.IsUnlocked switch { true => "Perf.Unlocked", false => "Perf.NotUnlocked", null => "Perf.UnlockUnknown" };
        lines.Add($"{loc.Get("Perf.DevStatus")}: {loc.Get($"Perf.Status.{profile.Status}")}");
        lines.Add($"{loc.Get("Perf.DevUnlock")}: {loc.Get(unlock)}");
        lines.Add($"{loc.Get("Perf.DevComponents")}: {JoinOrNone(profile.Components.Select(DescribeComponent))}");
        lines.Add($"{loc.Get("Perf.DevUnsupported")}: {JoinOrNone(profile.Unsupported.Select(l => $"{l.Text} [{loc.Get($"Perf.Unsupported.{l.Reason}")}]"))}");
        lines.Add(info.Comparisons.Count == 0
            ? loc.Get("Perf.DevNoRule")
            : $"{loc.Get("Perf.DevRule")}: {string.Join(loc.Get("Perf.List"), info.Comparisons.Select(r => $"{r.Rule.Id} ({r.Rule.Kind}, {r.Status}, {loc.Get($"Perf.Rounding.{r.Rounding}")})"))}");
        lines.AddRange(info.Comparisons.Select(r =>
            $"{loc.Get("Perf.DevRecast")}: {string.Join(loc.Get("Perf.List"), r.Baseline.Concat(r.Candidate).DistinctBy(s => s.ActionId).Select(DescribeRecast))}"));
        lines.Add($"{loc.Get("Perf.DevBefore")}: {Truncate(profile.RawDescription)}");
        lines.Add($"{loc.Get("Perf.DevAfter")}: {Truncate(profile.EvaluatedDescription)}");
    }

    private string DescribeRecast(ResolvedStep s) => Fill(
        "Perf.DevRecastStep", actionName(s.ActionId),
        s.CurrentRecastMs is { } current ? Fill("Perf.DevRecastUnit", Seconds(current)) : loc.Get("Perf.DevRecastUnknown"), Number(s.Recast100ms / 10m))
        + Fill(
            "Perf.DevRecastGcd",
            s.GcdRecast100ms is { } gcd ? Fill("Perf.DevRecastUnit", Number(gcd / 10m)) : loc.Get("Perf.DevNone"),
            s.OwnRecast100ms is { } own ? Fill("Perf.DevRecastUnit", Number(own / 10m)) : loc.Get("Perf.DevNone"),
            s.MaxCharges);

    /// <summary>標準の Tooltip と同じく、10ミリ秒未満を切り捨てる。</summary>
    private static string Seconds(int milliseconds) => Number(milliseconds / 10 / 100m);

    /// <summary>追加の効果が、どちらのアクションに適用されるか。</summary>
    private string DescribeBonusTarget(ComparisonResult result, BonusScenario bonus) =>
        bonus is { AppliesToBaseline: true, AppliesToCandidate: true }
            ? loc.Get("Perf.BonusBoth")
            : Fill("Perf.BonusOne", DescribeSteps(bonus.AppliesToCandidate ? result.Candidate : result.Baseline));

    /// <summary>詳細表示に出す対象数の行数。結果が変わる対象数まで、3〜6行。</summary>
    private static int RowCount(ComparisonTable table) => Math.Clamp((table.FirstHigher ?? 0) + 1, 3, MaximumRows);

    private string DescribeRows(ComparisonTable table, Viewpoint view, ComparisonMetric metric)
    {
        var count = RowCount(table);
        return string.Join(loc.Get("Perf.List"), view.Rows(table).Take(count).Select(r => Fill(
            $"Perf.Row.{metric}", r.Targets, Number(r.Own), Number(r.Other), loc.Get($"Perf.Outcome.{r.Outcome}"))));
    }

    private string DescribeSteps(IReadOnlyList<ResolvedStep> steps) => string.Join(
        loc.Get("Perf.Plus"),
        steps.Select(s => steps.Count == 1 && s.Count == 1 ? actionName(s.ActionId) : Fill("Perf.Step", actionName(s.ActionId), s.Count)));

    private string DescribeFormula(IReadOnlyList<ResolvedStep> steps) => string.Join(loc.Get("Perf.Plus"), steps.Select(DescribeFormula));

    private string DescribeFormula(ResolvedStep step)
    {
        var text = "0";
        if (step.Component is { } c)
        {
            var main = Number(PotencyCalculator.MainTarget(c));
            text = !step.HitsMultipleTargets ? main
                : c.Falloff is { } falloff
                    ? Fill("Perf.PerTargetFalloff", main, Number(PotencyCalculator.AdditionalTarget(c)), Number(falloff.RemainingRatio * 100), falloff.OriginalText)
                : Fill("Perf.PerTarget", main);
        }

        return step.Count == 1 ? text : Fill("Perf.Step", text, step.Count);
    }

    private string DescribeComponent(PotencyComponent c)
    {
        var value = c.BarrierBasis is { } basis ? Fill($"Perf.Barrier.{basis}", c.Value) : c.Value.ToString(CultureInfo.InvariantCulture);
        var hits = (c.Hits > 1 ? $"×{c.Hits}" : c.HitsInTotal is { } total ? Fill("Perf.DevHitsInTotal", total) : string.Empty)
            + (c.GrantedByActionId is { } by ? Fill("Perf.DevGrantedBy", actionName(by)) : string.Empty);
        var duration = c.DurationSeconds is { } seconds ? $" / {seconds}s" : string.Empty;
        var falloff = c.Falloff is { } f ? $" / {f.OriginalText}" : string.Empty;
        return $"{loc.Get($"Perf.Kind.{c.Kind}")} {value}{hits}{duration}{falloff}{DescribeCondition(c)}";
    }

    private string DescribeCondition(PotencyComponent c) => c.Condition is { } condition
        ? $" [{loc.Get($"Perf.ConditionKind.{condition.Kind}")}: {condition.Text}]"
        : string.Empty;

    private string DescribeReasons(ComparisonResult result) => string.Join(
        loc.Get("Perf.List"),
        result.Reasons.Distinct().Select(r => loc.Get($"Perf.Reason.{r.Reason}") + (r.Detail == 0 ? string.Empty : $" ({actionName(r.Detail)})")));

    private string JoinOrNone(IEnumerable<string> items)
    {
        var text = string.Join(loc.Get("Perf.List"), items);
        return text.Length > 0 ? text : loc.Get("Perf.DevNone");
    }

    private string Truncate(string text)
    {
        var line = text.Replace('\n', ' ');
        return line.Length <= MaximumDescriptionLength ? line : line[..MaximumDescriptionLength] + loc.Get("Perf.Truncated");
    }

    private string Fill(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, loc.Get(key), args);

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    /// 比較結果を、表示中のアクションから見た向きに並べ替える。計算結果は変えない。
    /// 比べる側にも基準側にもなければ、比べる側から見る。
    /// </summary>
    private sealed record Viewpoint(bool IsCandidate, IReadOnlyList<ResolvedStep> Own, IReadOnlyList<ResolvedStep> Other)
    {
        /// <summary>表示中のアクションから見た1次式の判定。</summary>
        public TargetCountTrend Trend(TargetCountTrend trend) => IsCandidate ? trend : trend.Reverse();

        public static Viewpoint For(ComparisonResult result, uint displayedId)
        {
            var isBaselineOnly = result.Baseline.Any(s => s.ActionId == displayedId) && result.Candidate.All(s => s.ActionId != displayedId);
            return isBaselineOnly
                ? new(false, result.Baseline, result.Candidate)
                : new(true, result.Candidate, result.Baseline);
        }

        public IReadOnlyList<ViewRow> Rows(ComparisonTable table) => table.Rows
            .Select(r => IsCandidate
                ? new ViewRow(r.Targets, r.Candidate, r.Baseline, r.Outcome)
                : new ViewRow(r.Targets, r.Baseline, r.Candidate, Reverse(r.Outcome)))
            .ToList();

        private static ComparisonOutcome Reverse(ComparisonOutcome outcome) => outcome switch
        {
            ComparisonOutcome.Higher => ComparisonOutcome.Lower,
            ComparisonOutcome.Lower => ComparisonOutcome.Higher,
            _ => outcome,
        };
    }

    /// <param name="Own">表示中のアクションの合計。</param>
    /// <param name="Outcome">表示中のアクションから見た結果。</param>
    private sealed record ViewRow(int Targets, decimal Own, decimal Other, ComparisonOutcome Outcome);
}
