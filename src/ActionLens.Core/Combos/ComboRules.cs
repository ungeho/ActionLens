// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ActionLens.Core.Combos;

public enum ComboKind
{
    /// <summary>消費や状態を前提にせず続けられる、基本のコンボ。</summary>
    Basic,

    /// <summary>基本のコンボに、その完走で使えるようになる GCD を加えたもの。</summary>
    Extended,

    /// <summary>コンボとは別の、決まった順番で続けて使う技。</summary>
    Chain,
}

/// <summary>値を求めるために置いた仮定、または計算に含めなかったもの。</summary>
public enum ComboAssumption
{
    /// <summary>コンボの完走で使えるようになる技を、1回の完走で使える分だけ含む。</summary>
    GrantedIncluded,

    /// <summary>威力を上げる状態を、決まった順番で使って途切れさせない。</summary>
    SteadyCycle,

    /// <summary>1手目は、直前のコンボの完走で強化されている。</summary>
    PreviousCombo,

    /// <summary>使用に必要な状態を、すべての手で満たしている。</summary>
    StateRequired,

    /// <summary>詠唱の短い技の次を、連続魔で詠唱なしにする。</summary>
    Dualcast,

    /// <summary>この後に続く共通の技を含まない。</summary>
    SameFinisher,

    /// <summary>間に使うアビリティを含まない。</summary>
    FollowUpAbilities,
}

public enum ComboEffectKind
{
    /// <summary>与ダメージや速さを上げる。</summary>
    Buff,

    /// <summary>次の技を使えるようにする、または強化する。</summary>
    Enabler,

    /// <summary>確率で付与される。</summary>
    Proc,
}

public sealed record ComboStep
{
    /// <summary>アップグレードの系列。習得レベルの低い順に並べ、現在のレベルで使えるものを選ぶ。</summary>
    public required IReadOnlyList<uint> Series { get; init; }

    /// <summary>この手で満たしている状態(説明文の「○○ Potency: N」の○○)。</summary>
    public string? State { get; init; }

    /// <summary>この手で満たしている、すべての威力を加算する効果(「Potencies are increased by N while under the effect of ○○」の○○)。</summary>
    public string? Bonus { get; init; }
}

/// <summary>途切れずに続ける1本のコンボ。習得していない段は、そこで終わるものとして省く。</summary>
public sealed record ComboSegment
{
    public int Count { get; init; } = 1;

    /// <summary>このレベルから使う。</summary>
    public int MinLevel { get; init; } = 1;

    public required IReadOnlyList<ComboStep> Steps { get; init; }
}

/// <summary>1周の手順。分岐がある場合は、ルールに複数並べる。</summary>
public sealed record ComboRoute
{
    public int MinLevel { get; init; } = 1;

    public int MaxLevel { get; init; } = int.MaxValue;

    public required IReadOnlyList<ComboSegment> Segments { get; init; }
}

public sealed record ComboRule
{
    public required string Id { get; init; }

    public required int Job { get; init; }

    public required ComboKind Kind { get; init; }

    public required int MinLevel { get; init; }

    /// <summary>単体の手順。分岐ごとに1つ。</summary>
    public required IReadOnlyList<ComboRoute> Single { get; init; }

    /// <summary>範囲の手順。1つのレベルで使うのは1つだけ。</summary>
    public required IReadOnlyList<ComboRoute> Area { get; init; }

    public IReadOnlyList<ComboAssumption> Assumptions { get; init; } = [];

    /// <summary>手順には入らないが、この比較を表示するアクション(変化する前の技など)。</summary>
    public IReadOnlyList<uint> AlsoShowOn { get; init; } = [];

    public required string Evidence { get; init; }

    /// <summary>コンボで得るゲージを、繰り返し使える消費技で使った場合の比較。直接威力の比較は変えない。</summary>
    public ComboGaugeSpec? Gauge { get; init; }

    /// <summary>
    /// 条件付きの追加攻撃(土遁の術の効果中の幻影野槌など)。コンボの技の名前が追加攻撃の説明文にあれば、その技を使うたびに加えた比較を別に示す。
    /// 前提のアクション自体の威力(土遁の術の継続ダメージ)は、どちらのコンボでも同じなので含めない。
    /// </summary>
    public IReadOnlyList<Comparison.PracticalExtra> Extras { get; init; } = [];

    /// <summary>僅差(<see cref="Comparison.NearTie"/>)の対象数を示すか。優劣の判定は変えない。</summary>
    public bool NearTie { get; init; }
}

/// <summary>
/// ゲージを含めた比較の指定。量・消費量・威力はすべて説明文から読み、ここには書かない。
/// </summary>
public sealed record ComboGaugeSpec
{
    /// <summary>リソースの ID(<see cref="ComboRuleSet.Resources"/>)。</summary>
    public required string Resource { get; init; }

    /// <summary>消費量の文(「Blood Gauge Cost: {n}」など)。{n} は量。</summary>
    public required string CostPattern { get; init; }

    /// <summary>繰り返し使える消費技の系列。固有のリキャストを持つ技は、計算に含めない。</summary>
    public required IReadOnlyList<ComboStep> Spenders { get; init; }

    /// <summary>消費技の後に使える派生アビリティの系列。消費技の説明文が、その発動条件の状態を付与する場合だけ含める。</summary>
    public IReadOnlyList<ComboStep> FollowUps { get; init; } = [];

    /// <summary>
    /// 消費技の種類。<see cref="GaugeSpenderKind.Ability"/> なら、消費技は GCD を増やさず(GCD の合間に使う)、威力だけを加える(忍気の消費技など)。
    /// </summary>
    public GaugeSpenderKind SpenderKind { get; init; } = GaugeSpenderKind.Weaponskill;
}

/// <summary>ゲージの消費技の種類。</summary>
public enum GaugeSpenderKind
{
    /// <summary>GCD を消費する技。消費技の GCD も数える。</summary>
    Weaponskill,

    /// <summary>GCD を消費しないアビリティ。GCD の合間に使い、GCD は増やさない。</summary>
    Ability,
}

/// <param name="Patterns">説明文の、付与や上昇を表す文。{n} は量。</param>
/// <param name="Amount">文に量が書かれていない場合の量。どちらもなければ、量は不明。</param>
public sealed record ComboResourceData(string Id, IReadOnlyList<string> Patterns, int? Amount = null);

/// <param name="StatusId">名称の照合に使う、状態の ID。</param>
/// <param name="Name">説明文に出てくる英語名。</param>
public sealed record ComboEffectData(string Id, uint StatusId, string Name, ComboEffectKind Kind);

public sealed class ComboRuleSet
{
    public const int SupportedSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.combo-rules.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private ComboRuleSet(
        IReadOnlyList<ComboRule> rules, IReadOnlyList<ComboResourceData> resources, IReadOnlyList<ComboEffectData> effects, IReadOnlyList<string> issues)
    {
        Rules = rules;
        Resources = resources;
        Effects = effects;
        Issues = issues;
    }

    public IReadOnlyList<ComboRule> Rules { get; }

    public IReadOnlyList<ComboResourceData> Resources { get; }

    public IReadOnlyList<ComboEffectData> Effects { get; }

    public IReadOnlyList<string> Issues { get; }

    public static ComboRuleSet LoadEmbedded()
    {
        using var stream = typeof(ComboRuleSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のあるルールだけを除き、理由を <see cref="Issues"/> に残す。</summary>
    public static ComboRuleSet Parse(string json)
    {
        ComboRuleFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ComboRuleFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new([], [], [], [$"コンボのルールを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: SupportedSchemaVersion, Rules: not null, Resources: not null, Effects: not null })
        {
            return new([], [], [], ["コンボのルールの schemaVersion に対応していない"]);
        }

        var issues = new List<string>();
        var rules = new List<ComboRule>();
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

        return new(rules, file.Resources, file.Effects, issues);
    }

    private static string? Validate(ComboRule rule)
    {
        var segments = rule.Single.Concat(rule.Area).SelectMany(r => r.Segments).ToList();
        var steps = segments.SelectMany(s => s.Steps).ToList();
        return string.IsNullOrWhiteSpace(rule.Id) ? "ID がない"
            : string.IsNullOrWhiteSpace(rule.Evidence) ? "根拠がない"
            : rule.Single.Count == 0 || rule.Area.Count == 0 || rule.Single.Concat(rule.Area).Any(r => r.Segments.Count == 0) ? "比較対象がない"
            : segments.Any(s => s.Count < 1 || s.Steps.Count == 0) ? "コンボの回数か段数が不正"
            : steps.Any(s => s.Series.Count == 0 || s.Series.Contains(0u) || s.Series.Distinct().Count() != s.Series.Count) ? "系列が不正"
            : rule.Area.SelectMany((a, i) => rule.Area.Skip(i + 1), (a, b) => a.MinLevel <= b.MaxLevel && b.MinLevel <= a.MaxLevel).Any(x => x)
                ? "範囲の手順が、同じレベルに2つある"
            : rule.Gauge is { } g && (string.IsNullOrWhiteSpace(g.Resource) || !g.CostPattern.Contains("{n}", StringComparison.Ordinal) || g.Spenders.Count == 0
                || g.Spenders.Concat(g.FollowUps).Any(s => s.Series.Count == 0 || s.Series.Contains(0u) || s.State != null || s.Bonus != null)
                || (g.SpenderKind == GaugeSpenderKind.Ability && g.FollowUps.Count > 0))
                ? "ゲージの比較の指定が不正"
            : rule.Extras.Count > 0 && (rule.Gauge == null || rule.Extras.Any(x => x.Series.Count == 0 || x.Series.Contains(0u) || x.Requires == 0 || x.Series.Contains(x.Requires)))
                ? "追加攻撃の指定が不正(ゲージの比較と一緒に、系列と前提を指定する)"
            : null;
    }

    private sealed record ComboRuleFile
    {
        public required int SchemaVersion { get; init; }

        public required IReadOnlyList<ComboResourceData> Resources { get; init; }

        public required IReadOnlyList<ComboEffectData> Effects { get; init; }

        public required IReadOnlyList<ComboRule> Rules { get; init; }
    }
}
