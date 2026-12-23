// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;

namespace ActionLens.Core.Tests;

/// <summary>移動スキルの開始と完了の計測。1 tick = 1ms、10ms ごとのフレームで、+Z の方向の対象へ動く。</summary>
public class MovementTests
{
    private const uint Self = 1;
    private const uint Enemy = 100;
    private const uint PrimalRend = 25753;

    private static TimingStamp At(long ms) => new(ms, (uint)(ms / 10));

    /// <param name="from">動き始める時刻(要求は 0)。</param>
    /// <param name="to">動き終わる時刻。</param>
    private static Func<long, Vector3> Dash(long from, long to, float distance) => ms => new(0, 0, Math.Clamp((ms - from) / (float)(to - from), 0, 1) * distance);

    private static ActionMeasurement Run(
        Func<long, Vector3> position, long? effect = 55, long? applied = 755, float target = 17.5f, int behaviour = 1, Func<long, Vector3>? targetAt = null,
        Action<ActionTimingTracker, long>? at = null, Func<long, bool?>? forced = null, long until = 3500, Func<long, bool>? skip = null)
    {
        var t = new ActionTimingTracker(new TimingClock(0, 1000), Self);
        targetAt ??= _ => new(0, 0, target);
        for (long ms = -600; ms <= until; ms += 10)
        {
            if (skip?.Invoke(ms) != true)
            {
                t.OnPosition(new(At(ms), position(ms), 0, forced?.Invoke(ms), false), id => id == Enemy ? targetAt(ms) : null);
                t.OnFrame(At(ms), false);
            }

            at?.Invoke(t, ms);
            if (ms == 0)
            {
                t.BeginInput(At(2), false, false);
                t.OnRequest(At(2), Request(1, behaviour, target, targetAt(0)));
                t.EndInput(At(2), false, 0, 0);
            }

            if (effect is { } e && e >= ms && e < ms + 10)
            {
                t.OnEffect(At(e), new(1, 10, PrimalRend, 0.5f, 0.6f, 0.6f, [new(Enemy, TimingTargetKind.Enemy, 16845, [3], null)]));
            }

            if (applied is { } a && a >= ms && a < ms + 10)
            {
                t.OnResult(At(a), new(10, 0, Enemy, Enemy, false, 100, 90, 90));
            }
        }

        t.Stop();
        return t.Completed.Single(m => m.Index == 1);
    }

    private static TimingRequest Request(ushort sequence, int behaviour = 1, float target = 17.5f, Vector3? position = null) => new(
        PrimalRend, null, sequence, 0, 0.5f, 21, 100, new(target, 0, 0.5, 2), new(behaviour, false, Enemy, position ?? new(0, 0, target)));

    [Fact]
    public void Dash_RecordsStartAndEndInOrder()
    {
        var m = Run(Dash(200, 500, 15));
        var move = m.Movement!;

        Assert.Equal(MovementClass.Fast, move.Class);
        Assert.Empty(move.Issues);
        Assert.True(move.IsReliable);
        Assert.Equal(MovementOrder.AfterEffect, move.Order);
        Assert.Equal((200d, 210d, 10d), (move.Start!.AfterMs, move.Start.Ms, move.Start.UncertaintyMs));
        Assert.Equal((490d, 500d), (move.End!.AfterMs, move.End.Ms));
        Assert.Equal((15d, 15d, 0d, 0d, 0d), (move.Distance, move.PathLength, move.AngleToTarget, move.AngleToFacing, move.FinalEdge));
        Assert.Equal(
            [TimelineEventKind.Input, TimelineEventKind.Request, TimelineEventKind.EffectReceived, TimelineEventKind.MoveStarted, TimelineEventKind.MoveCompleted, TimelineEventKind.EffectApplied],
            m.Events.Select(e => e.Kind));
        Assert.Equal(15, m.Distance!.Edge);
    }

    /// <summary>ActionEffect より先に動き始めても、時刻の順に残す。</summary>
    [Fact]
    public void StartBeforeEffect_KeepsTheOrder()
    {
        var m = Run(Dash(20, 320, 15), effect: 105);

        Assert.Equal(MovementOrder.BeforeEffect, m.Movement!.Order);
        Assert.True(m.Movement.IsReliable);
        Assert.Equal([TimelineEventKind.MoveStarted, TimelineEventKind.EffectReceived], m.Events.Select(e => e.Kind).Skip(2).Take(2));
    }

    /// <summary>ActionEffect を挟む2回の確認の間に動いたときは、どちらが先とも言わない。</summary>
    [Fact]
    public void StartInTheFrameOfTheEffect_IsNotOrdered() => Assert.Equal(MovementOrder.SameFrame, Run(Dash(50, 350, 15), effect: 55).Movement!.Order);

    [Fact]
    public void Stationary_IsNotMoved()
    {
        var m = Run(_ => new(3, 0, 3), target: 5);

        Assert.Equal((MovementClass.None, null, null), (m.Movement!.Class, m.Movement.Start, m.Movement.End));
        Assert.DoesNotContain(m.Events, e => e.Kind is TimelineEventKind.MoveStarted or TimelineEventKind.MoveCompleted);
        Assert.False(m.Movement.IsReliable);
    }

    [Fact]
    public void Walking_IsNotTakenForTheSkill()
    {
        var move = Run(ms => new(0, 0, Math.Clamp(ms - 300, 0, 400) * 0.006f)).Movement!;

        Assert.Equal(MovementClass.WalkSpeed, move.Class);
        Assert.False(move.IsReliable);
    }

    [Fact]
    public void WalkingIntoTheDash_StartsWhereTheSpeedChanges()
    {
        var move = Run(ms => new(0, 0, (Math.Min(ms, 200) * 0.006f) + (Math.Clamp((ms - 200) / 300f, 0, 1) * 15))).Movement!;

        Assert.Equal(210, move.Start!.Ms);
        Assert.Contains(MovementIssue.MovingBeforeRequest, move.Issues);
        Assert.False(move.IsReliable);
    }

    /// <summary>要求の後に歩き始めてから、移動スキルの動きに変わった場合。</summary>
    [Fact]
    public void WalkingAfterTheRequest_IsMarked()
    {
        var move = Run(ms => new(0, 0, (Math.Clamp(ms - 50, 0, 150) * 0.006f) + (Math.Clamp((ms - 200) / 300f, 0, 1) * 15))).Movement!;

        Assert.Contains(MovementIssue.SlowBeforeStart, move.Issues);
        Assert.False(move.IsReliable);
    }

    [Fact]
    public void WalkingAfterTheDash_EndsWhereTheSpeedChanges()
    {
        var move = Run(ms => new(Math.Clamp(ms - 500, 0, 1000) * 0.006f, 0, Dash(200, 500, 15)(ms).Z)).Movement!;

        Assert.Equal(500, move.End!.Ms);
        Assert.Contains(MovementIssue.MovingAfterEnd, move.Issues);
    }

    [Fact]
    public void Knockback_IsMarkedOnlyDuringTheMeasurement()
    {
        Assert.Contains(MovementIssue.KnockbackReceived, Run(Dash(200, 500, 15), at: (t, ms) => { if (ms == 150) t.OnKnockback(At(151)); }).Movement!.Issues);
        Assert.Empty(Run(Dash(200, 500, 15), at: (t, ms) => { if (ms == 1000) t.OnKnockback(At(1001)); }).Movement!.Issues);
    }

    [Fact]
    public void AnotherMovementSkill_IsMarked() => Assert.Contains(
        MovementIssue.AnotherSkill, Run(Dash(200, 500, 15), at: (t, ms) => { if (ms == 300) t.OnRequest(At(301), Request(2)); }).Movement!.Issues);

    [Fact]
    public void MovingTarget_IsMarkedButKept()
    {
        var move = Run(Dash(200, 500, 15), targetAt: ms => new(0, 0, 17.5f + (Math.Clamp(ms, 0, 400) * 0.0025f))).Movement!;

        Assert.Equal([MovementIssue.TargetMoved], move.Issues);
        Assert.Equal((1d, 1d), (move.TargetMoved, move.FinalEdge));
        Assert.True(move.IsReliable);
    }

    [Fact]
    public void StoppingShort_IsMarkedOnlyForSkillsThatGoToTheTarget()
    {
        Assert.Contains(MovementIssue.StoppedShort, Run(Dash(200, 400, 8)).Movement!.Issues);

        var back = Run(ms => -Dash(200, 400, 10)(ms), behaviour: 4).Movement!;
        Assert.DoesNotContain(MovementIssue.StoppedShort, back.Issues);
        Assert.Equal((180d, 25d), (back.AngleToTarget, back.FinalEdge));
    }

    [Fact]
    public void Teleport_IsASingleFrame()
    {
        var move = Run(ms => new(0, 0, ms >= 200 ? 15 : 0)).Movement!;

        Assert.Equal([MovementIssue.SingleFrame], move.Issues);
        Assert.Equal((0d, 200d), (move.DurationMs, move.Start!.Ms));
    }

    [Fact]
    public void MissingEffect_IsNotUsed()
    {
        var m = Run(_ => default, effect: null, applied: null);

        Assert.Equal(MeasurementStatus.NoEffect, m.Status);
        Assert.Contains(MovementIssue.NoEffect, m.Movement!.Issues);
    }

    [Fact]
    public void SlowFrameAtTheStart_IsNotUsed()
    {
        var move = Run(Dash(200, 500, 15), skip: ms => ms is > 170 and < 240).Movement!;

        Assert.Equal((170d, 240d), (move.Start!.AfterMs, move.Start.Ms));
        Assert.Contains(MovementIssue.SlowFrame, move.Issues);
    }

    [Fact]
    public void StoppingDuringTheDash_IsTruncated()
    {
        var m = Run(Dash(200, 500, 15), applied: null, until: 400);

        Assert.Equal(MeasurementStatus.Interrupted, m.Status);
        Assert.Contains(MovementIssue.Truncated, m.Movement!.Issues);
        Assert.Null(m.Movement.End);
        Assert.NotNull(m.Movement.Start);
    }

    /// <summary>印は移動スキルの動きを選ぶためだけに使い、開始と完了の時刻は座標の変化で決める。</summary>
    [Fact]
    public void InternalSignal_DoesNotSetTheTimes()
    {
        var move = Run(Dash(200, 500, 15), forced: ms => ms is >= 150 and < 520).Movement!;

        var span = Assert.Single(move.ForcedSpans!);
        Assert.Equal((150d, 520d), (span.On.Ms, span.Off!.Ms));
        Assert.Empty(move.KnockbackSpans!);
        Assert.Equal(210, move.Start!.Ms);
        Assert.Null(Run(Dash(200, 500, 15)).Movement!.ForcedSpans);
    }

    /// <summary>印が立っていれば、ゆっくり動き出す短い移動でも、通常の移動と取り違えない。</summary>
    [Fact]
    public void SlowStartWithTheSignal_IsTheSkill()
    {
        // 時間の3乗で加速する、0.98m の移動。
        Vector3 Ease(long ms) => new(0, 0, MathF.Pow(Math.Clamp((ms - 200) / 300f, 0, 1), 3) * 0.98f);
        var move = Run(Ease, target: 2.48f, forced: ms => ms is > 200 and <= 500).Movement!;

        Assert.Equal((MovementClass.Skill, true), (move.Class, move.IsReliable));
        Assert.Empty(move.Issues);
        Assert.True(move.Moved!.Ms > move.Start!.Ms);
        Assert.Equal(500, move.End!.Ms);
        Assert.Equal(MovementClass.WalkSpeed, Run(Ease, target: 2.48f, forced: _ => false).Movement!.Class);
    }

    /// <summary>印で区別できれば、前後に歩いていても使える。</summary>
    [Fact]
    public void WalkingAroundTheSignal_IsSeparated()
    {
        var move = Run(
            ms => new(Math.Clamp(ms - 500, 0, 1000) * 0.006f, 0, (Math.Min(ms, 200) * 0.006f) + (Math.Clamp((ms - 200) / 300f, 0, 1) * 15)),
            forced: ms => ms is > 200 and <= 500).Movement!;

        Assert.Equal((210d, 500d), (move.Start!.Ms, move.End!.Ms));
        Assert.Equal([MovementIssue.MovingBeforeRequest, MovementIssue.MovingAfterEnd], move.Issues);
        Assert.True(move.IsReliable);
        Assert.Equal(15, move.Distance, 0.01);
    }

    /// <summary>停止位置は、中心、対象の外縁、自分の外縁からの距離を分け、重なりも負の値で残す。</summary>
    [Theory]
    [InlineData(16, 1.5, -0.5, -1)]
    [InlineData(15, 2.5, 0.5, 0)]
    public void StopPosition_KeepsTheSignedDistances(float distance, double center, double toEdge, double gap)
    {
        var end = Run(Dash(200, 500, distance)).Movement!.AtEnd!;

        Assert.Equal((center, toEdge, gap), (end.Center, end.ToTargetEdge, end.Gap));
        Assert.Equal((17.5, 0d), (end.TargetToward, end.TargetSide));
    }

    [Fact]
    public void AlreadyOverlapping_KeepsTheDistanceAtTheRequest()
    {
        var move = Run(_ => default, target: 1).Movement!;

        Assert.Equal((MovementClass.None, null), (move.Class, move.AtEnd));
        Assert.Equal(-1.5, move.AtRequest!.Gap);
    }

    /// <summary>ダメージのない移動技には EffectResult が届かない。移動の測定は、それと関係なく使う。</summary>
    [Fact]
    public void MissingResult_DoesNotAffectTheMovement()
    {
        var m = Run(Dash(200, 500, 15), applied: null, until: 6000);

        Assert.Equal(MeasurementStatus.NoResult, m.Status);
        Assert.False(m.IsReliable);
        Assert.True(m.Movement!.IsReliable);
        Assert.Equal(500, m.Movement.End!.Ms);
        var group = Assert.Single(TimingAggregator.AggregateMovement([m, Run(Dash(200, 500, 15))]));
        Assert.Equal((2, 1, 0), (group.RequestToEnd!.Count, group.WithoutResult, group.Excluded));
        Assert.Equal(1, group.EndToApplied!.Count);
        Assert.Equal(2, Assert.Single(TimingAggregator.AggregateStops([m, Run(Dash(200, 500, 15))])).Center.Count);
    }

    /// <summary>動かなかった使用は、失敗した測定と分けて数える。発動が認められないものや、観測の短いものは含めない。</summary>
    [Fact]
    public void Stationary_IsANormalResult()
    {
        var overlapping = Run(_ => default, target: 1);
        var rejected = Run(_ => default, effect: null, applied: null, target: 1);
        var interrupted = Run(_ => default, target: 1, until: 1000);

        Assert.Equal([true, false, false], new[] { overlapping, rejected, interrupted }.Select(m => m.Movement!.IsStationary));
        var group = Assert.Single(TimingAggregator.AggregateStationary([overlapping, rejected, interrupted, Run(Dash(200, 500, 15))]));
        Assert.Equal((1, -1.5, 753d), (group.Gap.Count, group.Gap.Median, group.RequestToApplied!.Median));
        var total = Assert.Single(TimingAggregator.AggregateMovement([overlapping, rejected, interrupted]));
        Assert.Equal((1, 2), (total.Stationary, total.Excluded));
    }

    [Fact]
    public void Stops_LeaveOutMovingTargets()
    {
        var still = Run(Dash(200, 500, 15));
        var moving = Run(Dash(200, 500, 15), targetAt: ms => new(0, 0, 17.5f + (Math.Clamp(ms, 0, 400) * 0.0025f)));

        var stop = Assert.Single(TimingAggregator.AggregateStops([still, moving]));
        Assert.Equal((1, 0.5, 0.5, 2d), (stop.Center.Count, stop.ToTargetEdge.Median, stop.SelfRadius, stop.TargetRadius));
    }

    /// <summary>停止位置を持たない記録は、軌跡から同じ値に測り直せる。対象が動いていれば、位置を推測しない。</summary>
    [Fact]
    public void OldRecord_IsMeasuredAgainFromTheTrace()
    {
        static ActionMeasurement Old(ActionMeasurement m) => m with
        {
            Movement = m.Movement! with
            {
                AtRequest = null, AtStart = null, AtEnd = null, Moved = null, Class = MovementClass.Fast,
                Trace = m.Movement.Trace.Select(t => t with { TargetToward = null, TargetSide = null }).ToList(),
            },
        };
        var m = Run(Dash(200, 500, 15), forced: ms => ms is > 200 and <= 500);
        var again = MovementAnalyzer.Reanalyze(Old(m));

        Assert.Equal(MovementClass.Skill, again.Movement!.Class);
        Assert.Equal((m.Movement!.AtEnd, m.Movement.Start!.Ms, m.Movement.End!.Ms), (again.Movement.AtEnd, again.Movement.Start!.Ms, again.Movement.End!.Ms));
        Assert.Equal(m.Events.Select(e => (e.Kind, e.Ms)), again.Events.Select(e => (e.Kind, e.Ms)));
        Assert.Same(m, MovementAnalyzer.Reanalyze(m));

        // 対象のない技(地点指定など)の新しい記録は、測り直さない。測り直すと、指定した位置との差が失われる。
        var ground = m with { Movement = m.Movement with { AtRequest = null, AtStart = null, AtEnd = null, EndToLocation = 0 } };
        Assert.Same(ground, MovementAnalyzer.Reanalyze(ground));

        var moving = Run(Dash(200, 500, 15), targetAt: ms => new(0, 0, 17.5f + (Math.Clamp(ms, 0, 400) * 0.0025f)));
        Assert.Null(MovementAnalyzer.Reanalyze(Old(moving)).Movement!.AtEnd);
    }

    [Fact]
    public void Aggregate_SplitsByTheDistanceAtTheRequest()
    {
        var near = Run(Dash(200, 260, 3), target: 5.5f);
        var far = Run(Dash(200, 500, 15));
        var groups = TimingAggregator.AggregateMovement([near, far, Run(_ => default)]);

        Assert.Equal(["0-5m", "15-20m"], groups.Select(g => g.Band.ToString()));
        Assert.Equal((208d, 155d, 290d, 255d), (groups[1].RequestToStart!.Median, groups[1].EffectToStart!.Median, groups[1].Duration!.Median, groups[1].EndToApplied!.Median));
        Assert.Equal((1, 1, 0), (groups[1].AfterEffect, groups[1].Stationary, groups[1].Excluded));
    }

    /// <summary>軌跡は相対位置だけで、いた場所が分からない。</summary>
    [Fact]
    public void SavedTrace_IsRelative()
    {
        var m = Run(ms => new Vector3(4321, 0, 0) + Dash(200, 500, 15)(ms), targetAt: _ => new(4321, 0, 17.5f));
        var json = JsonSerializer.Serialize(m, ActionDiagnostics.JsonOptions);

        Assert.DoesNotContain("4321", json);
        Assert.DoesNotContain("targetId", json);
        Assert.Equal(15, m.Movement!.Trace[^1].Toward);
        Assert.Equal(m.Movement.Start, JsonSerializer.Deserialize<ActionMeasurement>(json, ActionDiagnostics.JsonOptions)!.Movement!.Start);
    }

    [Theory]
    [InlineData(25753, 1, true)]
    [InlineData(16478, 0, true)]
    [InlineData(7571, 0, false)]
    [InlineData(31, 0, false)]
    public void Skills_AreFoundByTheSheet(uint id, int behaviour, bool expected) => Assert.Equal(expected, MovementSkill.Matches(id, behaviour));
}
