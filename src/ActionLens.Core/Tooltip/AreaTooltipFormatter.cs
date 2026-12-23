// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Areas;
using ActionLens.Core.Localization;
using ActionLens.Core.Ranges;

namespace ActionLens.Core.Tooltip;

/// <summary>Tooltip の表示モード。</summary>
public enum TooltipDisplayMode
{
    /// <summary>形状・発生位置・主な寸法だけ。</summary>
    Normal = 0,

    /// <summary>射程、追加の範囲、不明・未検証の項目も表示する。</summary>
    Detailed = 1,

    /// <summary>ID、生の値、分類と補正の状況も表示する。</summary>
    Developer = 2,
}

/// <summary>範囲情報を、表示モードに応じた行の列に変換する。</summary>
public static class AreaTooltipFormatter
{
    private const string Prefix = "Area.";

    /// <summary>このクラスが使う翻訳キーの一覧。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Enum.GetNames<AreaShape>().Select(n => $"{Prefix}Shape.{n}"),
        .. Enum.GetNames<EffectOrigin>().Select(n => $"{Prefix}Origin.{n}"),
        .. Enum.GetNames<AreaField>().Select(n => $"{Prefix}Field.{n}"),
        .. Enum.GetNames<AreaCategory>().Select(n => $"{Prefix}Category.{n}"),
        .. Enum.GetNames<CorrectionState>().Select(n => $"{Prefix}Correction.{n}"),
        .. Enum.GetNames<VerificationStatus>().Select(n => $"{Prefix}Verification.{n}"),
        "Area.Dimension.Radius", "Area.Dimension.Length", "Area.Dimension.Width",
        "Area.Dimension.ConeAngle", "Area.Dimension.InnerRadius", "Area.Dimension.OuterRadius",
        "Area.SingleSelf", "Area.SingleTarget", "Area.Movement",
        "Area.Format", "Area.Separator", "Area.ListSeparator",
        "Area.Label", "Area.AdditionalLabel", "Area.HasAdditional",
        .. Enum.GetNames<RangeIdSource>().Select(n => $"{Prefix}RangeIdSource.{n}"),
        .. Enum.GetNames<RangeFailure>().Select(n => $"{Prefix}RangeFailure.{n}"),
        .. Enum.GetNames<RangeBasis>().Select(n => $"{Prefix}RangeBasis.{n}"),
        .. Enum.GetNames<RangeTooltipMatch>().Select(n => $"{Prefix}RangeTooltip.{n}"),
        "Area.Range", "Area.RangeValue", "Area.RangeUnavailable", "Area.RangeUnavailableWeapon", "Area.RangeUnavailableRaw",
        "Area.RangeAmbiguousZero", "Area.RangeDiffers", "Area.DevRange", "Area.DevRangeId", "Area.DevRangeIdDiffers",
        "Area.DevRangeBasis", "Area.DevRangeReduced", "Area.DevRangeTooltip",
        "Area.Missing", "Area.Unverified", "Area.UnverifiedMark",
        "Area.DevRaw", "Area.DevDataOnly", "Area.DevCategory", "Area.DevCorrection", "Area.DevSources",
    ];

    public static IReadOnlyList<string> Format(
        TooltipDisplayMode mode, ActionTooltipInfo info, ActionAreaInfo area, ActionRangeInfo range, ILocalizer loc)
    {
        var lines = new List<string> { $"{loc.Get("Area.Label")}: {DescribeEffect(area.Primary, loc)}" };
        var additional = area.Effects.Skip(1).ToList();

        if (mode == TooltipDisplayMode.Normal)
        {
            if (additional.Count > 0)
            {
                lines.Add(loc.Get("Area.HasAdditional"));
            }

            return lines;
        }

        lines.AddRange(additional.Select(e => $"{loc.Get("Area.AdditionalLabel")}: {DescribeEffect(e, loc)}"));

        // 射程(対象を指定できる距離)は効果範囲と混同しやすいので、別の行にする。
        if (mode == TooltipDisplayMode.Developer || !IsPlainZero(range))
        {
            lines.Add($"{loc.Get("Area.Range")}: {DescribeRange(range, loc)}");
        }

        AddFields(lines, "Area.Missing", area.Effects.SelectMany(e => e.MissingFields), loc);
        AddFields(lines, "Area.Unverified", area.Effects.SelectMany(e => e.UnverifiedFields), loc);

        if (mode == TooltipDisplayMode.Developer)
        {
            AddDeveloperLines(lines, info, area, range, loc);
        }

        return lines;
    }

    /// <summary>
    /// 1つの効果範囲を「自己中心円形・半径8m」の形にする。
    /// 未検証の値には、どの表示モードでも印を付け、確定した値と見分けられるようにする。
    /// </summary>
    public static string DescribeEffect(AreaEffect effect, ILocalizer loc)
    {
        if (effect.Note == AreaNote.Movement)
        {
            return loc.Get("Area.Movement");
        }

        var head = effect switch
        {
            { Shape: AreaShape.Unknown, Origin: EffectOrigin.Unknown } => loc.Get("Area.Shape.Unknown"),
            { Shape: AreaShape.SingleTarget, Origin: EffectOrigin.Self } => loc.Get("Area.SingleSelf"),
            { Shape: AreaShape.SingleTarget, Origin: EffectOrigin.Target } => loc.Get("Area.SingleTarget"),
            _ => string.Format(
                CultureInfo.InvariantCulture,
                loc.Get("Area.Format"),
                loc.Get($"{Prefix}Origin.{effect.Origin}"),
                loc.Get($"{Prefix}Shape.{effect.Shape}")),
        };

        var unverified = effect.UnverifiedFields;
        string Mark(string text, params AreaField[] fields) =>
            fields.Any(unverified.Contains) ? text + loc.Get("Area.UnverifiedMark") : text;

        var parts = new List<string> { Mark(head, AreaField.Shape, AreaField.Origin) };
        foreach (var field in AreaEffect.RequiredDimensions(effect.Shape))
        {
            if (effect.GetDimension(field) is { } value)
            {
                parts.Add(Mark(Fill(loc, $"{Prefix}Dimension.{field}", value), field));
            }
        }

        return string.Join(loc.Get("Area.Separator"), parts);
    }

    /// <summary>正常に解決した 0m か。標準 Tooltip と食い違う場合や読み取れない場合は、診断を残すため含めない。</summary>
    private static bool IsPlainZero(ActionRangeInfo range) =>
        range is { Status: RangeStatus.Resolved, ResolvedRange: 0, TooltipMatch: RangeTooltipMatch.Matches or RangeTooltipMatch.NotCompared };

    /// <summary>射程を1行で表す。確定できない場合は、そのことが分かる文にする。</summary>
    private static string DescribeRange(ActionRangeInfo range, ILocalizer loc)
    {
        var text = range.Status switch
        {
            RangeStatus.Resolved => Fill(loc, "Area.RangeValue", range.ResolvedRange!.Value),
            RangeStatus.AmbiguousZero => loc.Get("Area.RangeAmbiguousZero"),
            _ => range.RawRange switch
            {
                ActionRangeResolver.MainHandRange => loc.Get("Area.RangeUnavailableWeapon"),
                >= 0 and var raw => Fill(loc, "Area.RangeUnavailableRaw", raw),
                _ => loc.Get("Area.RangeUnavailable"),
            },
        };
        return range.TooltipMatch == RangeTooltipMatch.Differs ? text + Fill(loc, "Area.RangeDiffers", range.TooltipRange!.Value) : text;
    }

    private static void AddRangeLines(List<string> lines, ActionRangeInfo range, ILocalizer loc)
    {
        string Number(float? value) => value?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-";

        lines.Add($"{loc.Get("Area.DevRange")}: " + string.Format(
            CultureInfo.InvariantCulture, loc.Get("Area.DevRangeId"), Number(range.RawRange), Number(range.ResolvedRange), range.ActionId,
            loc.Get($"{Prefix}RangeIdSource.{range.IdSource}")
            + (range.IdStatus == RangeIdStatus.DiffersFromDisplayed ? loc.Get("Area.DevRangeIdDiffers") : string.Empty)));

        var reason = range.Failure != RangeFailure.None
            ? loc.Get($"{Prefix}RangeFailure.{range.Failure}")
            : loc.Get($"{Prefix}RangeBasis.{range.Basis}");
        if (range.ReductionStacks > 0)
        {
            reason += Fill(loc, "Area.DevRangeReduced", range.ReductionStacks.Value);
        }

        lines.Add($"{loc.Get("Area.DevRangeBasis")}: {reason} / {loc.Get("Area.DevRangeTooltip")}: "
            + loc.Get($"{Prefix}RangeTooltip.{range.TooltipMatch}")
            + (range.TooltipText is { Length: > 0 } text ? $" [{text}]" : string.Empty));
    }

    private static void AddDeveloperLines(List<string> lines, ActionTooltipInfo info, ActionAreaInfo area, ActionRangeInfo range, ILocalizer loc)
    {
        // B-1 のデバッグ表示(ID、ActionManager の結果、有効レベル、生の値)をそのまま引き継ぐ。
        lines.AddRange(TooltipInfoFormatter.FormatBody(info, loc));
        AddRangeLines(lines, range, loc);

        var raw = area.Raw;
        lines.Add($"{loc.Get("Area.DevRaw")}: TargetArea {Flag(raw.TargetArea)} / Self {Flag(raw.CanTargetSelf)} / " +
            $"Party {Flag(raw.CanTargetParty)} / Hostile {Flag(raw.CanTargetHostile)}");
        lines.Add($"{loc.Get("Area.DevCategory")}: {loc.Get($"{Prefix}Category.{area.Category}")}");
        lines.Add($"{loc.Get("Area.DevCorrection")}: {loc.Get($"{Prefix}Correction.{area.CorrectionState}")}");

        if (area.Corrections.Count > 0)
        {
            lines.Add($"{loc.Get("Area.DevDataOnly")}: {DescribeEffect(area.DataOnly, loc)}");
        }

        var sources = area.Effects.SelectMany(e => e.Sources.Values)
            .Select(s => $"{s.Source} [{loc.Get($"{Prefix}Verification.{s.Verification}")}]")
            .Distinct();
        lines.Add($"{loc.Get("Area.DevSources")}: {string.Join(loc.Get("Area.ListSeparator"), sources)}");
    }

    private static void AddFields(List<string> lines, string labelKey, IEnumerable<AreaField> fields, ILocalizer loc)
    {
        var names = fields.Distinct().Select(f => loc.Get($"{Prefix}Field.{f}")).ToList();
        if (names.Count > 0)
        {
            lines.Add($"{loc.Get(labelKey)}: {string.Join(loc.Get("Area.ListSeparator"), names)}");
        }
    }

    private static string Fill(ILocalizer loc, string key, float value) =>
        string.Format(CultureInfo.InvariantCulture, loc.Get(key), value.ToString("0.##", CultureInfo.InvariantCulture));

    private static int Flag(bool value) => value ? 1 : 0;
}
