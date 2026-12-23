// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Timing;

namespace ActionLens.Core.Diagnostics;

/// <summary>効果適用遅延と、その根拠。Tooltip の表示の設定に関係なく出力する。</summary>
/// <param name="From">測定の始まり。使用要求から ActionEffect までの時間は含まない。</param>
/// <param name="SingleTargetOnly">値が、1体だけに適用された記録によるか。採用した値はすべてそう。</param>
/// <param name="Unverified">この値について、確かめていないこと。</param>
/// <param name="Priority">標準で表示する技かどうかと、その根拠。</param>
public sealed record DelayDiagnostic(
    DelayAdoption Status, string From, string To, double? MedianMs, double? MinMs, double? MaxMs, int? Count, int? Ticks, double PeriodMs,
    IReadOnlyList<DelayTickCount> Distribution, IReadOnlyList<DelayZone> Zones, IReadOnlyList<string> Effects, bool? SingleTargetOnly, bool IsArea,
    string Source, string MeasuredVersion, string? CurrentVersion, bool VersionMatches, IReadOnlyList<DelayCondition> Unverified,
    DelayPriority? Priority)
{
    public static DelayDiagnostic Create(ApplicationDelayInfo info, DelayPriority? priority) => new(
        info.Status, "ActionEffect", "EffectResult", info.Data?.MedianMs, info.Data?.MinMs, info.Data?.MaxMs, info.Data?.Count, info.Data?.Ticks, info.PeriodMs,
        info.Data is { } data ? [new(data.Ticks, data.Count)] : [], info.Data?.Zones ?? [], info.Data?.Effects ?? [], info.Data == null ? null : true, info.IsArea,
        info.Source, info.MeasuredVersion, info.CurrentVersion, info.VersionMatches, info.Unverified, priority);
}

public sealed record DelayTickCount(int Ticks, int Count);
