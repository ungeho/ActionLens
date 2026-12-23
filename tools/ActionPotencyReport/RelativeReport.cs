// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Tooltip;

/// <summary>
/// 通常の範囲攻撃(または基本の範囲コンボの1GCDの平均)を 1.00 とした相対威力の、有効レベルごとの集計と、対象・対象外の一覧。結果が同じレベルはまとめる。
/// ゲームの現在値(リキャスト)は読まないので、時間はシートの値と説明文から求めた場合。
/// </summary>
internal sealed class RelativeReport(
    RelativeRuleSet rules, RelativePotencyEngine engine, ComboRuleSet combos, Func<uint, ActionFacts> facts, Func<uint, string> name, IReadOnlyDictionary<int, string> jobNames, string version)
{
    public List<string> Problems { get; } = [];

    public string Run(int maximumLevel, IReadOnlyList<(int Job, uint Id)> areaAttacks)
    {
        var md = new StringBuilder();
        void Line(string s = "") => md.Append(s).Append('\n');
        Line($"# 通常の範囲攻撃を1.00とした相対威力の集計({version})");
        Line();
        Line("`tools/ActionPotencyReport` が生成する。手で編集しない。同じ対象数で、範囲はすべての敵に命中する場合。");
        Line("ゲームから読む現在のリキャストは使わない(シートの値と説明文から求めた場合)。バフ、ゲージ、使用頻度、リソースは含めない。");
        Line("倍率は小数第2位で四捨五入。対象数で変わるものは 1体/3体/5体 と、対象が多いときに近づく値。");
        Line("基準がコンボのときは、1周の合計威力(減衰と複数回攻撃を含む)を GCD 数で割った平均を 1.00 とする。");
        Overview(Line, maximumLevel, areaAttacks);
        foreach (var rule in rules.Rules)
        {
            Line();
            Line($"## {rule.Id}({string.Join("・", rule.Jobs.Select(j => jobNames.GetValueOrDefault(j, j.ToString(CultureInfo.InvariantCulture))))})");
            Line();
            Line(rule.Baseline.Kind == RelativeBaselineKind.Combo
                ? $"- 基準: コンボ {rule.Baseline.Combo}(範囲の手順の技: {string.Join("、", RelativeRuleSet.BaselineActions(rule.Baseline, combos).Select(name))})"
                : $"- 基準: {string.Join(" → ", rule.Baseline.Series.Select(name))}");
            foreach (var line in Baselines(rule, maximumLevel))
            {
                Line($"  - {line}");
            }

            if (rules.States.FirstOrDefault(s => s.Id == rule.State) is { } state)
            {
                Line($"- 属性状態: {state.Text}。最大スタックでの補正: {string.Join("、", state.Levels.Select(l => $"Lv{l.Level}〜 {l.Stacks}スタック 火×{N(l.Fire)} 氷×{N(l.Ice)}{(l.HalvedCast is { } h ? $"({h} の詠唱は半分)" : string.Empty)}"))}");
                Line($"- 補正の出典: {state.Evidence}");
            }

            Line($"- 根拠: {rule.Evidence}");
            Line();
            Line("| 有効レベル | 技 | 基準 | 比べ方 | 時間 | 場合 | 倍率 | 制約 |");
            Line("|---|---|---|---|---|---|---|---|");
            foreach (var step in rule.Actions)
            {
                foreach (var id in step.Series.Where(id => step.After.Count == 0 && facts(id).EnglishDescription.Contains("Combo Action:", StringComparison.Ordinal)))
                {
                    Problems.Add($"相対威力 {rule.Id} {name(id)}: コンボの技なのに、直前に使う技(after)の指定がない");
                }

                var rows = new List<(int Level, string Text)>();
                for (var level = 1; level <= maximumLevel; level++)
                {
                    if (engine.Evaluate(rule, step, ComparisonContext.ForLevel(rule.Jobs[0], level)) is not { } r)
                    {
                        continue;
                    }

                    if (r.Reasons.Count > 0 && !r.Reasons.Contains(RelativeReason.NotArea))
                    {
                        Problems.Add($"相対威力 {rule.Id} {name(r.ActionId)} Lv{level}: {string.Join(", ", r.Reasons)}");
                    }

                    rows.Add((level, Row(r)));
                }

                foreach (var group in Groups(rows))
                {
                    Line($"| {group.From}〜{group.To} | {group.Text} |");
                }
            }
        }

        return md.ToString();
    }

    private string Row(RelativePotencyResult r)
    {
        if (r.Reasons.Count > 0)
        {
            return $"{Target(r)} | {BaselineName(r)} | — | — | — | 計算しない({string.Join(", ", r.Reasons)}) | — ";
        }

        var time = r.Basis switch
        {
            RelativeTimeBasis.Channel => $"{N(r.ActionSeconds!.Value)}秒 = 基準{N(r.BaselineUses)}回分",
            RelativeTimeBasis.OffGcd => "GCD外",
            RelativeTimeBasis.PerUseOnly => r.Constraints.Contains(RelativeConstraint.PreparationNotIncluded) ? "準備の時間は含まない" : "GCD間隔は未確定",
            RelativeTimeBasis.GcdIntervalCorrected => $"{N(r.ActionSeconds!.Value)}秒 対 {N(r.BaselineGcdSeconds!.Value)}秒({r.TimeSource})",
            _ => $"1GCD({r.TimeSource})",
        };
        if (r.OrderedActionId != 0)
        {
            time += $"<br>攻撃: {name(r.OrderedActionId)}";
        }

        foreach (var s in r.Scenarios.Where(s => s.Hits.Count > 0))
        {
            time += $"<br>内訳: {string.Join(" → ", s.Hits.Select(h => $"{name(h.ActionId)} {N(h.Main)}{(h.Additional == 0 ? "(単体)" : $"+{N(h.Additional)}(n−1)")}"))} = {N(s.DirectMain!.Value)}+{N(s.DirectAdditional!.Value)}(n−1)";
        }

        var scenarios = string.Join("<br>", r.Scenarios.Select(s => s.TickBasis is { } basis ? $"{s.Kind}({s.Ticks}回、{basis})" : s.Condition is { } c ? Condition(c) : s.Kind.ToString()));
        // スタック数で倍率が変わる技は、スタック数ごとに書く。同じ倍率はまとめる。
        var ratios = r.StackGroups.Count > 1
            ? string.Join("<br>", r.StackGroups.Select(g => $"{string.Join("・", g.Stacks)}スタック: {Ratios(g.Results[0], " / ")}"))
            : Ratios(r, "<br>");
        if (r.State is { } state)
        {
            time += $"<br>補正 ×{N(state.ActionFactor)} 対 ×{N(state.BaselineFactor)}、詠唱 {N(state.ActionCastSeconds)}秒 対 {N(state.BaselineCastSeconds)}秒";
        }

        return $"{Target(r)} | {BaselineName(r)} | {r.Basis} | {time} | {scenarios} | {ratios} | {string.Join(", ", r.Constraints)}";
    }

    private static string Ratios(RelativePotencyResult r, string separator) => string.Join(separator, r.Scenarios.Select(s => s.IsConstant
        ? RelativePotencyTooltipFormatter.Ratio(s.RatioAt(1))
        : $"1体 {RelativePotencyTooltipFormatter.Ratio(s.RatioAt(1))}、3体 {RelativePotencyTooltipFormatter.Ratio(s.RatioAt(3))}、5体 {RelativePotencyTooltipFormatter.Ratio(s.RatioAt(5))}、多数 {RelativePotencyTooltipFormatter.Ratio(s.Asymptote!.Value)}"));

    private string Target(RelativePotencyResult r) => r.After.Count == 0 ? name(r.ActionId) : $"{name(r.ActionId)}({string.Join("・", r.After.Select(name))}の後)";

    private string BaselineName(RelativePotencyResult r) => r.BaselineCombo is { } c ? $"{c.GcdCount}GCDの平均({N(r.BaselinePerUse.First)})" : name(r.BaselineActionId);

    private string Condition(RelativeScenarioCondition c) =>
        $"{c.Id}{(c.ActionId != 0 ? $"({name(c.ActionId)})" : c.Kind == ActionLens.Core.Potency.PotencyConditionKind.StackCount ? $"({c.Count})" : string.Empty)}";

    /// <summary>レベルごとの基準の構成と、主対象の威力。</summary>
    private IEnumerable<string> Baselines(RelativeRule rule, int maximumLevel)
    {
        var rows = new List<(int Level, string Text)>();
        for (var level = 1; level <= maximumLevel; level++)
        {
            if (engine.Baseline(rule, ComparisonContext.ForLevel(rule.Jobs[0], level)) is { } b)
            {
                rows.Add((level, b.Combo is { } c
                    ? $"{string.Join(" → ", c.Steps.Select(name))}: 1周 {N(c.Cycle.First)} ÷ {c.GcdCount}GCD = {N(b.PerGcd.First)}"
                    : $"{name(b.ActionId)}: {N(b.PerGcd.First)}"));
            }
        }

        return Groups(rows).Select(g => $"Lv{g.From}〜{g.To} {g.Text}");
    }

    /// <summary>ジョブごとの基準、比べる技、対象外の一覧。範囲攻撃の分類に漏れがあれば <see cref="Problems"/> に残す。</summary>
    private void Overview(Action<string> line, int maximumLevel, IReadOnlyList<(int Job, uint Id)> areaAttacks)
    {
        line(string.Empty);
        line("## 一覧");
        line(string.Empty);
        line($"| ジョブ | Lv{maximumLevel}の基準 | 1GCDの威力 | 比べる技 | 対象外 |");
        line("|---|---|---|---|---|");
        var jobs = rules.Rules.SelectMany(r => r.Jobs).Concat(rules.Exclusions.Select(x => x.Job)).Distinct().Order().ToList();
        foreach (var job in jobs)
        {
            var excluded = rules.Exclusions.Where(x => x.Job == job).ToList();
            foreach (var rule in rules.Rules.Where(r => r.Jobs.Contains(job)).DefaultIfEmpty())
            {
                var baseline = rule == null ? null : engine.Baseline(rule, ComparisonContext.ForLevel(job, maximumLevel));
                line($"| {jobNames.GetValueOrDefault(job, job.ToString(CultureInfo.InvariantCulture))}{(rule?.State is { } state ? $"({rules.States.First(s => s.Id == state).Text})" : string.Empty)} | "
                    + $"{(baseline == null ? "なし(未対応)" : baseline.Combo is { } c ? string.Join(" → ", c.Steps.Select(name)) : name(baseline.ActionId))} | "
                    + $"{(baseline == null ? "—" : N(baseline.PerGcd.First))} | {rule?.Actions.Count ?? 0}系列 | "
                    + $"{(excluded.Any(x => x.Actions.Count == 0) ? "すべて" : excluded.Sum(x => x.Actions.Count) is > 0 and var n ? $"{n}件" : "—")} |");
            }
        }

        line(string.Empty);
        line("## 対象外と理由");
        line(string.Empty);
        line("| ジョブ | 技 | 理由 |");
        line("|---|---|---|");
        foreach (var x in rules.Exclusions)
        {
            line($"| {jobNames.GetValueOrDefault(x.Job, x.Job.ToString(CultureInfo.InvariantCulture))} | "
                + $"{(x.Actions.Count == 0 ? "すべての範囲攻撃" : string.Join("、", x.Actions.Select(id => $"{name(id)}({id})")))} | {x.Reason} |");
        }

        line(string.Empty);
        line("## 自身ではなく、ペットや設置物が攻撃する技");
        line(string.Empty);
        line("倍率は説明文の威力の比で、能力値の計算の違い(補正)は反映していない。補正の概算は、使えるレベルの資料があるときだけ、資料ごとに表示する。平均しない。");
        line(string.Empty);
        line("| ID | ジョブ | 技 | 補正の概算 | 根拠 |");
        line("|---|---|---|---|---|");
        foreach (var pet in rules.Pets)
        {
            var targets = rules.Rules.SelectMany(r => r.Actions).Where(a => a.Pet == pet.Id).SelectMany(a => a.Series).Select(name);
            var estimates = pet.Estimates.Count == 0 ? "不明" : string.Join("<br>", pet.Estimates.Select(e => $"×{N(e.Factor)}(Lv{e.MinimumLevel}〜、パッチ{e.Patch}): {e.Source}"));
            line($"| {pet.Id} | {jobNames.GetValueOrDefault(pet.Job, string.Empty)} | {string.Join("、", targets)} | {estimates} | {pet.Evidence} |");
        }

        // 範囲攻撃は、基準、比べる技、対象外のどれかに入る。
        var missing = 0;
        foreach (var (job, id) in areaAttacks.Where(a => jobs.Contains(a.Job)))
        {
            var known = rules.Rules.Where(r => r.Jobs.Contains(job)).Any(r => RelativeRuleSet.BaselineActions(r.Baseline, combos).Contains(id) || r.Actions.Any(s => s.Series.Contains(id)))
                || rules.Exclusions.Any(x => x.Job == job && (x.Actions.Count == 0 || x.Actions.Contains(id)));
            if (!known)
            {
                missing++;
                Problems.Add($"相対威力: {jobNames.GetValueOrDefault(job, string.Empty)} の {name(id)}({id}) が、基準・比べる技・対象外のどれにも入っていない");
            }
        }

        line(string.Empty);
        line($"範囲ダメージのある技 {areaAttacks.Count(a => jobs.Contains(a.Job))}件を分類した。どこにも入っていない技は{missing}件。");
    }

    private static IEnumerable<(int From, int To, string Text)> Groups(List<(int Level, string Text)> rows)
    {
        for (var i = 0; i < rows.Count;)
        {
            var j = i;
            while (j + 1 < rows.Count && rows[j + 1].Text == rows[i].Text && rows[j + 1].Level == rows[j].Level + 1)
            {
                j++;
            }

            yield return (rows[i].Level, rows[j].Level, rows[i].Text);
            i = j + 1;
        }
    }

    private static string N(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
