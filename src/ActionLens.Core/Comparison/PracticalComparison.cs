// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Sustained;

namespace ActionLens.Core.Comparison;

/// <summary>直接威力の比較に加える、実戦向けの効果の種類。</summary>
public enum PracticalKind
{
    /// <summary>基準側の追加効果で、別のアクションのリキャストが短くなる。短縮分の使用回数の威力を加える。</summary>
    RecastReduction,

    /// <summary>比べる側の継続ダメージを加える。必要な発生回数も求める。</summary>
    DamageOverTime,

    /// <summary>両側の威力を上げる状態(ディヴァインマイトなど)の効果中で比べる。実戦ではほぼ常に効果中に使う組に使う。</summary>
    StateVariants,

    /// <summary>
    /// 片側が、続けて使える GCD の派生技(月影雷獣など)の状態を付与する。同じ GCD 数で比べる: 派生技を使う側は「本体 + 派生技」、
    /// もう一方は「本体 + その GCD で代わりに使える攻撃(基本コンボの平均)」。派生技の威力を単純には加えない。
    /// </summary>
    FollowUpGcd,
}

/// <summary>
/// 条件付きで加わる追加攻撃(土遁の術の効果中の幻影野槌など)。<paramref name="Series"/> は追加攻撃の系列、<paramref name="Requires"/> は前提のアクション(土遁の術)。
/// どの技で発生するかは、追加攻撃の説明文に書かれた名前で決める。回数は固定しない。
/// </summary>
public sealed record PracticalExtra(IReadOnlyList<uint> Series, uint Requires);

/// <summary>効果中で比べる状態。<paramref name="Condition"/> は説明文の条件(英語の状態名)、<paramref name="Effect"/> は表示名の ID(コンボのデータの効果)。</summary>
public sealed record PracticalState(string Condition, string Effect)
{
    /// <summary>
    /// 状態を付与するアクション(乱れ撃ちなど)。指定すると、このアクションを習得していないレベルでは前提がない(<see cref="PracticalReason.NotApplicableAtLevel"/>)とし、
    /// 習得しているのに効果中の威力が説明文になければ、従来どおり計算できない(<see cref="PracticalReason.StateNotFound"/>)とする。
    /// </summary>
    public uint? Source { get; init; }
}

/// <summary>ルールに書く、実戦向けの比較の指定。値はすべてゲームデータから読み、ここには書かない。</summary>
public sealed record PracticalSpec
{
    public required PracticalKind Kind { get; init; }

    /// <summary>
    /// リキャストが短くなるアクションの系列。説明文に書かれた名前と照合し、合わなければ計算しない。
    /// </summary>
    public IReadOnlyList<RuleStep> ReducedActions { get; init; } = [];

    /// <summary>
    /// 基準側を使える状態を付与するアクション(ハイパーチャージなど)。説明文の「単体ウェポンスキルの威力を上げる」効果を読む。
    /// </summary>
    public uint? StateActionId { get; init; }

    /// <summary>効果中で比べる状態。説明文に書かれた順(優先される順)に並べる。</summary>
    public IReadOnlyList<PracticalState> States { get; init; } = [];

    /// <summary>派生技の系列(<see cref="PracticalKind.FollowUpGcd"/>)。同じ状態で使える技は、どれか1つだけを1回数える。</summary>
    public IReadOnlyList<RuleStep> FollowUps { get; init; } = [];

    /// <summary>派生技の GCD で代わりに使える攻撃を求める、基本コンボのルールの ID。</summary>
    public string? FillerCombo { get; init; }

    /// <summary>条件付きで加わる追加攻撃。別の場合として示し、通常表示の結論には使わない。</summary>
    public IReadOnlyList<PracticalExtra> Extras { get; init; } = [];

    /// <summary>
    /// 効果中の比較(<see cref="PracticalKind.StateVariants"/>)で、効果なしの結論も条件として並べる(乱れ撃ちのように、効果なしで使うことも多い状態)。
    /// 効果中と効果なしで結論か僅差の対象数が変われば、どの表示でも結論を条件ごとの行に分ける。指定しなければ、効果中の結論だけを書く(ディヴァインマイトなど)。
    /// </summary>
    public bool CompareWithout { get; init; }
}

/// <summary>実戦向けの比較の場合分け。</summary>
public enum PracticalScenarioKind
{
    /// <summary>リキャスト短縮をすべて使用回数にでき、追加のアビリティが範囲と同じ数の敵に命中する。</summary>
    RecastFullUse,

    /// <summary>リキャスト短縮をすべて使用回数にできるが、追加のアビリティは1体だけに命中する。</summary>
    RecastSingleHit,

    /// <summary>リキャスト短縮を使わない(状態による威力の上昇だけ)。</summary>
    RecastNoUse,

    /// <summary>継続ダメージを、保証される回数(下限)まで与える。</summary>
    FullDuration,

    /// <summary>状態の効果中(<see cref="PracticalScenario.State"/>)。</summary>
    StateActive,

    /// <summary>派生技を1回使い、もう一方はその GCD で代わりの攻撃を使う。</summary>
    FollowUpUsed,

    /// <summary><see cref="FollowUpUsed"/> に、前提のアクションの効果中に発生する追加攻撃を加える(発生する側だけ)。</summary>
    FollowUpWithExtra,
}

/// <summary>実戦向けの比較を計算できない理由。</summary>
public enum PracticalReason
{
    /// <summary>説明文の短縮の記載が、ルールのアクションと合わない。</summary>
    DescriptionMismatch,

    /// <summary>短縮されるアクションを、このレベルで使えないか、威力を決められない。</summary>
    ReducedActionUnavailable,

    /// <summary>状態による威力の上昇を、説明文から読めない。</summary>
    StateBonusNotFound,

    /// <summary>継続ダメージが見つからないか、1つに決まらない。</summary>
    NoSustainedEffect,

    /// <summary>継続ダメージの発生回数が分からないか、自己バフなどで値が変わる。</summary>
    UnsupportedSustained,

    /// <summary>基準側にも継続ダメージがある。</summary>
    BaselineHasDamageOverTime,

    /// <summary>継続効果の計算を使えない(プラグインの外の集計など)。</summary>
    SustainedUnavailable,

    /// <summary>効果中の威力が、このレベルの説明文にない。</summary>
    StateNotFound,

    /// <summary>効果中の威力が、片側の説明文にしかない(通常の威力で補わない)。</summary>
    StateIncomplete,

    /// <summary>このレベルでは前提の効果がない(未習得、付与されないなど)。解析の失敗ではなく、直接威力の比較がそのまま結果。</summary>
    NotApplicableAtLevel,

    /// <summary>派生技の状態を付与するのに、使える派生技がないか、威力・GCD を決められない。</summary>
    FollowUpUnavailable,

    /// <summary>代わりに使える攻撃(基本コンボ)を計算できない。</summary>
    FillerUnavailable,

    /// <summary>対象数によって代わりの攻撃が変わり、1次式の結論と対象数ごとの結論が食い違う。</summary>
    FillerChangesConclusion,

    /// <summary>条件付きの追加攻撃を習得しているのに、威力か発生する技を説明文から決められない。</summary>
    ExtraUnresolved,
}

/// <summary>場合分け1つの結果。<see cref="Trend"/> は比べる側から見た向き(直接威力の比較と同じ)。</summary>
public sealed record PracticalScenario(PracticalScenarioKind Kind, TargetCountTrend Trend)
{
    /// <summary>効果中の比較なら、その状態。</summary>
    public PracticalState? State { get; init; }

    /// <summary>効果中の比較なら、両側の威力(説明文の値)。</summary>
    public (int Baseline, int Candidate)? Potencies { get; init; }

    /// <summary>僅差の対象数(<see cref="NearTie"/>)。ルールで指定したときだけ値がある。同威力の対象数は含めない。</summary>
    public IReadOnlyList<int>? NearTieTargets { get; init; }

    /// <summary>同じ結論(同威力になる対象数と、上回る対象数)か。</summary>
    public bool SameConclusion(PracticalScenario other) =>
        Trend.EqualAt == other.Trend.EqualAt && Trend.Higher == other.Trend.Higher && Trend.EqualEverywhere == other.Trend.EqualEverywhere;
}

/// <summary>短縮されるアクション1つ。</summary>
/// <param name="ReductionSeconds">基準側1回あたりの短縮秒数(説明文)。</param>
/// <param name="Recast100ms">短縮されるアクションのリキャスト(シートの値)。</param>
/// <param name="PerUse">短縮されるアクション1回の威力(対象数 N の1次式)。</param>
public sealed record ReducedAction(uint ActionId, int ReductionSeconds, int Recast100ms, int Potency, decimal? RemainingRatio, bool HitsMultipleTargets, LinearTotal PerUse)
{
    /// <summary>基準側1回あたりに増える使用回数(短縮秒数 ÷ リキャスト)。</summary>
    public decimal UsesPerBaseline => ReductionSeconds * 10m / Recast100ms;
}

/// <summary>リキャスト短縮の計算の内訳。</summary>
/// <param name="StateBonus">状態による単体ウェポンスキルの威力の上昇。基準側・比べる側のうち、単体のウェポンスキルの側だけに加える。</param>
/// <param name="BonusOnBaseline">基準側に <paramref name="StateBonus"/> を加えたか。</param>
/// <param name="BonusOnCandidate">比べる側に <paramref name="StateBonus"/> を加えたか。</param>
public sealed record RecastReductionDetail(
    uint? StateActionId, int StateBonus, bool BonusOnBaseline, bool BonusOnCandidate, IReadOnlyList<ReducedAction> Reduced,
    LinearTotal DirectBaseline, LinearTotal DirectCandidate)
{
    /// <summary>
    /// 活用率 <paramref name="utilization"/>(0〜1)で短縮分を使った場合の判定。<paramref name="abilitiesHitAll"/> が false なら、追加のアビリティは1体だけに命中する。
    /// </summary>
    public TargetCountTrend TrendAt(decimal utilization, bool abilitiesHitAll = true)
    {
        var gain = Reduced.Aggregate(new LinearTotal(0, 0), (sum, r) =>
        {
            var perUse = abilitiesHitAll ? r.PerUse : new LinearTotal(r.PerUse.First, 0);
            return new(sum.Intercept + (utilization * r.UsesPerBaseline * perUse.Intercept), sum.Slope + (utilization * r.UsesPerBaseline * perUse.Slope));
        });
        var baseline = new LinearTotal(DirectBaseline.Intercept + (BonusOnBaseline ? StateBonus : 0) + gain.Intercept, DirectBaseline.Slope + gain.Slope);
        var candidate = new LinearTotal(DirectCandidate.Intercept + (BonusOnCandidate ? StateBonus : 0), DirectCandidate.Slope);
        return new(baseline, candidate);
    }
}

/// <summary>対象数ごとの、比べる側が上回るのに必要な継続ダメージの回数。</summary>
/// <param name="Ticks">必要な最小の回数。直接威力だけで上回れば 0。</param>
/// <param name="EqualTicks">ちょうど同じ威力になる回数。なければ null。</param>
/// <param name="WithinGuaranteed">保証される回数(下限)以内か。</param>
public sealed record TickRequirement(int Targets, int Ticks, int? EqualTicks, bool WithinGuaranteed);

/// <summary>継続ダメージの計算の内訳。</summary>
/// <param name="PerTick">1回あたりの威力(対象1体)。</param>
/// <param name="Ticks">発生回数と、その根拠(<see cref="ValueBasis"/>)。</param>
/// <param name="Requirements">対象数 1〜<see cref="ComparisonEngine.MaximumTargets"/> の必要回数。</param>
/// <param name="DirectOnlyFrom">継続ダメージなしで上回る最小の対象数(探索の上限なし)。上回らなければ null。</param>
public sealed record DamageOverTimeDetail(
    uint ActionId, int PerTick, Sourced<TickCount> Ticks, Sourced<decimal>? IntervalSeconds, Sourced<int>? DurationSeconds,
    IReadOnlyList<TickRequirement> Requirements, int? DirectOnlyFrom)
{
    /// <summary>
    /// 継続時間 ÷ 間隔で見積もった回数(推定)。<see cref="Ticks"/> が実測でなく、見積もりと違うときだけ値がある(土遁の術の 資料7回 と 推定6回 など)。
    /// このときは少ないほうの回数(<see cref="GuaranteedTicks"/>)で結論を出し、多いほうの結論(<see cref="UpperFirstHigher"/>)も示す。
    /// </summary>
    public int? EstimatedTicks { get; init; }

    /// <summary>結論に使う回数。<see cref="EstimatedTicks"/> があれば、それと <see cref="Ticks"/> の下限の少ないほう。</summary>
    public int GuaranteedTicks => EstimatedTicks is { } e ? Math.Min(e, Ticks.Value.Minimum) : Ticks.Value.Minimum;

    /// <summary><see cref="EstimatedTicks"/> がある場合の、多いほうの回数。</summary>
    public int? UpperTicks => EstimatedTicks is { } e ? Math.Max(e, Ticks.Value.Minimum) : null;

    /// <summary><see cref="UpperTicks"/> 回の場合に、比べる側が上回り始める対象数。</summary>
    public int? UpperFirstHigher { get; init; }

    /// <summary>対象数 <paramref name="targets"/> での必要回数。表にない対象数では null。</summary>
    public TickRequirement? At(int targets) => Requirements.FirstOrDefault(r => r.Targets == targets);
}

/// <summary>条件付きの追加攻撃1つ。</summary>
/// <param name="Triggers">追加攻撃を発生させる技のうち、比較に関係するもの(説明文に名前がある技)。</param>
/// <param name="OnBaseline">基準側の技で発生するか。</param>
/// <param name="OnCandidate">比べる側の技で発生するか。</param>
public sealed record ExtraDetail(uint ActionId, uint RequiresActionId, int Potency, bool HitsMultipleTargets, bool OnBaseline, bool OnCandidate)
{
    /// <summary>代わりの攻撃(範囲コンボ)でも発生するか。</summary>
    public bool OnFiller { get; init; }

    /// <summary>
    /// 比べる側が前提のアクション(土遁の術)そのもので、効果中のほかの技で追加攻撃が発生する。発生する回数は固定しないので、結論には加えず、1回あたりの威力だけを示す。
    /// </summary>
    public bool EnabledByCandidate { get; init; }

    /// <summary>1回の使用の値(対象数 N の1次式。攻撃回数と減衰を含む)。指定がなければ、<see cref="Potency"/> を減衰なしで使う。</summary>
    public LinearTotal? Total { get; init; }

    /// <summary>1回の威力(対象数 N の1次式)。</summary>
    public LinearTotal PerUse => Total ?? (HitsMultipleTargets ? new(0, Potency) : new(Potency, 0));
}

/// <summary>派生技の比較の内訳。</summary>
/// <param name="GrantedByBaseline">派生技の状態を付与するのが基準側か。</param>
/// <param name="Alternatives">同じ状態で使える派生技(どれか1つだけを1回数える)。<paramref name="FollowUpId"/> は、そのうち威力の高いもの。</param>
/// <param name="FillerSingle">代わりの攻撃: 単体コンボの1GCDあたりの平均。1次式にはこの値を使う。</param>
/// <param name="FillerArea">代わりの攻撃: 範囲コンボの1GCDあたりの平均(対象数 N の1次式)。対象数ごとの確認に使う。</param>
public sealed record FollowUpDetail(
    bool GrantedByBaseline, uint FollowUpId, int FollowUpPotency, bool FollowUpHitsMultipleTargets, IReadOnlyList<uint> Alternatives,
    string FillerRuleId, decimal FillerSingle, LinearTotal FillerArea);

/// <summary>実戦向けの比較の結果。<see cref="Scenarios"/> の先頭が、通常表示に使う場合。</summary>
public sealed record PracticalComparison(PracticalKind Kind, IReadOnlyList<PracticalScenario> Scenarios, IReadOnlyList<PracticalReason> Reasons)
{
    public RecastReductionDetail? Reduction { get; init; }

    public DamageOverTimeDetail? DamageOverTime { get; init; }

    public FollowUpDetail? FollowUp { get; init; }

    /// <summary>条件付きの追加攻撃(習得済みのものだけ)。継続ダメージの比較では、補足として示す。</summary>
    public IReadOnlyList<ExtraDetail> Extras { get; init; } = [];

    /// <summary>通常表示に使う場合。計算できなければ null。</summary>
    public PracticalScenario? Primary => Reasons.Count == 0 ? Scenarios.FirstOrDefault() : null;

    /// <summary>
    /// 計算できなかった理由に、解析の失敗(ゲームデータの変更など)を含むか。このレベルで前提がないだけ(<see cref="PracticalReason.NotApplicableAtLevel"/>)なら false。
    /// 通常表示の「直接威力のみ」の印は、これが true のときだけ付ける。
    /// </summary>
    public bool Failed => Reasons.Any(r => r != PracticalReason.NotApplicableAtLevel);

    /// <summary>開発者表示と集計で示す活用率。</summary>
    public static IReadOnlyList<decimal> UtilizationSteps { get; } = [1m, 0.75m, 0.5m, 0.25m, 0m];
}
