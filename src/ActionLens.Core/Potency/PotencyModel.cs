// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Potency;

/// <summary>効果の種類。威力と回復力は別の種類として扱い、合算しない。</summary>
public enum PotencyKind
{
    Damage,
    Heal,

    /// <summary>継続ダメージ。値は1回(tick)あたりの威力。</summary>
    DamageOverTime,

    /// <summary>継続回復。値は1回(tick)あたりの回復力。</summary>
    HealOverTime,

    /// <summary>バリア。量の表し方は <see cref="BarrierBasis"/> による。</summary>
    Barrier,
}

/// <summary>その値が有効になる条件の種類。</summary>
public enum PotencyConditionKind
{
    /// <summary>コンボ成立時。</summary>
    Combo,

    /// <summary>背面・側面からの攻撃。</summary>
    Positional,

    /// <summary>コンボ成立かつ背面・側面。</summary>
    ComboPositional,

    /// <summary>特定の効果中など、名前の付いた状態。</summary>
    State,

    /// <summary>スタック数や成功回数ごとの値。</summary>
    StackCount,

    /// <summary>状況に応じて連続的に変わる値の上限。</summary>
    ScalingMaximum,

    /// <summary>被弾や回復など、別の出来事をきっかけに発生する。</summary>
    Triggered,
}

/// <param name="Text">説明文のうち、条件を表す部分(英語)。</param>
public sealed record PotencyCondition(PotencyConditionKind Kind, string Text);

public enum BarrierBasis
{
    /// <summary>「回復力N相当」。</summary>
    EquivalentPotency,

    /// <summary>回復量に対する割合(%)。</summary>
    PercentOfHealing,

    /// <summary>最大HPに対する割合(%)。</summary>
    PercentOfMaximumHp,
}

/// <summary>1つの効果の値。説明文の1か所に対応する。</summary>
public sealed record PotencyComponent
{
    public required PotencyKind Kind { get; init; }

    /// <summary>威力・回復力。割合で表すバリアでは割合(%)。継続効果では1回あたりの値。</summary>
    public required int Value { get; init; }

    /// <summary>null なら無条件。</summary>
    public PotencyCondition? Condition { get; init; }

    /// <summary>「Additional Effect」や「Combo Bonus」による追加効果か。</summary>
    public bool IsAdditional { get; init; }

    /// <summary>1つの対象への命中回数。</summary>
    public int Hits { get; init; } = 1;

    /// <summary>
    /// 値が多段攻撃の合計であることを、個別の例外(<see cref="HitTotalSet"/>)で決めた場合の攻撃回数。
    /// 合計なので、<see cref="Hits"/> は 1 のままにする。
    /// </summary>
    public int? HitsInTotal { get; init; }

    /// <summary>
    /// 別のアクションの効果(乱れ撃ちなど)で攻撃回数が変わる値のとき、その効果を付与するアクション。回数は <see cref="Hits"/>、
    /// 条件は <see cref="Condition"/>(状態)。値はこのアクションの説明文の威力(1回分)で、<see cref="SourceLine"/> はその効果の説明文の文。
    /// </summary>
    public uint? GrantedByActionId { get; init; }

    /// <summary>追加対象への減衰。null なら、減衰の記載がない。</summary>
    public FalloffExpression? Falloff { get; init; }

    /// <summary>この値の行には減衰の記載がなく、主効果の減衰を引き継いだか。</summary>
    public bool FalloffInherited { get; init; }

    public int? DurationSeconds { get; init; }

    public BarrierBasis? BarrierBasis { get; init; }

    /// <summary>読み取り元の行。</summary>
    public required string SourceLine { get; init; }

    public bool IsPeriodic => Kind is PotencyKind.DamageOverTime or PotencyKind.HealOverTime;
}

/// <summary>説明文の各行を、どう扱ったか。</summary>
public enum LineClass
{
    /// <summary>威力・回復力・バリアとして読み取った。</summary>
    Component,

    /// <summary>後に続く値の見出し(Additional Effect: Regen など)。</summary>
    Header,

    Duration,

    /// <summary>使用条件、コンボ条件。</summary>
    Requirement,

    /// <summary>リソースの消費・生成、チャージ数。</summary>
    Resource,

    /// <summary>バフ・軽減率・他アクションの威力変化など。威力の値とは扱わない。</summary>
    Modifier,

    /// <summary>状態の付与や解除など、数値の性能を持たない効果。</summary>
    StatusEffect,

    /// <summary>仕様の注記。</summary>
    Note,

    /// <summary>威力に関係しない、その他の文。</summary>
    Other,

    /// <summary>威力・回復力に影響するが、解釈できない。</summary>
    Unsupported,
}

public enum UnsupportedReason
{
    /// <summary>威力に触れているが、知っている構文に当てはまらない。</summary>
    UnrecognizedPotencyText,

    /// <summary>「Potency: N」などの値があるが、何の値か分からない。</summary>
    ValueWithoutContext,

    /// <summary>スタックなどに応じて加算される。</summary>
    PerStackFormula,

    /// <summary>特定の効果中に、すべての威力へ一定値が加算される。</summary>
    AdditiveBonus,

    /// <summary>確率で威力が変わる。</summary>
    Probabilistic,

    /// <summary>複数回攻撃の値が、1回分か合計か分からない。</summary>
    AmbiguousHitCount,

    /// <summary>ペットや設置物が、説明文にない間隔で攻撃する。</summary>
    PetOrDeployable,

    /// <summary>蓄積したダメージなど、説明文だけでは決まらない量。</summary>
    AccumulatedAmount,

    /// <summary>説明文のマクロを評価できない。</summary>
    UnknownMacro,

    /// <summary>対象ごとに威力が違う(減衰がある)と書いてあるが、割合を読み取れない。均一威力とはみなさない。</summary>
    UnparsedFalloff,
}

public sealed record DescriptionLine(string Text, LineClass Class, UnsupportedReason? Reason = null);

public enum PotencyStatus
{
    /// <summary>威力・回復力の記載がない。</summary>
    NoPotency,

    /// <summary>威力に関わる行をすべて構造化できた。値が実際の挙動と一致することは意味しない。</summary>
    Parsed,

    /// <summary>構造化できた値と、解釈できない行が混在する。</summary>
    Partial,

    /// <summary>威力に関わる行があるが、1つも構造化できない。</summary>
    Unsupported,

    /// <summary>説明文がない。</summary>
    NoDescription,
}

/// <summary>あるジョブ・レベルでの、アクション1件の性能情報。</summary>
public sealed record PotencyProfile(
    uint ActionId,
    int ClassJobId,
    int Level,
    string RawDescription,
    string EvaluatedDescription,
    IReadOnlyList<PotencyComponent> Components,
    IReadOnlyList<DescriptionLine> Lines)
{
    public IEnumerable<DescriptionLine> Unsupported => Lines.Where(l => l.Class == LineClass.Unsupported);

    public PotencyStatus Status =>
        RawDescription.Length == 0 ? PotencyStatus.NoDescription
        : Unsupported.Any() ? (Components.Count > 0 ? PotencyStatus.Partial : PotencyStatus.Unsupported)
        : Components.Count > 0 ? PotencyStatus.Parsed
        : PotencyStatus.NoPotency;

    /// <summary>
    /// 無条件の直接効果。候補が1つに決まらなければ null にし、「最初の数値」で代用しない。
    /// 追加効果は、ほかに候補がない場合(アサイズの回復など)だけ対象にする。
    /// </summary>
    public PotencyComponent? FindPrimary(PotencyKind kind)
    {
        var candidates = Components.Where(c => c.Kind == kind && c.Condition == null).ToList();
        var main = candidates.Where(c => !c.IsAdditional).ToList();
        return main.Count == 1 ? main[0]
            : main.Count == 0 && candidates.Count == 1 ? candidates[0]
            : null;
    }

    public bool Has(PotencyKind kind) => Components.Any(c => c.Kind == kind);
}
