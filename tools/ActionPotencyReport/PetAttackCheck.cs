// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Comparison;
using ActionLens.Core.Text;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;

/// <summary>
/// 別の存在が実行する攻撃のデータを、実際に攻撃する内部の技(名前、CastType)と、元の技の説明文に照合する。違いがあれば問題として返す。
/// 攻撃の順番と回数はシートにないので、確かめられない。
/// </summary>
internal static class PetAttackCheck
{
    public static IEnumerable<string> Run(RelativeRuleSet rules, GameData game, Func<uint, ActionFacts> facts)
    {
        var actions = game.GetExcelSheet<Lumina.Excel.Sheets.Action>(Language.English)!;
        foreach (var rule in rules.Rules)
        {
            foreach (var target in rule.Actions.Where(a => a.Orders.Count > 0 || a.Sequence != null))
            {
                var used = target.Orders.Concat(target.Sequence?.Levels.SelectMany(l => l.Attacks) ?? []).Distinct().ToList();
                var descriptions = target.Series
                    .SelectMany(id => Enumerable.Range(1, 100).Select(level => DescriptionMacroEvaluator.Evaluate(facts(id).EnglishDescription, rule.Jobs[0], level).Text)).Distinct().ToList();
                foreach (var attack in used)
                {
                    var label = $"{rule.Id}: 技 {target.Series[0]} の攻撃 {attack.Action}";
                    var row = actions.GetRow(attack.Action);
                    if (target.Orders.Count > 0 && row.Name.ExtractText() != attack.Text)
                    {
                        yield return $"{label} の名前が、見出し {attack.Text} と一致しない";
                    }

                    if (row.CastType != 1 != attack.Area)
                    {
                        yield return $"{label} の単体・範囲が、CastType {row.CastType} と一致しない";
                    }

                    if (!descriptions.Any(d => Regex.IsMatch(d, $@"\b{Regex.Escape(attack.Text)} (Effect|Potency):")))
                    {
                        yield return $"{label} の見出し {attack.Text} が、どのレベルの説明文にもない";
                    }
                }
            }
        }

        // 条件の名前に使う内部の技が、説明文の技の名前と一致するか(アーサリースターの2つの爆発)。
        foreach (var condition in rules.Conditions.Where(c => c.Id is "starEarly" or "starGrown"))
        {
            var name = actions.GetRow(condition.Action).Name.ExtractText();
            if (condition.Texts.Any(t => !t.Contains($"a {name}", StringComparison.Ordinal)))
            {
                yield return $"条件 {condition.Id}: 技 {name} が、説明文にない";
            }
        }
    }
}
