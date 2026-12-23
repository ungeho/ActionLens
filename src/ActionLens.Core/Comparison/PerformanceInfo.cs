// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Combos;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Comparison;

/// <summary>Tooltip と診断に渡す、アクション1件の性能解析の結果。</summary>
/// <param name="HasUnlockCondition">レベルのほかに習得条件(ジョブクエスト等)があるか。</param>
/// <param name="Timeline">着弾と継続効果の威力・回復力。比較の計算には使わない。</param>
/// <param name="Healing">HP回復量とバリア量の推定。回復・バリアのないアクションでは null。</param>
/// <param name="IsUnlocked">習得条件を満たしたか。習得条件がない場合と、判定できない場合は null。</param>
public sealed record PerformanceInfo(
    PotencyProfile Profile,
    bool HasUnlockCondition,
    bool? IsUnlocked,
    IReadOnlyList<ComparisonResult> Comparisons,
    PotencyTimeline Timeline,
    HealEstimate? Healing)
{
    /// <summary>コンボどうしの比較。<see cref="Comparisons"/>(1手ずつの比較)とは別の計算。</summary>
    public IReadOnlyList<ComboResult> Combos { get; init; } = [];

    /// <summary>通常の範囲攻撃を 1.00 とした相対威力。対象のルールがなければ空。</summary>
    public IReadOnlyList<RelativePotencyResult> Relative { get; init; } = [];
}

public sealed class PerformanceAnalyzer(
    PotencyRepository potencies, ComparisonEngine engine, SustainedResolver sustained, HealEstimator healing,
    ComboEngine? combos = null, RelativePotencyEngine? relative = null)
{
    /// <summary>アクションがゲームデータになければ null。</summary>
    /// <param name="stats">現在の能力値。読めなければ null で、HPの推定だけが「未対応」になる。</param>
    public PerformanceInfo? Analyze(uint actionId, ComparisonContext context, CharacterStats? stats = null)
    {
        if (potencies.Catalog.Find(actionId) is not { } facts || potencies.Get(actionId, context.ClassJobId, context.Level) is not { } profile)
        {
            return null;
        }

        var timeline = sustained.Resolve(profile);
        return new(
            profile, facts.UnlockLink != 0, GetUnlockState(facts, context), engine.Compare(actionId, context), timeline,
            healing.Estimate(profile, timeline, stats))
        {
            Combos = combos?.Compare(actionId, context) ?? [],
            Relative = relative?.Compare(actionId, context) ?? [],
        };
    }

    /// <remarks>
    /// Dalamud の IsActionUnlocked は、UnlockLink が 0 だと常に false を返す。
    /// 未習得と取り違えないよう、習得条件がないときは問い合わせない。
    /// </remarks>
    private static bool? GetUnlockState(ActionFacts facts, ComparisonContext context) =>
        facts.UnlockLink != 0 ? context.IsUnlocked(facts.Id) : null;
}
