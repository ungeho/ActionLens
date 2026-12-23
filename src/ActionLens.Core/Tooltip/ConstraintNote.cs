// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;

namespace ActionLens.Core.Tooltip;

/// <summary>相対威力の制約が、何についてのものか。詳細表示の項目名にする。</summary>
internal enum ConstraintTopic
{
    /// <summary>継続効果や構え続ける技の回数。</summary>
    Ticks,

    /// <summary>GCD の間隔。</summary>
    GcdInterval,

    /// <summary>行動を拘束する時間の扱い。</summary>
    ActionTime,

    /// <summary>値が成り立つ条件。</summary>
    Holds,

    /// <summary>倍率に含めないもの。</summary>
    Scope,

    /// <summary>合計や二重計上の扱い。</summary>
    Counting,

    /// <summary>自身以外が攻撃すること。</summary>
    Attacker,

    /// <summary>資料別の推定値の読み方。</summary>
    Estimate,
}

/// <summary>
/// 相対威力の制約を、情報の種類に当てはめたもの。結果の読み方を変える制約は必須(短い文ならそのまま、長い文は詳しい条件とし、
/// 隠しても短い必須の注記を残す)。結果を変えない説明だけの制約は、詳しい条件か補足にする。
/// </summary>
/// <param name="HasBrief">詳しい文を隠したときに、必須の短い注記(Perf.Relative.ConstraintBrief.*)を残すか。</param>
internal readonly record struct ConstraintNote(ConstraintTopic Topic, TooltipInfoKind Kind, bool HasBrief = false)
{
    private static ConstraintNote Required(ConstraintTopic topic) => new(topic, TooltipInfoKind.Required);

    private static ConstraintNote Detailed(ConstraintTopic topic) => new(topic, TooltipInfoKind.Conditions, HasBrief: true);

    private static ConstraintNote Explanation(ConstraintTopic topic) => new(topic, TooltipInfoKind.Conditions);

    /// <summary>制約の分類。値を加えたら、ここで分類を決める(決めなければ例外になり、テストで分かる)。</summary>
    public static ConstraintNote Of(RelativeConstraint constraint) => constraint switch
    {
        // 回数が未確定、または幅があること。
        RelativeConstraint.TicksUnmeasured or RelativeConstraint.TicksPublicSource or RelativeConstraint.TickRange or RelativeConstraint.TicksUnknown => Required(ConstraintTopic.Ticks),
        RelativeConstraint.TicksAssumed => Detailed(ConstraintTopic.Ticks),

        // 時間あたりで比べているか、比べられないか。
        RelativeConstraint.GcdAssumedSame or RelativeConstraint.GcdIntervalUnknown or RelativeConstraint.GcdIntervalUnverified => Detailed(ConstraintTopic.GcdInterval),
        RelativeConstraint.PreparationNotIncluded or RelativeConstraint.CastLongerThanGcd => Detailed(ConstraintTopic.ActionTime),

        // 比べ方の行と時間の行から分かることの説明。
        RelativeConstraint.CurrentRecast or RelativeConstraint.DamageOverTimeNotActionTime or RelativeConstraint.PetDurationNotActionTime
            or RelativeConstraint.WaitNotActionTime => Explanation(ConstraintTopic.ActionTime),

        // 値が成り立つ条件。
        RelativeConstraint.ChannelInterruptible or RelativeConstraint.GroundEffect or RelativeConstraint.ShortenedByState
            or RelativeConstraint.StackDependent => Required(ConstraintTopic.Holds),
        RelativeConstraint.ChangesState or RelativeConstraint.SequencePublicSource or RelativeConstraint.DamageBonusNotShared => Detailed(ConstraintTopic.Holds),

        // 計算の範囲。
        RelativeConstraint.ConditionalIgnored or RelativeConstraint.GuaranteedCritical or RelativeConstraint.BaselineGuaranteedCritical
            or RelativeConstraint.GrantedAttackNotIncluded => Required(ConstraintTopic.Scope),
        RelativeConstraint.ResourceNotIncluded => Detailed(ConstraintTopic.Scope),
        RelativeConstraint.ChannelBlocksAbilities => Explanation(ConstraintTopic.Scope),
        RelativeConstraint.OrderedAttack or RelativeConstraint.DetonatedOnce => Detailed(ConstraintTopic.Counting),

        // 自身以外の攻撃で、補正を反映していないこと。
        RelativeConstraint.AvatarAttack or RelativeConstraint.PetModifierNotApplied or RelativeConstraint.PlacedModifierNotApplied => Detailed(ConstraintTopic.Attacker),

        // 推定値と一緒に出し入れする。推定値を隠せば、その注意も要らない。
        RelativeConstraint.PetEstimateNotAdopted or RelativeConstraint.PetEstimateUnderDarkside => new(ConstraintTopic.Estimate, TooltipInfoKind.Supplement),
        _ => throw new ArgumentOutOfRangeException(nameof(constraint), constraint, "制約の分類がありません。"),
    };
}
