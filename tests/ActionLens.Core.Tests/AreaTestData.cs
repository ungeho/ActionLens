// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Xml.Linq;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Localization;
using ActionLens.Core.Ranges;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

internal static class AreaTestData
{
    public const string GameVersion = "2026.11.25.0000.0000";

    public static string Root { get; } = FindRoot();

    /// <summary>tools/ActionAreaReport が実際のゲームデータから出力したもの。</summary>
    public static IReadOnlyDictionary<uint, JsonElement> Dataset { get; } = JsonDocument
        .Parse(File.ReadAllText(Path.Combine(Root, "docs", "data", "action_areas_2026.11.25.json")))
        .RootElement.GetProperty("actions").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetUInt32());

    public static RawActionData Raw(uint id) =>
        Dataset[id].GetProperty("raw").Deserialize<RawActionData>(ActionDiagnostics.JsonOptions)!;

    public static ActionAreaInfo Resolve(uint id, int? level = 100) =>
        new AreaResolver(CorrectionSet.LoadEmbedded()).Resolve(Raw(id), level);

    public static RawActionData MakeRaw(
        byte castType, sbyte range = 0, byte effectRange = 0, byte x = 0, bool targetArea = false, bool self = true, uint id = 1) =>
        new(id, castType, range, effectRange, x, targetArea, self, false, !self, false);

    public static ActionTooltipInfo Info(ActionAreaInfo area, int level = 100, bool synced = false) => new(
        area.Raw.ActionId, area.Raw.ActionId, 139, 0, area.Raw.ActionId, level, synced,
        area.Raw.CastType, area.Raw.Range, area.Raw.EffectRange, area.Raw.XAxisModifier);

    /// <summary>生の値から求めた射程。-1 は、片手剣などの 3 とする。</summary>
    public static ActionRangeInfo Range(ActionAreaInfo area) => ActionRangeResolver.Resolve(
        ActionRangeResolver.SelectId(area.Raw.ActionId, area.Raw.ActionId, 0),
        area.Raw.Range, new(area.Raw.Range < 0 ? 3 : area.Raw.Range, RangeFailure.None), 0, null);

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ActionLens.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ActionLens.slnx が見つからない");
    }
}

/// <summary>実際の翻訳リソースを使う。キーがなければ失敗する。</summary>
internal sealed class ResxLocalizer(string fileName) : ILocalizer
{
    private readonly Dictionary<string, string> values = XDocument
        .Load(Path.Combine(AreaTestData.Root, "src", "ActionLens", "Resources", fileName))
        .Root!.Elements("data").ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);

    public static ResxLocalizer Japanese { get; } = new("Strings.ja.resx");

    public static ResxLocalizer English { get; } = new("Strings.resx");

    public string Get(string key) => values[key];
}
