// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tests;

/// <summary>tools/ActionPotencyReport が出力した、白魔道士のアクションの生データ。</summary>
internal sealed class WhiteMageCatalog : IActionCatalog
{
    public const int Job = 24;

    private static readonly Dictionary<uint, (ActionFacts Facts, string NameJa, string DescriptionJa)> Source = JsonDocument
        .Parse(DescriptionData.Read("whm_potency_source_2026.11.25.json"))
        .RootElement.GetProperty("actions").EnumerateArray()
        .Select(e => (
            Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!,
            NameJa: e.GetProperty("nameJa").GetString()!,
            DescriptionJa: e.GetProperty("descriptionJa").GetString()!))
        .ToDictionary(x => x.Facts.Id);

    private readonly Dictionary<uint, ActionFacts> overrides = [];

    public static IEnumerable<uint> Ids => Source.Keys;

    public static string NameJa(uint id) => Source[id].NameJa;

    public static string DescriptionJa(uint id) => Source[id].DescriptionJa;

    public static PotencyProfile Parse(uint id, int level) =>
        PotencyParser.Parse(id, Source[id].Facts.EnglishDescription, Job, level);

    public WhiteMageCatalog With(uint id, Func<ActionFacts, ActionFacts> change)
    {
        overrides[id] = change(Source[id].Facts);
        return this;
    }

    public ActionFacts? Find(uint actionId) =>
        overrides.TryGetValue(actionId, out var changed) ? changed
        : Source.TryGetValue(actionId, out var source) ? source.Facts
        : null;

    public ComparisonEngine Engine(ComparisonRuleSet? rules = null) =>
        new(rules ?? ComparisonRuleSet.LoadEmbedded(), new PotencyRepository(this), new AreaResolver(CorrectionSet.LoadEmbedded()));

    public ComparisonResult Evaluate(string ruleId, int level, Func<uint, bool?>? isUnlocked = null) =>
        Engine().Evaluate(
            ComparisonRuleSet.LoadEmbedded().Rules.Single(r => r.Id == ruleId),
            new ComparisonContext(Job, level, isUnlocked ?? (_ => null)));
}
