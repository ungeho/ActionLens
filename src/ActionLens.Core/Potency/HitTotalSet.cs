// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Potency;

/// <summary>説明文では1回分か合計か決まらない多段攻撃を、合計の威力とみなす個別の例外。</summary>
public sealed record HitTotalData
{
    public required uint ActionId { get; init; }

    /// <summary>説明文に書かれた攻撃回数。</summary>
    public required int Hits { get; init; }

    /// <summary>根拠を確かめたときの、条件を評価した後の英語の行。これと一致する行だけに使う。</summary>
    public required IReadOnlyList<string> ExpectedLines { get; init; }

    public required string Evidence { get; init; }

    public required IReadOnlyList<string> Sources { get; init; }
}

/// <summary>
/// 別のアクションの効果中に、攻撃回数が変わるアクション(乱れ撃ち効果中のリフルジェントアローなど)。
/// どの効果がどの技の回数を変えるかだけをここで決め、回数と対象の技は、効果の説明文(「{技の英語名} will strike the selected target three times」)と
/// 一致するレベルだけに使う。1回あたりの威力は、その技の説明文の威力。
/// </summary>
public sealed record HitGrantData
{
    /// <summary>効果を付与するアクション。</summary>
    public required uint SourceActionId { get; init; }

    /// <summary>効果中の攻撃回数。</summary>
    public required int Hits { get; init; }

    /// <summary>回数が変わる技(レベルで名前が変わる技を含む)。</summary>
    public required IReadOnlyList<uint> ActionIds { get; init; }

    public required string Evidence { get; init; }

    public required IReadOnlyList<string> Sources { get; init; }
}

/// <summary>検証済みの例外の一覧。ここにない多段攻撃は、合計とみなさない。</summary>
public sealed class HitTotalSet
{
    private const int SupportedSchemaVersion = 2;
    private const string ResourceName = "ActionLens.Core.Data.hit-totals.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly Dictionary<uint, HitTotalData> byId;

    private HitTotalSet(Dictionary<uint, HitTotalData> byId, IReadOnlyList<HitGrantData> grants, IReadOnlyList<string> issues)
    {
        this.byId = byId;
        Grants = grants;
        Issues = issues;
    }

    /// <summary>効果中に攻撃回数が変わる技。</summary>
    public IReadOnlyList<HitGrantData> Grants { get; }

    /// <summary>技 <paramref name="actionId"/> の攻撃回数を変える効果。</summary>
    public IEnumerable<HitGrantData> GrantsFor(uint actionId) => Grants.Where(g => g.ActionIds.Contains(actionId));

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<HitTotalData> Actions => byId.Values;

    public HitTotalData? Find(uint actionId) => byId.GetValueOrDefault(actionId);

    public static HitTotalSet LoadEmbedded()
    {
        using var stream = typeof(HitTotalSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のある項目は使わず、理由を <see cref="Issues"/> に残す。</summary>
    public static HitTotalSet Parse(string json)
    {
        HitTotalFile? file;
        try
        {
            file = JsonSerializer.Deserialize<HitTotalFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new([], [], [$"多段攻撃の例外を読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Actions: not null })
        {
            return new([], [], ["多段攻撃の例外の schemaVersion に対応していない"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, HitTotalData>();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            var data = group.First();
            var problem = group.Count() > 1 ? "定義が重複している"
                : data.Hits < 2 || data.ExpectedLines.Count == 0 ? "回数か、対象の行がない"
                : string.IsNullOrWhiteSpace(data.Evidence) || data.Sources.Count == 0 ? "根拠か出典がない"
                : null;
            if (problem == null)
            {
                result.Add(group.Key, data);
            }
            else
            {
                issues.Add($"Action {group.Key}: {problem}");
            }
        }

        var grants = new List<HitGrantData>();
        foreach (var grant in file.Grants ?? [])
        {
            var problem = grant.Hits < 2 || grant.ActionIds is not { Count: > 0 } ? "回数か、対象の技がない"
                : grant.ActionIds.Contains(grant.SourceActionId) || grant.ActionIds.Distinct().Count() != grant.ActionIds.Count ? "対象の技が重複しているか、効果のアクションと同じ"
                : string.IsNullOrWhiteSpace(grant.Evidence) || grant.Sources is not { Count: > 0 } ? "根拠か出典がない"
                : grant.ActionIds.Any(id => grants.Any(g => g.ActionIds.Contains(id)) || result.ContainsKey(id)) ? "対象の技に、ほかの例外がある"
                : null;
            if (problem == null)
            {
                grants.Add(grant);
            }
            else
            {
                issues.Add($"Action {grant.SourceActionId} の回数の変化: {problem}");
            }
        }

        return new(result, grants, issues);
    }

    private sealed record HitTotalFile
    {
        public required int SchemaVersion { get; init; }

        public required IReadOnlyList<HitTotalData> Actions { get; init; }

        public IReadOnlyList<HitGrantData>? Grants { get; init; }
    }
}
