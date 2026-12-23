// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json.Serialization;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Sustained;

/// <summary>値の根拠。下にあるものほど弱い。合計の根拠には、使った値のうち最も弱いものを使う。</summary>
public enum ValueBasis
{
    /// <summary>説明文に書かれている。</summary>
    Description,

    /// <summary>ゲーム内で測定した。範囲と条件は <see cref="Sourced{T}.Source"/> に書く。</summary>
    Measured,

    /// <summary>公開資料の記載。ゲーム内では確認していない。</summary>
    PublicSource,

    /// <summary>根拠となる記載も測定もなく、一般的な挙動から仮定した。</summary>
    Assumed,
}

/// <summary>根拠の付いた値。不明な値は、このレコードの代わりに null で表す。</summary>
public sealed record Sourced<T>(T Value, ValueBasis Basis, string Source);

/// <summary>tick の種別。発生のしかたと乱数の幅が違うので区別する。</summary>
public enum TickDelivery
{
    /// <summary>対象に付いた効果(通常の DoT・HoT)。</summary>
    Attached,

    /// <summary>地面に設置した範囲。</summary>
    Ground,

    /// <summary>構え続けている間だけ発生する。移動や他のアクションで終わる。</summary>
    Channeled,
}

/// <summary>効果がどう発生するか。速度の補正の規則と根拠を、この種類ごとに分けて持つ。</summary>
public enum EffectOrigin
{
    /// <summary>着弾時の直接の効果。</summary>
    Direct,

    /// <summary>使用時に対象へ付いた状態の tick。</summary>
    AttachedTick,

    /// <summary>設置と同時に、周期とは別に起こる tick。</summary>
    PlacementTick,

    /// <summary>設置した範囲の、周期の tick。</summary>
    GroundTick,

    /// <summary>範囲内にいる間付与される状態の tick。</summary>
    AreaGrantedTick,

    /// <summary>構え続けている間の tick(使用時の分を含む)。</summary>
    ChanneledTick,
}

/// <summary>継続効果が始まる条件。</summary>
public enum SustainedActivation
{
    OnUse,
    Combo,
    BarrierExpired,
    BarrierAbsorbed,
    DamageTaken,
    ExpiredOrDamageTaken,
    LowHpOrExpired,

    /// <summary>スタック数で値が変わる。値は下限。</summary>
    StackScaling,

    /// <summary>スタック数で値が変わる。値は上限。</summary>
    StackMaximum,

    /// <summary>条件があることだけが分かっている。</summary>
    Unclassified,
}

public enum SustainedTermination
{
    /// <summary>継続時間が過ぎると終わる。</summary>
    Natural,

    /// <summary>移動や他のアクションで途中終了する。合計は、最後まで続けた場合の値。</summary>
    ActionOrMovement,

    /// <summary>範囲内にいる間は付与され続ける。合計は、1回の付与の分。</summary>
    Renewed,

    /// <summary>リソースや戦闘の終了で終わり、時間が決まらない。合計を求めない。</summary>
    OpenEnded,
}

/// <summary>効果を実行する主体。能力値の計算が主体ごとに違う。</summary>
/// <remarks>
/// ペットの回復量は、装備で本体との比が変わる(docs/継続効果の検証記録.md の第16章)。
/// そのため固定の倍率は持たず、HP換算のときに主体ごとの能力値から計算する。
/// </remarks>
public enum EffectActor
{
    Player,
    Faerie,
    Seraph,
    FaerieOrSeraph,
    OtherPet,
    Unknown,
}

/// <summary>乱数の規則。幅は <see cref="VarianceRules"/> にまとめる。</summary>
public enum VarianceRule
{
    DirectDamage,
    DirectHeal,
    AttachedDamage,
    AttachedHeal,
    GroundDamage,
    GroundHeal,
    ChanneledDamage,
    ChanneledHeal,
}

public static class VarianceRules
{
    private const string Measurements = "docs/継続効果の検証記録.md 第2章。この幅と矛盾しないという結果で、幅を確定したものではない";

    /// <summary>乱数の幅(±%)。すべて仮定か資料の値。不明なら null。</summary>
    public static Sourced<decimal>? HalfWidthPercent(VarianceRule rule) => rule switch
    {
        VarianceRule.DirectHeal or VarianceRule.GroundHeal => new(3, ValueBasis.Assumed, Measurements),
        VarianceRule.AttachedHeal => new(5, ValueBasis.Assumed, Measurements),
        VarianceRule.DirectDamage => new(5, ValueBasis.PublicSource, "docs/継続効果の実機検証手順.md の B3。ゲーム内では測定していない"),
        _ => null,
    };
}

/// <summary>1回の使用で発生する回数。</summary>
/// <param name="Initial">回数のうち、設置・発動と同時に発生する分。あるかどうかが不明なら null。</param>
/// <param name="Minimum">最初の分を含む合計回数の下限。</param>
/// <param name="Maximum">最初の分を含む合計回数の上限。</param>
public sealed record TickCount(int? Initial, int Minimum, int Maximum);

public enum SelfModifierKind
{
    /// <summary>対象が受ける回復量の上昇。</summary>
    HealingReceived,

    /// <summary>使用者の回復量の上昇。</summary>
    HealingDone,

    /// <summary>使用者の与ダメージの上昇。</summary>
    DamageDealt,
}

public enum PartRole
{
    /// <summary>着弾時の直接の効果。</summary>
    Immediate,

    /// <summary>設置・発動と同時の tick。</summary>
    InitialTick,

    PeriodicTick,
}

/// <summary>同じアクションが付与する、威力・回復力への補正。</summary>
/// <param name="Percent">上昇する割合。説明文から読む。</param>
/// <param name="Immediate">着弾に乗るか。null なら不明。</param>
/// <param name="InitialTick">設置時・発動時の tick に乗るか。null なら不明。</param>
/// <param name="PeriodicTick">その後の tick に乗るか。null なら不明。</param>
public sealed record SelfModifier(
    SelfModifierKind Kind,
    int Percent,
    int? DurationSeconds,
    string SourceLine,
    Sourced<bool>? Immediate,
    Sourced<bool>? InitialTick,
    Sourced<bool>? PeriodicTick)
{
    public Sourced<bool>? AppliesTo(PartRole role) => role switch
    {
        PartRole.InitialTick => InitialTick,
        PartRole.PeriodicTick => PeriodicTick,
        _ => Immediate,
    };

    public bool Affects(PotencyKind kind) =>
        (Kind == SelfModifierKind.DamageDealt) == (kind is PotencyKind.Damage or PotencyKind.DamageOverTime);
}

/// <param name="Minimum">回数に幅があるときの下限。なければ <paramref name="Maximum"/> と同じ。</param>
/// <param name="Basis">使った値のうち、最も弱い根拠。</param>
public sealed record PotencyTotal(decimal Minimum, decimal Maximum, ValueBasis Basis);

/// <summary>1回あたりの値。</summary>
/// <param name="Initial">設置時・発動時の1回。その分がなければ使わない。</param>
/// <param name="Periodic">その後の1回。</param>
public sealed record TickValues(decimal Initial, decimal Periodic);

/// <summary>通常の使い方とは同時に起こらない、別の使い方。</summary>
/// <param name="Ticks">終える前に発生する回数。</param>
/// <param name="Finisher">最後に発生する直接の効果。</param>
public sealed record ExclusiveUse(Sourced<int> Ticks, PotencyComponent Finisher, PotencyTotal Total);

/// <summary>1つの継続効果。不明な値は null のまま残し、推測で補わない。</summary>
public sealed record SustainedEffect
{
    public required PotencyComponent Component { get; init; }

    public required TickDelivery Delivery { get; init; }

    public required SustainedActivation Activation { get; init; }

    public required SustainedTermination Termination { get; init; }

    public required Sourced<decimal>? IntervalSeconds { get; init; }

    public required Sourced<int>? DurationSeconds { get; init; }

    public required Sourced<TickCount>? Ticks { get; init; }

    public required Sourced<EffectActor> Actor { get; init; }

    public required IReadOnlyList<SelfModifier> Modifiers { get; init; }

    public required IReadOnlyList<ExclusiveUse> ExclusiveUses { get; init; }

    /// <summary>自身の補正を含めない合計。</summary>
    public required PotencyTotal? BaseTotal { get; init; }

    /// <summary>自身の補正を含めた合計。補正が乗らないか、乗るか不明なら null。</summary>
    public required PotencyTotal? ModifiedTotal { get; init; }

    /// <summary>自身の補正を含めた1回あたりの値。<see cref="ModifiedTotal"/> が null なら null。</summary>
    public required TickValues? ModifiedTicks { get; init; }

    /// <summary>表示に使う1回あたりの値。自身の補正は、乗ると分かっている場合だけ含める。</summary>
    /// <remarks>着弾への補正の有無は別に確かめる必要があるので、着弾と合わせる技では含めない。</remarks>
    public TickValues DisplayedTicks(bool hasImmediate) =>
        !hasImmediate && ModifiedTicks is { } modified ? modified : new(Component.Value, Component.Value);

    /// <summary>表示に使う、継続の分の合計。自身の補正の扱いは <see cref="DisplayedTicks"/> と同じ。回数が不明なら null。</summary>
    public PotencyTotal? DisplayedTotal(bool hasImmediate) => !hasImmediate && ModifiedTotal is { } modified ? modified : BaseTotal;
}

/// <summary>同時に起こる着弾と継続効果の合計。対象1体(1人)あたりで、自身の補正は含めない。</summary>
public sealed record CombinedUse(PotencyComponent Immediate, SustainedEffect Sustained, PotencyTotal Total);

/// <summary>
/// HP換算の入力の1単位。実行主体、補正、tick の種別、乱数の規則を、1つの倍率にまとめず別々に持つ。
/// </summary>
/// <param name="Potency">説明文の1回あたりの値。補正や換算で書き換えない。</param>
/// <param name="Count">発生する回数。不明なら null。</param>
/// <param name="Delivery">tick の種別。着弾なら null。</param>
/// <param name="Component">説明文の解析結果。診断では別に出力する。</param>
/// <param name="ScalesWithSpeed">継続効果の tick か(着弾には速度が効かない)。実際に倍率を掛けるかは、種類ごとの根拠から SpeedEvaluator が決める。</param>
public sealed record ValuePart(
    [property: JsonIgnore] PotencyComponent Component,
    PartRole Role,
    PotencyKind Kind,
    int Potency,
    PotencyCondition? Condition,
    TickCount? Count,
    TickDelivery? Delivery,
    Sourced<EffectActor> Actor,
    VarianceRule Variance,
    bool ScalesWithSpeed,
    IReadOnlyList<SelfModifier> Modifiers)
{
    /// <summary>発生のしかた。速度の補正の規則と根拠を選ぶ。</summary>
    [JsonIgnore]
    public EffectOrigin Origin { get; init; } = EffectOrigin.Direct;
}

/// <summary>アクション1件の、着弾から継続効果の終わりまで。</summary>
/// <param name="Issues">例外データの前提が、今の説明文と合わない点。合わない値は使わない。</param>
public sealed record PotencyTimeline(
    IReadOnlyList<ValuePart> Parts,
    IReadOnlyList<SustainedEffect> Sustained,
    IReadOnlyList<CombinedUse> Combined,
    IReadOnlyList<string> Issues);
