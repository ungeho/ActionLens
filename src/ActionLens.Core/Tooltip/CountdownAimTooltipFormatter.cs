// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tooltip;

/// <summary>カウントダウン0秒に着弾させる目安を、表示モードに応じた行の列に変換する。効果適用遅延の行の後に置く。</summary>
public static class CountdownAimTooltipFormatter
{
    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        "CountdownAim.Label", "CountdownAim.Value", "CountdownAim.Measured", "CountdownAim.MeasuredValue", "CountdownAim.EstimatedValue",
        "CountdownAim.RangeHeading", "CountdownAim.MeasuredShort", "CountdownAim.EstimatedShort",
        "CountdownAim.Difference", "CountdownAim.DifferenceShort", "CountdownAim.Network", "CountdownAim.Queued", "CountdownAim.QueuedShort", "CountdownAim.EarlyOrLate", "CountdownAim.Digits", "CountdownAim.VersionDiffers",
        "CountdownAim.DevSource", "CountdownAim.DevUnverified",
        .. Enum.GetNames<CountdownAimCondition>().Select(n => $"CountdownAim.Condition.{n}"),
    ];

    /// <param name="show">「0秒着弾の目安」の設定。</param>
    /// <param name="delayScope">効果適用遅延の設定。遅延に続く情報なので、遅延が非表示なら目安も出さない。</param>
    /// <param name="info">測定していない技では null。</param>
    public static IReadOnlyList<string> Format(TooltipDisplayMode mode, bool show, DelayDisplayScope delayScope, CountdownAimInfo? info, ILocalizer loc) =>
        TooltipBlocks.Render(Lines(mode, show, delayScope, info, loc), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行。目安の値と、早い・遅い着弾がありうること、1つの通信環境での値であること、未検証の対応、バージョン違いは必須情報。
    /// 実測・推定の範囲は根拠、効果適用遅延との起点の違いは詳しい条件、先行入力による遅れは補足。
    /// </summary>
    public static IReadOnlyList<TooltipLine> Lines(TooltipDisplayMode mode, bool show, DelayDisplayScope delayScope, CountdownAimInfo? info, ILocalizer loc)
    {
        if (!show || delayScope == DelayDisplayScope.Hidden || info is not { IsUsable: true, Entry: { } entry })
        {
            return [];
        }

        var lines = new List<TooltipLine>
        {
            TooltipLine.Required(Line("CountdownAim.Label", Fill("CountdownAim.Value", entry.AimSeconds.ToString("0.0", CultureInfo.InvariantCulture))
                + (info.VersionMatches ? string.Empty : loc.Get("Area.UnverifiedMark")))),
        };
        if (mode == TooltipDisplayMode.Normal)
        {
            return lines;
        }

        // 実測と推定の両方があれば「使用から効果適用まで」を見出しにまとめ、値の位置をそろえる。実測だけなら、これまでどおり1行。
        var measured = Fill("CountdownAim.MeasuredValue", Seconds(entry.Measured.MinMs), Seconds(entry.Measured.MaxMs), entry.Measured.Count);
        if (entry.Estimated is { } estimated)
        {
            lines.AddRange(TooltipLine.Group(
                loc.Get("CountdownAim.RangeHeading"),
                [
                    TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item("countdown", loc.Get("CountdownAim.MeasuredShort"), measured)),
                    TooltipLine.Of(TooltipInfoKind.Evidence, TooltipRow.Item(
                        "countdown", loc.Get("CountdownAim.EstimatedShort"), Fill("CountdownAim.EstimatedValue", Seconds(estimated.MinMs), Seconds(estimated.MaxMs)))),
                ]));
        }
        else
        {
            lines.Add(TooltipLine.Of(TooltipInfoKind.Evidence, Line("CountdownAim.Measured", measured)));
        }

        // 目安の起点(入力から)と、先行入力なしの参考値であることは、詳しい説明を隠しても短い注記で残す。
        lines.Add(TooltipLine.WithBrief(TooltipInfoKind.Conditions, loc.Get("CountdownAim.Difference"), loc.Get("CountdownAim.DifferenceShort")));
        lines.Add(TooltipLine.Required(loc.Get("CountdownAim.EarlyOrLate")));
        lines.Add(TooltipLine.Required(loc.Get("CountdownAim.Network")));
        lines.Add(TooltipLine.WithBrief(
            TooltipInfoKind.Supplement, Fill("CountdownAim.Queued", (info.MaxQueuedInputMs / 1000).ToString("0.0", CultureInfo.InvariantCulture)), loc.Get("CountdownAim.QueuedShort")));
        lines.Add(TooltipLine.Required(loc.Get("CountdownAim.Digits")));
        if (!info.VersionMatches)
        {
            lines.Add(TooltipLine.Required(Fill("CountdownAim.VersionDiffers", info.MeasuredVersion, info.CurrentVersion ?? "-")));
        }

        if (mode == TooltipDisplayMode.Developer)
        {
            lines.Add(TooltipLine.Required(Line("CountdownAim.DevSource", $"{info.Source} [{info.MeasuredVersion}]")));
            lines.Add(TooltipLine.Required(Line(
                "CountdownAim.DevUnverified", string.Join(loc.Get("Area.ListSeparator"), info.Unverified.Select(c => loc.Get($"CountdownAim.Condition.{c}"))))));
        }

        return lines;

        string Line(string key, string text) => $"{loc.Get(key)}: {text}";
        string Fill(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, loc.Get(key), values);
        static string Seconds(double ms) => (Math.Round(ms / 10, MidpointRounding.AwayFromZero) / 100).ToString("0.00", CultureInfo.InvariantCulture);
    }
}
