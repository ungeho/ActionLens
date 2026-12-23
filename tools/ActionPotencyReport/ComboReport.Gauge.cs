// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Combos;

/// <summary>ゲージを含めた比較の節。直接威力の比較(上の表)は変えない。</summary>
internal sealed partial class ComboReport
{
    private void WriteGauge(Action<string> line)
    {
        var gauged = rules.Rules.Where(r => r.Gauge != null).ToList();
        line(string.Empty);
        line("## ゲージを含めた比較");
        line(string.Empty);
        line("コンボで得たゲージを、繰り返し使える消費技ですべて使う場合の平均威力/GCD。消費技の GCD も1周に数える。"
            + "1周は「コンボ m 回 + 消費技 k 回」で、m と k は獲得量と消費量からちょうど使い切る最小の回数。消費技は、対象数ごとに威力の高いほうを両側で使う。"
            + "派生アビリティ(GCD を使わない)は、消費技の説明文がその発動条件の状態を付与し、リキャストが GCD 以下の場合だけ、消費技ごとに加える。"
            + "固有のリキャストを持つ消費技は含めない。消費技がアビリティ(忍気の消費技など)のルールでは、消費技は GCD の合間に使い、1周の GCD 数に数えない(威力だけを加える)。"
            + "条件付きの比較で、最適なスキル回しの判定ではない。値はすべて、その有効レベルの説明文とシートから計算した。");
        foreach (var rule in gauged)
        {
            var r = Evaluate(rule, Level);
            line(string.Empty);
            line($"### `{rule.Id}`({jobNames[rule.Job]}、有効レベル{Level})");
            line(string.Empty);
            if (r.Pairs is not [{ Gauge: { IsDetermined: true } g }])
            {
                Problems.Add($"{rule.Id}: Lv{Level} でゲージを含めた比較を計算できない");
                continue;
            }

            line($"- 獲得: 単体 {g.SingleGain}、範囲 {g.AreaGain}。消費 {g.Cost}。1周: 単体 コンボ{g.SingleCombos}回＋消費技{g.SingleSpenders}回、範囲 コンボ{g.AreaCombos}回＋消費技{g.AreaSpenders}回"
                + (g.SpenderKind == GaugeSpenderKind.Ability ? "(消費技はアビリティなので GCD に数えない)" : string.Empty));
            line("- 消費技: " + string.Join("、", g.Spenders.Select(s => $"{name(s.ActionId)} {PotencyText.Of(s.Component)}{(s.HitsMultipleTargets ? "(範囲)" : "(単体)")}"
                + (s.FollowUpId is { } f ? $" + {name(f)} {PotencyText.Of(s.FollowUp!)}{(s.FollowUpHitsMultipleTargets ? "(範囲)" : "(単体)")}" : string.Empty))));
            if (g.Excluded.Count > 0)
            {
                line("- 含めない技: " + string.Join("、", g.Excluded.Select(e => $"{name(e.ActionId)}({e.Reason})")));
            }

            line(string.Empty);
            line("| 対象数 | 単体の側 | 範囲の側 | 消費技 |");
            line("|---|---|---|---|");
            foreach (var row in g.Table!.Rows.Take(6))
            {
                line($"| {row.Targets} | {row.SingleAverage:0.##} | {row.AreaAverage:0.##} | {name(g.SpenderAt[row.Targets - 1])} |");
            }

            if (g.NearTieTargets != null)
            {
                line(string.Empty);
                line($"- 僅差(差が大きいほうの2%以下。優劣の判定は変えない): {NearTieList(g.NearTieTargets)}");
            }

            foreach (var x in g.Extras)
            {
                line(string.Empty);
                line($"条件付きの追加攻撃: {name(x.ActionId)} {PotencyText.Of(x.Component)}{(x.HitsMultipleTargets ? "(範囲。範囲内のすべての敵に命中する前提)" : "(単体)")}、"
                    + $"{name(x.RequiresActionId)} の効果中だけ。発生はコンボ1回あたり 単体 {x.SingleUses}回、範囲 {x.AreaUses}回。{name(x.RequiresActionId)} 自体の継続ダメージは、どちらのコンボでも同じなので含めない。"
                    + $"結論: {Higher(x.Table)}(追加攻撃なしは {Higher(g.Table)})" + (x.NearTieTargets != null ? $"、僅差: {NearTieList(x.NearTieTargets)}" : string.Empty));
                line(string.Empty);
                line("| 対象数 | 単体の側 | 範囲の側 |");
                line("|---|---|---|");
                foreach (var row in x.Table.Rows.Take(6))
                {
                    line($"| {row.Targets} | {row.SingleAverage:0.##} | {row.AreaAverage:0.##} |");
                }
            }
        }

        line(string.Empty);
        line("### ゲージを含めた比較のレベルごとの変化");
        line(string.Empty);
        line("| ルール | 有効レベル | 消費技(派生) | 1周 | 直接威力 | ゲージ込み |");
        line("|---|---|---|---|---|---|");
        foreach (var rule in gauged)
        {
            string? last = null;
            var start = 0;
            for (var level = 1; level <= Level + 1; level++)
            {
                string? text = null;
                if (level <= Level && Evaluate(rule, level) is { IsDetermined: true } r && r.Pairs is [{ Gauge: { } g } pair])
                {
                    text = g.IsDetermined
                        ? $"{string.Join("、", g.Spenders.Select(s => $"{name(s.ActionId)} {PotencyText.Of(s.Component)}" + (s.FollowUpId is { } f ? $"({name(f)} {PotencyText.Of(s.FollowUp!)})" : string.Empty)))} | "
                            + $"単体 {g.SingleCombos}+{g.SingleSpenders}、範囲 {g.AreaCombos}+{g.AreaSpenders}{(g.SpenderKind == GaugeSpenderKind.Ability ? "(アビリティ)" : string.Empty)} | {Higher(pair.PerGcd)} | {Higher(g.Table!)}"
                        : $"— | — | {Higher(pair.PerGcd)} | 計算しない({string.Join("、", g.Reasons)})";
                }

                if (text == last)
                {
                    continue;
                }

                if (last != null)
                {
                    line($"| `{rule.Id}` | {start}〜{level - 1} | {last} |");
                }

                (last, start) = (text, level);
            }
        }

        // 条件付きの追加攻撃を含めた比較。追加攻撃のない比較(上の表)は変えない。
        var withExtras = gauged.Where(r => r.Extras.Count > 0).ToList();
        if (withExtras.Count == 0)
        {
            return;
        }

        line(string.Empty);
        line("### 条件付きの追加攻撃を含めた比較のレベルごとの変化");
        line(string.Empty);
        line("| ルール | 有効レベル | 追加攻撃(前提) | 追加攻撃なし | 追加攻撃あり | 僅差(なし/あり) |");
        line("|---|---|---|---|---|---|");
        foreach (var rule in withExtras)
        {
            string? last = null;
            var start = 0;
            for (var level = 1; level <= Level + 1; level++)
            {
                string? text = null;
                if (level <= Level && Evaluate(rule, level) is { IsDetermined: true } r && r.Pairs is [{ Gauge: { IsDetermined: true } g }])
                {
                    text = g.ExtraUnresolved ? "計算しない(ExtraUnresolved) | — | — | —"
                        : g.Extras.Count == 0 ? $"なし(未習得) | {Higher(g.Table!)} | — | {NearTieList(g.NearTieTargets)}/—"
                        : string.Join("、", g.Extras.Select(x => $"{name(x.ActionId)} {PotencyText.Of(x.Component)}({name(x.RequiresActionId)})"))
                            + $" | {Higher(g.Table!)} | {string.Join("、", g.Extras.Select(x => Higher(x.Table)))} | {NearTieList(g.NearTieTargets)}/{string.Join("、", g.Extras.Select(x => NearTieList(x.NearTieTargets)))}";
                }

                if (text == last)
                {
                    continue;
                }

                if (last != null)
                {
                    line($"| `{rule.Id}` | {start}〜{level - 1} | {last} |");
                }

                (last, start) = (text, level);
            }
        }
    }

    private static string NearTieList(IReadOnlyList<int>? targets) => targets is not { Count: > 0 } ? "なし" : string.Join("・", targets) + "体";
}
