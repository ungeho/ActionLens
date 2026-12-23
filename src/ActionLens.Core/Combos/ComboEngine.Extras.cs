// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Combos;

/// <summary>
/// 条件付きの追加攻撃(土遁の術の効果中の幻影野槌など)を含めた、ゲージ込みの比較。追加攻撃のない比較は変えず、別の結果として持つ。
/// 前提のアクション自体の威力(土遁の術の継続ダメージ)は、どちらのコンボを選んでも同じなので含めない。
/// </summary>
public sealed partial class ComboEngine
{
    private ComboGaugeResult WithExtras(ComboRule rule, ComboGaugeResult gauge, ComboPair pair, ComboRouteResult area, ComparisonContext context)
    {
        if (rule.NearTie && gauge.Table is { } table)
        {
            gauge = gauge with { NearTieTargets = NearTie.Targets(table) };
        }

        if (!gauge.IsDetermined || rule.Extras.Count == 0)
        {
            return gauge;
        }

        var extras = new List<ComboGaugeExtra>();
        foreach (var extra in rule.Extras)
        {
            var (facts, problem) = ActionSeries.Select(potencies.Catalog, extra.Series, context);
            if (facts == null && problem is { Reason: ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked })
            {
                continue;
            }

            if (ActionSeries.Select(potencies.Catalog, [extra.Requires], context).Action == null)
            {
                continue;
            }

            // 追加攻撃の威力は「発生したとき」の条件付き(Triggered)なので、条件を問わず1つに決まる威力を使う。
            var profile = facts == null ? null : potencies.Get(facts.Id, context.ClassJobId, context.Level);
            var component = profile is { Status: PotencyStatus.Parsed }
                && profile.Components.Where(c => c is { Kind: PotencyKind.Damage, IsAdditional: false }).ToList() is [var single]
                ? single
                : null;
            var shape = facts == null ? AreaShape.Unknown : areas.Resolve(facts.Area, context.Level).Primary.Shape;
            if (facts == null || component == null || (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special))
            {
                // 読めない部分を除いた不完全な結果にはしない。追加攻撃のない比較は残す。
                return gauge with { ExtraUnresolved = true };
            }

            // どの技で発生するかは、追加攻撃の説明文の英語名で決める。前提のアクションの名前(「while Doton is active」)は数えない。
            var text = profile!.EvaluatedDescription;
            int Uses(ComboRouteResult route) => route.Steps.Count(s => s.ActionId != extra.Requires
                && potencies.Catalog.Find(s.ActionId)?.EnglishName is { } name && Regex.IsMatch(text, $@"\b{Regex.Escape(name)}\b"));
            var (usesS, usesA) = (Uses(pair.Single), Uses(area));
            if (usesS == 0 && usesA == 0)
            {
                continue;
            }

            var multiple = component.Falloff != null || shape != AreaShape.SingleTarget;
            var rows = gauge.Table!.Rows.Select(r =>
            {
                var hit = PotencyCalculator.Total(component, r.Targets, multiple);
                return r with
                {
                    SingleTotal = r.SingleTotal + (gauge.SingleCombos * usesS * hit),
                    AreaTotal = r.AreaTotal + (gauge.AreaCombos * usesA * hit),
                };
            }).ToList();
            var withExtra = new ComboTable(rows);
            extras.Add(new(facts.Id, extra.Requires, component, multiple, usesS, usesA, withExtra)
            {
                NearTieTargets = rule.NearTie ? NearTie.Targets(withExtra) : null,
            });
        }

        return gauge with { Extras = extras };
    }
}
