// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Potency;

namespace ActionLens.Core.Comparison;

/// <summary>対象数 N の1次式 <c>Intercept + Slope × N</c>。威力の合計は、対象数について必ずこの形になる。</summary>
/// <param name="Intercept">主対象だけが多く受ける分(Σ回数 ×(主対象 − 追加対象))。</param>
/// <param name="Slope">対象が1つ増えるごとに増える分(Σ回数 × 追加対象)。</param>
public readonly record struct LinearTotal(decimal Intercept, decimal Slope)
{
    /// <summary>対象数 <paramref name="targets"/> のときの値。</summary>
    public decimal At(int targets) => Intercept + (Slope * targets);

    /// <summary>対象1体のときの値(主対象の値)。</summary>
    public decimal First => Intercept + Slope;

    /// <summary>1GCD あたりなどに換算する。</summary>
    public LinearTotal Divide(int divisor) => new(Intercept / divisor, Slope / divisor);

    public LinearTotal Scale(decimal factor) => new(Intercept * factor, Slope * factor);

    public static LinearTotal operator -(LinearTotal a, LinearTotal b) => new(a.Intercept - b.Intercept, a.Slope - b.Slope);

    public static LinearTotal operator +(LinearTotal a, LinearTotal b) => new(a.Intercept + b.Intercept, a.Slope + b.Slope);

    /// <summary>手順の合計を1次式にする。<see cref="PotencyCalculator.Total"/> と同じ値になる。</summary>
    public static LinearTotal Of(IEnumerable<ResolvedStep> steps, PotencyRounding rounding)
    {
        var (intercept, slope) = (0m, 0m);
        foreach (var s in steps.Where(s => s.Component != null))
        {
            var main = PotencyCalculator.MainTarget(s.Component!);
            var additional = s.HitsMultipleTargets ? PotencyCalculator.AdditionalTarget(s.Component!, rounding) : 0m;
            intercept += s.Count * (main - additional);
            slope += s.Count * additional;
        }

        return new(intercept, slope);
    }
}

/// <summary>対象数の範囲。<see cref="To"/> が null なら上限なし。</summary>
public sealed record TargetRange(int From, int? To)
{
    public bool Contains(int targets) => targets >= From && (To == null || targets <= To);
}

/// <summary>
/// 比べる側から見た、対象数ごとの優劣。差 D(N) = ΔIntercept + ΔSlope × N の符号から、整数の対象数(1以上)を決める。
/// 探索の上限は使わない。値は丸めずに比べる。
/// </summary>
public sealed record TargetCountTrend
{
    public TargetCountTrend(LinearTotal baseline, LinearTotal candidate)
    {
        Baseline = baseline;
        Candidate = candidate;
        var d = candidate - baseline;
        Difference = d;
        if (d.Slope == 0)
        {
            (Higher, Lower, EqualEverywhere) = d.Intercept > 0 ? (new TargetRange(1, null), null, false)
                : d.Intercept < 0 ? (null, new TargetRange(1, null), false)
                : ((TargetRange?)null, (TargetRange?)null, true);
            return;
        }

        // 差が 0 になる対象数(実数)。整数なら、その対象数で同じになる。
        var root = -d.Intercept / d.Slope;
        Crossover = root;
        var isInteger = d.Intercept % d.Slope == 0;
        if (isInteger && root >= 1 && root < int.MaxValue)
        {
            EqualAt = (int)root;
        }

        // root 以下で最大の整数(root が整数ならその値)。
        var floor = (int)Math.Min(decimal.Floor(Math.Max(root, 0)), int.MaxValue - 1);
        var before = isInteger ? floor - 1 : floor;   // root より小さい最大の整数
        var after = floor + 1;                          // root より大きい最小の整数
        var increasing = new TargetRange(Math.Max(after, 1), null);
        var decreasing = before >= 1 ? new TargetRange(1, before) : null;
        (Higher, Lower) = d.Slope > 0 ? (increasing, decreasing) : (decreasing, increasing);
    }

    /// <summary>基準側の合計。</summary>
    public LinearTotal Baseline { get; }

    /// <summary>比べる側の合計。</summary>
    public LinearTotal Candidate { get; }

    /// <summary>比べる側 − 基準側。</summary>
    public LinearTotal Difference { get; }

    /// <summary>比べる側が上回る対象数。なければ null。</summary>
    public TargetRange? Higher { get; }

    /// <summary>比べる側が下回る対象数。なければ null。</summary>
    public TargetRange? Lower { get; }

    /// <summary>同じになる整数の対象数。傾きが等しく常に同じ場合は <see cref="EqualEverywhere"/>。</summary>
    public int? EqualAt { get; }

    /// <summary>対象数によらず同じ。</summary>
    public bool EqualEverywhere { get; }

    /// <summary>差が 0 になる対象数(実数)。傾きが等しければ null。1未満のこともある。</summary>
    public decimal? Crossover { get; }

    /// <summary>比べる側が上回り始める対象数。<see cref="ComparisonTable.FirstHigher"/> と違い、16体を超えても求まる。上回らなければ null。</summary>
    public int? FirstHigher => Higher?.From;

    /// <summary>後から始まる側の範囲(優劣が入れ替わった後)。入れ替わらなければ null。</summary>
    public TargetRange? After => !Reverses ? null : Higher!.From > Lower!.From ? Higher : Lower;

    /// <summary>上回る対象数と下回る対象数の両方がある(優劣が入れ替わる)。</summary>
    public bool Reverses => Higher != null && Lower != null;

    public ComparisonOutcome OutcomeAt(int targets) => Difference.At(targets) switch
    {
        > 0 => ComparisonOutcome.Higher,
        < 0 => ComparisonOutcome.Lower,
        _ => ComparisonOutcome.Equal,
    };

    /// <summary>基準側から見た結果(上回ると下回るを入れ替える)。</summary>
    public TargetCountTrend Reverse() => new(Candidate, Baseline);
}
