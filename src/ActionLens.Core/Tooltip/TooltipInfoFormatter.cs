// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Localization;

namespace ActionLens.Core.Tooltip;

/// <summary>
/// <see cref="ActionTooltipInfo"/> を、Tooltip に表示する行の列に変換する。
/// </summary>
/// <remarks>文字列の装飾(色・改行コード)は扱わない。それはプラグイン側で SeString に変換する。</remarks>
public static class TooltipInfoFormatter
{
    public const string KeyHeader = "Tooltip.Header";
    public const string KeyActionId = "Tooltip.ActionId";
    public const string KeyOriginalId = "Tooltip.OriginalId";
    public const string KeyAdjustedId = "Tooltip.AdjustedId";
    public const string KeyManagerAdjustedId = "Tooltip.ManagerAdjustedId";
    public const string KeyUnavailable = "Tooltip.Unavailable";
    public const string KeyEffectiveLevel = "Tooltip.EffectiveLevel";
    public const string KeyLevelSynced = "Tooltip.LevelSynced";
    public const string KeyUpgraded = "Tooltip.Upgraded";
    public const string KeyGameData = "Tooltip.GameData";

    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        KeyHeader, KeyActionId, KeyOriginalId, KeyAdjustedId, KeyManagerAdjustedId,
        KeyUnavailable, KeyEffectiveLevel, KeyLevelSynced, KeyUpgraded, KeyGameData,
    ];

    /// <summary>見出しを除いた本文の行を返す。</summary>
    public static IReadOnlyList<string> FormatBody(ActionTooltipInfo info, ILocalizer loc)
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>(5);

        var upgraded = info.AgentOriginalId != 0 && info.AgentOriginalId != info.DisplayedActionId
            ? $" ({loc.Get(KeyUpgraded)})"
            : string.Empty;
        lines.Add($"{loc.Get(KeyActionId)}: {info.DisplayedActionId.ToString(inv)}{upgraded}");

        lines.Add(
            $"{loc.Get(KeyOriginalId)}: {info.AgentOriginalId.ToString(inv)} / " +
            $"{loc.Get(KeyAdjustedId)}: {info.AgentAdjustedId.ToString(inv)} / " +
            $"{loc.Get(KeyManagerAdjustedId)}: {(info.ManagerAdjustedId?.ToString(inv) ?? loc.Get(KeyUnavailable))}");

        var level = info.EffectiveLevel?.ToString(inv) ?? loc.Get(KeyUnavailable);
        var synced = info.IsLevelSynced ? $" ({loc.Get(KeyLevelSynced)})" : string.Empty;
        lines.Add($"{loc.Get(KeyEffectiveLevel)}: {level}{synced}");

        lines.Add(
            $"{loc.Get(KeyGameData)}: CastType {info.CastType.ToString(inv)} / " +
            $"Range {info.Range.ToString(inv)} / " +
            $"EffectRange {info.EffectRange.ToString(inv)} / " +
            $"XAxisModifier {info.XAxisModifier.ToString(inv)}");

        return lines;
    }
}
