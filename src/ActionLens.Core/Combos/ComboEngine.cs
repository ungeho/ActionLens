// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Combos;

/// <summary>
/// 単体と範囲のコンボを、1GCD あたりの平均威力で比べる。1手ずつの比較(<see cref="ComparisonEngine"/>)とは別の計算。
/// 最適なスキル回しは求めない。
/// </summary>
public sealed partial class ComboEngine(ComboRuleSet rules, PotencyRepository potencies, AreaResolver areas, SustainedResolver sustained)
{
    /// <summary>調べる対象数の上限。</summary>
    public const int MaximumTargets = ComparisonEngine.MaximumTargets;

    private readonly IReadOnlyList<(ComboResourceData Data, IReadOnlyList<Regex> Patterns)> resources =
        rules.Resources.Select(r => (r, (IReadOnlyList<Regex>)r.Patterns.Select(ToRegex).ToList())).ToList();

    private readonly IReadOnlyList<(ComboEffectData Data, Regex Pattern)> effects = rules.Effects
        .Select(e => (e, new Regex($@"(?:^Grants|chance of granting|chance of becoming) {Regex.Escape(e.Name)}(?=$|[,.])", RegexOptions.CultureInvariant)))
        .ToList();

    /// <summary>
    /// 表示中のアクションを手順に含む比較。一部の分岐にだけ含まれるアクションなら、その分岐だけを残す。
    /// </summary>
    public IReadOnlyList<ComboResult> Compare(uint displayedActionId, ComparisonContext context) => rules.Rules
        .Where(r => r.Job == context.ClassJobId && Mentions(r, displayedActionId))
        .Select(r => Evaluate(r, context))
        .Select(r => Narrow(r, displayedActionId))
        .OfType<ComboResult>()
        .ToList();

    public ComboRuleSet Rules => rules;

    /// <summary>ID でルールを探す。なければ null。</summary>
    public ComboRule? FindRule(string id) => rules.Rules.FirstOrDefault(r => r.Id == id);

    public ComboResult Evaluate(ComboRule rule, ComparisonContext context)
    {
        var reasons = new List<ReasonEntry>();
        if (context.Level < rule.MinLevel)
        {
            reasons.Add(new(ComparisonReason.NotLearnedAtLevel));
            return new(rule, context.Level, reasons, null, [], false);
        }

        var area = rule.Area.Where(r => IsActive(r, context)).Select(r => Resolve(r, context, reasons)).OfType<ComboRouteResult>().FirstOrDefault();
        var singles = rule.Single.Where(r => IsActive(r, context)).Select(r => Resolve(r, context, reasons)).OfType<ComboRouteResult>().ToList();
        if (reasons.Count > 0 || area == null || singles.Count == 0)
        {
            return new(rule, context.Level, reasons.Distinct().ToList(), null, [], false);
        }

        var pairs = singles.Select(s => Pair(s, area) is var p && rule.Gauge is { } gauge ? p with { Gauge = WithExtras(rule, ResolveGauge(gauge, p, area, context), p, area, context) } : p).ToList();
        return new(rule, context.Level, [], area, pairs, singles.Any(s => !HaveSamePace(s, area) && (s.TotalMs == null || area.TotalMs == null)));
    }

    /// <summary>
    /// 範囲の手順だけを求める。単体の手順は見ないので、範囲のコンボを相対威力の基準にするときに使う。
    /// ルールの最低レベルに満たなければ、理由は <see cref="ComparisonReason.NotLearnedAtLevel"/>。
    /// </summary>
    public (ComboRouteResult? Route, IReadOnlyList<ReasonEntry> Reasons) ResolveArea(ComboRule rule, ComparisonContext context)
    {
        if (context.Level < rule.MinLevel)
        {
            return (null, [new(ComparisonReason.NotLearnedAtLevel)]);
        }

        var reasons = new List<ReasonEntry>();
        var route = rule.Area.Where(r => IsActive(r, context)).Select(r => Resolve(r, context, reasons)).OfType<ComboRouteResult>().FirstOrDefault();
        return reasons.Count > 0 || route == null ? (null, reasons.Distinct().ToList()) : (route, []);
    }

    private static bool Mentions(ComboRule rule, uint id) => rule.AlsoShowOn.Contains(id)
        || rule.Single.Concat(rule.Area).SelectMany(r => r.Segments).SelectMany(s => s.Steps).Any(s => s.Series.Contains(id));

    private static bool IsActive(ComboRoute route, ComparisonContext context) => context.Level >= route.MinLevel && context.Level <= route.MaxLevel;

    private static ComboResult? Narrow(ComboResult result, uint id)
    {
        if (!result.IsDetermined || result.Rule.AlsoShowOn.Contains(id) || Uses(result.Area!, id))
        {
            return result;
        }

        // アップグレード前のアクションなど、現在のレベルで使わないものには出さない。
        var pairs = result.Pairs.Where(p => Uses(p.Single, id)).ToList();
        return pairs.Count > 0 ? result with { Pairs = pairs } : null;

        static bool Uses(ComboRouteResult route, uint id) => route.Steps.Any(s => s.ActionId == id);
    }

    private static ComboPair Pair(ComboRouteResult single, ComboRouteResult area)
    {
        var hasPositional = single.HasPositional || area.HasPositional;
        var timed = !HaveSamePace(single, area) && single.TotalMs != null && area.TotalMs != null;
        return new(
            single,
            Build(false, single.GcdCount, area.GcdCount),
            timed ? Build(false, single.TotalMs!.Value, area.TotalMs!.Value) : null,
            hasPositional ? Build(true, single.GcdCount, area.GcdCount) : null,
            hasPositional && timed ? Build(true, single.TotalMs!.Value, area.TotalMs!.Value) : null);

        ComboTable Build(bool positional, int singleDivisor, int areaDivisor) => new(Enumerable.Range(1, MaximumTargets)
            .Select(n => new ComboRow(n, single.Total(n, positional), singleDivisor, area.Total(n, positional), areaDivisor))
            .ToList());
    }

    /// <summary>GCD の平均間隔が同じか。同じなら、1GCD あたりと時間あたりの結論は必ず一致する。</summary>
    private static bool HaveSamePace(ComboRouteResult a, ComboRouteResult b)
    {
        // 間隔の分からない技があっても、同じ手順の並びなら長さは等しい。
        return a.TotalMs is { } x && b.TotalMs is { } y
            ? (long)x * b.GcdCount == (long)y * a.GcdCount
            : a.Steps.Select(Interval).Order().SequenceEqual(b.Steps.Select(Interval).Order());

        static int Interval(ComboStepResult s) => s.CurrentRecastMs ?? (s.Recast100ms * 100);
    }

    private ComboRouteResult? Resolve(ComboRoute route, ComparisonContext context, List<ReasonEntry> reasons)
    {
        var segments = new List<ComboSegmentResult>();
        foreach (var segment in route.Segments.Where(s => context.Level >= s.MinLevel))
        {
            var steps = new List<ComboStepResult>();
            foreach (var step in segment.Steps)
            {
                var (facts, problem) = ActionSeries.Select(potencies.Catalog, step.Series, context);
                if (facts == null)
                {
                    // まだ使えない段からは、コンボを続けられない。
                    if (problem!.Reason is ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked)
                    {
                        break;
                    }

                    reasons.Add(problem);
                    return null;
                }

                if (ResolveStep(step, facts, steps.Count > 0, context, reasons) is not { } resolved)
                {
                    return null;
                }

                steps.Add(resolved);
            }

            if (steps.Count > 0)
            {
                segments.Add(new(segment.Count, steps));
            }
        }

        if (segments.Count == 0)
        {
            reasons.Add(new(ComparisonReason.NotLearnedAtLevel));
            return null;
        }

        return Summarize(segments, context);
    }

    private ComboStepResult? ResolveStep(ComboStep step, ActionFacts facts, bool isContinuation, ComparisonContext context, List<ReasonEntry> reasons)
    {
        var profile = potencies.Get(facts.Id, context.ClassJobId, context.Level)!;
        var bonus = 0;
        foreach (var line in profile.Unsupported)
        {
            // 加算の条件を満たすかどうかが決まっている手だけ、加算を扱える。
            if (line.Reason != UnsupportedReason.AdditiveBonus || AdditiveBonusRegex().Match(line.Text) is not { Success: true } match || match.Groups["name"].Value != step.Bonus)
            {
                reasons.Add(new(ComparisonReason.UnsupportedEffect, facts.Id));
                return null;
            }

            bonus = int.Parse(match.Groups["value"].Value, CultureInfo.InvariantCulture);
        }

        var direct = profile.Components.Where(c => c is { Kind: PotencyKind.Damage, IsAdditional: false }).ToList();

        // 状態の記載は、その状態を得られるレベルになるまで説明文に現れない。
        var state = step.State == null ? null : direct.FirstOrDefault(c => c.Condition is { Kind: PotencyConditionKind.State } x && x.Text == step.State);
        var combo = isContinuation ? direct.FirstOrDefault(c => c.Condition?.Kind == PotencyConditionKind.Combo) : null;
        if ((state ?? combo ?? profile.FindPrimary(PotencyKind.Damage)) is not { } component)
        {
            reasons.Add(new(ComparisonReason.NoUniquePotency, facts.Id));
            return null;
        }

        // 多段攻撃への加算が1回ごとか合計かは、説明文から決まらないので計算しない。
        if (bonus > 0 && (component.Hits > 1 || component.HitsInTotal != null))
        {
            reasons.Add(new(ComparisonReason.UnsupportedEffect, facts.Id));
            return null;
        }

        var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
        if (component.Falloff == null && shape is AreaShape.Unknown or AreaShape.Special)
        {
            reasons.Add(new(ComparisonReason.UnknownArea, facts.Id));
            return null;
        }

        var positional = direct.Where(c => state != null
                ? c.Condition is { Kind: PotencyConditionKind.Positional } x && x.Text.EndsWith(" " + step.State, StringComparison.Ordinal)
                : combo != null ? c.Condition?.Kind == PotencyConditionKind.ComboPositional
                : c.Condition is { Kind: PotencyConditionKind.Positional } y && y.Text.StartsWith("from ", StringComparison.Ordinal))
            .FirstOrDefault();
        return new(
            facts.Id,
            component with { Value = component.Value + bonus },
            positional == null ? null : positional with { Value = positional.Value + bonus },
            state != null ? ComboValueSource.State : combo != null ? ComboValueSource.Combo : ComboValueSource.Unconditional,
            state != null ? step.State : bonus > 0 ? step.Bonus : null,
            bonus,
            component.Falloff != null || shape != AreaShape.SingleTarget,
            facts.GcdRecast100ms ?? facts.Recast100ms,
            facts.RecastIsGcd ? context.CurrentRecastMs(facts.Id) : null)
        {
            OwnRecast100ms = facts.OwnRecast100ms,
        };
    }

    private ComboRouteResult Summarize(List<ComboSegmentResult> segments, ComparisonContext context)
    {
        var steps = segments.SelectMany(s => s.Steps.Select(x => (Step: x, s.Count))).ToList();
        var all = segments.SelectMany(s => Enumerable.Repeat(s.Steps, s.Count)).SelectMany(s => s).ToList();

        // 一部の技だけ現在の値を読めた場合は、基礎値と混ぜない。
        var useCurrent = all.All(s => s.CurrentRecastMs != null);
        var isGcd = all.All(s => potencies.Catalog.Find(s.ActionId)!.ConsumesGcd);

        var gains = new Dictionary<string, (int Amount, bool IsKnown)>();
        var grants = new List<EffectGrant>();
        var dots = new List<ComboDamageOverTime>();
        var heals = new List<ComboHeal>();
        var criticals = new List<uint>();
        foreach (var (step, count) in steps)
        {
            var profile = potencies.Get(step.ActionId, context.ClassJobId, context.Level)!;
            foreach (var (id, amount) in FindResources(profile))
            {
                var (sum, known) = gains.GetValueOrDefault(id, (0, true));
                gains[id] = (sum + ((amount ?? 0) * count), known && amount != null);
            }

            if (grants.All(g => g.ActionId != step.ActionId))
            {
                grants.AddRange(FindEffects(profile));
            }

            if (profile.Lines.Any(l => GuaranteedCriticalRegex().IsMatch(l.Text)) && !criticals.Contains(step.ActionId))
            {
                criticals.Add(step.ActionId);
            }

            if (dots.All(d => d.ActionId != step.ActionId))
            {
                dots.AddRange(sustained.Resolve(profile).Sustained.Where(s => s.Component.Kind == PotencyKind.DamageOverTime)
                    .Select(s => new ComboDamageOverTime(step.ActionId, s.Component, s.BaseTotal)));
            }

            if (heals.All(h => h.ActionId != step.ActionId))
            {
                heals.AddRange(profile.Components.Where(c => c.Kind is PotencyKind.Heal or PotencyKind.Barrier).Select(c => new ComboHeal(step.ActionId, c)));
            }
        }

        return new(
            segments,
            all.Count,
            isGcd ? all.Sum(s => useCurrent ? s.CurrentRecastMs!.Value : s.Recast100ms * 100) : null,
            rules.Resources.Where(r => gains.ContainsKey(r.Id)).Select(r => new ResourceGain(r.Id, gains[r.Id].IsKnown ? gains[r.Id].Amount : null)).ToList(),
            grants, dots, heals, criticals);
    }

    /// <summary>説明文から、得られるリソースを読む。手順の中で使うので、コンボ成立時の行も対象にする。</summary>
    private IEnumerable<(string Id, int? Amount)> FindResources(PotencyProfile profile)
    {
        foreach (var body in profile.Lines.Select(l => GainRegex().Match(l.Text)).Where(m => m.Success).Select(m => m.Groups["body"].Value))
        {
            foreach (var (data, patterns) in resources)
            {
                if (patterns.Select(p => p.Match(body)).FirstOrDefault(m => m.Success) is { } match)
                {
                    yield return (data.Id, match.Groups["n"] is { Success: true } n ? int.Parse(n.Value, CultureInfo.InvariantCulture) : data.Amount);
                }
            }
        }
    }

    private IEnumerable<EffectGrant> FindEffects(PotencyProfile profile)
    {
        for (var i = 0; i < profile.Lines.Count; i++)
        {
            if (GainRegex().Match(profile.Lines[i].Text) is not { Success: true } match)
            {
                continue;
            }

            var body = match.Groups["body"].Value;
            foreach (var (data, pattern) in effects.Where(e => e.Pattern.IsMatch(body)))
            {
                // 効果時間は、効果の説明を1行はさむことがある。次の効果の行までを探す。
                var rest = profile.Lines.Skip(i + 1).Select(l => l.Text).TakeWhile(t => !GainRegex().IsMatch(t)).ToList();
                yield return new(
                    data.Id, data.Kind, profile.ActionId,
                    Number(rest.Select(t => DurationRegex().Match(t))), Number([ChanceRegex().Match(body)]), Number(rest.Select(t => ExtensionRegex().Match(t))),
                    match.Groups["combo"].Success);
            }
        }

        static int? Number(IEnumerable<Match> matches) =>
            matches.FirstOrDefault(m => m.Success) is { } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static Regex ToRegex(string pattern) =>
        new($"^{Regex.Escape(pattern).Replace(@"\{n}", @"(?<n>\d+)", StringComparison.Ordinal)}\\.?$", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^(?:Additional Effect|(?<combo>Combo Bonus)): (?<body>.+)$")]
    private static partial Regex GainRegex();

    [GeneratedRegex(@"^Duration: (\d+)s")]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"^(\d+)% chance")]
    private static partial Regex ChanceRegex();

    [GeneratedRegex(@"^Extends .+ to a maximum of (\d+)s")]
    private static partial Regex ExtensionRegex();

    [GeneratedRegex(@"Guarantees a critical|^Delivers a critical hit|as a critical")]
    private static partial Regex GuaranteedCriticalRegex();

    [GeneratedRegex(@"^Potencies are increased by (?<value>\d+) while under the effect of (?<name>.+?)\.$")]
    private static partial Regex AdditiveBonusRegex();
}
