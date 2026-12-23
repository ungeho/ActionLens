// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json.Serialization;

namespace ActionLens.Core.Timing;

/// <summary>単調増加時計の時刻と、その時点のゲームのフレーム番号。移動の計測など、ほかの計測でも使う。</summary>
/// <param name="Ticks"><see cref="System.Diagnostics.Stopwatch.GetTimestamp"/> の値。</param>
public readonly record struct TimingStamp(long Ticks, uint Frame);

/// <summary>計測開始からのミリ秒への換算。</summary>
public sealed class TimingClock(long origin, long frequency)
{
    public double ToMs(long ticks) => Math.Round((ticks - origin) * 1000d / frequency, 4);
}

/// <summary>1回のアクションの中で起きたこと。</summary>
public enum TimelineEventKind
{
    /// <summary>入力(UseAction の呼び出し)。先行入力なら、予約された時点。</summary>
    Input,

    /// <summary>使用要求をサーバーに送った時点。使用要求の番号が進んだときだけ記録する。</summary>
    Request,

    /// <summary>詠唱バーが終わったことを、フレームごとの確認で見つけた時点。</summary>
    CastBarEnd,

    /// <summary>ゲームが詠唱の中断を処理した時点。</summary>
    CastCancelled,

    /// <summary>ActionEffect を処理した時点。サーバーが使用を認め、結果を知らせた。効果はまだ適用されていない。</summary>
    EffectReceived,

    /// <summary>対象の HP が、ActionEffect の時点から変わったことを、フレームごとの確認で見つけた時点。原因は区別しない。</summary>
    HpChanged,

    /// <summary>対象への EffectResult を処理した時点。ゲームはこのとき、パケットの HP を書き込む。</summary>
    EffectApplied,

    /// <summary>同じアクションの、使用者自身への EffectResult を処理した時点。</summary>
    SourceApplied,

    /// <summary>自分の座標が変わり始めたことを、フレームごとの確認で見つけた時点。移動スキルだけに付ける。</summary>
    MoveStarted,

    /// <summary>移動の最後の位置に着いたことを、フレームごとの確認で見つけた時点。</summary>
    MoveCompleted,
}

/// <param name="Ms">計測開始からのミリ秒。</param>
/// <param name="TargetIndex">対象ごとの出来事なら、ActionEffect の中での番号。</param>
public sealed record TimelineEvent(TimelineEventKind Kind, double Ms, uint Frame, int? TargetIndex = null);

/// <summary>使用者と対象の位置関係。</summary>
/// <param name="Center">中心どうしの水平距離。</param>
/// <param name="Vertical">高さの差。対象が高ければ正。</param>
public sealed record DistanceSample(double Center, double Vertical, double SelfRadius, double TargetRadius)
{
    /// <summary>双方のヒットボックスを除いた水平距離。</summary>
    public double Edge => Math.Round(Math.Max(0, Center - SelfRadius - TargetRadius), 3);
}

public enum TimingInputOrigin
{
    /// <summary>入力した時点でそのまま使えた。</summary>
    Direct,

    /// <summary>先行入力で予約され、使えるようになってから実行された。</summary>
    Queued,

    Macro,

    /// <summary>入力を観測していない(地面指定の決定、ほかのプラグインからの実行など)。</summary>
    Unknown,
}

public enum MeasurementStatus
{
    /// <summary>すべての対象で適用を観測した。</summary>
    Completed,

    /// <summary>一部の対象だけ適用を観測した。</summary>
    Partial,

    /// <summary>ActionEffect は来たが、適用を1件も観測できなかった。</summary>
    NoResult,

    /// <summary>ActionEffect に対象がなかった。</summary>
    NoTarget,

    /// <summary>使用要求のあと、ActionEffect が来なかった。</summary>
    NoEffect,

    /// <summary>詠唱が中断された。</summary>
    Cancelled,

    /// <summary>結果がそろう前に計測を停止した。</summary>
    Interrupted,
}

/// <summary>測定に付ける注意。</summary>
public enum TimingIssue
{
    InputUnknown,

    /// <summary>要求と ActionEffect でアクションの ID が違う。</summary>
    ActionIdChanged,

    MissingResult,

    /// <summary>同じ対象に2回以上届いた。最初の時刻を残す。</summary>
    DuplicateResult,

    /// <summary>通し番号は一致したが、対象が違う。時刻は採用しない。</summary>
    TargetMismatch,

    EffectAfterCancel,

    /// <summary>結果が出る前に、同じ要求番号が再び使われた。</summary>
    SequenceReused,

    /// <summary>要求から適用までに、長いフレームがあった。処理の時刻がその分遅れうる。</summary>
    SlowFrame,

    /// <summary>要求から ActionEffect までに、対象との距離が1m以上変わった。</summary>
    DistanceChanged,

    /// <summary>適用の前後で HP が変わらなかった。HP を変えない効果では普通のこと。</summary>
    HpUnchanged,

    /// <summary>EffectResult の処理の前に、HP がすでにパケットの値になっていた。ActionEffect の時点の値とは違う。</summary>
    HpAlreadyApplied,

    /// <summary>EffectResult の処理の後の HP が、パケットの値と違う。</summary>
    HpMismatch,
}

public enum TimingTargetKind
{
    Unknown,
    Self,
    Player,
    Enemy,
    Other,
}

/// <summary>アニメーションロックの残り(秒)。要求から ActionEffect までの間隔を、ゲームの時計で確かめるのにも使う。</summary>
public sealed record AnimationLockSample(float AfterRequest, float? BeforeEffect = null, float? Packet = null, float? AfterEffect = null);

/// <summary>時点ごとの HP。どの処理が書き換えたかを調べるため。ほかのプレイヤーの分は残さない。</summary>
/// <param name="AtEffect">ActionEffect の処理の直前。</param>
/// <param name="AfterEffect">ActionEffect の処理の直後。</param>
/// <param name="BeforeResult">EffectResult の処理の直前。</param>
/// <param name="Packet">EffectResult のパケットに書かれた値。</param>
/// <param name="AfterResult">EffectResult の処理の直後。</param>
public sealed record HpSample(uint? AtEffect, uint? AfterEffect = null, uint? BeforeResult = null, uint? Packet = null, uint? AfterResult = null);

/// <summary>対象1体の結果。名前と個体の ID は残さない。</summary>
/// <param name="BaseId">敵の種類の ID。プレイヤーでは常に 0。</param>
/// <param name="EffectTypes">ActionEffect に入っていた効果の種類(ゲーム内部の番号)。</param>
/// <param name="IsBasic">HP だけを持つ EffectResultBasic で届いたか。</param>
/// <param name="HpChanged">適用の処理の前後で HP が変わったか。対象が見つからなければ null。</param>
/// <param name="MaxHp">敵の最大 HP。HP の減らない木人(最大 HP が 44)を見分けるため。</param>
public sealed record TargetMeasurement(
    int Index,
    TimingTargetKind Kind,
    uint BaseId,
    IReadOnlyList<int> EffectTypes,
    DistanceSample? Distance,
    double? AppliedMs = null,
    double? SourceAppliedMs = null,
    bool? IsBasic = null,
    bool? HpChanged = null,
    uint? MaxHp = null,
    HpSample? Hp = null);

/// <summary>アクション1回分の記録。</summary>
/// <param name="Distance">要求した時点の、指定した対象との距離。</param>
/// <param name="MaxFrameMs">要求から最後の適用までで、最も長かったフレーム。</param>
/// <param name="GlobalSequence">サーバーの通し番号。ACT のログや <see cref="ResultTrace"/> との照合用。</param>
/// <param name="WaitedMs">ActionEffect の後、結果を待った時間。</param>
/// <param name="ResultsWhileWaiting">待つ間に届いた EffectResult の件数。ほかのキャラクターの分も含む。</param>
/// <param name="Movement">使用者の移動。移動スキルでなければ null。</param>
public sealed record ActionMeasurement(
    int Index,
    uint ActionId,
    string? ActionName,
    uint? EffectActionId,
    uint Job,
    int Level,
    int CastMs,
    TimingInputOrigin Input,
    MeasurementStatus Status,
    IReadOnlyList<TimingIssue> Issues,
    DistanceSample? Distance,
    AnimationLockSample AnimationLock,
    double MaxFrameMs,
    IReadOnlyList<TimelineEvent> Events,
    IReadOnlyList<TargetMeasurement> Targets,
    uint? GlobalSequence = null,
    double? WaitedMs = null,
    int ResultsWhileWaiting = 0,
    MovementMeasurement? Movement = null)
{
    /// <summary>時刻か対応付けが不確かで、集計から除く理由。</summary>
    private static readonly TimingIssue[] Uncertain =
        [TimingIssue.ActionIdChanged, TimingIssue.TargetMismatch, TimingIssue.EffectAfterCancel, TimingIssue.SequenceReused, TimingIssue.SlowFrame];

    [JsonIgnore]
    public IEnumerable<TimingIssue> Exclusions => Issues.Where(Uncertain.Contains);

    [JsonIgnore]
    public bool IsReliable => Status is MeasurementStatus.Completed or MeasurementStatus.Partial && !Exclusions.Any();

    public double? TimeOf(TimelineEventKind kind) => Events.FirstOrDefault(e => e.Kind == kind)?.Ms;

    /// <summary>要求から ActionEffect まで。即時発動なら往復の通信とサーバーの処理時間で、詠唱のある技では詠唱時間も含む。</summary>
    [JsonIgnore]
    public double? RequestToEffectMs => TimeOf(TimelineEventKind.EffectReceived) - TimeOf(TimelineEventKind.Request);

    /// <summary>ActionEffect から対象への適用まで。着弾遅延。</summary>
    public double? EffectToAppliedMs(TargetMeasurement target) => target.AppliedMs - TimeOf(TimelineEventKind.EffectReceived);

    public double? RequestToAppliedMs(TargetMeasurement target) => target.AppliedMs - TimeOf(TimelineEventKind.Request);
}

/// <summary>測定1回分にならなかった出来事の数。</summary>
public sealed record TimingCounters
{
    /// <summary>入力したが、その場では実行も予約もされなかった。失敗のほか、地面指定の開始も含む。</summary>
    public int InputsNotExecuted { get; init; }

    /// <summary>すでに予約されているアクションの再入力。</summary>
    public int RepeatedInputs { get; init; }

    /// <summary>自分の入力によらない自分の ActionEffect(オートアタック、設置物の攻撃など)。</summary>
    public int EffectsWithoutRequest { get; init; }

    /// <summary>要求の記録と結び付かない ActionEffect(計測の開始前の要求、アイテムなど)。</summary>
    public int UnmatchedEffects { get; init; }

    /// <summary>想定外のスレッドで届き、記録しなかった出来事。</summary>
    public int OffThreadEvents { get; init; }

    /// <summary>EffectResult の処理が呼ばれた回数。0 なら、フックが動いていないか、何も届いていない。</summary>
    public int ResultPackets { get; init; }

    public int ResultBasicPackets { get; init; }

    /// <summary>上の2つに入っていた件数。以下の4つの合計。</summary>
    public int ResultEntries { get; init; }

    public int ResultsMatched { get; init; }

    /// <summary>通し番号が 0。継続ダメージなど、アクションによらない変化。</summary>
    public int ResultsWithoutSequence { get; init; }

    /// <summary>待っている通し番号と違う。ほかのキャラクターのアクションなど。</summary>
    public int ResultsNotTracked { get; init; }

    public int ResultsFromReplay { get; init; }
}

/// <summary>EffectResult の1件を、対応付けでどう扱ったか。</summary>
public enum ResultOutcome
{
    Matched,
    NoSequence,
    NotTracked,
    Replay,
}

public enum ResultRecipient
{
    Self,

    /// <summary>結果を待っているアクションの対象。</summary>
    PendingTarget,
}

/// <summary>結果を待つ間に、自分か待っている対象に届いた EffectResult。対応付けの前の値で、キャラクターの ID は残さない。</summary>
/// <param name="TargetMatchesRecipient">パケットに書かれた対象が、受け取った相手と同じか。</param>
public sealed record ResultTrace(
    double Ms, bool IsBasic, uint GlobalSequence, int TargetIndex, ResultRecipient Recipient, bool TargetMatchesRecipient, ResultOutcome Outcome);

/// <param name="Rva">実行ファイルの先頭からの位置。署名が別の関数に一致していないかを確かめるため。</param>
public sealed record HookState(string Name, string Rva, bool Enabled);

/// <param name="AverageMs">計測中の平均のフレーム間隔。</param>
public sealed record FrameSummary(int Count, double AverageMs, double MaxMs);

/// <summary>1回の計測の保存形式。</summary>
/// <param name="StopReason">停止した理由(manual、limit など)。</param>
/// <param name="Hooks">開始した直後のフックの状態。</param>
/// <param name="ResultTraces">対応付けの失敗を調べるための記録。上限がある。</param>
/// <param name="Countdown">カウントダウンと戦闘状態。カウントダウンがなかった計測と、この項目がなかったころの記録では null。</param>
/// <param name="TimingPlugins">入力やアニメーションロックを変えることが知られている、読み込み中のプラグイン。</param>
public sealed record TimingSession(
    int SchemaVersion,
    string GameVersion,
    string PluginVersion,
    DateTime StartedAtUtc,
    double DurationMs,
    string StopReason,
    FrameSummary Frames,
    IReadOnlyList<string> TimingPlugins,
    TimingCounters Counters,
    IReadOnlyList<ActionMeasurement> Measurements,
    IReadOnlyList<HookState>? Hooks = null,
    IReadOnlyList<ResultTrace>? ResultTraces = null,
    CountdownLog? Countdown = null)
{
    public const int CurrentSchemaVersion = 1;
}
