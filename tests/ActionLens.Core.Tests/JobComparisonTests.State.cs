// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// ナイトのホーリースピリットとホーリーサークルの、効果中の比較(神聖魔法効果アップ、レクイエスカット)と、
/// 実戦向けの比較を算出できないときの「直接威力のみ」の印(機工士を含む)。
/// </summary>
public partial class JobComparisonTests
{
    private const int Paladin = 19;
    private const uint HolySpirit = 7384, HolyCircle = 16458;

    private static IReadOnlyList<string> English(uint id, int job, TooltipDisplayMode mode = TooltipDisplayMode.Normal, int level = 100) =>
        TooltipRow.ToPlain(new PerformanceTooltipFormatter(ResxLocalizer.English, x => Source[x].Facts.EnglishName)
            .Format(mode, id, Analyzer().Analyze(id, ComparisonContext.ForLevel(job, level))!));

    /// <summary>説明文を書き換えたデータで表示する(ゲームデータが変わった場合の確認)。</summary>
    private static IReadOnlyList<string> Changed(ILocalizer loc, uint id, int job, Func<ActionFacts, ActionFacts> change, TooltipDisplayMode mode = TooltipDisplayMode.Normal)
    {
        var potencies = new PotencyRepository(new Catalog { Change = change });
        var analyzer = new PerformanceAnalyzer(
            potencies, Engine(potencies), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(HealModelSet.LoadEmbedded()));
        return TooltipRow.ToPlain(new PerformanceTooltipFormatter(loc, loc == ResxLocalizer.English ? x => Source[x].Facts.EnglishName : NameJa)
            .Format(mode, id, analyzer.Analyze(id, ComparisonContext.ForLevel(job, 100))!));
    }

    /// <summary>
    /// Lv100: 神聖魔法効果アップ 500 対 250N、レクイエスカット 700 対 350N。どちらも2体で同威力、3体以上で範囲が上回る。
    /// 効果なしの比較(400 対 100N で4体同威力、5体以上)は変えない。
    /// </summary>
    [Fact]
    public void Holy_Lv100_ComparesWhileTheEffectIsActive()
    {
        var result = Evaluate("pld-holy");
        var p = result.Practical!;

        Assert.Empty(p.Reasons);
        Assert.Equal(PracticalKind.StateVariants, p.Kind);
        Assert.Equal(["divineMight", "requiescat"], p.Scenarios.Select(s => s.State!.Effect));
        Assert.Equal([(500, 250), (700, 350)], p.Scenarios.Select(s => s.Potencies!.Value));
        Assert.All(p.Scenarios, s => Assert.Equal((2m, 3), (s.Trend.EqualAt!.Value, s.Trend.FirstHigher!.Value)));
        Assert.Same(p.Scenarios[0], p.Primary);
        Assert.Equal((4m, 5), (result.Trend!.EqualAt!.Value, result.Trend.FirstHigher!.Value));
    }

    /// <summary>
    /// レベル同期: ホーリーサークルの習得(72)、ホーリースピリットの威力が上がるLv84と94の境界。
    /// 72〜83: 400対250N・600対350N(2体以上)、84〜93: 450対250N・650対350N(2体以上)、94〜: 2体同威力・3体以上。
    /// </summary>
    [Theory]
    [InlineData(72, 400, 600, null, 2, 3, 4)]
    [InlineData(83, 400, 600, null, 2, 3, 4)]
    [InlineData(84, 450, 650, null, 2, null, 4)]
    [InlineData(93, 450, 650, null, 2, null, 4)]
    [InlineData(94, 500, 700, 2, 3, 4, 5)]
    public void Holy_LevelSync(int level, int divineMight, int requiescat, int? equal, int higher, int? directEqual, int directHigher)
    {
        var result = Evaluate("pld-holy", level);
        var p = result.Practical!;

        Assert.Equal([(divineMight, 250), (requiescat, 350)], p.Scenarios.Select(s => s.Potencies!.Value));
        Assert.All(p.Scenarios, s => Assert.Equal(((decimal?)equal, (int?)higher), (s.Trend.EqualAt, s.Trend.FirstHigher)));
        Assert.Equal(((decimal?)directEqual, (int?)directHigher), (result.Trend!.EqualAt, result.Trend.FirstHigher));
    }

    /// <summary>ホーリーサークルを習得する前(71)は比較そのものがない。</summary>
    [Fact]
    public void Holy_BeforeHolyCircle_HasNoPractical() => Assert.Null(Evaluate("pld-holy", 71).Practical?.Primary);

    /// <summary>通常表示は効果中の比較を1行で、状態の正式名称(ステータスのシートの名前)と前提を添えて書く。</summary>
    [Fact]
    public void Holy_Normal_StatesThePremise()
    {
        Assert.Equal(
            ["神聖魔法効果アップまたはレクイエスカットの効果中: 2体でホーリースピリットと同威力、3体以上でホーリースピリットより高威力(範囲はすべての敵に命中時)"],
            WithoutRelative(Japanese(HolyCircle, Paladin)));
        Assert.Equal(
            ["神聖魔法効果アップまたはレクイエスカットの効果中: 2体でホーリーサークルと同威力、3体以上でホーリーサークルより低威力(範囲はすべての敵に命中時)"],
            Japanese(HolySpirit, Paladin));
        Assert.Equal(
            ["While under Divine Might or Requiescat: Equal potency to Holy Spirit with 2 target(s); Higher total potency than Holy Spirit with 3+ targets (AoE hits every enemy)"],
            WithoutRelative(English(HolyCircle, Paladin)));
        Assert.Equal(
            ["神聖魔法効果アップまたはレクイエスカットの効果中: 2体以上でホーリースピリットより高威力(範囲はすべての敵に命中時)"],
            WithoutRelative(Japanese(HolyCircle, Paladin, level: 90)));
    }

    /// <summary>詳細表示: 効果中の比較を先に、状態ごとに同威力と上回る対象数を分けて書き、効果なしの比較を見出しを変えて続ける。</summary>
    [Fact]
    public void Holy_Detailed_EffectFirstThenWithout()
    {
        var lines = Japanese(HolyCircle, Paladin, TooltipDisplayMode.Detailed);
        var effect = lines.ToList().IndexOf("効果中の比較(範囲はすべての敵に命中)");
        var without = lines.ToList().IndexOf("効果なしの比較(範囲技はN体すべて、単体技は1体に命中する場合)");

        Assert.InRange(effect, 1, without - 1);
        Assert.Contains(" ・神聖魔法効果アップ: 2体で同威力、3体以上でホーリーサークルが上回る(ホーリースピリット 500、ホーリーサークル 250)", lines);
        Assert.Contains(" ・レクイエスカット: 2体で同威力、3体以上でホーリーサークルが上回る(ホーリースピリット 700、ホーリーサークル 350)", lines);
        Assert.Contains(" ・効果なしで逆転する対象数: 5体以上", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("条件付きの威力", StringComparison.Ordinal));

        var english = English(HolyCircle, Paladin, TooltipDisplayMode.Detailed);
        Assert.Contains("Comparison while the effect is active (AoE hits every enemy)", english);
        Assert.Contains(" ・Divine Might: equal at 2 targets; Holy Circle higher at 3+ targets (Holy Spirit 500; Holy Circle 250)", english);
        Assert.Contains("Without the effect (AoE actions hit all N, single-target actions hit 1)", english);
    }

    [Fact]
    public void Holy_Json_HasTheStates()
    {
        var practical = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(Analyzer().Analyze(HolyCircle, ComparisonContext.ForLevel(Paladin, 100))!), ActionDiagnostics.JsonOptions)
            .GetProperty("comparisons")[0].GetProperty("practical");
        Assert.Equal("stateVariants", practical.GetProperty("kind").GetString());
        var first = practical.GetProperty("scenarios")[0];
        Assert.Equal(("stateActive", "Divine Might", "divineMight", 500, 250), (
            first.GetProperty("kind").GetString(), first.GetProperty("state").GetProperty("condition").GetString(), first.GetProperty("state").GetProperty("effect").GetString(),
            first.GetProperty("baselinePotency").GetInt32(), first.GetProperty("candidatePotency").GetInt32()));
    }

    /// <summary>ルールの状態の一部が両側の説明文から消えたら、残りの状態だけで比べず、計算しない。</summary>
    [Fact]
    public void Holy_OneStateMissing_IsNotPartial()
    {
        var change = (ActionFacts f) => f.Id is HolySpirit or HolyCircle
            ? DescriptionData.Replace(f, "Requiescat Potency", "Unknown Potency")
            : f;
        var p = Practical("pld-holy", change: change);
        Assert.Equal([PracticalReason.StateNotFound], p.Reasons);
        Assert.Empty(p.Scenarios);
        Assert.True(p.Failed);
    }

    /// <summary>片側の説明文だけ効果中の威力を読めなければ、通常の威力で補わず、計算しない。通常表示は「直接威力のみ」。</summary>
    [Theory]
    [InlineData(HolySpirit)]
    [InlineData(HolyCircle)]
    public void Holy_OneSideMissing_IsDirectOnly(uint changed)
    {
        var change = (ActionFacts f) => f.Id == changed
            ? DescriptionData.Replace(f, "Divine Might Potency", "Unknown Potency")
            : f;
        var p = Practical("pld-holy", change: change);
        Assert.Equal([PracticalReason.StateIncomplete], p.Reasons);
        Assert.Null(p.Primary);
        Assert.Contains(Changed(ResxLocalizer.Japanese, HolyCircle, Paladin, change), l => l.EndsWith("(直接威力のみ)", StringComparison.Ordinal));
        Assert.Contains("効果中の威力が片側の説明文にしかない", string.Join("\n", Changed(ResxLocalizer.Japanese, HolyCircle, Paladin, change, TooltipDisplayMode.Detailed)));
    }

    /// <summary>効果中の威力が説明文から消えたら(ゲームデータの変更など)計算せず、通常表示に「直接威力のみ」と書く。</summary>
    [Fact]
    public void Holy_StateMissing_IsDirectOnly()
    {
        var change = (ActionFacts f) => f.Id is HolySpirit or HolyCircle
            ? f with { EnglishDescription = f.EnglishDescription.Replace("Divine Might Potency", "Unknown Potency", StringComparison.Ordinal).Replace("Requiescat Potency", "Other Potency", StringComparison.Ordinal) }
            : f;
        var p = Practical("pld-holy", change: change);
        Assert.Equal([PracticalReason.StateNotFound], p.Reasons);
        Assert.Null(p.Primary);
        Assert.Contains(Changed(ResxLocalizer.Japanese, HolyCircle, Paladin, change), l => l.EndsWith("(直接威力のみ)", StringComparison.Ordinal));
        Assert.Contains(Changed(ResxLocalizer.English, HolyCircle, Paladin, change), l => l.EndsWith(" (direct potency only)", StringComparison.Ordinal));
    }

    /// <summary>機工士でも、実戦向けの比較を算出できなければ「直接威力のみ」と書く。計算できる通常の表示には付けない。</summary>
    [Fact]
    public void Machinist_PracticalMissing_IsDirectOnly()
    {
        var change = Replace(BlazingShot, "Checkmate", "Gauss Round");
        Assert.Equal(["2体以上でオートボウガンより低威力(範囲はすべての敵に命中時)(直接威力のみ)"], Changed(ResxLocalizer.Japanese, BlazingShot, Machinist, change));
        Assert.Contains(Changed(ResxLocalizer.English, BlazingShot, Machinist, change), l => l.EndsWith(" (direct potency only)", StringComparison.Ordinal));
        Assert.DoesNotContain(Japanese(BlazingShot, Machinist), l => l.Contains("直接威力のみ", StringComparison.Ordinal));
    }
}
