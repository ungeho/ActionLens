// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json.Nodes;
using ActionLens.Core.Text;

namespace ActionLens.Core.Tests;

/// <summary>構造化データと文型から、テスト用の説明文を組み立てる処理の確認。</summary>
public class TestDescriptionsTests
{
    private const string Structured = """
        {"schemaVersion":1,"gameVersion":"1","files":{"a.json":[{"id":1,"job":30},{"id":1,"job":30,"ja":true}]},"actions":[{"nameJa":"試験","facts":{"id":1},
        "en":[{"t":"damage.one","s":["fire"],"n":[{"0":{"1":100},"30":{"1":100,"94":"1,200"}}]},
        {"label":"Duration","t":"seconds","n":[10],"when":{"0":{"1":0},"30":{"1":0,"50":1}}},{"t":"requires.effect","s":["Test Mark"]}],
        "ja":[{"t":"ja.damage","n":[100]}]}]}
        """;

    private static readonly JsonArray Rendered = JsonNode.Parse(TestDescriptions.Render(Structured, "a.json"))!["actions"]!.AsArray();

    [Theory]
    [InlineData(1, 100, "100", false)]
    [InlineData(30, 49, "100", false)]
    [InlineData(30, 50, "100", true)]
    [InlineData(30, 94, "1,200", true)]
    public void NumbersAndLinesFollowJobAndLevel(int job, int level, string potency, bool hasDuration)
    {
        var text = DescriptionMacroEvaluator.Evaluate(Rendered[0]!["facts"]!["englishDescription"]!.GetValue<string>(), job, level).Text;
        Assert.Contains($"with a potency of {potency}", text);
        Assert.Equal(hasDuration, text.Contains("Duration: 10s", StringComparison.Ordinal));
        Assert.EndsWith("Can only be executed while under the effect of Test Mark.", text.TrimEnd());
        Assert.DoesNotContain("{", text);
        Assert.DoesNotContain("gnum", text);
    }

    [Fact]
    public void JapaneseIsWrittenOnlyWhereRequested()
    {
        Assert.Null(Rendered[0]!["descriptionJa"]);
        Assert.Contains("100", Rendered[1]!["descriptionJa"]!.GetValue<string>());
    }

    [Fact]
    public void StructuredLinesSurviveARoundTrip()
    {
        foreach (var action in JsonNode.Parse(DescriptionData.Structured)!["actions"]!.AsArray())
        {
            Assert.Equal(action!["en"]!.ToJsonString(), TestDescriptions.ToJson(TestDescriptions.Lines(action["en"]!)).ToJsonString());
        }
    }
}
