// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;

namespace ActionLens.Core.Effects;

/// <summary>効果の種類。同じ色で表示するものも、ここでは区別する。</summary>
/// <remarks>種類だけを表し、量は持たない。威力・回復力の値は PotencyComponent で扱い、ここから計算には使わない。</remarks>
public enum EffectKind
{
    Damage,
    DamageOverTime,

    DamageUp,

    /// <summary>特定のアクションの威力の上昇。</summary>
    PotencyUp,
    CriticalHitUp,
    DirectHitUp,

    /// <summary>敵の被ダメージ、または被クリティカル率の上昇。</summary>
    EnemyVulnerabilityUp,

    /// <summary>詠唱、リキャスト、オートアタックの間隔の短縮。</summary>
    SpeedUp,

    Heal,
    HealOverTime,
    MpRestore,

    /// <summary>MP の消費の軽減。MP は増えないので、回復とは区別する。</summary>
    MpCostDown,
    Barrier,

    /// <summary>受ける回復量の上昇。</summary>
    HealingReceivedUp,

    /// <summary>与える回復量の上昇。</summary>
    HealingPotencyUp,
    Resurrection,

    /// <summary>弱体効果の解除。</summary>
    StatusRemoval,

    DamageTakenDown,

    /// <summary>敵の与ダメージ低下。</summary>
    EnemyDamageDown,

    /// <summary>ほとんどの攻撃を受けない。</summary>
    Invulnerability,

    /// <summary>ダメージは受けるが、ほとんどの攻撃では倒れない。</summary>
    DeathPrevention,

    /// <summary>ブロック、受け流し、回避の発動率上昇。</summary>
    AvoidanceUp,

    /// <summary>ほかの人が受けるダメージを肩代わりする、または肩代わりさせる。</summary>
    Cover,
    MaximumHpUp,
    /// <summary>ノックバックと引き寄せの無効。</summary>
    KnockbackImmunity,

    /// <summary>スタンなどの行動妨害や、弱体効果の無効化。</summary>
    StatusImmunity,

    /// <summary>詠唱の中断の防止。</summary>
    CastProtection,

    Stun,
    Sleep,
    Bind,
    Heavy,
    Slow,
    Silence,
    Paralysis,
    Petrification,
    DeepFreeze,
    Blind,
    Interrupt,

    /// <summary>ノックバックと引き寄せ。</summary>
    Knockback,

    /// <summary>敵の能力値の低下。</summary>
    AttributeDown,

    /// <summary>敵の強化効果の解除。</summary>
    EnemyBuffRemoval,

    /// <summary>攻撃、回復、防御のどれを助けるか決まらないので、色は付けない。</summary>
    MovementSpeedUp,

    /// <summary>ゲージなど、ジョブ固有のリソースの獲得。MP とは区別し、色は付けない。</summary>
    ResourceGain,

    /// <summary>対象の、自分に対する敵視の上昇。敵視の4種類は、色を付けず専用の記号で示す。</summary>
    EnmityUp,

    /// <summary>自分の敵視を減らし、その分を味方へ移す。</summary>
    EnmityTransfer,

    /// <summary>敵視の獲得量の増加。</summary>
    EnmityGenerationUp,

    /// <summary>敵視の獲得量の増加の解除。今ある敵視は減らない。</summary>
    EnmityGenerationRelease,
}

/// <summary>表示のための分類。</summary>
public enum EffectCategory
{
    /// <summary>効果が分からない、またはどの分類にも当てはまらない。</summary>
    Unknown,
    Attack,

    /// <summary>攻撃支援。</summary>
    AttackSupport,

    /// <summary>回復・維持支援。</summary>
    Recovery,

    /// <summary>防御・軽減。敵に付けるものも含む。</summary>
    Mitigation,

    /// <summary>妨害・弱体。</summary>
    Disruption,
}

/// <summary>効果を受ける側。発生位置とは別に扱う。</summary>
public enum EffectRecipient
{
    /// <summary>説明文に、相手の記載がない。</summary>
    Unspecified,
    Self,

    /// <summary>自分を含む味方、または対象の味方。</summary>
    Ally,

    /// <summary>特定の条件を満たす味方だけ(カルディアを付けた相手、ダンスパートナーなど)。</summary>
    SpecificAlly,
    Enemy,
}

public static class EffectCategories
{
    /// <summary>MP を助ける効果か。HP の回復と同じ分類なので、MP の支援だけを示したいときに使う。</summary>
    public static bool IsMpSupport(EffectKind kind) => kind is EffectKind.MpRestore or EffectKind.MpCostDown;

    /// <summary>HP を直接、または継続して回復する効果か。バリアや、回復量の上昇は含まない。</summary>
    public static bool IsHpRecovery(EffectKind kind) => kind is EffectKind.Heal or EffectKind.HealOverTime;

    /// <summary>主な範囲とは別に、小さな記号で示す付随効果の種類か。</summary>
    public static bool IsSustain(EffectKind kind) => IsHpRecovery(kind) || IsMpSupport(kind) || kind == EffectKind.Barrier;

    public static bool IsEnmity(EffectKind kind) =>
        kind is EffectKind.EnmityUp or EffectKind.EnmityTransfer or EffectKind.EnmityGenerationUp or EffectKind.EnmityGenerationRelease;

    /// <summary>行動や詠唱を妨げられない効果か。ダメージは減らない。</summary>
    public static bool IsResistance(EffectKind kind) =>
        kind is EffectKind.KnockbackImmunity or EffectKind.StatusImmunity or EffectKind.CastProtection;

    public static EffectCategory Of(EffectKind kind) => kind switch
    {
        EffectKind.Damage or EffectKind.DamageOverTime => EffectCategory.Attack,

        EffectKind.DamageUp or EffectKind.PotencyUp or EffectKind.CriticalHitUp or EffectKind.DirectHitUp
            or EffectKind.EnemyVulnerabilityUp or EffectKind.SpeedUp => EffectCategory.AttackSupport,

        EffectKind.Heal or EffectKind.HealOverTime or EffectKind.MpRestore or EffectKind.MpCostDown or EffectKind.Barrier
            or EffectKind.HealingReceivedUp or EffectKind.HealingPotencyUp or EffectKind.Resurrection
            or EffectKind.StatusRemoval => EffectCategory.Recovery,

        EffectKind.DamageTakenDown or EffectKind.EnemyDamageDown or EffectKind.Invulnerability or EffectKind.DeathPrevention
            or EffectKind.AvoidanceUp or EffectKind.Cover or EffectKind.MaximumHpUp or EffectKind.KnockbackImmunity
            or EffectKind.StatusImmunity or EffectKind.CastProtection => EffectCategory.Mitigation,

        EffectKind.Stun or EffectKind.Sleep or EffectKind.Bind or EffectKind.Heavy or EffectKind.Slow
            or EffectKind.Silence or EffectKind.Paralysis or EffectKind.Petrification or EffectKind.DeepFreeze
            or EffectKind.Blind or EffectKind.Interrupt or EffectKind.Knockback or EffectKind.AttributeDown
            or EffectKind.EnemyBuffRemoval => EffectCategory.Disruption,

        _ => EffectCategory.Unknown,
    };

    /// <summary>分類を重複なく並べる。分類できるものがあれば、不明は除く。1つもなければ不明だけを返す。</summary>
    public static IReadOnlyList<EffectCategory> Of(IEnumerable<EffectKind> kinds)
    {
        var known = kinds.Select(Of).Where(c => c != EffectCategory.Unknown).Distinct().ToList();
        return known.Count > 0 ? known : [EffectCategory.Unknown];
    }

    /// <summary>敵に及ぶ効果か。色の分類とは別で、敵の与ダメージ低下なども含む。</summary>
    public static bool AffectsEnemy(EffectKind kind) =>
        Of(kind) is EffectCategory.Attack or EffectCategory.Disruption
        || kind is EffectKind.EnemyDamageDown or EffectKind.EnemyVulnerabilityUp or EffectKind.EnmityUp;
}

/// <summary>分類ごとの色。Tooltip の図形のほか、範囲プレビューなどでも使う。</summary>
public static class EffectPalette
{
    /// <summary>0xRRGGBB。</summary>
    public static int Rgb(EffectCategory category) => category switch
    {
        EffectCategory.Attack => 0xEAB35B,
        EffectCategory.AttackSupport => 0xF08D77,
        EffectCategory.Recovery => 0x65C9F5,
        EffectCategory.Mitigation => 0x7995F5,
        EffectCategory.Disruption => 0xD19BEC,
        _ => 0xA3A3A3,
    };

    /// <summary>RGBA(0〜1)。</summary>
    public static Vector4 Color(EffectCategory category, float alpha = 1f)
    {
        var rgb = Rgb(category);
        return new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
    }
}

/// <summary>説明文での効果の位置づけ。</summary>
public enum EffectTier
{
    /// <summary>本文に書かれた効果。</summary>
    Main,

    /// <summary>「Additional Effect:」などで書かれた効果。</summary>
    Additional,
}

/// <summary>効果がいつ出るか。<see cref="DetectedEffect.IsConditional"/> とは別で、範囲への割り当てや色には使わない。</summary>
public enum EffectTrigger
{
    /// <summary>使ったとき。条件が見つからない場合と、調べていない種類(<see cref="EffectCategories.IsSustain"/> 以外)も含む。</summary>
    OnUse,

    /// <summary>コンボが成立したとき。</summary>
    Combo,

    /// <summary>効果時間の終了時など、後で。その前に、ほかの条件で出ることもある。</summary>
    Delayed,

    /// <summary>被弾、特定のアクションの使用、特定の状態など、条件を満たしたとき。</summary>
    Conditional,
}

/// <summary>説明文から見つけた効果1つ。どの範囲に及ぶかは含まない。</summary>
/// <param name="IsConditional">コンボ、確率、被弾など、使っただけでは発生しないか。</param>
/// <param name="SourceText">読み取り元の行。範囲との対応の根拠にも使う。</param>
public sealed record DetectedEffect(
    EffectKind Kind, EffectTier Tier, EffectRecipient Recipient, bool IsConditional, string SourceText,
    EffectTrigger Trigger = EffectTrigger.OnUse);
