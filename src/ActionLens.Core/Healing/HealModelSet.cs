// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Healing;

/// <summary>1つのレベルの基準値と、回復力の係数。</summary>
/// <param name="Main">主能力値の基準値。</param>
/// <param name="Sub">クリティカル、不屈、速度の基準値(<see cref="LevelParameters"/>)。</param>
/// <param name="Divisor">副能力値を割る値(同上)。</param>
/// <param name="Coefficient">主能力値が回復量に効く強さ。確定した値ではない。</param>
/// <param name="Basis"><paramref name="Coefficient"/> の根拠。</param>
public sealed record HealLevelModel(int Level, int Main, int Sub, int Divisor, decimal Coefficient, ValueBasis Basis, string Source);

/// <summary>実測が計算モデルと矛盾しなかった条件。</summary>
public sealed record VerifiedCondition(
    int ClassJobId, int Level, EffectActor Actor, IReadOnlyList<VarianceRule> Kinds, int Observations, string Source);

/// <summary>説明文だけでは実行主体が分からないアクション。</summary>
public sealed record HealActorData(uint ActionId, string NameJa, string NameEn, EffectActor Actor, ValueBasis Basis, string Source);

/// <summary>スタックを1つずつ消費して回復し、効果の終了時に残りのスタック数に応じて回復する設置物(リタージー・オブ・ベル)。</summary>
/// <param name="TriggeredPotency">スタックを1つ消費する回復(被弾時)の回復力。説明文の値と一致しなければ使わない。</param>
/// <param name="Stacks">最初のスタック数。被弾時の回復の最大回数。</param>
/// <param name="PotencyPerRemainingStack">終了時・再使用時の、残り1スタックあたりの回復力。説明文の値と一致しなければ使わない。</param>
/// <param name="ObservedRatioMinimum">本人の回復に対する比の、実測の最小。将来の回復量を保証する範囲ではない。</param>
/// <param name="ObservedRatioMaximum">同じく最大。</param>
public sealed record HealStackData(
    uint ActionId, string NameJa, int TriggeredPotency, int Stacks, int PotencyPerRemainingStack, decimal ObservedRatioMinimum,
    decimal ObservedRatioMaximum, ValueBasis Basis, string Source);

/// <summary>
/// 速度が効くかを区別できる条件での実測。tick では倍率を掛けた値と、着弾では掛けない値と矛盾しなかった。
/// 技、レベル、tick の種類(設置時かその後か)ごとに持ち、ほかの技の根拠にはしない。
/// </summary>
public sealed record SpeedMeasurement(uint ActionId, string NameJa, string NameEn, int Level, IReadOnlyList<PartRole> Roles, int Observations, string Source);

/// <summary>HP換算に使う、測定と資料に基づく値(heal-model.json)。式そのものは <see cref="HealEstimator"/> にある。</summary>
public sealed class HealModelSet
{
    public const int SupportedSchemaVersion = 1;

    private const string ResourceName = "ActionLens.Core.Data.heal-model.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly Dictionary<int, HealLevelModel> levels = [];
    private readonly Dictionary<uint, HealActorData> actors = [];
    private readonly Dictionary<uint, HealStackData> stacked = [];

    private HealModelSet(HealModelFile? file, IEnumerable<string> issues)
    {
        var found = issues.ToList();
        foreach (var level in file?.Levels ?? [])
        {
            if (level is not { Main: > 0, Coefficient: > 0 } || level.Source.Length == 0 || LevelParameters.Find(level.Level) is not { } row
                || !levels.TryAdd(level.Level, new(level.Level, level.Main, row.Sub, row.Divisor, level.Coefficient, level.Basis, level.Source)))
            {
                found.Add($"レベル {level.Level} の値が不正か、重複している");
            }
        }

        foreach (var actor in file?.Actors ?? [])
        {
            if (actor.Source.Length == 0 || !actors.TryAdd(actor.ActionId, actor))
            {
                found.Add($"実行主体のデータ {actor.ActionId} が不正か、重複している");
            }
        }

        foreach (var s in file?.StackedHeals ?? [])
        {
            if (s is not { TriggeredPotency: > 0, Stacks: > 0, PotencyPerRemainingStack: > 0 } || s.ObservedRatioMinimum > s.ObservedRatioMaximum
                || s.Source.Length == 0 || !stacked.TryAdd(s.ActionId, s))
            {
                found.Add($"スタック型の回復のデータ {s.ActionId} が不正か、重複している");
            }
        }

        SpeedMeasurements = file?.SpeedMeasurements ?? [];
        found.AddRange(SpeedMeasurements.Where(m => m.Observations <= 0 || m.Roles.Count == 0 || m.Source.Length == 0)
            .Select(m => $"速度の実測 {m.ActionId} が不正"));
        Verified = file?.Verified ?? [];
        found.AddRange(Verified.Where(v => !levels.ContainsKey(v.Level)).Select(v => $"検証済みの条件のレベル {v.Level} に係数がない"));
        Issues = found;
    }

    public IReadOnlyCollection<HealLevelModel> Levels => levels.Values;

    public IReadOnlyCollection<HealActorData> Actors => actors.Values;

    public IReadOnlyCollection<HealStackData> StackedHeals => stacked.Values;

    public IReadOnlyList<VerifiedCondition> Verified { get; }

    public IReadOnlyList<SpeedMeasurement> SpeedMeasurements { get; }

    public IReadOnlyList<string> Issues { get; }

    public HealLevelModel? FindLevel(int level) => levels.GetValueOrDefault(level);

    public HealActorData? FindActor(uint actionId) => actors.GetValueOrDefault(actionId);

    /// <summary>計算に使う実行主体。説明文だけでは分からない技は、データで補う。HP換算と相当威力の両方がこれを使う。</summary>
    public EffectActor ActorOf(uint actionId, EffectActor described) => FindActor(actionId)?.Actor ?? described;

    public HealStackData? FindStacked(uint actionId) => stacked.GetValueOrDefault(actionId);

    public VerifiedCondition? FindVerified(int classJobId, int level, EffectActor actor) =>
        Verified.FirstOrDefault(v => v.ClassJobId == classJobId && v.Level == level && v.Actor == actor);

    public static HealModelSet LoadEmbedded()
    {
        using var stream = typeof(HealModelSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"埋め込みリソースがない: {ResourceName}");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>読み込めないデータは例外にせず <see cref="Issues"/> に入れる。HP換算だけが「未対応」になる。</summary>
    public static HealModelSet Parse(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize<HealModelFile>(json, Options);
            return file?.SchemaVersion == SupportedSchemaVersion
                ? new(file, [])
                : new(null, [$"対応していない schemaVersion: {file?.SchemaVersion}"]);
        }
        catch (JsonException ex)
        {
            return new(null, [$"読み込めない: {ex.Message}"]);
        }
    }

    private sealed record HealModelFile(
        int SchemaVersion, string GameVersion, IReadOnlyList<HealLevelData> Levels, IReadOnlyList<VerifiedCondition> Verified,
        IReadOnlyList<HealActorData> Actors, IReadOnlyList<HealStackData>? StackedHeals = null, IReadOnlyList<SpeedMeasurement>? SpeedMeasurements = null);

    /// <summary>基準値と除数は持たない(<see cref="LevelParameters"/> だけに置く)。</summary>
    private sealed record HealLevelData(int Level, int Main, decimal Coefficient, ValueBasis Basis, string Source);
}
