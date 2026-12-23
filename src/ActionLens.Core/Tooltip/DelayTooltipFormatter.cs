// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tooltip;

/// <summary>効果適用遅延を、表示モードに応じた行の列に変換する。</summary>
public static class DelayTooltipFormatter
{
    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        "Delay.Label", "Delay.Value", "Delay.OneTarget", "Delay.Definition", "Delay.DefinitionShort", "Delay.OneTargetNote", "Delay.StatusOnly", "Delay.VersionDiffers",
        "Delay.NoValue", "Delay.DevMeasured", "Delay.DevMeasuredValue", "Delay.DevDistribution", "Delay.DevDistributionValue",
        "Delay.DevZones", "Delay.DevSource", "Delay.DevUnverified",
        "Delay.EffectTimesUnverified", "Delay.DevPriority", "Delay.DevPriorityNone", "Delay.DevPriorityUnknown", "Delay.DevConditional",
        .. Enum.GetNames<DelayAdoption>().Select(n => $"Delay.Status.{n}"),
        .. Enum.GetNames<DelayCondition>().Select(n => $"Delay.Condition.{n}"),
        .. Enum.GetNames<DelayPriorityCategory>().Select(n => $"Delay.Priority.{n}"),
    ];

    /// <param name="scope">
    /// 表示する技の範囲。<see cref="DelayDisplayScope.Important"/> でも、開発者表示では採用したすべての技の値を出す。
    /// <see cref="DelayDisplayScope.Hidden"/> なら、どの表示モードでも何も出さない。
    /// </param>
    /// <param name="priority">標準の表示の対象かどうかと、その理由。</param>
    /// <param name="effectTimesKnown">防御の効果が付く時刻を、別の行で示すか。示すなら「それぞれ付く時刻は未確認」の注記を出さない。</param>
    public static IReadOnlyList<string> Format(
        TooltipDisplayMode mode, DelayDisplayScope scope, ApplicationDelayInfo info, DelayPriority priority, ILocalizer loc, bool effectTimesKnown = false) =>
        TooltipBlocks.Render(Lines(mode, scope, info, priority, loc, effectTimesKnown), TooltipInfoSettings.All);

    /// <summary>
    /// 情報の種類を付けた行。値、対象1体の記録・状態だけ・未確認・バージョン違いの注記は必須情報。
    /// 遅延の定義(ACTログ上の時刻の差であること)は詳しい条件。
    /// </summary>
    public static IReadOnlyList<TooltipLine> Lines(
        TooltipDisplayMode mode, DelayDisplayScope scope, ApplicationDelayInfo info, DelayPriority priority, ILocalizer loc, bool effectTimesKnown = false)
    {
        if (scope == DelayDisplayScope.Hidden
            || (scope == DelayDisplayScope.Important && mode != TooltipDisplayMode.Developer && !priority.IsImportant))
        {
            return [];
        }

        if (info is not { Status: DelayAdoption.Adopted, Data: { } data })
        {
            return mode == TooltipDisplayMode.Developer
                ? TooltipLine.Required([Line("Delay.Label", Fill("Delay.NoValue", loc.Get($"Delay.Status.{info.Status}"))), PriorityLine()])
                : [];
        }

        // ゲームが更新されたら、測り直すまで未検証の印を付ける。
        var value = Fill("Delay.Value", (Math.Round(data.MedianMs / 10, MidpointRounding.AwayFromZero) / 100).ToString("0.00", CultureInfo.InvariantCulture))
            + (info.IsArea ? loc.Get("Delay.OneTarget") : string.Empty)
            + (info.VersionMatches ? string.Empty : loc.Get("Area.UnverifiedMark"));
        var lines = new List<TooltipLine> { TooltipLine.Required(Line("Delay.Label", value)) };
        if (mode == TooltipDisplayMode.Normal)
        {
            return lines;
        }

        // 値の意味(ACTログ上の ActionEffect と EffectResult の差)は、詳しい条件を隠しても短い注記で残す。
        lines.Add(TooltipLine.WithBrief(TooltipInfoKind.Conditions, loc.Get("Delay.Definition"), loc.Get("Delay.DefinitionShort")));
        if (info.IsArea)
        {
            lines.Add(TooltipLine.Required(loc.Get("Delay.OneTargetNote")));
        }

        if (data.IsStatusOnly)
        {
            lines.Add(TooltipLine.Required(loc.Get("Delay.StatusOnly")));
        }

        if (priority.HasUnverifiedEffectTimes && !effectTimesKnown)
        {
            lines.Add(TooltipLine.Required(loc.Get("Delay.EffectTimesUnverified")));
        }

        if (!info.VersionMatches)
        {
            lines.Add(TooltipLine.Required(Fill("Delay.VersionDiffers", info.MeasuredVersion, info.CurrentVersion ?? "-")));
        }

        if (mode == TooltipDisplayMode.Developer)
        {
            var separator = loc.Get("Area.ListSeparator");
            lines.AddRange(TooltipLine.Required(
            [
                Line("Delay.DevMeasured", Fill("Delay.DevMeasuredValue", data.MedianMs, data.MinMs, data.MaxMs, data.Count)),
                Line("Delay.DevDistribution", Fill("Delay.DevDistributionValue", data.Ticks, data.Count, info.PeriodMs)),
                Line("Delay.DevZones", string.Join(separator, data.Zones.Select(z => string.Create(CultureInfo.InvariantCulture, $"{z.Name} {z.Count}")))),
                Line("Delay.DevSource", $"{info.Source} [{info.MeasuredVersion}]"),
                Line("Delay.DevUnverified", string.Join(separator, info.Unverified.Select(c => loc.Get($"Delay.Condition.{c}")))),
                PriorityLine(),
            ]));
        }

        return lines;

        string PriorityLine() => Line("Delay.DevPriority", priority switch
        {
            { IsImportant: true } => string.Join(loc.Get("Area.ListSeparator"), priority.Reasons
                .GroupBy(r => r.Category)
                .Select(g => loc.Get($"Delay.Priority.{g.Key}") + (g.All(r => r.IsConditional) ? loc.Get("Delay.DevConditional") : string.Empty))),
            { IsDescriptionAvailable: false } => loc.Get("Delay.DevPriorityUnknown"),
            _ => loc.Get("Delay.DevPriorityNone"),
        });
        string Line(string key, string text) => $"{loc.Get(key)}: {text}";
        string Fill(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, loc.Get(key), values);
    }
}
