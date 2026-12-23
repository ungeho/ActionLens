// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tooltip;

/// <summary>移動スキルの移動の時刻と停止位置を、表示モードに応じた行の列に変換する。</summary>
/// <remarks>効果適用遅延とは起点も測り方も違うので、値を足し引きせず、別の行にする。</remarks>
public static class MovementTooltipFormatter
{
    /// <summary>測定値の幅がこれより大きければ、1つの値にせず範囲で示す。フレーム間隔(約12〜22ms)による幅より大きい。</summary>
    public const double RangeThresholdMs = 30;

    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        "Movement.Times", "Movement.TimesEnemy", "Movement.Heading", "Movement.HeadingEnemy", "Movement.HeadingReference", "Movement.HeadingEnemyReference", "Movement.Start", "Movement.End", "Movement.Value", "Movement.Range", "Movement.Reference", "Movement.DestinationEnemy", "Movement.Definition", "Movement.DefinitionStationary", "Movement.NotDamage", "Movement.DefinitionShort", "Movement.DefinitionStationaryShort", "Movement.NotDamageShort",
        "Movement.EnemyOnly", "Movement.FacingBasis", "Movement.FacingBasisSelected", "Movement.AwayBasis", "Movement.LeyLinesBasis",
        "Movement.Conditions", "Movement.PartDistance", "Movement.PartDistanceSingle", "Movement.PartRadii", "Movement.PartTravel", "Movement.PartTravelRange", "Movement.ReferenceReason", "Movement.Error", "Movement.StaysInside", "Movement.VersionDiffers", "Movement.DataChanged",
        "Movement.DevStart", "Movement.DevEnd", "Movement.DevDuration", "Movement.DevSpan", "Movement.DevStop", "Movement.DevStopValue",
        "Movement.DevTravel", "Movement.DevTravelValue", "Movement.DevLocationError", "Movement.DevLocationErrorValue",
        "Movement.DevSource", "Movement.DevUnverified",
        .. Enum.GetNames<MovementDestination>().Select(n => $"Movement.Destination.{n}"),
        .. Enum.GetNames<MovementCondition>().Select(n => $"Movement.Condition.{n}"),
    ];

    /// <param name="info">測定していない技なら null。何も表示しない。</param>
    public static IReadOnlyList<string> Format(TooltipDisplayMode mode, MovementTimingInfo? info, ILocalizer loc) =>
        TooltipBlocks.Render(Lines(mode, info, loc), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行。時刻・移動先、移動の方向の基準、敵が対象の場合だけの測定、バージョン違いは必須情報。
    /// 測定の件数と距離は根拠、起点と座標の定義・測定誤差は詳しい条件、ダメージの時刻でないこと・重なった位置では動かないことは補足。
    /// </summary>
    public static IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, MovementTimingInfo? info, ILocalizer loc)
    {
        if (info == null)
        {
            return [];
        }

        if (info.DataChanged)
        {
            return mode == TooltipDisplayMode.Developer ? [TooltipLine.Required(loc.Get("Movement.DataChanged"))] : [];
        }

        var data = info.Data;
        var mark = info.VersionMatches ? string.Empty : loc.Get("Area.UnverifiedMark");
        var reference = data.IsReference ? loc.Get("Movement.Reference") : string.Empty;
        var destination = Fill(data.IsEnemyOnly ? "Movement.DestinationEnemy" : $"Movement.Destination.{data.Destination}", Length());
        var lines = new List<TooltipLine>();
        if (data is { StartMs: { } start, EndMs: { } end })
        {
            lines.Add(TooltipLine.Required(Fill(data.IsEnemyOnly ? "Movement.TimesEnemy" : "Movement.Times", Time(start), Time(end)) + reference + mark));
            lines.Add(TooltipLine.Required(destination + mark));
        }
        else
        {
            lines.Add(TooltipLine.Required(destination + reference + mark));
        }

        if (mode == TooltipDisplayMode.Normal)
        {
            return lines;
        }

        // 詳細表示: 「移動(使用から)」を見出しにして、開始・完了・移動先の値の位置をそろえる。値と印は通常表示と同じ。
        if (data is { StartMs: { } first, EndMs: { } last })
        {
            lines =
            [
                .. TooltipLine.Group(
                    loc.Get((data.IsEnemyOnly ? "Movement.HeadingEnemy" : "Movement.Heading") + (data.IsReference ? "Reference" : string.Empty)) + mark,
                    [
                        TooltipLine.Required(TooltipRow.Item("movement", loc.Get("Movement.Start"), Time(first))),
                        TooltipLine.Required(TooltipRow.Item("movement", loc.Get("Movement.End"), Time(last))),
                        TooltipLine.Required(TooltipRow.Split("movement", destination + mark)),
                    ]),
            ];
        }

        if (data.StartMs != null)
        {
            // 時刻の起点(使用要求)、クライアント座標であること、ダメージの時刻ではないことは、詳しい説明を隠しても短い注記で残す。
            lines.Add(TooltipLine.WithBrief(TooltipInfoKind.Conditions, loc.Get("Movement.Definition"), loc.Get("Movement.DefinitionShort")));
            lines.Add(TooltipLine.WithBrief(TooltipInfoKind.Supplement, loc.Get("Movement.NotDamage"), loc.Get("Movement.NotDamageShort")));
        }
        else
        {
            lines.Add(TooltipLine.WithBrief(TooltipInfoKind.Conditions, loc.Get("Movement.DefinitionStationary"), loc.Get("Movement.DefinitionStationaryShort")));
        }

        if (data.IsEnemyOnly)
        {
            lines.Add(TooltipLine.Required(loc.Get("Movement.EnemyOnly")));
        }

        if (data.Destination is MovementDestination.SelfForward or MovementDestination.SelfBackward)
        {
            lines.Add(TooltipLine.Required(loc.Get("Movement.FacingBasis") + (data.EnemySelectedCount > 0 ? Fill("Movement.FacingBasisSelected", data.EnemySelectedCount) : string.Empty)));
        }
        else if (data.Destination == MovementDestination.AwayFromTarget)
        {
            lines.Add(TooltipLine.Required(loc.Get("Movement.AwayBasis")));
        }
        else if (data.Destination == MovementDestination.LeyLines)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, loc.Get("Movement.LeyLinesBasis")));
        }

        lines.Add(TooltipLine.Of(
            TooltipInfoKind.Evidence,
            Fill("Movement.Conditions", data.Count, data.IsReference ? Fill("Movement.ReferenceReason", DelayTicks.MinimumCount) : string.Empty, info.Level)
            + (data.DistanceM is { } distance ? Distance(Math.Max(0, distance.Min), Math.Max(0, distance.Max)) : string.Empty)
            + (data.TargetRadii.Count > 0 ? Fill("Movement.PartRadii", string.Join("/", data.TargetRadii.Select(One))) : string.Empty)
            + (data.TravelM is not { } travel ? string.Empty : One(travel.Min) == One(travel.Max) ? Fill("Movement.PartTravel", travel.Median) : Fill("Movement.PartTravelRange", travel.Min, travel.Max))));
        if (data.MaxErrorMs is { } error)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Conditions, Fill("Movement.Error", Math.Ceiling(error))));
        }

        if (data.OverlapStationaryCount > 0)
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Supplement, Fill("Movement.StaysInside", data.OverlapStationaryCount)));
        }

        if (!info.VersionMatches)
        {
            lines.Add(TooltipLine.Required(Fill("Movement.VersionDiffers", info.MeasuredVersion, info.CurrentVersion ?? "-")));
        }

        if (mode == TooltipDisplayMode.Developer)
        {
            var dev = new List<string>();
            AddDeveloperLines(dev);
            lines.AddRange(TooltipLine.Required(dev));
        }

        return lines;

        void AddDeveloperLines(List<string> lines)
        {
            foreach (var (key, span) in new[] { ("Movement.DevStart", data.StartMs), ("Movement.DevEnd", data.EndMs), ("Movement.DevDuration", data.DurationMs) })
            {
                if (span != null) lines.Add(Line(key, Fill("Movement.DevSpan", span.Median, span.Min, span.Max)));
            }

            if (data.StopToEdgeM is { } stop) lines.Add(Line("Movement.DevStop", Fill("Movement.DevStopValue", stop.Median, stop.Min, stop.Max, info.SelfRadius)));
            if (data.TravelM is { } moved) lines.Add(Line("Movement.DevTravel", Fill("Movement.DevTravelValue", moved.Median, moved.Min, moved.Max)));
            if (data.MaxLocationErrorM is { } off) lines.Add(Line("Movement.DevLocationError", Fill("Movement.DevLocationErrorValue", off)));
            lines.Add(Line("Movement.DevSource", $"{info.Source} [{info.MeasuredVersion}] {string.Join(", ", info.TimingPlugins)}".TrimEnd()));
            lines.Add(Line("Movement.DevUnverified", string.Join(loc.Get("Area.ListSeparator"), info.Unverified.Select(c => loc.Get($"Movement.Condition.{c}")))));
        }

        string Time(MeasuredSpan span) => span.Max - span.Min > RangeThresholdMs
            ? Fill("Movement.Range", Seconds(span.Min), Seconds(span.Max))
            : Fill("Movement.Value", Seconds(span.Median));
        string Length() => data.StopToEdgeM is { } stopped ? One(stopped.Median) : data.TravelM?.Median.ToString("0.#", CultureInfo.InvariantCulture) ?? string.Empty;
        string Distance(double min, double max) => One(min) == One(max) ? Fill("Movement.PartDistanceSingle", min) : Fill("Movement.PartDistance", min, max);
        string One(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
        string Line(string key, string text) => $"{loc.Get(key)}: {text}";
        string Fill(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, loc.Get(key), values);
    }

    private static string Seconds(double ms) => (Math.Round(ms / 10, MidpointRounding.AwayFromZero) / 100).ToString("0.00", CultureInfo.InvariantCulture);
}
