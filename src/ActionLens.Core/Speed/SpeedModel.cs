// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json.Serialization;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Speed;

/// <summary>継続効果の1回の量に効く能力値。</summary>
public enum SpeedStat
{
    SkillSpeed,
    SpellSpeed,
}

/// <summary>アクションの分類(ActionCategory シートのID)。</summary>
public enum ActionKind
{
    Unknown = 0,
    Spell = 2,
    Weaponskill = 3,
    Ability = 4,
}

/// <summary>判定の状態。「効かない」と「分からない」を混ぜない。</summary>
public enum SpeedStatus
{
    /// <summary>使う速度が、実測か、食い違いのない資料で決まっている。どちらかは根拠で分かる。</summary>
    Applied,

    /// <summary>仮の規則で計算している。効く速度は確定していない(物理職の継続回復)。</summary>
    Provisional,

    /// <summary>速度が効かない。実測か資料かは根拠で分かる。</summary>
    NotAffected,

    /// <summary>補正の有無か、効く速度が未検証なので、計算を保留している。補正がないという意味ではない。</summary>
    Pending,

    /// <summary>能力値やアクションの条件で、計算の対象にならない。速度が効くかどうかとは関係がない。</summary>
    NotEvaluated,
}

/// <summary>速度の補正を適用しない理由。状態は <see cref="SpeedRules.StatusOf"/> で決まる。</summary>
public enum SpeedUnavailableReason
{
    /// <summary>着弾時の直接の効果。速度は効かない。</summary>
    Direct,

    /// <summary>現在の能力値、またはレベルごとの基準値を読めない。</summary>
    StatsUnavailable,

    /// <summary>今のジョブでは使えないアクション。今の能力値は関係がない。</summary>
    OtherJob,

    /// <summary>今の有効レベルでは使えないアクション。</summary>
    AboveLevel,

    LimitedJob,

    /// <summary>フェアリー以外のペット。能力値の計算を確かめていない。</summary>
    PetModel,

    UnknownActor,

    /// <summary>物理職のアビリティの継続ダメージ。公式の説明と公開資料が食い違い、どちらの速度が効くか決められない。</summary>
    AbilityDamage,

    /// <summary>構え続ける間の継続効果。速度が効くという測定がない。</summary>
    Channeled,

    /// <summary>この技の設置時の tick を測定していない。ほかの技の結果は当てはめない。</summary>
    PlacementTick,

    /// <summary>アクションの分類(魔法、ウェポンスキル、アビリティ)が分からない。</summary>
    UnknownKind,
}

/// <summary>1つの種類の tick に効く速度と、その根拠。決められなければ <see cref="Stat"/> が null で、理由が入る。</summary>
/// <param name="Origin">tick の種類。根拠は種類ごとに違う。</param>
/// <param name="Status">確定、暫定、補正なし、保留、計算の対象外の区別。</param>
public sealed record SpeedReference(EffectOrigin Origin, SpeedStatus Status, SpeedStat? Stat, ValueBasis? Basis, string Source, SpeedUnavailableReason? Reason);

/// <summary>確定していないときに、ありうる規則の1つ。どれが正しいかは決めない。</summary>
/// <param name="Stat">効く速度。null なら、どちらの速度も効かない。</param>
/// <param name="Speed">その能力値の、今の値。</param>
/// <param name="Multiplier">その規則が正しい場合の倍率。</param>
/// <param name="Source">この候補を支える資料。</param>
public sealed record SpeedCandidate(SpeedStat? Stat, int? Speed, decimal Multiplier, string Source);

/// <summary>判定の結果。相当威力の表示とHP換算は、どちらも <see cref="Multiplier"/> を使う。</summary>
/// <param name="Speed">使った能力値。</param>
/// <param name="Multiplier">倍率。補正を適用しなければ null。</param>
public sealed record SpeedResult(SpeedReference Reference, int? Speed, decimal? Multiplier)
{
    /// <summary>暫定・保留のときの、ありうる規則。確定していれば空。</summary>
    public IReadOnlyList<SpeedCandidate> Candidates { get; init; } = [];
}

/// <summary>同時に起こる着弾を含めた、速度補正後の合計。着弾には補正を掛けない。</summary>
/// <param name="Combined">合わせた着弾。継続だけなら null。</param>
public sealed record SpeedAdjustedTotal([property: JsonIgnore] CombinedUse? Combined, PotencyTotal Total);

/// <summary>
/// 1つの継続効果の、速度補正後の相当威力(相当回復力)。
/// 説明文の威力に倍率を掛けただけの値で、ダメージや回復量ではない。ゲーム内部の計算で行う丸めは再現せず、丸めずに持つ。
/// </summary>
/// <param name="Reference">周期の tick の根拠。</param>
/// <param name="Multiplier">周期の tick の倍率。補正を適用しなければ null。</param>
/// <param name="Speed">使った能力値。</param>
/// <param name="Placement">設置時・使用時の tick の判定。周期の tick とは別に決める。なければ null。</param>
/// <param name="Ticks">補正後の1回あたりの値。</param>
/// <param name="Totals">合計。回数が不明なら空。</param>
public sealed record SpeedAdjustedEffect(
    [property: JsonIgnore] SustainedEffect Effect,
    SpeedReference Reference,
    int? Speed,
    decimal? Multiplier,
    SpeedResult? Placement,
    TickValues? Ticks,
    IReadOnlyList<SpeedAdjustedTotal> Totals)
{
    /// <summary>同時に起こる着弾の判定。なければ null。</summary>
    public SpeedResult? Immediate { get; init; }

    /// <summary>周期の tick が暫定・保留のときの、ありうる規則。</summary>
    public IReadOnlyList<SpeedCandidate> Candidates { get; init; } = [];
}
