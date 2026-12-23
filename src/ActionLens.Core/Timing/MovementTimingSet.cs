// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;
using ActionLens.Core.Areas;

namespace ActionLens.Core.Timing;

/// <summary>測定で確かめた移動先の決まり方。</summary>
public enum MovementDestination
{
    /// <summary>指定した対象のヒットボックスの外縁の手前。</summary>
    TargetEdge,

    /// <summary>地面で指定した位置。</summary>
    GroundLocation,

    /// <summary>使用した時点の自分の向きの前方。</summary>
    SelfForward,

    /// <summary>使用した時点の自分の向きの後方。</summary>
    SelfBackward,

    /// <summary>対象から離れる方向。使用した位置からの距離で、対象との間隔ではない。</summary>
    AwayFromTarget,

    /// <summary>自分が残したヘルズゲートの位置。</summary>
    Hellsgate,

    /// <summary>自分が設置した黒魔紋。使用要求が示す位置に着くことを確かめた。それが黒魔紋の中心であることは、説明文による。</summary>
    LeyLines,

    /// <summary>クライアントの座標は動かない。見た目の動きは測っていない。</summary>
    NoPositionChange,
}

/// <summary>移動の時刻について、確かめていないこと。</summary>
public enum MovementCondition
{
    /// <summary>測定したゲームバージョンと、今のバージョンが違う。</summary>
    GameVersion,

    /// <summary>通信遅延の大きい環境。ActionEffect が遅いと、開始が遅れる可能性がある。</summary>
    HighLatency,

    /// <summary>動き続ける対象。</summary>
    MovingTarget,

    /// <summary>高低差や障害物のある場所。</summary>
    Terrain,

    /// <summary>対象と重なった位置からの使用。</summary>
    Overlap,

    /// <summary>対象と浅く重なった位置からの使用。深く重なった位置では確かめた。</summary>
    ShallowOverlap,

    /// <summary>味方を対象とした使用。敵だけで測った。</summary>
    AllyTarget,

    /// <summary>ほかの大きさの対象。1種類の大きさだけで測った。</summary>
    OtherTargetSize,

    /// <summary>敵を選んだままの使用。対象を選ばずに測った。</summary>
    EnemySelected,

    /// <summary>対象を選ばない使用。敵を選んだまま測った。</summary>
    NoTargetSelected,

    /// <summary>測定と違う距離にあるヘルズゲートへの移動。</summary>
    OtherGateDistance,

    /// <summary>サーバー側の位置。</summary>
    ServerPosition,

    /// <summary>計測に影響しうるプラグインがない環境。</summary>
    WithoutPlugins,
}

/// <summary>測定値の中央値と範囲。</summary>
public sealed record MeasuredSpan(double Median, double Min, double Max);

/// <summary>1つの移動スキルの測定値。時刻は使用要求からの ms で、クライアントの座標による。移動先の決まり方に関係しない値は null。</summary>
public sealed record MovementTimingData
{
    public required uint ActionId { get; init; }

    public required string NameJa { get; init; }

    public required string NameEn { get; init; }

    public required MovementDestination Destination { get; init; }

    /// <summary>動いた使用の数。決まった距離を動く技では、止まって使ったものだけ。座標が動かない技では、動かないことを確かめた使用の数。</summary>
    public required int Count { get; init; }

    public required MeasuredSpan? StartMs { get; init; }

    public required MeasuredSpan? EndMs { get; init; }

    public required MeasuredSpan? DurationMs { get; init; }

    /// <summary>開始と完了を見つけたフレームと、その直前のフレームとの間隔の最大。実際の時刻は、最大でこれだけ早い。</summary>
    public required double? MaxErrorMs { get; init; }

    /// <summary>要求した時点の、ヒットボックスを除いた対象との距離(m)。負なら重なっている。</summary>
    public required MeasuredSpan? DistanceM { get; init; }

    /// <summary>測定した対象のヒットボックスの半径(m)。対象が関係しない技では空。</summary>
    public required IReadOnlyList<double> TargetRadii { get; init; }

    /// <summary>停止した自分の中心から、対象のヒットボックスの外縁まで(m)。対象が動かなかった使用だけによる。</summary>
    public required MeasuredSpan? StopToEdgeM { get; init; }

    /// <summary>要求した時点の位置から、停止した位置までの水平の直線距離(m)。対象への接近では、使った距離で決まるので null。</summary>
    public required MeasuredSpan? TravelM { get; init; }

    /// <summary>要求で指定した位置と、停止した位置との差の最大(m)。</summary>
    public required double? MaxLocationErrorM { get; init; }

    /// <summary>自分の向きで決まる技のうち、敵を選んだまま使った数。方向だけの確認なので、歩きながらの使用も含む。</summary>
    public required int EnemySelectedCount { get; init; }

    /// <summary>味方を対象とした使用の数。対象の種類を記録していない古い測定は数えない。</summary>
    public required int AllyCount { get; init; }

    /// <summary>対象と重なった位置から使い、動かなかった使用の数。0 は、確かめていないという意味。</summary>
    public required int OverlapStationaryCount { get; init; }

    /// <summary>測定したときのアクションのデータ。変わっていたら、値を使わない。</summary>
    public required RawActionData Raw { get; init; }

    /// <summary>件数が少なく、参考値として示すか。</summary>
    [JsonIgnore]
    public bool IsReference => Count < DelayTicks.MinimumCount;

    /// <summary>味方も対象にできるが、敵だけで測ったか。結果を敵に限って示す。</summary>
    [JsonIgnore]
    public bool IsEnemyOnly => Destination == MovementDestination.TargetEdge && Raw.CanTargetParty && AllyCount == 0;

    /// <summary>移動先の決まり方に必要な値がそろい、範囲が正しいか。</summary>
    internal bool HasValidValues()
    {
        MeasuredSpan?[] times = [StartMs, EndMs, DurationMs];
        if (times.Append(DistanceM).Append(StopToEdgeM).Append(TravelM).Any(s => s != null && !(s.Min <= s.Median && s.Median <= s.Max))) return false;
        if (Destination == MovementDestination.NoPositionChange)
        {
            return times.All(s => s == null) && MaxErrorMs == null && StopToEdgeM == null && TravelM == null && MaxLocationErrorM == null;
        }

        return StartMs is { Min: >= 0 } && EndMs != null && DurationMs != null && StartMs.Max < EndMs.Min && MaxErrorMs >= 0
            && (Destination == MovementDestination.TargetEdge) == (StopToEdgeM is { Min: > 0 } && DistanceM != null && TargetRadii.Count > 0)
            && (Destination == MovementDestination.TargetEdge) == (TravelM is not { Min: > 0 })
            && (Destination is MovementDestination.GroundLocation or MovementDestination.Hellsgate or MovementDestination.LeyLines) == (MaxLocationErrorM >= 0)
            && (Destination != MovementDestination.AwayFromTarget || (DistanceM != null && TargetRadii.Count > 0));
    }
}

public sealed record MovementTimingFile
{
    public required int SchemaVersion { get; init; }

    public required string GameVersion { get; init; }

    public required string Source { get; init; }

    public required int Level { get; init; }

    /// <summary>自分のヒットボックスの半径(m)。停止位置が固定の距離か、半径の合計かは区別できていない。</summary>
    public required double SelfRadius { get; init; }

    /// <summary>計測中に読み込まれていた、計測に影響しうるプラグイン。</summary>
    public required IReadOnlyList<string> TimingPlugins { get; init; }

    public required IReadOnlyList<MovementTimingData> Actions { get; init; }
}

/// <summary>1つのアクションについて分かっている、移動の時刻と停止位置。</summary>
/// <param name="Data">測定値。<paramref name="DataChanged"/> のときも残すが、表示には使わない。</param>
/// <param name="DataChanged">測定した後に、アクションのデータが変わった。</param>
public sealed record MovementTimingInfo(
    MovementTimingData Data, bool DataChanged, string MeasuredVersion, string? CurrentVersion, int Level, double SelfRadius, string Source,
    IReadOnlyList<string> TimingPlugins, IReadOnlyList<MovementCondition> Unverified)
{
    public bool VersionMatches => CurrentVersion == MeasuredVersion;
}

/// <summary>測定した移動スキルの一覧。測っていない技には、同じ方式の技でも値を当てはめない。</summary>
public sealed class MovementTimingSet
{
    public const int SupportedSchemaVersion = 2;
    private const string ResourceName = "ActionLens.Core.Data.movement-timings.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly MovementTimingFile? file;
    private readonly Dictionary<uint, MovementTimingData> actions;

    private MovementTimingSet(MovementTimingFile? file, Dictionary<uint, MovementTimingData> actions, IReadOnlyList<string> issues)
    {
        this.file = file;
        this.actions = actions;
        Issues = issues;
    }

    public IReadOnlyList<string> Issues { get; }

    public IReadOnlyCollection<MovementTimingData> Actions => actions.Values;

    public static MovementTimingSet LoadEmbedded()
    {
        using var stream = typeof(MovementTimingSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のある項目は使わず、理由を <see cref="Issues"/> に残す。</summary>
    public static MovementTimingSet Parse(string json)
    {
        MovementTimingFile? file;
        try
        {
            file = JsonSerializer.Deserialize<MovementTimingFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new(null, [], [$"移動の時刻のデータを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Actions: not null, TimingPlugins: not null } || string.IsNullOrWhiteSpace(file.GameVersion))
        {
            return new(null, [], ["移動の時刻のデータの schemaVersion に対応していないか、項目がない"]);
        }

        var issues = new List<string>();
        var result = new Dictionary<uint, MovementTimingData>();
        foreach (var group in file.Actions.GroupBy(a => a.ActionId))
        {
            var data = group.First();
            var problem = group.Count() > 1 ? "定義が重複している"
                : data.Raw.ActionId != data.ActionId || data.Raw.IsPvP ? "アクションのデータが合わない"
                : data.Count < 1 || data.OverlapStationaryCount < 0 || data.AllyCount < 0 || data.EnemySelectedCount < 0 || data.EnemySelectedCount > data.Count ? "件数か条件がない"
                : !data.HasValidValues() ? "値の範囲が合わない"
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

    /// <summary>測定した技でなければ null。値は、表示しているアクションの ID だけで引く。</summary>
    public MovementTimingInfo? Resolve(RawActionData raw, string? currentVersion)
    {
        if (file == null || !actions.TryGetValue(raw.ActionId, out var data))
        {
            return null;
        }

        var unverified = new List<MovementCondition>();
        if (currentVersion != file.GameVersion)
        {
            unverified.Add(MovementCondition.GameVersion);
        }

        var destination = data.Destination;
        var toTarget = destination == MovementDestination.TargetEdge;
        var bySelf = destination is MovementDestination.SelfForward or MovementDestination.SelfBackward;
        var moves = destination != MovementDestination.NoPositionChange;
        Add(moves, MovementCondition.HighLatency);
        Add(data.IsEnemyOnly, MovementCondition.AllyTarget);
        Add(toTarget || destination == MovementDestination.AwayFromTarget, MovementCondition.MovingTarget);
        Add(destination == MovementDestination.AwayFromTarget && data.TargetRadii.Count < 2, MovementCondition.OtherTargetSize);
        Add(bySelf && data.EnemySelectedCount == 0, MovementCondition.EnemySelected);
        Add(bySelf && data.EnemySelectedCount == data.Count, MovementCondition.NoTargetSelected);
        Add(destination == MovementDestination.Hellsgate, MovementCondition.OtherGateDistance);
        Add(moves, MovementCondition.Terrain);
        Add(toTarget, data.OverlapStationaryCount > 0 ? MovementCondition.ShallowOverlap : MovementCondition.Overlap);
        Add(true, MovementCondition.ServerPosition);
        Add(file.TimingPlugins.Count > 0, MovementCondition.WithoutPlugins);

        return new(data, data.Raw != raw, file.GameVersion, currentVersion, file.Level, file.SelfRadius, file.Source, file.TimingPlugins, unverified);

        void Add(bool applies, MovementCondition condition)
        {
            if (applies) unverified.Add(condition);
        }
    }
}
