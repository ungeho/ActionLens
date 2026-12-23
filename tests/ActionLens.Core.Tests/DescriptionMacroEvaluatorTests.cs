// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Text;

namespace ActionLens.Core.Tests;

/// <summary>
/// 入力は、ゲームバージョン 2026.11.25 の ActionTransient(英語)を ToMacroString() で取り出した実データ
/// (docs/調査報告_技術検証_2026-12-19.md 2.3 節)。色タグは一部を省略している。
/// </summary>
public class DescriptionMacroEvaluatorTests
{
    private const int WhiteMage = 24;
    private const int Conjurer = 6;

    private const string GlareIII =
        "Deals unaspected damage with a potency of <if([gnum68==24],<if([gnum72>=94],350,310)>,310)>.";

    private const string AfflatusMisery =
        "Deals unaspected damage to target and all enemies nearby it with a potency of " +
        @"<if([gnum68==24],<if([gnum72>=94],1\,400,1\,240)>,1\,240)> for the first enemy, and 50% less for all remaining enemies.";

    private const string PlenaryIndulgence =
        "via <colortype(500)><edgecolortype(501)>Medica<edgecolortype(0)><colortype(0)>, " +
        "<if([gnum68==24],<if([gnum72>=96],Medica III,Medica II)>,Medica II)>, " +
        @"<if([gnum68==24],<if([gnum72>=76],Cure III\, or Afflatus Rapture,or Cure III)>,or Cure III)>.<br>Cure Potency: 200";

    [Theory]
    [InlineData(WhiteMage, 100, "Deals unaspected damage with a potency of 350.")]
    [InlineData(WhiteMage, 94, "Deals unaspected damage with a potency of 350.")]
    [InlineData(WhiteMage, 93, "Deals unaspected damage with a potency of 310.")]
    [InlineData(Conjurer, 100, "Deals unaspected damage with a potency of 310.")]
    public void Evaluate_ResolvesNestedLevelAndJobConditions(int job, int level, string expected)
    {
        var result = DescriptionMacroEvaluator.Evaluate(GlareIII, job, level);

        Assert.Equal(expected, result.Text);
        Assert.True(result.IsFullyEvaluated);
    }

    [Theory]
    [InlineData(80, "1,240")]
    [InlineData(100, "1,400")]
    public void Evaluate_UnescapesCommasInsideBranches(int level, string potency)
    {
        var result = DescriptionMacroEvaluator.Evaluate(AfflatusMisery, WhiteMage, level);

        Assert.Contains($"potency of {potency} for the first enemy", result.Text);
    }

    [Theory]
    [InlineData(80, "via Medica, Medica II, Cure III, or Afflatus Rapture.\nCure Potency: 200")]
    [InlineData(100, "via Medica, Medica III, Cure III, or Afflatus Rapture.\nCure Potency: 200")]
    [InlineData(70, "via Medica, Medica II, or Cure III.\nCure Potency: 200")]
    public void Evaluate_RemovesColorTagsAndConvertsLineBreaks(int level, string expected)
    {
        var result = DescriptionMacroEvaluator.Evaluate(PlenaryIndulgence, WhiteMage, level);

        Assert.Equal(expected, result.Text);
        Assert.True(result.IsFullyEvaluated);
    }

    [Fact]
    public void Evaluate_ReportsUnknownParametersAndMacros()
    {
        // 魔獣使いのペット名(gnum110 と sheet マクロ)は扱わない。
        const string input = "Summons <if([gnum110>0],your <sheet(Pet,1,0)>,a familiar)> to fight.";

        var result = DescriptionMacroEvaluator.Evaluate(input, 43, 100);

        Assert.False(result.IsFullyEvaluated);
        Assert.Contains("gnum110", result.UnknownMacros);
        Assert.Equal("Summons a familiar to fight.", result.Text);
    }

    [Fact]
    public void Evaluate_KeepsUnknownMacroTextInOutput()
    {
        var result = DescriptionMacroEvaluator.Evaluate("A <sheet(Pet,1,0)> B", 43, 100);

        Assert.Equal("A <sheet(Pet,1,0)> B", result.Text);
        Assert.Contains("<sheet(", result.UnknownMacros);
    }

    [Fact]
    public void FindTagEnd_IgnoresComparisonOperatorsInsideCondition()
    {
        // 調査時の実装では、条件内の '>' をタグの終わりと誤認して評価が壊れた。
        const string tag = "<if([gnum72>=94],350,310)> tail";

        Assert.Equal(tag.IndexOf(" tail", StringComparison.Ordinal) - 1, DescriptionMacroEvaluator.FindTagEnd(tag, 0));
    }
}
