// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Localization;
using ActionLens.Core.Ranges;
using ActionLens.Core.Tooltip;
using ActionLens.Core.WorldPreviews;

namespace ActionLens.Core.Previews;

/// <summary>1つの範囲の説明。</summary>
/// <param name="Title">形状、発生位置、寸法。Tooltip の「範囲」と同じ文。</param>
/// <param name="Effects">効果の種類と、及ぶ相手。</param>
/// <param name="Accuracy">図がどこまで実寸か。</param>
/// <param name="Sources">値の出典。</param>
public sealed record PreviewRegionText(string Title, string Effects, string Accuracy, string Sources);

/// <summary>プレビューの文章。範囲の文は <see cref="AreaTooltipFormatter"/> を使い、別の言い方を作らない。</summary>
public static class PreviewText
{
    private const string Prefix = "Preview.";

    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Enum.GetNames<PreviewAccuracy>().Select(n => $"{Prefix}Accuracy.{n}"),
        .. Enum.GetNames<EffectRecipient>().Select(n => $"{Prefix}Recipient.{n}"),
        .. Enum.GetNames<EffectCategory>().Select(n => $"{Prefix}Category.{n}"),
        .. new[]
        {
            "Meters", "RangeLabel", "Range", "RangeNone", "RangeUnknown", "RangeWeapon", "OutOfRange", "Distance", "Extent", "RegionShort", "RegionNumber", "Conditional",
            "NoArea", "Movement", "FollowUp", "Note.Hitbox", "Note.Object", "Note.LinkedAlly", "Note.Heading", "Note.Facing", "Note.Radius",
            "World.Missing", "World.Unverified", "World.Heading", "World.Anchor.Target", "World.Anchor.Ground", "World.Anchor.Object", "World.Anchor.LinkedAlly",
        }.Select(n => Prefix + n),
    ];

    /// <summary>図に添える短い文字。</summary>
    public static PreviewLabels Labels(ActionPreview preview, ILocalizer loc) => new(
        [.. preview.Regions.Select((r, i) => Short(r, i, preview.Regions.Count, loc))],
        preview.Range.Meters is { } range ? Fill(loc, "RangeLabel", Number(range)) : string.Empty,
        m => Fill(loc, "Meters", Number(m)));

    /// <summary>ワールド上の表示に添える文字。仮の形を描かないので、不明・未検証の項目を文字でも書く。</summary>
    public static WorldLabels World(ActionPreview preview, ILocalizer loc)
    {
        var labels = Labels(preview, loc);
        return new([.. preview.Regions.Select((r, i) => labels.Regions[i] + Doubt(r))], labels.Range, a => loc.Get($"{Prefix}World.Anchor.{a}"));

        string Doubt(PreviewRegion region)
        {
            if (region.Accuracy is PreviewAccuracy.SingleTarget or PreviewAccuracy.NotDrawn)
            {
                return string.Empty;
            }

            string Names(IEnumerable<AreaField> fields) => string.Join(loc.Get("Area.ListSeparator"), fields.Select(f => loc.Get($"Area.Field.{f}")));
            return (region.Area.MissingFields.Count > 0 ? Fill(loc, "World.Missing", Names(region.Area.MissingFields)) : string.Empty)
                + (region.Area.UnverifiedFields.Count > 0 ? Fill(loc, "World.Unverified", Names(region.Area.UnverifiedFields)) : string.Empty)
                + (region.IsHeadingAssumed ? loc.Get($"{Prefix}World.Heading") : string.Empty);
        }
    }

    /// <summary>射程の説明。効果範囲ではないことを必ず書く。</summary>
    public static string Range(ActionPreview preview, ILocalizer loc) => preview.Range switch
    {
        { Meters: null } => loc.Get($"{Prefix}RangeUnknown"),
        { Meters: 0 } => loc.Get($"{Prefix}RangeNone"),
        { Meters: { } m, Basis: RangeBasis.MainHandWeapon } => Fill(loc, "RangeWeapon", Number(m)),
        { Meters: { } m } => Fill(loc, "Range", Number(m)),
    };

    /// <summary>仮想の対象までの距離。対象を使わない技では null。</summary>
    public static string? Distance(ActionPreview preview, ILocalizer loc) => !preview.UsesTarget ? null
        : Fill(loc, "Distance", preview.TargetDistance.ToString("0.0", CultureInfo.InvariantCulture)) + (preview.IsOutOfRange ? loc.Get($"{Prefix}OutOfRange") : string.Empty);

    /// <summary>図に入っている横と縦の長さ、目盛りの間隔。</summary>
    public static string Extent(PreviewViewport view, ILocalizer loc) =>
        Fill(loc, "Extent", view.Meters.X.ToString("0", CultureInfo.InvariantCulture), Number(view.Meters.Y), Number(view.GridStep));

    public static PreviewRegionText Region(ActionPreview preview, int index, ILocalizer loc)
    {
        var region = preview.Regions[index];
        var title = AreaTooltipFormatter.DescribeEffect(region.Area, loc);
        var fields = region.Accuracy == PreviewAccuracy.Partial ? region.Area.MissingFields : region.Area.UnverifiedFields;
        var names = string.Join(loc.Get("Area.ListSeparator"), fields.Select(f => loc.Get($"Area.Field.{f}")));
        return new(
            preview.Regions.Count > 1 ? Fill(loc, "RegionNumber", index + 1, title) : title,
            Effects(region.Effect, loc),
            Fill(loc, $"Accuracy.{region.Accuracy}", names),
            string.Join(loc.Get("Area.ListSeparator"), region.Area.Sources.OrderBy(s => s.Key).GroupBy(s => s.Value.Verification)
                .Select(g => $"{string.Join("/", g.Select(s => loc.Get($"Area.Field.{s.Key}")))} [{loc.Get($"Area.Verification.{g.Key}")}]")));
    }

    /// <summary>図の読み方の注記。当てはまるものだけを返す。</summary>
    public static IReadOnlyList<string> Notes(ActionPreview preview, ILocalizer loc)
    {
        List<string> notes = [];
        void Add(bool condition, string key)
        {
            if (condition)
            {
                notes.Add(loc.Get(Prefix + key));
            }
        }

        var drawn = preview.Regions.Where(r => r.Shape != null).ToList();
        Add(preview.Regions.Any(r => r.Area.Note == AreaNote.Movement), "Movement");
        Add(drawn.Count == 0 && preview.Regions.All(r => r.Area.Note != AreaNote.Movement), "NoArea");
        Add(preview.Effects?.FollowUp != null, "FollowUp");
        Add(drawn.Any(r => r.Effect?.Effects.Any(e => e.IsRadiusUnverified) == true), "Note.Radius");
        Add(preview.Anchors.Contains(PreviewAnchor.Object), "Note.Object");
        Add(preview.Anchors.Contains(PreviewAnchor.LinkedAlly), "Note.LinkedAlly");
        Add(preview.Regions.Any(r => r.IsHeadingAssumed), "Note.Heading");
        Add(drawn.Any(r => r.Area.Origin is EffectOrigin.SelfFront or EffectOrigin.SelfBack), "Note.Facing");
        Add(drawn.Count > 0 || preview.UsesTarget, "Note.Hitbox");
        return notes;
    }

    private static string Short(PreviewRegion region, int index, int count, ILocalizer loc)
    {
        var dimensions = AreaEffect.RequiredDimensions(region.Area.Shape).Where(f => region.Area.GetDimension(f) != null)
            .Select(f => string.Format(CultureInfo.InvariantCulture, loc.Get($"Area.Dimension.{f}"), Number(region.Area.GetDimension(f)!.Value))
                + (region.Area.UnverifiedFields.Contains(f) ? "?" : string.Empty)).ToList();
        if (dimensions.Count == 0)
        {
            dimensions.Add(loc.Get($"Area.Shape.{region.Area.Shape}"));
        }

        var categories = region.Effect?.Categories.Where(c => c != EffectCategory.Unknown).Select(c => loc.Get($"{Prefix}Category.{c}")).ToList() ?? [];
        var text = string.Join(" ", new[] { string.Join(loc.Get("Area.Separator"), dimensions), string.Join("+", categories) }.Where(t => t.Length > 0));
        return count > 1 ? Fill(loc, "RegionShort", index + 1, text) : text;
    }

    private static string Effects(RangeEffect? effect, ILocalizer loc)
    {
        var groups = (effect?.Effects ?? []).Select(e => (Category: EffectCategories.Of(e.Kind), e.Recipient, Conditional: e.Trigger != EffectTrigger.OnUse))
            .Where(e => e.Category != EffectCategory.Unknown).Distinct().ToList();
        return groups.Count == 0
            ? loc.Get($"{Prefix}Category.{EffectCategory.Unknown}")
            : string.Join(loc.Get("Area.ListSeparator"), groups.Select(g =>
                loc.Get($"{Prefix}Category.{g.Category}") + loc.Get($"{Prefix}Recipient.{g.Recipient}") + (g.Conditional ? loc.Get($"{Prefix}Conditional") : string.Empty)));
    }

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Fill(ILocalizer loc, string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, loc.Get(Prefix + key), args);
}
