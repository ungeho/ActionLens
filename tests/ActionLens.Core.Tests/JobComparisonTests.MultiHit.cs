// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Localization;
using ActionLens.Core.Potency;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// 複数回攻撃の威力(1回分×回数、合計とみなした値、別の効果中に変わる回数)と、その合計の表示。
/// 通常ジョブで1回の使用が複数回攻撃になるのは、夢幻三段(1回分×3回)、カーヴ・アンド・スピット(合計とみなす)、
/// 乱れ撃ち効果中のストレートショット・リフルジェントアロー(3回)だけ(docs/data の action_potency_summary の「複数回攻撃」)。
/// </summary>
public partial class JobComparisonTests
{
    private const int Archer = 5, Bard = 23, DarkKnight = 32;
    private const uint DreamWithinADream = 3566, CarveAndSpit = 3643, Barrage = 107, StraightShot = 98, RefulgentArrow = 7409, FastBlade = 9;

    private static IReadOnlyList<string> Lines(ILocalizer loc, uint id, int job, int level = 100, TooltipDisplayMode mode = TooltipDisplayMode.Normal) =>
        TooltipRow.ToPlain(new PerformanceTooltipFormatter(loc, loc == ResxLocalizer.English ? NameEn : NameJa)
            .Format(mode, id, Analyzer().Analyze(id, ComparisonContext.ForLevel(job, level))!));

    private static PotencyComponent Component(int value, int? lessPercent, int hits) => new()
    {
        Kind = PotencyKind.Damage,
        Value = value,
        Hits = hits,
        Falloff = lessPercent is { } p ? new FalloffExpression($"{p}% less", FalloffForm.ReducedBy, p) : null,
        SourceLine = string.Empty,
    };

    private static PotencyProfile Profile(uint id, int job, int level = 100, Func<ActionFacts, ActionFacts>? change = null) =>
        new PotencyRepository(new Catalog { Change = change ?? (f => f) }).Get(id, job, level)!;

    // ---- 夢幻三段: 説明文が1回あたりの威力を書く ----

    /// <summary>「each hit with a potency of 180」の3回。合計は 180×3 = 540。習得から Lv100 まで同じ。</summary>
    [Theory]
    [InlineData(56)]
    [InlineData(90)]
    [InlineData(100)]
    public void DreamWithinADream_TotalIsPerHitTimesHits(int level)
    {
        var c = Assert.Single(Profile(DreamWithinADream, Ninja, level).Components);
        Assert.Equal((180, 3, (int?)null, (uint?)null), (c.Value, c.Hits, c.HitsInTotal, c.GrantedByActionId));
        Assert.Equal(540, PotencyCalculator.MainTarget(c));

        Assert.Equal(["合計威力：540（180×3回）"], Lines(ResxLocalizer.Japanese, DreamWithinADream, Ninja, level));
        Assert.Equal(["Total potency: 540 (180 × 3 hits)"], Lines(ResxLocalizer.English, DreamWithinADream, Ninja, level));
    }

    /// <summary>詳細表示は、説明文の値が1回あたりであることを根拠として添える。</summary>
    [Fact]
    public void DreamWithinADream_Detailed_ShowsTheBreakdown()
    {
        Assert.Equal(["合計威力：540（180×3回）", "説明文の威力180は1回あたりの値で、3回攻撃する"], Lines(ResxLocalizer.Japanese, DreamWithinADream, Ninja, mode: TooltipDisplayMode.Detailed));
        Assert.Equal(
            ["Total potency: 540 (180 × 3 hits)", "The listed potency 180 is per hit, with 3 hits"],
            Lines(ResxLocalizer.English, DreamWithinADream, Ninja, mode: TooltipDisplayMode.Detailed));
    }

    // ---- カーヴ・アンド・スピット: 説明文の値を合計とみなす(二重に掛けない) ----

    /// <summary>合計とみなした値は回数を掛けない。Lv93 は 510、Lv94 からは 540。比較の結論は変えない。</summary>
    [Theory]
    [InlineData(93, 510)]
    [InlineData(100, 540)]
    public void CarveAndSpit_ListedTotal_IsNotMultiplied(int level, int total)
    {
        var c = Profile(CarveAndSpit, DarkKnight, level).FindPrimary(PotencyKind.Damage)!;
        Assert.Equal((total, 1, (int?)3), (c.Value, c.Hits, c.HitsInTotal));
        Assert.Equal(total, PotencyCalculator.MainTarget(c));

        Assert.Equal(
            ["3体以上でアビサルドレインより低威力(範囲はすべての敵に命中時)", $"合計威力：{total}（説明文の値を3回の攻撃の合計とみなす）"],
            Lines(ResxLocalizer.Japanese, CarveAndSpit, DarkKnight, level));
        Assert.Contains(
            $"Total potency: {total} (the listed value is treated as the total of 3 hits)", Lines(ResxLocalizer.English, CarveAndSpit, DarkKnight, level));
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, CarveAndSpit, DarkKnight, level), l => l.Contains('×', StringComparison.Ordinal));
    }

    /// <summary>詳細表示で、合計とみなす理由(比較の注記と同じ文)は1回だけ書く。</summary>
    [Fact]
    public void CarveAndSpit_Detailed_StatesTheTotalOnce()
    {
        var detailed = Lines(ResxLocalizer.Japanese, CarveAndSpit, DarkKnight, mode: TooltipDisplayMode.Detailed);
        Assert.Contains("合計威力：540（説明文の値を3回の攻撃の合計とみなす）", detailed);
        Assert.Single(detailed, l => l.Contains("3回の攻撃の合計とみなす(外部資料とログの集計による)", StringComparison.Ordinal));
    }

    /// <summary>合計とみなした値が「Potency is increased to」で上がる場合、上がった値が合計かは決まらないので、判定不能にする。</summary>
    [Fact]
    public void ListedTotal_IncreasedValue_IsIndeterminate()
    {
        var set = HitTotalSet.LoadEmbedded();
        var profile = PotencyParser.Parse(
            1, "Delivers a threefold attack with a potency of 540.\nPotency is increased to 600 when under the effect of Darkside.", 32, 100, set.Find(CarveAndSpit));
        Assert.Equal(PotencyStatus.Partial, profile.Status);
        Assert.Equal(UnsupportedReason.AmbiguousHitCount, Assert.Single(profile.Unsupported).Reason);

        // 1回あたりの値が上がる場合は、回数を引き継ぐ。
        var each = PotencyParser.Parse(
            1, "Delivers a threefold attack, each hit with a potency of 180.\nPotency is increased to 200 when under the effect of Darkside.", 32, 100);
        Assert.Equal([(180, 3), (200, 3)], each.Components.Select(c => (c.Value, c.Hits)));
    }

    // ---- 乱れ撃ち: 別のアクションの効果中に回数が変わる ----

    /// <summary>
    /// 乱れ撃ちの説明文が「Refulgent Arrow will strike the selected target three times」と書くので、効果中は 1回分×3回。
    /// 無条件の値(1回分)は変えず、状態(Barrage)の条件付きの値を加える。Lv70 からリフルジェントアロー、それより前はストレートショット。
    /// </summary>
    [Theory]
    [InlineData(RefulgentArrow, Bard, 100, 280)]
    [InlineData(RefulgentArrow, Bard, 93, 260)]
    [InlineData(StraightShot, Bard, 69, 200)]
    [InlineData(StraightShot, Bard, 38, 200)]
    [InlineData(StraightShot, Archer, 50, 200)]
    public void Barrage_TriplesTheHits(uint id, int job, int level, int perHit)
    {
        var profile = Profile(id, job, level);
        Assert.Equal((perHit, 1), (profile.FindPrimary(PotencyKind.Damage)!.Value, profile.FindPrimary(PotencyKind.Damage)!.Hits));
        var granted = Assert.Single(profile.Components, c => c.GrantedByActionId != null);
        Assert.Equal((perHit, 3, Barrage, PotencyConditionKind.State, "Barrage"), (granted.Value, granted.Hits, granted.GrantedByActionId!.Value, granted.Condition!.Kind, granted.Condition.Text));
        Assert.Equal(perHit * 3, PotencyCalculator.MainTarget(granted));
        Assert.Contains("will strike the selected target three times", granted.SourceLine, StringComparison.Ordinal);

        Assert.Contains($"乱れ撃ちの効果中の合計威力：{perHit * 3}（{perHit}×3回）", Lines(ResxLocalizer.Japanese, id, job, level));
        Assert.Contains($"Total potency under Barrage: {perHit * 3} ({perHit} × 3 hits)", Lines(ResxLocalizer.English, id, job, level));
    }

    /// <summary>乱れ撃ちを習得する前(Lv37)と、ストレートショットがリフルジェントアローに変わった後(Lv70 の吟遊詩人)は、回数を変えない。</summary>
    [Theory]
    [InlineData(StraightShot, Bard, 37)]
    [InlineData(StraightShot, Bard, 70)]
    public void Barrage_OnlyWhenTheDescriptionNamesTheAction(uint id, int job, int level)
    {
        Assert.DoesNotContain(Profile(id, job, level).Components, c => c.GrantedByActionId != null || c.Hits > 1);
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, id, job, level), l => l.Contains("合計威力", StringComparison.Ordinal));
    }

    /// <summary>乱れ撃ちの説明文の回数や技の名前が変わったら、加えない(推測しない)。</summary>
    [Theory]
    [InlineData("three times", "four times")]
    [InlineData("will strike the selected", "can strike the selected")]
    public void Barrage_ChangedDescription_AddsNothing(string from, string to)
    {
        var profile = Profile(RefulgentArrow, Bard, change: Replace(Barrage, from, to));
        Assert.DoesNotContain(profile.Components, c => c.GrantedByActionId != null);
        Assert.Equal(PotencyStatus.Parsed, profile.Status);
    }

    /// <summary>詳細表示は、回数の根拠(乱れ撃ちの説明文)を添える。効果なしの直接威力の比較(280 対 200×N)は変えない。</summary>
    [Fact]
    public void Barrage_Detailed_ShowsTheSourceAndKeepsTheComparison()
    {
        Assert.Contains(
            "回数は乱れ撃ちの説明文による(3回)。1回あたりの威力はリフルジェントアローの説明文の威力280",
            Lines(ResxLocalizer.Japanese, RefulgentArrow, Bard, mode: TooltipDisplayMode.Detailed));

        var result = Evaluate("brd-hawks-eye");
        Assert.Equal(ComparisonStatus.Comparable, result.Status);
        Assert.Equal(2, result.Trend!.FirstHigher);
        Assert.Equal(280, PotencyCalculator.MainTarget(result.Baseline.Single().Component!));
    }

    [Theory]
    [InlineData("""{"sourceActionId":107,"hits":1,"actionIds":[98],"evidence":"x","sources":["x"]}""")]
    [InlineData("""{"sourceActionId":107,"hits":3,"actionIds":[],"evidence":"x","sources":["x"]}""")]
    [InlineData("""{"sourceActionId":107,"hits":3,"actionIds":[107],"evidence":"x","sources":["x"]}""")]
    [InlineData("""{"sourceActionId":107,"hits":3,"actionIds":[98],"evidence":"","sources":["x"]}""")]
    [InlineData("""{"sourceActionId":107,"hits":3,"actionIds":[3643],"evidence":"x","sources":["x"]}""")]
    public void HitGrant_RequiresEvidenceAndNoOverlap(string grant)
    {
        var set = HitTotalSet.Parse($$"""
            {"schemaVersion":2,"actions":[{"actionId":3643,"hits":3,"expectedLines":["x"],"evidence":"x","sources":["x"]}],"grants":[{{grant}}]}
            """);
        Assert.Single(set.Issues);
        Assert.Empty(set.Grants);
    }

    [Fact]
    public void HitGrant_Embedded_IsBarrageOnly()
    {
        var set = HitTotalSet.LoadEmbedded();
        Assert.Empty(set.Issues);
        var grant = Assert.Single(set.Grants);
        Assert.Equal((Barrage, 3), (grant.SourceActionId, grant.Hits));
        Assert.Equal([StraightShot, RefulgentArrow], grant.ActionIds);
    }

    // ---- 単発攻撃と境界 ----

    /// <summary>単発攻撃には合計の行を加えない。比較に使うすべてのアクション(Lv100)で、合計の行は複数回攻撃の値を持つものだけ。</summary>
    [Fact]
    public void SingleHit_HasNoTotalLine()
    {
        Assert.DoesNotContain(Lines(ResxLocalizer.Japanese, FastBlade, Paladin), l => l.Contains("合計威力", StringComparison.Ordinal));
        foreach (var (id, s) in Source.Where(x => x.Value.Job != 36))
        {
            var analysis = Analyzer().Analyze(id, ComparisonContext.ForLevel(s.Job, 100));
            if (analysis == null)
            {
                continue;
            }

            var multi = analysis.Profile.Components.Any(c => c.Hits > 1 || c.HitsInTotal != null);
            var shown = new PerformanceTooltipFormatter(ResxLocalizer.Japanese, NameJa).Format(TooltipDisplayMode.Normal, id, analysis)
                .Any(l => l.StartsWith("合計威力：", StringComparison.Ordinal) || l.StartsWith("合計回復力：", StringComparison.Ordinal) || l.Contains("の合計威力：", StringComparison.Ordinal));
            Assert.True(multi == shown, $"{id} {s.NameJa}");
        }
    }

    /// <summary>減衰する複数回の範囲攻撃: 1回ごとに減衰し、回数を掛ける。対象ごとの切り捨ても1回ごと。</summary>
    [Fact]
    public void MultiHitFalloff_AppliesPerHit()
    {
        var c = Component(100, 50, hits: 3);
        Assert.Equal(300, PotencyCalculator.Total(c, 1, true));
        Assert.Equal(450, PotencyCalculator.Total(c, 2, true));
        Assert.Equal(600, PotencyCalculator.Total(c, 3, true));
        Assert.Equal(300, PotencyCalculator.Total(c, 3, false));

        var odd = Component(155, 35, hits: 2); // 追加対象は1回あたり 100.75
        Assert.Equal(310 + 201.5m, PotencyCalculator.Total(odd, 2, true));
        Assert.Equal(310 + 200m, PotencyCalculator.Total(odd, 2, true, PotencyRounding.FloorPerTarget));

        var formatter = new PerformanceTooltipFormatter(ResxLocalizer.Japanese, _ => "技");
        var profile = new PotencyProfile(1, 1, 100, "x", "x", [c], []);
        Assert.Contains(
            "合計威力：主対象300（100×3回）、2体目以降は1体あたり150（50×3回）",
            formatter.Format(TooltipDisplayMode.Normal, 1, new PerformanceInfo(profile, false, null, [], new Sustained.PotencyTimeline([], [], [], []), null)));
    }

    /// <summary>派生技と条件付きの追加攻撃も、攻撃回数を含めた値で比べる(1回分だけを使わない)。合計が同じなら結果も同じ。</summary>
    [Fact]
    public void Practical_FollowUpAndExtra_UseTheTotal()
    {
        var original = Practical("nin-two-mudra");
        var split = Practical("nin-two-mudra", change: f => f.Id switch
        {
            ForkedRaiju => DescriptionData.Replace(f, "with a potency of <if([gnum68==30],<if([gnum72>=94],700,560)>,560)>", "twofold, each hit with a potency of 350"),
            FleetingRaiju => DescriptionData.Replace(f, "with a potency of <if([gnum68==30],<if([gnum72>=94],700,560)>,560)>", "twofold, each hit with a potency of 350"),
            HollowNozuchi => DescriptionData.Replace(f, "damage with a potency of 70", "damage twofold, each hit with a potency of 35"),
            _ => f,
        });

        Assert.Empty(split.Reasons);
        Assert.Equal(700, split.FollowUp!.FollowUpPotency);
        Assert.Equal(70, Assert.Single(split.Extras).Potency);
        Assert.Equal(original.Scenarios.Select(s => s.Trend.Difference), split.Scenarios.Select(s => s.Trend.Difference));
    }
}
