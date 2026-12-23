// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.CodeDom.Compiler;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Effects;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;

/// <summary>説明文から得られる解析結果を、原文を含まない形にまとめたもの。構造化データから組み立てた文が、原文と同じ結果になるかを確かめる。</summary>
internal sealed class Signature(HitTotalSet hitTotals, IReadOnlyDictionary<uint, ActionFacts> all, IReadOnlyList<string> ruleTexts, IReadOnlyList<string> prefixes)
{
    private static readonly RangeEffectMap Map = RangeEffectMap.LoadEmbedded();
    private static readonly AreaResolver Areas = new(CorrectionSet.LoadEmbedded());
    private static readonly SustainedResolver Sustained = new(SustainedEffectSet.LoadEmbedded());

    /// <summary>コンボ、比較、継続効果などが、説明文の行に直接当てはめる式。効果の分類と威力の解析の式は、結果そのものを比べる。</summary>
    private static readonly Regex[] Patterns = [.. typeof(PotencyParser).Assembly.GetTypes()
        .Where(t => t.Namespace is "ActionLens.Core.Combos" or "ActionLens.Core.Comparison" or "ActionLens.Core.Healing" or "ActionLens.Core.Sustained")
        .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
        .Where(m => m.ReturnType == typeof(Regex) && m.GetParameters().Length == 0 && m.GetCustomAttribute<GeneratedCodeAttribute>() != null)
        .Select(m => (Regex)m.Invoke(null, null)!)

        // 割合と範囲の語句は、継続効果などの行だけで使われる。その結果は Sustained で比べる。
        .Where(r => r.ToString() is not (@"by (?<v>\d+)%" or "who enter|designated area"))

        // 追加効果の中身は、下の規則の語句と合わせて比べる。
        .Where(r => !r.ToString().EndsWith("(?<body>.+)$", StringComparison.Ordinal))
        .Append(new(@"(?:HP recover|healing (?:magic )?potency|damage dealt).*by (?<v>\d+)%"))

        // 名前を組み立てて照合する行(ゲージの消費、付与する状態、コンボの条件)。
        .Append(new(@"Grants (?<n>a stack of |\d+ stacks of )?(?<s>[A-Z][\w']*(?: (?:of |the )?[A-Z][\w']*)*)"))
        .Append(new("^Combo Action: (?<s>.*)"))

        // 式を使わずに、文字列のまま探している語句。
        .Append(new("Orders faerie to execute")).Append(new("Orders Seraph to execute|If Seraph is summoned, orders her to execute"))
        .Append(new("who enter|designated area"))
        

        // バリアの基準になる最大HPの持ち主は、割合のバリアの行だけで調べる。
        .Append(new(@"(?=.*barrier).*(?<who>target's|your) maximum HP")).Append(new(@"(?=.*barrier)(?=.*maximum HP).*party member"))
        .Append(new(@"^Cure Potency: (?<v>\d+) for every remaining stack"))
        .OrderBy(r => r.ToString(), StringComparer.Ordinal)];

    /// <summary>分岐の境目になる値の前後と、最初と最後のレベル。</summary>
    public static IReadOnlyList<int> Levels(string text) => [.. Regex.Matches(text, @"\[gnum72\D+(\d+)\]")
        .SelectMany(m => new[] { int.Parse(m.Groups[1].Value) - 1, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[1].Value) + 1 })
        .Append(1).Append(100).Where(l => l is >= 1 and <= 100).Distinct().Order()];

    public static IReadOnlyList<int> Jobs(string text, int job) => [.. Regex.Matches(text, @"\[gnum68\D+(\d+)\]")
        .Select(m => int.Parse(m.Groups[1].Value)).Append(job).Append(0).Distinct().Order()];

    private readonly Regex[] rulePatterns = [.. ruleTexts.SelectMany(RulePatterns)];

    private static Regex[] RulePatterns(string t) =>
    [
        // 行の全体に当てはめる規則と、追加効果の中身に当てはめる規則がある。
        new Regex("^(?:(?<kind>Additional Effect|Combo Bonus): )?" + Regex.Escape(t).Replace(@"\{n}", @"(?<n>\d+)", StringComparison.Ordinal).Replace(@"\{\*}", ".*", StringComparison.Ordinal) + @"\.?$"),
        new Regex($@"Grants (?:a stack of |\d+ stacks of )?{Regex.Escape(t)}(?!\w)"),
        new Regex($@"^(?<kind>Additional Effect|Combo Bonus): (?:Grants|(?<c>\d+)% chance of (?:granting|becoming)) {Regex.Escape(t)}(?=$|[,.])"),
    ];

    /// <summary>規則の語句と、その語句を含むかを先に調べる文字列。</summary>
    private readonly (string Part, Regex[] Patterns)[] rulesByPart = [.. ruleTexts.Select(t =>
        (Regex.Split(t, @"\{n}|\{\*}").MaxBy(p => p.Length)!, RulePatterns(t)))];

    private readonly (string Name, Regex Pattern)[] knownNames = [.. ruleTexts.Where(t => !t.Contains('{') && IsName(t)).Distinct().Select(n => (n, new Regex($@"(?<!\w){Regex.Escape(n)}(?!\w| [IVX]+\b)")))];

    private readonly HitTotalData[] totals = [.. all.Keys.Select(hitTotals.Find).OfType<HitTotalData>()];

    /// <summary>「○○ Effect: …」の行がある状態。付与する行から、受ける側や条件を引き継ぐ。</summary>
    private readonly HashSet<string> described = [.. all.Values.SelectMany(f => Regex.Matches(
        Regex.Replace(f.EnglishDescription, @"<(?:edge)?colortype\(\d+\)>", ""), @"([A-Z][\w' -]*?)(?:/[\w' -]+)? Effect: ").Select(m => m.Groups[1].Value)).Where(n => n != "Additional")];

    public IReadOnlyList<string> Described(string line) => [.. described.Where(n => line.Contains(n, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>「damage」のような、規則の種類を表す普通の語は、名前として扱わない。</summary>
    private static bool IsName(string text) => text.Length > 0 && char.IsUpper(text[0]) && !text.StartsWith("Grants ", StringComparison.Ordinal);

    /// <summary>行に出てくる、規則が使う名前。</summary>
    public IEnumerable<string> KnownNames(string line) =>
        knownNames.Where(n => line.Contains(n.Name, StringComparison.Ordinal) && n.Pattern.IsMatch(line)).Select(n => n.Name);

    /// <summary>1行だけの解析結果。前後の行への影響も含めて比べるため、値や継続時間の行を続けたときの結果も入れる。</summary>
    public IReadOnlyList<string> LineKey(string line, IReadOnlyList<string> names)
    {
        const string Attack = "Deals wind damage with a potency of 9.\n";
        const string Heal = "Restores target's HP.\nCure Potency: 9\n";
        PotencyProfile Parse(string text) => PotencyParser.Parse(0, text, 0, 100, totals.FirstOrDefault(h => h.ExpectedLines.Contains(line)));
        string Json(object value) => JsonSerializer.Serialize(value, Options);
        string Values(string text) => Parse(text) is var p ? Json(new { p.Components, Reasons = p.Unsupported.Select(u => u.Reason) }) : "";

        var alone = Parse(line);
        var detected = EffectClassifier.Detect(alone);
        string[] texts = [line, .. Parse(Attack + line).Components.Select(c => c.Condition?.Text).OfType<string>()];
        return
        [
            "値 " + Values(Attack + line + "\nPotency: 1\nDuration: 3s"),
            "回復 " + Values(Heal + line + "\nCure Potency: 1\nDuration: 3s"),
            "回数 " + Values(line + "\n2 Steps: 5"),
            "段階 " + Values("Potency varies with number of steps.\n" + line),
            "継続 " + Values(line + "\nDuration: 3s"),
            "効果 " + Json(detected),
            "付加効果の説明 " + (Regex.Match(line, "^(?<n>[^:.]+?) Effect: ") is { Success: true } named
                ? Json(EffectClassifier.Detect(Parse($"Additional Effect: Grants {named.Groups["n"].Value}\n{line}"))) : ""),
            "付与先 " + Json(EffectClassifier.Detect(Parse(line + "\nRestores HP when the effect expires")).Where(e => e.Kind == EffectKind.Heal)),
            "移動 " + Json(MovementDetector.Detect(alone, detected) is { } m ? m : (object)""),
            "付与 " + Json(names.Select(n => EffectClassifier.Detect(Parse($"{line}\n{n} Effect: Reduces damage taken by 10%\n{n} Effect: Gradually restores HP"))
                .Where(e => e.Kind is EffectKind.DamageTakenDown or EffectKind.HealOverTime).Select(e => new { e.Kind, e.Tier, e.Recipient, e.IsConditional, e.Trigger }))),
            "時間 " + Json(Sustained.Resolve(Parse(line + "\nPotency: 1\nCure Potency: 1\nDuration: 3s"))),
            "先頭 " + string.Join("|", prefixes.Where(p => line.StartsWith(p, StringComparison.Ordinal))),
            "名前 " + string.Join("|", KnownNames(line)),
            "照合 " + string.Join("\n", Patterns.Select((p, i) => Match(p, i, line)).OfType<string>()
                .Concat(texts.SelectMany((text, at) => rulesByPart.Where(r => text.Contains(r.Part, StringComparison.Ordinal))
                    .SelectMany(r => r.Patterns.Select((p, i) => Match(p, i, text) is { } found ? $"{at}:{r.Part}:{found}" : null)).OfType<string>()))),
            "語句 " + string.Join("|", (detected.Count == 0 ? ["weaponskill"] : new[] { "nearby enemies", "nearby party members", "When casting ", "weaponskill" }).Where(t => line.Contains(t, StringComparison.Ordinal))
                .Concat(detected.Count == 0 ? [] : Regex.Matches(line, @"within (?:a radius of )?(\d+) yalms").Select(m => m.Value.Replace("a radius of ", "", StringComparison.Ordinal)))
                .Concat(hitTotals.Grants.SelectMany(g => g.ActionIds.Where(all.ContainsKey).Select(id => $"{all[id].EnglishName} will strike the selected target {PotencyParser.CountWord(g.Hits)} times"))
                    .Where(t => line.Contains(t, StringComparison.Ordinal)))),
        ];
    }

    /// <summary>原文と候補の解析結果を、分岐の境目のすべてのレベルとジョブで比べ、違う項目を返す。</summary>
    public IReadOnlyList<string> Differences(ActionFacts facts, IReadOnlyList<int> jobs, string candidate)
    {
        var text = facts.EnglishDescription;

        // 規則が根拠にする名前のうち、原文にあるものだけを照合する。式は使い回す。
        Regex[] names = [.. ruleTexts.Where(t => !t.Contains('{')).Where(n => IsName(n) && text.Contains(n, StringComparison.Ordinal))
            .Distinct().Select(n => new Regex($@"(?<!\w){Regex.Escape(n)}(?!\w| [IVX]+\b)"))];
        var cases = jobs.SelectMany(j => Levels(text).Select(l => (Job: j, Level: l)))
            .Select(c => (c.Job, c.Level, Text: ActionLens.Core.Text.DescriptionMacroEvaluator.Evaluate(text, c.Job, c.Level).Text)).ToList();
        Regex[] rules = [.. rulePatterns.Where(r => cases.Any(c => c.Text.Split('\n').Any(l => r.IsMatch(l))
            || PotencyParser.Parse(facts.Id, text, c.Job, c.Level, hitTotals.Find(facts.Id)).Components.Any(x => x.Condition is { } condition && r.IsMatch(condition.Text))))];
        var result = new List<string>();
        foreach (var (job, level, _) in cases)
        {
            var expected = JsonSerializer.SerializeToNode(At(facts, job, level, names, rules), Options)!.AsObject();
            var actual = JsonSerializer.SerializeToNode(At(facts with { EnglishDescription = candidate }, job, level, names, rules), Options)!.AsObject();
            result.AddRange(expected.Where(e => !JsonNode.DeepEquals(e.Value, actual[e.Key]))
                .Select(e => $"job {job} Lv{level} {e.Key}: 実データ {e.Value?.ToJsonString()} / 公開用 {actual[e.Key]?.ToJsonString()}"));
        }

        return result;
    }

    /// <summary>読み取り元の文を除き、条件の文は <see cref="Strip"/> でそろえてから書き出す。</summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new ConditionConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                info =>
                {
                    foreach (var property in info.Properties.Where(p => p.Name is nameof(PotencyComponent.SourceLine) or nameof(DetectedEffect.SourceText)).ToList())
                    {
                        info.Properties.Remove(property);
                    }
                },
            },
        },
    };

    private sealed class ConditionConverter : JsonConverter<PotencyCondition>
    {
        public override PotencyCondition Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, PotencyCondition value, JsonSerializerOptions options) =>
            writer.WriteStringValue($"{value.Kind}:{Strip(value)}");
    }

    private object At(ActionFacts facts, int job, int level, IReadOnlyList<Regex> names, IReadOnlyList<Regex> rules)
    {
        var profile = PotencyParser.Parse(facts.Id, facts.EnglishDescription, job, level, hitTotals.Find(facts.Id));
        var repository = new PotencyRepository(new Catalog(all, facts), hitTotals);
        var effects = new RangeEffectResolver(Map, Areas, repository).Resolve(Areas.Resolve(facts.Area, level), profile);
        return new
        {
            Conditions = profile.Components.Select(c => c.Condition?.Text).OfType<string>()
                .SelectMany(t => rules.Select((r, i) => r.Match(t) is { Success: true } m ? $"{i}:{m.Groups["n"].Value}" : null)).OfType<string>(),
            Components = profile.Components,
            Unsupported = profile.Unsupported.Select(l => l.Reason),
            profile.Status,
            Detected = effects.Detected,
            effects.Ranges, effects.FollowUp, effects.Supplements,
            effects.Movement,
            Sustained = Sustained.Resolve(profile),
            Matches = profile.Lines.SelectMany(line => Patterns.Concat(rules).Select((p, i) => Match(p, i, line.Text))).OfType<string>(),
            Named = names.Select((n, i) => (n, i)).Where(x => x.n.IsMatch(profile.EvaluatedDescription)).Select(x => x.i),
            Weaponskill = profile.EvaluatedDescription.Contains("weaponskill", StringComparison.Ordinal),
            Granted = hitTotals.Grants.Where(g => g.SourceActionId == facts.Id).SelectMany(g => g.ActionIds
                .Where(id => all.TryGetValue(id, out var target) && profile.EvaluatedDescription.Contains(
                    $"{target.EnglishName} will strike the selected target {PotencyParser.CountWord(g.Hits)} times", StringComparison.Ordinal))),
        };
    }

    /// <summary>条件が文のままなら、その中の名前と数値だけを比べる。短い条件(状態や技の名前など)は、そのまま比べる。</summary>
    private static string Strip(PotencyCondition condition) => condition.Text.Split(" via ") is [_, var names] ? names : Names(condition.Text);

    private static string Names(string text) => text.Split(' ').Length <= 5 ? text
        : string.Join("|", Regex.Matches(text, @"\b[A-Z][\w'-]*(?: [A-Z][\w'-]*)*|\d+").Select(m => m.Value).Distinct());

    private static string? Match(Regex pattern, int index, string line) => pattern.Match(line) is { Success: true } m
        ? $"{index}:{string.Join("|", m.Groups.Values.Skip(1).Where(g => g.Success && g.Name != "body").Select(g => g.Name + "=" + Names(g.Value)))}"
        : null;

    private sealed class Catalog(IReadOnlyDictionary<uint, ActionFacts> all, ActionFacts changed) : IActionCatalog
    {
        public ActionFacts? Find(uint actionId) => actionId == changed.Id ? changed : all.GetValueOrDefault(actionId);
    }
}
