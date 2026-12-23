// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Timing;

namespace ActionLens.Core.Diagnostics;

/// <summary>防御の効果が付く時点と、その根拠。Tooltip の表示の設定に関係なく出力する。</summary>
/// <param name="From">時間の始まり。使用要求から ActionEffect までは含まない(<paramref name="RequestToEffect"/> を参照)。</param>
/// <param name="First">先頭の対象に、防御の効果が付くまで。使用成立時の技では約0。</param>
/// <param name="Result">先頭の対象の EffectResult まで。applicationDelay と同じ区間で、防御の効果の開始とは限らない。</param>
/// <param name="LastOfEight">8人に付いたときの、8人目。実測か計算値かを示す。1人ごとの遅れのない技では null。</param>
/// <param name="LastOfFour">4人に付いたときの、4人目。</param>
/// <param name="IsUsable">Tooltip に表示できるか。測定の後にアクションのデータが変わった技では false。</param>
public sealed record DefenseOnsetDiagnostic(
    DefenseOnsetKind Onset, string From, bool IsReference, bool IsRange, int Uses, DefenseTiming First, DefenseTiming? Result, bool HasDamage, bool IsArea,
    DefenseRecipients Recipients, double? StepMs, IReadOnlyList<DefenseOrderTiming> Orders, DefenseLastTarget? LastOfEight, DefenseLastTarget? LastOfFour,
    IReadOnlyList<DefenseStatusOnset> Statuses, DefenseRequestTiming RequestToEffect, bool IsUsable, string Source, string MeasuredVersion, string? CurrentVersion,
    bool VersionMatches, IReadOnlyList<DefenseOnsetCondition> Unverified)
{
    public static DefenseOnsetDiagnostic Create(DefenseOnsetInfo info)
    {
        var d = info.Data;
        return new(
            d.Onset, "ActionEffect", d.IsReference, d.IsRange, d.Uses, d.First, d.Result, d.HasDamage, d.IsArea, d.Recipients, d.StepMs, d.Orders,
            d.Recipients == DefenseRecipients.Party ? info.LastTarget(8) : null, d.Recipients == DefenseRecipients.Party ? info.LastTarget(4) : null,
            d.Statuses, info.RequestToEffect, info.IsUsable, info.Source, info.MeasuredVersion, info.CurrentVersion, info.VersionMatches, info.Unverified);
    }
}
