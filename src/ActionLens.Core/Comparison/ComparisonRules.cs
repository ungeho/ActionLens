// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Comparison;

public enum ComparisonKind
{
    /// <summary>1回ずつ使ったときの、対象数ごとの比較。</summary>
    TargetCount,

    /// <summary>複数 GCD の手順どうしの比較。</summary>
    Sequence,
}

/// <summary>比べる値。威力と回復力は混ぜない。</summary>
public enum ComparisonMetric
{
    Damage,
    Healing,
}

/// <summary>比較の前提。結果と一緒に表示する。</summary>
public enum RuleCondition
{
    /// <summary>ブラッドリリーが完成している。</summary>
    BloodLilyReady,

    /// <summary>ヒーリングリリーが3つある状態から始める。</summary>
    ThreeLilies,

    /// <summary>比べる側の発動条件(リソースや「…実行可」の状態)を、すでに満たしている。名前は状態ごとに書かない。</summary>
    ExecutionConditionMet,
}

/// <summary>結果は変えないが、同じ結果になる別の場合として添える補足。</summary>
public enum RuleNote
{
    /// <summary>攻撃できない時間にリリーを準備した場合も、準備の GCD を数えないので、完成時と同じ。</summary>
    PreparedInDowntime,

    /// <summary>整備(クリティカルとダイレクトヒットの確定)は直接攻撃だけに効き、継続ダメージには効かない(推定)。単体側に使うと、範囲が上回る対象数は増える。</summary>
    ReassembleDirectOnly,

    /// <summary>水遁の術は、影渡の効果(アビリティの使用条件)も付与する。威力だけの比較は、最適な使い方を示さない。</summary>
    SuitonShadowWalker,
}

/// <summary>何あたりで比べるか。</summary>
public enum ComparisonScope
{
    /// <summary>同じ GCD 数あたり(既定)。</summary>
    PerGcd,

    /// <summary>使用1回あたり。固有のリキャストを持つ GCD の技に使う。時間あたり(継続的な DPS)の比較ではない。</summary>
    PerUse,
}

/// <summary>比べる組の種類。</summary>
public enum ComparisonPairing
{
    /// <summary>単体技と範囲技(既定)。</summary>
    SingleVersusArea,

    /// <summary>威力減衰のある範囲技と、均一威力の範囲技。</summary>
    FalloffVersusArea,
}

/// <summary>単体と範囲を、同じ選択肢として比べてよい根拠。リキャスト時間が等しいだけでは根拠にしない。</summary>
public enum ComparisonBasis
{
    /// <summary>リキャストタイマーを共有し、片方を使うともう片方も使えなくなる。</summary>
    SharedRecast,

    /// <summary>同じゲージ、スタック、状態などを消費する。</summary>
    SharedResource,

    /// <summary>同じ場面で、どちらか一方だけを使う GCD。</summary>
    SameSlot,
}

/// <summary>手順の1段階。</summary>
public sealed record RuleStep
{
    /// <summary>
    /// アップグレードの系列。習得レベルの低い順に並べ、現在のレベルで使えるものを選ぶ。
    /// </summary>
    public required IReadOnlyList<uint> Series { get; init; }

    public int Count { get; init; } = 1;
}

public sealed record ComparisonRule
{
    public required string Id { get; init; }

    public required ComparisonKind Kind { get; init; }

    public required ComparisonMetric Metric { get; init; }

    public required IReadOnlyList<int> Jobs { get; init; }

    /// <summary>基準側(単体のアクションなど)。</summary>
    public required IReadOnlyList<RuleStep> Baseline { get; init; }

    /// <summary>比べる側(範囲のアクションなど)。</summary>
    public required IReadOnlyList<RuleStep> Candidate { get; init; }

    public IReadOnlyList<RuleCondition> Conditions { get; init; } = [];

    /// <summary>対象に付与されていると、特定の回復に追加の回復が発生するアクション。</summary>
    public uint? BonusHealActionId { get; init; }

    /// <summary>この Tooltip に結果を出すアクションの系列。省略すると、両側のすべて。</summary>
    public IReadOnlyList<uint>? ShowOn { get; init; }

    /// <summary>1回ずつ使い比べてよい根拠。前提の違うものを比べるルールでは省略する。</summary>
    public ComparisonBasis? Basis { get; init; }

    /// <summary>
    /// 条件付きの比較に使わない条件(説明文の表現)。相手側にも同じ条件の効果があるのに、
    /// 別のアクションの説明文にしか書かれていない場合に指定する。
    /// </summary>
    public IReadOnlyList<string> IgnoredConditions { get; init; } = [];

    /// <summary>データの列だけでは示せない根拠。<see cref="ComparisonBasis.SameSlot"/> では必須。</summary>
    public string? Evidence { get; init; }

    public ComparisonScope Scope { get; init; } = ComparisonScope.PerGcd;

    public ComparisonPairing Pairing { get; init; } = ComparisonPairing.SingleVersusArea;

    public IReadOnlyList<RuleNote> Notes { get; init; } = [];

    /// <summary>直接威力の比較に加えて計算する、実戦向けの比較。直接威力の結果は変えない。</summary>
    public PracticalSpec? Practical { get; init; }

    /// <summary>実戦向けの比較で、僅差(<see cref="NearTie"/>)の対象数を示すか。優劣の判定は変えない。</summary>
    public bool NearTie { get; init; }
}

public sealed record ComparisonRuleFile
{
    public required int SchemaVersion { get; init; }

    public required IReadOnlyList<ComparisonRule> Rules { get; init; }
}

/// <summary>検証済みの比較ルール。比較相手は、必ずこのルールで決める。</summary>
public sealed class ComparisonRuleSet
{
    public const int CurrentSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.comparison-rules.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private ComparisonRuleSet(IReadOnlyList<ComparisonRule> rules, IReadOnlyList<string> issues)
    {
        Rules = rules;
        Issues = issues;
    }

    public IReadOnlyList<ComparisonRule> Rules { get; }

    public IReadOnlyList<string> Issues { get; }

    public static ComparisonRuleSet LoadEmbedded()
    {
        using var stream = typeof(ComparisonRuleSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のあるルールだけを除き、理由を <see cref="Issues"/> に残す。</summary>
    public static ComparisonRuleSet Parse(string json)
    {
        ComparisonRuleFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ComparisonRuleFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new([], [$"比較ルールを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: CurrentSchemaVersion, Rules: not null })
        {
            return new([], ["比較ルールの schemaVersion に対応していない"]);
        }

        var issues = new List<string>();
        var rules = new List<ComparisonRule>();
        foreach (var group in file.Rules.GroupBy(r => r.Id))
        {
            var problem = group.Count() > 1 ? "ID が重複している" : Validate(group.First());
            if (problem == null)
            {
                rules.Add(group.First());
            }
            else
            {
                issues.Add($"{group.Key}: {problem}");
            }
        }

        return new(rules, issues);
    }

    private static string? Validate(ComparisonRule rule)
    {
        var steps = rule.Baseline.Concat(rule.Candidate).ToList();
        return string.IsNullOrWhiteSpace(rule.Id) ? "ID がない"
            : rule.Jobs.Count == 0 ? "ジョブの指定がない"
            : rule.Baseline.Count == 0 || rule.Candidate.Count == 0 ? "比較対象がない"
            : steps.Any(s => s.Count < 1 || s.Series.Count == 0 || s.Series.Contains(0u) || s.Series.Distinct().Count() != s.Series.Count)
                ? "手順の回数か系列が不正"
            : rule.Kind == ComparisonKind.TargetCount && (steps.Count != 2 || steps.Any(s => s.Count != 1))
                ? "対象数の比較は、1回ずつの2手だけを扱う"
            : rule.BonusHealActionId != null && rule.Metric != ComparisonMetric.Healing ? "追加回復は回復力の比較だけに使える"
            : rule.Basis == ComparisonBasis.SameSlot && string.IsNullOrWhiteSpace(rule.Evidence) ? "同じ使用枠とみなす根拠がない"
            : rule.Pairing == ComparisonPairing.FalloffVersusArea && (rule.Basis == null || string.IsNullOrWhiteSpace(rule.Evidence))
                ? "威力減衰と均一範囲の比較には、根拠と説明が必要"
            : rule.Scope == ComparisonScope.PerUse && rule.Kind != ComparisonKind.TargetCount ? "使用1回あたりの比較は、1回ずつの比較だけに使える"
            : rule.Practical is { } p && (rule.Kind != ComparisonKind.TargetCount || rule.Metric != ComparisonMetric.Damage)
                ? "実戦向けの比較は、威力の1回ずつの比較だけに使える"
            : rule.Practical is { Kind: PracticalKind.RecastReduction } r
                && (r.ReducedActions.Count == 0 || r.ReducedActions.Any(s => s.Count != 1 || s.Series.Count == 0 || s.Series.Contains(0u)))
                ? "リキャスト短縮の比較には、短縮されるアクションが必要"
            : rule.Practical is { Kind: PracticalKind.FollowUpGcd } f
                && (f.FollowUps.Count == 0 || string.IsNullOrWhiteSpace(f.FillerCombo) || f.ReducedActions.Count > 0 || f.StateActionId != null || f.States.Count > 0
                    || f.FollowUps.Any(s => s.Count != 1 || s.Series.Count == 0 || s.Series.Contains(0u)))
                ? "派生技の比較には、派生技と代わりの攻撃(基本コンボ)が必要"
            : rule.Practical is { } x && x.Kind is not (PracticalKind.FollowUpGcd or PracticalKind.DamageOverTime) && x.Extras.Count > 0
                ? "条件付きの追加攻撃は、派生技と継続ダメージの比較だけに使える"
            : rule.Practical is { } e && e.Extras.Any(a => a.Series.Count == 0 || a.Series.Contains(0u) || a.Requires == 0)
                ? "条件付きの追加攻撃には、系列と前提のアクションが必要"
            : rule.Practical is { Kind: PracticalKind.DamageOverTime or PracticalKind.RecastReduction or PracticalKind.StateVariants } g && (g.FollowUps.Count > 0 || g.FillerCombo != null)
                ? "派生技の指定は、派生技の比較だけに使える"
            : rule.Practical is { Kind: PracticalKind.DamageOverTime } d && (d.ReducedActions.Count > 0 || d.StateActionId != null || d.States.Count > 0)
                ? "継続ダメージの比較に、短縮や状態の指定は使えない"
            : rule.Practical is { Kind: PracticalKind.RecastReduction } rr && rr.States.Count > 0
                ? "リキャスト短縮の比較に、効果中の状態は使えない"
            : rule.Practical is { Kind: PracticalKind.StateVariants } s
                && (s.States.Count == 0 || s.ReducedActions.Count > 0 || s.StateActionId != null
                    || s.States.Any(x => string.IsNullOrWhiteSpace(x.Condition) || string.IsNullOrWhiteSpace(x.Effect))
                    || s.States.Select(x => x.Condition).Distinct().Count() != s.States.Count)
                ? "効果中の比較には、重複しない状態が必要で、短縮の指定は使えない"
            : rule.Practical is { CompareWithout: true, Kind: not PracticalKind.StateVariants }
                ? "効果なしの結論を並べる指定は、効果中の比較だけに使える"
            : null;
    }
}
