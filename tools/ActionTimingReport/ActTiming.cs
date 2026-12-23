using System.Globalization;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>ACT のログの1回分。名前、キャラクターの ID、個体の座標は残さない。</summary>
/// <param name="Center">中心どうしの水平距離。ログにヒットボックスはない。</param>
sealed record ActSample(uint ActionId, string ActionName, double? Center, double DelayMs);

/// <summary>
/// ACT のネットワークログの、アクションの行(21・22)と EffectResult の行(37)を、通し番号と対象で結び付ける。
/// ログの時刻は、サーバーが送信フレームに付けた時刻で、プラグインの計測(クライアントが処理した時刻)とは基準が違う。
/// </summary>
static class ActTiming
{
    // 列の位置は 2026.11.25 の実ログで確かめた。
    private const int SourceX = 40, TargetX = 30, SequenceField = 44, TargetIndexField = 45;

    public static (List<ActSample> Samples, int Unmatched) Read(IEnumerable<string> logs, IReadOnlySet<uint> actions)
    {
        var samples = new List<ActSample>();
        var unmatched = 0;
        foreach (var log in logs)
        {
            var pending = new Dictionary<(string Sequence, string Target), (DateTimeOffset Time, uint Id, string Name, double? Center)>();
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith("21|", StringComparison.Ordinal) || line.StartsWith("22|", StringComparison.Ordinal))
                {
                    var f = line.Split('|');

                    // 範囲攻撃は、先頭の対象だけを使う。
                    if (f.Length > TargetIndexField && f[TargetIndexField] == "0"
                        && uint.TryParse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) && actions.Contains(id)
                        && DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time))
                    {
                        pending[(f[SequenceField], f[6])] = (time, id, f[5], Distance(f));
                    }
                }
                else if (line.StartsWith("37|", StringComparison.Ordinal))
                {
                    var f = line.Split('|', 6);
                    if (f.Length > 5 && pending.Remove((f[4], f[2]), out var start) && DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time))
                    {
                        samples.Add(new(start.Id, start.Name, start.Center, (time - start.Time).TotalMilliseconds));
                    }
                }
            }

            unmatched += pending.Count;
        }

        return (samples, unmatched);
    }

    /// <summary>プラグインの計測1回分を、同じ通し番号の行と照合した結果。</summary>
    /// <param name="Effect">アクションの行の時刻。</param>
    /// <param name="Result">先頭の対象の EffectResult の行の時刻。なければ null。</param>
    public sealed record Match(ActionMeasurement Measurement, DateTimeOffset? Effect, DateTimeOffset? Result, uint? ResultHp);

    /// <summary>通し番号はサーバーごとに振り直されるので、計測した時間の前後1分だけを探し、アクションの ID も比べる。</summary>
    public static List<Match> Compare(IEnumerable<string> logs, TimingSession session)
    {
        var from = new DateTimeOffset(DateTime.SpecifyKind(session.StartedAtUtc, DateTimeKind.Utc)).AddMinutes(-1);
        var to = from.AddMilliseconds(session.DurationMs).AddMinutes(2);
        var wanted = session.Measurements.Where(m => m.GlobalSequence is > 0).ToDictionary(m => (m.GlobalSequence!.Value, m.EffectActionId));
        var targets = new Dictionary<(uint Sequence, string Target), int>();
        var found = new Dictionary<int, Match>();
        foreach (var log in logs)
        {
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var isResult = line.StartsWith("37|", StringComparison.Ordinal);
                if (!isResult && !line.StartsWith("21|", StringComparison.Ordinal) && !line.StartsWith("22|", StringComparison.Ordinal))
                {
                    continue;
                }

                var f = line.Split('|');
                if (!DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time) || time < from || time > to)
                {
                    continue;
                }

                if (isResult)
                {
                    if (Hex(f[4]) is { } sequence && targets.Remove((sequence, f[2]), out var index))
                    {
                        found[index] = found[index] with { Result = time, ResultHp = uint.TryParse(f[5], out var hp) ? hp : null };
                    }
                }
                else if (f.Length > TargetIndexField && f[TargetIndexField] == "0" && Hex(f[SequenceField]) is { } sequence && Hex(f[4]) is { } id
                    && wanted.TryGetValue((sequence, id), out var m))
                {
                    targets[(sequence, f[6])] = m.Index;
                    found[m.Index] = new(m, time, null, null);
                }
            }
        }

        return session.Measurements.Select(m => found.GetValueOrDefault(m.Index) ?? new(m, null, null, null)).ToList();
    }

    public static string CompareReport(string file, TimingSession session, IReadOnlyList<Match> matches)
    {
        var start = new DateTimeOffset(DateTime.SpecifyKind(session.StartedAtUtc, DateTimeKind.Utc));
        var text = new System.Text.StringBuilder();
        text.AppendLine().AppendLine($"## ACT のログとの照合: {file}").AppendLine();
        text.AppendLine("同じ通し番号の行と比べた。時計の差は、ActionLens の時刻から ACT の時刻を引いたもの。2つの時計のずれを含むので、値そのものではなく、ばらつきを見る。").AppendLine();
        text.AppendLine("| # | アクション | 状態 | ActionLens ms | ACT ms | 差 | 時計の差 ActionEffect | 時計の差 EffectResult | HP 前 / パケット / 後 | ACT の HP | 判定 |");
        text.AppendLine("|---:|---|---|---:|---:|---:|---:|---:|---|---:|---|");
        foreach (var (m, effect, result, hp) in matches)
        {
            var target = m.Targets.FirstOrDefault();
            var mine = target == null ? null : m.EffectToAppliedMs(target);
            var act = (result - effect)?.TotalMilliseconds;
            var judgement = effect == null ? "ACT に行がない"
                : (mine == null) != (act == null) ? "**不一致**"
                : mine == null ? "どちらにも EffectResult がない" : "対応";
            text.AppendLine($"| {m.Index} | {m.ActionName} ({m.ActionId}) | {m.Status} | {N(mine)} | {N(act)} | {N(mine - act)} | {N(Offset(m.TimeOf(TimelineEventKind.EffectReceived), effect))} | {N(Offset(target?.AppliedMs, result))} | "
                + $"{target?.Hp?.BeforeResult?.ToString(CultureInfo.InvariantCulture) ?? "—"} / {target?.Hp?.Packet?.ToString(CultureInfo.InvariantCulture) ?? "—"} / {target?.Hp?.AfterResult?.ToString(CultureInfo.InvariantCulture) ?? "—"} | {hp?.ToString(CultureInfo.InvariantCulture) ?? "—"} | {judgement} |");
        }

        return text.ToString();

        double? Offset(double? ms, DateTimeOffset? act) => ms is { } v && act is { } a ? (start.AddMilliseconds(v) - a).TotalMilliseconds : null;
        static string N(double? v) => v is { } x ? x.ToString("0.0", CultureInfo.InvariantCulture) : "—";
    }

    static uint? Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static string Report(IReadOnlyList<ActSample> samples, int unmatched, int logCount)
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine("# ACT のログから求めた着弾遅延").AppendLine();
        text.AppendLine($"- ログ {logCount}件、対応付けできた使用 {samples.Count}件、EffectResult が見つからなかった使用 {unmatched}件(外れ、無効化、対象の消滅など)");
        text.AppendLine("- 値は、アクションの行(21・22)から EffectResult の行(37)まで。自分以外の使用も含む。範囲攻撃は先頭の対象だけ。");
        text.AppendLine("- 距離は中心どうしの水平距離で、ヒットボックスを除いていない。");
        text.AppendLine($"- サーバーは約 {DelayTicks.PeriodMs.ToString(CultureInfo.InvariantCulture)}ms ごとに送信し、ACT の時刻はその刻みになる。1周期より細かい差は、この集計では分からない。「周期の数」は、遅延を周期で割って丸めた値と件数。").AppendLine();
        text.AppendLine("| アクション | 中心の距離 | 件数 | 中央値 ms | 最小 | 最大 | 距離による傾き ms/m | 周期の数(件数) |").AppendLine("|---|---|---:|---:|---:|---:|---:|---|");
        foreach (var action in samples.GroupBy(s => s.ActionId).OrderBy(g => g.Key))
        {
            Line(action, "全体", Slope(action.ToList()));
            foreach (var band in action.Where(s => s.Center != null).GroupBy(s => (int)(s.Center!.Value / DistanceBand.Width) * DistanceBand.Width).OrderBy(g => g.Key))
            {
                Line(band, $"{band.Key}-{band.Key + DistanceBand.Width}m", null);
            }
        }

        return text.ToString();

        void Line(IEnumerable<ActSample> group, string label, double? slope)
        {
            var first = group.First();
            var s = TimingSummary.Of(group.Select(x => x.DelayMs))!;
            var ticks = string.Join("、", group.GroupBy(x => DelayTicks.Of(x.DelayMs)).OrderByDescending(g => g.Count()).Select(g => $"{g.Key}({g.Count()})"));
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {first.ActionName} ({first.ActionId}) | {label} | {s.Count} | {s.Median:0} | {s.Minimum:0} | {s.Maximum:0} | {(slope is { } v ? v.ToString("0.00", CultureInfo.InvariantCulture) : "")} | {ticks} |"));
        }
    }

    static double? Distance(string[] f) =>
        Number(f[TargetX]) is { } tx && Number(f[TargetX + 1]) is { } ty && Number(f[SourceX]) is { } sx && Number(f[SourceX + 1]) is { } sy
            ? Math.Sqrt(((tx - sx) * (tx - sx)) + ((ty - sy) * (ty - sy)))
            : null;

    static double? Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>最小二乗法の傾き。距離に比例して遅れるなら、0 から離れる。</summary>
    static double? Slope(IReadOnlyList<ActSample> samples)
    {
        var points = samples.Where(s => s.Center != null).Select(s => (X: s.Center!.Value, Y: s.DelayMs)).ToList();
        if (points.Count < 10)
        {
            return null;
        }

        double mx = points.Average(p => p.X), my = points.Average(p => p.Y), variance = points.Sum(p => (p.X - mx) * (p.X - mx));
        return variance < 1 ? null : points.Sum(p => (p.X - mx) * (p.Y - my)) / variance;
    }
}
