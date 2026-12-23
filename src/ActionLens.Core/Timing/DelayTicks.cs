// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Timing;

/// <summary>ACT のログから集めた遅延の、そろい方。</summary>
public enum DelayStatus
{
    /// <summary>EffectResult を観測できず、適用の時刻が分からない。遅延がないという意味ではない。</summary>
    NotObserved,

    /// <summary>件数が足りない。</summary>
    TooFew,

    /// <summary>すべて同じ周期の数。固定値として採用する最初の候補。</summary>
    Constant,

    /// <summary>隣り合う2つの周期に分かれる。遅延が周期の境目に近いとみられる。</summary>
    TwoAdjacent,

    /// <summary>それ以外。1つの値で表せない。</summary>
    Varied,
}

/// <summary>サーバーの周期の数で表した着弾遅延。</summary>
public static class DelayTicks
{
    /// <summary>
    /// サーバーが送信する周期とみなす値(ms)。ゲームの仕様として確認したものではなく、ACT のログの遅延に最も合う値(2026.11.25)。
    /// ACT の時刻はこの刻みなので、ばらつきの小ささは測定の精度を意味しない。
    /// </summary>
    public const double PeriodMs = 44.4;

    /// <summary>値を採用するのに必要な件数。</summary>
    public const int MinimumCount = 10;

    public static int Of(double delayMs) => (int)Math.Round(delayMs / PeriodMs, MidpointRounding.AwayFromZero);

    public static DelayStatus Classify(IReadOnlyCollection<int> ticks) =>
        ticks.Count == 0 ? DelayStatus.NotObserved
        : ticks.Count < MinimumCount ? DelayStatus.TooFew
        : (ticks.Max() - ticks.Min()) switch
        {
            0 => DelayStatus.Constant,
            1 => DelayStatus.TwoAdjacent,
            _ => DelayStatus.Varied,
        };
}
