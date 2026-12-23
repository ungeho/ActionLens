// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Speed;

/// <summary>現在の速度を反映した、継続効果の相当威力・相当回復力を求める。</summary>
/// <remarks>
/// 説明文の威力、回数、合計(<see cref="PotencyTimeline"/>)は書き換えず、別の結果として返す。
/// HP回復量の推定は、同じ判定(<see cref="SpeedEvaluator"/>)の倍率を説明文の威力に自分で掛けるので、この結果を渡さない(二重に掛けない)。
/// </remarks>
public sealed class SpeedAdjuster(HealModelSet models)
{
    private readonly SpeedEvaluator evaluator = new(models);

    /// <param name="stats"><see cref="StatsApplicability.Mark"/> を通した能力値。読めなければ null で、補正を適用しない。</param>
    /// <returns><see cref="PotencyTimeline.Sustained"/> と同じ順。</returns>
    public IReadOnlyList<SpeedAdjustedEffect> Adjust(ActionFacts facts, PotencyTimeline timeline, CharacterStats? stats) =>
        [.. timeline.Sustained.Select(s => Adjust(facts, timeline, s, stats))];

    private SpeedAdjustedEffect Adjust(ActionFacts facts, PotencyTimeline timeline, SustainedEffect s, CharacterStats? stats)
    {
        SpeedResult? Evaluate(PartRole role) =>
            timeline.Parts.FirstOrDefault(p => p.Role == role && ReferenceEquals(p.Component, s.Component)) is { } part
                ? evaluator.Evaluate(facts.Id, facts.Kind, part, stats)
                : null;

        var result = Evaluate(PartRole.PeriodicTick)!;
        var placement = Evaluate(PartRole.InitialTick);
        var combined = timeline.Combined.Where(c => ReferenceEquals(c.Sustained, s)).ToList();
        var immediate = combined.Count == 0 ? null
            : evaluator.Evaluate(facts.Id, facts.Kind, timeline.Parts.First(p => ReferenceEquals(p.Component, combined[0].Immediate)), stats);
        if (result.Multiplier is not { } multiplier)
        {
            return new(s, result.Reference, null, null, placement, null, []) { Immediate = immediate, Candidates = result.Candidates };
        }

        // 設置時の tick に掛けると分かっていなければ、その分は元の値のままにする。
        var first = placement == null ? multiplier : placement.Multiplier ?? 1;
        var basis = placement?.Reference.Basis is { } b && b > result.Reference.Basis ? b : result.Reference.Basis!.Value;
        var each = s.DisplayedTicks(combined.Count > 0);
        var initialBase = each.Initial * (s.Ticks?.Value.Initial ?? 0);
        var initialGain = initialBase * (first - 1);
        return new(
            s, result.Reference, result.Speed, multiplier, placement, new(each.Initial * first, each.Periodic * multiplier),
            s.DisplayedTotal(combined.Count > 0) is not { } sustained ? []
            : combined.Count == 0 ? [new(null, Total(sustained))]
            : [.. combined.Select(c => new SpeedAdjustedTotal(c, Total(c.Total)))])
        {
            Immediate = immediate,
            Candidates = result.Candidates,
        };

        // 着弾を含む合計のうち、継続の分だけに倍率を掛ける。
        PotencyTotal Total(PotencyTotal t) => new(
            t.Minimum + initialGain + ((sustained.Minimum - initialBase) * (multiplier - 1)),
            t.Maximum + initialGain + ((sustained.Maximum - initialBase) * (multiplier - 1)),
            t.Basis > basis ? t.Basis : basis);
    }
}
