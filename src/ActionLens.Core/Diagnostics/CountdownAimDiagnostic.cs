// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Timing;

namespace ActionLens.Core.Diagnostics;

/// <summary>カウントダウン0秒に着弾させる目安と、その根拠。Tooltip の表示の設定に関係なく出力する。</summary>
/// <param name="From">実測と推定の始まり。applicationDelay の始まり(ActionEffect)とは違う。</param>
/// <param name="Measured">この技の実測。</param>
/// <param name="Estimated">別の技のばらつきを使った推定。この技の実測ではない。</param>
/// <param name="IsUsable">Tooltip に表示できるか。測定の後にアクションのデータが変わった技では false。</param>
public sealed record CountdownAimDiagnostic(
    double AimSeconds, string From, string To, CountdownAimMeasurement Measured, CountdownAimEstimate? Estimated, double MaxQueuedInputMs, bool IsUsable,
    string Source, string MeasuredVersion, string? CurrentVersion, bool VersionMatches, IReadOnlyList<CountdownAimCondition> Unverified)
{
    public static CountdownAimDiagnostic Create(CountdownAimInfo info) => new(
        info.Entry.AimSeconds, "Request", "EffectResult", info.Entry.Measured, info.Entry.Estimated, info.MaxQueuedInputMs, info.IsUsable,
        info.Source, info.MeasuredVersion, info.CurrentVersion, info.VersionMatches, info.Unverified);
}
