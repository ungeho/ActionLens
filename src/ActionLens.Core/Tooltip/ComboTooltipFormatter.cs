// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tooltip;

/// <summary>
/// コンボどうしの比較を、表示モードに応じた行の列に変換する。向きは常に「範囲から見た単体」にそろえる。
/// 詳細表示は結論と境界だけにまとめ、手順の全体と対象数ごとの一覧は開発者表示に出す。
/// </summary>
public sealed class ComboTooltipFormatter(ILocalizer loc, Func<uint, string> actionName)
{
    private const int MaximumRows = 6;

    /// <summary>1周がこれより長ければ、順番ではなくアクションごとの回数で書く。</summary>
    private const int MaximumOrderedGcds = 10;

    private static readonly string[] Sides = ["Single", "Area"];

    /// <summary>このクラスが使う翻訳キーの一覧。リソースと効果の名称は、ルールのデータにある ID から作る。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Enum.GetNames<ComboKind>().SelectMany(k => Sides.Select(s => $"Perf.Combo.Name.{k}.{s}")),
        .. Enum.GetNames<ComboKind>().Select(k => $"Perf.Combo.Block.{k}"),
        .. Enum.GetNames<ComboAssumption>().Select(a => $"Perf.Combo.Assumption.{a}"),
        .. Enum.GetNames<GaugeReason>().Select(r => $"Perf.Combo.GaugeReason.{r}"),
        .. Enum.GetNames<GaugeExclusion>().Select(r => $"Perf.Combo.GaugeExclusion.{r}"),
        .. ComboRuleSet.LoadEmbedded().Resources.Select(r => $"Perf.Combo.Resource.{r.Id}"),
        .. ComboRuleSet.LoadEmbedded().Effects.Select(e => $"Perf.Combo.Effect.{e.Id}"),
        .. new[]
        {
            "Summary", "SummaryTimed", "SummaryPerGcd", "Heading", "HeadingNote", "Advantage", "AdvantageNever", "BasisTime", "BasisUnknown", "BranchNote",
            "Single", "Area", "AverageDivide", "AverageResult", "PerTarget", "OneTarget", "IntervalNote", "Boundary", "PerSecond", "GcdConclusion", "GcdSame", "PositionalShort", "SharedFollowUp",
            "GainsShort", "GainsHeading", "GainOf", "GainExtra", "EffectShort", "RestoreShort", "DamageOverTimeShort", "HealShort", "Remarks", "DetailedNote", "PremiseSeparator",
            "Premise.SameTargets", "Premise.AreaHitsAll", "NotePremise.SameTargets", "NotePremise.AreaHitsAll",
            "Higher", "Equal", "HigherAfterEqual", "Never", "ShortHigher", "ShortEqual", "ShortNever", "SameOverTime", "TimingUnknown",
            "Positional", "Branch", "Indeterminate", "Route", "BranchName", "Arrow", "SegmentSeparator", "Segment", "Step", "StepCount", "Boosted", "Rows", "Row", "RowsTimed", "RowTimed",
            "Interval", "PositionalRows", "Gains", "GainAmount", "GainUnknown", "EffectGrant", "EffectCombo", "EffectSeconds", "EffectChance", "EffectExtend",
            "DamageOverTime", "DamageOverTimeItem", "DamageOverTimeTotal", "Heal", "HealItem", "Notes", "ProcNote", "CriticalNote", "Level", "DevRule",
            "SummaryGauge", "DirectOnly", "GaugeHeading", "GaugePremiseLabel", "GaugePremise", "GaugeCycle", "GaugeCycleNone", "GaugeSpenderLabel", "GaugeSpenderRange", "TargetsFrom", "TargetsOne", "TargetsSpan",
            "GaugeFollowUpLabel", "GaugeFollowUp", "GaugePremiseAbility", "GaugeCycleAbility", "GaugeNote", "DirectHeading", "GaugeUnavailable", "GaugeDev", "GaugeDevSpender", "GaugeDevFollowUp", "GaugeDevRows", "GaugeDevExcluded", "GaugeDevExcludedItem",
            "SummaryGaugeConditions", "ExtraActive", "ExtraActiveAllHit", "ExtraInactive", "ExtraSame", "ExtraUnavailableShort", "GaugeExtraConclusion", "GaugeExtraPremise", "GaugeExtraPremiseAreaOnly", "GaugeExtraNote", "GaugeExtraNoteBrief", "GaugeExtraUnavailable",
            "GaugeDevExtra", "GaugeDevNearTie",
        }.Select(k => $"Perf.Combo.{k}"),
        .. NearTieText.RequiredKeys,
    ];

    public IReadOnlyList<string> Format(TooltipDisplayMode mode, IReadOnlyList<ComboResult> results) =>
        TooltipBlocks.Render(Lines(mode, results), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行。結論(見出し)、優劣が変わる対象数、平均威力/GCDでの結論、方向指定と後に続く技の注記、前提、理論値の注記は必須情報。
    /// 合計・GCD数・平均の式は根拠、追加効果・継続ダメージ・回復は補足。
    /// </summary>
    public IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, IReadOnlyList<ComboResult> results)
    {
        var lines = new List<TooltipLine>();
        foreach (var result in results.OrderBy(r => r.Rule.Kind))
        {
            if (!result.IsDetermined)
            {
                // まだ習得していないだけなら、通常表示では何も出さない。
                if (mode != TooltipDisplayMode.Normal || result.Reasons.Any(r => r.Reason != ComparisonReason.NotLearnedAtLevel))
                {
                    lines.Add(TooltipLine.Required(Fill("Indeterminate", Name(result, "Area"), string.Join(List, result.Reasons.Select(r =>
                        loc.Get($"Perf.Reason.{r.Reason}") + (r.Detail == 0 ? string.Empty : $" ({actionName(r.Detail)})"))))));
                }

                continue;
            }

            if (mode == TooltipDisplayMode.Detailed)
            {
                AddBlock(lines, result);
                continue;
            }

            var text = new List<string>();
            AddSummary(text, result);
            if (mode == TooltipDisplayMode.Developer)
            {
                AddFullDetails(text, result);
                text.Add(Fill(
                    "DevRule", result.Rule.Id, string.Join("/", result.Pairs.Select(p => $"{p.Single.GcdCount} GCD, {Seconds(p.Single.TotalMs)}")),
                    $"{result.Area!.GcdCount} GCD, {Seconds(result.Area.TotalMs)}", result.Area.Steps.All(s => s.CurrentRecastMs != null) ? "current" : "sheet"));
            }

            lines.AddRange(TooltipLine.Required(text));
        }

        if (mode == TooltipDisplayMode.Detailed && results.Where(r => r.IsDetermined).OrderBy(r => r.Rule.Kind).ToList() is { Count: > 0 } determined)
        {
            AddShared(lines, determined);
        }

        return lines;
    }

    private string List => loc.Get("Perf.List");

    /// <summary>主に見せる比較。GCD の間隔が違うなら、時間あたりを優先する。</summary>
    private static ComboTable Primary(ComboPair pair) => pair.PerTime ?? pair.PerGcd;

    private static ComboTable? PrimaryPositional(ComboPair pair) => pair.PerTime == null ? pair.Positional : pair.PerTimePositional;

    /// <summary>
    /// 比較の前提。手順の性質で決める(計算には使わない)。単体コンボと範囲コンボなら、範囲はN体すべてに、単体は1体に命中する場合。
    /// </summary>
    private static ComparisonPremise Premise(ComboResult result) => result.Area == null
        ? ComparisonPremise.None
        : ComparisonPremises.Of(result.Area.Steps.Concat(result.Pairs.SelectMany(p => p.Single.Steps)).Select(s => s.HitsMultipleTargets));

    private string PremisePrefix(ComboResult result) => Premise(result) is var p && p == ComparisonPremise.None
        ? string.Empty
        : Get($"Premise.{p}") + Get("PremiseSeparator");

    private string PremiseNote(IReadOnlyList<ComboResult> results) => ComparisonPremises.Combine(results.Where(r => r.IsDetermined).Select(Premise)) is var p && p == ComparisonPremise.None
        ? string.Empty
        : Get($"NotePremise.{p}");

    /// <summary>ゲージを含めた比較を計算できた場合の結果。分岐のない比較だけで使う。</summary>
    private static ComboGaugeResult? Gauge(ComboResult result) => result.Pairs is [{ Gauge: { IsDetermined: true } gauge }] ? gauge : null;

    /// <summary>追加攻撃の前提のアクションの名前(ルールの指定から)。</summary>
    private string ExtraRequires(ComboResult result) => string.Join(List, result.Rule.Extras.Select(x => actionName(x.Requires)).Distinct());

    /// <summary>ゲージを含めた比較を指定したのに、計算できなかったか。</summary>
    private static bool GaugeFailed(ComboResult result) => result.Rule.Gauge != null && Gauge(result) == null;

    /// <summary>通常表示の結論。時間あたりで比べるときだけ、平均威力/GCD の結論を2行目に書く。</summary>
    private void AddSummary(List<string> lines, ComboResult result)
    {
        var main = result.Pairs[0];
        if (Gauge(result) is { } gauge)
        {
            // ゲージを消費技で使う場合の結論を書く。直接威力の比較は詳細表示に残す。
            var resource = Get($"Resource.{gauge.Resource}");
            var singleName = Name(result, "Single");
            // 対象数と僅差の対象数がどちらも同じ条件だけを、1行にまとめる。
            var differing = gauge.Extras.Where(x => !x.Table.SameConclusion(gauge.Table!)
                || !(x.NearTieTargets ?? []).SequenceEqual(gauge.NearTieTargets ?? [])).ToList();
            if (differing.Count > 0)
            {
                // 条件(土遁の術の効果中など)で対象数が変わるなら、条件ごとの短い行にする。前提が優先する条件(効果中)を先に書く。
                lines.Add(Fill("SummaryGaugeConditions", Name(result, "Area"), PremisePrefix(result), resource));
                foreach (var extra in gauge.Extras)
                {
                    lines.Add(TooltipRow.Item("combo:summary", Fill("ExtraActiveAllHit", actionName(extra.RequiresActionId), actionName(extra.ActionId)),
                        Conclude(extra.Table, singleName) + NearTieText.Of(loc, extra.NearTieTargets)));
                }

                lines.Add(TooltipRow.Item("combo:summary", Fill("ExtraInactive", string.Join(List, gauge.Extras.Select(x => actionName(x.RequiresActionId)).Distinct())),
                    Conclude(gauge.Table!, singleName) + NearTieText.Of(loc, gauge.NearTieTargets)));
            }
            else
            {
                // 条件を変えても結論が同じなら1行にまとめ、その条件も同じであることを添える。
                var notes = string.Concat(gauge.Extras.Select(x => Fill("ExtraSame", actionName(x.RequiresActionId))))
                    + (gauge.ExtraUnresolved ? Fill("ExtraUnavailableShort", ExtraRequires(result)) : string.Empty);
                lines.Add(Fill("SummaryGauge", Name(result, "Area"), Conclude(gauge.Table!, singleName) + NearTieText.Of(loc, gauge.NearTieTargets), notes, PremisePrefix(result), resource));
            }

            if (result.Rule.Assumptions.Contains(ComboAssumption.SameFinisher))
            {
                lines.Add(Get("SharedFollowUp"));
            }

            return;
        }

        var table = Primary(main);
        var single = Name(result, "Single");
        var extras = new List<string>();
        if (result.TimingUnknown)
        {
            extras.Add(Get("TimingUnknown"));
        }
        else if (main.PerTime != null && main.PerTime.SameConclusion(main.PerGcd))
        {
            extras.Add(Get("SameOverTime"));
        }

        // 分岐や方向指定で対象数が変わる場合だけ、その対象数を添える。
        if (OtherBranches(result) is { Count: > 0 } branches)
        {
            extras.Add(Fill("Branch", string.Join("/", branches)));
        }

        var positional = result.Pairs.Where(p => PrimaryPositional(p) is { } x && !x.SameConclusion(Primary(p)))
            .Select(p => Short(PrimaryPositional(p)!)).Distinct().ToList();
        if (positional.Count > 0)
        {
            extras.Add(Fill("Positional", string.Join("/", positional)));
        }

        // このレベルでゲージを得ないだけなら、直接威力の比較がそのまま結果なので印は付けない。
        if (GaugeFailed(result) && result.Pairs.Any(p => p.Gauge?.Failed == true))
        {
            extras.Add(Get("DirectOnly"));
        }

        lines.Add(Fill(main.PerTime == null ? "Summary" : "SummaryTimed", Name(result, "Area"), Conclude(table, single), string.Concat(extras), PremisePrefix(result)));

        var second = new List<string>();
        if (main.PerTime != null && !main.PerTime.SameConclusion(main.PerGcd))
        {
            second.Add(Fill("SummaryPerGcd", Short(main.PerGcd)));
        }

        if (result.Rule.Assumptions.Contains(ComboAssumption.SameFinisher))
        {
            second.Add(Get("SharedFollowUp"));
        }

        if (second.Count > 0)
        {
            lines.Add(string.Join(List, second));
        }
    }

    private List<string> OtherBranches(ComboResult result) =>
        result.Pairs.Skip(1).Where(p => !Primary(p).SameConclusion(Primary(result.Pairs[0]))).Select(p => Short(Primary(p))).Distinct().ToList();

    /// <summary>詳細表示の1件分。見出し、平均の式、優劣が変わる対象数だけを書く。</summary>
    private void AddBlock(List<TooltipLine> lines, ComboResult result)
    {
        var area = result.Area!;
        var main = result.Pairs[0];
        var timed = main.PerTime != null;

        var notes = new List<string>();
        if (timed)
        {
            notes.Add(Get("BasisTime"));
        }
        else if (result.TimingUnknown)
        {
            notes.Add(Get("BasisUnknown"));
        }

        if (OtherBranches(result) is { Count: > 0 } others)
        {
            notes.Add(Fill("BranchNote", string.Join("/", others)));
        }

        // ゲージを含めた比較を計算できれば、先に書く。直接威力の比較は、その後に見出しを変えて続ける。
        var gauge = Gauge(result);
        if (gauge != null)
        {
            AddGaugeBlock(lines, result, gauge);
        }

        // 見出しの前を1行空けて、ほかの情報と区切る。
        lines.Add(TooltipLine.Blank);
        lines.Add(TooltipLine.Required(Fill(result.Rule.Gauge != null ? "DirectHeading" : "Heading", Get($"Block.{result.Rule.Kind}"), Advantage(Primary(main)))
            + (notes.Count > 0 ? Fill("HeadingNote", string.Join(List, notes)) : string.Empty)));
        if (gauge == null && result.Pairs is [{ Gauge: { } failed }] && GaugeFailed(result))
        {
            lines.Add(TooltipLine.Required(Fill("GaugeUnavailable", string.Join(List, failed.Reasons.Select(r => Get($"GaugeReason.{r}"))))));
        }

        // 平均の式と境界の行は、1つのまとまりとして、コロンと式の各部の位置をそろえる。
        var group = $"combo:{result.Rule.Id}";

        // 分岐しても威力と長さが同じなら、1つにまとめる。
        var distinct = result.Pairs.DistinctBy(p => (p.Single.Total(1), p.Single.Total(1, positional: true), p.Single.GcdCount, p.Single.TotalMs)).ToList();
        foreach (var pair in distinct)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, Average(group, Get("Single") + (distinct.Count > 1 ? BranchOf(pair) : string.Empty), pair.Single, string.Empty, timed)));
        }

        lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, Average(group, Get("Area"), area, Get(area.Total(2) == area.Total(1) * 2 ? "PerTarget" : "OneTarget"), timed)));

        var boundaries = distinct.GroupBy(p => string.Join(",", BoundaryRows(Primary(p)).Select(x => x.Targets))).ToList();
        foreach (var boundary in boundaries)
        {
            var branch = boundaries.Count > 1 ? string.Concat(boundary.Select(BranchOf)) : string.Empty;
            AddBoundary(lines, result.Rule.Id, branch, boundary.Select(Primary).ToList(), timed);
        }

        if (timed)
        {
            lines.Add(TooltipLine.Required(main.PerTime!.SameConclusion(main.PerGcd)
                ? Get("GcdSame")
                : Fill("GcdConclusion", Short(main.PerGcd))));
        }

        foreach (var pair in distinct.Where(p => PrimaryPositional(p) is { } x && !x.SameConclusion(Primary(p))))
        {
            var table = PrimaryPositional(pair)!;
            lines.Add(TooltipLine.Required(Fill(
                "PositionalShort", distinct.Count > 1 ? BranchOf(pair) : string.Empty, Scaled(table.Rows[0].SingleAverage, timed) + Unit(timed), Advantage(table))));
        }

        if (result.Rule.Assumptions.Contains(ComboAssumption.SameFinisher))
        {
            lines.Add(TooltipLine.Required(Get("SharedFollowUp")));
        }
    }

    /// <summary>
    /// ゲージを含めた比較のまとまり。見出し、前提(何で使い切るか)、1周の GCD 数、優劣が変わる対象数、対象数ごとの消費技、条件付きであることの注記。
    /// </summary>
    private void AddGaugeBlock(List<TooltipLine> lines, ComboResult result, ComboGaugeResult gauge)
    {
        var resource = Get($"Resource.{gauge.Resource}");
        var group = $"combo:{result.Rule.Id}:gauge";
        // 条件ごとの結論は項目名が長いので、前提と周回の内訳は別のまとまりでそろえる。
        var cycle = gauge.Extras.Count > 0 ? $"{group}:cycle" : group;
        var spenders = string.Join("/", gauge.Spenders.Select(s => actionName(s.ActionId)));
        lines.Add(TooltipLine.Blank);
        var baseConclusion = Advantage(gauge.Table!) + NearTieText.Of(loc, gauge.NearTieTargets);

        // 追加攻撃の発生する条件(土遁の術の効果中)の結論を優先して見出しに書き、条件のない結論は、その後の行に書く。
        var heading = gauge.Extras.Count == 0 ? baseConclusion : string.Join(List, gauge.Extras.Select(x =>
            Fill("GaugeExtraConclusion", actionName(x.RequiresActionId), Advantage(x.Table) + NearTieText.Of(loc, x.NearTieTargets))));
        lines.Add(TooltipLine.Required(Fill("GaugeHeading", Get($"Block.{result.Rule.Kind}"), resource, heading)));
        foreach (var extra in gauge.Extras)
        {
            var label = Fill("ExtraActive", actionName(extra.RequiresActionId));
            lines.Add(TooltipLine.Required(TooltipRow.Item(group, label, Fill(
                extra.SingleUses == 0 ? "GaugeExtraPremiseAreaOnly" : "GaugeExtraPremise",
                actionName(extra.ActionId), Number(PotencyCalculator.MainTarget(extra.Component)), extra.AreaUses, extra.SingleUses))));
            foreach (var row in BoundaryRows(extra.Table))
            {
                lines.Add(TooltipLine.Required(TooltipRow.Split(group, Fill("Boundary", row.Targets, string.Empty, Number(row.AreaAverage), Number(row.SingleAverage), string.Empty))));
            }
        }

        // 条件のない結論は、条件付きの結論のすぐ後に書く。
        if (gauge.Extras.Count > 0)
        {
            lines.Add(TooltipLine.Required(TooltipRow.Item(group, Fill("ExtraInactive", string.Join(List, gauge.Extras.Select(x => actionName(x.RequiresActionId)).Distinct())), baseConclusion)));
            foreach (var row in BoundaryRows(gauge.Table!))
            {
                lines.Add(TooltipLine.Required(TooltipRow.Split(group, Fill("Boundary", row.Targets, string.Empty, Number(row.AreaAverage), Number(row.SingleAverage), string.Empty))));
            }
        }

        if (gauge.ExtraUnresolved)
        {
            lines.Add(TooltipLine.Required(Fill("GaugeExtraUnavailable", ExtraRequires(result))));
        }

        var abilities = gauge.SpenderKind == GaugeSpenderKind.Ability;
        lines.Add(TooltipLine.Required(TooltipRow.Item(cycle, Get("GaugePremiseLabel"), Fill(abilities ? "GaugePremiseAbility" : "GaugePremise", resource, spenders))));
        lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(cycle, Get("Single"), Cycle(gauge.SingleCombos, gauge.SingleSpenders, result.Pairs[0].Single.GcdCount))));
        lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(cycle, Get("Area"), Cycle(gauge.AreaCombos, gauge.AreaSpenders, result.Area!.GcdCount))));
        if (gauge.Extras.Count == 0)
        {
            foreach (var row in BoundaryRows(gauge.Table!))
            {
                lines.Add(TooltipLine.Required(TooltipRow.Split(group, Fill("Boundary", row.Targets, string.Empty, Number(row.AreaAverage), Number(row.SingleAverage), string.Empty))));
            }
        }

        // 対象数で消費技が変わるときだけ、どの対象数で何を使うかを書く。
        var ranges = SpenderRanges(gauge);
        if (ranges.Count > 1)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(cycle, Get("GaugeSpenderLabel"), string.Join(List, ranges.Select(r =>
                Fill("GaugeSpenderRange", r.Last == null ? Fill("TargetsFrom", r.First) : r.First == r.Last ? Fill("TargetsOne", r.First) : Fill("TargetsSpan", r.First, r.Last),
                    actionName(r.ActionId)))))));
        }

        if (gauge.Spenders.Where(s => s.FollowUpId != null).ToList() is { Count: > 0 } follows)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(cycle, Get("GaugeFollowUpLabel"), string.Join(List, follows.Select(s =>
                Fill("GaugeFollowUp", actionName(s.ActionId), actionName(s.FollowUpId!.Value)))))));
        }

        foreach (var requires in gauge.Extras.Select(x => x.RequiresActionId).Distinct())
        {
            // 敵が範囲にとどまることは結果の成立条件なので、説明を隠しても短い注記を残す。
            lines.Add(TooltipLine.WithBrief(TooltipInfoKind.Conditions, Fill("GaugeExtraNote", actionName(requires)), Fill("GaugeExtraNoteBrief", actionName(requires))));
        }

        lines.Add(TooltipLine.Required(Get("GaugeNote")));

        string Cycle(int combos, int uses, int comboGcds) => uses == 0
            ? Fill("GaugeCycleNone", combos * comboGcds)
            : abilities ? Fill("GaugeCycleAbility", combos, uses, combos * comboGcds)
            : Fill("GaugeCycle", combos, uses, (combos * comboGcds) + uses);
    }

    /// <summary>対象数ごとに使う消費技を、続く範囲にまとめる。最後の範囲は「以上」(Last が null)。</summary>
    private static List<(int First, int? Last, uint ActionId)> SpenderRanges(ComboGaugeResult gauge)
    {
        var ranges = new List<(int First, int? Last, uint ActionId)>();
        for (var i = 0; i < gauge.SpenderAt.Count; i++)
        {
            if (ranges.Count > 0 && ranges[^1].ActionId == gauge.SpenderAt[i])
            {
                ranges[^1] = ranges[^1] with { Last = i + 1 };
            }
            else
            {
                ranges.Add((i + 1, i + 1, gauge.SpenderAt[i]));
            }
        }

        if (ranges.Count > 0)
        {
            ranges[^1] = ranges[^1] with { Last = null };
        }

        return ranges;
    }

    /// <summary>同威力の対象数と、上回り始める対象数。どちらもなければ、調べた最大の対象数。</summary>
    private static List<ComboRow> BoundaryRows(ComboTable table)
    {
        var rows = table.Rows.Where(r => r.Outcome == ComparisonOutcome.Equal || r.Targets == table.FirstHigher).ToList();
        return rows.Count > 0 ? rows : [table.Rows[^1]];
    }

    private void AddBoundary(List<TooltipLine> lines, string ruleId, string branch, IReadOnlyList<ComboTable> tables, bool timed)
    {
        foreach (var row in BoundaryRows(tables[0]))
        {
            var singles = tables.Select(t => Scaled(t.Rows.Single(r => r.Targets == row.Targets).SingleAverage, timed)).Distinct();
            lines.Add(TooltipLine.Required(TooltipRow.Split($"combo:{ruleId}", Fill("Boundary", row.Targets, branch, Scaled(row.AreaAverage, timed), string.Join("/", singles), Unit(timed)))));
        }
    }

    /// <summary>平均の式。合計・GCD数・平均を別の値にして、行の間で位置をそろえる。</summary>
    private string Average(string group, string name, ComboRouteResult route, string suffix, bool timed) => TooltipRow.Item(
        group, name, TooltipRow.Right(Number(route.Total(1))), Fill("AverageDivide", route.GcdCount),
        Fill("AverageResult", Number(route.Total(1) / route.GcdCount), suffix) + (timed ? Fill("IntervalNote", Pace(route)) : string.Empty));

    private string Advantage(ComboTable table) => string.Join(List, table.EqualTargets.Select(n => Fill("ShortEqual", n))
        .Append(table.FirstHigher is { } first ? Fill("Advantage", first) : Fill("AdvantageNever", table.Rows.Count)));

    private static string Scaled(decimal average, bool timed) => Number(timed ? average * 1000 : average);

    private string Unit(bool timed) => timed ? Get("PerSecond") : string.Empty;

    /// <summary>詳細表示の最後に、全部の比較に共通する追加効果と注記を1度だけ書く。</summary>
    private void AddShared(List<TooltipLine> lines, IReadOnlyList<ComboResult> results)
    {
        lines.Add(TooltipLine.Blank);

        // 派生技込みの比較は基本コンボを含む。同じ量は繰り返さず、派生技で増える分だけを書く。
        var basic = results.FirstOrDefault(r => r.Rule.Kind == ComboKind.Basic && r.Pairs.Count == 1);
        var extended = results.FirstOrDefault(r => r.Rule.Kind == ComboKind.Extended && r.Pairs.Count == 1);
        var extras = basic != null && extended != null
            && Contains(extended.Pairs[0].Single, basic.Pairs[0].Single) && Contains(extended.Area!, basic.Area!)
            ? new[] { (Side: "Single", Text: Gains(extended.Pairs[0].Single, basic.Pairs[0].Single)), (Side: "Area", Text: Gains(extended.Area!, basic.Area!)) }
            : null;

        var gains = new List<string>();
        var entries = results.Where(r => extras == null || r != extended).SelectMany(r => r.Pairs.Select(p => (Kind: r.Rule.Kind, Side: "Single", Branch: r.Pairs.Count > 1 ? BranchOf(p) : string.Empty, Text: Gains(p.Single)))
            .Append((Kind: r.Rule.Kind, Side: "Area", Branch: string.Empty, Text: Gains(r.Area!)))).ToList();
        foreach (var group in entries.Where(e => e.Text.Length > 0).GroupBy(e => e.Text))
        {
            // その側のどの比較でも同じなら、比較や分岐の名前を省く。
            var names = group.GroupBy(e => e.Side).SelectMany(side => side.Count() == entries.Count(e => e.Side == side.Key)
                ? [Get(side.Key)]
                : side.Select(e => (results.Count > 1 ? Fill("GainOf", Get($"Block.{e.Kind}"), Get(e.Side)) : Get(e.Side)) + e.Branch));
            gains.Add(TooltipRow.Item("combo:gains", string.Join("/", names), group.Key));
        }

        foreach (var group in (extras ?? []).Where(e => e.Text.Length > 0).GroupBy(e => e.Text))
        {
            gains.Add(TooltipRow.Item("combo:gains", Fill("GainExtra", string.Join("/", group.Select(e => Get(e.Side)))), group.Key));
        }

        // 追加効果が2つ以上なら「追加効果」を見出しにまとめる。1つなら、これまでどおり「追加効果(単体/範囲): …」の1行。
        lines.AddRange(gains.Count >= 2
            ? TooltipLine.Group(Get("GainsHeading"), gains.Select(g => TooltipLine.Of(TooltipInfoKind.Supplement, g)))
            : gains.Select(g => TooltipLine.Of(
                TooltipInfoKind.Supplement, TooltipRow.TryParse(g, out _, out var label, out var cells) ? Fill("GainsShort", label, cells[0]) : g)));

        var routes = results.SelectMany(r => r.Pairs.Select(p => p.Single).Append(r.Area!)).ToList();
        if (routes.SelectMany(r => r.DamageOverTime).Select(DescribeDamageOverTime).Distinct().ToList() is { Count: > 0 } dots)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, Fill("DamageOverTimeShort", string.Join(List, dots))));
        }

        if (routes.SelectMany(r => r.Heals).Select(DescribeHeal).Distinct().ToList() is { Count: > 0 } heals)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, Fill("HealShort", string.Join(List, heals))));
        }

        // 見出しと専用の行で示したものは、繰り返さない。
        var remarks = results.SelectMany(r => r.Rule.Assumptions).Distinct()
            .Where(a => a is not (ComboAssumption.GrantedIncluded or ComboAssumption.SameFinisher))
            .Select(a => Get($"Assumption.{a}")).Concat(Exclusions(routes)).ToList();
        if (remarks.Count > 0)
        {
            lines.Add(TooltipLine.Required(Fill("Remarks", string.Join(List, remarks))));
        }

        lines.Add(TooltipLine.Required(Fill("DetailedNote", results[0].Level, PremiseNote(results))));
    }

    private static bool Contains(ComboRouteResult route, ComboRouteResult part) =>
        part.Resources.All(route.Resources.Contains) && part.Effects.All(e => route.Effects.Any(x => x.Id == e.Id));

    /// <param name="except">すでに書いた手順。同じものは省く。</param>
    private string Gains(ComboRouteResult route, ComboRouteResult? except = null) => string.Join(List, route.Resources
        .Where(r => except == null || !except.Resources.Contains(r))
        .Select(r => r.Amount is { } amount
            ? Fill("GainAmount", Get($"Resource.{r.Id}"), amount, Number((decimal)amount / route.GcdCount))
            : Fill("RestoreShort", Get($"Resource.{r.Id}")))
        .Concat(route.Effects.Where(e => except == null || except.Effects.All(x => x.Id != e.Id)).GroupBy(e => e.Id).Select(g =>
        {
            // 付与するアクションとコンボの条件は開発者表示に残し、ここでは時間と確率だけを書く。
            var name = Get($"Effect.{g.Key}");
            var grant = DescribeGrant(g.First() with { RequiresCombo = false });
            return grant.Length > 0 ? Fill("EffectShort", name, grant) : name;
        })));

    private IEnumerable<string> Exclusions(IReadOnlyList<ComboRouteResult> routes)
    {
        if (routes.SelectMany(r => r.Effects).Any(e => e.Kind == ComboEffectKind.Proc))
        {
            yield return Get("ProcNote");
        }

        if (routes.SelectMany(r => r.GuaranteedCritical).Distinct().ToList() is { Count: > 0 } criticals)
        {
            yield return Fill("CriticalNote", string.Join("/", criticals.Select(actionName)));
        }
    }

    private string Conclude(ComboTable table, string single)
    {
        var parts = table.EqualTargets.Select(n => Fill("Equal", n, single)).ToList();
        parts.Add(table.FirstHigher is not { } first ? Fill("Never", table.Rows.Count, single)
            : Fill(parts.Count > 0 ? "HigherAfterEqual" : "Higher", first, single));
        return string.Join(List, parts);
    }

    private string Short(ComboTable table) => string.Join(List, table.EqualTargets.Select(n => Fill("ShortEqual", n))
        .Append(table.FirstHigher is { } first ? Fill("ShortHigher", first) : Fill("ShortNever", table.Rows.Count)));

    /// <summary>開発者表示。手順の全体、対象数ごとの一覧、得られるものの条件を、比較ごとにすべて書く。</summary>
    private void AddFullDetails(List<string> lines, ComboResult result)
    {
        var area = result.Area!;
        var hasBranches = result.Pairs.Count > 1;
        foreach (var pair in result.Pairs)
        {
            lines.Add(DescribeRoute(SingleName(result, pair, hasBranches), pair.Single));
        }

        lines.Add(DescribeRoute(Name(result, "Area"), area));

        // 分岐しても威力の並びが同じなら、同じ表を繰り返さない。
        var tables = result.Pairs.DistinctBy(p => (p.Single.Total(1), p.Single.Total(1, positional: true), p.Single.GcdCount, p.Single.TotalMs)).ToList();
        foreach (var pair in tables)
        {
            var branch = tables.Count > 1 ? BranchOf(pair) : string.Empty;
            lines.Add(Fill("Rows", branch, DescribeRows(pair.PerGcd, "Row", 1), Short(pair.PerGcd)));
            if (pair.PerTime is { } timed)
            {
                lines.Add(Fill("Interval", Pace(area), Pace(pair.Single)));
                lines.Add(Fill("RowsTimed", branch, DescribeRows(timed, "RowTimed", 1000), Short(timed)));
            }

            if (pair.Positional is { } positional)
            {
                lines.Add(Fill("PositionalRows", branch, Number(positional.Rows[0].SingleAverage), Number(positional.Rows[0].AreaAverage), Short(positional)));
            }
        }

        foreach (var pair in result.Pairs)
        {
            AddGains(lines, SingleName(result, pair, hasBranches), pair.Single);
        }

        AddGains(lines, Name(result, "Area"), area);

        if (result.Pairs is [{ Gauge: { } gauge }])
        {
            AddGaugeDetails(lines, gauge);
        }

        var routes = result.Pairs.Select(p => p.Single).Append(area).ToList();
        var notes = new List<string> { Fill("Level", result.Level) };
        notes.AddRange(result.Rule.Assumptions.Select(a => Get($"Assumption.{a}")));
        notes.AddRange(Exclusions(routes));
        notes.Add(loc.Get("Perf.TheoryNote.Damage"));
        lines.Add(Fill("Notes", string.Join(List, notes)));
    }

    /// <summary>開発者表示の、ゲージを含めた比較。獲得量・消費量・1周の回数・消費技ごとの威力・対象数ごとの一覧・計算に含めなかった技。</summary>
    private void AddGaugeDetails(List<string> lines, ComboGaugeResult gauge)
    {
        var resource = Get($"Resource.{gauge.Resource}");
        if (gauge.IsDetermined)
        {
            lines.Add(Fill("GaugeDev", resource, gauge.SingleGain, gauge.AreaGain, gauge.Cost, gauge.SingleCombos, gauge.SingleSpenders, gauge.AreaCombos, gauge.AreaSpenders));
            lines.Add(string.Join(List, gauge.Spenders.Select(s => Fill("GaugeDevSpender", actionName(s.ActionId), Number(PotencyCalculator.MainTarget(s.Component)), s.Cost)
                + (s.FollowUpId is { } f ? Fill("GaugeDevFollowUp", actionName(f), Number(PotencyCalculator.MainTarget(s.FollowUp!))) : string.Empty))));
            lines.Add(Fill("GaugeDevRows", DescribeRows(gauge.Table!, "Row", 1), Short(gauge.Table!)));
            if (gauge.NearTieTargets is { } near)
            {
                lines.Add(Fill("GaugeDevNearTie", Number(NearTie.Threshold * 100), near.Count > 0 ? string.Join(",", near) : "-"));
            }

            foreach (var extra in gauge.Extras)
            {
                lines.Add(Fill("GaugeDevExtra", actionName(extra.ActionId), Number(PotencyCalculator.MainTarget(extra.Component)), actionName(extra.RequiresActionId),
                    extra.SingleUses, extra.AreaUses, DescribeRows(extra.Table, "Row", 1), Short(extra.Table)));
                if (extra.NearTieTargets is { } n)
                {
                    lines.Add(Fill("GaugeDevNearTie", Number(NearTie.Threshold * 100), n.Count > 0 ? string.Join(",", n) : "-"));
                }
            }
        }
        else
        {
            lines.Add(Fill("GaugeUnavailable", string.Join(List, gauge.Reasons.Select(r => Get($"GaugeReason.{r}")))));
        }

        if (gauge.Excluded.Count > 0)
        {
            lines.Add(Fill("GaugeDevExcluded", string.Join(List, gauge.Excluded.Select(e => Fill("GaugeDevExcludedItem", actionName(e.ActionId), Get($"GaugeExclusion.{e.Reason}"))))));
        }
    }

    private string DescribeRoute(string name, ComboRouteResult route) =>
        Fill("Route", name, DescribeSteps(route), Number(route.Total(1)), route.GcdCount, Number(route.Total(1) / route.GcdCount));

    private string DescribeSteps(ComboRouteResult route)
    {
        if (route.GcdCount > MaximumOrderedGcds)
        {
            return string.Join(List, route.Steps.GroupBy(s => (s.ActionId, s.Component.Value))
                .Select(g => Fill("StepCount", actionName(g.Key.ActionId), Value(g.First()), g.Count())));
        }

        return string.Join(Get("SegmentSeparator"), route.Segments.Select(s =>
        {
            var text = string.Join(Get("Arrow"), s.Steps.Select(x => Fill("Step", actionName(x.ActionId), Value(x))));
            return s.Count == 1 ? text : Fill("Segment", text, s.Count);
        }));
    }

    /// <summary>状態で強化された値には印を付ける。状態の名前は英語しか持たないので書かない。</summary>
    private string Value(ComboStepResult s) => Number(PotencyCalculator.MainTarget(s.Component)) + (s.State == null ? string.Empty : Get("Boosted"));

    private void AddGains(List<string> lines, string name, ComboRouteResult route)
    {
        var items = route.Resources.Select(r => r.Amount is { } amount
                ? Fill("GainAmount", Get($"Resource.{r.Id}"), amount, Number((decimal)amount / route.GcdCount))
                : Fill("GainUnknown", Get($"Resource.{r.Id}")))
            .Concat(route.Effects.GroupBy(e => e.Id).Select(g => Fill("EffectGrant", Get($"Effect.{g.Key}"), string.Join("/", g.Select(e => actionName(e.ActionId))), DescribeGrant(g.First()))))
            .ToList();
        if (items.Count > 0)
        {
            lines.Add(Fill("Gains", name, string.Join(List, items)));
        }

        if (route.DamageOverTime.Count > 0)
        {
            lines.Add(Fill("DamageOverTime", name, string.Join(List, route.DamageOverTime.Select(DescribeDamageOverTime))));
        }

        if (route.Heals.Count > 0)
        {
            lines.Add(Fill("Heal", name, string.Join(List, route.Heals.Select(DescribeHeal))));
        }
    }

    private string DescribeDamageOverTime(ComboDamageOverTime d)
    {
        var conditions = new List<string>();
        if (d.Component.DurationSeconds is { } seconds)
        {
            conditions.Add(Fill("EffectSeconds", seconds));
        }

        if (d.Total is { } total && total.Minimum == total.Maximum)
        {
            conditions.Add(Fill("DamageOverTimeTotal", Number(total.Maximum)));
        }

        if (d.Component.Condition?.Kind == PotencyConditionKind.Combo)
        {
            conditions.Add(Get("EffectCombo"));
        }

        return Fill("DamageOverTimeItem", actionName(d.ActionId), d.Component.Value, string.Join(List, conditions));
    }

    private string DescribeHeal(ComboHeal h) => Fill(
        "HealItem", actionName(h.ActionId),
        h.Component.BarrierBasis is { } basis ? string.Format(CultureInfo.InvariantCulture, loc.Get($"Perf.Barrier.{basis}"), h.Component.Value) : h.Component.Value,
        loc.Get($"Perf.Kind.{h.Component.Kind}"));

    private string DescribeGrant(EffectGrant e)
    {
        var parts = new List<string>();
        if (e.ChancePercent is { } chance)
        {
            parts.Add(Fill("EffectChance", chance));
        }

        if (e.RequiresCombo)
        {
            parts.Add(Get("EffectCombo"));
        }

        if (e.DurationSeconds is { } seconds)
        {
            parts.Add(Fill("EffectSeconds", seconds));
        }

        if (e.MaximumSeconds is { } maximum)
        {
            parts.Add(Fill("EffectExtend", maximum));
        }

        return string.Join(List, parts);
    }

    private string DescribeRows(ComboTable table, string key, int scale)
    {
        var count = Math.Clamp((table.FirstHigher ?? 0) + 1, 3, MaximumRows);
        return string.Join(List, table.Rows.Take(count).Select(r => Fill(
            key, r.Targets, Number(r.AreaAverage * scale), Number(r.SingleAverage * scale), loc.Get($"Perf.Outcome.{r.Outcome}"))));
    }

    private string Name(ComboResult result, string side) => Get($"Name.{result.Rule.Kind}.{side}");

    private string SingleName(ComboResult result, ComboPair pair, bool hasBranches) => Name(result, "Single") + (hasBranches ? BranchOf(pair) : string.Empty);

    /// <summary>分岐の呼び名。どの分岐も3手目までに分かれるので、3手目(なければ最後)の技を使う。</summary>
    private string BranchOf(ComboPair pair)
    {
        var steps = pair.Single.Segments[0].Steps;
        return Fill("BranchName", actionName(steps[Math.Min(2, steps.Count - 1)].ActionId));
    }

    private string Get(string key) => loc.Get($"Perf.Combo.{key}");

    private string Fill(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, Get(key), args);

    private static string Pace(ComboRouteResult route) => Number(route.TotalMs!.Value / 1000m / route.GcdCount);

    private static string Seconds(int? milliseconds) => milliseconds is { } ms ? $"{Number(ms / 1000m)}s" : "?";

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
