// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;
using ActionLens.Core.Areas;

namespace ActionLens.Core.Timing;

/// <summary>効果適用遅延を、固定値として扱えるか。</summary>
public enum DelayAdoption
{
    /// <summary>採用した固定値がある。</summary>
    Adopted,

    /// <summary>採用した後に、アクションのデータが変わった。同じ技とみなせないので表示しない。</summary>
    DataChanged,

    /// <summary>先頭の対象では一定だが、ほかの対象で違う。</summary>
    HeldForOtherTargets,

    /// <summary>隣り合う2つの周期に分かれる。</summary>
    TwoAdjacent,

    /// <summary>1つの値で表せない。</summary>
    Varied,

    /// <summary>件数が足りない。</summary>
    TooFew,

    /// <summary>使用の記録はあるが、適用の時刻を取得できていない。遅延がないという意味ではない。</summary>
    NotObserved,

    /// <summary>使用の記録がない。</summary>
    NoRecord,
}

/// <summary>採用した値について、確かめていないこと。</summary>
public enum DelayCondition
{
    /// <summary>測定したゲームバージョンと、今のバージョンが違う。</summary>
    GameVersion,

    /// <summary>2体以上に適用されたとき。</summary>
    MultipleTargets,

    /// <summary>ほかのエリア。記録が1つのエリアだけ。</summary>
    OtherZones,

    /// <summary>ACT のログ以外の測り方。</summary>
    OtherMeasurement,

    /// <summary>BossMod の値と1周期以上違い、理由が分からない。</summary>
    ReferenceMismatch,

    /// <summary>混雑時や、別のデータセンター。</summary>
    Congestion,

    /// <summary>サーバーが効果を判定した時刻との関係。</summary>
    ServerJudgement,
}

public sealed record DelayZone(string Name, int Count);

/// <summary>採用した1つのアクションの値。<c>tools/ActionTimingReport --adopt</c> が書き出す。</summary>
public sealed record ApplicationDelayData
{
    public required uint ActionId { get; init; }

    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required double MedianMs { get; init; }

    public required double MinMs { get; init; }

    public required double MaxMs { get; init; }

    /// <summary>サーバーの周期の数。すべての記録で同じ。</summary>
    public required int Ticks { get; init; }

    public required int Count { get; init; }

    /// <summary>記録のあるエリア。名前は ACT のログのまま。</summary>
    public required IReadOnlyList<DelayZone> Zones { get; init; }

    /// <summary>適用された効果の種類(damage、heal、status、other)。</summary>
    public required IReadOnlyList<string> Effects { get; init; }

    /// <summary>プラグインの計測機能でも、同じ値を確かめたか。</summary>
    public bool MeasuredByClient { get; init; }

    /// <summary>BossMod の値と1周期以上違うか。</summary>
    public bool DiffersFromReference { get; init; }

    /// <summary>採用したときのアクションのデータ。変わっていたら、値を使わない。</summary>
    public required RawActionData Raw { get; init; }

    /// <summary>状態を付けるだけの技か。遅延は、状態が付くまでの時間になる。</summary>
    [JsonIgnore]
    public bool IsStatusOnly => Effects.Contains("status") && !Effects.Contains("damage") && !Effects.Contains("heal");
}

public sealed record DelayNotAdopted(uint ActionId, DelayAdoption Reason);

public sealed record ApplicationDelayFile
{
    public required int SchemaVersion { get; init; }

    /// <summary>測定したゲームバージョン。</summary>
    public required string GameVersion { get; init; }

    public required double PeriodMs { get; init; }

    public required string Source { get; init; }

    public required IReadOnlyList<ApplicationDelayData> Actions { get; init; }

    public required IReadOnlyList<DelayNotAdopted> NotAdopted { get; init; }
}

/// <summary>1つのアクションについて分かっている、効果適用遅延。</summary>
/// <param name="Data">採用した値。<see cref="DelayAdoption.DataChanged"/> のときも残すが、表示には使わない。</param>
/// <param name="IsArea">範囲に効果のある技か。値は1体だけに適用された記録なので、そのことを示す。</param>
/// <param name="CurrentVersion">今のゲームバージョン。取得できなければ null。</param>
public sealed record ApplicationDelayInfo(
    DelayAdoption Status, ApplicationDelayData? Data, bool IsArea, string MeasuredVersion, string? CurrentVersion, double PeriodMs, string Source,
    IReadOnlyList<DelayCondition> Unverified)
{
    public bool VersionMatches => CurrentVersion == MeasuredVersion;
}

/// <summary>固定値として採用した効果適用遅延の一覧。</summary>
public sealed class ApplicationDelaySet
{
    public const int SupportedSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.application-delays.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly ApplicationDelayFile? file;
    private readonly Dictionary<uint, ApplicationDelayData> adopted;
    private readonly Dictionary<uint, DelayAdoption> notAdopted;

    private ApplicationDelaySet(ApplicationDelayFile? file, Dictionary<uint, ApplicationDelayData> adopted, IReadOnlyList<string> issues)
    {
        this.file = file;
        this.adopted = adopted;
        notAdopted = file?.NotAdopted.DistinctBy(n => n.ActionId).ToDictionary(n => n.ActionId, n => n.Reason) ?? [];
        Issues = issues;
    }

    public IReadOnlyList<string> Issues { get; }

    public string MeasuredVersion => file?.GameVersion ?? string.Empty;

    public IReadOnlyCollection<ApplicationDelayData> Actions => adopted.Values;

    public static ApplicationDelaySet LoadEmbedded()
    {
        using var stream = typeof(ApplicationDelaySet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のある項目は使わず、理由を <see cref="Issues"/> に残す。</summary>
    public static ApplicationDelaySet Parse(string json)
    {
        ApplicationDelayFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ApplicationDelayFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new(null, [], [$"効果適用遅延のデータを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Actions: not null, NotAdopted: not null } || string.IsNullOrWhiteSpace(file.GameVersion))
        {
            return new(null, [], ["効果適用遅延のデータの schemaVersion に対応していないか、項目がない"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, ApplicationDelayData>();
        var excluded = file.NotAdopted.Select(n => n.ActionId).ToHashSet();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            var data = group.First();
            var problem = group.Count() > 1 || excluded.Contains(group.Key) ? "定義が重複している"
                : data.Raw.ActionId != data.ActionId || data.Raw.IsPvP ? "アクションのデータが合わない"
                : data.Count < DelayTicks.MinimumCount || data.Zones.Sum(z => z.Count) != data.Count ? "件数が条件を満たさない"
                : !(data.MinMs <= data.MedianMs && data.MedianMs <= data.MaxMs)
                    || DelayTicks.Of(data.MinMs) != data.Ticks || DelayTicks.Of(data.MaxMs) != data.Ticks ? "値と周期の数が合わない"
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

        return new(file, result, issues);
    }

    /// <param name="area">Tooltip に表示しているアクションの範囲。値は、このアクションの ID だけで引く。</param>
    /// <param name="currentVersion">今のゲームバージョン。違っていても値は返し、確かめていないことを示す。</param>
    public ApplicationDelayInfo Resolve(ActionAreaInfo area, string? currentVersion)
    {
        var id = area.Raw.ActionId;
        var data = adopted.GetValueOrDefault(id);
        var isArea = area.Effects.Any(e => e.Shape != AreaShape.SingleTarget && e.Note != AreaNote.Movement);
        var status = data == null ? notAdopted.GetValueOrDefault(id, DelayAdoption.NoRecord)
            : data.Raw == area.Raw ? DelayAdoption.Adopted
            : DelayAdoption.DataChanged;
        var unverified = new List<DelayCondition>();
        if (data != null)
        {
            Add(DelayCondition.GameVersion, currentVersion != MeasuredVersion);
            Add(DelayCondition.MultipleTargets, isArea);
            Add(DelayCondition.OtherZones, data.Zones.Count < 2);
            Add(DelayCondition.OtherMeasurement, !data.MeasuredByClient);
            Add(DelayCondition.ReferenceMismatch, data.DiffersFromReference);
            Add(DelayCondition.Congestion, true);
            Add(DelayCondition.ServerJudgement, true);
        }

        return new(status, data, isArea, MeasuredVersion, currentVersion, file?.PeriodMs ?? DelayTicks.PeriodMs, file?.Source ?? string.Empty, unverified);

        void Add(DelayCondition condition, bool applies)
        {
            if (applies) unverified.Add(condition);
        }
    }
}
