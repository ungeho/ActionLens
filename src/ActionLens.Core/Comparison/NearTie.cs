// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Combos;

namespace ActionLens.Core.Comparison;

/// <summary>
/// 僅差の判定。2つの威力の差が、大きいほうの威力の <see cref="Threshold"/> 以下なら僅差とする(同威力は含めない)。
/// 表示の補足だけに使い、優劣の判定(上回る対象数、同威力の対象数)は変えない。基準は暫定値。
/// </summary>
public static class NearTie
{
    /// <summary>暫定の基準(2%)。</summary>
    public const decimal Threshold = 0.02m;

    /// <summary>僅差か。同じ値なら false(同威力として別に扱う)。</summary>
    public static bool IsNear(decimal a, decimal b)
    {
        if (a == b)
        {
            return false;
        }

        var larger = Math.Max(Math.Abs(a), Math.Abs(b));
        return larger > 0 && Math.Abs(a - b) <= larger * Threshold;
    }

    /// <summary>対象数 1〜<paramref name="maximum"/> のうち、僅差の対象数。</summary>
    public static IReadOnlyList<int> Targets(Func<int, (decimal Baseline, decimal Candidate)> at, int maximum = ComparisonEngine.MaximumTargets) =>
        Enumerable.Range(1, maximum).Where(n => at(n) is var (b, c) && IsNear(b, c)).ToList();

    /// <summary>1次式で比べた結果の、僅差の対象数。</summary>
    public static IReadOnlyList<int> Targets(TargetCountTrend trend) => Targets(n => (trend.Baseline.At(n), trend.Candidate.At(n)));

    /// <summary>コンボの比較(平均威力)の、僅差の対象数。</summary>
    public static IReadOnlyList<int> Targets(ComboTable table) =>
        table.Rows.Where(r => IsNear(r.SingleAverage, r.AreaAverage)).Select(r => r.Targets).ToList();
}
