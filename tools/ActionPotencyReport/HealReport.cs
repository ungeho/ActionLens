// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

/// <summary>HP換算の全件集計と、実測値との誤差。</summary>
/// <param name="statsOf">ジョブの基準の能力値を作る。</param>
internal sealed class HealReport(PotencyRepository repository, Func<uint, string> nameJa, Func<int, CharacterStats> statsOf, ILocalizer loc, string gameVersion)
{
    private readonly HealModelSet data = HealModelSet.LoadEmbedded();
    private readonly SustainedResolver sustained = new(SustainedEffectSet.LoadEmbedded());
    private readonly List<string> problems = [];

    public IReadOnlyList<string> Problems => problems;

    public string Run(IReadOnlyList<Entry> entries, string observationPath, IReadOnlyDictionary<int, string> jobNames)
    {
        problems.AddRange(data.Issues);
        foreach (var a in data.Actors)
        {
            var e = entries.FirstOrDefault(e => e.Id == a.ActionId);
            if (nameJa(a.ActionId) != a.NameJa || (e != null && e.NameEn != a.NameEn))
            {
                problems.Add($"実行主体のデータ {a.ActionId} の名称がゲームデータと違う: {a.NameJa} / {a.NameEn}");
            }
        }

        var md = new StringBuilder();
        void Line(string s = "") => md.Append(s).Append('\n');
        var estimator = new HealEstimator(data);
        var all = entries.Select(e => (Entry: e, Healing: estimator.Estimate(e.Profile, sustained.Resolve(e.Profile), statsOf(e.Jobs[^1]))))
            .Where(x => x.Healing != null).Select(x => (x.Entry, Healing: x.Healing!)).ToList();

        Line($"# HP換算の集計({gameVersion})");
        Line();
        Line("`tools/ActionPotencyReport` が生成する。手で編集しない。");
        Line();
        Line("## 実測値との誤差");
        Line();
        WriteErrors(Line, observationPath, jobNames);

        Line();
        Line("## 全件の換算");
        Line();
        Line("有効レベル100、ソロ、食事・薬なし、主能力値6516(種族を除く)、意志力2807、クリティカル3276、不屈420、速度1160、武器158、最大HP200000という**架空の共通条件**で計算した。ジョブ間の比較には使えない。");
        Line();
        var heals = all.SelectMany(x => x.Healing.Immediates.Select(p => (x.Entry, p.Unsupported, p.Unverified))
            .Concat(x.Healing.Sustained.Select(s => (x.Entry, s.Periodic.Unsupported, s.Unverified)))
            .Concat(x.Healing.Stacked is { } st ? [(x.Entry, st.Triggered.Unsupported, st.Unverified)] : [])).ToList();
        var barriers = all.SelectMany(x => x.Healing.Barriers.Select(b => (x.Entry, b.Unsupported, b.Unverified))).ToList();
        Line($"回復かバリアを持つアクション {all.Count} 件。回復の効果 {heals.Count} 件のうち {heals.Count(h => h.Unsupported == null)} 件、バリア {barriers.Count} 件のうち {barriers.Count(h => h.Unsupported == null)} 件を換算した。");
        Line();
        Line("| 未対応の理由 | 効果の数 | アクション |");
        Line("|---|---:|---|");
        foreach (var g in heals.Concat(barriers).Where(x => x.Unsupported != null).GroupBy(x => x.Unsupported!.Value).OrderBy(g => g.Key))
        {
            Line($"| {loc.Get($"Hp.Unsupported.{g.Key}")} | {g.Count()} | {Names(g.Select(x => x.Entry))} |");
        }

        Line();
        Line("| 未検証の条件 | 効果の数 | アクション |");
        Line("|---|---:|---|");
        foreach (var g in heals.Concat(barriers).SelectMany(x => x.Unverified.Select(c => (x.Entry, Condition: c))).GroupBy(x => x.Condition).OrderBy(g => g.Key))
        {
            Line($"| {loc.Get($"Hp.Condition.{g.Key}")} | {g.Count()} | {(g.Count() > 40 ? "(多数)" : Names(g.Select(x => x.Entry)))} |");
        }

        var formatter = new HealTooltipFormatter(loc);
        Line();
        Line("## 表示の文");
        foreach (var (entry, healing) in all)
        {
            Check(entry, healing);
            Line();
            Line($"### {entry.Id} {entry.NameJa}({jobNames[entry.Jobs[^1]]})");
            Line();
            var normal = formatter.Format(TooltipDisplayMode.Normal, healing);
            Line($"- 通常: {(normal.Count == 0 ? "(なし)" : string.Join(" / ", normal))}");
            foreach (var l in formatter.Format(TooltipDisplayMode.Detailed, healing))
            {
                Line(TooltipRow.ToMarkdown(l));
            }
        }

        Line();
        Line("## 問題");
        Line();
        Line($"{problems.Count} 件。");
        foreach (var p in problems)
        {
            Line($"- {p}");
        }

        return md.ToString();

        static string Names(IEnumerable<Entry> list) => string.Join("、", list.DistinctBy(e => e.Id).Select(e => $"{e.NameJa}({e.Id})"));
    }

    /// <summary>換算の前後で、値の関係が崩れていないか。</summary>
    private void Check(Entry e, HealEstimate h)
    {
        void Fail(string text) => problems.Add($"{e.Id} {e.NameJa}: {text}");
        foreach (var p in h.Immediates.Concat(h.Sustained.SelectMany(s => new[] { s.Initial, s.Periodic }).OfType<HpEstimate>()).Append(h.Stacked?.Triggered).OfType<HpEstimate>())
        {
            if ((p.Normal == null) == (p.Unsupported == null))
            {
                Fail("値と未対応の理由が矛盾する");
            }

            if (p.Normal is { } n && (n.Minimum <= 0 || n.Minimum > n.Maximum || p.Critical!.Minimum <= n.Maximum))
            {
                Fail($"範囲が不正: {n}");
            }
        }

        foreach (var b in h.Barriers.Where(b => (b.Normal == null) == (b.Unsupported == null)))
        {
            Fail($"バリアの値と理由が矛盾する: {b.Basis} {b.Value}");
        }

        foreach (var s in h.Sustained.Where(s => s is { Total: { } total, PeriodicTotal: { } periodic } && total.Minimum < periodic.Minimum))
        {
            Fail("合計が継続分より小さい");
        }
    }

    private void WriteErrors(Action<string> line, string path, IReadOnlyDictionary<int, string> jobNames)
    {
        var estimator = new HealEstimator(data);
        var results = ObservationSet.Load(path).Select(o =>
        {
            var profile = repository.Get(o.ActionId, o.Stats.ClassJobId, o.Stats.Level)!;
            return (Group: o, Range: o.Predict(estimator.Estimate(profile, sustained.Resolve(profile), o.ToStats())!));
        }).ToList();
        foreach (var (g, range) in results.Where(r => r.Group.Amounts.Any(a => a < r.Range.Minimum || a > r.Range.Maximum)))
        {
            problems.Add($"実測が範囲外: {g.ActionId} {g.NameJa} {range} に対して {string.Join(", ", g.Amounts.Where(a => a < range.Minimum || a > range.Maximum))}");
        }

        line("「中心との差」は、実測値÷計算上の中心−1 の平均。「最大の外れ」は、中心から最も離れた1件。クリティカルの一部は値の大きさから推定した(継続回復はログに区別がない)。「独立」は、計算モデルを決めた後の測定。ほかは、係数を決めるのにも使った。");
        line("");
        line("| 条件 | ジョブ | Lv | 主能力値 | 武器 | 実行 | 件数 | 範囲内 | 中心との差 | 最大の外れ | アクション |");
        line("|---|---|---:|---:|---:|---|---:|---:|---:|---:|---|");
        foreach (var g in results.GroupBy(r => (Label: r.Group.Label, r.Group.Stats.ClassJobId, r.Group.Stats.Level, r.Group.Stats.MainStat, r.Group.Stats.WeaponDamage, r.Group.Actor)))
        {
            var errors = g.SelectMany(r => r.Group.Amounts.Select(a => (Error: (a / r.Range.Mid) - 1, Inside: a >= r.Range.Minimum && a <= r.Range.Maximum))).ToList();
            line($"| {g.Key.Label} | {jobNames[g.Key.ClassJobId]} | {g.Key.Level} | {g.Key.MainStat} | {g.Key.WeaponDamage} | {(g.Key.Actor == EffectActor.Player ? "本人" : "フェアリー")} | {errors.Count} | {errors.Count(e => e.Inside)} | {Percent(errors.Average(e => e.Error))} | {Percent(errors.MaxBy(e => Math.Abs(e.Error)).Error)} | {string.Join("、", g.Select(r => r.Group.NameJa).Distinct())} |");
        }

        var total = results.Sum(r => r.Group.Amounts.Count);
        var inside = results.Sum(r => r.Group.Amounts.Count(a => a >= r.Range.Minimum && a <= r.Range.Maximum));
        line("");
        line($"合計 {total} 件中 {inside} 件が範囲内。");

        static string Percent(decimal v) => (v * 100).ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture) + "%";
    }
}

/// <summary>実測値の固定データ(docs/data/heal_observations)。</summary>
internal static class ObservationSet
{
    public static IReadOnlyList<Observation> Load(string path) => JsonDocument.Parse(File.ReadAllText(path)).RootElement
        .GetProperty("groups").Deserialize<List<Observation>>(ActionDiagnostics.JsonOptions)!;
}

internal sealed record ObservedStats(
    int ClassJobId, int Level, int MainStat, int JobModifier, int Determination, int CriticalHit, int Tenacity, int Speed, int WeaponDamage,
    int HealingTraitPercent, int TribeMainStatBonus);

/// <param name="Independent">計算モデルを決めた後に測定したもの。係数の決定には使っていない。</param>
/// <param name="ExternalModifierPercent">ほかの技が付けた被回復上昇。ActionLens は表示に含めないので、ここで掛ける。</param>
internal sealed record Observation(
    uint ActionId, string NameJa, PartRole Role, int Potency, EffectActor Actor, ObservedStats Stats, bool Critical, bool CriticalConfirmed,
    int ExternalModifierPercent, IReadOnlyList<int> Amounts, bool Independent = false)
{
    public string Label => Independent ? "**独立**・通常装備"
        : Actor != EffectActor.Player ? Stats.WeaponDamage < 100 ? "妖精・低装備" : "妖精・通常装備"
        : Stats.Level < 100 ? "レベルシンク"
        : Stats.ClassJobId is not (24 or 28 or 40) ? "非ヒーラー"
        : Stats.WeaponDamage < 100 || Stats.MainStat < 6000 ? "低装備" : "通常装備";

    public CharacterStats ToStats() => new(
        Stats.ClassJobId, Stats.Level, MainStatKind.Mind, Stats.MainStat, Stats.JobModifier, Stats.Determination, Stats.CriticalHit, Stats.Tenacity,
        Stats.Speed, Stats.WeaponDamage, false, false, null, Stats.HealingTraitPercent, Stats.TribeMainStatBonus, null, 1, false, false);

    /// <summary>プラグインと同じ計算から、この測定に当たる1回分の範囲を取り出す。</summary>
    public HpRange Predict(HealEstimate e)
    {
        var part = e.Immediates.Concat(e.Sustained.SelectMany(s => new[] { s.Initial, s.Periodic }).OfType<HpEstimate>())
            .First(p => p.Role == Role && p.Potency == Potency && p.Actor is EffectActor.Player == (Actor == EffectActor.Player));
        return (Critical ? part.Critical! : part.Normal!).Percent(100 + ExternalModifierPercent);
    }
}
