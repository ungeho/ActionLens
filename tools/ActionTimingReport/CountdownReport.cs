using System.Globalization;
using System.Text;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>
/// カウントダウンの0秒と、アクション、戦闘状態を並べる。名前とキャラクターの ID は出さない。
/// ACT の行の時刻と、プラグインの計測の時刻は時計が違うので、同じ表の中で引き算しない。
/// </summary>
static class CountdownReport
{
    private const int SequenceField = 44, TargetIndexField = 45;

    /// <summary>この時間だけ戦闘状態でなかった後の、最初の攻撃を開始とみなす。</summary>
    private const double PullWindowSeconds = 3;

    private sealed record Countdown(DateTimeOffset Start, int Seconds, List<(int Remaining, DateTimeOffset Second)> Messages)
    {
        public bool Cancelled { get; set; }

        public DateTimeOffset Zero => Start.AddSeconds(Seconds);
    }

    /// <param name="Result">EffectResult の行の時刻。HP の減らない木人などにはない。</param>
    private sealed record Attack(DateTimeOffset Effect, uint ActionId, string Name, DateTimeOffset? Result);

    private sealed record Log(string File, List<Countdown> Countdowns, List<Attack> Attacks, List<DateTimeOffset> CombatStarts, List<DateTimeOffset> ActStarts);

    public static string FromAct(IReadOnlyList<string> files, IReadOnlySet<uint> actions)
    {
        var logs = files.Select(Read).ToList();
        var text = new StringBuilder();
        text.AppendLine("# ACT のログのカウントダウンと戦闘開始").AppendLine();
        text.AppendLine("時刻は ACT のログの行の値。カウントダウン(268)、アクション(21・22)、EffectResult(37)はサーバーの送信時刻。").AppendLine();
        text.AppendLine("**戦闘状態(260)は OverlayPlugin が書く行で、時計がほかの行と違う。** ほかの行より遅れた時刻が付くので、着弾などとは引き算しない。260 どうしだけを比べる。").AppendLine();
        text.AppendLine("## カウントダウン").AppendLine();
        text.AppendLine("「0秒」は、268 の時刻に秒数を足したもの。").AppendLine();
        text.AppendLine("| ログ | 開始 | 秒数 | 結果 | 期間中の自分の攻撃(0秒との差 ms) |").AppendLine("|---|---|---:|---|---|");
        foreach (var log in logs)
        {
            foreach (var c in log.Countdowns)
            {
                bool In(DateTimeOffset t) => t >= c.Start && t <= c.Zero.AddSeconds(3);
                var attacks = log.Attacks.Where(a => In(a.Effect)).Take(3).Select(a => $"{a.Name}({a.ActionId}): ActionEffect {Ms(a.Effect - c.Zero)}、EffectResult {(a.Result is { } r ? Ms(r - c.Zero) : "なし")}");
                text.AppendLine($"| {log.File} | {c.Start:HH:mm:ss.fff} | {c.Seconds} | {(c.Cancelled ? "中止" : "完了")} | {Join(attacks)} |");
            }
        }

        text.AppendLine().AppendLine("## 「戦闘開始まで○秒」「戦闘開始！」の行").AppendLine();
        text.AppendLine("チャットの行は秒の単位しかないので、範囲で求める。268 の行と一定の差があると仮定したときの、その差の範囲。時計の差は日によって変わるので、ログごとに求める。").AppendLine();
        text.AppendLine("| ログ | 残り秒 | 行の数 | 差の範囲 ms |").AppendLine("|---|---:|---:|---|");
        foreach (var log in logs)
        {
            Messages(text, log.File, log.Countdowns.Where(c => !c.Cancelled));
        }

        text.AppendLine().AppendLine("## 遠隔攻撃で始めた戦闘").AppendLine();
        text.AppendLine($"戦闘状態になる前後 {PullWindowSeconds} 秒間で、自分の最初の攻撃が対象のアクションだったもの。").AppendLine();
        text.AppendLine("「ActionEffect→ACT の戦闘開始」が負なら、原因の攻撃より前の時刻が付いていて、260 の時計が遅れている証拠になる。「ACT の戦闘開始→ゲームの戦闘状態」は 260 どうしの差なので、時計の違いを受けない。").AppendLine();
        text.AppendLine("| アクション | ActionEffect→ACT の戦闘開始 ms | ACT の戦闘開始→ゲームの戦闘状態 ms | ActionEffect→EffectResult ms |").AppendLine("|---|---:|---:|---:|");
        foreach (var log in logs)
        {
            foreach (var combat in log.CombatStarts)
            {
                // 攻撃を続けている途中で戦闘状態になり直したものは、どの攻撃で始まったか分からない。
                var first = log.Attacks.FirstOrDefault(a => a.Effect <= combat && a.Effect >= combat.AddSeconds(-PullWindowSeconds));
                if (first == null || !actions.Contains(first.ActionId) || log.Attacks.Any(a => a != first && a.Effect <= combat && a.Effect >= combat.AddSeconds(-15)))
                {
                    continue;
                }

                DateTimeOffset? act = log.ActStarts.Where(t => t <= combat && t >= combat.AddSeconds(-PullWindowSeconds)).Select(t => (DateTimeOffset?)t).LastOrDefault();
                text.AppendLine($"| {first.Name} ({first.ActionId}) | {(act is { } a1 ? Ms(a1 - first.Effect) : "—")} | {(act is { } a2 ? Ms(combat - a2) : "—")} | {(first.Result is { } r ? Ms(r - first.Effect) : "なし")} |");
            }
        }

        return text.ToString();
    }

    /// <summary>プラグインの計測の、カウントダウンの節。</summary>
    public static string FromSessions(IReadOnlyList<(string File, TimingSession Session)> sessions)
    {
        var text = new StringBuilder();
        foreach (var (file, session) in sessions.Where(s => s.Session.Countdown != null))
        {
            text.AppendLine().AppendLine($"## カウントダウン: {file}").AppendLine();
            text.AppendLine("このクライアントが処理した時刻。残り秒数は、読む時点で前のフレームの値のことがあり、0秒は最大で1フレームほど遅く出うる。").AppendLine();
            text.AppendLine("| # | 結果 | 最初の残り秒 | 開始→0秒 ms | 0秒の予想の幅 ms | 「戦闘開始！」の処理(0秒との差) | 画面に渡された値の変化(残り秒: 値) |").AppendLine("|---:|---|---:|---:|---:|---|---|");
            var log = session.Countdown!;
            foreach (var (run, i) in log.Runs.Select((r, i) => (r, i + 1)))
            {
                var message = run.ZeroMs is { } zero
                    ? log.Messages.Where(m => m.MessageId is 5256 or 5264 && Math.Abs(m.Ms - zero) < 2000).Select(m => N(m.Ms - zero)).FirstOrDefault() : null;
                text.AppendLine($"| {i} | {run.Outcome} | {run.InitialRemaining.ToString("0.000", CultureInfo.InvariantCulture)} | {N(run.ZeroMs - run.StartedMs)} | {N(run.ProjectedZeroMax - run.ProjectedZeroMin)} | {message ?? "—"} | "
                    + $"{Join(run.Display.Take(30).Select(d => $"{d.Remaining.ToString("0.00", CultureInfo.InvariantCulture)}: {string.Join('/', d.Values)}"))} |");
            }

            var uses = CountdownAnalyzer.Analyze(session);
            text.AppendLine().AppendLine("0秒を0とした ms。マイナスは0秒より前。").AppendLine();
            text.AppendLine("| # | アクション | 入力の種類 | 入力 | 使用要求 | ActionEffect | 適用 | 自分の戦闘開始 | 対象の戦闘開始 | 戦闘開始と適用の順序 | 状態 | 除外の理由 |").AppendLine("|---:|---|---|---:|---:|---:|---:|---:|---:|---|---|---|");
            foreach (var u in uses)
            {
                text.AppendLine($"| {log.Runs.ToList().IndexOf(u.Run) + 1} | {u.Measurement.ActionName} ({u.Measurement.ActionId}) | {u.Measurement.Input} | {N(u.InputMs)} | {N(u.RequestMs)} | {N(u.EffectMs)} | {N(u.AppliedMs)} | "
                    + $"{N(u.SelfCombatMs)} | {N(u.TargetCombatMs)} | {u.Order switch { CombatOrder.BeforeApplied => "適用より前", CombatOrder.SameFrame => "同じフレーム(順序は不明)", CombatOrder.AfterApplied => "適用より後", _ => "—" }} | {u.Measurement.Status} | {Join(u.Measurement.Exclusions.Select(e => e.ToString()))} |");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// 計測したカウントダウンとアクションを、ACT の行と比べる。
    /// 「時計の差」は、クライアントの時刻から ACT の時刻を引いたもの。カウントダウンとアクションで同じなら、どちらも同じだけ遅れて届いている。
    /// </summary>
    public static string Compare(string file, TimingSession session, string logFile, IReadOnlyList<ActTiming.Match> matches)
    {
        if (session.Countdown is not { Runs.Count: > 0 } log)
        {
            return "";
        }

        var act = Read(logFile);
        var origin = new DateTimeOffset(DateTime.SpecifyKind(session.StartedAtUtc, DateTimeKind.Utc));
        var text = new StringBuilder();
        text.AppendLine().AppendLine($"## カウントダウンの ACT との照合: {file}").AppendLine();
        text.AppendLine("ACT の 0秒は、268 の時刻に秒数を足したもの。クライアントの 0秒は、残り秒数から求めたもの。時計が違うので、それぞれの中で引き算した値だけを比べる。").AppendLine();
        text.AppendLine("| # | アクション | 時計の差 カウントダウン | 時計の差 ActionEffect | ActionEffect: クライアント | ActionEffect: ACT | 適用: クライアント | 適用: ACT |").AppendLine("|---:|---|---:|---:|---:|---:|---:|---:|");
        var uses = CountdownAnalyzer.Analyze(session);
        foreach (var (run, i) in log.Runs.Select((r, i) => (r, i + 1)))
        {
            // 2つの時計は1秒近くずれることがあるので、最も近い行を、2.5秒以内で選ぶ。
            // 開始の「戦闘開始まで○秒」の処理があれば、残り秒数を見つけたフレームより正確。
            var started = log.Messages.LastOrDefault(m => m.MessageId is 5255 or 5262 && m.Ms <= run.StartedMs && m.Ms >= run.StartedMs - 100)?.Ms ?? run.StartedMs;
            var local = origin.AddMilliseconds(started);
            var row = act.Countdowns.Where(c => (c.Start - local).Duration() < TimeSpan.FromSeconds(2.5)).MinBy(c => (c.Start - local).Duration());
            if (row == null)
            {
                text.AppendLine($"| {i} | — | ACT に行がない | | | | | |");
                continue;
            }

            var clock = N((local - row.Start).TotalMilliseconds);
            foreach (var u in uses.Where(u => u.Run == run).DefaultIfEmpty())
            {
                var match = u == null ? null : matches.FirstOrDefault(m => m.Measurement.Index == u.Measurement.Index);
                double? effectClock = match?.Effect is { } e && u!.Measurement.TimeOf(TimelineEventKind.EffectReceived) is { } mine ? (origin.AddMilliseconds(mine) - e).TotalMilliseconds : null;
                text.AppendLine($"| {i} | {u?.Measurement.ActionName ?? "—"} | {clock} | {N(effectClock)} | {N(u?.EffectMs)} | {N((match?.Effect - row.Zero)?.TotalMilliseconds)} | {N(u?.AppliedMs)} | {N((match?.Result - row.Zero)?.TotalMilliseconds)} |");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// 「戦闘開始まで○秒」の行は秒の単位しかない。268 の行との時計の差が一定だと仮定し、その差がとりうる範囲を、開始の行と、終わりの行のそれぞれから求める。
    /// 2つの範囲の差が、0秒の表示のずれになる。
    /// </summary>
    private static void Messages(StringBuilder text, string file, IEnumerable<Countdown> completed)
    {
        foreach (var g in completed.SelectMany(c => c.Messages.Select(m => (m.Remaining, Early: (m.Second - c.Start.AddSeconds(c.Seconds - m.Remaining)).TotalMilliseconds))).GroupBy(x => x.Remaining).OrderByDescending(g => g.Key))
        {
            var (low, high) = (g.Max(x => x.Early), g.Min(x => x.Early) + 1000);
            text.AppendLine($"| {file} | {g.Key} | {g.Count()} | {(low < high ? $"{N(low)}〜{N(high)}" : $"一定の差では説明できない({N(low)}、{N(high)})")} |");
        }
    }

    private static Log Read(string file)
    {
        var log = new Log(Path.GetFileName(file), [], [], [], []);
        var results = new Dictionary<(string Sequence, string Target), int>();
        string? self = null;
        Countdown? current = null;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var type = line.AsSpan(0, Math.Max(0, line.IndexOf('|')));
            if (type is not ("00" or "02" or "21" or "22" or "37" or "260" or "268" or "269"))
            {
                continue;
            }

            var f = line.Split('|');
            if (f.Length < 5 || !DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time))
            {
                continue;
            }

            switch (f[0])
            {
                case "00" when current != null && MessageSeconds(f[4]) is { } remaining && remaining < current.Seconds && time - current.Start < TimeSpan.FromSeconds(current.Seconds + 3):
                    current.Messages.Add((remaining, time));
                    break;
                case "02": self = f[2]; break;
                case "268" when f.Length > 5 && f[5] == "00" && int.TryParse(f[4], out var seconds):
                    current = new(time, seconds, []);
                    log.Countdowns.Add(current);
                    break;
                case "269" when current != null: current.Cancelled = true; current = null; break;
                case "260" when f.Length > 5:
                    if (f[2] == "1" && f[4] == "1") log.ActStarts.Add(time);
                    if (f[3] == "1" && f[5] == "1") log.CombatStarts.Add(time);
                    break;
                case "21" or "22" when f.Length > TargetIndexField && f[2] == self && f[6].StartsWith('4') && f[TargetIndexField] == "0"
                    && uint.TryParse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id):
                    results[(f[SequenceField], f[6])] = log.Attacks.Count;
                    log.Attacks.Add(new(time, id, f[5], null));
                    break;
                case "37" when results.Remove((f[4], f[2]), out var index): log.Attacks[index] = log.Attacks[index] with { Result = time }; break;
            }
        }

        return log;
    }

    /// <summary>日本語と英語の本文から残り秒数を読む。「戦闘開始！」は 0。関係のない行は null。</summary>
    private static int? MessageSeconds(string text)
    {
        if (text is "戦闘開始！" or "Engage!")
        {
            return 0;
        }

        var match = System.Text.RegularExpressions.Regex.Match(text, @"^(?:戦闘開始まで(\d+)秒！|Battle commencing in (\d+) seconds?!)$");
        return match.Success ? int.Parse(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value, CultureInfo.InvariantCulture) : null;
    }

    private static string Join(IEnumerable<string> items) => string.Join("、", items) is { Length: > 0 } s ? s : "—";

    private static string Ms(TimeSpan span) => N(span.TotalMilliseconds);

    private static string N(double? value) => value is { } v ? v.ToString("0", CultureInfo.InvariantCulture) : "—";
}
