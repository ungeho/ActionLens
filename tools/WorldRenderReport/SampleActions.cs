// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;

namespace WorldRenderReport;

/// <summary>docs/data の集計から、プラグインと同じ処理で図形を作る。</summary>
public sealed class SampleActions
{
    private static readonly PreviewScene Scene = new(new(0, 10), new(-6, 5), new(7, 5));

    private readonly Dictionary<uint, (string Name, RawActionData Raw)> actions;
    private readonly Dictionary<uint, ActionEffects> effects;
    private readonly AreaResolver resolver = new(CorrectionSet.LoadEmbedded());

    /// <param name="data">docs/data のフォルダー。</param>
    public SampleActions(string data)
    {
        actions = Read("action_areas_2026.11.25.json").ToDictionary(
            e => e.GetProperty("raw").GetProperty("actionId").GetUInt32(),
            e => (e.GetProperty("nameJa").GetString()!, e.GetProperty("raw").Deserialize<RawActionData>(ActionDiagnostics.JsonOptions)!));
        effects = Read("action_effects_2026.11.25.json").ToDictionary(
            e => e.GetProperty("id").GetUInt32(),
            e => new ActionEffects(
                [], e.GetProperty("ranges").Deserialize<List<RangeEffect>>(ActionDiagnostics.JsonOptions)!,
                e.GetProperty("followUp").Deserialize<FollowUpEffects>(ActionDiagnostics.JsonOptions), null, []));

        IEnumerable<JsonElement> Read(string file) => JsonDocument.Parse(File.ReadAllText(Path.Combine(data, file))).RootElement.GetProperty("actions").EnumerateArray();
    }

    public IEnumerable<uint> Ids => actions.Keys;

    public string Name(uint id) => actions[id].Name;

    public ActionPreview Preview(uint id)
    {
        var area = resolver.Resolve(actions[id].Raw, 100);
        return ActionPreviewBuilder.Build(area, effects[id], PreviewRange.Of(area.Raw, 24), Scene);
    }

    public WorldFigure Figure(uint id, bool showRange = true) => Figure(Preview(id), showRange);

    /// <summary>文字は描かないので、空にする。</summary>
    public static WorldFigure Figure(ActionPreview preview, bool showRange = true) =>
        WorldFigure.Build(preview, new([.. preview.Regions.Select(_ => "")], "", _ => ""), null, showRange);
}
