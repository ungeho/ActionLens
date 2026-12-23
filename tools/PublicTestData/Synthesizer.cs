// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ActionLens.Core.Text;

/// <summary>1つの条件(ジョブとレベル)での1行。</summary>
internal sealed record PlainLine(string? Label, string Template, IReadOnlyList<string> Names, IReadOnlyList<string> Numbers)
{
    /// <summary>レベルで数値だけが変わる行を、同じ行とみなすための識別子。</summary>
    public string Identity => Template.StartsWith("noise.", StringComparison.Ordinal) && Names.Count == 0 ? "noise" : $"{Label}|{Template}|{string.Join('|', Names)}";
}

/// <summary>
/// 実際の説明文の各行について、解析結果が同じになる自作の文型と、そこに入れる名前・数値を探す。
/// 文は写さない。どの文型でも同じ結果にならない行は、文型を追加できるように報告する。
/// </summary>
internal sealed partial class Synthesizer(Signature signature)
{
    private static readonly string[] Noise = [.. TestDescriptions.Templates.Keys.Where(k => k.StartsWith("noise.", StringComparison.Ordinal) && !k.StartsWith("noise.names", StringComparison.Ordinal))];

    /// <summary>名前のほかに、文型の {A} に入れる語。</summary>
    private static readonly string[] Words =
    [
        "unaspected", "physical", "fire", "ice", "wind", "earth", "lightning", "water",
        "twofold", "threefold", "fourfold", "fivefold", "sixfold", "sevenfold", "eightfold", "three", "two", "raptor", "coeurl", "opo-opo",
    ];

    private static readonly (string Id, int Names, int Numbers)[] Shapes = [.. TestDescriptions.Templates.Select(t =>
    {
        var slots = TestDescriptions.SlotRegex().Matches(t.Value);
        return (Id: t.Key, Names: slots.Where(m => m.Groups["s"].Success).Select(m => m.Value).Distinct().Count(), Numbers: slots.Where(m => m.Groups["n"].Success).Select(m => m.Value).Distinct().Count());
    }).OrderBy(s => Rank(s.Id))];

    /// <summary>一般的な文型から試し、特殊な文型は、ほかに合うものがないときだけ使う。</summary>
    private static int Rank(string id) => id.Split('.')[0] switch
    {
        "noise" or "note" or "value" or "seconds" or "name" or "positional" or "grants" => 0,
        "attack" or "critical" or "criticalDirect" or "damage" or "damageAsCritical" or "damagePlain" or "multi" or "ally" => 1,
        "mix" or "when" or "trigger" => 3,
        _ => 2,
    };

    private readonly ConcurrentDictionary<string, PlainLine?> found = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> frequent = new(StringComparer.Ordinal);

    /// <summary>同じ結果になる文型がなかった行。</summary>
    public IReadOnlyList<string> Missing => [.. found.Where(f => f.Value == null).Select(f => f.Key).Order(StringComparer.Ordinal)];

    public static string Shape(string line) => NumberRegex().Replace(CapitalRegex().Replace(line, "N"), "#");

    public PlainLine Line(string line, int index)
    {
        var result = found.GetOrAdd(line, Find) ?? new(null, Noise[0], [], []);

        // 関係のない文は、同じものばかりにならないように位置で変える。
        return result.Template == Noise[0] ? result with { Template = Noise[index % Noise.Length] } : result;
    }

    private PlainLine? Find(string line)
    {
        var match = LabelRegex().Match(line);
        var label = match.Success ? match.Groups["label"].Value : null;
        var body = match.Success ? match.Groups["body"].Value : line;
        var probes = signature.Described(line);
        var key = signature.LineKey(line, probes);
        var names = Names(body);
        var numbers = NumberRegex().Matches(body).Select(m => m.Value).ToList();

        // 同じ形の行で使った文型から試す。
        var shape = Shape(line);
        var order = Shapes.Where(s => s.Numbers <= numbers.Count && s.Names <= names.Count);
        if (frequent.TryGetValue(shape, out var first))
        {
            order = order.OrderBy(s => s.Id != first);
        }

        foreach (var (id, nameCount, numberCount) in order)
        {
            foreach (var chosenNames in Choose(names, nameCount))
            {
                foreach (var chosenNumbers in Choose(numbers.Select((n, i) => (n, i, i + 1)).ToList(), numberCount))
                {
                    // 見出しに意味がない行は、見出しも残さない。
                    foreach (var kept in label == null ? [null] : id.StartsWith("noise.", StringComparison.Ordinal) ? new string?[] { null } : [label])
                    {
                        var text = TestDescriptions.WritePlain(kept, id, chosenNames, chosenNumbers);
                        if (signature.LineKey(text, probes).SequenceEqual(key))
                        {
                            frequent.TryAdd(shape, id);
                            return new(kept, id, chosenNames, chosenNumbers);
                        }
                    }
                }
            }
        }

        return null;
    }

    /// <summary>最も近い文型と、その違い。文型を追加するときに使う。</summary>
    public string Explain(string line)
    {
        var probes = signature.Described(line);
        var neutral = signature.LineKey(TestDescriptions.Templates[Noise[0]], probes);
        return string.Join("\n", signature.LineKey(line, probes).Where((k, i) => k != neutral[i]).Select(k => "    " + Regex.Replace(k, "\"(?:Hits|\\w+)\":(?:null|false|0|1)(?=[,}]),?|\"(?:Actor|Variance|Modifiers|Component)\":", "")));
    }

    private List<(string Text, int Start, int End)> Names(string body)
    {
        var spans = new List<(string Text, int Start, int End)>();
        void Add(string text)
        {
            for (var at = body.IndexOf(text, StringComparison.Ordinal); at >= 0; at = body.IndexOf(text, at + 1, StringComparison.Ordinal))
            {
                spans.Add((text, at, at + text.Length));
            }
        }

        foreach (var name in signature.KnownNames(body))
        {
            Add(name);
        }

        // 「状態: 種類」の形の名前。
        foreach (Match name in StateRegex().Matches(body))
        {
            spans.Add((name.Value, name.Index, name.Index + name.Length));
        }

        // 文の最初の動詞は、名前に含めない。
        foreach (var name in CapitalRegex().Matches(body).Select(m => VerbRegex().Replace(m.Value, "")).Where(n => n.Length > 0))
        {
            Add(name);
        }

        // 「A or B」「A, B, and C」のような名前の並び。
        foreach (var list in ListRegex().Matches(body).Select(m => VerbRegex().Replace(m.Value, "")).Where(l => l.Split(' ').Length <= 8))
        {
            Add(list);
        }

        spans.AddRange(Words.SelectMany(w => Regex.Matches(body, $@"(?<![\w-]){w}(?![\w-])").Select(m => (w, m.Index, m.Index + w.Length))));
        return [.. spans.Distinct().OrderBy(s => s.Start).ThenByDescending(s => s.End)];
    }

    /// <summary>元の順のまま、重ならないように count 個を選ぶ。</summary>
    private static IEnumerable<IReadOnlyList<string>> Choose(IReadOnlyList<(string Text, int Start, int End)> all, int count, int from = 0, int position = 0)
    {
        if (count == 0)
        {
            yield return [];
            yield break;
        }

        for (var i = from; i < all.Count; i++)
        {
            if (all[i].Start < position)
            {
                continue;
            }

            foreach (var rest in Choose(all, count - 1, i + 1, all[i].End))
            {
                yield return [all[i].Text, .. rest];
            }
        }
    }

    /// <summary>条件ごとの行を1つの並びにまとめ、レベルとジョブで変わる数値と表示を、分岐として表す。</summary>
    public static IReadOnlyList<TestLine> Merge(IReadOnlyList<(int Job, int Level, IReadOnlyList<PlainLine> Lines)> cases)
    {
        var merged = new List<(PlainLine Line, Dictionary<(int, int), IReadOnlyList<string>> Values)>();
        foreach (var (job, level, lines) in cases)
        {
            // 最長の共通部分をそろえ、残りをその間に入れる。
            var length = new int[merged.Count + 1, lines.Count + 1];
            for (var i = merged.Count - 1; i >= 0; i--)
            {
                for (var j = lines.Count - 1; j >= 0; j--)
                {
                    length[i, j] = merged[i].Line.Identity == lines[j].Identity ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);
                }
            }

            var next = new List<(PlainLine Line, Dictionary<(int, int), IReadOnlyList<string>> Values)>();
            int a = 0, b = 0;
            while (a < merged.Count || b < lines.Count)
            {
                if (a < merged.Count && b < lines.Count && merged[a].Line.Identity == lines[b].Identity)
                {
                    merged[a].Values[(job, level)] = lines[b++].Numbers;
                    next.Add(merged[a++]);
                }
                else if (b == lines.Count || (a < merged.Count && length[a + 1, b] >= length[a, b + 1]))
                {
                    next.Add(merged[a++]);
                }
                else
                {
                    next.Add((lines[b], new() { [(job, level)] = lines[b].Numbers }));
                    b++;
                }
            }

            merged = next;
        }

        return [.. merged.Select(m => new TestLine(m.Line.Label, m.Line.Template, m.Line.Names,
            [.. m.Line.Numbers.Select((_, i) => Vary(cases, c => m.Values.TryGetValue(c, out var numbers) ? numbers[i] : null))],
            Vary(cases, c => m.Values.ContainsKey(c) ? "1" : "0")))];
    }

    /// <param name="value">その条件での値。行がなく、値が決まらなければ null。</param>
    private static Varying Vary(IReadOnlyList<(int Job, int Level, IReadOnlyList<PlainLine> Lines)> cases, Func<(int, int), string?> value)
    {
        var jobs = new SortedDictionary<int, SortedDictionary<int, string>>();
        foreach (var job in cases.GroupBy(c => c.Job).OrderBy(g => g.Key))
        {
            var levels = job.OrderBy(c => c.Level).Select(c => (c.Level, Value: value((c.Job, c.Level)))).Where(x => x.Value != null).ToList();
            var steps = new SortedDictionary<int, string>();
            foreach (var (level, now) in levels)
            {
                if (steps.Count == 0 || steps.Values.Last() != now)
                {
                    steps[steps.Count == 0 ? 1 : level] = now!;
                }
            }

            if (steps.Count > 0)
            {
                jobs[job.Key] = steps;
            }
        }

        // 行がないジョブの値は使われない。ほかのジョブと同じなら、指定を省く。
        jobs.TryAdd(0, jobs.First().Value);
        foreach (var job in jobs.Keys.Where(j => j != 0).ToList())
        {
            if (jobs[job].SequenceEqual(jobs[0]))
            {
                jobs.Remove(job);
            }
        }

        return new(jobs);
    }

    [GeneratedRegex(@"^(?<label>[^:.,※]{1,60}): (?<body>.+)$")]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"\d[\d,]*")]
    private static partial Regex NumberRegex();

    [GeneratedRegex("^(?:All|Also|Can|Counters|Creates?|Deals|Delivers|Dispels|Draws|Drops|Effect|Executing|Executes|Extends|Grants|Inflicts|Increases|Lowers|Next|Orders|Party|Potency|Reduces|Removes|Requires|Restores|Rushes|Sharpens|Summons|Triggers|Upon|Waiting|When|While)\\b(?: (?:the|of|to|in)\\b)* ?")]
    private static partial Regex VerbRegex();

    private const string Name = @"[A-Z][\w'-]*(?:(?: of the| of| the| to| in)? [A-Z][\w'-]*)*";

    [GeneratedRegex(Name)]
    private static partial Regex CapitalRegex();

    [GeneratedRegex(@"[A-Z]\w+ [A-Z]\w+: [A-Z]\w+")]
    private static partial Regex StateRegex();

    [GeneratedRegex($@"{Name}(?:(?:, and |, or |, | and | or ){Name})+")]
    private static partial Regex ListRegex();
}
