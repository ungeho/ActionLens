// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Timing;

/// <summary>使用要求。</summary>
/// <param name="SourceSequence">要求ごとに進む番号。ActionEffect に同じ値が入って返る。</param>
/// <param name="Movement">使用者が移動しうるアクションなら、その情報。</param>
public sealed record TimingRequest(
    uint ActionId, string? ActionName, ushort SourceSequence, int CastMs, float AnimationLock, uint Job, int Level, DistanceSample? Distance,
    MovementSkill? Movement = null);

/// <param name="EntityId">対応付けにだけ使い、保存しない。</param>
public sealed record TimingEffectTarget(uint EntityId, TimingTargetKind Kind, uint BaseId, IReadOnlyList<int> EffectTypes, DistanceSample? Distance, uint? MaxHp = null, HpSample? Hp = null);

public sealed record TimingEffect(
    ushort SourceSequence, uint GlobalSequence, uint ActionId, float LockBefore, float LockPacket, float LockAfter, IReadOnlyList<TimingEffectTarget> Targets);

/// <summary>EffectResult の1件。</summary>
/// <param name="TargetId">パケットに書かれた、アクションの対象。</param>
/// <param name="RecipientId">HP などを書き換えられた相手。対象か、使用者自身。</param>
/// <param name="HpBefore">処理の直前の、受け取った相手の HP。</param>
/// <param name="HpPacket">パケットに書かれた HP。</param>
public sealed record TimingResult(uint GlobalSequence, int TargetIndex, uint TargetId, uint RecipientId, bool IsBasic, uint? HpBefore, uint? HpAfter, uint? HpPacket);

/// <summary>
/// 自分のアクションの要求、ActionEffect、EffectResult を1回ずつ結び付ける。ゲームには触れず、渡された時刻だけを使う。
/// 要求と ActionEffect は要求番号、ActionEffect と EffectResult はサーバーの通し番号と対象の番号で結び付けるので、
/// 同じアクションの連続使用、複数の対象、継続効果(通し番号が 0)は混ざらない。
/// </summary>
public sealed class ActionTimingTracker(TimingClock clock, uint selfEntityId)
{
    /// <summary>要求から、詠唱時間を除いてこれだけ待っても ActionEffect が来なければ終える。</summary>
    public const double EffectTimeoutMs = 3000;

    public const double ResultTimeoutMs = 5000;

    public const double CancelTimeoutMs = 1000;

    /// <summary>全対象の適用を見たあと、使用者自身への結果や重複を待つ時間。</summary>
    public const double SettleMs = 500;

    public const double SlowFrameMs = 50;

    /// <summary>移動スキルで、要求より前の位置を残す時間。要求の前から動いていたかを調べる。</summary>
    public const double MovementBeforeMs = 500;

    /// <summary>移動スキルで、適用を見た後も、ActionEffect からこの時間までは位置を記録する。</summary>
    public const double MovementAfterMs = 2500;

    /// <summary>EffectResult の診断を残す上限。</summary>
    public const int MaximumTraces = 500;

    private sealed class Entry(TimingRequest request, int index, TimingInputOrigin input)
    {
        public TimingRequest Request { get; } = request;

        public int Index { get; } = index;

        public TimingInputOrigin Input { get; } = input;

        public List<TimelineEvent> Events { get; } = [];

        public HashSet<TimingIssue> Issues { get; } = [];

        public TimingEffect? Effect { get; set; }

        public List<TargetMeasurement> Targets { get; } = [];

        public double RequestMs { get; init; }

        public double? EffectMs { get; set; }

        public double? CancelledMs { get; set; }

        public double? SettledMs { get; set; }

        public bool CastSeen { get; set; }

        public double MaxFrameMs { get; set; }

        /// <summary>ActionEffect が届いた時点の、EffectResult の総数。</summary>
        public int ResultsBefore { get; set; }

        /// <summary>移動スキルでなければ null。</summary>
        public List<MovementPoint>? Path { get; init; }

        public double? OtherSkillMs { get; set; }
    }

    private readonly List<Entry> pending = [];
    private readonly List<ActionMeasurement> completed = [];
    private readonly List<ResultTrace> traces = [];
    private readonly Queue<(double Ms, SelfSample Sample)> recentPositions = [];
    private readonly List<double> knockbacks = [];
    private double nowMs;
    private (TimingStamp Stamp, TimingInputOrigin Origin)? current;
    private (TimingStamp Stamp, uint ActionId)? queued;
    private bool requested;
    private int nextIndex = 1;
    private double? lastFrameMs;
    private int frames;
    private double frameTotal;
    private double frameMax;

    public IReadOnlyList<ActionMeasurement> Completed => completed;

    public int PendingCount => pending.Count;

    public IReadOnlyList<ResultTrace> ResultTraces => traces;

    public TimingCounters Counters { get; private set; } = new();

    public FrameSummary Frames => new(frames, frames == 0 ? 0 : Math.Round(frameTotal / frames, 3), Math.Round(frameMax, 3));

    public void CountOffThread() => Counters = Counters with { OffThreadEvents = Counters.OffThreadEvents + 1 };

    /// <summary>UseAction の処理に入った。</summary>
    /// <param name="fromQueue">予約済みのアクションの実行。人の入力ではない。</param>
    public void BeginInput(TimingStamp stamp, bool fromQueue, bool macro)
    {
        requested = false;
        current = !fromQueue ? (stamp, macro ? TimingInputOrigin.Macro : TimingInputOrigin.Direct)
            : queued is { } q ? (q.Stamp, TimingInputOrigin.Queued)
            : null;
    }

    /// <summary>UseAction の処理から出た。予約の欄の前後を比べて、この入力がどうなったかを決める。</summary>
    /// <param name="queuedBefore">処理の前に予約されていたアクション。なければ 0。</param>
    public void EndInput(TimingStamp stamp, bool fromQueue, uint queuedBefore, uint queuedAfter)
    {
        if (fromQueue)
        {
            if (queuedAfter == 0)
            {
                queued = null;
            }
        }
        else if (!requested)
        {
            if (queuedAfter != 0 && queuedAfter != queuedBefore)
            {
                queued = (stamp, queuedAfter);
            }
            else if (queuedAfter != 0)
            {
                Counters = Counters with { RepeatedInputs = Counters.RepeatedInputs + 1 };
            }
            else
            {
                Counters = Counters with { InputsNotExecuted = Counters.InputsNotExecuted + 1 };
            }
        }

        current = null;
    }

    /// <summary>計測の対象にしない種類(アイテムなど)の要求。入力の失敗として数えないためだけに使う。</summary>
    public void IgnoreRequest() => requested = true;

    /// <summary>要求番号が進んだ、つまり実際に要求を送ったときだけ呼ぶ。</summary>
    /// <param name="stamp">要求の処理に入った時点。</param>
    public void OnRequest(TimingStamp stamp, TimingRequest request)
    {
        requested = true;
        foreach (var old in pending.Where(e => e.Effect == null && e.Request.SourceSequence == request.SourceSequence).ToList())
        {
            old.Issues.Add(TimingIssue.SequenceReused);
            Finish(old, MeasurementStatus.NoEffect);
        }

        var entry = new Entry(request, nextIndex++, current?.Origin ?? TimingInputOrigin.Unknown) { RequestMs = clock.ToMs(stamp.Ticks), Path = request.Movement == null ? null : [] };
        if (entry.Path != null)
        {
            // 要求の前の対象の位置は記録していないので、自分の位置だけを移す。
            entry.Path.AddRange(recentPositions.Select(x => new MovementPoint(x.Ms, x.Sample, request.Movement!.TargetPosition)));
            foreach (var earlier in pending.Where(e => e.Path != null))
            {
                earlier.OtherSkillMs ??= entry.RequestMs;
            }
        }

        if (current is { } input)
        {
            Add(entry, TimelineEventKind.Input, input.Stamp);
        }
        else
        {
            entry.Issues.Add(TimingIssue.InputUnknown);
        }

        Add(entry, TimelineEventKind.Request, stamp);
        pending.Add(entry);
    }

    public void OnCastCancelled(TimingStamp stamp)
    {
        // 詠唱は同時に1つだけ。ActionEffect が届いた後の呼び出しは、中断ではない。
        if (pending.LastOrDefault(e => e.Request.CastMs > 0 && e.Effect == null && e.CancelledMs == null) is { } entry)
        {
            entry.CancelledMs = clock.ToMs(stamp.Ticks);
            Add(entry, TimelineEventKind.CastCancelled, stamp);
        }
    }

    /// <summary>自分の ActionEffect。</summary>
    public void OnEffect(TimingStamp stamp, TimingEffect effect)
    {
        if (effect.SourceSequence == 0)
        {
            Counters = Counters with { EffectsWithoutRequest = Counters.EffectsWithoutRequest + 1 };
            return;
        }

        if (pending.FirstOrDefault(e => e.Effect == null && e.Request.SourceSequence == effect.SourceSequence) is not { } entry)
        {
            Counters = Counters with { UnmatchedEffects = Counters.UnmatchedEffects + 1 };
            return;
        }

        entry.Effect = effect;
        entry.EffectMs = clock.ToMs(stamp.Ticks);
        Add(entry, TimelineEventKind.EffectReceived, stamp);
        entry.Targets.AddRange(effect.Targets.Select((t, i) => new TargetMeasurement(i, t.Kind, t.BaseId, t.EffectTypes, t.Distance, MaxHp: t.MaxHp, Hp: t.Hp)));
        entry.ResultsBefore = Counters.ResultEntries;
        if (entry.CancelledMs != null)
        {
            entry.Issues.Add(TimingIssue.EffectAfterCancel);
        }

        if (effect.ActionId != entry.Request.ActionId)
        {
            entry.Issues.Add(TimingIssue.ActionIdChanged);
        }

        if (entry.Request.Distance is { } before && entry.Targets.FirstOrDefault()?.Distance is { } after && Math.Abs(before.Edge - after.Edge) >= 1)
        {
            entry.Issues.Add(TimingIssue.DistanceChanged);
        }

        if (effect.Targets.Count == 0 && entry.Path == null)
        {
            Finish(entry, MeasurementStatus.NoTarget);
        }
    }

    /// <summary>EffectResult の処理が1回呼ばれた。</summary>
    public void OnResultPacket(bool isBasic) => Counters = isBasic
        ? Counters with { ResultBasicPackets = Counters.ResultBasicPackets + 1 }
        : Counters with { ResultPackets = Counters.ResultPackets + 1 };

    /// <summary>EffectResult の1件を、対応付けの前に分類して数える。対応付けの対象なら true。</summary>
    /// <remarks>ここで外れたものは <see cref="OnResult"/> に渡さない。理由は必ず数に残る。</remarks>
    public bool ObserveResult(TimingStamp stamp, uint globalSequence, int targetIndex, uint targetId, uint recipientId, bool isBasic, bool isReplay)
    {
        var outcome = isReplay ? ResultOutcome.Replay
            : globalSequence == 0 ? ResultOutcome.NoSequence
            : IsTracking(globalSequence) ? ResultOutcome.Matched
            : ResultOutcome.NotTracked;
        Counters = outcome switch
        {
            ResultOutcome.Replay => Counters with { ResultEntries = Counters.ResultEntries + 1, ResultsFromReplay = Counters.ResultsFromReplay + 1 },
            ResultOutcome.NoSequence => Counters with { ResultEntries = Counters.ResultEntries + 1, ResultsWithoutSequence = Counters.ResultsWithoutSequence + 1 },
            ResultOutcome.Matched => Counters with { ResultEntries = Counters.ResultEntries + 1, ResultsMatched = Counters.ResultsMatched + 1 },
            _ => Counters with { ResultEntries = Counters.ResultEntries + 1, ResultsNotTracked = Counters.ResultsNotTracked + 1 },
        };

        // 無関係なキャラクターの分は、数だけを残す。
        if (traces.Count < MaximumTraces && pending.Count > 0)
        {
            ResultRecipient? recipient = pending.Any(e => e.Effect?.Targets.Any(t => t.EntityId == recipientId) == true) ? ResultRecipient.PendingTarget
                : recipientId == selfEntityId ? ResultRecipient.Self
                : null;
            if (recipient is { } known)
            {
                traces.Add(new(clock.ToMs(stamp.Ticks), isBasic, globalSequence, targetIndex, known, targetId == recipientId, outcome));
            }
        }

        return outcome == ResultOutcome.Matched;
    }

    /// <summary>この通し番号の結果を待っているか。</summary>
    public bool IsTracking(uint globalSequence) => globalSequence != 0 && Find(globalSequence) != null;

    public void OnResult(TimingStamp stamp, TimingResult result)
    {
        if (result.GlobalSequence == 0 || Find(result.GlobalSequence) is not { } entry)
        {
            return;
        }

        if (result.TargetIndex >= entry.Targets.Count || entry.Effect!.Targets[result.TargetIndex].EntityId != result.TargetId)
        {
            entry.Issues.Add(TimingIssue.TargetMismatch);
            return;
        }

        var ms = clock.ToMs(stamp.Ticks);
        var target = entry.Targets[result.TargetIndex];
        if (result.RecipientId == result.TargetId)
        {
            if (target.AppliedMs != null)
            {
                entry.Issues.Add(TimingIssue.DuplicateResult);
                return;
            }

            bool? changed = result.HpBefore == null || result.HpAfter == null ? null : result.HpBefore != result.HpAfter;
            entry.Targets[result.TargetIndex] = target with
            {
                AppliedMs = ms, IsBasic = result.IsBasic, HpChanged = changed,
                Hp = target.Hp == null ? null : target.Hp with { BeforeResult = result.HpBefore, Packet = result.HpPacket, AfterResult = result.HpAfter },
            };
            Add(entry, TimelineEventKind.EffectApplied, stamp, result.TargetIndex);
            if (changed == false)
            {
                // ActionEffect の時点から変わっていれば、別の処理が先に書いている。
                entry.Issues.Add(target.Hp?.AtEffect is { } start && start != result.HpBefore && result.HpBefore == result.HpPacket
                    ? TimingIssue.HpAlreadyApplied
                    : TimingIssue.HpUnchanged);
            }

            if (result.HpAfter != null && result.HpPacket != null && result.HpAfter != result.HpPacket)
            {
                entry.Issues.Add(TimingIssue.HpMismatch);
            }

            if (entry.Targets.All(t => t.AppliedMs != null))
            {
                entry.SettledMs = ms;
            }
        }
        else if (result.RecipientId == selfEntityId && target.SourceAppliedMs == null)
        {
            entry.Targets[result.TargetIndex] = target with { SourceAppliedMs = ms };
            Add(entry, TimelineEventKind.SourceApplied, stamp, result.TargetIndex);
        }
    }

    /// <summary>自分を動かす効果(ノックバック、引き寄せ)を受けた。</summary>
    public void OnKnockback(TimingStamp stamp) => knockbacks.Add(clock.ToMs(stamp.Ticks));

    /// <summary>フレームごとの自分の位置。<see cref="OnFrame"/> より先に呼ぶ。</summary>
    /// <param name="positionOf">キャラクターの今の位置。測定中の移動スキルの対象についてだけ呼ぶ。</param>
    public void OnPosition(SelfSample self, Func<uint, Vector3?> positionOf)
    {
        var ms = clock.ToMs(self.Stamp.Ticks);
        foreach (var entry in pending)
        {
            entry.Path?.Add(new(ms, self, positionOf(entry.Request.Movement!.TargetId)));
        }

        recentPositions.Enqueue((ms, self));
        while (recentPositions.Peek().Ms < ms - MovementBeforeMs)
        {
            recentPositions.Dequeue();
        }
    }

    /// <summary>フレームごとに呼ぶ。詠唱バーの終わりと、待ち時間の終わりを調べる。</summary>
    /// <param name="hpOf">キャラクターの今の HP。結果を待っている対象についてだけ呼ぶ。</param>
    public void OnFrame(TimingStamp stamp, bool isCasting, Func<uint, uint?>? hpOf = null)
    {
        var now = nowMs = clock.ToMs(stamp.Ticks);
        if (lastFrameMs is { } last)
        {
            var interval = now - last;
            frames++;
            frameTotal += interval;
            frameMax = Math.Max(frameMax, interval);
            foreach (var entry in pending.Where(e => e.SettledMs is not { } settled || settled > last))
            {
                entry.MaxFrameMs = Math.Max(entry.MaxFrameMs, interval);
            }
        }

        lastFrameMs = now;
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var entry = pending[i];
            for (var t = 0; hpOf != null && t < entry.Targets.Count; t++)
            {
                if (entry.Targets[t].Hp?.AtEffect is { } start && hpOf(entry.Effect!.Targets[t].EntityId) is { } hp && hp != start
                    && !entry.Events.Exists(e => e.Kind == TimelineEventKind.HpChanged && e.TargetIndex == t))
                {
                    Add(entry, TimelineEventKind.HpChanged, stamp, t);
                }
            }

            if (entry.Request.CastMs > 0 && entry.CancelledMs == null)
            {
                if (isCasting && entry == pending.Last(e => e.Request.CastMs > 0))
                {
                    entry.CastSeen = true;
                }
                else if (entry.CastSeen)
                {
                    entry.CastSeen = false;
                    Add(entry, TimelineEventKind.CastBarEnd, stamp);
                }
            }

            if (entry.Path != null && entry.EffectMs is { } receivedMs && now - receivedMs < MovementAfterMs)
            {
                continue;
            }

            if (entry.Effect?.Targets.Count == 0)
            {
                Finish(entry, MeasurementStatus.NoTarget);
            }
            else if (entry.SettledMs is { } settledMs)
            {
                if (now - settledMs >= SettleMs)
                {
                    Finish(entry, MeasurementStatus.Completed);
                }
            }
            else if (entry.EffectMs is { } effectMs)
            {
                if (now - effectMs >= ResultTimeoutMs)
                {
                    FinishIncomplete(entry);
                }
            }
            else if (entry.CancelledMs is { } cancelledMs)
            {
                if (now - cancelledMs >= CancelTimeoutMs)
                {
                    Finish(entry, MeasurementStatus.Cancelled);
                }
            }
            else if (now - entry.RequestMs >= entry.Request.CastMs + EffectTimeoutMs)
            {
                Finish(entry, MeasurementStatus.NoEffect);
            }
        }
    }

    /// <summary>計測を終える。結果のそろっていないものは、途中で終わったと記録する。</summary>
    public void Stop(TimingStamp? stamp = null)
    {
        nowMs = stamp is { } s ? clock.ToMs(s.Ticks) : nowMs;
        foreach (var entry in pending.ToList())
        {
            Finish(entry, entry.SettledMs != null ? MeasurementStatus.Completed
                : entry.Effect?.Targets.Count == 0 ? MeasurementStatus.NoTarget
                : MeasurementStatus.Interrupted);
        }
    }

    private Entry? Find(uint globalSequence) => pending.Find(e => e.Effect?.GlobalSequence == globalSequence);

    private void Add(Entry entry, TimelineEventKind kind, TimingStamp stamp, int? target = null) =>
        entry.Events.Add(new(kind, clock.ToMs(stamp.Ticks), stamp.Frame, target));

    private void FinishIncomplete(Entry entry)
    {
        entry.Issues.Add(TimingIssue.MissingResult);
        Finish(entry, entry.Targets.Any(t => t.AppliedMs != null) ? MeasurementStatus.Partial : MeasurementStatus.NoResult);
    }

    private void Finish(Entry entry, MeasurementStatus status)
    {
        if (entry.MaxFrameMs >= SlowFrameMs)
        {
            entry.Issues.Add(TimingIssue.SlowFrame);
        }

        var r = entry.Request;
        var movement = entry.Path == null ? null : MovementAnalyzer.Analyze(new(
            r.Movement!, entry.Path, entry.RequestMs, entry.EffectMs, r.Distance is { } d ? (d.SelfRadius, d.TargetRadius) : null, knockbacks, entry.OtherSkillMs));
        pending.Remove(entry);
        completed.Add(new(
            entry.Index, r.ActionId, r.ActionName, entry.Effect?.ActionId, r.Job, r.Level, r.CastMs, entry.Input, status, entry.Issues.Order().ToList(), r.Distance,
            new(r.AnimationLock, entry.Effect?.LockBefore, entry.Effect?.LockPacket, entry.Effect?.LockAfter),
            Math.Round(entry.MaxFrameMs, 3), MovementAnalyzer.WithMovement(entry.Events, movement), entry.Targets,
            entry.Effect?.GlobalSequence, entry.EffectMs is { } effectMs ? Math.Round(Math.Max(0, nowMs - effectMs), 3) : null,
            entry.Effect == null ? 0 : Counters.ResultEntries - entry.ResultsBefore, movement));
    }
}
