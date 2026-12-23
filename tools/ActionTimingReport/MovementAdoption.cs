using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>移動スキルの計測結果を、プラグインに組み込むデータにする。集計とは分け、確かめてから実行する。</summary>
static class MovementAdoption
{
    /// <summary>移動先の決まり方を確かめた技(docs/移動スキルの計測.md の第13、15、16、18、20章)。書き出すときに、計測が規則に合うことを確かめる。</summary>
    private static readonly Dictionary<uint, MovementDestination> Confirmed = new()
    {
        [7386] = MovementDestination.TargetEdge, [16461] = MovementDestination.TargetEdge, [25753] = MovementDestination.TargetEdge,
        [36926] = MovementDestination.TargetEdge, [36934] = MovementDestination.TargetEdge,
        [96] = MovementDestination.TargetEdge, [7492] = MovementDestination.TargetEdge, [16480] = MovementDestination.TargetEdge,
        [25762] = MovementDestination.TargetEdge, [25777] = MovementDestination.TargetEdge, [34646] = MovementDestination.TargetEdge,
        [36951] = MovementDestination.TargetEdge,
        [94] = MovementDestination.SelfBackward, [7493] = MovementDestination.AwayFromTarget, [2262] = MovementDestination.GroundLocation,
        [24401] = MovementDestination.SelfForward, [24402] = MovementDestination.SelfBackward, [24403] = MovementDestination.Hellsgate,
        [16478] = MovementDestination.NoPositionChange,
        [7506] = MovementDestination.TargetEdge, [24295] = MovementDestination.TargetEdge, [25835] = MovementDestination.TargetEdge,
        [112] = MovementDestination.AwayFromTarget, [7515] = MovementDestination.AwayFromTarget,
        [16010] = MovementDestination.SelfForward, [34684] = MovementDestination.SelfForward, [37008] = MovementDestination.SelfForward,
        [7419] = MovementDestination.LeyLines,
    };

    /// <summary>位置と距離の一致とみなす差(m)。</summary>
    private const double PositionTolerance = 0.05;

    /// <summary>方向の一致とみなす差(度)。</summary>
    private const double AngleTolerance = 2;

    /// <summary>これより深く重なった使用を、重なった位置での確認に数える(m)。</summary>
    private const double OverlapGap = -0.1;

    public static string Write(string dataFolder, IReadOnlyList<TimingSession> sessions, string target)
    {
        var areas = JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(dataFolder, "action_areas_*.json").Single())).RootElement;
        var version = areas.GetProperty("gameVersion").GetString()!;
        if (sessions.Any(s => s.GameVersion != version)) throw new InvalidDataException("計測とアクションのデータのゲームバージョンが違う。");
        var data = areas.GetProperty("actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetUInt32());
        var all = sessions.SelectMany(s => s.Measurements).Where(m => Confirmed.ContainsKey(m.ActionId) && m.Movement != null).ToList();

        var file = new MovementTimingFile
        {
            SchemaVersion = MovementTimingSet.SupportedSchemaVersion,
            GameVersion = version,
            Source = "ActionLens timing measurement (client position per frame)",
            Level = Only(all.Select(m => m.Level), "レベル"),
            SelfRadius = Only(all.Where(m => m.Distance != null).Select(m => m.Distance!.SelfRadius), "自分の半径"),
            TimingPlugins = sessions.SelectMany(s => s.TimingPlugins).Distinct().Order(StringComparer.Ordinal).ToList(),
            Actions = Confirmed.Select(pair =>
            {
                var (id, destination) = pair;
                var of = all.Where(m => m.ActionId == id).ToList();
                var still = destination == MovementDestination.NoPositionChange;
                var toTarget = destination == MovementDestination.TargetEdge;
                var usesTarget = toTarget || still || destination == MovementDestination.AwayFromTarget;
                var located = destination is MovementDestination.GroundLocation or MovementDestination.Hellsgate or MovementDestination.LeyLines;
                var bySelf = destination is MovementDestination.SelfForward or MovementDestination.SelfBackward;
                var reliable = of.Where(m => still ? m.Movement!.IsStationary : m.Movement!.IsReliable).ToList();
                // 自分の位置から決まった距離を動く技の値は、止まって使った記録だけから求める。方向の確認には、歩きながら使った記録も使う。
                var fixedTravel = bySelf || destination == MovementDestination.AwayFromTarget;
                var moved = reliable.Where(m => !fixedTravel || !m.Movement!.Issues.Contains(MovementIssue.MovingBeforeRequest)).ToList();
                if (moved.Count == 0) throw new InvalidDataException($"Action {id} の計測がない。");
                Check(id, destination, of, reliable);
                // 対象が動いた使用は、時刻には使い、停止位置には使わない。
                var stopped = moved.Where(m => !TargetMoved(m)).ToList();
                return new MovementTimingData
                {
                    ActionId = id,
                    NameJa = data[id].GetProperty("nameJa").GetString()!,
                    NameEn = data[id].GetProperty("nameEn").GetString()!,
                    Destination = destination,
                    Count = moved.Count,
                    StartMs = still ? null : Span(moved, m => TimingAggregator.MoveStart(m) - m.TimeOf(TimelineEventKind.Request), 0),
                    EndMs = still ? null : Span(moved, m => TimingAggregator.MoveEnd(m) - m.TimeOf(TimelineEventKind.Request), 0),
                    DurationMs = still ? null : Span(moved, m => m.Movement!.DurationMs, 0),
                    MaxErrorMs = still ? null : Math.Round(moved.Max(m => Math.Max(m.Movement!.Start!.UncertaintyMs, m.Movement.End!.UncertaintyMs)), 1),
                    DistanceM = !usesTarget ? null : Span(moved, m => m.Movement!.AtRequest!.Gap, 1),
                    TargetRadii = !usesTarget ? [] : moved.Select(m => Math.Round(m.Distance!.TargetRadius, 1)).Distinct().Order().ToList(),
                    StopToEdgeM = !toTarget ? null : Span(stopped, m => m.Movement!.AtEnd!.ToTargetEdge, 3),
                    TravelM = toTarget || still ? null : Span(moved, m => Travel(m), 2),
                    MaxLocationErrorM = located ? Math.Round(moved.Max(m => m.Movement!.EndToLocation!.Value), 3) : null,
                    EnemySelectedCount = bySelf ? reliable.Count(m => m.Movement!.TargetKind == TimingTargetKind.Enemy) : 0,
                    AllyCount = usesTarget ? moved.Count(m => m.Movement!.TargetKind is { } kind && kind != TimingTargetKind.Enemy) : 0,
                    OverlapStationaryCount = !toTarget ? 0 : of.Count(m => m.Movement is { IsStationary: true, AtRequest.Gap: < OverlapGap }),
                    Raw = data[id].GetProperty("raw").Deserialize<RawActionData>(ActionDiagnostics.JsonOptions)!,
                };
            }).ToList(),
        };

        var json = JsonSerializer.Serialize(file, ActionDiagnostics.JsonOptions) + "\n";
        if (MovementTimingSet.Parse(json).Issues is { Count: > 0 } issues) throw new InvalidDataException(string.Join("\n", issues));
        File.WriteAllText(target, json);
        return $"{file.Actions.Count}種類を {Path.GetFullPath(target)} に書き出した。";
    }

    /// <summary>規則に合わない計測が1件でもあれば、書き出さない。</summary>
    private static void Check(uint id, MovementDestination destination, IReadOnlyList<ActionMeasurement> all, IReadOnlyList<ActionMeasurement> used)
    {
        var holds = destination switch
        {
            MovementDestination.TargetEdge => used.Where(m => !TargetMoved(m)).All(m => m.Movement!.AtEnd is { } end && Math.Abs(end.ToTargetEdge - 0.5) <= PositionTolerance)
                && used.Where(m => !TargetMoved(m)).Select(m => Math.Round(m.Distance!.TargetRadius, 1)).Distinct().Count() >= 2,
            MovementDestination.GroundLocation => used.All(m => m.Movement!.EndToLocation <= PositionTolerance),
            // 直前のヘルズイングレス、ヘルズイーグレスと同じ距離を戻ることは、集計で確かめた。
            MovementDestination.Hellsgate => used.All(m => m.Movement!.EndToLocation <= PositionTolerance),
            MovementDestination.LeyLines => used.All(m => m.Movement!.EndToLocation <= PositionTolerance),
            MovementDestination.SelfForward => SameTravel() && used.All(m => m.Movement!.AngleToFacing <= AngleTolerance),
            MovementDestination.SelfBackward => SameTravel() && used.All(m => m.Movement!.AngleToFacing >= 180 - AngleTolerance),
            MovementDestination.AwayFromTarget => SameTravel() && used.All(m => m.Movement!.AngleToTarget >= 180 - AngleTolerance),
            // 技の後に歩いた使用は、件数に入れない。移動スキルとして動いた使用がないことだけを確かめる。
            MovementDestination.NoPositionChange => all.All(m => m.Movement!.Class is MovementClass.None or MovementClass.WalkSpeed && m.Movement.ForcedSpans is { Count: 0 }),
            _ => false,
        };
        if (!holds) throw new InvalidDataException($"Action {id} の計測が、移動先の決まり方({destination})に合わない。");

        bool SameTravel() => used.Max(Travel) - used.Min(Travel) <= PositionTolerance;
    }

    private static bool TargetMoved(ActionMeasurement m) => m.Movement!.Issues.Contains(MovementIssue.TargetMoved);

    /// <summary>要求した時点の位置から、完了した時点の位置までの水平距離。歩きながら使うと、動き始めた位置からの距離とは違う。</summary>
    private static double Travel(ActionMeasurement m)
    {
        var end = m.Movement!.End!.Ms - m.TimeOf(TimelineEventKind.Request)!.Value;
        var frame = m.Movement.Trace.MinBy(t => Math.Abs(t.Ms - end))!;
        return Math.Sqrt((frame.Toward * frame.Toward) + (frame.Side * frame.Side));
    }

    private static MeasuredSpan Span(IEnumerable<ActionMeasurement> source, Func<ActionMeasurement, double?> value, int digits)
    {
        var s = TimingSummary.Of(source.Select(m => value(m) ?? throw new InvalidDataException($"#{m.Index} に値がない。")))!;
        return new(Math.Round(s.Median, digits), Math.Round(s.Minimum, digits), Math.Round(s.Maximum, digits));
    }

    private static T Only<T>(IEnumerable<T> values, string name) =>
        values.Distinct().ToList() is [var one] ? one : throw new InvalidDataException($"{name}の違う計測が混ざっている。");
}
