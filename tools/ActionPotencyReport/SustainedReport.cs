// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Localization;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

/// <summary>継続効果の全件集計。例外データとゲームデータの食い違いも調べる。</summary>
internal sealed class SustainedReport(IActionCatalog catalog, PotencyRepository repository, Func<uint, string> nameJa, string gameVersion)
{
    private const int MaximumLevel = 100;

    private readonly SustainedEffectSet data = SustainedEffectSet.LoadEmbedded();
    private readonly SustainedTooltipFormatter formatter = new(new Resx());
    private readonly List<string> problems = [];

    public IReadOnlyList<string> Problems => problems;

    public IReadOnlyList<(Entry Entry, PotencyTimeline Timeline)> Run(IReadOnlyList<Entry> entries)
    {
        problems.AddRange(data.Issues);
        var resolver = new SustainedResolver(data);
        foreach (var action in data.Actions)
        {
            if (entries.FirstOrDefault(e => e.Id == action.ActionId) is not { } entry)
            {
                problems.Add($"例外データの {action.ActionId} {action.NameJa} が対象アクションにない");
            }
            else if (entry.NameJa != action.NameJa || entry.NameEn != action.NameEn)
            {
                problems.Add($"例外データの {action.ActionId} の名称がゲームデータと違う: {action.NameJa} / {action.NameEn}");
            }

            if (action.GameVersion != gameVersion)
            {
                problems.Add($"例外データの {action.ActionId} {action.NameJa} は {action.GameVersion} で確認したもの");
            }
        }

        // すべてのジョブと、習得レベル以上のすべてのレベルで、例外データの前提が説明文と合うかを調べる。
        foreach (var e in entries)
        {
            foreach (var job in e.Jobs)
            {
                var found = Enumerable.Range(1, MaximumLevel).Where(l => l >= catalog.Find(e.Id)!.RequiredLevel)
                    .SelectMany(l => Check(resolver.Resolve(repository.Get(e.Id, job, l)!)).Select(p => (Level: l, Text: p)))
                    .GroupBy(x => x.Text);
                problems.AddRange(found.Select(g => $"{e.Id} {e.NameJa} (ジョブ{job}, Lv{g.Min(x => x.Level)}〜{g.Max(x => x.Level)}): {g.Key}"));
            }
        }

        return entries.Select(e => (e, resolver.Resolve(e.Profile))).Where(x => x.Item2.Sustained.Count > 0).ToList();
    }

    public string Summary(IReadOnlyList<(Entry Entry, PotencyTimeline Timeline)> all)
    {
        var md = new StringBuilder();
        void Line(string s = "") => md.Append(s).Append('\n');
        var effects = all.SelectMany(x => x.Timeline.Sustained.Select(s => (x.Entry, x.Timeline, Effect: s))).ToList();
        string Basis<T>(Sourced<T>? value) => value?.Basis.ToString() ?? "不明";

        Line($"# 継続効果の集計({gameVersion})");
        Line();
        Line("`tools/ActionPotencyReport` が生成する。手で編集しない。有効レベル100の英語の説明文と、例外データ(`sustained-effects.json`)による。");
        Line();
        Line($"継続効果を持つアクション {all.Count} 件、継続効果 {effects.Count} 件。例外データ {data.Actions.Count} 件。");
        Line();
        Line("## 回数の根拠");
        Line();
        Line("| 根拠 | 継続効果の数 | アクション |");
        Line("|---|---:|---|");
        foreach (var g in effects.GroupBy(x => Basis(x.Effect.Ticks)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            Line($"| {g.Key} | {g.Count()} | {Names(g.Select(x => x.Entry))} |");
        }

        Table("種別", "種別", x => x.Effect.Delivery.ToString());
        Table("始まる条件", "条件", x => x.Effect.Activation.ToString());
        Table("終わり方", "終わり方", x => x.Effect.Termination.ToString());
        Table("実行主体", "主体", x => $"{x.Effect.Actor.Value}({x.Effect.Actor.Basis})");

        Line();
        Line("## 自身の効果による補正");
        Line();
        Line("| ID | 名称 | 補正 | 最初の tick | その後の tick | 補正込みの合計 |");
        Line("|---:|---|---|---|---|---|");
        foreach (var (entry, _, s) in effects)
        {
            foreach (var m in s.Modifiers)
            {
                string Applies(Sourced<bool>? v) => v == null ? "不明" : $"{(v.Value ? "乗る" : "乗らない")}({v.Basis})";
                Line($"| {entry.Id} | {entry.NameJa} | {m.Kind} +{m.Percent}% | {(s.Ticks?.Value.Initial > 0 ? Applies(m.InitialTick) : "-")} | {Applies(m.PeriodicTick)} | {s.ModifiedTotal?.Maximum.ToString("0.##") ?? "-"} |");
            }
        }

        Line();
        Line("## 通常表示の文");
        Line();
        Line("| ID | 名称 | 区分 | 表示 |");
        Line("|---:|---|---|---|");
        foreach (var (entry, timeline) in all)
        {
            Line($"| {entry.Id} | {entry.NameJa} | {entry.Kind} | {string.Join("<br>", formatter.Format(TooltipDisplayMode.Normal, timeline))} |");
        }

        Line();
        Line("## 詳細表示の文");
        foreach (var (entry, timeline) in all)
        {
            Line();
            Line($"### {entry.Id} {entry.NameJa}");
            Line();
            foreach (var l in formatter.Format(TooltipDisplayMode.Detailed, timeline))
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

        void Table(string title, string column, Func<(Entry Entry, PotencyTimeline Timeline, SustainedEffect Effect), string> key)
        {
            Line();
            Line($"## {title}");
            Line();
            Line($"| {column} | 継続効果の数 | アクション |");
            Line("|---|---:|---|");
            foreach (var g in effects.GroupBy(key).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                Line($"| {g.Key} | {g.Count()} | {Names(g.Select(x => x.Entry))} |");
            }
        }

        string Names(IEnumerable<Entry> list) => string.Join("、", list.DistinctBy(e => e.Id).Select(e => $"{nameJa(e.Id)}({e.Id})"));
    }

    private static IEnumerable<string> Check(PotencyTimeline timeline) =>
    [
        .. timeline.Issues,
        .. timeline.Sustained.Where(s => s.Activation == SustainedActivation.Unclassified).Select(s => $"始まる条件が未分類: {s.Component.Condition?.Text}"),
        .. timeline.Combined.Where(c => c.Sustained.Modifiers.Count > 0).Select(_ => "着弾と自身の補正が両方ある。表示の扱いを決める"),
    ];

    /// <summary>プラグインと同じ日本語の文言。</summary>
    internal sealed class Resx : ILocalizer
    {
        private readonly Dictionary<string, string> values = XDocument.Load(FilePath()).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);

        public string Get(string key) => values[key];

        private static string FilePath([CallerFilePath] string path = "") =>
            Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "src", "ActionLens", "Resources", "Strings.ja.resx");
    }
}

/// <summary>JSON に書く形。</summary>
internal static class SustainedJson
{
    public static object From(Entry e, PotencyTimeline t) => new
    {
        id = e.Id, nameJa = e.NameJa, nameEn = e.NameEn, kind = e.Kind, jobs = e.Jobs, level = e.Profile.Level,
        timeline = TimelineDiagnostic.From(t),
    };
}
