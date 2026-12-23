// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Combos;

/// <summary>
/// ゲージを含めた比較。コンボで得たゲージをすべて消費技で使う前提で、消費技の GCD も数えた1GCDあたりの平均威力を比べる。
/// 消費技がアビリティ(<see cref="GaugeSpenderKind.Ability"/>)なら、GCD の合間に使うので GCD は増やさず、威力だけを加える。
/// 消費技は対象数ごとに威力の高いほうを両側で使う(ゲージはどちらのコンボで得ても同じに使える)。最適なスキル回しは求めない。
/// </summary>
public sealed partial class ComboEngine
{
    /// <summary>派生アビリティを含めるリキャストの上限(GCD の基礎の間隔)。これより長いものは、消費技ごとに使えるとは限らない。</summary>
    private const int MaximumFollowUpRecast100ms = 25;

    private ComboGaugeResult ResolveGauge(ComboGaugeSpec spec, ComboPair pair, ComboRouteResult area, ComparisonContext context)
    {
        var fail = (GaugeReason reason) => ComboGaugeResult.Fail(spec.Resource, reason);
        if (rules.Resources.All(r => r.Id != spec.Resource))
        {
            return fail(GaugeReason.ResourceUnknown);
        }

        if (pair.PerTime != null)
        {
            return fail(GaugeReason.PaceDiffers);
        }

        var (single, areaGain) = (pair.Single.Resources.FirstOrDefault(r => r.Id == spec.Resource), area.Resources.FirstOrDefault(r => r.Id == spec.Resource));
        if (single is { Amount: null } || areaGain is { Amount: null })
        {
            return fail(GaugeReason.GainUnknown);
        }

        var (gainS, gainA) = (single?.Amount ?? 0, areaGain?.Amount ?? 0);
        if (gainS <= 0 && gainA <= 0)
        {
            return fail(GaugeReason.NoGain);
        }

        var excluded = new List<GaugeExcluded>();
        var abilities = spec.SpenderKind == GaugeSpenderKind.Ability;
        var paces = pair.Single.Steps.Concat(area.Steps).Select(s => s.Recast100ms).Distinct().ToList();
        var followUps = ResolveFollowUps(spec, context, excluded);
        var costRegex = new Regex($"^{Regex.Escape(spec.CostPattern).Replace(@"\{n}", @"(?<n>\d+)", StringComparison.Ordinal)}$", RegexOptions.CultureInvariant);
        var spenders = new List<GaugeSpender>();
        foreach (var step in spec.Spenders)
        {
            if (Find(step, context, excluded) is not { } facts)
            {
                continue;
            }

            var profile = potencies.Get(facts.Id, context.ClassJobId, context.Level)!;
            var cost = profile.Lines.Select(l => costRegex.Match(l.Text)).FirstOrDefault(m => m.Success);
            var component = profile.Status == PotencyStatus.Parsed ? profile.FindPrimary(PotencyKind.Damage) : null;
            var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
            if (abilities && facts.ConsumesGcd)
            {
                excluded.Add(new(facts.Id, GaugeExclusion.GlobalCooldown));
            }
            else if (abilities && facts.Recast100ms > MaximumFollowUpRecast100ms)
            {
                // GCD より長いリキャストがあると、ゲージがあっても GCD ごとには使えない。
                excluded.Add(new(facts.Id, GaugeExclusion.OwnRecast));
            }
            else if (abilities)
            {
                if (cost == null || component == null || (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special))
                {
                    excluded.Add(new(facts.Id, GaugeExclusion.Unresolved));
                }
                else
                {
                    spenders.Add(new(
                        facts.Id, int.Parse(cost.Groups["n"].Value, CultureInfo.InvariantCulture), component, component.Falloff != null || shape != AreaShape.SingleTarget,
                        null, null, false));
                }
            }
            else if (!facts.ConsumesGcd)
            {
                excluded.Add(new(facts.Id, GaugeExclusion.NotGlobalCooldown));
            }
            else if (facts.OwnRecast100ms != null)
            {
                excluded.Add(new(facts.Id, GaugeExclusion.OwnRecast));
            }
            else if (paces is not [var pace] || facts.GcdRecast100ms != pace)
            {
                excluded.Add(new(facts.Id, GaugeExclusion.DifferentGcd));
            }
            else if (cost == null || component == null || (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special))
            {
                excluded.Add(new(facts.Id, GaugeExclusion.Unresolved));
            }
            else
            {
                // 派生アビリティは、消費技の説明文がその発動条件の状態を付与する場合だけ(レベルで付与の記載が変わる)。
                var follow = followUps.Where(f => profile.Lines.Any(l => l.Text.Contains("Grants " + f.Status, StringComparison.Ordinal)))
                    .Select(f => ((uint Id, PotencyComponent Component, bool HitsMultipleTargets)?)(f.Id, f.Component, f.HitsMultipleTargets)).FirstOrDefault();
                spenders.Add(new(
                    facts.Id, int.Parse(cost.Groups["n"].Value, CultureInfo.InvariantCulture), component, component.Falloff != null || shape != AreaShape.SingleTarget,
                    follow?.Id, follow?.Component, follow?.HitsMultipleTargets ?? false));
            }
        }

        // 意図して除いた技(固有のリキャストなど)は残りで比べるが、解析できない技があれば、残りの技だけの不完全な結果にしない。
        if (excluded.Any(e => e.Reason == GaugeExclusion.Unresolved))
        {
            return ComboGaugeResult.Fail(spec.Resource, GaugeReason.Unresolved, excluded);
        }

        if (spenders.Count == 0)
        {
            return ComboGaugeResult.Fail(spec.Resource, GaugeReason.NoSpender, excluded);
        }

        if (spenders.Select(s => s.Cost).Distinct().Count() > 1)
        {
            return ComboGaugeResult.Fail(spec.Resource, GaugeReason.CostsDiffer, excluded);
        }

        var cost1 = spenders[0].Cost;
        var (combosS, usesS) = Cycle(gainS, cost1);
        var (combosA, usesA) = Cycle(gainA, cost1);

        // アビリティの消費技は GCD を増やさない。
        var gcdPerUse = abilities ? 0 : 1;
        var rows = new List<ComboRow>();
        var at = new List<uint>();
        foreach (var n in Enumerable.Range(1, MaximumTargets))
        {
            // 同じ威力なら、ルールに先に書いた消費技を使う。
            var best = spenders.Aggregate((a, b) => b.Total(n) > a.Total(n) ? b : a);
            at.Add(best.ActionId);
            rows.Add(new(
                n,
                (combosS * pair.Single.Total(n)) + (usesS * best.Total(n)), (combosS * pair.Single.GcdCount) + (usesS * gcdPerUse),
                (combosA * area.Total(n)) + (usesA * best.Total(n)), (combosA * area.GcdCount) + (usesA * gcdPerUse)));
        }

        return new(spec.Resource, [], cost1, gainS, gainA, combosS, usesS, combosA, usesA, spenders, excluded, new ComboTable(rows), at)
        {
            SpenderKind = spec.SpenderKind,
        };

        // 得た量をちょうど使い切る、最小の「コンボの回数」と「消費技の回数」。得られなければ消費技は使わない。
        static (int Combos, int Uses) Cycle(int gain, int cost)
        {
            if (gain <= 0)
            {
                return (1, 0);
            }

            var g = Gcd(gain, cost);
            return (cost / g, gain / g);
        }

        static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
    }

    private List<(uint Id, string Status, PotencyComponent Component, bool HitsMultipleTargets)> ResolveFollowUps(ComboGaugeSpec spec, ComparisonContext context, List<GaugeExcluded> excluded)
    {
        var result = new List<(uint, string, PotencyComponent, bool)>();
        foreach (var step in spec.FollowUps)
        {
            if (Find(step, context, excluded) is not { } facts)
            {
                continue;
            }

            var profile = potencies.Get(facts.Id, context.ClassJobId, context.Level)!;
            var status = profile.Lines.Select(l => FollowUpConditionRegex().Match(l.Text)).FirstOrDefault(m => m.Success)?.Groups["status"].Value;
            var component = profile.Status == PotencyStatus.Parsed ? profile.FindPrimary(PotencyKind.Damage) : null;
            var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
            if (facts.ConsumesGcd || facts.Recast100ms > MaximumFollowUpRecast100ms)
            {
                excluded.Add(new(facts.Id, GaugeExclusion.FollowUpRecast));
            }
            else if (status == null || component == null || (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special))
            {
                excluded.Add(new(facts.Id, GaugeExclusion.Unresolved));
            }
            else
            {
                result.Add((facts.Id, status, component, component.Falloff != null || shape != AreaShape.SingleTarget));
            }
        }

        return result;
    }

    /// <summary>このレベルで使う技。まだ習得していなければ黙って除き、データにない技は理由を残して除く。</summary>
    private ActionFacts? Find(ComboStep step, ComparisonContext context, List<GaugeExcluded> excluded)
    {
        var (facts, problem) = ActionSeries.Select(potencies.Catalog, step.Series, context);
        if (problem is { Reason: ComparisonReason.ActionNotFound } p)
        {
            excluded.Add(new(p.Detail, GaugeExclusion.Unresolved));
        }

        return facts;
    }

    [GeneratedRegex(@"^Can only be executed when (?<status>.+?)\.$")]
    private static partial Regex FollowUpConditionRegex();
}
