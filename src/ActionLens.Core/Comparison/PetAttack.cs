// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Comparison;

/// <summary>自身ではなく、別の存在が攻撃する技の種類。</summary>
public enum PetKind
{
    /// <summary>召喚獣、分身、英雄の影身。</summary>
    Pet,

    /// <summary>地面に設置するもの(アーサリースター)。</summary>
    Placed,
}

/// <summary>概算が、自身のどの状態と比べた値か。違う条件の値は、同じ条件の値として並べない。</summary>
public enum PetEstimateCondition
{
    /// <summary>資料に記載がない。</summary>
    Unstated,

    /// <summary>暗黒中の自身との比。攻撃する存在には暗黒が乗らず、自身に乗る分は概算に反映済みなので、暗黒を重ねて掛けない。</summary>
    PlayerUnderDarkside,
}

/// <summary>
/// 公開資料にある、説明文の威力に対する実際の強さの概算。確定値としては使わず、説明文の威力による倍率とは別に、推定として示す。
/// </summary>
public sealed record PetEstimate
{
    /// <summary>翻訳キー(Perf.Relative.PetSource.{id})に使う。</summary>
    public required string Id { get; init; }

    /// <summary>自身の攻撃と同じ威力の攻撃に対する比。</summary>
    public required decimal Factor { get; init; }

    /// <summary>比べた自身の状態。</summary>
    public PetEstimateCondition Condition { get; init; }

    /// <summary>資料が前提とする有効レベル。これより低いレベルには使わない(補正はレベルと装備で変わる)。</summary>
    public required int MinimumLevel { get; init; }

    /// <summary>資料の対象パッチ。</summary>
    public required string Patch { get; init; }

    /// <summary>出典と、資料が書いている内容。</summary>
    public required string Source { get; init; }
}

/// <summary>攻撃する存在。補正が自身と違うことの根拠と、現行の資料の概算を持つ。全ペット共通の補正は書けない。</summary>
public sealed record PetActor
{
    public required string Id { get; init; }

    public required int Job { get; init; }

    public required PetKind Kind { get; init; }

    /// <summary>現行の仕様に使える概算。値が違う資料は、平均せずに並べる。古い版の値は書かず、<see cref="Evidence"/> に残す。</summary>
    public IReadOnlyList<PetEstimate> Estimates { get; init; } = [];

    public required string Evidence { get; init; }
}

/// <summary>別の存在が実行する攻撃1つ。</summary>
public sealed record PetAttack
{
    /// <summary>実際に攻撃する内部の技。名前の表示と、形の照合に使う。</summary>
    public required uint Action { get; init; }

    /// <summary>説明文で威力を書いている見出し(「Akh Morn Effect:」の Akh Morn、「Simulacrum Attack Potency:」の Simulacrum Attack)。</summary>
    public required string Text { get; init; }

    /// <summary>範囲攻撃か。単体攻撃なら、対象数が増えても1体分だけを数える。</summary>
    public required bool Area { get; init; }
}

/// <summary>1回の使用で自動的に続く攻撃。<see cref="Level"/> から、次の段の前まで使う。</summary>
public sealed record PetSequenceLevel
{
    public required int Level { get; init; }

    public required IReadOnlyList<PetAttack> Attacks { get; init; }

    /// <summary>この段だけの前提。</summary>
    public IReadOnlyList<RelativeConstraint> Constraints { get; init; } = [];
}

/// <summary>自動的に続く攻撃の内容。威力と減衰は説明文から読み、ここには書かない。</summary>
public sealed record PetSequence
{
    public required IReadOnlyList<PetSequenceLevel> Levels { get; init; }

    /// <summary>攻撃の順番と回数の出典。</summary>
    public required string Evidence { get; init; }

    public PetSequenceLevel? At(int level) => Levels.LastOrDefault(l => l.Level <= level);
}

/// <param name="Estimates">このレベルで使える概算。なければ空(補正は不明)。</param>
public sealed record RelativePetInfo(string Id, PetKind Kind, IReadOnlyList<PetEstimate> Estimates, string Evidence);

/// <summary>合計に含めた攻撃1つの内訳。</summary>
/// <param name="Additional">追加対象1体の値。単体攻撃なら 0。</param>
public sealed record RelativeHit(uint ActionId, decimal Main, decimal Additional);
