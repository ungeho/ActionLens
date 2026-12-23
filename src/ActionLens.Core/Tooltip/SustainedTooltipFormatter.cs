// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Tooltip;

/// <summary>着弾と継続効果の威力・回復力を、表示モードに応じた行の列に変換する。</summary>
/// <remarks>合計には必ず根拠の印を付け、実測・資料・仮定を見分けられるようにする。</remarks>
public sealed class SustainedTooltipFormatter(ILocalizer loc)
{
    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Keys<ValueBasis>("Basis"),
        .. Keys<TickDelivery>("Delivery"),
        .. Keys<SustainedActivation>("Activation"),
        .. Keys<EffectActor>("Actor"),
        .. Keys<SelfModifierKind>("Modifier"),
        .. new[] { "Immediate", "AtPlacement", "AtUse", "Periodic", "Total" }.SelectMany(n => new[] { $"Sustained.{n}Damage", $"Sustained.{n}Heal" }),
        .. Keys<TickDelivery>("DeliveryFor"),
        "Sustained.BasisMark", "Sustained.Times", "Sustained.TimesRange", "Sustained.Product", "Sustained.ValueRange",
        "Sustained.AtPlacement", "Sustained.AtUse", "Sustained.Immediate", "Sustained.Periodic", "Sustained.Labeled", "Sustained.Summary",
        "Sustained.PerTick", "Sustained.OpenEnded", "Sustained.IntervalUnknown", "Sustained.DurationUnknown", "Sustained.CountUnknown",
        "Sustained.Timing", "Sustained.Separator", "Sustained.DurationMissing", "Sustained.Interval", "Sustained.IntervalMissing",
        "Sustained.InitialUnknown", "Sustained.SelfEffect", "Sustained.ModifierApplies", "Sustained.ModifierInitialOnly",
        "Sustained.ModifierPeriodicOnly", "Sustained.ModifierDoesNotApply", "Sustained.ModifierUnknown", "Sustained.MainTarget",
        "Sustained.EndsEarly", "Sustained.Renewed", "Sustained.Exclusive", "Sustained.ExclusiveNote", "Sustained.PetNote",
        "Sustained.DevValues", "Sustained.DevSources", "Sustained.DevIssues",
        .. new[] { "Adjusted", "AdjustedPeriodic" }.SelectMany(n => new[] { $"Sustained.{n}Damage", $"Sustained.{n}Heal" }),
        .. Keys<SpeedStat>("Speed"), .. Keys<SpeedUnavailableReason>("SpeedUnavailable"), .. Keys<SpeedStatus>("SpeedStatus"),
        "Sustained.SpeedGain", "Sustained.SpeedMultiplier", "Sustained.SpeedUnverified", "Sustained.SpeedFaerieOnly", "Sustained.SpeedPlacementExcluded", "Sustained.SpeedAdjustment", "Sustained.SpeedNone",
        "Sustained.SpeedPending", "Sustained.SpeedPendingShort", "Sustained.SpeedNotEvaluated", "Sustained.SpeedProvisionalShort", "Sustained.SpeedImmediate", "Sustained.SpeedCandidates",
        "Sustained.SpeedCandidateNone", "Sustained.AdjustedPerTick", "Sustained.DevSpeed",
    ];

    public IReadOnlyList<string> Format(TooltipDisplayMode mode, PotencyTimeline timeline, IReadOnlyList<SpeedAdjustedEffect>? speed = null) =>
        TooltipBlocks.Render(Lines(mode, timeline, speed), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行。合計と内訳(根拠の印を含む)、途中終了・再付与による合計の条件、設置時 tick が不明なことは必須情報。
    /// 発生のしかた(時間・間隔)と実行主体は詳しい条件、自己補正の適用は根拠、終了前の再使用は補足。
    /// </summary>
    /// <param name="speed">現在の速度を反映した相当威力。null なら出さず、ほかの行は変わらない。</param>
    public IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, PotencyTimeline timeline, IReadOnlyList<SpeedAdjustedEffect>? speed = null)
    {
        SpeedAdjustedEffect? SpeedOf(SustainedEffect s) => speed?.FirstOrDefault(x => ReferenceEquals(x.Effect, s));
        if (mode == TooltipDisplayMode.Normal)
        {
            return [.. timeline.Sustained.SelectMany(s => (IEnumerable<TooltipLine>)
                [TooltipLine.Required(Summarize(s, timeline.Combined.FirstOrDefault(c => c.Sustained == s))), .. SpeedLines(SummarizeSpeed(SpeedOf(s)), SpeedOf(s))])];
        }

        // 発生のしかたがすべて同じなら、最後に1度だけ書く。
        var effects = timeline.Sustained.Select(s =>
        {
            var combined = timeline.Combined.Where(c => c.Sustained == s).ToList();
            return (
                Values: (IReadOnlyList<TooltipLine>)[.. TooltipLine.Required(DescribeValues(s, combined)), .. SpeedLines(DescribeSpeed(SpeedOf(s)), SpeedOf(s)), .. DescribeImmediateSpeed(SpeedOf(s))], Notes: DescribeNotes(s, combined.Count > 0));
        }).ToList();
        var sameNotes = effects.Count > 1 && effects.All(e => e.Notes.Select(n => n.Text).SequenceEqual(effects[0].Notes.Select(n => n.Text)));
        var lines = effects.SelectMany(e => sameNotes ? e.Values : e.Values.Concat(e.Notes)).ToList();
        if (sameNotes)
        {
            lines.AddRange(effects[0].Notes);
        }

        if (mode == TooltipDisplayMode.Developer)
        {
            lines.AddRange(TooltipLine.Required(timeline.Sustained.SelectMany(s => new[] { DescribeBaseValues(s), DescribeSources(s) })));
            lines.AddRange(TooltipLine.Required((speed ?? []).SelectMany(DescribeSpeedSource)));
            if (timeline.Issues.Count > 0)
            {
                lines.Add(TooltipLine.Required($"{Get("DevIssues")}: {Join(timeline.Issues)}"));
            }
        }

        return lines;
    }

    private static IEnumerable<string> Keys<T>(string group)
        where T : struct, Enum => Enum.GetNames<T>().Select(n => $"Sustained.{group}.{n}");

    /// <summary>通常表示の1行。合計が求まらなければ、その理由を書く。</summary>
    private string Summarize(SustainedEffect s, CombinedUse? combined)
    {
        if (s.BaseTotal == null)
        {
            return DescribeWithoutTotal(s);
        }

        var total = combined?.Total ?? s.DisplayedTotal(hasImmediate: false)!;
        var ticks = DescribeTicks(s, combined != null);
        var breakdown = combined == null ? ticks : Plus(Fill("Immediate", DescribeImmediate(combined.Immediate)), ticks);
        return $"{Label(s, ForKind("Total", s))}: {Fill("Summary", Range(total), breakdown)}{Mark(total.Basis)}";
    }

    /// <summary>着弾または設置時、継続、合計の行。</summary>
    private List<string> DescribeValues(SustainedEffect s, List<CombinedUse> combined)
    {
        if (s.BaseTotal == null)
        {
            return [DescribeWithoutTotal(s)];
        }

        var lines = new List<string>();
        var ticks = s.Ticks!.Value;
        var initial = ticks.Initial ?? 0;
        var each = s.DisplayedTicks(combined.Count > 0);
        var total = s.DisplayedTotal(combined.Count > 0)!;
        if (combined.Count > 0)
        {
            lines.Add($"{ForKind("Immediate", s)}: {Join(combined.Select(c => WithCondition(
                c.Immediate.Hits > 1 ? Product(c.Immediate.Value, c.Immediate.Hits, c.Immediate.Hits) : Number(c.Immediate.Value), c)))}");
        }

        if (initial > 0)
        {
            lines.Add($"{ForKind(s.Delivery == TickDelivery.Ground ? "AtPlacement" : "AtUse", s)}: {Number(each.Initial * initial)}");
        }

        var periodic = $"{Label(s, ForKind("Periodic", s))}: {Product(each.Periodic, ticks.Minimum - initial, ticks.Maximum - initial)}";
        if (combined.Count == 0 && initial == 0)
        {
            // 継続だけの技では、合計の行が同じ値の繰り返しになるので、根拠の印をこの行に付ける。
            return [.. lines, periodic + Mark(total.Basis)];
        }

        lines.Add(periodic);
        lines.Add(combined.Count == 0
            ? $"{Label(s, ForKind("Total", s))}: {Range(total)}{Mark(total.Basis)}"
            : $"{ForKind("Total", s)}: {Join(combined.Select(c => WithCondition(Range(c.Total), c, withTarget: true)))}{Mark(combined[0].Total.Basis)}");
        return lines;
    }

    /// <summary>発生のしかた、自己補正、途中終了、排他、実行主体の行。</summary>
    private List<TooltipLine> DescribeNotes(SustainedEffect s, bool hasImmediate)
    {
        // 時間と間隔は詳しい条件。設置時 tick の有無が不明(合計外)なことは、合計の成立条件なので必須にする。
        var timing = new List<TooltipPart>
        {
            new(TooltipInfoKind.Conditions, s.Termination == SustainedTermination.OpenEnded ? Get($"Delivery.{s.Delivery}")
                : s.DurationSeconds is { } d ? Fill($"DeliveryFor.{s.Delivery}", d.Value)
                : Get($"Delivery.{s.Delivery}") + Get("Separator") + Get("DurationMissing")),
            new(TooltipInfoKind.Conditions, s.IntervalSeconds is { } i ? Fill("Interval", Number(i.Value)) + MarkIfWeaker(i.Basis, s) : Get("IntervalMissing")),
        };
        if (s.Ticks is { Basis: ValueBasis.Assumed, Value.Initial: null })
        {
            timing.Add(new(TooltipInfoKind.Required, Get("InitialUnknown")));
        }

        var lines = new List<TooltipLine> { new(timing, Get("Separator"), Get("Timing")) };
        lines.AddRange(s.Modifiers.Select(m => TooltipLine.Of(TooltipInfoKind.Evidence, $"{Get("SelfEffect")}: {DescribeModifier(s, m, hasImmediate)}")));
        if (s.Termination == SustainedTermination.ActionOrMovement)
        {
            lines.Add(TooltipLine.Required(Get("EndsEarly")));
        }
        else if (s.Termination == SustainedTermination.Renewed)
        {
            lines.Add(TooltipLine.Required(Get("Renewed")));
        }

        lines.AddRange(s.ExclusiveUses.Select(e => TooltipLine.Of(
            TooltipInfoKind.Supplement,
            Fill("Exclusive", s.Component.Value, e.Ticks.Value, DescribeImmediate(e.Finisher), Range(e.Total)) + Mark(e.Total.Basis) + Get("ExclusiveNote"))));
        if (s.Actor.Value is not (EffectActor.Player or EffectActor.Unknown))
        {
            // 誰が実行するか(本人と別の能力値)は値の読み方を変えるので、必須情報にする。
            lines.Add(TooltipLine.Required(Fill("PetNote", Get($"Actor.{s.Actor.Value}"))));
        }

        return lines;
    }

    /// <summary>「設置時100+継続100×8回」の形。</summary>
    private string DescribeTicks(SustainedEffect s, bool hasImmediate)
    {
        var ticks = s.Ticks!.Value;
        var initial = ticks.Initial ?? 0;
        var each = s.DisplayedTicks(hasImmediate);
        var rest = ticks.Minimum == ticks.Maximum
            ? Fill("Times", Number(each.Periodic), ticks.Maximum - initial)
            : Fill("TimesRange", Number(each.Periodic), ticks.Minimum - initial, ticks.Maximum - initial);
        var periodic = Fill("Periodic", rest);
        return initial == 0
            ? periodic
            : Plus(Fill(s.Delivery == TickDelivery.Ground ? "AtPlacement" : "AtUse", Number(each.Initial * initial)), periodic);
    }

    /// <summary>速度補正の行。補正後の値がある場合だけ、その行(先頭)を強調する。</summary>
    private static IEnumerable<TooltipLine> SpeedLines(IEnumerable<string> lines, SpeedAdjustedEffect? x) =>
        lines.Select((l, i) => TooltipLine.Required(l) with { IsEmphasized = i == 0 && x?.Multiplier > 1 });

    /// <summary>
    /// 通常表示の2行(相当威力と、補正の率)。倍率が1だと決まっていれば、上の合計と同じなので書かない。
    /// 未検証で保留している技と、暫定で1倍の技では、「補正がない」と読まれないよう、その旨を1行で書く。
    /// </summary>
    private IEnumerable<string> SummarizeSpeed(SpeedAdjustedEffect? x)
    {
        if (x is { Multiplier: > 1 and var multiplier, Reference.Stat: { } stat })
        {
            var (value, basis) = x.Totals.Count > 0
                ? (Join(x.Totals.Take(1).Select(t => Range(t.Total))), x.Totals[0].Total.Basis)
                : (Fill("AdjustedPerTick", Number(x.Ticks!.Periodic)), x.Reference.Basis!.Value);
            yield return $"{Label(x.Effect, ForKind("Adjusted", x.Effect))}: {value}{Mark(basis)}";
            yield return Fill("SpeedGain", Get($"Speed.{stat}"), Number((multiplier - 1) * 100))
                + Unverified(x);
        }
        else if (x?.Reference.Status == SpeedStatus.Pending)
        {
            yield return $"{Get("SpeedAdjustment")}: {Get("SpeedPendingShort")}";
        }
        else if (x?.Reference.Status == SpeedStatus.Provisional)
        {
            yield return $"{Get("SpeedAdjustment")}: {Get("SpeedProvisionalShort")}";
        }
    }

    /// <summary>
    /// 相当威力、補正後の1回あたりの値、使った能力値の行。計算しないときは、未検証による保留か、条件による対象外かを分けて、理由を書く。
    /// 値は表示のときだけ小数第2位までにする。ゲーム内部のダメージ計算の丸めとは関係がない。
    /// </summary>
    private IEnumerable<string> DescribeSpeed(SpeedAdjustedEffect? x)
    {
        if (x == null)
        {
            yield break;
        }

        if (x is not { Multiplier: { } multiplier, Reference: { Stat: { } stat, Basis: { } basis }, Ticks: { } each })
        {
            yield return $"{Get("SpeedAdjustment")}: {Fill(x.Reference.Status == SpeedStatus.Pending ? "SpeedPending" : "SpeedNotEvaluated", Get($"SpeedUnavailable.{x.Reference.Reason}"))}";
            yield break;
        }

        var unverified = Unverified(x);
        var speed = $"{Get($"Speed.{stat}")}: {Fill("SpeedMultiplier", x.Speed!, Multiplier(multiplier))}{unverified}";
        if (multiplier == 1)
        {
            yield return $"{Get("SpeedAdjustment")}: {Fill("SpeedNone", Get($"Speed.{stat}"), x.Speed!)}{unverified}";
            yield break;
        }

        var s = x.Effect;
        var label = Label(s, ForKind("Adjusted", s));
        if (x.Totals.Count == 0)
        {
            yield return $"{label}: {Fill("AdjustedPerTick", Number(each.Periodic))}{Mark(basis)}";
            yield return speed;
            yield break;
        }

        var ticks = s.Ticks!.Value;
        var initial = ticks.Initial ?? 0;
        if (x.Totals[0].Combined == null && initial == 0)
        {
            yield return $"{label}: {Product(each.Periodic, ticks.Minimum, ticks.Maximum)}{Mark(x.Totals[0].Total.Basis)}";
        }
        else
        {
            yield return $"{label}: {Join(x.Totals.Select(t => t.Combined is { } c ? WithCondition(Range(t.Total), c, withTarget: true) : Range(t.Total)))}{Mark(x.Totals[0].Total.Basis)}";
            var periodic = Fill("Times" + (ticks.Minimum == ticks.Maximum ? string.Empty : "Range"),
                ticks.Minimum == ticks.Maximum
                    ? [Number(each.Periodic), ticks.Maximum - initial]
                    : [Number(each.Periodic), ticks.Minimum - initial, ticks.Maximum - initial]);
            yield return $"{ForKind("AdjustedPeriodic", s)}: " + (initial == 0
                ? periodic
                : Plus(Fill(s.Delivery == TickDelivery.Ground ? "AtPlacement" : "AtUse", Number(each.Initial * initial)), periodic));
        }

        yield return speed;
    }

    /// <summary>
    /// 補正が暫定の場合の注記。物理職の継続回復は、公式の説明とWikiから決めただけで、実測していない。
    /// フェアリーとセラフィムのどちらも実行する技の値は、フェアリーのもの。
    /// </summary>
    private string Unverified(SpeedAdjustedEffect x) =>
        x.Reference.Status == SpeedStatus.Provisional ? Get("SpeedUnverified")
        : x.Placement is { Multiplier: null } ? Get("SpeedPlacementExcluded")
        : x.Effect.Actor.Value == EffectActor.FaerieOrSeraph ? Get("SpeedFaerieOnly")
        : string.Empty;

    /// <summary>着弾を伴う技で、着弾の分に速度が効かないことと、その根拠の強さ。未検証の保留とは別の行にする。</summary>
    private IEnumerable<TooltipLine> DescribeImmediateSpeed(SpeedAdjustedEffect? x) =>
        x?.Immediate?.Reference is { Status: SpeedStatus.NotAffected, Basis: { } basis }
            ? [TooltipLine.Of(TooltipInfoKind.Evidence, Fill("SpeedImmediate", Get($"SpeedStatus.{SpeedStatus.NotAffected}")) + Mark(basis))]
            : [];

    /// <summary>開発者表示の行。判定の状態、使った能力値、根拠。計算しなければ理由。確定していなければ、ありうる規則と、そのときの倍率。</summary>
    /// <remarks>着弾、設置時の tick、周期の tick に、別々に根拠を書く。</remarks>
    private IEnumerable<string> DescribeSpeedSource(SpeedAdjustedEffect x)
    {
        string Describe(SpeedReference r, int? speed, decimal? multiplier) => $"{r.Origin} <{Get($"SpeedStatus.{r.Status}")}>: " + (r is { Stat: { } stat, Basis: { } basis }
            ? $"{stat}={speed} ×{Multiplier(multiplier!.Value)} [{Get($"Basis.{basis}")}: {r.Source}]"
            : r.Basis is { } b ? $"[{Get($"Basis.{b}")}: {r.Source}]"
            : $"({r.Reason})");
        var periodic = Describe(x.Reference, x.Speed, x.Multiplier);
        yield return $"{Get("DevSpeed")}: " + Join(
            new[] { x.Immediate, x.Placement }.OfType<SpeedResult>().Select(r => Describe(r.Reference, r.Speed, r.Multiplier)).Append(periodic));
        if (x.Candidates.Count > 0)
        {
            yield return $"{Get("SpeedCandidates")}: " + Join(x.Candidates.Select(c =>
                (c.Stat is { } s ? $"{Get($"Speed.{s}")}{c.Speed}" : Get("SpeedCandidateNone")) + $" ×{Multiplier(c.Multiplier)} [{c.Source}]"));
        }
    }

    private string DescribeWithoutTotal(SustainedEffect s) => $"{Label(s, ForKind("Periodic", s))}: " + Fill(
        "PerTick",
        s.Component.Value,
        Get(s.Termination == SustainedTermination.OpenEnded ? "OpenEnded"
            : s.DurationSeconds == null ? "DurationUnknown"
            : s.IntervalSeconds == null ? "IntervalUnknown"
            : "CountUnknown"));

    private string DescribeModifier(SustainedEffect s, SelfModifier m, bool hasImmediate)
    {
        var name = Fill($"Modifier.{m.Kind}", m.Percent);
        var hasInitial = s.Ticks?.Value.Initial > 0;
        if (m.PeriodicTick is not { } periodic || (hasInitial && m.InitialTick == null))
        {
            return Fill("ModifierUnknown", name);
        }

        var initial = hasInitial ? m.InitialTick!.Value : periodic.Value;
        var basis = hasInitial && m.InitialTick!.Basis > periodic.Basis ? m.InitialTick.Basis : periodic.Basis;
        return !periodic.Value && !initial ? Fill("ModifierDoesNotApply", name) + MarkIfWeaker(basis, s)
            : s.ModifiedTotal == null || hasImmediate ? Fill("ModifierUnknown", name)
            : Fill(!periodic.Value ? "ModifierInitialOnly" : !initial ? "ModifierPeriodicOnly" : "ModifierApplies", name);
    }

    /// <summary>着弾の条件と、減衰のある着弾の対象。どちらもなければ値だけ。</summary>
    private string WithCondition(string value, CombinedUse c, bool withTarget = false)
    {
        var notes = new List<string>();
        if (c.Immediate.Condition is { } condition)
        {
            notes.Add(Get($"Perf.ConditionKind.{condition.Kind}", prefix: false));
        }

        if (withTarget && c.Immediate.Falloff != null)
        {
            notes.Add(Get("MainTarget"));
        }

        return notes.Count == 0 ? value : Labeled(value, Join(notes));
    }

    private string DescribeImmediate(PotencyComponent c) =>
        c.Hits > 1 ? Fill("Times", c.Value, c.Hits) : c.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>開発者表示の1行。補正前の値と、補正後の値。</summary>
    private string DescribeBaseValues(SustainedEffect s)
    {
        string Total(PotencyTotal? t) => t == null ? "?" : Range(t) + Mark(t.Basis);
        var items = new List<string> { $"tick={s.Component.Value}", $"total={Total(s.BaseTotal)}" };
        if (s.ModifiedTicks is { } each)
        {
            items.Add($"modified tick={(s.Ticks!.Value.Initial > 0 ? $"{Number(each.Initial)}/" : string.Empty)}{Number(each.Periodic)}");
            items.Add($"modified total={Total(s.ModifiedTotal)}");
        }

        return $"{Get("DevValues")}: {Join(items)}";
    }

    /// <summary>開発者表示の1行。回数・間隔・実行主体・補正が、それぞれ何に基づくか。</summary>
    private string DescribeSources(SustainedEffect s)
    {
        var variance = s.Delivery == TickDelivery.Attached ? "Attached" : s.Delivery.ToString();
        var items = new List<string>();
        void Add<T>(string name, Sourced<T>? value) => items.Add(
            value == null ? $"{name}=?" : $"{name}={value.Value} [{Get($"Basis.{value.Basis}")}: {value.Source}]");

        Add("duration", s.DurationSeconds);
        Add("interval", s.IntervalSeconds);
        Add("ticks", s.Ticks == null ? null : new Sourced<string>(
            $"{s.Ticks.Value.Minimum}-{s.Ticks.Value.Maximum} (initial {s.Ticks.Value.Initial?.ToString(CultureInfo.InvariantCulture) ?? "?"})",
            s.Ticks.Basis, s.Ticks.Source));
        Add("actor", s.Actor);
        foreach (var m in s.Modifiers)
        {
            Add($"+{m.Percent}% initial", m.InitialTick);
            Add($"+{m.Percent}% periodic", m.PeriodicTick);
        }

        items.Add($"tick={variance}");
        return $"{Get("DevSources")}: {Join(items)}";
    }

    private string Label(SustainedEffect s, string label) =>
        s.Activation == SustainedActivation.OnUse ? label : Labeled(label, Get($"Activation.{s.Activation}"));

    private static bool IsHeal(SustainedEffect s) => s.Component.Kind == PotencyKind.HealOverTime;

    /// <summary>ダメージか回復かで、見出しを選ぶ。</summary>
    private string ForKind(string key, SustainedEffect s) => Get(key + (IsHeal(s) ? "Heal" : "Damage"));

    /// <summary>「100×8=800」の形。</summary>
    private string Product(decimal value, int minimum, int maximum)
    {
        var count = minimum == maximum ? Number(maximum) : Fill("ValueRange", minimum, maximum);
        return Fill("Product", Number(value), count, Range(new(value * minimum, value * maximum, ValueBasis.Description)));
    }

    /// <summary>合計の印では分からない、より弱い根拠があるときだけ付ける。</summary>
    private string MarkIfWeaker(ValueBasis basis, SustainedEffect s) =>
        s.Ticks == null || basis > s.Ticks.Basis ? Mark(basis) : string.Empty;

    private string Labeled(string label, string note) => Fill("Labeled", label, note);

    private string Mark(ValueBasis basis) => Fill("BasisMark", Get($"Basis.{basis}"));

    private string Plus(params string[] parts) => string.Join(Get("Perf.Plus", prefix: false), parts);

    private string Join(IEnumerable<string> parts) => string.Join(Get("Perf.List", prefix: false), parts);

    private string Range(PotencyTotal t) =>
        t.Minimum == t.Maximum ? Number(t.Maximum) : Fill("ValueRange", Number(t.Minimum), Number(t.Maximum));

    private string Get(string key, bool prefix = true) => loc.Get(prefix ? $"Sustained.{key}" : key);

    private string Fill(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, Get(key), args);

    private static string Multiplier(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
