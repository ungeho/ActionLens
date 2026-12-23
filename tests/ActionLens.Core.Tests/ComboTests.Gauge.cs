// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Localization;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 暗黒騎士とガンブレイカーの、ゲージを含めた基本コンボの比較。コンボで得たゲージをすべて消費技で使い、消費技の GCD も数える。
/// 値はすべて現在のゲームデータの説明文から求める(外部資料の推奨対象数に合わせない)。
/// </summary>
public partial class ComboTests
{
    private const int DarkKnight = 32, Gunbreaker = 37;
    private const uint Bloodspiller = 7392, Quietus = 7391, BurstStrike = 16162, FatedCircle = 16163, Hypervelocity = 25759, FatedBrand = 36936;

    private static ComboGaugeResult Gauge(string ruleId, int level = 100, Func<ActionFacts, ActionFacts>? change = null) =>
        Evaluate(ruleId, level, change).Pairs.Single().Gauge!;

    private static IReadOnlyList<(int Targets, decimal Single, decimal Area)> Averages(ComboGaugeResult g, int count) =>
        g.Table!.Rows.Take(count).Select(r => (r.Targets, decimal.Round(r.SingleAverage, 2), decimal.Round(r.AreaAverage, 2))).ToList();

    /// <summary>
    /// Lv100: 1周は単体 コンボ5回+消費技2回=17GCD、範囲 5回+2回=12GCD。単体 (5800+2S)/17、範囲 (1400N+2S)/12。
    /// 消費技は1〜2体でブラッドスピラー(600)、3体以上でクワイタス(240N)。2体 411.76対333.33、3体 425.88対470 で3体以上。
    /// </summary>
    [Fact]
    public void DarkKnight_Lv100_SpendsBloodWithItsGcds()
    {
        var g = Gauge("drk-basic");

        Assert.True(g.IsDetermined);
        Assert.Equal((50, 20, 20), (g.Cost, g.SingleGain, g.AreaGain));
        Assert.Equal((5, 2, 5, 2), (g.SingleCombos, g.SingleSpenders, g.AreaCombos, g.AreaSpenders));
        Assert.Equal([(Bloodspiller, 600, false), (Quietus, 240, true)], g.Spenders.Select(s => (s.ActionId, s.Component.Value, s.HitsMultipleTargets)));
        Assert.All(g.Spenders, s => Assert.Null(s.FollowUpId));
        Assert.Equal([(1, 411.76m, 216.67m), (2, 411.76m, 333.33m), (3, 425.88m, 470m)], Averages(g, 3));
        Assert.Equal([Bloodspiller, Bloodspiller, Quietus, Quietus], g.SpenderAt.Take(4));
        Assert.Equal(3, g.Table!.FirstHigher);
        Assert.Empty(g.Table.EqualTargets);

        // 直接威力のコンボ比較は変えない。
        Assert.Equal(3, Evaluate("drk-basic").Pairs[0].PerGcd.FirstHigher);
    }

    /// <summary>
    /// レベル同期: 61 はゲージを得ない(比較しない)、62 でブラックブラッド獲得とブラッドスピラー、64 でクワイタス、84 と 94 で威力が変わる。
    /// </summary>
    [Theory]
    [InlineData(62, 1, 500, 0, 2)]
    [InlineData(63, 1, 500, 0, 2)]
    [InlineData(64, 2, 500, 200, 2)]
    [InlineData(83, 2, 500, 200, 2)]
    [InlineData(84, 2, 500, 200, 2)]
    [InlineData(93, 2, 500, 200, 2)]
    [InlineData(94, 2, 600, 240, 3)]
    public void DarkKnight_LevelSync(int level, int spenders, int bloodspiller, int quietus, int higher)
    {
        var g = Gauge("drk-basic", level);

        Assert.True(g.IsDetermined);
        Assert.Equal(spenders, g.Spenders.Count);
        Assert.Equal(bloodspiller, g.Spenders[0].Component.Value);
        Assert.Equal(quietus, g.Spenders.Skip(1).Select(s => s.Component.Value).FirstOrDefault());
        Assert.Equal(higher, g.Table!.FirstHigher);
    }

    [Fact]
    public void DarkKnight_Lv61_GainsNoGauge()
    {
        var g = Gauge("drk-basic", 61);
        Assert.Equal([GaugeReason.NoGain], g.Reasons);
        Assert.Null(g.Table);
    }

    /// <summary>
    /// Lv100: 1周は単体 コンボ1回+消費技1回=4GCD、範囲 1回+1回=3GCD。派生アビリティ(GCD を使わない)も、消費技ごとに加える。
    /// 単体側 1体: (1140+420+180)/4 = 435。2体: 単体 (1140+(300+120)×2)/4 = 495、範囲 (260×2+840)/3 = 453.33。3体: 600 対 680 で3体以上。
    /// </summary>
    [Fact]
    public void Gunbreaker_Lv100_IncludesContinuationByCondition()
    {
        var g = Gauge("gnb-basic");

        Assert.True(g.IsDetermined);
        Assert.Equal((1, 1, 1), (g.Cost, g.SingleGain, g.AreaGain));
        Assert.Equal((1, 1, 1, 1), (g.SingleCombos, g.SingleSpenders, g.AreaCombos, g.AreaSpenders));
        Assert.Equal(
            [(BurstStrike, 420, (uint?)Hypervelocity, (int?)180, false), (FatedCircle, 300, FatedBrand, 120, true)],
            g.Spenders.Select(s => (s.ActionId, s.Component.Value, s.FollowUpId, s.FollowUp?.Value, s.FollowUpHitsMultipleTargets)));
        Assert.Equal([(1, 435m, 286.67m), (2, 495m, 453.33m), (3, 600m, 680m)], Averages(g, 3));
        Assert.Equal([BurstStrike, FatedCircle, FatedCircle], g.SpenderAt.Take(3));
        Assert.Equal(3, g.Table!.FirstHigher);
        Assert.Equal(3, Evaluate("gnb-basic").Pairs[0].PerGcd.FirstHigher);
    }

    /// <summary>
    /// レベル同期: 29 はソイルを得ない、30 でソリッドバレルの獲得とバーストストライク(範囲コンボはまだ得ない)、40 でデーモンスローターも獲得、
    /// 72 でフェイテッドサークル、86 でハイパーヴェロシティ(バーストストライクが付与する状態が条件)、94 で威力の変化、96 でフェイテッドブランド。
    /// </summary>
    [Theory]
    [InlineData(30, 1, 0, 1, null, null, 3)]
    [InlineData(39, 1, 0, 1, null, null, 3)]
    [InlineData(40, 1, 1, 1, null, null, 2)]
    [InlineData(71, 1, 1, 1, null, null, 2)]
    [InlineData(72, 1, 1, 2, null, null, 2)]
    [InlineData(85, 1, 1, 2, null, null, 2)]
    [InlineData(86, 1, 1, 2, 140, null, 2)]
    [InlineData(93, 1, 1, 2, 140, null, 2)]
    [InlineData(94, 1, 1, 2, 180, null, 3)]
    [InlineData(95, 1, 1, 2, 180, null, 3)]
    [InlineData(96, 1, 1, 2, 180, 120, 3)]
    public void Gunbreaker_LevelSync(int level, int singleGain, int areaGain, int spenders, int? hypervelocity, int? fatedBrand, int higher)
    {
        var g = Gauge("gnb-basic", level);

        Assert.True(g.IsDetermined);
        Assert.Equal((singleGain, areaGain, spenders), (g.SingleGain, g.AreaGain, g.Spenders.Count));
        Assert.Equal(hypervelocity, g.Spenders[0].FollowUp?.Value);
        Assert.Equal(fatedBrand, g.Spenders.Skip(1).FirstOrDefault()?.FollowUp?.Value);
        Assert.Equal(higher, g.Table!.FirstHigher);
        if (areaGain == 0)
        {
            Assert.Equal((1, 0), (g.AreaCombos, g.AreaSpenders));
        }
    }

    [Fact]
    public void Gunbreaker_Lv29_GainsNoGauge() => Assert.Equal([GaugeReason.NoGain], Gauge("gnb-basic", 29).Reasons);

    /// <summary>消費技が派生の状態を付与しなくなれば(説明文の変更など)、派生アビリティは加えない。</summary>
    [Fact]
    public void FollowUp_RequiresTheGrantingSpender()
    {
        var change = (ActionFacts f) => f.Id == BurstStrike
            ? DescriptionData.Replace(f, "Ready to Blast", "Something Else")
            : f;
        var g = Gauge("gnb-basic", change: change);

        Assert.Null(g.Spenders[0].FollowUpId);
        Assert.Equal(FatedBrand, g.Spenders[1].FollowUpId);
    }

    /// <summary>リキャストが GCD より長い派生アビリティは、消費技のたびに使えるとは限らないので加えない。</summary>
    [Fact]
    public void FollowUp_WithLongRecast_IsExcluded()
    {
        var g = Gauge("gnb-basic", change: f => f.Id == Hypervelocity ? f with { Recast100ms = 300 } : f);

        Assert.Null(g.Spenders[0].FollowUpId);
        Assert.Contains(new GaugeExcluded(Hypervelocity, GaugeExclusion.FollowUpRecast), g.Excluded);
    }

    /// <summary>固有のリキャストを持つ消費技は、ゲージがあっても続けて使えないので計算に含めない。</summary>
    [Fact]
    public void Spender_WithOwnRecast_IsExcluded()
    {
        var g = Gauge("drk-basic", change: f => f.Id == Quietus ? f with { CooldownGroup = 10, AdditionalCooldownGroup = 58, Recast100ms = 300 } : f);

        Assert.Equal([Bloodspiller], g.Spenders.Select(s => s.ActionId));
        Assert.Contains(new GaugeExcluded(Quietus, GaugeExclusion.OwnRecast), g.Excluded);
    }

    /// <summary>消費量が読めなくなれば(説明文の変更など)、その消費技は除き、全部なくなれば計算しない。通常表示に「直接威力のみ」と書く。</summary>
    [Fact]
    public void Spender_CostMissing_IsDirectOnly()
    {
        var change = (ActionFacts f) => f.Id is Bloodspiller or Quietus
            ? DescriptionData.Replace(f, "Blood Gauge Cost:", "Gauge Price:")
            : f;
        var g = Gauge("drk-basic", change: change);

        Assert.Equal([GaugeReason.Unresolved], g.Reasons);
        Assert.True(g.Failed);
        Assert.Equal([Bloodspiller, Quietus], g.Excluded.Where(e => e.Reason == GaugeExclusion.Unresolved).Select(e => e.ActionId));

        var normal = ComboLinesChanged(3617, DarkKnight, change);
        Assert.Equal(["範囲コンボ：3体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD、直接威力のみ）"], normal);
    }

    /// <summary>消費技の一部だけ解析できなくても、残りの技だけの比較にしない(前回の実装では、残りの技で比較が成立していた)。</summary>
    [Fact]
    public void Spender_PartlyUnresolved_IsNotPartial()
    {
        var change = (ActionFacts f) => f.Id == Quietus
            ? DescriptionData.Replace(f, "Blood Gauge Cost:", "Gauge Price:")
            : f;
        var g = Gauge("drk-basic", change: change);

        Assert.Equal([GaugeReason.Unresolved], g.Reasons);
        Assert.Null(g.Table);
        Assert.Contains(new GaugeExcluded(Quietus, GaugeExclusion.Unresolved), g.Excluded);
        Assert.Equal(["範囲コンボ：3体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD、直接威力のみ）"], ComboLinesChanged(3617, DarkKnight, change));
    }

    /// <summary>派生アビリティの発動条件を読めなければ(解析の失敗)、派生なしの比較にせず、計算しない。</summary>
    [Fact]
    public void FollowUp_Unresolved_IsNotPartial()
    {
        var change = (ActionFacts f) => f.Id == FatedBrand
            ? DescriptionData.Replace(f, "Can only be executed when", "Usable if")
            : f;
        var g = Gauge("gnb-basic", change: change);

        Assert.Equal([GaugeReason.Unresolved], g.Reasons);
        Assert.Contains(new GaugeExcluded(FatedBrand, GaugeExclusion.Unresolved), g.Excluded);
    }

    /// <summary>このレベルでゲージを得ないだけなら、直接威力の比較がそのまま結果なので「直接威力のみ」の印は付けない(詳細表示には理由を書く)。</summary>
    [Fact]
    public void NoGain_IsNotMarked()
    {
        Assert.Equal(["範囲コンボ：2体以上で単体コンボより高威力（範囲はすべての敵に命中時・平均威力/GCD）"], ComboLines(3617, DarkKnight, level: 61));
        Assert.Contains("ゲージを含めた比較は計算できない（このレベルではコンボでゲージを得ない）", ComboLines(3617, DarkKnight, TooltipDisplayMode.Detailed, 61));
    }

    [Fact]
    public void Gauge_Normal_IsOneLine()
    {
        Assert.Equal(["範囲コンボ：3体以上で単体コンボより高威力（範囲はすべての敵に命中時・ブラックブラッドを消費技で使う場合の平均威力/GCD）"], ComboLines(3617, DarkKnight));
        Assert.Equal(["範囲コンボ：3体以上で単体コンボより高威力（範囲はすべての敵に命中時・ソイルを消費技で使う場合の平均威力/GCD）"], ComboLines(16137, Gunbreaker));
        Assert.Equal(["範囲コンボ：2体以上で単体コンボより高威力（範囲はすべての敵に命中時・ソイルを消費技で使う場合の平均威力/GCD）"], ComboLines(16137, Gunbreaker, level: 90));
        Assert.Equal(
            ["AoE combo: higher potency than single-target combo with 3+ targets (AoE hits every enemy, average potency/GCD with Cartridge spent on spenders)"],
            ComboLines(16137, Gunbreaker, loc: ResxLocalizer.English));
    }

    /// <summary>詳細表示: ゲージを含めた比較を先に、前提・1周の GCD 数・境界・消費技・派生・条件付きの注記を書き、直接威力の比較を見出しを変えて続ける。</summary>
    [Fact]
    public void Gauge_Detailed_GaugeFirstThenDirect()
    {
        var lines = ComboLines(16137, Gunbreaker, TooltipDisplayMode.Detailed).ToList();
        var gauge = lines.IndexOf("基本コンボ（ソイルを消費技で使う場合）：3体以上で範囲優位");
        var direct = lines.IndexOf("基本コンボ（ゲージの消費を含まない直接威力）：3体以上で範囲優位");

        Assert.InRange(gauge, 0, direct - 1);
        Assert.Contains(" ・前提: コンボで得たソイルをバーストストライク/フェイテッドサークルで使い切る（消費技のGCDも数える）", lines);
        Assert.Contains(" ・単体: コンボ1回＋消費技1回＝4GCD", lines);
        Assert.Contains(" ・範囲: コンボ1回＋消費技1回＝3GCD", lines);
        Assert.Contains(" ・3体時: 範囲680 対 単体600", lines);
        Assert.Contains(" ・消費技: 1体 バーストストライク、2体以上 フェイテッドサークル", lines);
        Assert.Contains(" ・派生: バーストストライクの後にハイパーヴェロシティ、フェイテッドサークルの後にフェイテッドブランド", lines);
        Assert.Contains("ゲージをすべて消費技で使う場合の条件付きの比較で、最適なスキル回しではない。", lines);

        var drk = ComboLines(3617, DarkKnight, TooltipDisplayMode.Detailed);
        Assert.Contains(" ・単体: コンボ5回＋消費技2回＝17GCD", drk);
        Assert.Contains(" ・消費技: 1〜2体 ブラッドスピラー、3体以上 クワイタス", drk);
        Assert.DoesNotContain(drk, l => l.Contains("派生", StringComparison.Ordinal));

        var english = ComboLines(16137, Gunbreaker, TooltipDisplayMode.Detailed, loc: ResxLocalizer.English);
        Assert.Contains("Basic combo (Cartridge spent on spenders): AoE ahead with 3+", english);
        Assert.Contains(" •Single: combo ×1 + spender ×1 = 4 GCD", english);
        Assert.Contains(" •Spender: 1 target: Burst Strike; 2+ targets: Fated Circle", english);
        Assert.Contains("A conditional comparison that spends all gauge on spenders; not an optimal rotation.", english);
    }

    [Fact]
    public void Gauge_Developer_ShowsCycleAndRows()
    {
        var lines = ComboLines(3617, DarkKnight, TooltipDisplayMode.Developer);
        Assert.Contains("ゲージ込み（ブラックブラッド）: 獲得 単体20/範囲20、消費50、1周 単体はコンボ5回＋消費技2回、範囲はコンボ5回＋消費技2回", lines);
        Assert.Contains("ブラッドスピラー 600（消費50）、クワイタス 240（消費50）", lines);
        Assert.Contains(lines, l => l.StartsWith("ゲージ込みの平均威力/GCD（範囲対単体）: 1体 216.67対411.76(下回る)、2体 333.33対411.76(下回る)、3体 470対425.88(上回る)", StringComparison.Ordinal));
    }

    [Fact]
    public void Json_HasGauge_OnlyWhenTheRuleHasIt()
    {
        var json = JsonSerializer.SerializeToElement(Analyzer().Analyze(16137, ComparisonContext.ForLevel(Gunbreaker, 100))!.Combos.Select(ComboDiagnostic.From).ToList(), ActionDiagnostics.JsonOptions);
        var gauge = json[0].GetProperty("singles")[0].GetProperty("gauge");
        Assert.Equal("cartridge", gauge.GetProperty("resource").GetString());
        Assert.Equal(3, gauge.GetProperty("table").GetProperty("firstHigher").GetInt32());
        Assert.Equal(Hypervelocity, gauge.GetProperty("spenders")[0].GetProperty("followUpId").GetUInt32());

        var other = JsonSerializer.SerializeToElement(Analyzer().Analyze(31, ComparisonContext.ForLevel(21, 100))!.Combos.Select(ComboDiagnostic.From).ToList(), ActionDiagnostics.JsonOptions);
        Assert.All(other.EnumerateArray(), c => Assert.All(c.GetProperty("singles").EnumerateArray(), s => Assert.False(s.TryGetProperty("gauge", out _))));
    }

    [Theory]
    [InlineData("""{"resource":"","costPattern":"Cost: {n}","spenders":[{"series":[1]}]}""")]
    [InlineData("""{"resource":"blood","costPattern":"Cost","spenders":[{"series":[1]}]}""")]
    [InlineData("""{"resource":"blood","costPattern":"Cost: {n}","spenders":[]}""")]
    [InlineData("""{"resource":"blood","costPattern":"Cost: {n}","spenders":[{"series":[1],"state":"X"}]}""")]
    [InlineData("""{"resource":"blood","costPattern":"Cost: {n}","spenders":[{"series":[1]}],"followUps":[{"series":[]}]}""")]
    public void Gauge_InvalidSpec_DropsTheRule(string gauge)
    {
        const string route = """[{"segments":[{"steps":[{"series":[9]}]}]}]""";
        var set = ComboRuleSet.Parse($$"""
            {"schemaVersion":1,"resources":[],"effects":[],"rules":[
              {"id":"x","job":32,"kind":"basic","minLevel":1,"single":{{route}},"area":{{route}},"evidence":"x","gauge":{{gauge}}}]}
            """);

        Assert.Empty(set.Rules);
        Assert.Single(set.Issues);
    }

    /// <summary>条件付きの追加攻撃は、ゲージの比較と一緒に、系列と前提を指定する。</summary>
    [Theory]
    [InlineData(""","extras":[{"series":[5],"requires":6}]""", false)]
    [InlineData(""","gauge":{"resource":"blood","costPattern":"Cost: {n}","spenders":[{"series":[1]}]},"extras":[{"series":[],"requires":6}]""", false)]
    [InlineData(""","gauge":{"resource":"blood","costPattern":"Cost: {n}","spenders":[{"series":[1]}]},"extras":[{"series":[5],"requires":0}]""", false)]
    [InlineData(""","gauge":{"resource":"blood","costPattern":"Cost: {n}","spenders":[{"series":[1]}]},"extras":[{"series":[5],"requires":5}]""", false)]
    [InlineData(""","gauge":{"resource":"blood","costPattern":"Cost: {n}","spenders":[{"series":[1]}]},"extras":[{"series":[5],"requires":6}],"nearTie":true""", true)]
    public void Extras_Validation(string extra, bool valid)
    {
        const string route = """[{"segments":[{"steps":[{"series":[9]}]}]}]""";
        var set = ComboRuleSet.Parse($$"""
            {"schemaVersion":1,"resources":[],"effects":[],"rules":[
              {"id":"x","job":32,"kind":"basic","minLevel":1,"single":{{route}},"area":{{route}},"evidence":"x"{{extra}}}]}
            """);

        Assert.Equal(valid ? 1 : 0, set.Rules.Count);
        Assert.Equal(valid ? 0 : 1, set.Issues.Count);
    }

    private static IReadOnlyList<string> ComboLinesChanged(uint id, int job, Func<ActionFacts, ActionFacts> change) =>
        [
            .. new ComboTooltipFormatter(ResxLocalizer.Japanese, x => Source[x].NameJa).Format(
                TooltipDisplayMode.Normal, Analyzer(change).Analyze(id, ComparisonContext.ForLevel(job, 100))!.Combos)
                .Select(l => TooltipRow.ToPlain(l, ResxLocalizer.Japanese.Get(TooltipAligner.KeyBullet))),
        ];
}
