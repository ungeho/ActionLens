// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Comparison;

/// <summary>相対威力の比べ方。時間あたりの比較、GCD の置き換え、アビリティの換算を混ぜない。</summary>
public enum RelativeTimeBasis
{
    /// <summary>基準と同じ GCD 1回ずつ(同じ行動時間)で比べる。</summary>
    SameGcd,

    /// <summary>GCD の間隔が基準と違い、両方の間隔が分かるので、同じ時間あたりに直して比べる(オートボウガンなど)。</summary>
    GcdIntervalCorrected,

    /// <summary>構え続ける技。行動を拘束する時間(継続時間)に、基準を何回使えるかで比べる(フレイムスロアー)。</summary>
    Channel,

    /// <summary>GCD を消費しないアビリティ。基準1回(1GCD)分の威力に換算する。時間あたりや GCD の置き換えの比較ではない。</summary>
    OffGcd,

    /// <summary>GCD の間隔を確定できないので、1回あたりの威力だけを比べる(時間あたりは比べない)。</summary>
    PerUseOnly,
}

/// <summary>時間の値の出どころ。</summary>
public enum RelativeTimeSource
{
    /// <summary>シートの値(Action.Recast100ms)。</summary>
    Sheet,

    /// <summary>ゲームから読んだ現在のリキャスト(両方とも読めたときだけ使う)。</summary>
    Game,

    /// <summary>
    /// 固有のリキャストを持ち GCD も消費する技(回転のこぎりなど)。GCD の間隔の列がないので、同じ GCD グループの基準と同じ間隔とみなす(推定)。
    /// </summary>
    SameGroupAssumed,

    /// <summary>時間を使わない(GCD 外のアビリティ、1回あたりの比較)。</summary>
    None,
}

/// <summary>相対威力の場合。条件で倍率が変わるなら、場合ごとに分ける。</summary>
public enum RelativeScenarioKind
{
    /// <summary>直接攻撃だけ(継続効果のない技)。</summary>
    Direct,

    /// <summary>着弾だけ。継続ダメージを数えない。</summary>
    ImpactOnly,

    /// <summary>継続ダメージを最後まで数える。継続時間は行動を拘束しないので、時間には含めない。</summary>
    FullDuration,

    /// <summary>条件付きの威力(状態、スタック数、消費量など)。条件は <see cref="RelativeScenario.Condition"/>。</summary>
    Conditional,

    /// <summary>構え続ける技を、最後まで続けた場合。回数の根拠が複数あれば、根拠ごとに分ける(<see cref="RelativeScenario.TickBasis"/>)。</summary>
    ChannelFull,

    /// <summary>1回の使用で自動的に続く攻撃を、すべて合計した場合。</summary>
    FullSequence,
}

/// <summary>結果の前提と制約。詳細表示に書く。</summary>
public enum RelativeConstraint
{
    /// <summary>固有のリキャストを持ち GCD も消費する技の GCD の間隔を、基準と同じとみなした(推定)。</summary>
    GcdAssumedSame,

    /// <summary>説明文は固有のリキャストタイマーを他のウェポンスキルにも適用すると書くが、時間は書かない。時間あたりは比べない。</summary>
    GcdIntervalUnknown,

    /// <summary>リキャストはゲームから読んだ現在の値(スキルスピードなどを含む)。</summary>
    CurrentRecast,

    /// <summary>構え続ける技の回数は、ゲーム内で実測していない(時間からの推定か公開資料の値)。</summary>
    TicksUnmeasured,

    /// <summary>継続効果の回数は公開資料の値で、ゲーム内では未検証。</summary>
    TicksPublicSource,

    /// <summary>継続効果の回数は、継続時間と間隔(説明文にない)からの仮定。</summary>
    TicksAssumed,

    /// <summary>継続効果の回数に幅があり、少ないほうで計算した。</summary>
    TickRange,

    /// <summary>継続効果の回数が分からないので、最後まで数えた場合を計算しない。</summary>
    TicksUnknown,

    /// <summary>継続ダメージの継続時間は、行動を拘束する時間として扱わない。</summary>
    DamageOverTimeNotActionTime,

    /// <summary>構え続ける技は、ほかのアクションや移動で途中で終わる。値は最後まで続けた場合。</summary>
    ChannelInterruptible,

    /// <summary>構えている間は、ほかのアビリティも使えない。その分は含めない。</summary>
    ChannelBlocksAbilities,

    /// <summary>条件付きの威力(状態など)があるが、名前を付けられないか、継続ダメージと組み合わさる。条件のない威力だけで計算した。</summary>
    ConditionalIgnored,

    /// <summary>詠唱時間が GCD の間隔より長いので、詠唱時間を行動時間とした(どちらの技もシートの値)。</summary>
    CastLongerThanGcd,

    /// <summary>必ずクリティカルヒット(やダイレクトヒット)する分を含めない。</summary>
    GuaranteedCritical,

    /// <summary>基準のコンボに、必ずクリティカルヒットする技がある。その分を含めない。</summary>
    BaselineGuaranteedCritical,

    /// <summary>地面に置く継続効果。敵が範囲の中にとどまった場合の値。</summary>
    GroundEffect,

    /// <summary>使うまでの準備(印、ステップ、エウクラシア)の時間を含めない。時間あたりは比べない。ルールで指定する。</summary>
    PreparationNotIncluded,

    /// <summary>この技が使う GCD の間隔を、2.5秒とみなせない(続きの技が2.5秒ではないなど)。時間あたりは比べない。ルールで指定する。</summary>
    GcdIntervalUnverified,

    /// <summary>アヴァターが攻撃する技。能力値の扱いが自身の攻撃と同じとみなした。ルールで指定する。</summary>
    AvatarAttack,

    /// <summary>状態によって詠唱とリキャストが短くなる。その状態でない場合の値。ルールで指定する。</summary>
    ShortenedByState,

    /// <summary>この技で属性状態が変わる。補正は変わる前の状態で掛ける(外部資料による。ゲーム内では未検証)。ルールで指定する。</summary>
    ChangesState,

    /// <summary>スタック数によって倍率が変わる。スタック数ごとの値は <see cref="RelativePotencyResult.LowerStacks"/>。</summary>
    StackDependent,

    /// <summary>使える回数(MP、アンブラルハート、ポリグロットなど)を倍率に含めない。</summary>
    ResourceNotIncluded,

    /// <summary>ペットや分身が攻撃する。能力値の計算が自身と違うが、倍率には反映していない。</summary>
    PetModifierNotApplied,

    /// <summary>設置物が攻撃する。能力値の計算が自身と同じか確認できていないので、倍率には反映していない。</summary>
    PlacedModifierNotApplied,

    /// <summary>公開資料の補正の概算を、推定として別に示した。資料や装備で変わる。</summary>
    PetEstimateNotAdopted,

    /// <summary>推定のうち、暗黒中の自身と比べたものがある。暗黒の分は反映済みで、ほかの倍率とは基準の条件が違う。</summary>
    PetEstimateUnderDarkside,

    /// <summary>この技の指示で、ペットが攻撃する。指示と攻撃は、合わせて1回。</summary>
    OrderedAttack,

    /// <summary>自動的に続く攻撃の順番と回数は公開資料の値。すべて実行されて命中した場合。</summary>
    SequencePublicSource,

    /// <summary>ペットの活動時間は、行動を拘束する時間として扱わない。</summary>
    PetDurationNotActionTime,

    /// <summary>設置してから爆発するまでの時間は、行動を拘束する時間として扱わない。ルールで指定する。</summary>
    WaitNotActionTime,

    /// <summary>1回の設置で爆発は1回。設置と起爆、2つの段階を合計しない。ルールで指定する。</summary>
    DetonatedOnce,

    /// <summary>自身のダメージ上昇(暗黒)が、攻撃する存在には乗らない(公開資料による)。ルールで指定する。</summary>
    DamageBonusNotShared,

    /// <summary>この技の効果で使えるようになる自身の攻撃(ディセスティーム)は含めない。ルールで指定する。</summary>
    GrantedAttackNotIncluded,
}

/// <summary>相対威力を計算しない理由。</summary>
public enum RelativeReason
{
    /// <summary>現在の有効レベルでは範囲攻撃ではない。表示しない。</summary>
    NotArea,

    /// <summary>基準の技の解析ができない。</summary>
    BaselineUnavailable,

    /// <summary>基準の技が GCD のウェポンスキルではない。</summary>
    BaselineNotGcd,

    /// <summary>説明文の一部を解析できない。</summary>
    Unsupported,

    /// <summary>威力減衰の記述があるが、割合を読み取れない。均一威力とはみなさない。</summary>
    UnparsedFalloff,

    /// <summary>条件のない威力が1つに決まらない。</summary>
    NoPotency,

    /// <summary>範囲の形が分からない。</summary>
    UnknownArea,

    /// <summary>構え続ける技の継続時間か回数が分からない。</summary>
    ChannelUnknown,

    /// <summary>継続効果の形が、この比較で扱えない(補正や別の使い方がある)。</summary>
    UnsupportedSustained,

    /// <summary>属性状態の補正を決めるための属性を、説明文から読めない。</summary>
    AspectUnknown,
}

/// <summary>対象数1つの値。</summary>
/// <param name="Action">比べる技の合計(使用1回分)。</param>
/// <param name="Baseline">同じ時間(または1回)分の基準の合計。</param>
public sealed record RelativeRow(int Targets, decimal Action, decimal Baseline)
{
    public decimal Ratio => Baseline == 0 ? 0 : Action / Baseline;
}

/// <summary>場合1つの、対象数ごとの値。</summary>
/// <param name="Action">比べる技の使用1回分の合計(対象数の1次式)。</param>
/// <param name="Baseline">同じ時間(または1回)分の基準の合計。基準1回の式に <see cref="RelativePotencyResult.BaselineUses"/> を掛けたもの。</param>
/// <param name="DirectMain">直接攻撃の主対象の値。直接攻撃がなければ null。</param>
/// <param name="DirectAdditional">直接攻撃の追加対象1体の値(減衰後)。</param>
/// <param name="PerTick">継続効果1回の値(数えない場合は null)。</param>
/// <param name="Ticks">数えた継続効果の回数。</param>
public sealed record RelativeScenario(
    RelativeScenarioKind Kind, LinearTotal Action, LinearTotal Baseline, decimal? DirectMain, decimal? DirectAdditional, decimal? PerTick, int? Ticks)
{
    /// <summary>対象数ごとの値。with で合計を変えたときに古い値が残らないよう、保存せずに毎回求める。</summary>
    public IReadOnlyList<RelativeRow> Rows =>
        [.. Enumerable.Range(1, ComparisonEngine.MaximumTargets).Select(n => new RelativeRow(n, Action.At(n), Baseline.At(n)))];

    /// <summary>構え続ける技で、回数の根拠。それ以外は null。</summary>
    public ValueBasis? TickBasis { get; init; }

    /// <summary>条件付きの威力なら、その条件。</summary>
    public RelativeScenarioCondition? Condition { get; init; }

    /// <summary>自動的に続く攻撃の合計なら、順番どおりの内訳。</summary>
    public IReadOnlyList<RelativeHit> Hits { get; init; } = [];

    /// <summary>
    /// 倍率が対象数によらず一定か。基準の回数が割り切れない(10秒÷2.43秒など)と倍率に端数の誤差が出るので、
    /// 倍率どうしではなく、2つの1次式の係数が比例するかで判定する。
    /// </summary>
    public bool IsConstant
    {
        get
        {
            var (left, right) = (Action.Intercept * Baseline.Slope, Action.Slope * Baseline.Intercept);
            return Math.Abs(left - right) <= 0.000000001m * Math.Max(1, Math.Max(Math.Abs(left), Math.Abs(right)));
        }
    }

    /// <summary>対象数ごとの倍率。</summary>
    public decimal RatioAt(int targets) => new RelativeRow(targets, Action.At(targets), Baseline.At(targets)).Ratio;

    /// <summary>対象が多いときに近づく倍率(追加対象1体あたりの比)。基準の傾きが 0 なら null。</summary>
    public decimal? Asymptote => Baseline.Slope == 0 ? null : Action.Slope / Baseline.Slope;
}

/// <param name="Id">翻訳キーに使う ID。</param>
/// <param name="Text">英語の説明文の条件。</param>
/// <param name="Count">条件の数(スタック数など)。なければ 0。</param>
/// <param name="ActionId">条件が示す技。なければ 0。</param>
public sealed record RelativeScenarioCondition(string Id, PotencyConditionKind Kind, string Text, int Count, uint ActionId);

/// <summary>コンボの基準。1周の合計(対象数の1次式、丸めない)と、使う技の順番。</summary>
/// <param name="Cycle">1周の合計。1GCD の平均は、これを <see cref="GcdCount"/> で割ったもの。</param>
public sealed record RelativeBaselineCombo(string ComboId, IReadOnlyList<uint> Steps, int GcdCount, LinearTotal Cycle, IReadOnlyList<ComboAssumption> Assumptions);

/// <param name="ActionId">含めない追加攻撃。</param>
/// <param name="RequiresActionId">発生に必要な効果の技。</param>
public sealed record RelativeOmission(uint ActionId, uint RequiresActionId);

/// <summary>倍率が同じになるスタック数の組。</summary>
/// <param name="Results">スタック数の多い順。</param>
public sealed record RelativeStackGroup(IReadOnlyList<RelativePotencyResult> Results)
{
    public IReadOnlyList<int> Stacks { get; } = [.. Results.Select(r => r.State!.Stacks).Order()];
}

/// <summary>技1つの相対威力。</summary>
/// <param name="BaselineUses">同じ時間に基準を使える回数(GCD 外・1回あたりの比較では 1)。</param>
/// <param name="BaselineGcdSeconds">基準の GCD の間隔(秒)。</param>
/// <param name="ActionSeconds">比べる技が行動を拘束する時間(秒)。時間で比べない場合は null。</param>
public sealed record RelativePotencyResult(
    RelativeRule Rule,
    int Level,
    uint ActionId,
    uint BaselineActionId,
    IReadOnlyList<RelativeReason> Reasons)
{
    public RelativeTimeBasis Basis { get; init; }

    public RelativeTimeSource TimeSource { get; init; }

    public decimal BaselineUses { get; init; } = 1;

    public decimal? BaselineGcdSeconds { get; init; }

    public decimal? ActionSeconds { get; init; }

    /// <summary>比べる技の固有のリキャスト(100ミリ秒単位、シートの値)。なければ null。</summary>
    public int? OwnRecast100ms { get; init; }

    public int MaxCharges { get; init; }

    public bool ConsumesGcd { get; init; }

    /// <summary>基準1回(コンボなら1GCDの平均)の合計(対象数の1次式)。</summary>
    public LinearTotal BaselinePerUse { get; init; }

    /// <summary>基準がコンボなら、その1周。このレベルで1手だけなら null(技を基準にするのと同じ)。</summary>
    public RelativeBaselineCombo? BaselineCombo { get; init; }

    /// <summary>
    /// 属性状態の中での比較なら、その補正と行動時間の内訳。<see cref="BaselinePerUse"/> と場合ごとの合計は補正を掛けた値で、
    /// 場合の内訳(DirectMain、PerTick など)は説明文の威力のまま。
    /// </summary>
    public RelativeStateInfo? State { get; init; }

    /// <summary>属性状態の中での比較なら、このレベルで取り得る、最大より少ないスタック数での結果(多い順)。この結果自身は最大スタックの値。</summary>
    public IReadOnlyList<RelativePotencyResult> LowerStacks { get; init; } = [];

    /// <summary>スタック数ごとの結果を、対象数ごとの倍率がすべて同じものどうしでまとめる(スタック数の多い順)。属性状態の比較でなければ空。</summary>
    public IReadOnlyList<RelativeStackGroup> StackGroups
    {
        get
        {
            var groups = new List<List<RelativePotencyResult>>();
            foreach (var result in State == null ? [] : LowerStacks.Prepend(this))
            {
                if (groups.FirstOrDefault(g => SameRatios(g[0], result)) is { } same)
                {
                    same.Add(result);
                }
                else
                {
                    groups.Add([result]);
                }
            }

            return [.. groups.Select(g => new RelativeStackGroup(g))];
        }
    }

    /// <summary>表示の丸めではなく、計算した値で比べる。割り算の端数の誤差だけを許す。</summary>
    private static bool SameRatios(RelativePotencyResult a, RelativePotencyResult b) =>
        a.Scenarios.Count == b.Scenarios.Count
        && a.Scenarios.Zip(b.Scenarios).All(p => p.First.Rows.Zip(p.Second.Rows).All(r => Math.Abs(r.First.Ratio - r.Second.Ratio) < 0.000000001m));

    /// <summary>別の存在が攻撃する技なら、その種類と補正の概算。倍率は説明文の威力の比で、概算は掛けていない。</summary>
    public RelativePetInfo? Pet { get; init; }

    /// <summary>この技の指示で実行される攻撃。なければ 0。</summary>
    public uint OrderedActionId { get; init; }

    /// <summary>直前に使う必要がある技のうち、このレベルで使うもの。</summary>
    public IReadOnlyList<uint> After { get; init; } = [];

    /// <summary>倍率に含めない追加攻撃のうち、このレベルで発生するもの。</summary>
    public IReadOnlyList<RelativeOmission> Omitted { get; init; } = [];

    public IReadOnlyList<RelativeScenario> Scenarios { get; init; } = [];

    public IReadOnlyList<RelativeConstraint> Constraints { get; init; } = [];

    /// <summary>継続効果の回数の根拠(数えた場合)。</summary>
    public Sourced<TickCount>? Ticks { get; init; }

    /// <summary>継続効果の間隔の根拠(数えた場合)。</summary>
    public Sourced<decimal>? TickInterval { get; init; }

    public bool Computed => Reasons.Count == 0 && Scenarios.Count > 0;
}

/// <summary>
/// 通常の範囲攻撃を 1.00 とした相対威力。値はすべて、現在の有効レベルの説明文とシートから求める。
/// 対象数の判定のための1次式の近似(コンボの平均など)は使わず、対象数ごとに合計を求めて割る。
/// </summary>
public sealed partial class RelativePotencyEngine(RelativeRuleSet rules, PotencyRepository potencies, AreaResolver areas, SustainedResolver sustained, ComboEngine combos)
{
    /// <summary>解決した基準。</summary>
    /// <param name="SheetSeconds">行動時間(シートの値)。GCD の間隔と詠唱時間の長いほう。コンボなら1GCDの平均。</param>
    /// <param name="GameSeconds">ゲームから読んだ GCD の間隔。読めない技があれば null。</param>
    /// <param name="CastBound">詠唱時間が GCD の間隔より長い技がある。ゲームのリキャストは行動時間を表さない。</param>
    public sealed record ResolvedBaseline(
        uint ActionId, LinearTotal PerGcd, RelativeBaselineCombo? Combo, decimal SheetSeconds, decimal? GameSeconds, bool CastBound, bool GuaranteedCritical);

    /// <summary>属性状態での、技1つの属性・補正・詠唱時間。</summary>
    private sealed record StateFactor(SpellAspect Aspect, decimal Factor, ActionFacts Facts, bool Halved);

    /// <summary>表示中の技の相対威力。基準の技自身と、現在のレベルで使わない技には何も返さない。</summary>
    public IReadOnlyList<RelativePotencyResult> Compare(uint displayedActionId, ComparisonContext context) =>
        [.. rules.Rules
            .Where(r => r.Jobs.Contains(context.ClassJobId))
            .SelectMany(r => r.Actions.Where(s => s.Series.Contains(displayedActionId)).Select(s => (Rule: r, Step: s)))
            .Select(x => (x.Rule, x.Step, Selected: ActionSeries.Select(potencies.Catalog, x.Step.Series, context).Action))
            .Where(x => x.Selected?.Id == displayedActionId)
            .Select(x => Evaluate(x.Rule, x.Step, x.Selected!, context))
            .OfType<RelativePotencyResult>()];

    /// <summary>ルールの技1つ(系列)を、現在のレベルで計算する。技か基準を習得していなければ null。</summary>
    public RelativePotencyResult? Evaluate(RelativeRule rule, RelativeTarget step, ComparisonContext context) =>
        ActionSeries.Select(potencies.Catalog, step.Series, context).Action is { } facts ? Evaluate(rule, step, facts, context) : null;

    /// <summary>ルールの基準を、現在のレベルで求める。習得していないか、解析できなければ null。</summary>
    public ResolvedBaseline? Baseline(RelativeRule rule, ComparisonContext context) => ResolveBaseline(rule, context).Baseline;

    /// <summary>基準を求める。習得していなければ、基準も理由も null。</summary>
    private (ResolvedBaseline? Baseline, uint ActionId, RelativeReason? Reason) ResolveBaseline(RelativeRule rule, ComparisonContext context)
    {
        if (rule.Baseline.Kind == RelativeBaselineKind.Combo)
        {
            return ResolveCombo(rule, context);
        }

        if (ActionSeries.Select(potencies.Catalog, rule.Baseline.Series, context).Action is not { } facts)
        {
            return (null, 0, null);
        }

        // 条件のない直接攻撃が1つで、範囲が分かる GCD の技。
        if (potencies.Get(facts.Id, context.ClassJobId, context.Level) is not { Status: PotencyStatus.Parsed } profile
            || profile.FindPrimary(PotencyKind.Damage) is not { } component
            || Multiple(facts, component, context) is not true)
        {
            return (null, facts.Id, RelativeReason.BaselineUnavailable);
        }

        if (!facts.RecastIsGcd || facts.Recast100ms <= 0)
        {
            return (null, facts.Id, RelativeReason.BaselineNotGcd);
        }

        return (new(
            facts.Id, LinearTotal.Of([new ResolvedStep(facts.Id, 1, component, true, facts.Recast100ms)], PotencyRounding.Exact), null,
            Math.Max(facts.Cast100ms, facts.Recast100ms) / 10m, context.CurrentRecastMs(facts.Id) is > 0 and var ms ? ms / 1000m : null,
            facts.Cast100ms > facts.Recast100ms, GuaranteesCritical(profile)), facts.Id, null);
    }

    /// <summary>
    /// 基本の範囲コンボ1周。合計は、対象数ごとの減衰と複数回攻撃を含めた正確な1次式。
    /// 逆転する対象数の判定に使う平均の表は使わない。
    /// </summary>
    private (ResolvedBaseline? Baseline, uint ActionId, RelativeReason? Reason) ResolveCombo(RelativeRule rule, ComparisonContext context)
    {
        var first = RelativeRuleSet.BaselineActions(rule.Baseline, combos.Rules)[0];
        var combo = combos.FindRule(rule.Baseline.Combo!)!;
        var (route, reasons) = combos.ResolveArea(combo, context);
        if (route == null)
        {
            return reasons.All(r => r.Reason is ComparisonReason.NotLearnedAtLevel or ComparisonReason.NotUnlocked)
                ? (null, 0, null)
                : (null, first, RelativeReason.BaselineUnavailable);
        }

        var steps = route.Steps.ToList();
        if (steps.Any(s => !s.HitsMultipleTargets))
        {
            return (null, first, RelativeReason.BaselineUnavailable);
        }

        var facts = steps.Select(s => potencies.Catalog.Find(s.ActionId)!).ToList();
        if (facts.Any(f => !f.RecastIsGcd || f.Recast100ms <= 0))
        {
            return (null, first, RelativeReason.BaselineNotGcd);
        }

        // 連続魔で詠唱しない技の詠唱時間は、行動時間にならない。
        var dualcast = combo.Assumptions.Contains(ComboAssumption.Dualcast);
        int Time(ActionFacts f) => dualcast ? f.Recast100ms : Math.Max(f.Cast100ms, f.Recast100ms);
        var cycle = LinearTotal.Of(steps.Select(s => new ResolvedStep(s.ActionId, 1, s.Component, true, s.Recast100ms)), PotencyRounding.Exact);
        var gcds = route.GcdCount;
        // コンボのルールの仮定のうち、このレベルの範囲の手順に関係するものだけを残す(単体の手順だけの仮定を書かない)。
        bool Applies(ComboAssumption a) => a switch
        {
            ComboAssumption.SteadyCycle => steps.Any(s => s.State != null || s.Bonus != 0),
            ComboAssumption.PreviousCombo => facts[0].EnglishDescription.Contains("Can only be executed while under the effect of", StringComparison.Ordinal),
            _ => true,
        };
        var current = steps.All(s => s.CurrentRecastMs is > 0) ? (decimal?)steps.Sum(s => s.CurrentRecastMs!.Value) / gcds / 1000m : null;
        return (new(
            steps[0].ActionId, cycle.Divide(gcds), gcds == 1 ? null : new(combo.Id, [.. steps.Select(s => s.ActionId)], gcds, cycle, [.. combo.Assumptions.Where(Applies)]),
            facts.Sum(Time) / 10m / gcds, current, facts.Any(f => Time(f) > f.Recast100ms),
            steps.Any(s => GuaranteesCritical(potencies.Get(s.ActionId, context.ClassJobId, context.Level)!))), steps[0].ActionId, null);
    }

    /// <summary>属性の補正を1回だけ掛け、反対属性の詠唱時間短縮を反映する。GCD の間隔は変えない。属性を読めなければ null。</summary>
    private StateFactor? ApplyState(ElementalStateLevel state, ActionFacts facts, ComparisonContext context, bool instant)
    {
        if (SpellAspects.Of(potencies.Get(facts.Id, context.ClassJobId, context.Level)!.EvaluatedDescription) is not { } aspect)
        {
            return null;
        }

        var halved = !instant && facts.Cast100ms > 0 && state.HalvedCast == aspect;
        var cast = instant ? 0 : halved ? facts.Cast100ms / 2 : facts.Cast100ms;
        return new(aspect, state.Factor(aspect), facts with { Cast100ms = cast }, halved);
    }

    /// <summary>この状態で発動できるか。説明文が別の属性状態を必要とするなら、発動できない。</summary>
    private bool Usable(ElementalState state, uint actionId, ComparisonContext context) =>
        SpellAspects.RequiredState(potencies.Get(actionId, context.ClassJobId, context.Level)!.EvaluatedDescription) is not { } required || required == state.Text;

    private RelativePotencyResult? Evaluate(RelativeRule rule, RelativeTarget target, ActionFacts facts, ComparisonContext context)
    {
        if (rule.State == null)
        {
            return EvaluateAt(rule, target, facts, context, null);
        }

        // 最大スタックの値を主にし、同じ計算を、このレベルで取り得る少ないスタック数でも行う。補正と詠唱時間短縮は、スタック数ごとの値を使う。
        var levels = rules.States.First(s => s.Id == rule.State).Available(context.Level);
        if (levels.Count == 0 || EvaluateAt(rule, target, facts, context, levels[^1]) is not { } result || !result.Computed)
        {
            return levels.Count == 0 ? null : EvaluateAt(rule, target, facts, context, levels[^1]);
        }

        result = result with { LowerStacks = [.. levels.SkipLast(1).Reverse().Select(l => EvaluateAt(rule, target, facts, context, l)!)] };
        return result.StackGroups.Count == 1
            ? result
            : result with { Constraints = [.. result.Constraints.Where(c => c != RelativeConstraint.ResourceNotIncluded), RelativeConstraint.StackDependent, .. result.Constraints.Where(c => c == RelativeConstraint.ResourceNotIncluded)] };
    }

    /// <param name="level">属性状態の補正(スタック数1つ分)。属性状態の比較でなければ null。</param>
    private RelativePotencyResult? EvaluateAt(RelativeRule rule, RelativeTarget target, ActionFacts facts, ComparisonContext context, ElementalStateLevel? level)
    {
        var (resolved, baseId, problem) = ResolveBaseline(rule, context);
        if (resolved == null && problem == null)
        {
            return null;
        }

        var element = rule.State == null ? null : rules.States.First(s => s.Id == rule.State);
        if (element != null && (baseId == facts.Id || !Usable(element, facts.Id, context) || !Usable(element, baseId, context)))
        {
            return null;
        }

        RelativePotencyResult Fail(RelativeReason reason) => new(rule, context.Level, facts.Id, baseId, [reason]) { BaselineCombo = resolved?.Combo };
        if (resolved is not { } bas)
        {
            return Fail(problem!.Value);
        }

        RelativeStateInfo? stateInfo = null;
        if (element != null && level != null)
        {
            var baseFacts = potencies.Catalog.Find(baseId)!;
            if (ApplyState(level, facts, context, target.Instant is { } i && i.Level <= context.Level) is not { } own
                || ApplyState(level, baseFacts, context, false) is not { } other)
            {
                return Fail(RelativeReason.AspectUnknown);
            }

            stateInfo = new(
                element.Id, level.Stacks, level.Trait, own.Aspect, own.Factor, own.Facts.Cast100ms / 10m, own.Halved,
                other.Aspect, other.Factor, other.Facts.Cast100ms / 10m, bas.PerGcd, element.SharedLevel <= context.Level ? element.SharedTrait : null);
            facts = own.Facts;
            bas = bas with
            {
                PerGcd = bas.PerGcd.Scale(other.Factor),
                SheetSeconds = Math.Max(other.Facts.Cast100ms, other.Facts.Recast100ms) / 10m,
                CastBound = other.Facts.Cast100ms > other.Facts.Recast100ms,
            };
        }

        var profile = potencies.Get(facts.Id, context.ClassJobId, context.Level)!;
        if (profile.Unsupported.Any(l => l.Reason == UnsupportedReason.UnparsedFalloff))
        {
            return Fail(RelativeReason.UnparsedFalloff);
        }

        // 読めない行が回復の量だけなら、直接攻撃の威力には影響しない(マクロコスモス)。
        if (profile.Status is PotencyStatus.Unsupported or PotencyStatus.NoDescription
            || (profile.Status == PotencyStatus.Partial && !profile.Unsupported.All(l => HealingLine().IsMatch(l.Text))))
        {
            return Fail(RelativeReason.Unsupported);
        }

        var direct = profile.FindPrimary(PotencyKind.Damage);
        if (target.Sequence?.At(context.Level) is { } sequence)
        {
            return EvaluateSequence(rule, target, sequence, facts, profile, bas, context) ?? Fail(RelativeReason.NoPotency);
        }

        // 指示の技は、説明文の「Akh Morn Effect:」の威力を、この技の威力として扱う(状態の条件ではない)。
        PetAttack? order = null;
        if (target.Orders.Count > 0)
        {
            var ordered = target.Orders.Select(o => (Order: o, Component: Heading(profile, o.Text))).Where(o => o.Component != null).ToList();
            if (direct != null || ordered.Count != 1)
            {
                return Fail(RelativeReason.NoPotency);
            }

            (order, direct) = (ordered[0].Order, ordered[0].Component! with { Condition = null });
        }

        var timeline = sustained.Resolve(profile);
        var dots = timeline.Sustained.Where(s => s.Component.Kind == PotencyKind.DamageOverTime && s.Component.Condition == null).ToList();
        var conditionals = dots.Count > 0 || order != null ? [] : profile.Components
            .Where(c => c is { Kind: PotencyKind.Damage, IsAdditional: false, Condition: not null })
            .Select(c => (Component: c, Condition: Name(c.Condition!)))
            .Where(c => c.Condition != null).ToList();
        if (dots.Count > 1 || (direct == null && dots.Count == 0 && conditionals.Count == 0))
        {
            return Fail(RelativeReason.NoPotency);
        }

        var dot = dots.FirstOrDefault();
        var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
        shape = order == null ? shape : order.Area ? AreaShape.Circle : AreaShape.SingleTarget; // 指示の技自身は対象を選ぶだけなので、攻撃の形を使う
        var falloff = (direct ?? conditionals.FirstOrDefault().Component)?.Falloff;
        if (falloff == null && shape is AreaShape.Unknown or AreaShape.Special)
        {
            return Fail(RelativeReason.UnknownArea);
        }

        if (falloff == null && shape == AreaShape.SingleTarget)
        {
            return Fail(RelativeReason.NotArea);
        }

        var constraints = new List<RelativeConstraint>();
        if (profile.Components.Count(c => c.Kind is PotencyKind.Damage or PotencyKind.DamageOverTime && c.Condition != null) > conditionals.Count + (order == null ? 0 : 1))
        {
            constraints.Add(RelativeConstraint.ConditionalIgnored);
        }

        // 時間: 基準の GCD の間隔。ゲームの値は、両方とも読めたときだけ使う(片方だけを補正すると比が崩れる)。
        // 詠唱が GCD より長い技があれば、リキャストは行動時間を表さない。現在の詠唱時間は読まないので、両方ともシートの値にそろえる。
        var channeled = dot is { Delivery: TickDelivery.Channeled };
        var actionCastBound = facts.ConsumesGcd && !channeled && facts.Cast100ms > facts.GcdRecast100ms;
        var castBound = bas.CastBound || actionCastBound;
        var gameBase = castBound ? null : bas.GameSeconds;
        var gameAction = facts.RecastIsGcd && !castBound ? context.CurrentRecastMs(facts.Id) : null;
        var useGame = gameBase != null && gameAction is > 0;
        var baseSeconds = useGame ? gameBase!.Value : bas.SheetSeconds;
        var preparation = target.Constraints.Contains(RelativeConstraint.PreparationNotIncluded);
        var unverified = target.Constraints.Contains(RelativeConstraint.GcdIntervalUnverified);
        // 固有のタイマーを他の GCD にも適用する技で、シートの値が既定の2.5秒のものは、適用する時間とは限らない。別の値が書いてあれば、その値を使う。
        var ownTimerUnknown = OwnGcdTimer().IsMatch(profile.EvaluatedDescription) && (!facts.RecastIsGcd || facts.Recast100ms == ActionFacts.BaseGcdRecast100ms);

        RelativeTimeBasis basis;
        RelativeTimeSource source;
        decimal uses = 1;
        decimal? actionSeconds = null;
        if (!facts.ConsumesGcd && !channeled)
        {
            (basis, source) = (RelativeTimeBasis.OffGcd, RelativeTimeSource.None);
        }
        else if (channeled)
        {
            // 構え続ける時間(説明文の継続時間)だけ、ほかの行動ができない。GCD も消費するので、GCD より短くはならない。
            if (dot!.DurationSeconds is not { } duration)
            {
                return Fail(RelativeReason.ChannelUnknown);
            }

            // 基準の間隔は、ゲームから読めればその値(実際の時間)、読めなければシートの値。
            baseSeconds = gameBase ?? bas.SheetSeconds;
            actionSeconds = Math.Max(duration.Value, baseSeconds);
            uses = actionSeconds.Value / baseSeconds;
            (basis, source) = (RelativeTimeBasis.Channel, gameBase != null ? RelativeTimeSource.Game : RelativeTimeSource.Sheet);
            if (gameBase != null)
            {
                constraints.Add(RelativeConstraint.CurrentRecast);
            }

            constraints.Add(RelativeConstraint.ChannelInterruptible);
            constraints.Add(RelativeConstraint.ChannelBlocksAbilities);
        }
        else if (preparation || unverified || (ownTimerUnknown && !useGame))
        {
            // 時間の根拠が足りないので、1回あたりだけを比べる。推測した秒数で補正しない。
            (basis, source) = (RelativeTimeBasis.PerUseOnly, RelativeTimeSource.None);
            if (!preparation && !unverified)
            {
                constraints.Add(RelativeConstraint.GcdIntervalUnknown);
            }
        }
        else if (facts.RecastIsGcd)
        {
            if (useGame)
            {
                actionSeconds = gameAction!.Value / 1000m;
                source = RelativeTimeSource.Game;
                constraints.Add(RelativeConstraint.CurrentRecast);
            }
            else
            {
                actionSeconds = Math.Max(facts.Cast100ms, facts.Recast100ms) / 10m;
                source = RelativeTimeSource.Sheet;
            }

            if (actionSeconds is { } seconds && seconds > 0)
            {
                uses = seconds / baseSeconds;
                basis = uses == 1 ? RelativeTimeBasis.SameGcd : RelativeTimeBasis.GcdIntervalCorrected;
            }
            else
            {
                basis = RelativeTimeBasis.PerUseOnly;
            }
        }
        else if (castBound)
        {
            (basis, source) = (RelativeTimeBasis.GcdIntervalCorrected, RelativeTimeSource.Sheet);
            actionSeconds = Math.Max(facts.Cast100ms, facts.GcdRecast100ms!.Value) / 10m;
            uses = actionSeconds.Value / baseSeconds;
            basis = uses == 1 ? RelativeTimeBasis.SameGcd : basis;
        }
        else
        {
            // 固有のリキャスト + GCD(AdditionalCooldownGroup 58)。GCD グループのリキャストが発生するので、基準と同じ間隔とみなす。
            (basis, source) = (RelativeTimeBasis.SameGcd, RelativeTimeSource.SameGroupAssumed);
            constraints.Add(RelativeConstraint.GcdAssumedSame);
        }

        if (basis is RelativeTimeBasis.SameGcd && source != RelativeTimeSource.SameGroupAssumed)
        {
            actionSeconds = baseSeconds;
        }

        if (castBound && basis is RelativeTimeBasis.SameGcd or RelativeTimeBasis.GcdIntervalCorrected)
        {
            constraints.Add(RelativeConstraint.CastLongerThanGcd);
        }

        constraints.AddRange(target.Constraints);
        if (order != null)
        {
            constraints.Add(RelativeConstraint.OrderedAttack);
        }

        var pet = PetInfo(target, context, constraints);
        if (stateInfo != null)
        {
            constraints.Add(RelativeConstraint.ResourceNotIncluded);
        }

        if (GuaranteesCritical(profile))
        {
            constraints.Add(RelativeConstraint.GuaranteedCritical);
        }

        if (bas.GuaranteedCritical)
        {
            constraints.Add(RelativeConstraint.BaselineGuaranteedCritical);
        }

        var multiple = falloff != null || shape != AreaShape.SingleTarget;
        var basePerUse = bas.PerGcd;
        var baseline = new LinearTotal(basePerUse.Intercept * uses, basePerUse.Slope * uses);
        var directTotal = direct == null ? default : LinearTotal.Of([new ResolvedStep(facts.Id, 1, direct, multiple, facts.Recast100ms)], PotencyRounding.Exact);
        decimal? main = direct == null ? null : PotencyCalculator.MainTarget(direct);
        decimal? additional = direct == null ? null : multiple ? PotencyCalculator.AdditionalTarget(direct) : 0m;

        var scenarios = new List<RelativeScenario>();
        Sourced<TickCount>? ticks = null;
        if (dot == null)
        {
            if (direct != null)
            {
                scenarios.Add(new(RelativeScenarioKind.Direct, directTotal, baseline, main, additional, null, null));
            }

            foreach (var (component, condition) in conditionals)
            {
                var hits = component.Falloff != null || shape != AreaShape.SingleTarget;
                scenarios.Add(new(
                    RelativeScenarioKind.Conditional, LinearTotal.Of([new ResolvedStep(facts.Id, 1, component, hits, facts.Recast100ms)], PotencyRounding.Exact), baseline,
                    PotencyCalculator.MainTarget(component), hits ? PotencyCalculator.AdditionalTarget(component) : 0m, null, null) { Condition = condition });
            }
        }
        else
        {
            if (dot.Modifiers.Count > 0 || dot.ExclusiveUses.Count > 0)
            {
                return Fail(RelativeReason.UnsupportedSustained);
            }

            ticks = dot.Ticks;
            LinearTotal Sustained(int count) => multiple ? new(0, dot.Component.Value * count) : new(dot.Component.Value * count, 0);
            if (!channeled)
            {
                if (direct != null)
                {
                    scenarios.Add(new(RelativeScenarioKind.ImpactOnly, directTotal, baseline, main, additional, null, null));
                }

                constraints.Add(RelativeConstraint.DamageOverTimeNotActionTime);
            }

            if (dot.Delivery == TickDelivery.Ground)
            {
                constraints.Add(RelativeConstraint.GroundEffect);
            }

            if (channeled && ticks is { } sourced)
            {
                // 実測した回数がなければ、継続時間÷間隔の推定と、資料の回数の両方を求める。どちらかに決めない。
                var counts = new List<(int Count, ValueBasis Basis)>();
                if (sourced.Basis is ValueBasis.PublicSource or ValueBasis.Assumed)
                {
                    constraints.Add(RelativeConstraint.TicksUnmeasured);
                    if (dot.IntervalSeconds is { Value: > 0 } interval && (int)(dot.DurationSeconds!.Value / interval.Value) is > 0 and var estimated
                        && estimated != sourced.Value.Minimum)
                    {
                        counts.Add((estimated, ValueBasis.Assumed));
                    }
                }

                counts.Add((sourced.Value.Minimum, sourced.Basis));
                scenarios.AddRange(counts.OrderBy(c => c.Count).Select(c => new RelativeScenario(
                    RelativeScenarioKind.ChannelFull, directTotal + Sustained(c.Count), baseline, main, additional, dot.Component.Value, c.Count) { TickBasis = c.Basis }));
                if (sourced.Value.Minimum != sourced.Value.Maximum)
                {
                    constraints.Add(RelativeConstraint.TickRange);
                }
            }
            else if (ticks is { } t)
            {
                // 回数に幅があれば少ないほう。継続効果は、命中した敵すべてに付く(単体なら主対象だけ)。
                var count = t.Value.Minimum;
                scenarios.Add(new(RelativeScenarioKind.FullDuration, directTotal + Sustained(count), baseline, main, additional, dot.Component.Value, count));
                if (t.Basis is ValueBasis.PublicSource or ValueBasis.Assumed)
                {
                    constraints.Add(t.Basis == ValueBasis.PublicSource ? RelativeConstraint.TicksPublicSource : RelativeConstraint.TicksAssumed);
                }

                if (t.Value.Minimum != t.Value.Maximum)
                {
                    constraints.Add(RelativeConstraint.TickRange);
                }
            }
            else if (channeled)
            {
                return Fail(RelativeReason.ChannelUnknown);
            }
            else if (direct == null)
            {
                return Fail(RelativeReason.UnsupportedSustained);
            }
            else
            {
                constraints.Add(RelativeConstraint.TicksUnknown);
            }
        }

        if (stateInfo != null)
        {
            // 継続ダメージも同じ属性なので、合計にまとめて1回だけ掛ける。
            scenarios = [.. scenarios.Select(s => s with { Action = s.Action.Scale(stateInfo.ActionFactor) })];
        }

        return new(rule, context.Level, facts.Id, bas.ActionId, [])
        {
            State = stateInfo,
            Pet = pet,
            OrderedActionId = order?.Action ?? 0,
            BaselineCombo = bas.Combo,
            After = [.. target.After.Where(id => potencies.Catalog.Find(id) is { } f && f.RequiredLevel <= context.Level)],
            Omitted =
            [
                .. target.Omitted
                    .Where(o => potencies.Catalog.Find(o.Requires) is { } r && r.RequiredLevel <= context.Level)
                    .Select(o => (o.Requires, ActionSeries.Select(potencies.Catalog, o.Series, context).Action))
                    .Where(o => o.Action != null)
                    .Select(o => new RelativeOmission(o.Action!.Id, o.Requires)),
            ],
            Basis = basis,
            TimeSource = source,
            BaselineUses = uses,
            BaselineGcdSeconds = basis is RelativeTimeBasis.OffGcd or RelativeTimeBasis.PerUseOnly ? null : baseSeconds,
            ActionSeconds = actionSeconds,
            OwnRecast100ms = facts.OwnRecast100ms,
            MaxCharges = facts.MaxCharges,
            ConsumesGcd = facts.ConsumesGcd,
            BaselinePerUse = basePerUse,
            Scenarios = scenarios,
            Constraints = [.. constraints.Distinct()],
            Ticks = ticks,
            TickInterval = dot?.IntervalSeconds,
        };
    }

    /// <summary>「<paramref name="text"/> Effect:」「<paramref name="text"/> Potency:」の威力。1つに決まらなければ null。</summary>
    private static PotencyComponent? Heading(PotencyProfile profile, string text) => profile.Components
        .Where(c => c is { Kind: PotencyKind.Damage, IsAdditional: false, Condition.Kind: PotencyConditionKind.State } && c.Condition.Text == text).ToList() is [var only] ? only : null;

    /// <summary>攻撃する存在の補正の扱い。前提の制約も加える。</summary>
    private RelativePetInfo? PetInfo(RelativeTarget target, ComparisonContext context, List<RelativeConstraint> constraints)
    {
        if (target.Pet is not { } id)
        {
            return null;
        }

        var pet = rules.Pets.First(p => p.Id == id);
        var estimates = pet.Estimates.Where(e => e.MinimumLevel <= context.Level).ToList();
        constraints.Add(pet.Kind == PetKind.Placed ? RelativeConstraint.PlacedModifierNotApplied : RelativeConstraint.PetModifierNotApplied);
        if (estimates.Count > 0)
        {
            constraints.Add(RelativeConstraint.PetEstimateNotAdopted);
        }

        if (estimates.Any(e => e.Condition == PetEstimateCondition.PlayerUnderDarkside))
        {
            constraints.Add(RelativeConstraint.PetEstimateUnderDarkside);
        }

        return new(pet.Id, pet.Kind, estimates, pet.Evidence);
    }

    /// <summary>
    /// 1回の使用で自動的に続く攻撃の合計。攻撃ごとに、単体か範囲かと減衰を分けて足す。
    /// ペットの活動時間は行動を拘束しないので、GCD 外のアビリティとして基準1GCD分に換算する。威力を読めない攻撃があれば null。
    /// </summary>
    private RelativePotencyResult? EvaluateSequence(
        RelativeRule rule, RelativeTarget target, PetSequenceLevel sequence, ActionFacts facts, PotencyProfile profile, ResolvedBaseline bas, ComparisonContext context)
    {
        var components = sequence.Attacks.Select(a => (Attack: a, Component: Heading(profile, a.Text))).ToList();
        if (facts.ConsumesGcd || components.Any(c => c.Component == null))
        {
            return null;
        }

        var hits = components.Select(c => new RelativeHit(
            c.Attack.Action, PotencyCalculator.MainTarget(c.Component!), c.Attack.Area ? PotencyCalculator.AdditionalTarget(c.Component!) : 0m)).ToList();
        var (main, additional) = (hits.Sum(h => h.Main), hits.Sum(h => h.Additional));
        var constraints = new List<RelativeConstraint>
        {
            RelativeConstraint.SequencePublicSource, RelativeConstraint.PetDurationNotActionTime,
        };
        var pet = PetInfo(target, context, constraints);
        constraints.AddRange(target.Constraints.Concat(sequence.Constraints));
        if (bas.GuaranteedCritical)
        {
            constraints.Add(RelativeConstraint.BaselineGuaranteedCritical);
        }

        return new(rule, context.Level, facts.Id, bas.ActionId, [])
        {
            Basis = RelativeTimeBasis.OffGcd,
            TimeSource = RelativeTimeSource.None,
            BaselineCombo = bas.Combo,
            BaselinePerUse = bas.PerGcd,
            OwnRecast100ms = facts.OwnRecast100ms,
            MaxCharges = facts.MaxCharges,
            Pet = pet,
            Scenarios = [new(RelativeScenarioKind.FullSequence, new(main - additional, additional), bas.PerGcd, main, additional, null, null) { Hits = hits }],
            Constraints = [.. constraints.Distinct()],
        };
    }

    /// <summary>条件に、ルールの名前を対応させる。なければ null(推測した名前で表示しない)。</summary>
    private RelativeScenarioCondition? Name(PotencyCondition condition) => rules.Conditions
        .Select(c => c.Match(condition.Text) is { } count ? new RelativeScenarioCondition(c.Id, condition.Kind, condition.Text, count, c.Action) : null)
        .FirstOrDefault(c => c != null);

    private static bool GuaranteesCritical(PotencyProfile profile) => GuaranteedCriticalText().IsMatch(profile.EvaluatedDescription);

    /// <summary>範囲攻撃か。範囲の形が分からなければ null。</summary>
    private bool? Multiple(ActionFacts facts, PotencyComponent component, ComparisonContext context)
    {
        if (component.Falloff != null)
        {
            return true;
        }

        var shape = areas.Resolve(facts.Area, context.Level).Primary.Shape;
        return shape is AreaShape.Unknown or AreaShape.Special ? null : shape != AreaShape.SingleTarget;
    }

    /// <summary>使うと、ほかのウェポンスキルにもこの技のリキャストがかかるという記載(オートボウガンなど)。</summary>
    [GeneratedRegex(@"recast timer for this action will be applied to all other weaponskills", RegexOptions.IgnoreCase)]
    private static partial Regex OwnGcdTimer();

    [GeneratedRegex(@"Guarantees a critical|Delivers a critical|as a critical|critical direct hit")]
    private static partial Regex GuaranteedCriticalText();

    [GeneratedRegex(@"^Restores HP|^Cure Potency|damage taken is compiled")]
    private static partial Regex HealingLine();
}
