// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;

namespace ActionLens.Core.Sustained;

/// <summary>継続効果の例外データのJSON。形式は docs/継続効果の表示.md を参照。</summary>
/// <remarks>知らない項目があれば読み込みに失敗する。固定のペット係数など、意図しない値を紛れ込ませないため。</remarks>
public sealed record SustainedEffectFile
{
    public required int SchemaVersion { get; init; }

    public required IReadOnlyList<SustainedActionData> Actions { get; init; }
}

public sealed record SustainedActionData
{
    public required uint ActionId { get; init; }

    /// <summary>人が読むための名称。集計ツールがゲームデータと照合する。表示には使わない。</summary>
    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    /// <summary>確認したゲームバージョン。</summary>
    public required string GameVersion { get; init; }

    /// <summary>説明文の継続効果の順番に対応する。</summary>
    public required IReadOnlyList<SustainedEffectData> Effects { get; init; }
}

/// <summary>説明文だけでは決まらない点。書かない項目は、既定の扱いになる。</summary>
public sealed record SustainedEffectData
{
    public TickDelivery? Delivery { get; init; }

    public SustainedActivation? Activation { get; init; }

    public SustainedTermination? Termination { get; init; }

    /// <summary>継続時間の行が効果の値から離れている場合に、その直前の行の先頭を書く。時間そのものは書かない。</summary>
    public string? DurationAfterLine { get; init; }

    public Sourced<decimal>? IntervalSeconds { get; init; }

    public TickData? Ticks { get; init; }

    public Sourced<EffectActor>? Actor { get; init; }

    public ExclusiveUseData? ExclusiveUse { get; init; }

    public ModifierData? Modifier { get; init; }
}

/// <param name="ExpectedDurationSeconds">回数の前提になる継続時間。今の説明文と違えば、この回数は使わない。</param>
public sealed record TickData(
    int? Initial, int Minimum, int Maximum, int ExpectedDurationSeconds, ValueBasis Basis, string Source);

/// <param name="Ticks">再使用するまでに発生する回数。</param>
public sealed record ExclusiveUseData(int Ticks, int ExpectedDurationSeconds, ValueBasis Basis, string Source);

/// <summary>自身の補正が、この効果のどこに乗るか。割合は説明文から読むので、ここには書かない。</summary>
public sealed record ModifierData(
    Sourced<bool>? Immediate = null, Sourced<bool>? InitialTick = null, Sourced<bool>? PeriodicTick = null);

public sealed class SustainedEffectSet
{
    public const int SupportedSchemaVersion = 1;

    private const string ResourceName = "ActionLens.Core.Data.sustained-effects.json";

    private static readonly JsonSerializerOptions JsonOptions = new(CorrectionSet.JsonOptions) { RespectRequiredConstructorParameters = true };

    private readonly Dictionary<uint, SustainedActionData> byId;

    private SustainedEffectSet(Dictionary<uint, SustainedActionData> byId, IReadOnlyList<string> issues)
    {
        this.byId = byId;
        Issues = issues;
    }

    public static SustainedEffectSet Empty { get; } = new([], []);

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<SustainedActionData> Actions => byId.Values;

    public SustainedActionData? Find(uint actionId) => byId.GetValueOrDefault(actionId);

    public static SustainedEffectSet LoadEmbedded()
    {
        using var stream = typeof(SustainedEffectSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソースがない: {ResourceName}");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のあるアクションのデータは読み込まず、<see cref="Issues"/> に理由を残す。</summary>
    public static SustainedEffectSet Parse(string json)
    {
        SustainedEffectFile? file;
        try
        {
            file = JsonSerializer.Deserialize<SustainedEffectFile>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new([], [$"JSON を読み込めない: {ex.Message}"]);
        }

        if (file?.SchemaVersion != SupportedSchemaVersion)
        {
            return new([], [$"未対応の schemaVersion: {file?.SchemaVersion}"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, SustainedActionData>();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            List<string> errors = group.Count() > 1 ? [$"重複した定義が {group.Count()} 件ある"] : [.. Validate(group.First())];
            if (errors.Count > 0)
            {
                issues.AddRange(errors.Select(e => $"Action {group.Key}: {e}"));
                continue;
            }

            result.Add(group.Key, group.First());
        }

        return new(result, issues);
    }

    private static IEnumerable<string> Validate(SustainedActionData action)
    {
        if (action.ActionId == 0 || action.Effects.Count == 0)
        {
            yield return "actionId が 0、または effects が空";
        }

        if (string.IsNullOrWhiteSpace(action.GameVersion))
        {
            yield return "gameVersion が空";
        }

        foreach (var e in action.Effects)
        {
            if (e.Ticks is { } t && (t.Minimum < 1 || t.Maximum < t.Minimum || t.Initial < 0 || t.Initial > t.Minimum))
            {
                yield return "ticks の回数が正しくない";
            }

            if (e.ExclusiveUse is { Ticks: < 1 })
            {
                yield return "exclusiveUse の回数が正しくない";
            }

            if (e.IntervalSeconds is { Value: <= 0 })
            {
                yield return "intervalSeconds が正でない";
            }

            var sources = new[]
            {
                e.IntervalSeconds?.Source, e.Ticks?.Source, e.Actor?.Source, e.ExclusiveUse?.Source,
                e.Modifier?.Immediate?.Source, e.Modifier?.InitialTick?.Source, e.Modifier?.PeriodicTick?.Source,
            };
            if (sources.Any(s => s != null && string.IsNullOrWhiteSpace(s)))
            {
                yield return "source が空";
            }
        }
    }
}
