// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Nodes;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tests;

/// <summary>
/// 解析と関係のない文が混ざっても、結果が変わらないことを、すべてのアクションで確かめる。
/// 文には、数値、割合、距離、秒数、対象を表す語など、読み間違えやすいものを入れる。
/// </summary>
public class DescriptionNoiseTests
{
    private static readonly string[] Files = ["comparison_samples", "effect_samples", "heal_samples", "sustained_samples", "whm_potency"];

    private static readonly Dictionary<uint, (ActionFacts Facts, int Job)> Actions = Files
        .SelectMany(n => JsonDocument.Parse(DescriptionData.Read($"{n}_source_2026.11.25.json")).RootElement.GetProperty("actions").EnumerateArray())
        .Select(e => (Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!, Job: e.TryGetProperty("job", out var job) ? job.GetInt32() : WhiteMageCatalog.Job))
        .GroupBy(a => a.Facts.Id).ToDictionary(g => g.Key, g => g.First());

    public static TheoryData<string> UnrelatedSentences =>
    [
        "The bookshelf is 5 yalms tall and holds 300 scrolls.",
        "A 50% discount applies to the third teacup, never to the first.",
        "Damage to the roof was repaired within 2 days by 4 carpenters.",
        "The healers' picnic lasted until 3 in the morning.",
        "Lunch: 20 sandwiches and 1 cake.",
        "Chapter 7 of the guide has 120 pages, 15s more than expected.",
        "Somebody lost 1,200 marbles near the fountain.",
        "Critics gave the combo menu 90 of 100 points.",
    ];

    [Theory]
    [MemberData(nameof(UnrelatedSentences))]
    public void UnrelatedSentencesDoNotChangeAnyAction(string sentence)
    {
        Assert.Equal(800, Actions.Count);
        var changed = new List<string>();
        foreach (var (id, (facts, job)) in Actions)
        {
            foreach (var level in new[] { 1, 50, 80, 100 })
            {
                var expected = Analyze(facts.EnglishDescription);
                foreach (var text in Insert(PotencyParser.Parse(id, facts.EnglishDescription, job, level).EvaluatedDescription, sentence))
                {
                    if (Analyze(text) != expected)
                    {
                        changed.Add($"{id} Lv{level}");
                    }
                }

                string Analyze(string text)
                {
                    var profile = PotencyParser.Parse(id, text, job, level);
                    var effects = EffectClassifier.Detect(profile);
                    return JsonSerializer.Serialize(new { profile.Components, profile.Unsupported, profile.Status, effects, Movement = MovementDetector.Detect(profile, effects) });
                }
            }
        }

        Assert.Empty(changed);
    }

    /// <summary>先頭、末尾、継続時間の行の後に入れる。見出しと値の行の間には入れない(隣の行を見て読む仕様のため)。</summary>
    private static IEnumerable<string> Insert(string text, string sentence)
    {
        yield return $"{sentence}\n{text}";
        yield return $"{text}\n\n{sentence}";
        var lines = text.Split('\n');
        yield return string.Join('\n', lines.Select((l, i) => l.StartsWith("Duration: ", StringComparison.Ordinal)
            && !lines.Skip(i + 1).FirstOrDefault("").Contains("Potency: ", StringComparison.Ordinal) ? $"{l}\n{sentence}" : l));
    }

    [Fact]
    public void UnknownPotencyTextIsReportedWithoutInventingValues()
    {
        // 威力という語を含むのに読めない文は、値を作らず、未対応として示す。
        foreach (var (id, (facts, job)) in Actions)
        {
            var before = PotencyParser.Parse(id, facts.EnglishDescription, job, 100);
            var after = PotencyParser.Parse(id, facts.EnglishDescription + "<br>Scholars argued about potency for 40 days.", job, 100);
            Assert.Equal(before.Components, after.Components);
            Assert.Equal(before.Unsupported.Count() + 1, after.Unsupported.Count());
        }
    }

    [Theory]
    [InlineData("棚には140冊の本がある。")]
    [InlineData("威力という言葉は、辞書の12ページにある。")]
    [InlineData("回復力のある布を3枚使う。")]
    [InlineData("1体目の人形は30％だけ赤く、2体目以降の人形は箱に入れる。")]
    [InlineData("お茶は300円で、15秒で出る。")]
    public void UnrelatedJapaneseSentencesDoNotChangeTheComparison(string sentence)
    {
        foreach (var id in WhiteMageCatalog.Ids)
        {
            var profile = WhiteMageCatalog.Parse(id, 100);
            var text = WhiteMageCatalog.DescriptionJa(id);
            var expected = CrossLanguageCheck.Compare(profile, text);
            Assert.Equal(expected, CrossLanguageCheck.Compare(profile, $"{sentence}<br>{text}"));
            Assert.Equal(expected, CrossLanguageCheck.Compare(profile, $"{text}<br>{sentence}"));
        }
    }

    [Fact]
    public void JapaneseComparisonFindsAWrongValue()
    {
        // 照合が何でも通すわけではないことの確認。
        foreach (var id in WhiteMageCatalog.Ids)
        {
            var profile = WhiteMageCatalog.Parse(id, 100);
            Assert.NotEmpty(CrossLanguageCheck.Compare(profile, WhiteMageCatalog.DescriptionJa(id) + "<br>威力：12345"));
        }
    }

    [Fact]
    public void StructuredDataHasNoSentences()
    {
        var root = JsonNode.Parse(DescriptionData.Structured)!;
        foreach (var action in root["actions"]!.AsArray())
        {
            Assert.Null(action!["facts"]!["englishDescription"]);
            foreach (var line in new[] { action["en"], action["ja"] }.OfType<JsonNode>().SelectMany(TestDescriptions.Lines))
            {
                Assert.True(TestDescriptions.Templates.ContainsKey(line.Template), line.Template);

                // 名前と見出しだけを持ち、文は持たない。
                foreach (var name in line.Names.Append(line.Label ?? ""))
                {
                    Assert.True(name.Split(' ').Length <= 8 && !name.Contains(". ", StringComparison.Ordinal), name);
                }
            }
        }
    }
}
