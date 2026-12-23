// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// テスト用の説明文の1行。文そのものは持たず、文型の番号、名前、数値だけを持つ。
/// 数値と表示の有無は、ジョブとレベルによって変わることがある(<see cref="Varying"/>)。
/// </summary>
internal sealed record TestLine(string? Label, string Template, IReadOnlyList<string> Names, IReadOnlyList<Varying> Numbers, Varying Shown);

/// <summary>ジョブとレベルで変わる値。ジョブ 0 は、個別の指定がないジョブ。レベルは、その値になる最初のレベル。</summary>
internal sealed record Varying(SortedDictionary<int, SortedDictionary<int, string>> Jobs)
{
    public static Varying Of(string value) => new(new SortedDictionary<int, SortedDictionary<int, string>> { [0] = new() { [1] = value } });

    public bool IsConstant => Jobs.Count == 1 && Jobs[0].Count == 1;

    /// <summary>説明文のマクロと同じ、レベルとジョブの条件分岐にする。</summary>
    public string Write(Func<string, string> text)
    {
        var result = Levels(Jobs[0]);
        foreach (var (job, levels) in Jobs.Where(j => j.Key != 0).Reverse())
        {
            result = $"<if([gnum68=={job}],{Levels(levels)},{result})>";
        }

        return result;

        string Levels(SortedDictionary<int, string> levels) => levels.Skip(1).Aggregate(
            text(levels[1]), (lower, next) => $"<if([gnum72>={next.Key}],{text(next.Value)},{lower})>");
    }

    public JsonNode ToJson(Func<string, JsonNode> value) => IsConstant ? value(Jobs[0][1])
        : new JsonObject(Jobs.Select(j => KeyValuePair.Create(j.Key.ToString(CultureInfo.InvariantCulture), (JsonNode?)new JsonObject(
            j.Value.Select(l => KeyValuePair.Create(l.Key.ToString(CultureInfo.InvariantCulture), (JsonNode?)value(l.Value)))))));

    public static Varying FromJson(JsonNode node) => node is not JsonObject jobs ? Of(node.ToString())
        : new(new SortedDictionary<int, SortedDictionary<int, string>>(jobs.ToDictionary(j => int.Parse(j.Key, CultureInfo.InvariantCulture), j => new SortedDictionary<int, string>(
            j.Value!.AsObject().ToDictionary(l => int.Parse(l.Key, CultureInfo.InvariantCulture), l => l.Value!.ToString())))));
}

/// <summary>構造化データと自作の文型から、テスト用の説明文を組み立てる。公開用のテストと、データを作るツールの両方で使う。</summary>
internal static partial class TestDescriptions
{
    /// <summary>構造化データから、実データと同じ形の JSON(<c>…_source_….json</c>)を組み立てる。</summary>
    public static string Render(string structured, string file)
    {
        var root = JsonNode.Parse(structured)!.AsObject();
        var actions = root["actions"]!.AsArray().ToDictionary(a => a!["facts"]!["id"]!.GetValue<uint>(), a => a!.AsObject());
        var result = new JsonArray();
        foreach (var item in root["files"]![file]!.AsArray())
        {
            var action = actions[item!["id"]!.GetValue<uint>()];
            var facts = action["facts"]!.DeepClone();
            facts["englishDescription"] = Write(Lines(action["en"]!));
            var row = new JsonObject { ["nameJa"] = action["nameJa"]!.DeepClone(), ["facts"] = facts };
            if (item["job"] is { } job)
            {
                row["job"] = job.DeepClone();
            }

            // 日本語の説明文は、日本語の照合をするファイルにだけ入れる。
            if (item["ja"] != null)
            {
                row["descriptionJa"] = Write(Lines(action["ja"]!));
            }

            result.Add(row);
        }

        return new JsonObject
        {
            ["schemaVersion"] = 1, ["gameVersion"] = root["gameVersion"]!.DeepClone(), ["actions"] = result,
        }.ToJsonString(new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public static IReadOnlyList<TestLine> Lines(JsonNode lines) => [.. lines.AsArray().Select(l => new TestLine(
        l!["label"]?.GetValue<string>(),
        l["t"]!.GetValue<string>(),
        [.. (l["s"]?.AsArray() ?? []).Select(s => s!.GetValue<string>())],
        [.. (l["n"]?.AsArray() ?? []).Select(n => Varying.FromJson(n!))],
        l["when"] is { } when ? Varying.FromJson(when) : Varying.Of("1")))];

    public static JsonArray ToJson(IEnumerable<TestLine> lines) => new([.. lines.Select(line =>
    {
        var node = new JsonObject { ["t"] = line.Template };
        if (line.Label != null)
        {
            node.Insert(0, "label", line.Label);
        }

        if (line.Names.Count > 0)
        {
            node["s"] = new JsonArray([.. line.Names.Select(s => (JsonNode)s)]);
        }

        if (line.Numbers.Count > 0)
        {
            node["n"] = new JsonArray([.. line.Numbers.Select(n => n.ToJson(Number))]);
        }

        if (line.Shown != Varying.Of("1") && !line.Shown.IsConstant)
        {
            node["when"] = line.Shown.ToJson(Number);
        }

        return (JsonNode)node;
    })]);

    /// <summary>桁区切りのある数値は、桁区切りも読み取りの対象なので、文字列のまま残す。</summary>
    private static JsonNode Number(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : value;

    /// <summary>説明文のマクロ文字列にする。見出しには、実際の説明文と同じように色のタグを付ける。</summary>
    public static string Write(IEnumerable<TestLine> lines)
    {
        var result = new StringBuilder();
        foreach (var line in lines)
        {
            var isFirst = result.Length == 0;
            result.Append(line.Shown.Write(shown => shown != "1" ? ""
                : (isFirst ? "" : "<br>") + Escape(Body(line, i => line.Numbers[i] is { IsConstant: false } varying ? varying.Write(v => v.Replace(",", "\\,", StringComparison.Ordinal)) : line.Numbers[i].Write(v => v), "<colortype(504)><edgecolortype(505)>", "<edgecolortype(0)><colortype(0)>"), !line.Shown.IsConstant)));
        }

        return result.ToString();
    }

    /// <summary>1つの条件での、評価済みの1行にする。</summary>
    public static string WritePlain(string? label, string template, IReadOnlyList<string> names, IReadOnlyList<string> numbers) =>
        Body(new(label, template, names, [.. numbers.Select(Varying.Of)], Varying.Of("1")), i => numbers[i], "", "");

    private static string Body(TestLine line, Func<int, string> number, string open, string close)
    {
        var text = SlotRegex().Replace(Templates[line.Template], m => m.Groups["n"].Success
            ? number(int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) - 1)
            : line.Names[m.Groups["s"].Value[0] - 'A']);
        return line.Label is not null ? $"{open}{line.Label}: {close}{text}" : text.EndsWith('.') || line.Template.StartsWith("ja.", StringComparison.Ordinal) ? text : text + ".";
    }

    /// <summary>条件分岐の中では、文のカンマを区切りと区別する。数値の分岐の区切りはそのまま残す。</summary>
    private static string Escape(string text, bool isNested)
    {
        if (!isNested)
        {
            return text;
        }

        var result = new StringBuilder();
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            depth += text[i] == '<' ? 1 : text[i] == '>' && text[i - 1] == ')' ? -1 : 0;
            result.Append(text[i] == ',' && depth == 0 ? "\\," : text[i]);
        }

        return result.ToString();
    }

    /// <summary>{1} は数値、{A} は名前(技、状態、属性など)。</summary>
    [GeneratedRegex(@"\{(?:(?<n>\d)|(?<s>[A-Z]))\}")]
    public static partial Regex SlotRegex();
}
