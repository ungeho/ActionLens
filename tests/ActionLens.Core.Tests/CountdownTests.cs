// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tests;

/// <summary>カウントダウンと戦闘状態の記録、残り 0 秒を基準にした比較。時計は 1ms = 1 刻み。</summary>
public class CountdownTests
{
    private const int Frame = 16;

    private static TimingStamp At(double ms) => new((long)ms, (uint)(ms / Frame));

    private static CountdownTracker New() => new(new TimingClock(0, 1000));

    /// <summary>from から to まで、残り秒数を減らしながらフレームを進める。</summary>
    private static void Count(CountdownTracker tracker, double from, double to, double zero)
    {
        for (var ms = from; ms < to; ms += Frame)
        {
            tracker.OnFrame(At(ms), new(true, (float)((zero - ms) / 1000), [(int)Math.Ceiling((zero - ms) / 1000)]));
        }
    }

    private static CountdownTracker Completed(double start = 1000, double zero = 6000)
    {
        var tracker = New();
        tracker.OnFrame(At(0), new(false, 0));
        Count(tracker, start, zero, zero);
        tracker.OnFrame(At(zero + 5), new(false, 0));
        return tracker;
    }

    [Fact]
    public void Completed_FindsZero_BetweenFrames()
    {
        var run = Assert.Single(Completed().Runs);

        Assert.Equal(CountdownOutcome.Completed, run.Outcome);
        Assert.Equal((1000, 5f), (run.StartedMs, run.InitialRemaining));
        Assert.Equal(6000, run.ZeroMs!.Value, 1);
        Assert.InRange(run.ProjectedZeroMax - run.ProjectedZeroMin, 0, 1);
        Assert.Equal([5, 4, 3, 2, 1], run.Display.Select(d => d.Values[0]));
        Assert.InRange(run.Samples.Count, 5, 6);
    }

    /// <summary>0 秒になった後も有効のまま残っても、2回とは数えない。</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(-0.5f)]
    public void ActiveAfterZero_IsNotAnotherCountdown(float remaining)
    {
        var tracker = New();
        Count(tracker, 1000, 6000, 6000);
        tracker.OnFrame(At(6005), new(true, remaining));
        tracker.OnFrame(At(6020), new(true, remaining));
        tracker.OnFrame(At(6040), new(false, 0));

        Assert.Equal(CountdownOutcome.Completed, Assert.Single(tracker.Runs).Outcome);
    }

    [Theory]
    [InlineData(false, 0f)]
    [InlineData(true, 0f)] // 消える前に、残りだけが 0 に戻る場合
    public void Cancelled_HasNoZero(bool active, float remaining)
    {
        var tracker = New();
        Count(tracker, 1000, 3000, 6000);
        tracker.OnFrame(At(3010), new(active, remaining));

        var run = Assert.Single(tracker.Runs);
        Assert.Equal(CountdownOutcome.Cancelled, run.Outcome);
        Assert.Null(run.ZeroMs);
    }

    [Fact]
    public void Restarted_IsAnotherCountdown()
    {
        var tracker = New();
        Count(tracker, 1000, 3000, 6000);
        Count(tracker, 3000, 13000, 13000);
        tracker.OnFrame(At(13010), null);

        Assert.Equal([CountdownOutcome.Cancelled, CountdownOutcome.Completed], tracker.Runs.Select(r => r.Outcome));
        Assert.Equal(13000, tracker.Runs[1].ZeroMs!.Value, 1);
    }

    [Fact]
    public void Stopped_IsInterrupted()
    {
        var tracker = New();
        Count(tracker, 1000, 3000, 6000);
        tracker.Stop(At(3001));

        Assert.Equal(CountdownOutcome.Interrupted, Assert.Single(tracker.Runs).Outcome);
    }

    /// <summary>計測の前からの戦闘状態と、対象を変えただけの違いは、変化に数えない。</summary>
    [Fact]
    public void Combat_RecordsOnlyChanges()
    {
        var tracker = Completed();
        tracker.OnCombat(At(0), false, 1, false);
        tracker.OnCombat(At(16), false, 2, true);
        tracker.OnCombat(At(32), true, 2, true);
        tracker.OnCombat(At(48), true, 1, false);
        tracker.OnCombat(At(64), true, 1, true);
        tracker.OnCombat(At(80), false, 0, false);

        Assert.Equal(
            [(32d, CombatSubject.Self, true), (64d, CombatSubject.Target, true), (80d, CombatSubject.Self, false)],
            tracker.ToLog()!.Combat.Select(c => (c.Ms, c.Subject, c.InCombat)));
    }

    [Fact]
    public void Messages_KeepOnlyTheCountdownIds()
    {
        var tracker = New();
        Assert.Null(tracker.ToLog());
        tracker.OnMessage(At(5), 5256);
        tracker.OnMessage(At(6), 1234);
        Assert.Equal((5, 5256u), (Assert.Single(tracker.ToLog()!.Messages).Ms, tracker.ToLog()!.Messages[0].MessageId));
    }

    private static TimingSession Session(CountdownTracker tracker, double request, double? applied) => new(
        1, "2026.11.25.0000.0000", "0.0.1.0", DateTime.UnixEpoch, 20000, "manual", new(10, 8.3, 9), [], new(),
        [
            new(1, 46, "トマホーク", 46, 21, 100, 0, TimingInputOrigin.Direct, applied == null ? MeasurementStatus.NoResult : MeasurementStatus.Completed, [], null, new(0.5f), 16,
                [
                    new(TimelineEventKind.Input, request, 1), new(TimelineEventKind.Request, request, 1), new(TimelineEventKind.EffectReceived, request + 60, 2),
                    .. applied is { } ms ? new[] { new TimelineEvent(TimelineEventKind.EffectApplied, ms, At(ms).Frame, 0) } : [],
                ],
                [new(0, TimingTargetKind.Enemy, 16845, [3], null, applied)]),
        ],
        Countdown: tracker.ToLog());

    /// <summary>着弾が 0 秒でも、戦闘状態はそれより前に始まりうる。</summary>
    [Fact]
    public void Analyze_ComparesEverythingWithZero()
    {
        var tracker = Completed();
        tracker.OnCombat(At(5000), false, 1, false);
        tracker.OnCombat(At(5600), true, 1, true);

        var use = Assert.Single(CountdownAnalyzer.Analyze(Session(tracker, 5230, 6000)));
        Assert.Equal(
            [-770, -770, -710, 0, -400, -400],
            new[] { use.InputMs, use.RequestMs, use.EffectMs, use.AppliedMs, use.SelfCombatMs, use.TargetCombatMs }.Select(v => Math.Round(v!.Value)));
        Assert.Equal(CombatOrder.BeforeApplied, use.Order);
    }

    /// <summary>適用と同じフレームで見つけた戦闘状態は、時刻が後でも「後」と断定しない(2026-12-21 の実測では 18ms の差)。</summary>
    [Theory]
    [InlineData(6012, CombatOrder.SameFrame)]
    [InlineData(6050, CombatOrder.AfterApplied)]
    [InlineData(5980, CombatOrder.BeforeApplied)]
    public void Analyze_DoesNotOrderWithinAFrame(double combat, CombatOrder expected)
    {
        var tracker = Completed();
        tracker.OnCombat(At(5000), false, 0, false);
        tracker.OnCombat(At(combat), true, 0, false);

        Assert.Equal(expected, Assert.Single(CountdownAnalyzer.Analyze(Session(tracker, 5230, 6002))).Order);
    }

    [Fact]
    public void Analyze_DoesNotGuess_WhenSomethingIsMissing()
    {
        var use = Assert.Single(CountdownAnalyzer.Analyze(Session(Completed(), 5230, null)));
        Assert.Null(use.AppliedMs);
        Assert.Null(use.SelfCombatMs);
        Assert.Null(use.Order);

        // カウントダウンの前と、0 秒から離れた後の使用は含めない。
        Assert.Empty(CountdownAnalyzer.Analyze(Session(Completed(), 500, 1200)));
        Assert.Empty(CountdownAnalyzer.Analyze(Session(Completed(), 9500, 10200)));

        var cancelled = New();
        Count(cancelled, 1000, 3000, 6000);
        cancelled.OnFrame(At(3010), null);
        Assert.Empty(CountdownAnalyzer.Analyze(Session(cancelled, 2000, 2700)));
    }

    [Fact]
    public void Json_RoundTrips_AndOldRecordsStillLoad()
    {
        var tracker = Completed();
        tracker.OnCombat(At(0), false, 0x4000ABCD, false);
        tracker.OnCombat(At(16), true, 0x4000ABCD, true);
        var json = JsonSerializer.Serialize(Session(tracker, 5230, 6000), ActionDiagnostics.JsonOptions);
        var read = JsonSerializer.Deserialize<TimingSession>(json, ActionDiagnostics.JsonOptions)!;

        Assert.Equal(6000, read.Countdown!.Runs[0].ZeroMs!.Value, 1);
        Assert.Single(CountdownAnalyzer.Analyze(read));
        Assert.DoesNotContain(0x4000ABCD.ToString(), json, StringComparison.Ordinal);

        var old = read with { Countdown = null };
        Assert.Empty(CountdownAnalyzer.Analyze(old));
    }
}
