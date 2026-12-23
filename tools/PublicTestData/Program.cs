// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

// 使い方: PublicTestData <実データのフォルダー(local-data/<版>)> <出力するファイル(tests/ActionLens.Core.Tests/Data/test_actions_<版>.json)>
//         PublicTestData render <構造化データのファイル> <書き出すフォルダー>
//         PublicTestData explain <実データのフォルダー> <実データの1行> <文型から作った1行>
//         PublicTestData check <official_texts.txt> <調べるファイルかフォルダー>...
// 公式の説明文を解析した結果と同じ結果になる、自作の文型と名前・数値の組を探し、構造化データとして書き出す。文は書き出さない。
using System.Collections.Concurrent;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Potency;
using ActionLens.Core.Text;

Console.OutputEncoding = Encoding.UTF8;
if (args is ["check", var texts, .. var paths] && paths.Length > 0)
{
    return Check(texts, paths);
}

// 構造化データから、テストと同じ説明文を組み立てて書き出す。内容を目で確かめるときと、公式の説明文との一致を調べるときに使う。
if (args is ["render", var structured, var target])
{
    var data = File.ReadAllText(structured);
    Directory.CreateDirectory(target);
    foreach (var name in JsonNode.Parse(data)!["files"]!.AsObject().Select(f => f.Key))
    {
        File.WriteAllText(Path.Combine(target, name), TestDescriptions.Render(data, name));
    }

    return 0;
}

// 文型を追加するときに、実データの1行と、文型から作った1行の解析結果の違いを調べる。
var explained = args is ["explain", _, _, _] ? args : null;
args = explained is [_, var folder, ..] ? [folder, ""] : args;
if (args.Length != 2)
{
    Console.Error.WriteLine("使い方: PublicTestData <実データのフォルダー> <出力するファイル>、または PublicTestData check <official_texts.txt> <調べる場所>...");
    return 2;
}

var files = Directory.GetFiles(args[0], "*_source_*.json").Order(StringComparer.Ordinal)
    .Select(f => (Name: Path.GetFileName(f), Root: JsonNode.Parse(File.ReadAllText(f))!.AsObject())).ToList();
var items = files.SelectMany(f => f.Root["actions"]!.AsArray().Select(a => a!.AsObject())).ToList();
ActionFacts Facts(JsonObject item) => item["facts"]!.Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!;
int Job(JsonObject item) => item["job"]?.GetValue<int>() ?? 24;

var all = new Dictionary<uint, ActionFacts>();
foreach (var facts in items.Select(Facts))
{
    if (all.TryGetValue(facts.Id, out var other) && other.EnglishDescription != facts.EnglishDescription)
    {
        Console.Error.WriteLine($"{facts.Id}: ファイルによって説明文が違う。実データを1つの版から作り直すこと");
        return 1;
    }

    all[facts.Id] = facts;
}

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "ActionLens.slnx")))
{
    root = root.Parent;
}

// 比較やコンボなどの規則が、説明文と照合する語句。規則のデータにある文字列をすべて候補にする。
IEnumerable<string> Strings(JsonNode? node) => node switch
{
    JsonObject o => o.SelectMany(p => Strings(p.Value)),
    JsonArray a => a.SelectMany(Strings),
    JsonValue v when v.TryGetValue<string>(out var text) => [text],
    _ => [],
};
var ruleTexts = new[] { "range-effects", "combo-rules", "comparison-rules", "relative-potency-rules" }
    .SelectMany(n => Strings(JsonNode.Parse(File.ReadAllText(Path.Combine(root!.FullName, "src/ActionLens.Core/Data", n + ".json")))))
    .Where(t => Regex.IsMatch(t, "^[ -~]*[A-Za-z]{3}[ -~]*$"))
    // 技の説明文どうしで照合する、付与される状態の名前(「Can only be executed when X.」と「Grants X」)。
    .Concat(all.Values.SelectMany(f => Regex.Matches(Regex.Replace(f.EnglishDescription, "<(?:edge)?colortype\\(\\d+\\)>", ""),
        @"Can only be executed (?:while under the effect of|when) (?<s>[^.<]+?)\.")).Select(m => m.Groups["s"].Value).Where(n => n.Split(' ').Length <= 8))
    .Distinct().ToList();
// 効果中に別の攻撃が加わる規則では、その攻撃の説明文に出てくる技の名前も照合する。
IEnumerable<uint> Numbers(JsonNode? node) => node switch
{
    JsonObject o => o.SelectMany(p => Numbers(p.Value)),
    JsonArray a => a.SelectMany(Numbers),
    JsonValue v when v.TryGetValue<uint>(out var number) => [number],
    _ => [],
};
ruleTexts = [.. ruleTexts.Concat(new[] { "combo-rules", "comparison-rules" }
    .SelectMany(n => JsonNode.Parse(File.ReadAllText(Path.Combine(root!.FullName, "src/ActionLens.Core/Data", n + ".json")))!["rules"]!.AsArray())
    .Where(r => r!["extras"] is JsonArray { Count: > 0 } || r["practical"]?["extras"] is JsonArray { Count: > 0 }).SelectMany(Numbers).Where(all.ContainsKey).Select(id => all[id].EnglishName)).Distinct()];

// 継続時間を読む行の先頭の語句。
var prefixes = Regex.Matches(File.ReadAllText(Path.Combine(root!.FullName, "src/ActionLens.Core/Data/sustained-effects.json")), "\"durationAfterLine\": \"(?<p>[^\"]+)\"")
    .Select(m => m.Groups["p"].Value).ToList();
var signature = new Signature(HitTotalSet.LoadEmbedded(), all, ruleTexts, prefixes);

if (explained is [_, _, var actualLine, var candidateLine])
{
    foreach (var (actualKey, candidateKey) in signature.LineKey(actualLine, []).Zip(signature.LineKey(candidateLine, [])).Where(k => k.First != k.Second))
    {
        Console.WriteLine($"実データ {actualKey}\n文型     {candidateKey}");
    }

    return 0;
}

var synthesizer = new Synthesizer(signature);
var problems = new ConcurrentBag<string>();
var actions = items.GroupBy(i => Facts(i).Id).OrderBy(g => g.Key).AsParallel().AsOrdered().Select(group =>
{
    var facts = all[group.Key];
    var levels = Signature.Levels(facts.EnglishDescription);
    var jobs = group.SelectMany(i => Signature.Jobs(facts.EnglishDescription, Job(i))).Distinct().Order().ToList();

    // 改行が続くだけの空の行は、解析では無視される。
    IReadOnlyList<string> Split(string text, int job, int level) => [.. DescriptionMacroEvaluator.Evaluate(text, job, level).Text
        .Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];
    var english = Synthesizer.Merge([.. jobs.SelectMany(j => levels.Select(l =>
        (j, l, (IReadOnlyList<PlainLine>)[.. Split(facts.EnglishDescription, j, l).Select((line, i) => synthesizer.Line(line, i + (int)facts.Id))])))]);
    if (signature.Differences(facts, jobs, TestDescriptions.Write(english)) is { Count: > 0 } differences)
    {
        problems.Add($"{facts.Id} {facts.EnglishName}: {string.Join("\n    ", differences.DistinctBy(d => d.Split(' ')[3]).Take(3))}");
    }

    var action = new JsonObject
    {
        ["nameJa"] = group.First()["nameJa"]!.DeepClone(),
        ["facts"] = Without(group.First()["facts"]!.AsObject(), "englishDescription"),
        ["en"] = TestDescriptions.ToJson(english),
    };

    // 日本語は、数値の照合に使う値(威力、回復力、減衰)だけを取り出し、自作の文にする。
    if (group.Select(i => i["descriptionJa"]?.GetValue<string>()).FirstOrDefault(d => d != null) is { } original)
    {
        var japanese = Synthesizer.Merge([.. jobs.SelectMany(j => levels.Select(l =>
            (j, l, (IReadOnlyList<PlainLine>)[.. JapaneseValues.Read(DescriptionMacroEvaluator.Evaluate(original, j, l).Text)])))]);
        action["ja"] = TestDescriptions.ToJson(japanese);
        foreach (var level in levels)
        {
            var profile = PotencyParser.Parse(facts.Id, facts.EnglishDescription, 24, level);
            if (!CrossLanguageCheck.Compare(profile, original).SequenceEqual(CrossLanguageCheck.Compare(profile, TestDescriptions.Write(japanese))))
            {
                problems.Add($"{facts.Id} {facts.EnglishName}: 日本語の照合の結果が違う(Lv{level})");
            }
        }
    }

    return action;
}).ToList();

foreach (var shape in synthesizer.Missing.GroupBy(Synthesizer.Shape))
{
    Console.WriteLine($"文型がない({shape.Count()} 行): {shape.First()}\n{synthesizer.Explain(shape.First())}");
}

foreach (var problem in problems.Order(StringComparer.Ordinal))
{
    Console.WriteLine("解析結果が違う: " + problem);
}

var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var text = new StringBuilder("{\n\"schemaVersion\":1,\n\"gameVersion\":").Append(files[0].Root["gameVersion"]!.ToJsonString()).Append(",\n\"files\":{\n");
text.AppendJoin(",\n", files.Select(f => $"\"{f.Name}\":[\n" + string.Join(",\n", f.Root["actions"]!.AsArray().Select(a =>
{
    var row = new JsonObject { ["id"] = Facts(a!.AsObject()).Id };
    if (a!["job"] is { } job)
    {
        row["job"] = job.DeepClone();
    }

    if (a["descriptionJa"] != null)
    {
        row["ja"] = true;
    }

    return row.ToJsonString();
})) + "]"));
text.Append("},\n\"actions\":[\n").AppendJoin(",\n", actions.Select(a => a.ToJsonString(options))).Append("\n]}\n");
File.WriteAllText(args[1], text.ToString());
Console.WriteLine($"{actions.Count} 件。文型がない行 {synthesizer.Missing.Count}、解析結果が違う技 {problems.Count}");
return problems.IsEmpty && synthesizer.Missing.Count == 0 ? 0 : 1;

static JsonObject Without(JsonObject source, string key)
{
    var copy = source.DeepClone().AsObject();
    copy.Remove(key);
    return copy;
}

// 公式の説明文と続けて一致する文が残っていないかを調べる。短い決まり文句は許し、上限を超えたものを失敗にする。
static int Check(string texts, string[] paths)
{
    const int MaximumWords = 15;
    const int MaximumCharacters = 24;
    var official = new OfficialText();
    foreach (var line in File.ReadLines(texts))
    {
        official.Add(line);
    }

    string[] skipped = [".git", "bin", "obj", "local-data", "verification-logs", ".vs", ".dalamud"];
    var binary = new Regex(@"\.(png|ico|dll|pdb|zip)$", RegexOptions.IgnoreCase);
    IEnumerable<string> Files(string path) => File.Exists(path) ? [path]
        : Directory.GetFiles(path).Concat(Directory.GetDirectories(path).Where(d => !skipped.Contains(Path.GetFileName(d))).SelectMany(Files));
    var (files, over, lengths) = (0, 0, new SortedDictionary<(bool English, int Size), int>());
    foreach (var file in paths.SelectMany(Files).Where(f => !binary.IsMatch(f)))
    {
        files++;
        var text = Regex.Replace(File.ReadAllText(file), @"<(?:edge)?colortype\(\d+\)>", "");
        foreach (var (index, length, size, isEnglish) in official.Find(text))
        {
            lengths[(isEnglish, size)] = lengths.GetValueOrDefault((isEnglish, size)) + 1;
            if (size > (isEnglish ? MaximumWords : MaximumCharacters))
            {
                over++;
                Console.WriteLine($"{file}:{text.AsSpan(0, index).Count('\n') + 1}: {size} {(isEnglish ? "語" : "文字")}: {text.Substring(index, length)}");
            }
        }
    }

    Console.WriteLine($"{files} ファイル。{OfficialText.WordRun} 語(日本語は {OfficialText.CharacterRun} 文字)以上の一致: "
        + string.Join("、", lengths.Select(l => $"{l.Key.Size}{(l.Key.English ? "語" : "文字")} {l.Value} 件")));
    Console.WriteLine($"上限({MaximumWords} 語、{MaximumCharacters} 文字)を超える一致: {over} 件");
    return over == 0 ? 0 : 1;
}
