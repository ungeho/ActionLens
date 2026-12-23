// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Combos;

/// <summary>どの条件の威力を使ったか。</summary>
public enum ComboValueSource
{
    Unconditional,

    /// <summary>コンボ成立時の威力。</summary>
    Combo,

    /// <summary>特定の状態での威力。</summary>
    State,
}

/// <summary>計算に使った1手。</summary>
/// <param name="Component">使った値。<paramref name="Bonus"/> を含む。</param>
/// <param name="Positional">方向指定に成功した場合の値。方向指定がなければ null。</param>
/// <param name="State">威力を上げている状態の英語名。なければ null。</param>
/// <param name="Bonus"><paramref name="Component"/> のうち、状態による加算の分。</param>
/// <param name="Recast100ms">GCD の間隔の基礎値。GCD グループの技ではシートの値。固有のリキャストを持ち GCD も消費する技
/// (壱の蛇【強砕】など)では、シートの値は固有のリキャストなので、GCD グループの基礎の間隔(2.5秒)とみなす。</param>
/// <param name="CurrentRecastMs">特性などを反映した現在の GCD の間隔。読めない場合と、固有のリキャストを持つ技(読める値が固有のリキャストになる)では null。</param>
public sealed record ComboStepResult(
    uint ActionId,
    PotencyComponent Component,
    PotencyComponent? Positional,
    ComboValueSource Source,
    string? State,
    int Bonus,
    bool HitsMultipleTargets,
    int Recast100ms,
    int? CurrentRecastMs)
{
    /// <summary>GCD とは別の、技固有のリキャスト(シートの値)。なければ null。所要時間には使わない。</summary>
    public int? OwnRecast100ms { get; init; }
}

public sealed record ComboSegmentResult(int Count, IReadOnlyList<ComboStepResult> Steps);

/// <param name="Amount">1周の合計。説明文に量がなければ null。</param>
public sealed record ResourceGain(string Id, int? Amount);

/// <param name="ChancePercent">付与される確率。確実なら null。</param>
/// <param name="MaximumSeconds">効果中に使うと延長される場合の上限。延長の記載がなければ null。</param>
public sealed record EffectGrant(
    string Id, ComboEffectKind Kind, uint ActionId, int? DurationSeconds, int? ChancePercent, int? MaximumSeconds, bool RequiresCombo);

/// <param name="Total">1回の付与で、最後まで続いた場合の合計。決まらなければ null。</param>
public sealed record ComboDamageOverTime(uint ActionId, PotencyComponent Component, PotencyTotal? Total);

public sealed record ComboHeal(uint ActionId, PotencyComponent Component);

/// <summary>1周の手順と、そこから得られるもの。</summary>
/// <param name="GcdCount">1周の GCD 数。</param>
/// <param name="TotalMs">1周の長さ。間隔の分からない技を含めば null。</param>
/// <param name="GuaranteedCritical">必ずクリティカルヒットする技。威力には反映しない。</param>
public sealed record ComboRouteResult(
    IReadOnlyList<ComboSegmentResult> Segments,
    int GcdCount,
    int? TotalMs,
    IReadOnlyList<ResourceGain> Resources,
    IReadOnlyList<EffectGrant> Effects,
    IReadOnlyList<ComboDamageOverTime> DamageOverTime,
    IReadOnlyList<ComboHeal> Heals,
    IReadOnlyList<uint> GuaranteedCritical)
{
    public IEnumerable<ComboStepResult> Steps => Segments.SelectMany(s => Enumerable.Repeat(s.Steps, s.Count)).SelectMany(s => s);

    public bool HasPositional => Steps.Any(s => s.Positional != null);

    /// <summary>方向指定のある1周か、そうでない1周の、直接の威力の合計。丸めない。</summary>
    public decimal Total(int targets, bool positional = false) => Steps.Sum(
        s => PotencyCalculator.Total(positional ? s.Positional ?? s.Component : s.Component, targets, s.HitsMultipleTargets));
}

/// <summary>対象数ごとの合計。<see cref="Outcome"/> は、割る数を掛け合わせて丸めずに比べる。</summary>
/// <param name="SingleDivisor">単体の GCD 数、または時間(ミリ秒)。</param>
public sealed record ComboRow(int Targets, decimal SingleTotal, int SingleDivisor, decimal AreaTotal, int AreaDivisor)
{
    /// <summary>範囲から見た結果。</summary>
    public ComparisonOutcome Outcome => (AreaTotal * SingleDivisor).CompareTo(SingleTotal * AreaDivisor) switch
    {
        > 0 => ComparisonOutcome.Higher,
        0 => ComparisonOutcome.Equal,
        _ => ComparisonOutcome.Lower,
    };

    /// <summary>表示用。割り切れない場合があるので、判定には使わない。</summary>
    public decimal SingleAverage => SingleTotal / SingleDivisor;

    /// <inheritdoc cref="SingleAverage"/>
    public decimal AreaAverage => AreaTotal / AreaDivisor;
}

public sealed record ComboTable(IReadOnlyList<ComboRow> Rows)
{
    public IReadOnlyList<int> EqualTargets => Rows.Where(r => r.Outcome == ComparisonOutcome.Equal).Select(r => r.Targets).ToList();

    /// <summary>範囲が厳密に上回り始める対象数。調べた範囲で上回らなければ null。</summary>
    public int? FirstHigher => Rows.FirstOrDefault(r => r.Outcome == ComparisonOutcome.Higher)?.Targets;

    public bool SameConclusion(ComboTable other) => FirstHigher == other.FirstHigher && EqualTargets.SequenceEqual(other.EqualTargets);
}

/// <summary>単体の1つの分岐と、範囲の比較。</summary>
/// <summary>ゲージの消費技(派生アビリティを含む)。</summary>
/// <param name="FollowUpId">消費技の後に使える派生アビリティ。なければ null。</param>
public sealed record GaugeSpender(uint ActionId, int Cost, PotencyComponent Component, bool HitsMultipleTargets, uint? FollowUpId, PotencyComponent? FollowUp, bool FollowUpHitsMultipleTargets)
{
    /// <summary>1回の合計(派生アビリティを含む)。</summary>
    public decimal Total(int targets) => PotencyCalculator.Total(Component, targets, HitsMultipleTargets)
        + (FollowUp is { } f ? PotencyCalculator.Total(f, targets, FollowUpHitsMultipleTargets) : 0);
}

/// <summary>計算に含めなかった技の理由。</summary>
public enum GaugeExclusion
{
    /// <summary>固有のリキャストがあり、ゲージがあっても続けて使えない。</summary>
    OwnRecast,

    /// <summary>GCD を消費しない。</summary>
    NotGlobalCooldown,

    /// <summary>威力か消費量を、説明文から1つに決められない。</summary>
    Unresolved,

    /// <summary>派生アビリティのリキャストが GCD より長いか、GCD を消費する。</summary>
    FollowUpRecast,

    /// <summary>GCD の間隔がコンボの技と違う(1GCDあたりでは比べられない)。</summary>
    DifferentGcd,

    /// <summary>アビリティの消費技を指定したのに、GCD を消費する。</summary>
    GlobalCooldown,
}

public sealed record GaugeExcluded(uint ActionId, GaugeExclusion Reason);

/// <summary>ゲージを含めた比較を計算できない理由。</summary>
public enum GaugeReason
{
    /// <summary>単体と範囲のどちらのコンボでも、ゲージを得られない。</summary>
    NoGain,

    /// <summary>得られる量が説明文にない。</summary>
    GainUnknown,

    /// <summary>このレベルで使える消費技がない。</summary>
    NoSpender,

    /// <summary>消費技どうしの消費量が違う。</summary>
    CostsDiffer,

    /// <summary>ルールのリソースが、データにない。</summary>
    ResourceUnknown,

    /// <summary>GCD の間隔が単体と範囲で違う(時間あたりの比較が必要)。</summary>
    PaceDiffers,

    /// <summary>消費技か派生アビリティの一部を、データから解析できない。残りの技だけで比べない。</summary>
    Unresolved,
}

/// <summary>
/// 基本コンボで得るゲージを、すべて消費技で使った場合の比較。消費技は、その対象数で威力の高いほうを両側で使う。
/// 1周は「コンボ <see cref="SingleCombos"/> 回 + 消費技 <see cref="SingleSpenders"/> 回」で、消費技の GCD も数える。
/// </summary>
/// <param name="SpenderAt">対象数(1〜)ごとに使う消費技。</param>
public sealed record ComboGaugeResult(
    string Resource, IReadOnlyList<GaugeReason> Reasons, int Cost, int SingleGain, int AreaGain,
    int SingleCombos, int SingleSpenders, int AreaCombos, int AreaSpenders,
    IReadOnlyList<GaugeSpender> Spenders, IReadOnlyList<GaugeExcluded> Excluded, ComboTable? Table, IReadOnlyList<uint> SpenderAt)
{
    public bool IsDetermined => Reasons.Count == 0 && Table != null;

    /// <summary>消費技の種類。アビリティなら、1周の GCD 数に消費技を数えない。</summary>
    public GaugeSpenderKind SpenderKind { get; init; } = GaugeSpenderKind.Weaponskill;

    /// <summary>計算できなかった理由に、解析の失敗を含むか。このレベルでゲージを得ないだけ(<see cref="GaugeReason.NoGain"/>)なら false。</summary>
    public bool Failed => Reasons.Any(r => r != GaugeReason.NoGain);

    /// <summary>僅差の対象数(<see cref="NearTie"/>)。ルールで指定したときだけ値がある。優劣の判定は変えない。</summary>
    public IReadOnlyList<int>? NearTieTargets { get; init; }

    /// <summary>条件付きの追加攻撃を含めた比較(このレベルで発生するものだけ)。</summary>
    public IReadOnlyList<ComboGaugeExtra> Extras { get; init; } = [];

    /// <summary>追加攻撃を指定したのに、威力か範囲を読めなかった。追加攻撃のない比較だけが結果になる。</summary>
    public bool ExtraUnresolved { get; init; }

    public static ComboGaugeResult Fail(string resource, GaugeReason reason, IReadOnlyList<GaugeExcluded>? excluded = null) =>
        new(resource, [reason], 0, 0, 0, 0, 0, 0, 0, [], excluded ?? [], null, []);
}

/// <summary>
/// 条件付きの追加攻撃(前提のアクションの効果中に、コンボの技で発生する)を含めたゲージ込みの比較。
/// </summary>
/// <param name="SingleUses">単体コンボ1回で発生する回数。</param>
/// <param name="AreaUses">範囲コンボ1回で発生する回数。</param>
/// <param name="HitsMultipleTargets">範囲攻撃か。範囲なら、すべての敵に命中する前提。</param>
public sealed record ComboGaugeExtra(
    uint ActionId, uint RequiresActionId, PotencyComponent Component, bool HitsMultipleTargets, int SingleUses, int AreaUses, ComboTable Table)
{
    /// <inheritdoc cref="ComboGaugeResult.NearTieTargets"/>
    public IReadOnlyList<int>? NearTieTargets { get; init; }

    public decimal Total(int targets) => PotencyCalculator.Total(Component, targets, HitsMultipleTargets);
}

/// <param name="PerGcd">1GCD あたりの平均威力。</param>
/// <param name="PerTime">時間あたり。GCD の平均間隔が同じなら結論も同じなので null。</param>
/// <param name="Positional">方向指定がすべて成功した場合の、1GCD あたりの平均威力。方向指定がなければ null。</param>
/// <param name="PerTimePositional">方向指定がすべて成功した場合の、時間あたり。</param>
public sealed record ComboPair(ComboRouteResult Single, ComboTable PerGcd, ComboTable? PerTime, ComboTable? Positional, ComboTable? PerTimePositional)
{
    /// <summary>ゲージを含めた比較。ルールに指定がなければ null。</summary>
    public ComboGaugeResult? Gauge { get; init; }
}

/// <param name="TimingUnknown">GCD の間隔が違うのに、時間あたりを計算できない。</param>
public sealed record ComboResult(
    ComboRule Rule,
    int Level,
    IReadOnlyList<ReasonEntry> Reasons,
    ComboRouteResult? Area,
    IReadOnlyList<ComboPair> Pairs,
    bool TimingUnknown)
{
    public bool IsDetermined => Area != null && Pairs.Count > 0;
}
