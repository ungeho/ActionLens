// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ActionLens.Core.Combos;

namespace ActionLens.Core.Comparison;

/// <summary>相対威力の基準の種類。</summary>
public enum RelativeBaselineKind
{
    /// <summary>繰り返し使える通常の範囲攻撃1つ(機工士のスプレッドショット・スキャッターガンなど)。</summary>
    Action,

    /// <summary>
    /// 基本の範囲コンボ1周の合計威力を GCD 数で割った平均威力と、GCD の平均間隔。コンボのルール(combo-rules.json)の ID を指定する。
    /// 習得していない段は、コンボのルールと同じように省く。1手だけなら、その技を基準にするのと同じ。
    /// </summary>
    Combo,
}

/// <summary>コンボの基準の呼び方。</summary>
public enum RelativeBaselineLabel
{
    /// <summary>基本範囲コンボ。</summary>
    Basic,

    /// <summary>連続魔を使う範囲魔法2手(赤魔道士)。</summary>
    Dualcast,
}

/// <summary>基準を使える状態の注記。</summary>
public enum RelativeBaselineNote
{
    /// <summary>召喚士: トランスや召喚獣の効果中は、別の技に変わるか、別の技を使う。</summary>
    SummonerIdle,

    /// <summary>黒魔道士: 比べるための基準で、推奨のスキル回しで使うとは限らない(レベルによっては省く)。</summary>
    ComparisonOnly,
}

/// <summary>相対威力の基準。</summary>
public sealed record RelativeBaseline
{
    public RelativeBaselineKind Kind { get; init; } = RelativeBaselineKind.Action;

    /// <summary><see cref="RelativeBaselineKind.Action"/> の系列。習得レベルの低い順。現在の有効レベルで使えるものを選ぶ。</summary>
    public IReadOnlyList<uint> Series { get; init; } = [];

    /// <summary><see cref="RelativeBaselineKind.Combo"/> のコンボのルールの ID。範囲の手順だけを使う。</summary>
    public string? Combo { get; init; }

    public RelativeBaselineLabel Label { get; init; } = RelativeBaselineLabel.Basic;

    public RelativeBaselineNote? Note { get; init; }
}

/// <summary>比べる技1つ(アップグレードの系列)。</summary>
public sealed record RelativeTarget
{
    /// <summary>習得レベルの低い順。現在の有効レベルで使えるものを選ぶ。</summary>
    public required IReadOnlyList<uint> Series { get; init; }

    /// <summary>
    /// 直前に使う必要がある技(コンボの前の段など)。複数あれば、そのどれか。単独で使える技のように見せないため、表示に書く。
    /// 前の技の威力や GCD は、この技の値に含めない。
    /// </summary>
    public IReadOnlyList<uint> After { get; init; } = [];

    /// <summary>説明文やシートから決まらない前提。<see cref="RelativeRuleSet.Declarable"/> だけを指定できる。</summary>
    public IReadOnlyList<RelativeConstraint> Constraints { get; init; } = [];

    /// <summary>
    /// この技の使用で自動的に発生することがあるが、倍率に含めない追加攻撃(火遁の術の幻影野槌)。計算には使わず、詳細表示に書く。
    /// </summary>
    public IReadOnlyList<PracticalExtra> Omitted { get; init; } = [];

    /// <summary>特性で詠唱時間がなくなる技なら、その特性。</summary>
    public InstantCastTrait? Instant { get; init; }

    /// <summary>自身ではなく別の存在が攻撃する技なら、その <see cref="PetActor.Id"/>。倍率は説明文の威力の比で、補正の違いは反映しない。</summary>
    public string? Pet { get; init; }

    /// <summary>この技の指示で実行される攻撃(召喚士)。説明文に見出しがあるものを1つ選び、その威力をこの技の威力とする。</summary>
    public IReadOnlyList<PetAttack> Orders { get; init; } = [];

    /// <summary>1回の使用で自動的に続く攻撃(影身具現)。すべての合計を、この技の威力とする。</summary>
    public PetSequence? Sequence { get; init; }
}

/// <summary>条件付きの威力の条件と、その名前の対応。威力は書かない(説明文から読む)。</summary>
public sealed record RelativeCondition
{
    /// <summary>翻訳キー(Perf.Relative.Condition.{id})に使う。</summary>
    public required string Id { get; init; }

    /// <summary>英語の説明文から読んだ条件(先頭から末尾まで一致)。「{n}」は数、「{*}」は、照合しない語。長い条件は、見分けるのに必要な語だけを書く。</summary>
    public required IReadOnlyList<string> Texts { get; init; }

    /// <summary>条件が示す技(「祖霊降ろしの後」など)。名前はゲームのデータから引く。</summary>
    public uint Action { get; init; }

    /// <summary>条件に当てはまれば数(なければ 0)。当てはまらなければ null。</summary>
    public int? Match(string text)
    {
        foreach (var pattern in Texts)
        {
            var m = Regex.Match(text, "^" + Regex.Escape(pattern).Replace(@"\{n}", @"(?<n>\d+)", StringComparison.Ordinal).Replace(@"\{\*}", ".*", StringComparison.Ordinal) + "$", RegexOptions.CultureInvariant);
            if (m.Success)
            {
                return m.Groups["n"] is { Success: true } n ? int.Parse(n.Value, CultureInfo.InvariantCulture) : 0;
            }
        }

        return null;
    }
}

/// <summary>相対威力を計算しない技(またはジョブ全体)と、その理由。集計と、漏れの確認に使う。</summary>
public sealed record RelativeExclusion
{
    public required int Job { get; init; }

    /// <summary>空なら、ジョブのすべての範囲攻撃。</summary>
    public IReadOnlyList<uint> Actions { get; init; } = [];

    public required string Reason { get; init; }
}

/// <summary>
/// 同じジョブ・同じ有効レベルの通常の範囲攻撃を 1.00 として、ほかの範囲攻撃の威力を比べるルール。
/// 比べるのは同じ対象数で、すべての敵に命中する場合。使うべき技の推奨や、最適なスキル回しの判定はしない。
/// </summary>
public sealed record RelativeRule
{
    public required string Id { get; init; }

    public required IReadOnlyList<int> Jobs { get; init; }

    public required RelativeBaseline Baseline { get; init; }

    /// <summary>
    /// 基準と比べる技の両方を使う属性状態(<see cref="ElementalState.Id"/>)。指定すると、両方に属性の補正を1回ずつ掛け、
    /// この状態で発動できない技は表示しない。同じジョブに、状態ごとのルールを1つずつ書ける。
    /// </summary>
    public string? State { get; init; }

    /// <summary>比べる技の系列。現在の有効レベルで範囲攻撃でないもの(単体のガウスラウンドなど)は表示しない。</summary>
    public required IReadOnlyList<RelativeTarget> Actions { get; init; }

    /// <summary>基準を、繰り返し使える通常の範囲攻撃とみなす根拠。</summary>
    public required string Evidence { get; init; }
}

public sealed record RelativeRuleFile
{
    public required int SchemaVersion { get; init; }

    public required IReadOnlyList<RelativeRule> Rules { get; init; }

    public IReadOnlyList<RelativeCondition> Conditions { get; init; } = [];

    public IReadOnlyList<RelativeExclusion> Exclusions { get; init; } = [];

    public IReadOnlyList<ElementalState> States { get; init; } = [];

    public IReadOnlyList<PetActor> Pets { get; init; } = [];
}

/// <summary>検証済みの相対威力のルール。</summary>
public sealed class RelativeRuleSet
{
    public const int CurrentSchemaVersion = 1;
    private const string ResourceName = "ActionLens.Core.Data.relative-potency-rules.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private RelativeRuleSet(
        IReadOnlyList<RelativeRule> rules, IReadOnlyList<RelativeCondition> conditions, IReadOnlyList<RelativeExclusion> exclusions,
        IReadOnlyList<ElementalState> states, IReadOnlyList<PetActor> pets, IReadOnlyList<string> issues)
    {
        Pets = pets;
        States = states;
        Rules = rules;
        Conditions = conditions;
        Exclusions = exclusions;
        Issues = issues;
    }

    /// <summary>ルールに書ける前提。ほかの前提は、説明文やシートから計算のときに決まる。</summary>
    public static IReadOnlyList<RelativeConstraint> Declarable { get; } =
        [RelativeConstraint.PreparationNotIncluded, RelativeConstraint.GcdIntervalUnverified, RelativeConstraint.AvatarAttack, RelativeConstraint.ShortenedByState, RelativeConstraint.ChangesState,
            RelativeConstraint.WaitNotActionTime, RelativeConstraint.DetonatedOnce, RelativeConstraint.DamageBonusNotShared, RelativeConstraint.GrantedAttackNotIncluded];

    public IReadOnlyList<RelativeRule> Rules { get; }

    public IReadOnlyList<RelativeCondition> Conditions { get; }

    public IReadOnlyList<RelativeExclusion> Exclusions { get; }

    public IReadOnlyList<ElementalState> States { get; }

    public IReadOnlyList<PetActor> Pets { get; }

    public IReadOnlyList<string> Issues { get; }

    public static RelativeRuleSet LoadEmbedded()
    {
        using var stream = typeof(RelativeRuleSet).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} がない");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>問題のあるルールだけを除き、理由を <see cref="Issues"/> に残す。</summary>
    public static RelativeRuleSet Parse(string json)
    {
        RelativeRuleFile? file;
        try
        {
            file = JsonSerializer.Deserialize<RelativeRuleFile>(json, Options);
        }
        catch (JsonException ex)
        {
            return new([], [], [], [], [], [$"相対威力のルールを読み取れない: {ex.Message}"]);
        }

        if (file is not { SchemaVersion: CurrentSchemaVersion, Rules: not null })
        {
            return new([], [], [], [], [], ["相対威力のルールの schemaVersion に対応していない"]);
        }

        var combos = ComboRuleSet.LoadEmbedded();
        var issues = new List<string>();
        var states = file.States ?? [];
        issues.AddRange(states.GroupBy(s => s.Id).Where(g => g.Count() > 1).Select(g => $"属性状態 {g.Key}: 重複している"));
        issues.AddRange(states.Select(s => (s.Id, Problem: ValidateState(s))).Where(s => s.Problem != null).Select(s => $"属性状態 {s.Id}: {s.Problem}"));
        states = [.. states.Where(s => ValidateState(s) == null)];
        var pets = file.Pets ?? [];
        issues.AddRange(pets.GroupBy(p => p.Id).Where(g => g.Count() > 1).Select(g => $"攻撃する存在 {g.Key}: 重複している"));
        issues.AddRange(pets.Select(p => (p.Id, Problem: ValidatePet(p))).Where(p => p.Problem != null).Select(p => $"攻撃する存在 {p.Id}: {p.Problem}"));
        pets = [.. pets.Where(p => ValidatePet(p) == null)];
        var rules = new List<RelativeRule>();
        foreach (var group in file.Rules.GroupBy(r => r.Id))
        {
            var problem = group.Count() > 1 ? "ID が重複している" : Validate(group.First(), combos, states, pets);
            if (problem == null)
            {
                rules.Add(group.First());
            }
            else
            {
                issues.Add($"{group.Key}: {problem}");
            }
        }

        // 同じジョブの2つのルールが同じ技を比べると、表示が重なる。属性状態が違うルールどうしなら、状態ごとの値として区別できる。
        foreach (var job in rules.SelectMany(r => r.Jobs).Distinct())
        {
            var duplicated = rules.Where(r => r.Jobs.Contains(job)).SelectMany(r => r.Actions.SelectMany(s => s.Series).Select(id => (Id: id, r.State)))
                .GroupBy(x => x.Id).Where(g => g.Count() > 1 && (g.Any(x => x.State == null) || g.Select(x => x.State).Distinct().Count() != g.Count())).Select(g => g.Key).ToList();
            if (duplicated.Count > 0)
            {
                issues.Add($"ジョブ {job}: 同じ技を2つのルールで比べている({string.Join(", ", duplicated)})");
            }
        }

        var conditions = file.Conditions ?? [];
        issues.AddRange(conditions.GroupBy(c => (c.Id, c.Action)).Where(g => g.Count() > 1).Select(g => $"条件 {g.Key.Id}: 重複している"));
        issues.AddRange(conditions.Where(c => string.IsNullOrWhiteSpace(c.Id) || c.Texts is not { Count: > 0 }).Select(c => $"条件 {c.Id}: ID か文がない"));

        var exclusions = file.Exclusions ?? [];
        foreach (var x in exclusions)
        {
            if (string.IsNullOrWhiteSpace(x.Reason))
            {
                issues.Add($"対象外(ジョブ {x.Job}): 理由がない");
            }

            var used = rules.Where(r => r.Jobs.Contains(x.Job)).SelectMany(r => r.Actions.SelectMany(s => s.Series)).ToHashSet();
            if (x.Actions.Count == 0 ? used.Count > 0 : x.Actions.Any(used.Contains))
            {
                issues.Add($"対象外(ジョブ {x.Job}): 比べる技を対象外にも書いている");
            }
        }

        return new(rules, conditions, exclusions, states, pets, issues);
    }

    /// <summary>基準になる技(コンボなら、範囲の手順の技すべて)。相対威力を表示しない。</summary>
    public static IReadOnlyList<uint> BaselineActions(RelativeBaseline baseline, ComboRuleSet combos) => baseline.Kind == RelativeBaselineKind.Action
        ? baseline.Series
        : [.. combos.Rules.Where(r => r.Id == baseline.Combo).SelectMany(r => r.Area).SelectMany(r => r.Segments).SelectMany(s => s.Steps).SelectMany(s => s.Series).Distinct()];

    private static string? ValidateState(ElementalState state) =>
        string.IsNullOrWhiteSpace(state.Id) || string.IsNullOrWhiteSpace(state.Text) ? "ID か名前がない"
        : string.IsNullOrWhiteSpace(state.Evidence) ? "補正の出典がない"
        : state.SharedTrait == 0 || state.SharedLevel <= 0 ? "相殺される特性の指定が正しくない"
        : state.Levels is not { Count: > 0 } || state.Levels.Any(l => l.Level <= 0 || l.Trait == 0 || l.Stacks <= 0 || l.Fire <= 0 || l.Ice <= 0) ? "レベルごとの補正が正しくない"
        : !state.Levels.Select(l => l.Level).SequenceEqual(state.Levels.Select(l => l.Level).Distinct().Order()) ? "レベルが低い順に並んでいない"
        : !state.Levels.Select(l => l.Stacks).SequenceEqual(Enumerable.Range(1, state.Levels.Count)) ? "スタック数が1から順に並んでいない"
        : null;

    private static string? ValidatePet(PetActor pet) =>
        string.IsNullOrWhiteSpace(pet.Id) || pet.Job <= 0 ? "ID かジョブがない"
        : string.IsNullOrWhiteSpace(pet.Evidence) ? "根拠がない"
        : pet.Estimates is null || pet.Estimates.Any(e => string.IsNullOrWhiteSpace(e.Id) || e.Factor is <= 0 or > 2 || e.MinimumLevel <= 0
            || string.IsNullOrWhiteSpace(e.Patch) || string.IsNullOrWhiteSpace(e.Source)) ? "概算の値、レベル、パッチ、出典のどれかが正しくない"
        : pet.Estimates.Select(e => e.Id).Distinct().Count() != pet.Estimates.Count ? "概算の出典が重複している"
        : null;

    private static string? ValidateTargetPet(RelativeTarget target, RelativeRule rule, IReadOnlyList<PetActor> pets)
    {
        static bool Bad(IReadOnlyList<PetAttack>? attacks) => attacks is null || attacks.Any(a => a.Action == 0 || string.IsNullOrWhiteSpace(a.Text));
        return target.Pet != null && !pets.Any(p => p.Id == target.Pet && rule.Jobs.All(j => j == p.Job)) ? "攻撃する存在の定義がない"
            : Bad(target.Orders) || target.Orders.Select(o => o.Text).Distinct().Count() != target.Orders.Count ? "指示で実行する攻撃の指定が正しくない"
            : (target.Orders.Count > 0 || target.Sequence != null) && target.Pet == null ? "攻撃する存在を指定していない"
            : target.Orders.Count > 0 && target.Sequence != null ? "指示と自動の攻撃を両方指定している"
            : target.Sequence is { } s && (s.Levels is not { Count: > 0 } || string.IsNullOrWhiteSpace(s.Evidence)
                || s.Levels.Any(l => l.Level <= 0 || l.Attacks is not { Count: > 0 } || Bad(l.Attacks) || l.Constraints is null || l.Constraints.Except(Declarable).Any())
                || !s.Levels.Select(l => l.Level).SequenceEqual(s.Levels.Select(l => l.Level).Distinct().Order())) ? "自動の攻撃の指定が正しくない"
            : null;
    }

    private static string? Validate(RelativeRule rule, ComboRuleSet combos, IReadOnlyList<ElementalState> states, IReadOnlyList<PetActor> pets)
    {
        var combo = rule.Baseline is { Kind: RelativeBaselineKind.Combo, Combo: { } id } ? combos.Rules.FirstOrDefault(r => r.Id == id) : null;
        var actionIds = rule.Actions?.SelectMany(s => s.Series ?? []).ToList() ?? [];
        return string.IsNullOrWhiteSpace(rule.Id) ? "ID がない"
            : rule.Jobs is not { Count: > 0 } ? "ジョブがない"
            : rule.Baseline is null ? "基準がない"
            : rule.Baseline.Kind == RelativeBaselineKind.Combo && combo == null ? "基準のコンボのルールがない"
            : rule.Baseline.Kind == RelativeBaselineKind.Combo && rule.Baseline.Series is not { Count: 0 } ? "基準がコンボのときは、技の系列を指定しない"
            : combo != null && rule.Jobs.Any(j => j != combo.Job) ? "基準のコンボのジョブが違う"
            : rule.Baseline.Kind == RelativeBaselineKind.Action && (rule.Baseline.Series is not { Count: > 0 } || rule.Baseline.Series.Contains(0u)) ? "基準の技の系列がない"
            : rule.Baseline.Kind == RelativeBaselineKind.Action && rule.Baseline.Combo != null ? "基準が技のときは、コンボを指定しない"
            : rule.Actions is not { Count: > 0 } || rule.Actions.Any(s => s.Series is not { Count: > 0 } || s.Series.Contains(0u)) ? "比べる技の系列がない"
            : actionIds.Distinct().Count() != actionIds.Count ? "比べる技が重複している"
            : rule.State != null && !states.Any(s => s.Id == rule.State && rule.Jobs.All(j => j == s.Job)) ? "属性状態の定義がない"
            : rule.State != null && rule.Baseline.Kind != RelativeBaselineKind.Action ? "属性状態の比較は、技を基準にする"
            : rule.Actions.Any(s => s.Instant is { } i && (i.Level <= 0 || i.Trait == 0)) ? "詠唱時間をなくす特性の指定が正しくない"
            : rule.State == null && rule.Actions.Any(s => s.Constraints?.Contains(RelativeConstraint.ChangesState) == true) ? "属性状態のないルールで、属性を変える技を指定している"
            // 属性状態のルールでは、基準がレベルで変わり、前の基準(ブリザラ)を比べる技にすることがある。そのレベルの基準の技自身は、計算のときに除く。
            : rule.State == null && actionIds.Intersect(BaselineActions(rule.Baseline, combos)).Any() ? "基準の技を比べる技に含めている"
            : rule.Actions.Any(s => s.After is null || s.After.Contains(0u) || s.After.Intersect(s.Series).Any()) ? "直前に使う技の指定が正しくない"
            : rule.Actions.Any(s => s.Omitted is null || s.Omitted.Any(o => o.Series is not { Count: > 0 } || o.Series.Contains(0u) || o.Requires == 0)) ? "含めない追加攻撃の指定が正しくない"
            : rule.Actions.Any(s => s.Constraints is null || s.Constraints.Except(Declarable).Any()) ? "ルールに書けない前提を指定している"
            : string.IsNullOrWhiteSpace(rule.Evidence) ? "基準とみなす根拠がない"
            : rule.Actions.Select(s => ValidateTargetPet(s, rule, pets)).FirstOrDefault(p => p != null);
    }
}
