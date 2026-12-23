// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Healing;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Tooltip;

/// <summary>
/// シミュレーション画面向けの表示の指定。null なら Tooltip(従来どおり)。
/// <paramref name="Shared"/> は結果の一覧の上にまとめて示す未検証の条件で、各アクションには書かない。
/// </summary>
public sealed record HealSimulationView(IReadOnlySet<UnverifiedCondition> Shared);

/// <summary>通常表示の項目の列。</summary>
public enum HealSummaryColumn
{
    Heal,
    Barrier,
}

/// <summary>
/// 通常表示の1項目。<paramref name="Label"/> は Tooltip の行の名前(「推定回復量(コンボ成立時)」)、<paramref name="Qualifiers"/> はその括弧の中の注記
/// (条件、発動のタイミング、フェアリー、自分が対象など)。値がなければ <paramref name="Reason"/> に推定できない理由。
/// </summary>
public sealed record HealSummaryItem(
    HealSummaryColumn Column, string Label, IReadOnlyList<string> Qualifiers, string? Value, bool HasUnverified, HpUnsupportedReason? Reason,
    HealSummaryKind Kind = HealSummaryKind.Direct);

/// <summary>
/// 通常表示の項目の値の種類。継続回復は、合計か1回あたりか、着弾・設置時を含む合計かを区別する。
/// <see cref="Potency"/> は回復力(HP の量ではない)。
/// </summary>
public enum HealSummaryKind
{
    Direct,
    SustainedPerTick,
    SustainedTotal,
    DirectAndSustainedTotal,
    PlacementAndSustainedTotal,
    StackTriggered,
    StackRemaining,
    Potency,
    Barrier,
}

/// <summary>HP回復量とバリア量の推定を、表示モードに応じた行の列に変換する。</summary>
public sealed class HealTooltipFormatter(ILocalizer loc)
{
    private const int CompactFrom = 1000;

    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Keys<UnverifiedCondition>("Condition"),
        .. Keys<HpUnsupportedReason>("Unsupported"),
        .. Keys<MaximumHpOwner>("HpOwner"),
        .. new[]
            {
                "Heal", "Barrier", "Range", "Immediate", "AtPlacement", "AtUse", "Periodic", "Total", "BarrierDetail", "Labeled", "PerTick",
                "Times", "RowNormal", "RowCritical", "CriticalTotalValue", "NoCritical", "BarrierSum", "OnSelf", "FaerieNote", "HasUnverified", "UnverifiedLabel", "UnsupportedLabel",
                "UnsupportedText", "ConditionPotency", "Note", "DevInput", "DevModel", "DevRange", "Conditional", "HeadingHeal", "HeadingBarrier", "HeadingBoth",
                "Premise", "PremiseShort", "DevPremise",
                "SimHeadingHeal", "SimHeadingBarrier", "SimHeadingBoth", "SimPremise", "SimSharedUnverified", "SimOwnUnverified",
                "StackTriggered", "StackRemaining", "StackPerHit", "StackPerStack", "StackPotency", "StackPotencyValue", "StackTriggeredHeading",
                "StackRemainingHeading", "StackTriggeredShort", "StackRemainingShort", "StackPerHitValue", "StackPerStackValue", "StackOutcomeHeading", "StackOutcomeLabel", "StackNote",
            }
            .Select(k => $"Hp.{k}"),
    ];

    /// <summary>
    /// プロファイルの条件(保存した能力値・武器・食事・ロールボーナス)から生じ、どのアクションにも同じ意味で付く未検証の条件。
    /// 能力値の入力だけで決まり、アクションの種類によらない。
    /// </summary>
    private static readonly UnverifiedCondition[] ProfileConditions =
        [UnverifiedCondition.RoleBonus, UnverifiedCondition.FoodOrMedicine, UnverifiedCondition.ItemLevelSync];

    /// <summary>係数の検証の有無による条件。ジョブ・レベルで決まるが、ペットの技などで違うことがあるので、すべてのアクションに付くときだけ共通にする。</summary>
    private static readonly UnverifiedCondition[] ModelConditions = [UnverifiedCondition.Level, UnverifiedCondition.Job];

    /// <summary>すべて表示する設定での文字列。</summary>
    public IReadOnlyList<string> Format(TooltipDisplayMode mode, HealEstimate estimate) => TooltipBlocks.Render(Lines(mode, estimate), TooltipInfoSettings.All);

    /// <summary>シミュレーション画面での文字列。共通の前提と、<see cref="HealSimulationView.Shared"/> の条件は書かない。</summary>
    public IReadOnlyList<string> Format(TooltipDisplayMode mode, HealEstimate estimate, HealSimulationView simulation) =>
        TooltipBlocks.Render(Lines(mode, estimate, simulation), TooltipInfoSettings.All);

    /// <summary>
    /// 結果の一覧の上にまとめる未検証の条件。プロファイルの条件によるものは、どれかのアクションに付けば共通にする。
    /// 係数の検証によるもの(レベル・ジョブ)は、値のあるすべてのアクションに付くときだけ共通にする。
    /// </summary>
    public static IReadOnlySet<UnverifiedCondition> SharedConditions(IEnumerable<HealEstimate> estimates)
    {
        var sets = estimates.Select(e => AllUnverified(e).ToHashSet()).Where(s => s.Count > 0).ToList();
        var shared = sets.SelectMany(s => s).Where(c => ProfileConditions.Contains(c)).ToHashSet();
        foreach (var c in ModelConditions)
        {
            if (sets.Count > 0 && sets.All(s => s.Contains(c)))
            {
                shared.Add(c);
            }
        }

        return shared;
    }

    /// <summary>シミュレーション画面で、結果の一覧の上に1回だけ書く前提と注意。</summary>
    public IReadOnlyList<string> SimulationNotes(IReadOnlySet<UnverifiedCondition> shared)
    {
        var lines = new List<string> { Get("SimPremise"), Get("Note") };
        if (shared.Count > 0)
        {
            lines.Add($"{Get("SimSharedUnverified")}: {Join(shared.Order().Select(c => Get($"Condition.{c}")))}");
        }

        return lines;
    }

    /// <summary>
    /// 種類を付けた行。値、未対応・未検証の条件、理論値の注記は必須情報。推定の前提(能力値が装備・シンク・パーティボーナスで変わること)は
    /// 詳しい条件で、隠すと短い注記に替わる(前提そのものは消えない)。
    /// </summary>
    public IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, HealEstimate estimate, HealSimulationView? simulation = null)
    {
        if (mode == TooltipDisplayMode.Normal)
        {
            return TooltipLine.Required(Summarize(estimate, simulation));
        }

        var lines = Describe(estimate, simulation);
        if (mode == TooltipDisplayMode.Developer)
        {
            var developer = new List<string>();
            AddDeveloperLines(developer, estimate);
            lines.AddRange(TooltipLine.Required(developer));
        }

        return lines;
    }

    /// <summary>「17.40k ± 0.52k」の形。1000未満は整数にする。最大HP基準のバリアのように幅がなければ、値だけ。</summary>
    public string Describe(HpRange range)
    {
        var compact = range.Mid >= CompactFrom;
        string Number(decimal v) => compact
            ? (v / CompactFrom).ToString("0.00", CultureInfo.InvariantCulture) + "k"
            : decimal.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
        return range.Rad == 0 ? Number(range.Mid) : Fill("Range", Number(range.Mid), Number(range.Rad));
    }

    private static IEnumerable<string> Keys<T>(string group)
        where T : struct, Enum => Enum.GetNames<T>().Select(n => $"Hp.{group}.{n}");

    /// <summary>着弾が、どれかの継続回復の合計に含まれているか。</summary>
    private static bool IsCombined(HealEstimate e, HpEstimate part) => e.Sustained.Any(s => ReferenceEquals(s.Immediate, part));

    /// <summary>通常表示。条件付きの回復は、ほかに主な効果があれば省く。</summary>
    private List<string> Summarize(HealEstimate e, HealSimulationView? simulation)
    {
        var items = SummaryItems(e, simulation);
        var lines = items.Where(i => i.Value != null)
            .Select(i => $"{i.Label}: {i.Value}{(i.HasUnverified ? Get("HasUnverified") : string.Empty)}")
            .ToList();
        lines.AddRange(DescribeUnsupported(items.Where(i => i.Value == null).Select(i => i.Reason).OfType<HpUnsupportedReason>()));
        return lines;
    }

    /// <summary>
    /// 通常表示の項目(型付き)。Tooltip の通常表示はこれを「名前: 値」の行にする。シミュレーション画面は、回復量とバリア量の列に分けて並べる。
    /// 値も推定できない理由もない項目は含めない。条件付きの回復は、ほかに主な効果があれば省く。
    /// </summary>
    public IReadOnlyList<HealSummaryItem> SummaryItems(HealEstimate e, HealSimulationView? simulation = null)
    {
        var heals = e.Immediates
            .Where(p => p.Condition is null or { Kind: PotencyConditionKind.ScalingMaximum } && !IsCombined(e, p)).ToList();
        if (heals.Count == 0 && e.Sustained.Count == 0 && !e.HasPrimaryDamage)
        {
            heals = e.Immediates.Where(p => !IsCombined(e, p)).ToList();
        }

        var items = new List<HealSummaryItem>();
        void Add(
            HealSummaryColumn column, string label, IReadOnlyList<string> qualifiers, string? value, IReadOnlyList<UnverifiedCondition> unverified, HpUnsupportedReason? reason,
            HealSummaryKind kind)
        {
            if (value != null || reason != null)
            {
                items.Add(new(column, label, qualifiers, value, value != null && Own(unverified, simulation).Any(), value == null ? reason : null, kind));
            }
        }

        foreach (var p in heals)
        {
            var notes = ConditionNotes(e, p);
            AddFaerie(notes, p);
            Add(HealSummaryColumn.Heal, Fold(Get("Heal"), notes), notes, Text(p.Normal), p.Unverified, p.Unsupported, HealSummaryKind.Direct);
        }

        if (e.Stacked is { } st)
        {
            // 通常表示は、1回あたりの値と総回復力だけ。内訳と根拠は詳細表示に書く。
            Add(HealSummaryColumn.Heal, Get("StackTriggered"), [Get("StackTriggeredShort")],
                Text(st.Triggered.Normal) is { } hit ? Fill("StackPerHit", hit, st.Stacks) : null, st.Unverified, st.Triggered.Unsupported, HealSummaryKind.StackTriggered);
            Add(HealSummaryColumn.Heal, Get("StackRemaining"), [Get("StackRemainingShort")],
                Text(st.PerStackNormal) is { } each ? Fill("StackPerStack", each) : null, st.Unverified, null, HealSummaryKind.StackRemaining);
            items.Add(new(HealSummaryColumn.Heal, Get("StackPotency"), [Get("StackPotency")], Fill("StackPotencyValue", st.MinimumPotency, st.MaximumPotency), false, null, HealSummaryKind.Potency));
        }

        foreach (var s in e.Sustained)
        {
            var value = Text(s.Total) ?? (Text(s.Periodic.Normal) is { } each ? Fill("PerTick", each) : null);
            var kind = s.Total == null ? HealSummaryKind.SustainedPerTick
                : s.Immediate != null ? HealSummaryKind.DirectAndSustainedTotal
                : s.Initial != null ? HealSummaryKind.PlacementAndSustainedTotal
                : HealSummaryKind.SustainedTotal;
            var notes = new List<string>();
            if (s.Activation != SustainedActivation.OnUse)
            {
                notes.Add(loc.Get($"Sustained.Activation.{s.Activation}"));
            }

            AddFaerie(notes, s.Periodic);
            Add(HealSummaryColumn.Heal, Fold(Get("Heal"), notes), notes, value, s.Unverified, s.Periodic.Unsupported ?? s.Immediate?.Unsupported, kind);
        }

        var barriers = e.Barriers.Where(b => b.Condition == null).ToList();
        if (barriers.Count == 0 && items.Count == 0 && !e.HasPrimaryDamage)
        {
            barriers = [.. e.Barriers];
        }

        foreach (var b in barriers)
        {
            var notes = new List<string>();
            if (b.Condition != null)
            {
                notes.Add(loc.Get($"Perf.ConditionKind.{b.Condition.Kind}"));
            }

            if (b.HpOwner is MaximumHpOwner.Target or MaximumHpOwner.Unspecified)
            {
                notes.Add(Get("OnSelf"));
            }

            Add(HealSummaryColumn.Barrier, Fold(Get("Barrier"), notes), notes, Text(b.Normal), b.Unverified, b.Unsupported, HealSummaryKind.Barrier);
        }

        return items;
    }

    /// <summary>推定できない理由の1行(「回復量の推定: 未対応(理由)」)。</summary>
    public string DescribeUnsupported(HpUnsupportedReason reason) => $"{Get("UnsupportedLabel")}: {Fill("UnsupportedText", Get($"Unsupported.{reason}"))}";

    /// <summary><see cref="LabelOf"/> と同じ注記(条件の種類。同じ種類が並ぶ技では回復力も)。</summary>
    private List<string> ConditionNotes(HealEstimate e, HpEstimate p) =>
        p.Condition is not { } c ? []
        : e.Immediates.Count(x => x.Condition?.Kind == c.Kind) > 1 ? [Fill("ConditionPotency", loc.Get($"Perf.ConditionKind.{c.Kind}"), p.Potency)]
        : [loc.Get($"Perf.ConditionKind.{c.Kind}")];

    private void AddFaerie(List<string> notes, HpEstimate p)
    {
        if (p.Actor == EffectActor.FaerieOrSeraph)
        {
            notes.Add(loc.Get($"Sustained.Actor.{EffectActor.Faerie}"));
        }
    }

    /// <summary>「名前(注記1)(注記2)」。従来の Labeled の重ね方と同じ。</summary>
    private string Fold(string label, IEnumerable<string> notes) => notes.Aggregate(label, Labeled);

    /// <summary>
    /// 詳細表示。先頭に共通の見出し(推定値であることと、現在の能力値から計算したこと)を1回だけ書き、
    /// 値の種類ごとの見出しの下に、通常とクリティカルの値を列をそろえて書く。「推定」「通常時・」「クリティカル時・」を行ごとに繰り返さない。
    /// </summary>
    private List<TooltipLine> Describe(HealEstimate e, HealSimulationView? simulation)
    {
        var groups = new List<string>();
        void AddGroup(string heading, params (string Label, string[] Cells)[] rows)
        {
            var key = $"hp{groups.Count}";
            groups.AddRange(TooltipRow.Group(heading, [.. rows.Select(r => TooltipRow.Item(key, r.Label, r.Cells))]));
        }

        (string, string[]) Normal(params string[] cells) => (Get("RowNormal"), cells);
        (string, string[]) Critical(params string[] cells) => (Get("RowCritical"), cells);
        void AddBoth(string heading, HpEstimate p) => AddGroup(heading, Normal(Describe(p.Normal!)), Critical(Describe(p.Critical!)));

        foreach (var p in e.Immediates.Where(p => p.Normal != null && !IsCombined(e, p)))
        {
            AddBoth(LabelOf(ImmediateKey(p), e, p), p);
        }

        foreach (var s in e.Sustained)
        {
            if (s.Immediate is { Normal: not null } immediate)
            {
                AddBoth(LabelOf(ImmediateKey(immediate), e, immediate), immediate);
            }

            if (s.Initial is { Normal: not null } initial)
            {
                AddBoth(Get(initial.Variance == VarianceRule.GroundHeal ? "AtPlacement" : "AtUse"), initial);
            }

            if (s.Periodic is { Normal: { } each } periodic)
            {
                // クリティカルは tick ごとに決まるので、1回あたりの値だけを書く。合計は全 tick が通常の場合の値。
                var value = Fill("PerTick", Describe(each));
                if (s.PeriodicTotal is { } sum && periodic.Count is { } c)
                {
                    value = Fill("Times", value, c.Minimum == c.Maximum ? $"{c.Maximum}" : $"{c.Minimum}〜{c.Maximum}", Describe(sum));
                }

                AddGroup(WithActivation("Periodic", s), Normal(value), Critical(Fill("PerTick", Describe(periodic.Critical!))));
            }

            if (s.Total != null && (s.Immediate != null || s.Initial != null))
            {
                AddGroup(WithActivation("Total", s), Normal(Labeled(Describe(s.Total), Get("NoCritical"))));
            }
        }

        if (e.Stacked is { Triggered.Normal: { } hit, PerStackNormal: { } perStack } st)
        {
            // 回復力と回数は見出しに書き、値の行には繰り返さない。
            var triggered = st.Triggered;
            AddGroup(
                Fill("StackTriggeredHeading", triggered.Potency, st.Stacks),
                Normal(Fill("StackPerHitValue", Describe(hit))), Critical(Fill("StackPerHitValue", Describe(triggered.Critical!))));
            AddGroup(
                Fill("StackRemainingHeading", st.PotencyPerRemainingStack),
                Normal(Fill("StackPerStackValue", Describe(perStack))), Critical(Fill("StackPerStackValue", Describe(st.PerStackCritical!))));
            AddGroup(
                Get("StackOutcomeHeading"),
                [.. st.Outcomes.Select(o => (Fill("StackOutcomeLabel", o.Triggers, o.RemainingStacks), new[] { TooltipRow.Right($"{o.Potency}"), TooltipRow.Right(Describe(o.Normal!)) }))]);
        }

        foreach (var b in e.Barriers.Where(b => b.Normal != null))
        {
            var basis = string.Format(CultureInfo.InvariantCulture, loc.Get($"Perf.Barrier.{b.Basis}"), b.Value);
            var label = WithCondition("BarrierDetail", b.Condition);
            if (b.HpOwner is { } owner)
            {
                // 最大HP基準のバリアには、クリティカルがない。
                AddGroup(label, Normal(Labeled(Describe(b.Normal!), Join([basis, Get($"HpOwner.{owner}")]))));
                continue;
            }

            var normal = Normal(Labeled(Describe(b.Normal!), basis));
            if (b.CriticalTotal is { } total)
            {
                AddGroup(label, normal, Critical(Labeled(Fill("CriticalTotalValue", Describe(total)), Fill("BarrierSum", Describe(b.Critical!), Describe(b.CriticalExtra!)))));
            }
            else if (b.Critical != null)
            {
                AddGroup(label, normal, Critical(Describe(b.Critical)));
            }
            else
            {
                AddGroup(label, normal);
            }
        }

        var hasValue = groups.Count > 0;
        var lines = new List<string>();
        if (hasValue)
        {
            var heals = e.Immediates.Any(p => p.Normal != null) || e.Sustained.Count > 0 || e.Stacked != null;
            var barriers = e.Barriers.Any(b => b.Normal != null);
            var heading = heals && barriers ? "HeadingBoth" : barriers ? "HeadingBarrier" : "HeadingHeal";
            lines.Add(Get(simulation == null ? heading : $"Sim{heading}"));
        }

        lines.AddRange(groups);
        lines.AddRange(DescribeUnsupported(
            e.Immediates.Select(p => p.Unsupported).Concat(e.Sustained.Select(s => s.Periodic.Unsupported)).Concat(e.Barriers.Select(b => b.Unsupported))
                .Append(e.Stacked?.Triggered.Unsupported).OfType<HpUnsupportedReason>()));
        var unverified = Own(AllUnverified(e), simulation).Distinct().Order().ToList();
        if (unverified.Count > 0)
        {
            lines.Add($"{Get(simulation == null ? "UnverifiedLabel" : "SimOwnUnverified")}: {Join(unverified.Select(c => Get($"Condition.{c}")))}");
        }

        if (hasValue && IsFaerieOnly(e))
        {
            lines.Add(Get("FaerieNote"));
        }

        if (e.Stacked is { Triggered.Normal: not null } stacked)
        {
            lines.Add(Fill("StackNote", Number(stacked.ObservedRatioMinimum), Number(stacked.ObservedRatioMaximum)));
        }

        var result = TooltipLine.Required(lines).ToList();

        // シミュレーション画面では、前提と理論値の注記は結果の一覧の上に1回だけ書く(SimulationNotes)。
        if (hasValue && simulation == null)
        {
            // 推定の前提。詳しい条件を隠しても、短い注記で残す。
            result.Add(TooltipLine.WithBrief(TooltipInfoKind.Conditions, Get("Premise"), Get("PremiseShort")));
            result.Add(TooltipLine.Required(Get("Note")));
        }

        return result;
    }

    private static IEnumerable<UnverifiedCondition> AllUnverified(HealEstimate e) =>
        e.Immediates.SelectMany(p => p.Unverified).Concat(e.Sustained.SelectMany(s => s.Unverified))
            .Concat(e.Barriers.SelectMany(b => b.Unverified)).Concat(e.Stacked?.Unverified ?? []);

    /// <summary>アクション固有の条件(シミュレーション画面で共通にまとめたものを除く)。</summary>
    private static IEnumerable<UnverifiedCondition> Own(IEnumerable<UnverifiedCondition> conditions, HealSimulationView? simulation) =>
        simulation == null ? conditions : conditions.Where(c => !simulation.Shared.Contains(c));

    /// <summary>条件付きの回復は「直接回復量」と呼ばない(条件を満たしたときだけの回復なので、直接回復と混同しない)。</summary>
    private static string ImmediateKey(HpEstimate p) =>
        p.Condition is null or { Kind: PotencyConditionKind.ScalingMaximum } ? "Immediate" : "Conditional";

    /// <summary>セラフィムも実行する技で、値がフェアリーのものか。セラフィムの計算は未対応。</summary>
    private static bool IsFaerieOnly(HealEstimate e) =>
        e.Immediates.Concat(e.Sustained.Select(s => s.Periodic)).Any(p => p is { Actor: EffectActor.FaerieOrSeraph, Normal: not null });

    /// <summary>同じ種類の条件が並ぶ技では、回復力も書いて見分けられるようにする。</summary>
    private string LabelOf(string key, HealEstimate e, HpEstimate p) =>
        p.Condition is { } c && e.Immediates.Count(x => x.Condition?.Kind == c.Kind) > 1
            ? Labeled(Get(key), Fill("ConditionPotency", loc.Get($"Perf.ConditionKind.{c.Kind}"), p.Potency))
            : WithCondition(key, p.Condition);

    private IEnumerable<string> DescribeUnsupported(IEnumerable<HpUnsupportedReason> reasons) => reasons.Distinct().Select(DescribeUnsupported);

    /// <summary>計算の入力、倍率、最小・最大と、係数の根拠。値の名前は JSON と同じにする。</summary>
    private void AddDeveloperLines(List<string> lines, HealEstimate e)
    {
        if (e.Stats is { } s)
        {
            lines.Add(
                $"{Get("DevInput")}: job={s.ClassJobId} lv={s.Level} {s.MainStatKind}={s.MainStat} det={s.Determination} crit={s.CriticalHit} ten={s.Tenacity} "
                + $"speed={s.Speed} weapon={s.WeaponDamage}{(s.WeaponSynced ? "(sync)" : string.Empty)}/{s.AttributeWeaponDamage?.ToString(CultureInfo.InvariantCulture) ?? "?"} "
                + $"trait={s.HealingTraitPercent}% tribe={s.TribeMainStatBonus} maxHp={s.MaximumHp?.ToString(CultureInfo.InvariantCulture) ?? "?"} party={s.PartySize} food={s.HasFoodOrMedicine}");

            // 能力値の取得方法の詳しい説明。詳細表示の前提は短くし、技術的な説明は開発者表示と設定画面に置く。
            lines.Add(Get("DevPremise"));
        }

        foreach (var m in e.Models)
        {
            lines.Add(
                $"{Get("DevModel")}: {loc.Get($"Sustained.Actor.{m.Actor}")} main={m.MainStat} coef={Number(m.LevelModel.Coefficient)} weapon={m.WeaponTerm} "
                + $"det={Number(m.Determination)} ten={Number(m.Tenacity)} trait={Number(m.Trait)} speed={Number(m.Speed)} crit={Number(m.Critical)} "
                + $"[{loc.Get($"Sustained.Basis.{m.LevelModel.Basis}")}: {m.LevelModel.Source}]");
        }

        var ranges = e.Immediates.Concat(e.Sustained.SelectMany(x => new[] { x.Initial, x.Periodic }).OfType<HpEstimate>())
            .Where(p => p.Normal != null)
            .Select(p => $"{p.Role} {p.Potency}: {Number(p.Normal!.Minimum)}〜{Number(p.Normal.Maximum)} (±{Number(p.VariancePercent!.Value)}% {loc.Get($"Sustained.Basis.{p.VariancePercent.Basis}")})")
            .ToList();
        if (e.Stacked is { Triggered: { Normal: { } hit } t, PerStackNormal: { } perStack } st)
        {
            ranges.Add($"Triggered {t.Potency}: {Number(hit.Minimum)}〜{Number(hit.Maximum)} (±{Number(t.VariancePercent!.Value)}% {loc.Get($"Sustained.Basis.{t.VariancePercent.Basis}")})");
            ranges.Add($"PerRemainingStack {st.PotencyPerRemainingStack}: {Number(perStack.Minimum)}〜{Number(perStack.Maximum)}");
        }

        if (ranges.Count > 0)
        {
            lines.Add($"{Get("DevRange")}: {Join(ranges)}");
        }
    }

    private string? Text(HpRange? range) => range == null ? null : Describe(range);

    private string WithCondition(string key, PotencyCondition? condition) =>
        condition == null ? Get(key) : Labeled(Get(key), loc.Get($"Perf.ConditionKind.{condition.Kind}"));

    private string WithActivation(string key, HpSustained s) =>
        s.Activation == SustainedActivation.OnUse ? Get(key) : Labeled(Get(key), loc.Get($"Sustained.Activation.{s.Activation}"));

    private string ForFaerie(string label, HpEstimate p) =>
        p.Actor == EffectActor.FaerieOrSeraph ? Labeled(label, loc.Get($"Sustained.Actor.{EffectActor.Faerie}")) : label;

    private string Labeled(string label, string note) => Fill("Labeled", label, note);

    private string Join(IEnumerable<string> parts) => string.Join(loc.Get("Perf.List"), parts);

    private string Get(string key) => loc.Get($"Hp.{key}");

    private string Fill(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, Get(key), args);

    private static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
