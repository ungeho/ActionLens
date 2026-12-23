// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Potency;

/// <summary>集計の文書に書く、1回の使用の値。複数回攻撃は「1回分×回数」、合計とみなした値は「値(N回の合計)」。</summary>
internal static class PotencyText
{
    public static string Of(PotencyComponent c) =>
        c.Hits > 1 ? $"{c.Value}×{c.Hits}"
        : c.HitsInTotal is { } total ? $"{c.Value}({total}回の合計)"
        : c.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
