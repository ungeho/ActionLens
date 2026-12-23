// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tests;

/// <summary>アクションの時刻の計測。時刻は 1 tick = 1ms で渡す。</summary>
public class TimingTests
{
    private const uint Self = 1;
    private const uint Enemy = 100;
    private const uint Tomahawk = 46;

    private static ActionTimingTracker Create() => new(new TimingClock(0, 1000), Self);

    private static TimingStamp At(long ms) => new(ms, (uint)(ms / 10));

    private static DistanceSample Distance(double edge) => new(edge + 2.5, 0, 0.5, 2);

    private static TimingRequest Request(ushort sequence, uint action = Tomahawk, int cast = 0, double edge = 15) =>
        new(action, null, sequence, cast, 0.5f, 21, 100, Distance(edge));

    private static TimingEffect Effect(ushort sequence, uint global, uint action = Tomahawk, double edge = 15, params uint[] targets) =>
        new(sequence, global, action, 0.45f, 0.6f, 0.6f, (targets.Length == 0 ? [Enemy] : targets).Select(t => new TimingEffectTarget(t, TimingTargetKind.Enemy, 541, [3], Distance(edge))).ToList());

    private static TimingResult Result(uint global, int index = 0, uint target = Enemy, uint? recipient = null, bool? hp = true, uint? before = null, uint? packet = null) =>
        new(global, index, target, recipient ?? target, false, before ?? (hp == null ? null : 100u), before != null ? packet : hp == true ? 90u : 100u, packet);

    /// <summary>入力してそのまま使えた場合。</summary>
    private static void Press(ActionTimingTracker t, long ms, TimingRequest request)
    {
        t.BeginInput(At(ms), fromQueue: false, macro: false);
        t.OnRequest(At(ms), request);
        t.EndInput(At(ms), fromQueue: false, 0, 0);
    }

    private static void Frames(ActionTimingTracker t, long from, long to, Func<long, bool>? casting = null, int step = 10)
    {
        for (var ms = from; ms <= to; ms += step)
        {
            t.OnFrame(At(ms), casting?.Invoke(ms) ?? false);
        }
    }

    private static ActionMeasurement Tomahawks(double edge, long delay, bool slow = false)
    {
        var t = Create();
        Press(t, 0, Request(1, edge: edge));
        t.OnEffect(At(60), Effect(1, 10, edge: edge));
        Frames(t, 0, 60);
        t.OnResult(At(60 + delay), Result(10));
        Frames(t, slow ? 200 : 70, 2000);
        return Assert.Single(t.Completed);
    }

    [Fact]
    public void Instant_IsMeasuredFromRequestToResult()
    {
        var m = Tomahawks(15, 710);

        Assert.Equal((MeasurementStatus.Completed, TimingInputOrigin.Direct), (m.Status, m.Input));
        Assert.Empty(m.Issues);
        Assert.True(m.IsReliable);
        Assert.Equal((60d, 710d, 770d), (m.RequestToEffectMs, m.EffectToAppliedMs(m.Targets[0]), m.RequestToAppliedMs(m.Targets[0])));
        Assert.Equal(
            [TimelineEventKind.Input, TimelineEventKind.Request, TimelineEventKind.EffectReceived, TimelineEventKind.EffectApplied], m.Events.Select(e => e.Kind));
        Assert.Equal(15, m.Targets[0].Distance!.Edge);
    }

    /// <summary>先行入力では、入力の時刻は予約した時点で、要求は実際に実行された時点。</summary>
    [Fact]
    public void QueuedInput_KeepsBothTimes()
    {
        var t = Create();
        t.BeginInput(At(0), false, false);
        t.EndInput(At(0), false, 0, Tomahawk);
        t.BeginInput(At(100), false, false);
        t.EndInput(At(100), false, Tomahawk, Tomahawk);
        t.BeginInput(At(400), fromQueue: true, false);
        t.OnRequest(At(400), Request(1));
        t.EndInput(At(400), fromQueue: true, Tomahawk, 0);
        t.OnEffect(At(450), Effect(1, 10));
        t.OnResult(At(1160), Result(10));
        t.Stop();

        var m = Assert.Single(t.Completed);
        Assert.Equal(TimingInputOrigin.Queued, m.Input);
        Assert.Equal((0d, 400d), (m.TimeOf(TimelineEventKind.Input), m.TimeOf(TimelineEventKind.Request)));
        Assert.Equal((1, 0), (t.Counters.RepeatedInputs, t.Counters.InputsNotExecuted));
    }

    /// <summary>要求を送らなかった入力は、測定にしない。</summary>
    [Fact]
    public void FailedInput_IsOnlyCounted()
    {
        var t = Create();
        t.BeginInput(At(0), false, false);
        t.EndInput(At(0), false, 0, 0);
        t.BeginInput(At(10), false, false);
        t.IgnoreRequest();
        t.EndInput(At(10), false, 0, 0);
        t.Stop();

        Assert.Empty(t.Completed);
        Assert.Equal(1, t.Counters.InputsNotExecuted);
    }

    [Fact]
    public void RequestWithoutInput_IsMarked()
    {
        var t = Create();
        t.OnRequest(At(0), Request(1));
        t.OnEffect(At(50), Effect(1, 10));
        t.OnResult(At(760), Result(10));
        t.Stop();

        var m = Assert.Single(t.Completed);
        Assert.Equal((TimingInputOrigin.Unknown, true), (m.Input, m.IsReliable));
        Assert.Contains(TimingIssue.InputUnknown, m.Issues);
    }

    [Fact]
    public void Cast_RecordsTheEndOfTheCastBar()
    {
        var t = Create();
        Press(t, 0, Request(1, cast: 1500));
        Frames(t, 10, 1000, _ => true);
        t.OnEffect(At(1005), Effect(1, 10));
        Frames(t, 1010, 1700, ms => ms < 1500);
        t.OnResult(At(1705), Result(10));
        Frames(t, 1710, 2300);

        var m = Assert.Single(t.Completed);
        Assert.Equal(1500, m.TimeOf(TimelineEventKind.CastBarEnd));
        Assert.Equal(MeasurementStatus.Completed, m.Status);
    }

    [Fact]
    public void CancelledCast_IsNotAnExecution()
    {
        var t = Create();
        Press(t, 0, Request(1, cast: 1500));
        Frames(t, 10, 500, _ => true);
        t.OnCastCancelled(At(505));
        Frames(t, 510, 1600);

        var m = Assert.Single(t.Completed);
        Assert.Equal(MeasurementStatus.Cancelled, m.Status);
        Assert.False(m.IsReliable);
        Assert.Null(m.TimeOf(TimelineEventKind.CastBarEnd));
        Assert.Empty(TimingAggregator.Aggregate(t.Completed));
    }

    /// <summary>中断の処理が、発動した後や即時発動の技に結び付かない。</summary>
    [Fact]
    public void CancelAfterTheEffect_IsIgnored()
    {
        var t = Create();
        Press(t, 0, Request(1, cast: 1500));
        t.OnEffect(At(1000), Effect(1, 10));
        Press(t, 1500, Request(2));
        t.OnCastCancelled(At(1510));
        t.OnResult(At(1700), Result(10));
        t.OnEffect(At(1560), Effect(2, 11));
        t.OnResult(At(2270), Result(11));
        t.Stop();

        Assert.All(t.Completed, m => Assert.Equal((MeasurementStatus.Completed, 0), (m.Status, m.Issues.Count)));
    }

    /// <summary>同じアクションの連続使用は、結果の順番が入れ替わっても混ざらない。</summary>
    [Fact]
    public void RepeatedUses_AreMatchedBySequence()
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(50), Effect(1, 10));
        Press(t, 500, Request(2));
        t.OnEffect(At(560), Effect(2, 11));
        t.OnResult(At(1200), Result(11));
        t.OnResult(At(1300), Result(10));
        t.Stop();

        var byIndex = t.Completed.OrderBy(m => m.Index).ToList();
        Assert.Equal([1250d, 640d], byIndex.Select(m => m.EffectToAppliedMs(m.Targets[0])));
    }

    [Fact]
    public void Aoe_KeepsEachTarget_AndCountsOnceInTheSummary()
    {
        var t = Create();
        Press(t, 0, Request(1, 41));
        t.OnEffect(At(50), Effect(1, 10, 41, 3, 100, 101, 102));
        t.OnResult(At(660), Result(10, 0, 100));
        t.OnResult(At(670), Result(10, 2, 102));
        t.OnResult(At(680), Result(10, 1, 101));
        t.Stop();

        var m = Assert.Single(t.Completed);
        Assert.Equal([610d, 630d, 620d], m.Targets.Select(x => m.EffectToAppliedMs(x)));
        Assert.Equal(20, TimingAggregator.SpreadMs(m));
        Assert.Equal(1, Assert.Single(TimingAggregator.Aggregate([m])).EffectToApplied!.Count);
    }

    /// <summary>一部の対象が欠けたら Partial、全部なら NoResult。どちらも理由を残す。</summary>
    [Fact]
    public void MissingResults_AreReported()
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(50), Effect(1, 10, Tomahawk, 15, 100, 101));
        t.OnResult(At(700), Result(10, 0, 100));
        Press(t, 100, Request(2));
        t.OnEffect(At(150), Effect(2, 11));
        Press(t, 200, Request(3));
        Frames(t, 210, 6000);

        var byIndex = t.Completed.OrderBy(m => m.Index).ToList();
        Assert.Equal([MeasurementStatus.Partial, MeasurementStatus.NoResult, MeasurementStatus.NoEffect], byIndex.Select(m => m.Status));
        Assert.Contains(TimingIssue.MissingResult, byIndex[0].Issues);
        Assert.Contains(TimingIssue.MissingResult, byIndex[1].Issues);
    }

    /// <summary>継続効果(通し番号 0)、他者、オートアタックを、測定に混ぜない。</summary>
    [Fact]
    public void UnrelatedEvents_AreIgnored()
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(30), Effect(0, 9, 7));
        t.OnEffect(At(40), Effect(77, 8));
        t.OnEffect(At(50), Effect(1, 10));
        Assert.False(t.IsTracking(0));
        Assert.False(t.IsTracking(9));
        Assert.True(t.IsTracking(10));
        t.OnResult(At(100), Result(0));
        t.OnResult(At(110), Result(9));
        t.OnResult(At(760), Result(10));
        t.Stop();

        var m = Assert.Single(t.Completed);
        Assert.Equal(710, m.EffectToAppliedMs(m.Targets[0]));
        Assert.Equal((1, 1), (t.Counters.EffectsWithoutRequest, t.Counters.UnmatchedEffects));
    }

    [Fact]
    public void UncertainMatches_AreExcludedWithAReason()
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(50), Effect(1, 10));
        t.OnResult(At(500), Result(10, 0, 999));
        t.OnResult(At(760), Result(10));
        t.OnResult(At(780), Result(10));
        t.Stop();

        var m = Assert.Single(t.Completed);
        Assert.Equal([TimingIssue.DuplicateResult, TimingIssue.TargetMismatch], m.Issues);
        Assert.Equal([TimingIssue.TargetMismatch], m.Exclusions);
        Assert.Equal(710, m.EffectToAppliedMs(m.Targets[0]));
        Assert.Equal(1, Assert.Single(TimingAggregator.Aggregate([m])).Excluded);
    }

    /// <summary>自分に返る効果(吸収など)は、対象への適用と分ける。</summary>
    [Fact]
    public void SourceResult_IsSeparate()
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(50), Effect(1, 10));
        t.OnResult(At(700), Result(10, recipient: Self));
        t.OnResult(At(760), Result(10, hp: false));
        t.Stop();

        var target = Assert.Single(t.Completed).Targets[0];
        Assert.Equal((760d, 700d, false), (target.AppliedMs, target.SourceAppliedMs, target.HpChanged));
        Assert.Contains(TimingIssue.HpUnchanged, t.Completed[0].Issues);
    }

    private static bool Observe(ActionTimingTracker t, long ms, uint global, uint recipient = Enemy, bool replay = false) =>
        t.ObserveResult(At(ms), global, 0, recipient, recipient, false, replay);

    /// <summary>届いたのに使わなかった EffectResult は、理由を数に残す。対応付けの条件は緩めない。</summary>
    [Fact]
    public void Results_AreCountedByReason()
    {
        var t = Create();
        Assert.False(Observe(t, 0, 10));
        Press(t, 10, Request(1));
        t.OnEffect(At(50), Effect(1, 10));
        t.OnResultPacket(false);
        t.OnResultPacket(true);
        Assert.False(Observe(t, 100, 0));
        Assert.False(Observe(t, 110, 11));
        Assert.False(Observe(t, 120, 10, replay: true));
        Assert.False(Observe(t, 130, 12, recipient: 555));
        Assert.True(Observe(t, 760, 10));

        var c = t.Counters;
        Assert.Equal((1, 1, 6), (c.ResultPackets, c.ResultBasicPackets, c.ResultEntries));
        Assert.Equal((1, 1, 3, 1), (c.ResultsMatched, c.ResultsWithoutSequence, c.ResultsNotTracked, c.ResultsFromReplay));

        // 待っていないときと、無関係なキャラクターの分は、個別には残さない。
        Assert.Equal([ResultOutcome.NoSequence, ResultOutcome.NotTracked, ResultOutcome.Replay, ResultOutcome.Matched], t.ResultTraces.Select(x => x.Outcome));
        Assert.All(t.ResultTraces, x => Assert.Equal(ResultRecipient.PendingTarget, x.Recipient));
    }

    /// <summary>HP の減らない木人: ほかの EffectResult は届いているのに、待っている分だけが来ない。</summary>
    [Fact]
    public void NoResult_ShowsWhetherAnythingArrived()
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(50), Effect(1, 10));
        Observe(t, 700, 99, recipient: 555);
        Frames(t, 60, 5100);

        var m = Assert.Single(t.Completed);
        Assert.Equal((MeasurementStatus.NoResult, 1, 10u), (m.Status, m.ResultsWhileWaiting, m.GlobalSequence));
        Assert.Equal(5000, m.WaitedMs);
    }

    /// <summary>EffectResult より先に HP が書き換わっていた場合を、HP の変わらない効果と区別する。</summary>
    [Theory]
    [InlineData(641u, 0u, 0u, TimingIssue.HpAlreadyApplied)]
    [InlineData(641u, 641u, 641u, TimingIssue.HpUnchanged)]
    [InlineData(641u, 641u, 0u, null)]
    [InlineData(641u, 300u, 0u, null)]
    public void Hp_IsComparedAcrossTheTimeline(uint atEffect, uint before, uint packet, TimingIssue? expected)
    {
        var t = Create();
        Press(t, 0, Request(1));
        t.OnEffect(At(50), new(1, 10, Tomahawk, 0.4f, 0.6f, 0.6f, [new(Enemy, TimingTargetKind.Enemy, 4, [3], Distance(15), 641, new(atEffect, atEffect))]));
        t.OnFrame(At(60), false, _ => atEffect);
        t.OnFrame(At(700), false, _ => before);
        t.OnResult(At(710), Result(10, before: before, packet: packet));
        t.OnFrame(At(720), false, _ => packet);
        t.Stop();

        var m = Assert.Single(t.Completed);
        Assert.Equal(expected, m.Issues.Where(i => i is TimingIssue.HpAlreadyApplied or TimingIssue.HpUnchanged or TimingIssue.HpMismatch).Cast<TimingIssue?>().SingleOrDefault());
        Assert.Equal(new HpSample(atEffect, atEffect, before, packet, packet), m.Targets[0].Hp);
        Assert.Equal(before != atEffect ? 700 : packet != atEffect ? 720 : null, m.TimeOf(TimelineEventKind.HpChanged));
    }

    [Fact]
    public void SlowFrame_AndStop_AreMarked()
    {
        Assert.Contains(TimingIssue.SlowFrame, Tomahawks(15, 710, slow: true).Issues);

        var t = Create();
        Press(t, 0, Request(1));
        t.Stop();
        Assert.Equal(MeasurementStatus.Interrupted, Assert.Single(t.Completed).Status);
    }

    [Fact]
    public void Summary_HasMedianMinimumMaximumAndCount()
    {
        Assert.Equal(new TimingSummary(4, 2.5, 1, 9), TimingSummary.Of([9, 1, 2, 3]));
        Assert.Equal(new TimingSummary(3, 2, 1, 9), TimingSummary.Of([9, 1, 2]));
        Assert.Null(TimingSummary.Of([]));

        var groups = TimingAggregator.Aggregate([Tomahawks(3, 700), Tomahawks(12, 710), Tomahawks(18, 705), Tomahawks(19.9, 715), Tomahawks(19, 800, slow: true)]);
        Assert.Equal(["0-5m", "10-15m", "15-20m"], groups.Select(g => g.Band.ToString()));
        Assert.Equal(new TimingSummary(2, 710, 705, 715), groups[2].EffectToApplied);
        Assert.Equal(1, groups[2].Excluded);
    }

    /// <summary>保存した記録から、同じ集計を作り直せる。名前と個体の ID は残らない。</summary>
    [Fact]
    public void Session_RoundTrips()
    {
        var m = Tomahawks(12, 710);
        var session = new TimingSession(1, "2026.11.25.0000.0000", "0.0.1.0", DateTime.UnixEpoch, 5000, "manual", new(10, 8.3, 9), [], new(), [m]);
        var json = JsonSerializer.Serialize(session, ActionDiagnostics.JsonOptions);
        var read = JsonSerializer.Deserialize<TimingSession>(json, ActionDiagnostics.JsonOptions)!;

        Assert.Equal(TimingAggregator.Aggregate([m]), TimingAggregator.Aggregate(read.Measurements));
        // 診断を加える前の記録も読める。
        Assert.Null(read.Hooks);
        Assert.Null(read.Measurements[0].Targets[0].MaxHp);
        Assert.DoesNotContain("entityId", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("isReliable", json, StringComparison.Ordinal);
    }

    /// <summary>計測画面が使う翻訳キーが両言語にある。</summary>
    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void WindowKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(
            new[]
            {
                "Title", "Notice", "Start", "Stop", "Running", "Stopped", "Error", "Saved", "Counts", "Frames", "Summary", "Recent", "SummaryCell", "CountCell", "Results", "NoResultHint", "Column.Action",
                "Column.Distance", "Column.Count", "Column.Targets", "Column.RequestToEffect", "Column.EffectToApplied", "Column.RequestToApplied", "Column.State", "Countdown", "CountdownRunning", "CountdownNotice", "Column.CountdownInput",
                "Column.CountdownRequest", "Column.CountdownEffect", "Column.CountdownApplied", "Column.CountdownCombat", "Column.CountdownTargetCombat",
            },
            key => Assert.NotEmpty(loc.Get($"Timing.{key}")));
    }
}
