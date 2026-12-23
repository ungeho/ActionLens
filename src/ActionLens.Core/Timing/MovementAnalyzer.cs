// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Timing;

/// <param name="Ms">計測開始からのミリ秒。</param>
/// <param name="Target">対象の位置。</param>
public readonly record struct MovementPoint(double Ms, SelfSample Self, Vector3? Target);

/// <param name="Points">要求の少し前からの、フレームごとの位置。時刻の順。</param>
/// <param name="Radii">自分と対象のヒットボックスの半径。</param>
/// <param name="KnockbackMs">自分を動かす効果を受けた時刻。</param>
/// <param name="OtherSkillMs">次に別の移動スキルを要求した時刻。</param>
public sealed record MovementInput(
    MovementSkill Skill, IReadOnlyList<MovementPoint> Points, double RequestMs, double? EffectMs, (double Self, double Target)? Radii,
    IReadOnlyList<double> KnockbackMs, double? OtherSkillMs);

/// <summary>フレームごとの座標から、移動の開始と完了を見つける。</summary>
/// <remarks>
/// 開始と完了は、水平の座標が変わったかどうかで決める。通常の移動とは速さで区別する。
/// 「経路に沿って動かされている」印が読めれば、印が立っている間の座標の変化だけを移動スキルとみなす。
/// 時刻は、印ではなく座標の変化で決める。印の立たない移動は、速さで区別する。
/// </remarks>
public static class MovementAnalyzer
{
    /// <summary>これより速ければ、通常の移動ではないとみなす(m/s)。走行は約6、スプリントで約7.8。</summary>
    public const double FastSpeed = 10;

    /// <summary>これより短い1フレームの移動は、数えない(m)。止まっている間の座標は変わらない。軌跡の丸め(1mm)より大きくしてある。</summary>
    public const double StepThreshold = 0.0015;

    /// <summary>はっきり動いたとみなす、開始した位置からの距離(m)。</summary>
    public const double NoticeableDistance = 0.1;

    /// <summary>動きの途中で、座標が変わらないフレームを許す時間。</summary>
    public const double GapMs = 50;

    /// <summary>止まったと判断するために必要な、静止の時間。</summary>
    public const double RestMs = 100;

    /// <summary>この合計より短い移動は、動かなかったとみなす(m)。</summary>
    public const double MinimumDistance = 0.1;

    /// <summary>通常の移動の速さの部分が、これより長く続けば、別の移動が混ざった可能性がある。</summary>
    public const double WalkMs = 50;

    /// <summary>対象へ向かう移動が、これより離れて終われば、手前で止まったとみなす(m)。</summary>
    public const double ShortEdge = 1.5;

    public const double TargetMovedDistance = 0.5;

    /// <summary>軌跡に残す、要求の前と完了の後の時間。</summary>
    public const double TraceMarginMs = 200;

    /// <summary>動かなかった場合に軌跡を残す、要求からの時間。</summary>
    public const double TraceStillMs = 1500;

    /// <summary>Action シートで、対象か指定した位置へ向かう技に付いている値。</summary>
    private const int TowardTarget = 1;

    public static MovementMeasurement? Analyze(MovementInput input)
    {
        var p = input.Points;
        var origin = LastIndex(p, x => x.Ms <= input.RequestMs);
        if (p.Count < 2 || origin < 0)
        {
            return null;
        }

        var runs = Runs(p).Where(r => p[r.Last].Ms > input.RequestMs).ToList();
        var skill = runs.FirstOrDefault(r => r.Forced && p[r.First].Ms > input.RequestMs && Flat(p[r.First - 1].Self.Position, p[r.Last].Self.Position) >= MinimumDistance);
        var fast = runs.FirstOrDefault(r => FirstFast(p, r, input.RequestMs) > 0);
        var issues = new HashSet<MovementIssue>();
        var kind = MovementClass.None;
        int start = -1, end = -1;
        if (skill.Last > 0)
        {
            kind = MovementClass.Skill;
            start = skill.First;
            end = skill.Last;
            var walks = Runs(p).Where(r => !r.Forced).ToList();
            if (walks.Any(r => p[r.First - 1].Ms <= input.RequestMs && p[r.Last].Ms > input.RequestMs))
            {
                issues.Add(MovementIssue.MovingBeforeRequest);
            }

            if (walks.Any(r => p[r.First - 1].Ms > input.RequestMs && r.Last < start))
            {
                issues.Add(MovementIssue.SlowBeforeStart);
            }

            if (walks.Any(r => r.First > end && p[r.First - 1].Ms - p[end].Ms <= RestMs))
            {
                issues.Add(MovementIssue.MovingAfterEnd);
            }

            if (p[^1].Self.Forced == true)
            {
                issues.Add(MovementIssue.Truncated);
            }
        }
        else if (fast.Last > 0)
        {
            kind = MovementClass.Fast;
            start = fast.First;
            end = fast.Last;
            var firstFast = FirstFast(p, fast, input.RequestMs);
            var lastFast = Enumerable.Range(firstFast, fast.Last - firstFast + 1).Last(i => Speed(p, i) > FastSpeed);
            if (p[fast.First].Ms <= input.RequestMs)
            {
                issues.Add(MovementIssue.MovingBeforeRequest);
                start = firstFast;
            }
            else if (p[firstFast - 1].Ms - p[fast.First - 1].Ms > WalkMs)
            {
                // 移動スキル自体がゆっくり始まる可能性もあるので、最初に動いた時点を残し、印だけを付ける。
                issues.Add(MovementIssue.SlowBeforeStart);
            }

            if (p[fast.Last].Ms - p[lastFast].Ms > WalkMs)
            {
                issues.Add(MovementIssue.MovingAfterEnd);
                end = lastFast;
            }
            else if (p[^1].Ms - p[end].Ms < RestMs)
            {
                issues.Add(MovementIssue.Truncated);
            }
        }
        else if (runs.FirstOrDefault(r => Flat(p[r.First - 1].Self.Position, p[r.Last].Self.Position) >= MinimumDistance) is { Last: > 0 } slow)
        {
            kind = MovementClass.WalkSpeed;
            (start, end) = (slow.First, slow.Last);
            if (p[start].Ms <= input.RequestMs)
            {
                issues.Add(MovementIssue.MovingBeforeRequest);
            }

            if (p[^1].Ms - p[end].Ms < RestMs)
            {
                issues.Add(MovementIssue.Truncated);
            }
        }

        var moved = start > 0;
        var stop = moved ? end : p.Count - 1;
        var from = p[origin];
        var a = moved ? p[start - 1].Self.Position : from.Self.Position;
        var b = moved ? p[end].Self.Position : from.Self.Position;
        var path = 0d;
        var peak = 0d;
        for (var i = Math.Max(1, start); moved && i <= end; i++)
        {
            path += Flat(p[i - 1].Self.Position, p[i].Self.Position);
            peak = Math.Max(peak, Speed(p, i));
        }

        // 要求の前の確認から数える。開始が次の確認で見つかった場合も、その間隔を含めるため。
        var intervals = Enumerable.Range(origin + 1, Math.Max(0, stop - origin)).Select(i => p[i].Ms - p[i - 1].Ms).DefaultIfEmpty(0).ToList();
        if (moved && intervals.Max() >= ActionTimingTracker.SlowFrameMs)
        {
            issues.Add(MovementIssue.SlowFrame);
        }

        if (kind is MovementClass.Fast or MovementClass.Skill && start == end)
        {
            issues.Add(MovementIssue.SingleFrame);
        }

        if (input.EffectMs == null)
        {
            issues.Add(MovementIssue.NoEffect);
        }

        if (input.KnockbackMs.Any(ms => ms >= p[0].Ms && ms <= p[stop].Ms))
        {
            issues.Add(MovementIssue.KnockbackReceived);
        }

        if (input.OtherSkillMs is { } other && other <= p[stop].Ms)
        {
            issues.Add(MovementIssue.AnotherSkill);
        }

        double? targetMoved = from.Target is { } t0 && p[stop].Target is { } t1 ? Flat(t0, t1) : null;
        if (targetMoved >= TargetMovedDistance)
        {
            issues.Add(MovementIssue.TargetMoved);
        }

        var finalEdge = Edge(p[stop], input.Radii);
        if (kind is MovementClass.Fast or MovementClass.Skill && input.Skill is { BehaviourType: TowardTarget, GroundTarget: false } && finalEdge > ShortEdge)
        {
            issues.Add(MovementIssue.StoppedShort);
        }

        var facing = new Vector2(MathF.Sin(from.Self.Rotation), MathF.Cos(from.Self.Rotation));
        var toTarget = from.Target is { } target && Flat(from.Self.Position, target) > 0.01 ? Vector2.Normalize(Plane(target - from.Self.Position)) : (Vector2?)null;
        var direction = Plane(b - a);
        var axis = toTarget ?? facing;
        var noticed = moved ? Enumerable.Range(start, end - start + 1).FirstOrDefault(i => Flat(a, p[i].Self.Position) >= NoticeableDistance) : 0;
        var startEdge = moved ? EdgeAt(p, start) : null;
        var endEdge = moved && !issues.Contains(MovementIssue.Truncated) ? EdgeAt(p, end) : null;
        return new(
            input.Skill.BehaviourType, input.Skill.GroundTarget, kind, issues.Order().ToList(), Order(startEdge, input.EffectMs), startEdge, endEdge,
            Math.Round(Flat(a, b), 3), Math.Round(path, 3), Math.Round(b.Y - a.Y, 3), Math.Round(peak, 1),
            Angle(direction, toTarget), Angle(direction, facing), finalEdge, targetMoved is { } tm ? Math.Round(tm, 3) : null,
            Math.Round(intervals.Average(), 3), Math.Round(intervals.Max(), 3),
            Spans(p, x => x.Self.Forced), Spans(p, x => x.Self.Knockback),
            Trace(input, from, axis, moved ? p[end].Ms + TraceMarginMs : input.RequestMs + TraceStillMs),
            input.Skill.Kind, input.Skill.TargetKind, noticed > 0 ? EdgeAt(p, noticed) : null,
            Relation(from), moved ? Relation(p[start - 1]) : null, endEdge == null ? null : Relation(p[end]),
            endEdge != null && input.Skill.Location is { } location ? Math.Round(Flat(b, location), 3) : null);

        TargetRelation? Relation(MovementPoint x)
        {
            if (x.Target is not { } t || input.Radii is not { } r)
            {
                return null;
            }

            var center = Flat(x.Self.Position, t);
            var plane = Plane(t - from.Self.Position);
            return new(
                Math.Round(center, 4), Math.Round(center - r.Target, 4), Math.Round(center - r.Target - r.Self, 4),
                Math.Round(Vector2.Dot(plane, axis), 3), Math.Round(Across(plane, axis), 3), Math.Round(t.Y - from.Self.Position.Y, 3));
        }
    }

    /// <summary>保存した軌跡から、今の判定で測り直す。判定を直したときに、過去の計測を使うため。</summary>
    /// <remarks>
    /// 軌跡は 1mm で丸めてあり、フレーム番号と向きは残っていない。対象の位置を持たない古い記録では、対象が動いていないときだけ位置を復元する。
    /// 対象のない技は新しい記録でも AtRequest を持たないので、Moved と EndToLocation があれば古い記録とみなさない。
    /// 測り直せない注意(ノックバック、別の移動スキル)は、元の記録から引き継ぐ。
    /// </remarks>
    public static ActionMeasurement Reanalyze(ActionMeasurement m)
    {
        if (m.Movement is not { AtRequest: null, Moved: null, EndToLocation: null, Trace.Count: > 1 } old || m.TimeOf(TimelineEventKind.Request) is not { } request)
        {
            return m;
        }

        var target = m.Distance is { } d && old.TargetMoved == 0 ? new Vector3(0, (float)d.Vertical, (float)d.Center) : (Vector3?)null;
        var points = old.Trace.Select(t => new MovementPoint(
            request + t.Ms, new(default, new((float)t.Side, (float)t.Height, (float)t.Toward), 0, t.Forced, t.Knockback), target)).ToList();
        var result = Analyze(new(
            new(old.BehaviourType, old.GroundTarget, 0, target, old.Kind, old.TargetKind), points, request, m.TimeOf(TimelineEventKind.EffectReceived),
            m.Distance is { } r ? (r.SelfRadius, r.TargetRadius) : null, [], null));
        if (result == null)
        {
            return m;
        }

        MovementIssue[] kept = [MovementIssue.KnockbackReceived, MovementIssue.AnotherSkill];
        result = result with { AngleToFacing = old.AngleToFacing, Issues = result.Issues.Union(old.Issues.Where(kept.Contains)).Order().ToList() };
        return m with { Movement = result, Events = WithMovement(m.Events, result) };
    }

    /// <summary>移動の開始と完了を、出来事の並びに加える。すでにあれば置き換える。</summary>
    public static IReadOnlyList<TimelineEvent> WithMovement(IEnumerable<TimelineEvent> events, MovementMeasurement? movement)
    {
        var list = events.Where(e => e.Kind is not (TimelineEventKind.MoveStarted or TimelineEventKind.MoveCompleted)).ToList();
        if (movement?.Start is { } start)
        {
            list.Add(new(TimelineEventKind.MoveStarted, start.Ms, start.Frame));
        }

        if (movement?.End is { } end)
        {
            list.Add(new(TimelineEventKind.MoveCompleted, end.Ms, end.Frame));
        }

        return list.OrderBy(e => e.Ms).ToList();
    }

    /// <summary>動いた時点は、直前の確認とこの確認の間。順序を決められるのは、ActionEffect がその外にあるときだけ。</summary>
    private static MovementOrder? Order(FrameEdge? start, double? effectMs) => start == null || effectMs is not { } effect ? null
        : start.Ms <= effect ? MovementOrder.BeforeEffect
        : start.AfterMs >= effect ? MovementOrder.AfterEffect
        : MovementOrder.SameFrame;

    /// <summary>続いている動き。First は、動いた後の位置が見えた最初の点なので、直前の点は必ずある。</summary>
    private static List<(int First, int Last, bool Forced)> Runs(IReadOnlyList<MovementPoint> p)
    {
        var runs = new List<(int First, int Last, bool Forced)>();
        for (var i = 1; i < p.Count; i++)
        {
            if (Flat(p[i - 1].Self.Position, p[i].Self.Position) < StepThreshold)
            {
                continue;
            }

            // 印が変われば、通常の移動と移動スキルの境目とみなす。
            var forced = p[i].Self.Forced == true;
            if (runs.Count > 0 && runs[^1].Forced == forced && p[i - 1].Ms - p[runs[^1].Last].Ms <= GapMs)
            {
                runs[^1] = (runs[^1].First, i, forced);
            }
            else
            {
                runs.Add((i, i, forced));
            }
        }

        return runs;
    }

    /// <summary>要求より後で、最初に通常の移動より速くなった点。なければ -1。</summary>
    private static int FirstFast(IReadOnlyList<MovementPoint> p, (int First, int Last, bool Forced) run, double requestMs)
    {
        for (var i = run.First; i <= run.Last; i++)
        {
            if (p[i].Ms > requestMs && Speed(p, i) > FastSpeed && Flat(p[i - 1].Self.Position, p[run.Last].Self.Position) >= MinimumDistance)
            {
                return i;
            }
        }

        return -1;
    }

    private static List<SignalSpan>? Spans(IReadOnlyList<MovementPoint> p, Func<MovementPoint, bool?> signal)
    {
        if (p.All(x => signal(x) == null))
        {
            return null;
        }

        var spans = new List<SignalSpan>();
        for (var i = 0; i < p.Count; i++)
        {
            var on = signal(p[i]) == true;
            var before = i > 0 && signal(p[i - 1]) == true;
            if (on && !before)
            {
                spans.Add(new(EdgeAt(p, i), null));
            }
            else if (!on && before)
            {
                spans[^1] = spans[^1] with { Off = EdgeAt(p, i) };
            }
        }

        return spans;
    }

    private static List<MovementFrame> Trace(MovementInput input, MovementPoint from, Vector2 axis, double untilMs) => input.Points
        .Where(x => x.Ms >= input.RequestMs - TraceMarginMs && x.Ms <= untilMs)
        .Select(x =>
        {
            var offset = x.Self.Position - from.Self.Position;
            var plane = Plane(offset);
            var target = x.Target is { } t ? Plane(t - from.Self.Position) : (Vector2?)null;
            return new MovementFrame(
                Math.Round(x.Ms - input.RequestMs, 3), Math.Round(Vector2.Dot(plane, axis), 3), Math.Round(Across(plane, axis), 3),
                Math.Round(offset.Y, 3), Edge(x, input.Radii), x.Self.Forced, x.Self.Knockback,
                target is { } a ? Math.Round(Vector2.Dot(a, axis), 3) : null, target is { } b ? Math.Round(Across(b, axis), 3) : null);
        }).ToList();

    private static FrameEdge EdgeAt(IReadOnlyList<MovementPoint> p, int i) => new(p[Math.Max(0, i - 1)].Ms, p[i].Ms, p[i].Self.Stamp.Frame);

    private static double Across(Vector2 v, Vector2 axis) => (v.X * axis.Y) - (v.Y * axis.X);

    private static double? Edge(MovementPoint x, (double Self, double Target)? radii) =>
        x.Target is { } t && radii is { } r ? Math.Round(Math.Max(0, Flat(x.Self.Position, t) - r.Self - r.Target), 3) : null;

    private static double Speed(IReadOnlyList<MovementPoint> p, int i) =>
        p[i].Ms - p[i - 1].Ms is > 0 and var ms ? Flat(p[i - 1].Self.Position, p[i].Self.Position) * 1000 / ms : 0;

    private static double Flat(Vector3 a, Vector3 b) => Plane(b - a).Length();

    private static Vector2 Plane(Vector3 v) => new(v.X, v.Z);

    private static double? Angle(Vector2 a, Vector2? b) => b is { } other && a.Length() >= MinimumDistance
        ? Math.Round(Math.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(a), other), -1, 1)) * 180 / Math.PI, 1)
        : null;

    private static int LastIndex(IReadOnlyList<MovementPoint> p, Func<MovementPoint, bool> match)
    {
        for (var i = p.Count - 1; i >= 0; i--)
        {
            if (match(p[i]))
            {
                return i;
            }
        }

        return -1;
    }
}
