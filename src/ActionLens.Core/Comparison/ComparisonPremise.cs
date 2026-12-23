// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Comparison;

/// <summary>
/// 対象数ごとの比較の前提。比べる手順の性質(範囲か単体か)から決め、計算には使わない(表示の文言だけを選ぶ)。
/// </summary>
public enum ComparisonPremise
{
    /// <summary>どちらの側にも範囲の手順がない。値は対象数によらない。</summary>
    None,

    /// <summary>両側の手順がすべて範囲で、同じ数の敵(人)に命中する場合。</summary>
    SameTargets,

    /// <summary>範囲の手順と単体の手順が混ざる。範囲の手順はN体すべてに、単体の手順は1体に命中する場合。</summary>
    AreaHitsAll,
}

public static class ComparisonPremises
{
    /// <summary>手順ごとの「複数の対象に命中するか」から、比較の前提を決める。値を持たない手順は渡さない。</summary>
    public static ComparisonPremise Of(IEnumerable<bool> hitsMultipleTargets)
    {
        var hits = hitsMultipleTargets.ToList();
        return !hits.Contains(true) ? ComparisonPremise.None
            : hits.Contains(false) ? ComparisonPremise.AreaHitsAll
            : ComparisonPremise.SameTargets;
    }

    /// <summary>まとめて示す前提。すべて同じならその前提、違うものが混ざれば <see cref="ComparisonPremise.AreaHitsAll"/>(どの組にも当てはまる言い方)。</summary>
    public static ComparisonPremise Combine(IEnumerable<ComparisonPremise> premises)
    {
        var distinct = premises.Distinct().ToList();
        return distinct.Count == 1 ? distinct[0] : distinct.Count == 0 ? ComparisonPremise.None : ComparisonPremise.AreaHitsAll;
    }

    /// <summary>この比較の前提。値を持たない手順(リリーの消費など)は数えない。</summary>
    public static ComparisonPremise Premise(this ComparisonResult result) =>
        Of(result.Baseline.Concat(result.Candidate).Where(s => s.Component != null).Select(s => s.HitsMultipleTargets));
}
