// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Text.Json.Serialization;
using ActionLens.Core.Effects;

namespace ActionLens.Core.Timing;

/// <summary>使用者が移動しうるアクション。</summary>
/// <param name="BehaviourType">Action シートの値。0 以外は、使用者が動く技に付いている(例外は、オートマトン・クイーンが動くクイーン・ローラーダッシュ)。意味は番号ごとには確かめていない。</param>
/// <param name="TargetId">指定した対象。位置を調べるためだけに使い、保存しない。</param>
/// <param name="TargetPosition">要求した時点の対象の位置。保存しない。</param>
/// <param name="Kind">説明文から分かる移動の方式。分からなければ null。</param>
/// <param name="Location">地面で指定した位置。保存しない。</param>
public sealed record MovementSkill(int BehaviourType, bool GroundTarget, uint TargetId, Vector3? TargetPosition = null,
    MovementKind? Kind = null, TimingTargetKind? TargetKind = null, Vector3? Location = null)
{
    /// <summary>説明文に移動が書かれている技のうち、ID で補うもの。シートの値がないのは、ジャンプとハイジャンプだけ。リターンとクリムゾンサイクロンには値がある。</summary>
    private static readonly uint[] DescribedOnly = [92, 16478, 24403, 25835];

    /// <summary>救出(7571)は、動くのが味方で BehaviourType も 0 なので含まれない。</summary>
    public static bool Matches(uint actionId, int behaviourType) => behaviourType != 0 || DescribedOnly.Contains(actionId);
}

/// <summary>フレームごとに読んだ、自分の位置と状態。</summary>
/// <param name="Rotation">向き(ラジアン)。0 が +Z の方向で、+X の方向へ増える。</param>
/// <param name="Forced">ゲームの「自分が経路に沿って動かされている」印。読めなければ null。プライマルレンドとオンスロートで、座標の変化と一致することを実機で確かめた。</param>
/// <param name="Knockback">ゲームの IsKnockBacking が返す値。プライマルレンドとオンスロートでは立たない。</param>
public readonly record struct SelfSample(TimingStamp Stamp, Vector3 Position, float Rotation, bool? Forced = null, bool? Knockback = null);

public enum MovementClass
{
    /// <summary>動かなかった。</summary>
    None,

    /// <summary>通常の移動では出ない速さで動いた。</summary>
    Fast,

    /// <summary>動いたが、速さでは通常の移動と区別できない。</summary>
    WalkSpeed,

    /// <summary>「経路に沿って動かされている」印が立ったまま動いた。速さによらず、通常の移動と区別できる。</summary>
    Skill,
}

/// <summary>移動の測定に付ける注意。</summary>
public enum MovementIssue
{
    /// <summary>要求の前から動いていた。開始は、速さが変わった時点。</summary>
    MovingBeforeRequest,

    /// <summary>速く動く前に、通常の移動の速さで動いていた。</summary>
    SlowBeforeStart,

    /// <summary>速い移動の後も動き続けた。完了は、速さが落ちた時点。</summary>
    MovingAfterEnd,

    /// <summary>測定中に、自分を動かす効果(ノックバック、引き寄せ)を受けた。</summary>
    KnockbackReceived,

    /// <summary>移動が終わるまでに、別の移動スキルを使った。</summary>
    AnotherSkill,

    /// <summary>対象が 0.5m 以上動いた。</summary>
    TargetMoved,

    /// <summary>対象へ向かう技なのに、対象の手前で止まった。障害物、段差などの可能性があるが、原因は判定しない。</summary>
    StoppedShort,

    /// <summary>1フレームで終わった。瞬間移動か、フレームより短い移動。</summary>
    SingleFrame,

    /// <summary>動きの前後に、長いフレームがあった。</summary>
    SlowFrame,

    /// <summary>動き終わったことを確かめる前に、記録が終わった。</summary>
    Truncated,

    /// <summary>ActionEffect が来なかった。発動に失敗した可能性がある。</summary>
    NoEffect,
}

/// <summary>ActionEffect との前後関係。</summary>
public enum MovementOrder
{
    BeforeEffect,

    /// <summary>ActionEffect を挟む2つの確認の間に動いた。どちらが先かは分からない。</summary>
    SameFrame,

    AfterEffect,
}

/// <summary>フレームごとの確認で見つけた変化。実際の時刻は、<paramref name="AfterMs"/> から <paramref name="Ms"/> までのどこか。</summary>
/// <param name="AfterMs">変化の前であることを確かめた、最後の確認。</param>
/// <param name="Ms">変化した後であることを確かめた、最初の確認。</param>
public sealed record FrameEdge(double AfterMs, double Ms, uint Frame)
{
    /// <summary>この変化の時刻の、測定誤差の幅。</summary>
    public double UncertaintyMs => Math.Round(Ms - AfterMs, 4);
}

/// <summary>ゲームの内部の印が立っていた時間。立ったまま記録が終われば、<paramref name="Off"/> は null。</summary>
public sealed record SignalSpan(FrameEdge On, FrameEdge? Off);

/// <summary>1フレーム分の軌跡。場所を残さないため、要求した時点の自分の位置からの相対位置だけを持つ。</summary>
/// <param name="Ms">要求からのミリ秒。</param>
/// <param name="Toward">対象の方向。対象がなければ、要求した時点の向き。</param>
/// <param name="Side">それに直交する方向。</param>
/// <param name="Edge">対象との、ヒットボックスを除いた水平距離。</param>
/// <param name="TargetToward">同じ向きで表した、対象の位置。</param>
public sealed record MovementFrame(
    double Ms, double Toward, double Side, double Height, double? Edge, bool? Forced, bool? Knockback, double? TargetToward = null, double? TargetSide = null);

/// <summary>ある時点の、対象との位置関係。距離は水平で、負の値も切り詰めない。</summary>
/// <param name="Center">中心どうしの距離。</param>
/// <param name="ToTargetEdge">自分の中心から、対象のヒットボックスの外縁まで。負なら、自分の中心が対象のヒットボックスの中にある。</param>
/// <param name="Gap">自分のヒットボックスの外縁から、対象の外縁まで。0 なら接していて、負なら重なっている。</param>
/// <param name="TargetToward">要求した時点の自分の位置から見た、対象の位置。向きは <see cref="MovementFrame"/> と同じ。</param>
public sealed record TargetRelation(double Center, double ToTargetEdge, double Gap, double TargetToward, double TargetSide, double TargetHeight);

/// <summary>移動の測定。すべて、このクライアントが持つ座標による。サーバーやほかのプレイヤーから見た位置ではない。</summary>
/// <param name="Distance">開始から完了までの、水平の直線距離。</param>
/// <param name="PathLength">同じ区間の、フレームごとの水平移動の合計。</param>
/// <param name="PeakSpeed">1フレームでの最大の速さ(m/s)。</param>
/// <param name="AngleToTarget">移動方向と、要求した時点の対象の方向との角度。0 が対象へ、180 が反対。</param>
/// <param name="AngleToFacing">移動方向と、要求した時点の自分の向きとの角度。</param>
/// <param name="FinalEdge">完了した時点の、対象との距離。</param>
/// <param name="TargetMoved">要求から完了までに、対象が動いた距離。</param>
/// <param name="AverageFrameMs">要求から完了までの平均のフレーム間隔。</param>
/// <param name="ForcedSpans">「経路に沿って動かされている」印の時間。読めなければ null。</param>
/// <param name="KnockbackSpans">IsKnockBacking の値が立っていた時間。</param>
/// <param name="Kind">説明文から分かる移動の方式。</param>
/// <param name="TargetKind">指定した対象の種類。対象がなければ null。</param>
/// <param name="Moved">開始した位置から 0.1m 以上離れた時点。動き始めはごく遅いので、開始とは別に持つ。</param>
/// <param name="AtStart">動く直前の、対象との位置関係。</param>
/// <param name="AtEnd">完了した時点の、対象との位置関係。停止位置。</param>
/// <param name="EndToLocation">完了した位置から、地面で指定した位置までの水平距離。</param>
public sealed record MovementMeasurement(
    int BehaviourType,
    bool GroundTarget,
    MovementClass Class,
    IReadOnlyList<MovementIssue> Issues,
    MovementOrder? Order,
    FrameEdge? Start,
    FrameEdge? End,
    double Distance,
    double PathLength,
    double HeightChange,
    double PeakSpeed,
    double? AngleToTarget,
    double? AngleToFacing,
    double? FinalEdge,
    double? TargetMoved,
    double AverageFrameMs,
    double MaxFrameMs,
    IReadOnlyList<SignalSpan>? ForcedSpans,
    IReadOnlyList<SignalSpan>? KnockbackSpans,
    IReadOnlyList<MovementFrame> Trace,
    MovementKind? Kind = null,
    TimingTargetKind? TargetKind = null,
    FrameEdge? Moved = null,
    TargetRelation? AtRequest = null,
    TargetRelation? AtStart = null,
    TargetRelation? AtEnd = null,
    double? EndToLocation = null)
{
    /// <summary>通常の移動が前後にあること。印で区別できる移動では、開始と完了を不確かにしない。</summary>
    private static readonly MovementIssue[] Walking = [MovementIssue.MovingBeforeRequest, MovementIssue.SlowBeforeStart, MovementIssue.MovingAfterEnd];

    private static readonly MovementIssue[] Uncertain =
    [
        MovementIssue.KnockbackReceived, MovementIssue.AnotherSkill, MovementIssue.SlowFrame, MovementIssue.Truncated, MovementIssue.NoEffect,
    ];

    /// <summary>移動スキルだけによる、開始と完了が分かる移動か。集計にはこれだけを使う。</summary>
    [JsonIgnore]
    public bool IsReliable => Class is MovementClass.Skill or MovementClass.Fast && Start != null && End != null && !Issues.Any(Uncertain.Contains)
        && (Class == MovementClass.Skill || !Issues.Any(Walking.Contains));

    /// <summary>動かなかったと言うために必要な、要求の後の観測時間。知られている移動スキルの完了(約1.1秒)より長い。</summary>
    private const double StationaryMs = 1300;

    /// <summary>使用は認められ、技の間ずっと動かなかった。測定の失敗ではなく、正常な結果として扱う。</summary>
    [JsonIgnore]
    public bool IsStationary => Class == MovementClass.None && Issues.All(i => i == MovementIssue.TargetMoved) && Trace.Count > 0 && Trace[^1].Ms >= StationaryMs;

    [JsonIgnore]
    public double? DurationMs => End?.Ms - Start?.Ms;
}
