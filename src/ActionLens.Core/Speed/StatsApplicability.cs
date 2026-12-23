// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Speed;

/// <summary>現在の能力値を、このアクションの計算に使ってよいかの判定。</summary>
public static class StatsApplicability
{
    /// <summary>判定の結果を能力値に付ける。以後の相当威力とHP換算は、どちらもこの結果に従う。</summary>
    /// <remarks>使えるジョブが分からないアクションは、無関係とは決めつけない。</remarks>
    public static CharacterStats Mark(ActionFacts facts, PotencyProfile profile, CharacterStats stats) => stats with
    {
        NotApplicable = profile.ClassJobId != stats.ClassJobId || facts.UsableJobs?.Contains(stats.ClassJobId) == false ? StatsMismatch.OtherJob
            : profile.Level != stats.Level || facts.RequiredLevel > stats.Level ? StatsMismatch.AboveLevel
            : null,
    };
}
