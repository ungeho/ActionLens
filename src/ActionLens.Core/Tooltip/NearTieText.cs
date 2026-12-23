// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;

namespace ActionLens.Core.Tooltip;

/// <summary>
/// 僅差(<see cref="Comparison.NearTie"/>)の対象数の表示。「(3体では僅差)」。同威力や上回る対象数とは別に、結論の後ろに添える。
/// どの比較でも同じ言い方にするため、表示の側はこのクラスだけを使う。
/// </summary>
public static class NearTieText
{
    public static IReadOnlyList<string> RequiredKeys { get; } = ["Perf.NearTie", "Perf.NearTie.Targets", "Perf.NearTie.Target", "Perf.NearTie.List"];

    /// <summary>僅差の対象数がなければ空文字列。</summary>
    public static string Of(ILocalizer loc, IReadOnlyList<int>? targets)
    {
        if (targets is not { Count: > 0 })
        {
            return string.Empty;
        }

        var text = targets is [1] ? loc.Get("Perf.NearTie.Target")
            : string.Format(CultureInfo.InvariantCulture, loc.Get("Perf.NearTie.Targets"), string.Join(loc.Get("Perf.NearTie.List"), targets));
        return string.Format(CultureInfo.InvariantCulture, loc.Get("Perf.NearTie"), text);
    }
}
