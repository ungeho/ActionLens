// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ActionLens.Core.Potency;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Healing;

public enum MainStatKind
{
    Strength,
    Dexterity,
    Intelligence,
    Mind,
}

/// <summary>計算に使う、現在のキャラクターの値。個人を特定できる情報は持たない。</summary>
/// <param name="MainStat">主能力値。装備、食事、パーティのロールボーナスなどが、ゲーム側で反映された値。</param>
/// <param name="JobModifier">主能力値のジョブ係数(ClassJob シート)。</param>
/// <param name="Speed">継続回復に効く速度。ジョブによらずスペルスピード(<see cref="SpeedRules.HealOverTime"/>)。</param>
/// <param name="WeaponDamage">主武器の基本性能。INT・MND のジョブは魔法、ほかは物理。シンク後の値。</param>
/// <param name="WeaponSynced">アイテムレベルのシンクで、武器の値を下げたか。</param>
/// <param name="WeaponSyncUncertain">アイテムレベルの制限があるコンテンツだが、働いているか判定できない。</param>
/// <param name="AttributeWeaponDamage">ゲームの能力値の表にある基本性能。照合用で、計算には使わない。</param>
/// <param name="HealingTraitPercent">回復量を上げる特性の割合。</param>
/// <param name="MaximumHp">現在の最大HP。</param>
public sealed record CharacterStats(
    int ClassJobId,
    int Level,
    MainStatKind MainStatKind,
    int MainStat,
    int JobModifier,
    int Determination,
    int CriticalHit,
    int Tenacity,
    int Speed,
    int WeaponDamage,
    bool WeaponSynced,
    bool WeaponSyncUncertain,
    int? AttributeWeaponDamage,
    int HealingTraitPercent,
    int TribeMainStatBonus,
    int? MaximumHp,
    int PartySize,
    bool HasFoodOrMedicine,
    bool IsLimitedJob)
{
    /// <summary>
    /// シミュレーションで、最大HP を意図して使わない(ロールボーナスを変えると最大HP も変わるが、換算を確かめていない)。
    /// Tooltip では常に false。
    /// </summary>
    public bool MaximumHpNotSimulated { get; init; }

    /// <summary>武器に当てはめた実効の IL の上限と、その根拠(診断用。計算は <see cref="WeaponDamage"/> を使う)。</summary>
    public ItemLevelCap? WeaponItemLevelCap { get; init; }

    /// <summary>スキルスピード。継続ダメージの相当威力だけに使う(HP換算には使わない)。プロファイルになければ null。</summary>
    public int? SkillSpeed { get; init; }

    /// <summary>このアクションに、今の能力値を使えない理由。使えれば null。<see cref="StatsApplicability.Mark"/> が決める。</summary>
    public StatsMismatch? NotApplicable { get; init; }

    /// <summary>今のコンテンツに入ったときのコンテンツファインダーの設定。読めなければ null。</summary>
    public DutyEntrySettings? DutyEntry { get; init; }
}

/// <summary>現在の能力値が、アクションと無関係な理由。</summary>
public enum StatsMismatch
{
    /// <summary>今のジョブでは使えない。</summary>
    OtherJob,

    /// <summary>今の有効レベルでは使えない。</summary>
    AboveLevel,
}

/// <summary>取りうる値の範囲。mid と rad は、最小値と最大値から求める。平均や標準偏差ではない。</summary>
public sealed record HpRange(decimal Minimum, decimal Maximum)
{
    public decimal Mid => (Minimum + Maximum) / 2;

    public decimal Rad => (Maximum - Minimum) / 2;

    public static HpRange operator +(HpRange a, HpRange b) => new(a.Minimum + b.Minimum, a.Maximum + b.Maximum);

    /// <summary>回数に幅があるときは、最小を最小の回数で、最大を最大の回数で求める。</summary>
    public HpRange Times(int minimum, int maximum) => new(Minimum * minimum, Maximum * maximum);

    /// <summary>割合を掛ける。端数の扱いは分からないので、外側に丸める。</summary>
    public HpRange Percent(int percent) =>
        new(decimal.Floor(Minimum * percent / 100), decimal.Ceiling(Maximum * percent / 100));
}

/// <summary>推定はできるが、実測で確かめていない条件。</summary>
public enum UnverifiedCondition
{
    /// <summary>このレベルの係数。</summary>
    Level,

    Job,

    /// <summary>このジョブでの、この種類の回復(継続回復など)。</summary>
    EffectKind,

    /// <summary>この継続回復に効く速度。暫定の規則(スペルスピード)で計算している。</summary>
    SpeedStat,

    /// <summary>アイテムレベルのシンク。</summary>
    ItemLevelSync,

    /// <summary>パーティのロールボーナスを含む能力値。</summary>
    RoleBonus,

    /// <summary>ロールボーナスが妖精に乗るか。乗らなければ、推定は大きめになる。</summary>
    PetRoleBonus,

    FoodOrMedicine,

    /// <summary>自身の補正が乗るか不明なので、含めていない。</summary>
    SelfModifier,

    /// <summary>回数が仮定による。</summary>
    TickCount,

    /// <summary>回復力相当のバリアに、直接回復と同じ式と乱数を当てはめた。</summary>
    BarrierModel,

    /// <summary>回復量に対する割合のバリア。割合は説明文によるが、測定していない。</summary>
    BarrierRatio,

    /// <summary>対象の最大HPが基準のバリアを、自分の最大HPで計算した。</summary>
    TargetMaximumHp,

    /// <summary>設置物固有の補正。本人の能力値と特性で、補正なしとして計算した。</summary>
    PlacedObjectModifier,
}

/// <summary>HPに換算しない理由。</summary>
public enum HpUnsupportedReason
{
    StatsUnavailable,

    /// <summary>このレベルの回復力の係数が分からない。</summary>
    LevelCoefficient,

    LimitedJob,

    /// <summary>今のジョブでは使えないアクション。今の能力値は関係がない。</summary>
    OtherJob,

    /// <summary>今の有効レベルでは使えないアクション。</summary>
    AboveLevel,

    /// <summary>速度の倍率を掛けるかどうかが分からない(測定していない技の、設置時の tick など)。</summary>
    SpeedUnknown,

    /// <summary>妖精以外のペット。能力値の計算を確かめていない。</summary>
    PetModel,

    /// <summary>誰の能力値で計算されるか分からない。</summary>
    UnknownActor,

    /// <summary>乱数の幅が分からない。</summary>
    VarianceUnknown,

    /// <summary>基準になる回復量が、別のアクションのもの。</summary>
    BarrierBase,

    /// <summary>シミュレーションでロールボーナスを変えたので、最大HP を使わない(換算が未確認)。</summary>
    MaximumHpNotSimulated,

    /// <summary>
    /// 主能力値がレベルの基準より大きく低く、主能力値の項が1未満(負を含む)になる。計算式の適用範囲の外なので、負の回復量や矛盾した範囲を出さない。
    /// 実際のキャラクターの能力値では起きない(共有や古いデータの極端な値への備え)。
    /// </summary>
    MainStatTooLow,
}

/// <summary>1つの実行主体について、能力値から求めた倍率。</summary>
/// <param name="WeaponTerm">武器の項。⌊武器 + 基準値 × ジョブ係数 ÷ 1000⌋。</param>
/// <param name="Verified">このジョブ、レベル、実行主体での実測。なければ null。</param>
public sealed record HpModel(
    EffectActor Actor,
    HealLevelModel LevelModel,
    int MainStat,
    int JobModifier,
    int WeaponTerm,
    decimal Determination,
    decimal Tenacity,
    decimal Trait,
    decimal Speed,
    decimal Critical,
    VerifiedCondition? Verified);

/// <summary>1回分の推定。換算できなければ <see cref="Normal"/> が null で、理由が入る。</summary>
/// <param name="ModifierFactor">掛けた自身の補正。</param>
/// <param name="VariancePercent">使った乱数の幅(±%)。確定した値ではない。</param>
public sealed record HpEstimate(
    [property: JsonIgnore] PotencyComponent Component,
    PartRole Role,
    int Potency,
    int Hits,
    PotencyCondition? Condition,
    TickCount? Count,
    EffectActor Actor,
    VarianceRule Variance,
    Sourced<decimal>? VariancePercent,
    decimal ModifierFactor,
    HpRange? Normal,
    HpRange? Critical,
    IReadOnlyList<UnverifiedCondition> Unverified,
    HpUnsupportedReason? Unsupported)
{
    /// <summary>掛けた速度の倍率。直接回復では 1。</summary>
    public decimal SpeedFactor { get; init; } = 1;
}

/// <summary>1つの継続回復と、それに合わせて起こる着弾の推定。</summary>
/// <param name="Immediate">合計に含めた着弾。なければ null。</param>
/// <param name="PeriodicTotal">その後の tick の合計。回数が不明なら null。</param>
/// <param name="Total">着弾、設置時、継続の合計。回数が不明なら null。</param>
public sealed record HpSustained(
    SustainedActivation Activation,
    HpEstimate? Immediate,
    HpEstimate? Initial,
    HpEstimate Periodic,
    HpRange? PeriodicTotal,
    HpRange? Total,
    IReadOnlyList<UnverifiedCondition> Unverified);

public enum MaximumHpOwner
{
    Self,
    Target,

    /// <summary>説明文に、誰の最大HPか書かれていない。</summary>
    Unspecified,
}

/// <summary>1つのバリアの推定。</summary>
/// <param name="Value">回復力、または割合(%)。</param>
/// <param name="Critical">基準の回復がクリティカルだった場合。発生するか不明なら null。</param>
/// <param name="CriticalExtra">クリティカルのときだけ加わる、別のバリア。</param>
/// <param name="HpOwner">最大HP基準のとき、誰のHPか。</param>
public sealed record HpBarrier(
    BarrierBasis Basis,
    int Value,
    PotencyCondition? Condition,
    HpRange? Normal,
    HpRange? Critical,
    HpRange? CriticalExtra,
    MaximumHpOwner? HpOwner,
    IReadOnlyList<UnverifiedCondition> Unverified,
    HpUnsupportedReason? Unsupported)
{
    /// <summary>クリティカルのときに同時に付くバリアの合計。追加のバリアがなければ null。</summary>
    /// <remarks>どちらも同じ1回の回復量が基準なので、最小どうし、最大どうしの和になる。</remarks>
    public HpRange? CriticalTotal => Critical != null && CriticalExtra != null ? Critical + CriticalExtra : null;
}

/// <summary>スタックを消費する設置型の回復(リタージー・オブ・ベル)の、発動回数ごとの合計。</summary>
/// <param name="Triggers">被弾時の回復が発動した回数。再発動までの間隔(1秒)があるので、被弾した回数とは限らない。</param>
/// <param name="RemainingStacks">終了時・再使用時に残っているスタック数。</param>
/// <param name="Potency">合計の回復力。</param>
/// <param name="Normal">すべてクリティカルでない場合の合計。換算できなければ null。</param>
public sealed record HpStackOutcome(int Triggers, int RemainingStacks, int Potency, HpRange? Normal);

/// <summary>スタックを消費する設置型の回復の推定。本人の能力値と特性による参考値で、設置物固有の補正は含めない。</summary>
/// <param name="Triggered">被弾時の回復1回分。</param>
/// <param name="PerStackNormal">終了時・再使用時の、残り1スタック分。</param>
/// <param name="Outcomes">被弾時の回復が0回から最大回数までのときの合計。</param>
/// <param name="ObservedRatioMinimum">本人の回復に対する比の実測の最小。保証する範囲ではない。</param>
public sealed record HpStacked(
    HpEstimate Triggered,
    int Stacks,
    int PotencyPerRemainingStack,
    HpRange? PerStackNormal,
    HpRange? PerStackCritical,
    IReadOnlyList<HpStackOutcome> Outcomes,
    decimal ObservedRatioMinimum,
    decimal ObservedRatioMaximum,
    IReadOnlyList<UnverifiedCondition> Unverified)
{
    public int MinimumPotency => Outcomes.Min(o => o.Potency);

    public int MaximumPotency => Outcomes.Max(o => o.Potency);
}

/// <summary>アクション1件の、HP回復量とバリア量の推定。</summary>
/// <param name="Stacked">スタックを消費する設置型の回復。被弾時の回復は <see cref="Immediates"/> ではなくこちらに入る。</param>
/// <param name="HasPrimaryDamage">無条件の攻撃(継続ダメージを含む)があるか。条件付きの回復を通常表示で省くために使う。</param>
public sealed record HealEstimate(
    CharacterStats? Stats,
    IReadOnlyList<HpModel> Models,
    IReadOnlyList<HpEstimate> Immediates,
    IReadOnlyList<HpSustained> Sustained,
    IReadOnlyList<HpBarrier> Barriers,
    bool HasPrimaryDamage,
    HpStacked? Stacked = null);

/// <summary>ゲームデータから計算の入力を決める規則。</summary>
public static partial class CharacterStatRules
{
    /// <summary>ClassJob.PrimaryStat の値を、主能力値に直す。戦闘職でなければ null。</summary>
    public static MainStatKind? MainStatOf(int primaryStat) => primaryStat switch
    {
        1 => MainStatKind.Strength,
        2 => MainStatKind.Dexterity,
        4 => MainStatKind.Intelligence,
        5 => MainStatKind.Mind,
        _ => null,
    };

    /// <summary>魔法基本性能を使うか。</summary>
    public static bool UsesMagic(MainStatKind kind) => kind is MainStatKind.Intelligence or MainStatKind.Mind;

    /// <summary>習得済みの特性のうち、回復量を上げる割合。ダメージだけの特性は含めない。段階のある特性は、最大の1つだけが働く。</summary>
    public static int HealingTraitPercent(IEnumerable<(int Level, string EnglishDescription)> traits, int level) =>
        traits.Where(t => t.Level <= level)
            .Select(t => HealingTraitRegex().Match(t.EnglishDescription))
            .Where(m => m.Success)
            .Select(m => int.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture))
            .DefaultIfEmpty(0)
            .Max();

    [GeneratedRegex(@"^Increases base action damage and HP restoration by (?<v>\d+)%")]
    private static partial Regex HealingTraitRegex();
}
