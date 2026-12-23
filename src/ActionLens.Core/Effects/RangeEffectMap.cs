// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Effects;

/// <summary>説明文だけでは機械的に決められない、範囲と効果の対応。</summary>
public sealed record RangeEffectMapping
{
    public required uint ActionId { get; init; }

    /// <summary>確認用の名称。照合には使わない。</summary>
    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required IReadOnlyList<MappedRange> Ranges { get; init; }

    /// <summary>効果が別アクションの説明文に書かれている場合の、そのID。</summary>
    public uint? RelatedActionId { get; init; }

    public required string Reason { get; init; }

    public required string GameVersion { get; init; }
}

public sealed record MappedRange(string Key, IReadOnlyList<EffectKind> Kinds);

public enum FollowUpRelation
{
    /// <summary>後に使うアクションを変化させる、または使えるようにする。</summary>
    Enables,

    /// <summary>このアクション自身が、状況に応じて別のアクションになる。</summary>
    Becomes,
}

/// <summary>直接の効果がなく、別のアクションを通じて効果が出るアクション。</summary>
public sealed record FollowUpMapping
{
    public required uint ActionId { get; init; }

    /// <summary>確認用の名称。照合には使わない。</summary>
    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required FollowUpRelation Relation { get; init; }

    public required IReadOnlyList<FollowUpTarget> Targets { get; init; }

    public required string GameVersion { get; init; }
}

/// <param name="ActionId">後続または変化先のアクション。</param>
/// <param name="Evidence">このアクションの説明文にあるはずの文言。なければ、その対応は使わない。</param>
public sealed record FollowUpTarget(uint ActionId, string Evidence);

/// <summary>理由を付けて登録したアクション。意図して専用の色や図形を付けないもの(未分類とは区別する)と、ペットが動くもの。</summary>
public sealed record PlainActionMapping
{
    public required uint ActionId { get; init; }

    /// <summary>確認用の名称。照合には使わない。</summary>
    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required string Reason { get; init; }

    public required string GameVersion { get; init; }
}

public sealed class RangeEffectMap
{
    private const string ResourceName = "ActionLens.Core.Data.range-effects.json";
    private readonly Dictionary<uint, RangeEffectMapping> byId = [];
    private readonly Dictionary<uint, FollowUpMapping> followUps = [];
    private readonly Dictionary<uint, PlainActionMapping> plain = [];
    private readonly Dictionary<uint, PlainActionMapping> petMovements = [];

    private RangeEffectMap(
        IEnumerable<RangeEffectMapping> mappings,
        IEnumerable<FollowUpMapping> followUpMappings,
        IEnumerable<PlainActionMapping> plainMappings,
        IEnumerable<PlainActionMapping> petMovementMappings,
        string? problem = null)
    {
        List<string> issues = problem == null ? [] : [problem];
        foreach (var mapping in mappings)
        {
            if (mapping.Ranges.Count == 0 || mapping.Ranges.Any(r => r.Kinds.Count == 0)
                || mapping.Ranges.DistinctBy(r => r.Key).Count() != mapping.Ranges.Count)
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 範囲か効果が空、または範囲が重複している");
            }
            else if (!byId.TryAdd(mapping.ActionId, mapping))
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 同じアクションの定義が複数ある");
            }
        }

        foreach (var mapping in followUpMappings)
        {
            if (mapping.Targets.Count == 0)
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 後続アクションが1つも登録されていない");
            }
            else if (mapping.Targets.Any(t => t.ActionId == mapping.ActionId))
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 後続アクションに自分自身が登録されている");
            }
            else if (mapping.Targets.Where(t => string.IsNullOrWhiteSpace(t.Evidence)).ToList() is { Count: > 0 } missing)
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 後続アクション {string.Join("、", missing.Select(t => t.ActionId))} の根拠がない");
            }
            else if (!followUps.TryAdd(mapping.ActionId, mapping))
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 後続アクションの定義が複数ある");
            }
        }

        foreach (var mapping in plainMappings)
        {
            if (byId.ContainsKey(mapping.ActionId) || followUps.ContainsKey(mapping.ActionId) || !plain.TryAdd(mapping.ActionId, mapping))
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 専用の表示を付けない定義が、ほかの定義と重複している");
            }
        }

        foreach (var mapping in petMovementMappings)
        {
            if (!petMovements.TryAdd(mapping.ActionId, mapping))
            {
                issues.Add($"{mapping.ActionId} {mapping.NameJa}: 同じアクションの定義が複数ある");
            }
        }

        Issues = issues;
    }

    /// <summary>使わなかった定義とその理由。</summary>
    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<RangeEffectMapping> Mappings => byId.Values;

    public IReadOnlyCollection<FollowUpMapping> FollowUps => followUps.Values;

    public IReadOnlyCollection<PlainActionMapping> IntentionallyPlain => plain.Values;

    public RangeEffectMapping? Find(uint actionId) => byId.GetValueOrDefault(actionId);

    public FollowUpMapping? FindFollowUp(uint actionId) => followUps.GetValueOrDefault(actionId);

    public bool IsIntentionallyPlain(uint actionId) => plain.ContainsKey(actionId);

    /// <summary>説明文の移動が、自分ではなくペットや設置物のものだと分かっているアクション。</summary>
    public IReadOnlyCollection<PlainActionMapping> PetMovements => petMovements.Values;

    public bool IsPetMovement(uint actionId) => petMovements.ContainsKey(actionId);

    public static RangeEffectMap LoadEmbedded()
    {
        using var stream = typeof(RangeEffectMap).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソース {ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のある定義だけを除き、理由を <see cref="Issues"/> に残す。</summary>
    public static RangeEffectMap Parse(string json)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        try
        {
            return JsonSerializer.Deserialize<MapFile>(json, options) is { SchemaVersion: 2, Actions: not null, FollowUps: not null } file
                ? new(file.Actions, file.FollowUps, file.IntentionallyPlain ?? [], file.PetMovements ?? [])
                : new([], [], [], [], "範囲と効果の対応データの schemaVersion に対応していない");
        }
        catch (JsonException ex)
        {
            return new([], [], [], [], $"範囲と効果の対応データを読み取れない: {ex.Message}");
        }
    }

    private sealed record MapFile(int SchemaVersion, 
        IReadOnlyList<RangeEffectMapping> Actions,
        IReadOnlyList<FollowUpMapping> FollowUps,
        IReadOnlyList<PlainActionMapping>? IntentionallyPlain = null,
        IReadOnlyList<PlainActionMapping>? PetMovements = null);
}
