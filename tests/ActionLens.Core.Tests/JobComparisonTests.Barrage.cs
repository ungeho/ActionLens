// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 吟遊詩人の単体技(ストレートショット・リフルジェントアロー)と範囲技(ワイドボレー・シャドウバイト)の、乱れ撃ちの効果中の比較。
/// 効果中の単体技は、乱れ撃ちの説明文の回数(3回)と単体技の説明文の威力から、範囲技は範囲技の説明文の効果中の威力から求める。
/// </summary>
public partial class JobComparisonTests
{
    private const uint WideVolley = 36974, Shadowbite = 16494;

    /// <summary>
    /// 有効レベルごとの、習得技と効果中の値。乱れ撃ち(Lv38)の前は効果中の比較がない(前提がないだけで、失敗ではない)。
    /// Lv70〜71 はリフルジェントアローとワイドボレー(乱れ撃ちの説明文が、範囲技を Lv72 でシャドウバイトに変える)。
    /// </summary>
    [Theory]
    [InlineData(100, RefulgentArrow, Shadowbite, 280, 200, 840, 300, 3)]
    [InlineData(94, RefulgentArrow, Shadowbite, 280, 200, 840, 300, 3)]
    [InlineData(93, RefulgentArrow, Shadowbite, 260, 200, 780, 300, 3)]
    [InlineData(72, RefulgentArrow, Shadowbite, 260, 200, 780, 300, 3)]
    [InlineData(71, RefulgentArrow, WideVolley, 260, 140, 780, 220, 4)]
    [InlineData(70, RefulgentArrow, WideVolley, 260, 140, 780, 220, 4)]
    [InlineData(69, StraightShot, WideVolley, 200, 140, 600, 220, 3)]
    [InlineData(38, StraightShot, WideVolley, 200, 140, 600, 220, 3)]
    public void Barrage_StateComparison_PerLevel(int level, uint single, uint area, int singlePotency, int areaPotency, int singleActive, int areaActive, int activeFrom)
    {
        var result = Evaluate("brd-hawks-eye", level);
        Assert.Equal((single, area), (result.Baseline[0].ActionId, result.Candidate[0].ActionId));
        Assert.Equal((singlePotency, areaPotency), ((int)PotencyCalculator.MainTarget(result.Baseline[0].Component!), (int)PotencyCalculator.MainTarget(result.Candidate[0].Component!)));
        Assert.Equal(2, result.Trend!.FirstHigher);

        var p = result.Practical!;
        Assert.Empty(p.Reasons);
        var active = Assert.Single(p.Scenarios);
        Assert.Equal("Barrage", active.State!.Condition);
        Assert.Equal((singleActive, areaActive), active.Potencies!.Value);
        Assert.Equal(activeFrom, active.Trend.FirstHigher);
        Assert.Null(active.Trend.EqualAt);

        // 値はゲームデータから求めたもの(単体技は乱れ撃ちの説明文の回数 × 単体技の説明文の威力)。
        var granted = Profile(single, Bard, level).Components.Single(c => c.GrantedByActionId == Barrage);
        Assert.Equal(singleActive, (int)PotencyCalculator.MainTarget(granted));
        Assert.Equal(areaActive, Profile(area, Bard, level).Components.Single(c => c.Condition?.Text == "Barrage").Value);
    }

    /// <summary>乱れ撃ちを習得する前は、効果中の比較がない。失敗ではないので「直接威力のみ」は付けない。</summary>
    [Theory]
    [InlineData(37)]
    [InlineData(25)]
    public void Barrage_NotLearned_IsNotAFailure(int level)
    {
        var p = Evaluate("brd-hawks-eye", level).Practical!;
        Assert.Equal([PracticalReason.NotApplicableAtLevel], p.Reasons);
        Assert.False(p.Failed);
        Assert.Equal(["2体以上でワイドボレーより低威力(範囲はすべての敵に命中時)"], Lines(ResxLocalizer.Japanese, StraightShot, Bard, level));
    }

    /// <summary>
    /// 乱れ撃ちの説明文の回数が変わると、単体技の効果中の値がなくなる。範囲技の値だけで比べず(片側だけの値で比べない)、
    /// 習得しているのに計算できないので「直接威力のみ」を付ける。
    /// </summary>
    [Fact]
    public void Barrage_ChangedDescription_FallsBackToDirectOnly()
    {
        var p = Practical("brd-hawks-eye", change: Replace(Barrage, "three times", "four times"));
        Assert.Equal([PracticalReason.StateIncomplete], p.Reasons);
        Assert.True(p.Failed);
    }

    /// <summary>通常表示: 効果中と効果なしの逆転対象数を、条件ごとの行で書く。単体技と範囲技のどちらから見ても同じ対象数。</summary>
    [Fact]
    public void Barrage_Normal_BothDirections()
    {
        Assert.Equal(
            [
                "シャドウバイトとの比較(範囲はすべての敵に命中時)：",
                " ・乱れ撃ちの効果中: 3体以上でシャドウバイトより低威力",
                " ・乱れ撃ちの効果なし: 2体以上でシャドウバイトより低威力",
                "乱れ撃ちの効果中の合計威力：840（280×3回）",
            ],
            Lines(ResxLocalizer.Japanese, RefulgentArrow, Bard));
        Assert.Equal(
            [
                "リフルジェントアローとの比較(範囲はすべての敵に命中時)：",
                " ・乱れ撃ちの効果中: 3体以上でリフルジェントアローより高威力",
                " ・乱れ撃ちの効果なし: 2体以上でリフルジェントアローより高威力",
            ],
            WithoutRelative(Lines(ResxLocalizer.Japanese, Shadowbite, Bard)));
        Assert.Equal(
            [
                "Compared with Shadowbite (AoE hits every enemy):",
                " ・While under Barrage: Lower total potency than Shadowbite with 3+ targets",
                " ・Without Barrage: Lower total potency than Shadowbite with 2+ targets",
                "Total potency under Barrage: 840 (280 × 3 hits)",
            ],
            Lines(ResxLocalizer.English, RefulgentArrow, Bard));
        Assert.Equal(
            [
                "Compared with Refulgent Arrow (AoE hits every enemy):",
                " ・While under Barrage: Higher total potency than Refulgent Arrow with 3+ targets",
                " ・Without Barrage: Higher total potency than Refulgent Arrow with 2+ targets",
            ],
            WithoutRelative(Lines(ResxLocalizer.English, Shadowbite, Bard)));
    }

    /// <summary>レベル同期: Lv71 はワイドボレー(効果中4体以上)、Lv50 はストレートショット(効果中3体以上)。</summary>
    [Theory]
    [InlineData(RefulgentArrow, 71, "ワイドボレーとの比較(範囲はすべての敵に命中時)：", " ・乱れ撃ちの効果中: 4体以上でワイドボレーより低威力")]
    [InlineData(WideVolley, 71, "リフルジェントアローとの比較(範囲はすべての敵に命中時)：", " ・乱れ撃ちの効果中: 4体以上でリフルジェントアローより高威力")]
    [InlineData(StraightShot, 50, "ワイドボレーとの比較(範囲はすべての敵に命中時)：", " ・乱れ撃ちの効果中: 3体以上でワイドボレーより低威力")]
    [InlineData(WideVolley, 50, "ストレートショットとの比較(範囲はすべての敵に命中時)：", " ・乱れ撃ちの効果中: 3体以上でストレートショットより高威力")]
    public void Barrage_Normal_LevelSync(uint id, int level, string heading, string active)
    {
        var lines = Lines(ResxLocalizer.Japanese, id, Bard, level);
        Assert.Equal([heading, active], lines.Take(2));
        Assert.Contains(lines[2], new[] { " ・乱れ撃ちの効果なし: 2体以上でワイドボレーより低威力", " ・乱れ撃ちの効果なし: 2体以上でリフルジェントアローより高威力", " ・乱れ撃ちの効果なし: 2体以上でストレートショットより高威力" });
    }

    /// <summary>
    /// 詳細表示: 先頭の結論は通常表示と同じ条件ごとの行。効果中の比較のまとまりには結論を繰り返さず、両側の威力だけを書く。
    /// 効果なしの比較(直接威力)のまとまりは従来どおり。
    /// </summary>
    [Theory]
    [InlineData(RefulgentArrow, "シャドウバイトより低威力")]
    [InlineData(Shadowbite, "リフルジェントアローより高威力")]
    public void Barrage_Detailed_MatchesNormal(uint id, string conclusion)
    {
        var detailed = Lines(ResxLocalizer.Japanese, id, Bard, mode: TooltipDisplayMode.Detailed);
        Assert.Equal($" ・乱れ撃ちの効果中: 3体以上で{conclusion}", detailed[1]);
        Assert.Equal($" ・乱れ撃ちの効果なし: 2体以上で{conclusion}", detailed[2]);
        Assert.Contains(" ・乱れ撃ち: リフルジェントアロー 840、シャドウバイト 300", detailed);
        Assert.DoesNotContain(detailed, l => l.Contains("が上回る", StringComparison.Ordinal));
        Assert.Contains(" ・効果なしで逆転する対象数: 2体以上", detailed);

        var english = Lines(ResxLocalizer.English, id, Bard, mode: TooltipDisplayMode.Detailed);
        Assert.Contains(" ・Barrage: Refulgent Arrow 840; Shadowbite 300", english);
    }

    /// <summary>効果なしの結論を並べる指定は、効果中の比較だけに使える。指定のない効果中の比較(ナイト)は、効果中の結論だけ。</summary>
    [Fact]
    public void CompareWithout_IsOnlyForStateVariants()
    {
        var set = ComparisonRuleSet.Parse("""
            {"schemaVersion":1,"rules":[{"id":"x","kind":"targetCount","metric":"damage","jobs":[23],"basis":"sharedResource","baseline":[{"series":[98]}],"candidate":[{"series":[36974]}],
            "practical":{"kind":"recastReduction","reducedActions":[{"series":[1]}],"compareWithout":true}}]}
            """);
        Assert.Contains(set.Issues, i => i.Contains("効果なしの結論を並べる指定", StringComparison.Ordinal));
        Assert.False(Rules.Rules.Single(r => r.Id == "pld-holy").Practical!.CompareWithout);
        Assert.True(Rules.Rules.Single(r => r.Id == "brd-hawks-eye").Practical!.CompareWithout);
    }
}
