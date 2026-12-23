// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Timing;

namespace ActionLens.Core.Diagnostics;

/// <summary>移動の時刻と停止位置の測定値と、その根拠。Tooltip の表示の設定に関係なく出力する。</summary>
/// <param name="From">時刻の起点。効果適用遅延の起点(ActionEffect)とは違う。</param>
/// <param name="Position">時刻と位置を求めた座標。</param>
/// <param name="Destination">測定で確かめた移動先の決まり方。関係しない値は null。</param>
/// <param name="IsEnemyOnly">味方も対象にできるが、敵だけで測ったか。</param>
/// <param name="IsReference">件数が少なく、参考値として示すか。</param>
public sealed record MovementDiagnostic(
    string From, string Position, MovementDestination Destination, bool IsEnemyOnly, bool DataChanged, bool IsReference, int Count,
    MeasuredSpan? StartMs, MeasuredSpan? EndMs, MeasuredSpan? DurationMs, double? MaxErrorMs,
    MeasuredSpan? DistanceM, double SelfRadius, IReadOnlyList<double> TargetRadii, MeasuredSpan? StopToEdgeM, MeasuredSpan? TravelM, double? MaxLocationErrorM,
    int EnemySelectedCount, int OverlapStationaryCount, int Level,
    string Source, IReadOnlyList<string> TimingPlugins, string MeasuredVersion, string? CurrentVersion, bool VersionMatches, IReadOnlyList<MovementCondition> Unverified)
{
    public static MovementDiagnostic Create(MovementTimingInfo info) => new(
        "UseActionRequest", "client", info.Data.Destination, info.Data.IsEnemyOnly, info.DataChanged, info.Data.IsReference, info.Data.Count, info.Data.StartMs, info.Data.EndMs, info.Data.DurationMs, info.Data.MaxErrorMs,
        info.Data.DistanceM, info.SelfRadius, info.Data.TargetRadii, info.Data.StopToEdgeM, info.Data.TravelM, info.Data.MaxLocationErrorM,
        info.Data.EnemySelectedCount, info.Data.OverlapStationaryCount, info.Level,
        info.Source, info.TimingPlugins, info.MeasuredVersion, info.CurrentVersion, info.VersionMatches, info.Unverified);
}
