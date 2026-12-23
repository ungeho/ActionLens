// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Timing;

/// <summary>フレームごとに読んだ、クライアントのカウントダウンの状態。</summary>
/// <param name="Remaining">残りの秒数。ゲームがフレームごとに減らす値で、読む時点では前のフレームの値のことがある。</param>
/// <param name="DisplayValues">画面のカウントダウンに渡された小さい整数。意味は確かめていない。</param>
public sealed record CountdownReading(bool Active, float Remaining, IReadOnlyList<int>? DisplayValues = null);

public enum CountdownOutcome
{
    /// <summary>残りが 0 になるまで続いた。</summary>
    Completed,

    /// <summary>途中で消えたか、別のカウントダウンに変わった。</summary>
    Cancelled,

    /// <summary>終わる前に計測を止めた。</summary>
    Interrupted,
}

public sealed record CountdownSample(double Ms, uint Frame, float Remaining);

public sealed record CountdownDisplayChange(double Ms, uint Frame, float Remaining, IReadOnlyList<int> Values);

/// <summary>1回のカウントダウン。始めた人の名前と ID は残さない。</summary>
/// <param name="StartedMs">残り秒数が動き始めたことを見つけた時点。</param>
/// <param name="ZeroMs">残り 0 秒の時点。最後に読んだ残り秒数から求めるので、フレームの途中の時刻になる。0 まで続かなければ null。</param>
/// <param name="ProjectedZeroMin">すべてのフレームで「時刻＋残り秒数」を求めたときの最小。最大との差が、残り秒数と時計の進み方の違いを示す。</param>
/// <param name="Samples">最初、残りの整数部分が変わったとき、最後の値。</param>
public sealed record CountdownRun(
    CountdownOutcome Outcome, double StartedMs, float InitialRemaining, double EndObservedMs, double? ZeroMs, double ProjectedZeroMin, double ProjectedZeroMax,
    IReadOnlyList<CountdownSample> Samples, IReadOnlyList<CountdownDisplayChange> Display);

public enum CombatSubject
{
    Self,

    /// <summary>選んでいる敵。</summary>
    Target,
}

/// <summary>戦闘状態が変わったことを、フレームごとの確認で見つけた時点。</summary>
public sealed record CombatChange(double Ms, uint Frame, CombatSubject Subject, bool InCombat);

/// <summary>カウントダウンに関わるシステムメッセージを、ゲームが処理した時点。本文は残さない。</summary>
/// <param name="MessageId">LogMessage シートの行。</param>
public sealed record CountdownMessage(double Ms, uint Frame, uint MessageId);

public sealed record CountdownLog(IReadOnlyList<CountdownRun> Runs, IReadOnlyList<CombatChange> Combat, IReadOnlyList<CountdownMessage> Messages);

/// <summary>カウントダウンと戦闘状態を、アクションの計測と同じ時計で記録する。読んだ値だけを使い、ゲームには触れない。</summary>
public sealed class CountdownTracker(TimingClock clock)
{
    /// <summary>「戦闘開始まで○秒」「戦闘開始！」「キャンセル」の LogMessage。2026.11.25 のシートで確かめた。</summary>
    public static IReadOnlySet<uint> MessageIds { get; } = new HashSet<uint> { 5255, 5256, 5257, 5260, 5261, 5262, 5263, 5264 };

    /// <summary>止め忘れに備えた、記録ごとの上限。</summary>
    public const int MaximumRecords = 500;

    /// <summary>残り秒数がこれより増えたら、別のカウントダウンとみなす。</summary>
    private const float RestartSeconds = 0.5f;

    /// <summary>消えた時点で、予想した 0 秒までこれ以内なら、0 秒まで続いたとみなす。</summary>
    private const double ZeroToleranceMs = 100;

    private readonly List<CountdownRun> runs = [];
    private readonly List<CombatChange> combat = [];
    private readonly List<CountdownMessage> messages = [];
    private readonly List<CountdownSample> samples = [];
    private readonly List<CountdownDisplayChange> display = [];
    private CountdownSample? last;
    private double projectedMin;
    private double projectedMax;
    private bool? selfInCombat;
    private (uint Id, bool InCombat)? target;

    public IReadOnlyList<CountdownRun> Runs => runs;

    public bool IsCounting => last != null;

    /// <summary>1つも記録がなければ null。</summary>
    public CountdownLog? ToLog() => runs.Count + messages.Count == 0 ? null : new([.. runs], [.. combat], [.. messages]);

    public void OnFrame(TimingStamp stamp, CountdownReading? reading)
    {
        var ms = clock.ToMs(stamp.Ticks);
        if (reading is not { Active: true, Remaining: > 0 })
        {
            // 中止で残りだけが 0 に戻ることも考え、0 まで続いたかは時刻で決める。
            Finish(ms, null);
            return;
        }

        var sample = new CountdownSample(ms, stamp.Frame, reading.Remaining);
        if (last is { } previous && sample.Remaining > previous.Remaining + RestartSeconds)
        {
            Finish(ms, CountdownOutcome.Cancelled);
        }

        var zero = ZeroOf(sample);
        if (last == null)
        {
            samples.Clear();
            display.Clear();
            samples.Add(sample);
            (projectedMin, projectedMax) = (zero, zero);
        }
        else if ((int)Math.Ceiling(sample.Remaining) != (int)Math.Ceiling(last.Remaining) && samples.Count < MaximumRecords)
        {
            samples.Add(sample);
        }

        (projectedMin, projectedMax) = (Math.Min(projectedMin, zero), Math.Max(projectedMax, zero));
        if (reading.DisplayValues is { Count: > 0 } values && display.Count < MaximumRecords && (display.Count == 0 || !display[^1].Values.SequenceEqual(values)))
        {
            display.Add(new(ms, stamp.Frame, sample.Remaining, [.. values]));
        }

        last = sample;
    }

    /// <param name="targetId">比べるためだけに使い、保存しない。敵を選んでいなければ 0。</param>
    public void OnCombat(TimingStamp stamp, bool self, uint targetId, bool targetInCombat)
    {
        var ms = clock.ToMs(stamp.Ticks);
        if (selfInCombat is { } before && before != self)
        {
            Add(CombatSubject.Self, self);
        }

        // 対象を変えただけでは、戦闘状態が変わったとみなさない。
        if (target is { } t && t.Id == targetId && t.InCombat != targetInCombat)
        {
            Add(CombatSubject.Target, targetInCombat);
        }

        selfInCombat = self;
        target = targetId == 0 ? null : (targetId, targetInCombat);

        void Add(CombatSubject subject, bool value)
        {
            if (combat.Count < MaximumRecords)
            {
                combat.Add(new(ms, stamp.Frame, subject, value));
            }
        }
    }

    public void OnMessage(TimingStamp stamp, uint messageId)
    {
        if (MessageIds.Contains(messageId) && messages.Count < MaximumRecords)
        {
            messages.Add(new(clock.ToMs(stamp.Ticks), stamp.Frame, messageId));
        }
    }

    public void Stop(TimingStamp stamp) => Finish(clock.ToMs(stamp.Ticks), CountdownOutcome.Interrupted);

    private static double ZeroOf(CountdownSample sample) => Math.Round(sample.Ms + (sample.Remaining * 1000d), 4);

    private void Finish(double ms, CountdownOutcome? outcome)
    {
        if (last is not { } end)
        {
            return;
        }

        var zero = ZeroOf(end);
        var result = outcome ?? (ms >= zero - ZeroToleranceMs ? CountdownOutcome.Completed : CountdownOutcome.Cancelled);
        if (samples[^1] != end)
        {
            samples.Add(end);
        }

        if (runs.Count < MaximumRecords)
        {
            runs.Add(new(result, samples[0].Ms, samples[0].Remaining, ms, result == CountdownOutcome.Completed ? zero : null, projectedMin, projectedMax, [.. samples], [.. display]));
        }

        last = null;
    }
}

/// <summary>カウントダウン中に使ったアクションの時刻。すべて、残り 0 秒を 0 とし、前を負で表すミリ秒。</summary>
/// <param name="Order">自分と対象のうち、先に見つけたほうで比べる。戦闘状態か適用を観測していなければ null。</param>
/// <param name="SelfCombatMs">カウントダウンが始まってから、最初に自分が戦闘状態になったことを見つけた時点。原因がこのアクションとは限らない。</param>
public sealed record CountdownUse(
    CountdownRun Run, ActionMeasurement Measurement, double? InputMs, double RequestMs, double? EffectMs, double? AppliedMs, double? SelfCombatMs, double? TargetCombatMs,
    CombatOrder? Order);

/// <summary>戦闘状態になったことを見つけたのが、効果の適用に対していつか。</summary>
public enum CombatOrder
{
    BeforeApplied,

    /// <summary>適用と同じフレーム。戦闘状態はフレームごとにしか調べないので、時刻の差は確認の間隔で、順序は分からない。</summary>
    SameFrame,
    AfterApplied,
}

public static class CountdownAnalyzer
{
    /// <summary>0 秒の後も、これだけの間の使用を含める。遅く押した場合も比べられるようにする。</summary>
    public const double AfterZeroMs = 3000;

    /// <summary>0 秒まで続いたカウントダウンだけを使う。</summary>
    public static IReadOnlyList<CountdownUse> Analyze(TimingSession session)
    {
        var uses = new List<CountdownUse>();
        foreach (var run in session.Countdown?.Runs ?? [])
        {
            if (run.ZeroMs is not { } zero)
            {
                continue;
            }

            CombatChange? Combat(CombatSubject subject) => session.Countdown!.Combat
                .FirstOrDefault(c => c.Subject == subject && c.InCombat && c.Ms >= run.StartedMs && c.Ms <= zero + AfterZeroMs + ActionTimingTracker.ResultTimeoutMs);
            var (self, target) = (Combat(CombatSubject.Self), Combat(CombatSubject.Target));
            foreach (var m in session.Measurements)
            {
                if (m.TimeOf(TimelineEventKind.Request) is not { } request || request < run.StartedMs || request > zero + AfterZeroMs)
                {
                    continue;
                }

                uses.Add(new(
                    run, m, m.TimeOf(TimelineEventKind.Input) - zero, request - zero, m.TimeOf(TimelineEventKind.EffectReceived) - zero,
                    m.Targets.FirstOrDefault()?.AppliedMs - zero, self?.Ms - zero, target?.Ms - zero,
                    OrderOf(self == null || target?.Ms < self.Ms ? target : self, m.Events.FirstOrDefault(e => e.Kind == TimelineEventKind.EffectApplied))));
            }
        }

        return uses;
    }

    private static CombatOrder? OrderOf(CombatChange? combat, TimelineEvent? applied) => combat == null || applied == null ? null
        : combat.Frame == applied.Frame ? CombatOrder.SameFrame
        : combat.Ms < applied.Ms ? CombatOrder.BeforeApplied
        : CombatOrder.AfterApplied;
}
