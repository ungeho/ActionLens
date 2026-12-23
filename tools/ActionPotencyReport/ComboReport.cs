// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using System.Text.RegularExpressions;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;
using ActionLens.Core.Tooltip;

/// <summary>コンボの比較を全レベルで計算し、根拠をゲームデータと照合する。</summary>
/// <param name="comboParent">シートの、コンボ元の列。なければ 0。</param>
/// <param name="statusNames">状態の ID から、日本語名と英語名。</param>
/// <param name="japaneseText">日本語の説明文(アクション、ジョブ、レベル)。</param>
internal sealed partial class ComboReport(
    ComboRuleSet rules, ComboEngine engine, PotencyRepository potencies, Func<uint, string> name, Func<uint, uint> comboParent,
    Func<uint, (string Ja, string En)> statusNames, Func<uint, int, int, string> japaneseText, IReadOnlyDictionary<int, string> jobNames, string version)
{
    private const int Level = 100;

    /// <summary>コンボの比較を持たないジョブ。1手ずつの比較は、別の一覧にある。</summary>
    private static readonly Dictionary<int, string> NoCombo = new()
    {
        [23] = "コンボも、決まった順番の GCD もない。基本の技は1手ずつの比較で扱う",
        [24] = "コンボがない。基本の技は1手ずつの比較で扱う",
        [25] = "コンボがない。1周の GCD 数と威力が、MP、アストラルファイア、アンブラルハートの残りで変わる。比べるには、スキル回し全体の仮定が必要になる",
        [27] = "コンボがない。召喚ごとの技は、単体と範囲が同じ回数で対応するので、1手ずつの比較と結論が同じになる",
        [28] = "コンボがない。基本の技は1手ずつの比較で扱う",
        [33] = "コンボがない。基本の技は1手ずつの比較で扱う",
        [36] = "習得する技を自分で集めるリミテッドジョブで、基本の手順が決まらない",
        [40] = "コンボがない。基本の技は1手ずつの比較で扱う",
        [43] = "基本コンボは単体だけで、相手になる範囲の GCD がない",
    };

    /// <summary>コンボ元の列を持つのに、比較に入れなかった技。</summary>
    private static readonly (int Job, uint[] Actions, string Reason)[] Held =
    [
        (19, [25748, 25749, 25750], "コンフィテオルに続く技。コンフィテオルも含めてすべて範囲攻撃で、単体の相手がない"),
        (35, [16530, 25858], "単体と範囲の魔法剣の後に続く共通の技。どちらの手順にも同じ威力が加わる"),
        (37, [16147, 16150], "ビートファングに続く技。範囲の相手になる3手がない"),
        (37, [36938, 36939], "続く技がすべて範囲攻撃で、単体の相手がない"),
        (42, [34679, 34680], "続く技がすべて範囲攻撃で、単体の相手がない"),
        (43, [44883, 44885], "範囲の GCD がない"),
    ];

    /// <summary>リソースにも効果にも数えない行。比較の値に関係しないか、仮定として扱うもの。</summary>
    private static readonly string[] Ignored =
    [
        "Increased enmity", "Restores own HP", "Damage over time", "Creates a barrier which nullifies damage equaling HP restored",
        "Changes form to ", "Grants a stack of Raptor's Fury", "Grants 2 stacks of Coeurl's Fury", "Grants 2 stacks of Kazematoi",
        "Grants Honed ", "Venom", "Grants Aetherhues", "Grants Supplication Ready", "Grants Sepulchre Ready", "Grants Tsubame-gaeshi Ready",
    ];

    public List<string> Problems { get; } = [];

    public string Run(IReadOnlyList<Entry> entries)
    {
        var loc = new SustainedReport.Resx();
        var md = new StringBuilder();
        void Line(string s = "") => md.Append(s).Append('\n');
        Line($"# 基本コンボの単体・範囲比較の集計({version})");
        Line();
        Line("`tools/ActionPotencyReport` が生成する。手で編集しない。");
        Line();
        Line("1周の直接の威力の合計を GCD 数で割った、平均威力の理論値の比較。バフ、継続ダメージ、ゲージの使い道、クリティカルの確定などは含まず、最適なスキル回しの判定ではない。ジョブクエスト等は、すべて達成済みとして計算した。判定には、丸める前の値を使う。ゲージを消費技で使う場合の比較は、最後の「ゲージを含めた比較」の節に分けて載せる(通常表示と詳細表示の例は、その比較を先に出す)。");
        Line();
        Line("## ジョブごとの対応");
        Line();
        Line("| ジョブ | 対応 | 比較 | 見送った理由 |");
        Line("|---|---|---|---|");
        foreach (var job in jobNames.Keys.Where(j => j is >= 19 and <= 43 and not (26 or 29)).Order())
        {
            var own = rules.Rules.Where(r => r.Job == job).ToList();
            var held = Held.Where(h => h.Job == job).Select(h => $"{string.Join("、", h.Actions.Select(name))}: {h.Reason}").ToList();
            if (NoCombo.TryGetValue(job, out var reason))
            {
                held.Insert(0, reason);
            }

            if (own.Count == 0 == (reason == null))
            {
                Problems.Add($"コンボの扱いが決まっていない、または重複している: {jobNames[job]}");
            }

            Line($"| {jobNames[job]} | {(own.Count > 0 ? "対応" : "対象なし")} | {(own.Count > 0 ? string.Join("<br>", own.Select(r => $"`{r.Id}`({Label(r.Kind)})")) : "—")} | {(held.Count > 0 ? string.Join("<br>", held) : "—")} |");
        }

        Line();
        Line($"## 有効レベル{Level}の結果");
        Line();
        Line("「同値」と「上回る」は、1GCD あたりの平均威力。「時間あたり」は、GCD の平均間隔が違う組だけ。シートの基礎のリキャストで計算した。");
        Line();
        Line("| ジョブ | ルール | 単体(合計/GCD=平均) | 範囲(合計/GCD=平均) | 2体 | 3体 | 4体 | 同値 | 上回る | 時間あたり | 方向指定がすべて成功 |");
        Line("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var rule in rules.Rules)
        {
            var r = Evaluate(rule, Level);
            if (!r.IsDetermined || r.TimingUnknown)
            {
                Problems.Add($"{rule.Id}: Lv{Level} で比べられない({string.Join("、", r.Reasons)})");
                continue;
            }

            foreach (var p in r.Pairs)
            {
                Line($"| {jobNames[rule.Job]} | `{rule.Id}`{(r.Pairs.Count > 1 ? $" [{name(p.Single.Segments[0].Steps[Math.Min(2, p.Single.Segments[0].Steps.Count - 1)].ActionId)}]" : string.Empty)} "
                    + $"| {Average(p.Single)} | {Average(r.Area!)} | {Row(p.PerGcd, 2)} | {Row(p.PerGcd, 3)} | {Row(p.PerGcd, 4)} | {Equal(p.PerGcd)} | {Higher(p.PerGcd)} "
                    + $"| {(p.PerTime == null ? "—" : $"同値 {Equal(p.PerTime)}、{Higher(p.PerTime)}")} | {(p.Positional == null ? "—" : $"同値 {Equal(p.Positional)}、{Higher(p.Positional)}")} |");
            }
        }

        Line();
        Line("## 手順と、得られるもの");
        foreach (var rule in rules.Rules)
        {
            Line();
            Line($"### `{rule.Id}`({jobNames[rule.Job]}、{Label(rule.Kind)})");
            Line();
            Line($"根拠: {rule.Evidence}。");
            Line();
            Line("プラグインの開発者表示(詳細表示で省くものも含む)。");
            Line();
            foreach (var text in new ComboTooltipFormatter(loc, name).Format(TooltipDisplayMode.Developer, [Evaluate(rule, Level)]))
            {
                Line(TooltipRow.ToMarkdown(text));
            }

            Line();
            Line("詳細表示。");
            Line();
            foreach (var text in new ComboTooltipFormatter(loc, name).Format(TooltipDisplayMode.Detailed, [Evaluate(rule, Level)]).Where(l => l.Length > 0))
            {
                Line(TooltipRow.ToMarkdown(text));
            }
        }

        Line();
        Line("## レベルごとの変化");
        Line();
        Line("範囲の手順を使えるようになってから、手順か威力が変わるレベルだけを載せる。数字の列は、1段ずつの威力。");
        Line();
        Line("| ルール | 有効レベル | 単体 | 範囲 | 同値 | 上回る | 時間あたり | 方向指定がすべて成功 |");
        Line("|---|---|---|---|---|---|---|---|");
        foreach (var rule in rules.Rules)
        {
            string? last = null;
            var start = 0;
            for (var level = 1; level <= Level + 1; level++)
            {
                var r = level <= Level ? Evaluate(rule, level) : null;
                var text = r is { IsDetermined: true }
                    ? string.Join(" | ",
                        string.Join("<br>", r.Pairs.Select(p => Numbers(p.Single))), Numbers(r.Area!),
                        string.Join("<br>", r.Pairs.Select(p => Equal(p.PerGcd))), string.Join("<br>", r.Pairs.Select(p => Higher(p.PerGcd))),
                        string.Join("<br>", r.Pairs.Select(p => p.PerTime == null ? "—" : Higher(p.PerTime))),
                        string.Join("<br>", r.Pairs.Select(p => p.Positional == null ? "—" : Higher(p.Positional))))
                    : null;
                if (text == last)
                {
                    continue;
                }

                if (last != null)
                {
                    Line($"| `{rule.Id}` | {start}〜{level - 1} | {last} |");
                }

                (last, start) = (text, level);
            }

            Check(rule);
        }

        WriteGauge(Line);

        Line();
        Line("## コンボ元の列を持つ技の漏れ");
        Line();
        var covered = rules.Rules.SelectMany(Steps).SelectMany(s => s.Series).Concat(rules.Rules.SelectMany(r => r.AlsoShowOn)).Concat(Held.SelectMany(h => h.Actions)).ToHashSet();
        var combos = entries.Where(e => comboParent(e.Id) != 0).ToList();
        foreach (var e in combos.Where(e => !covered.Contains(e.Id)))
        {
            Problems.Add($"コンボの扱いが決まっていない: {e.NameJa} ({e.Id}、ジョブ {string.Join("/", e.Jobs)}、コンボ元 {name(comboParent(e.Id))})");
        }

        Line($"シートのコンボ元の列を持つ技は {combos.Count} 件。すべて、比較の手順か、上の見送りの一覧に入っている。");
        CheckNames(loc);
        return md.ToString();
    }

    private static IEnumerable<ComboStep> Steps(ComboRule rule) => rule.Single.Concat(rule.Area).SelectMany(r => r.Segments).SelectMany(s => s.Steps);

    private ComboResult Evaluate(ComboRule rule, int level) => engine.Evaluate(rule, ComparisonContext.ForLevel(rule.Job, level));

    private void Check(ComboRule rule)
    {
        foreach (var level in Enumerable.Range(rule.MinLevel, Level - rule.MinLevel + 1))
        {
            var r = Evaluate(rule, level);
            if (!r.IsDetermined || r.TimingUnknown)
            {
                Problems.Add($"{rule.Id}: Lv{level} で比べられない({string.Join("、", r.Reasons)})");
                break;
            }

            // 上回り始めた後に、再び下回ることがあれば「N体以上」と言えない。
            if (r.Pairs.SelectMany(p => new[] { p.PerGcd, p.PerTime, p.Positional, p.PerTimePositional }).OfType<ComboTable>()
                .Any(t => t.FirstHigher is { } first && t.Rows.Any(x => x.Targets > first && x.Outcome != ComparisonOutcome.Higher)))
            {
                Problems.Add($"{rule.Id}: Lv{level} で、上回った後に下回る対象数がある");
            }
        }

        // 状態の名前が説明文に一致しなければ、強化していない値で計算してしまう。習得できる最大のレベルでは、必ず一致するはず。
        foreach (var step in Steps(rule).Where(s => s.State != null || s.Bonus != null))
        {
            foreach (var id in step.Series)
            {
                var last = Enumerable.Range(1, Level).Last(l => ActionSeries.Select(potencies.Catalog, step.Series, ComparisonContext.ForLevel(rule.Job, l)).Action?.Id == id);
                var text = potencies.Get(id, rule.Job, last)!.EvaluatedDescription;
                var expected = step.State is { } state ? $"{state} Potency: " : $"while under the effect of {step.Bonus}.";
                if (!text.Contains(expected, StringComparison.Ordinal) && !FormBonusRegex().IsMatch(text))
                {
                    Problems.Add($"{rule.Id}: {name(id)} (Lv{last}) の説明文に「{expected}」がない");
                }
            }
        }

        foreach (var segment in rule.Single.Concat(rule.Area).SelectMany(r => r.Segments))
        {
            for (var i = 1; i < segment.Steps.Count; i++)
            {
                foreach (var id in segment.Steps[i].Series)
                {
                    var parent = comboParent(id);
                    var previous = segment.Steps[i - 1].Series;
                    var text = potencies.Get(id, rule.Job, Level)!.EvaluatedDescription;
                    if (parent != 0 && !previous.Contains(parent) && !previous.Any(p => text.Contains(potencies.Catalog.Find(p)!.EnglishName, StringComparison.Ordinal)))
                    {
                        Problems.Add($"{rule.Id}: {name(id)} は {name(previous[^1])} から続かない");
                    }
                }
            }
        }

        // 得られるものの行を、読み落としていないか。
        foreach (var id in Steps(rule).SelectMany(s => s.Series).Distinct())
        {
            var lines = Enumerable.Range(1, Level).SelectMany(l => potencies.Get(id, rule.Job, l)!.Lines).Select(l => l.Text).Distinct();
            foreach (var body in lines.Select(t => GainRegex().Match(t)).Where(m => m.Success).Select(m => m.Groups["body"].Value))
            {
                if (!Ignored.Any(i => body.Contains(i, StringComparison.Ordinal))
                    && !rules.Resources.Any(r => r.Patterns.Any(p => body.StartsWith(p.Split("{n}")[0], StringComparison.Ordinal)))
                    && !rules.Effects.Any(e => body.Contains(e.Name, StringComparison.Ordinal)))
                {
                    Problems.Add($"{rule.Id}: {name(id)} の「{body}」の扱いが決まっていない");
                }
            }
        }
    }

    /// <summary>表示に使う名称を、ゲームデータと照合する。</summary>
    private void CheckNames(SustainedReport.Resx loc)
    {
        foreach (var e in rules.Effects)
        {
            if (statusNames(e.StatusId) is var (ja, en) && (en != e.Name || ja != loc.Get($"Perf.Combo.Effect.{e.Id}")))
            {
                Problems.Add($"効果 {e.Id}: 名称がゲームデータと違う({ja} / {en})");
            }
        }

        foreach (var r in rules.Resources)
        {
            var users = rules.Rules.SelectMany(rule => Steps(rule).SelectMany(s => s.Series).Distinct().Select(id => (rule.Job, Id: id)))
                .Where(x => potencies.Get(x.Id, x.Job, Level)!.Lines.Any(l => r.Patterns.Any(p => l.Text.Contains(p.Split("{n}")[0], StringComparison.Ordinal)))).ToList();
            var label = loc.Get($"Perf.Combo.Resource.{r.Id}");
            if (users.Count == 0 || users.Any(x => !japaneseText(x.Id, x.Job, Level).Contains(label, StringComparison.Ordinal)))
            {
                Problems.Add($"リソース {r.Id}: 「{label}」が日本語の説明文にない({string.Join("、", users.Select(u => u.Id))})");
            }
        }
    }

    private static string Average(ComboRouteResult r) => $"{r.Total(1):0.##}/{r.GcdCount}={r.Total(1) / r.GcdCount:0.##}";

    private static string Numbers(ComboRouteResult r) => string.Join(" ＋ ", r.Segments.Select(s =>
        string.Join("→", s.Steps.Select(x => PotencyText.Of(x.Component))) + (s.Count > 1 ? $" ×{s.Count}" : string.Empty))) + $" = {Average(r)}";

    private static string Row(ComboTable t, int targets) => $"{t.Rows[targets - 1].AreaAverage:0.##} 対 {t.Rows[targets - 1].SingleAverage:0.##}";

    private static string Equal(ComboTable t) => t.EqualTargets.Count == 0 ? "なし" : $"{string.Join("、", t.EqualTargets)}体";

    private static string Higher(ComboTable t) => t.FirstHigher is { } n ? $"{n}体以上" : $"{t.Rows.Count}体まで上回らない";

    private static string Label(ComboKind kind) => kind switch
    {
        ComboKind.Basic => "基本コンボ",
        ComboKind.Extended => "使えるようになる技を含む",
        _ => "決まった順番の連続技",
    };

    [GeneratedRegex(@"^(?:Additional Effect|Combo Bonus): (?<body>.+)$")]
    private static partial Regex GainRegex();

    /// <summary>壊神脚は、壱の型の威力の行がなくなり、代わりにクリティカルの行を持つ。</summary>
    [GeneratedRegex("^Opo-opo Form Bonus: ", RegexOptions.Multiline)]
    private static partial Regex FormBonusRegex();
}
