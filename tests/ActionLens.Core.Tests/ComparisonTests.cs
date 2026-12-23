// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Comparison;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tests;

public class ComparisonTests
{
    private const string Holy = "whm-glare-holy";
    private const string Rapture = "whm-solace-rapture";
    private const string Misery = "whm-glare-misery";
    private const string LilyCycle = "whm-glare-lily-cycle";

    private static readonly WhiteMageCatalog Catalog = new();

    private static PotencyComponent Component(int value, int? lessPercent = null, int hits = 1) => new()
    {
        Kind = PotencyKind.Damage,
        Value = value,
        Hits = hits,
        Falloff = lessPercent is { } p ? new FalloffExpression($"{p}% less", FalloffForm.ReducedBy, p) : null,
        SourceLine = string.Empty,
    };

    private static PotencyComponent Periodic(int value, int? duration) => new()
    {
        Kind = PotencyKind.DamageOverTime, Value = value, DurationSeconds = duration, SourceLine = string.Empty,
    };

    // ---- 計算 ----
    [Theory]
    [InlineData(100, null, 3, 300)]
    [InlineData(100, 50, 1, 100)]
    [InlineData(100, 50, 3, 200)]
    [InlineData(1400, 50, 2, 2100)]
    [InlineData(640, 40, 4, 1792)]
    public void Total_AddsMainAndAdditionalTargets(int potency, int? less, int targets, int expected) =>
        Assert.Equal(expected, PotencyCalculator.Total(Component(potency, less), targets, hitsMultipleTargets: true));

    [Fact]
    public void Total_SingleTargetAction_DoesNotGrow() =>
        Assert.Equal(350, PotencyCalculator.Total(Component(350), 8, hitsMultipleTargets: false));

    [Fact]
    public void Rounding_IsExplicit()
    {
        var component = Component(155, 35); // 追加対象は 100.75

        Assert.Equal(356.5m, PotencyCalculator.Total(component, 3, true));
        Assert.Equal(355m, PotencyCalculator.Total(component, 3, true, PotencyRounding.FloorPerTarget));
    }

    [Fact]
    public void Periodic_IsNotUsedForTargetCounts() =>
        Assert.Throws<ArgumentException>(() => PotencyCalculator.Total(Periodic(85, 30), 1, true));

    // ---- 白魔道士 ----
    [Theory]
    [InlineData(45, 127, 139, 2)]
    [InlineData(53, 127, 139, 2)]
    [InlineData(54, 3568, 139, 2)]
    [InlineData(64, 7431, 139, 2)]
    [InlineData(71, 7431, 139, 2)]
    [InlineData(72, 16533, 139, 3)]
    [InlineData(80, 16533, 139, 3)]
    [InlineData(81, 16533, 139, 3)]
    [InlineData(82, 25859, 25860, 3)]
    [InlineData(93, 25859, 25860, 3)]
    [InlineData(94, 25859, 25860, 3)]
    [InlineData(100, 25859, 25860, 3)]
    public void Holy_VersusGlare_AtEachUpgrade(int level, uint single, uint area, int firstHigher)
    {
        var result = Catalog.Evaluate(Holy, level);

        Assert.Equal(ComparisonStatus.Comparable, result.Status);
        Assert.Equal((single, area), (Assert.Single(result.Baseline).ActionId, Assert.Single(result.Candidate).ActionId));
        Assert.Empty(result.Table!.EqualTargets);
        Assert.Equal(firstHigher, result.Table.FirstHigher);
    }

    [Fact]
    public void Holy_BeforeItIsLearned_IsIndeterminate()
    {
        var result = Catalog.Evaluate(Holy, 44);

        Assert.Equal(ComparisonStatus.Indeterminate, result.Status);
        Assert.Null(result.Table);
        Assert.Equal(ComparisonReason.NotLearnedAtLevel, Assert.Single(result.Reasons).Reason);
    }

    [Fact]
    public void Level94Trait_ChangesPotency()
    {
        Assert.Equal(310, Catalog.Evaluate(Holy, 93).Table!.Rows[0].Baseline);
        Assert.Equal(350, Catalog.Evaluate(Holy, 94).Table!.Rows[0].Baseline);
    }

    [Theory]
    [InlineData(76, 700, 300, false)]
    [InlineData(84, 700, 300, false)]
    [InlineData(85, 800, 400, true)]
    [InlineData(100, 800, 400, true)]
    public void Rapture_VersusSolace_SeparatesEqualAndHigher(int level, int solace, int rapture, bool equalAtTwo)
    {
        var table = Catalog.Evaluate(Rapture, level).Table!;

        Assert.Equal((solace, rapture), ((int)table.Rows[0].Baseline, (int)table.Rows[0].Candidate));
        Assert.Equal(equalAtTwo ? [2] : [], table.EqualTargets);
        Assert.Equal(ComparisonOutcome.Lower, table.Rows[0].Outcome);
        Assert.Equal(equalAtTwo ? ComparisonOutcome.Equal : ComparisonOutcome.Lower, table.Rows[1].Outcome);
        Assert.Equal(3, table.FirstHigher);
    }

    /// <summary>追加回復は別の条件として計算し、通常の結果には混ぜない。対象は説明文の名前で決まる。</summary>
    [Fact]
    public void Indulgentia_IsASeparateScenario()
    {
        var result = Catalog.Evaluate(Rapture, 100);

        Assert.Equal(400, result.Table!.Rows[0].Candidate);
        Assert.NotNull(result.Bonus);
        Assert.Equal((7433u, 200, false, true), (result.Bonus.BonusActionId, result.Bonus.BonusPotency, result.Bonus.AppliesToBaseline, result.Bonus.AppliesToCandidate));
        Assert.Equal([600m, 1200m], result.Bonus.Table.Rows.Take(2).Select(r => r.Candidate));
        Assert.Equal(800, result.Bonus.Table.Rows[1].Baseline);
        Assert.Equal(2, result.Bonus.Table.FirstHigher);
        Assert.Empty(result.Bonus.Table.EqualTargets);
    }

    [Fact]
    public void TriggerNames_AreReadFromDescription() =>
        Assert.Equal(
            ["Afflatus Rapture", "Cure III", "Medica"],
            ComparisonEngine.TriggerActionNames("additional healing upon receiving HP recovery via Medica, Cure III, or Afflatus Rapture").Order());

    [Theory]
    [InlineData(74, 1240, 1160, ComparisonOutcome.Higher)]
    [InlineData(80, 1240, 1160, ComparisonOutcome.Higher)]
    [InlineData(82, 1240, 1240, ComparisonOutcome.Equal)]
    [InlineData(93, 1240, 1240, ComparisonOutcome.Equal)]
    [InlineData(94, 1400, 1400, ComparisonOutcome.Equal)]
    [InlineData(100, 1400, 1400, ComparisonOutcome.Equal)]
    public void LilyCycle_VersusFourGlares(int level, int cycle, int glares, ComparisonOutcome outcome)
    {
        var result = Catalog.Evaluate(LilyCycle, level);
        var row = result.Table!.Rows[0];

        Assert.Equal((ComparisonStatus.Comparable, 4), (result.Status, result.GcdCount));
        Assert.Equal((cycle, glares, outcome), ((int)row.Candidate, (int)row.Baseline, row.Outcome));
        Assert.Contains(RuleCondition.ThreeLilies, result.Rule.Conditions);
    }

    /// <summary>ミゼリの追加対象は50%減衰。単発の比較は、4 GCD の比較と別の結果になる。</summary>
    [Fact]
    public void Misery_SingleUse_IsSeparateFromTheCycle()
    {
        var single = Catalog.Evaluate(Misery, 100);

        Assert.Equal([1400m, 2100m, 2800m], single.Table!.Rows.Take(3).Select(r => r.Candidate));
        Assert.Equal(350, single.Table.Rows[0].Baseline);
        Assert.Equal(1, single.Table.FirstHigher);
        Assert.Contains(RuleCondition.BloodLilyReady, single.Rule.Conditions);
        // 対グレアガ(完成時・4GCD換算)と、対ホーリガ(完成時・4GCD換算)の4件。
        Assert.Equal(
            ["whm-glare-misery", "whm-glare-lily-cycle", "whm-misery-holy", "whm-lily-cycle-holy"],
            Catalog.Engine().Compare(16535, ComparisonContext.ForLevel(WhiteMageCatalog.Job, 100)).Select(r => r.Rule.Id));
    }

    // ---- 習得状態と選択 ----
    [Fact]
    public void UnfinishedQuest_FallsBackToThePreviousAction()
    {
        var result = Catalog.Evaluate(Holy, 60, id => id != 3568); // ストンガのクエストが未完了

        Assert.Equal(127u, Assert.Single(result.Baseline).ActionId);
    }

    [Fact]
    public void UnfinishedQuest_WithoutAlternative_IsIndeterminate()
    {
        var result = Catalog.Evaluate(Holy, 60, id => id != 139);

        Assert.Equal(ComparisonStatus.Indeterminate, result.Status);
        Assert.Contains(new ReasonEntry(ComparisonReason.NotUnlocked, 139), result.Reasons);
    }

    [Theory]
    [InlineData(25859, 100, 1)]
    [InlineData(25860, 100, 1)]
    [InlineData(16533, 100, 0)] // アップグレード前のグレア
    [InlineData(16533, 80, 1)]
    [InlineData(120, 100, 0)] // ルールのないケアル
    public void Compare_OnlyForActionsInUse(uint displayed, int level, int count) =>
        Assert.Equal(count, Catalog.Engine().Compare(displayed, ComparisonContext.ForLevel(WhiteMageCatalog.Job, level)).Count);

    [Fact]
    public void Compare_OtherJob_HasNoRule() =>
        Assert.Empty(Catalog.Engine().Compare(25860, ComparisonContext.ForLevel(28, 100)));

    // ---- 計算できない場合 ----
    [Theory]
    [InlineData("Deals damage with a potency of 150 to all nearby enemies.\nAdditional Effect: 20% chance potency will double", ComparisonReason.UnsupportedEffect)]
    [InlineData("Deals damage with a potency of 150 to all nearby enemies.\nDeals damage with a potency of 200 to all nearby enemies.", ComparisonReason.NoUniquePotency)]
    [InlineData("", ComparisonReason.UnsupportedEffect)]
    [InlineData("Stuns all nearby enemies.", ComparisonReason.NoUniquePotency)]
    public void UnparsedPotency_GivesNoResult(string description, ComparisonReason reason)
    {
        var catalog = new WhiteMageCatalog().With(25860, f => f with { EnglishDescription = description.Replace("\n", "<br>") });

        var result = catalog.Evaluate(Holy, 100);

        Assert.Equal(ComparisonStatus.Indeterminate, result.Status);
        Assert.Null(result.Table);
        Assert.Equal(new ReasonEntry(reason, 25860), Assert.Single(result.Reasons));
    }

    [Fact]
    public void UnknownArea_GivesNoResult()
    {
        var catalog = new WhiteMageCatalog().With(25860, f => f with { Area = f.Area with { CastType = 99 } });

        Assert.Equal(ComparisonReason.UnknownArea, Assert.Single(catalog.Evaluate(Holy, 100).Reasons).Reason);
    }

    [Fact]
    public void DifferentTiming_IsConditional()
    {
        var slow = new WhiteMageCatalog().With(25860, f => f with { Recast100ms = 35 }).Evaluate(Holy, 100);
        var ability = new WhiteMageCatalog().With(25860, f => f with { CooldownGroup = 5 }).Evaluate(Holy, 100);

        Assert.Equal((ComparisonStatus.Conditional, ComparisonReason.DifferentRecast), (slow.Status, Assert.Single(slow.Reasons).Reason));
        Assert.Equal((ComparisonStatus.Conditional, ComparisonReason.NotGlobalCooldown), (ability.Status, Assert.Single(ability.Reasons).Reason));
    }

    [Fact]
    public void DifferentGcdCount_IsConditional()
    {
        var rules = ComparisonRuleSet.Parse(RuleJson("""
            {"id":"x","kind":"sequence","metric":"damage","jobs":[24],"baseline":[{"series":[25859],"count":3}],"candidate":[{"series":[16535]}]}
            """));

        var result = Catalog.Engine(rules).Evaluate(Assert.Single(rules.Rules), ComparisonContext.ForLevel(24, 100));

        Assert.Equal(ComparisonReason.DifferentGcdCount, Assert.Single(result.Reasons).Reason);
        Assert.Equal(ComparisonStatus.Conditional, result.Status);
    }

    // ---- ルール ----
    [Fact]
    public void EmbeddedRules_AreValid()
    {
        var rules = ComparisonRuleSet.LoadEmbedded();

        Assert.Empty(rules.Issues);
        var whiteMage = rules.Rules.Where(r => r.Jobs.Contains(WhiteMageCatalog.Job)).ToList();
        Assert.Equal([Holy, Rapture, Misery, LilyCycle, "whm-misery-holy", "whm-lily-cycle-holy", "whm-glare4-holy"], whiteMage.Select(r => r.Id));
        Assert.All(
            whiteMage.SelectMany(r => r.Baseline.Concat(r.Candidate)),
            s => Assert.Equal(s.Series.Order().Count(), s.Series.Select(id => Catalog.Find(id)!).DistinctBy(f => f.RequiredLevel).Count()));
    }

    [Theory]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}]}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[24],"baseline":[{"series":[1],"count":4}],"candidate":[{"series":[2]}]}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[24],"baseline":[{"series":[]}],"candidate":[{"series":[2]}]}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[24],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"typo":1}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[24],"basis":"sameSlot","pairing":"falloffVersusArea","baseline":[{"series":[1]}],"candidate":[{"series":[2]}]}""")]
    [InlineData("""{"id":"x","kind":"sequence","metric":"damage","jobs":[24],"scope":"perUse","baseline":[{"series":[1],"count":2}],"candidate":[{"series":[2],"count":2}]}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"healing","jobs":[24],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"damageOverTime"}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[31],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"recastReduction"}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[31],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"recastReduction","reducedActions":[{"series":[3],"count":2}]}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[31],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"damageOverTime","stateActionId":4}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[31],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"damageOverTime","typo":1}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[19],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"stateVariants"}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[19],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"stateVariants","states":[{"condition":"A","effect":"a"},{"condition":"A","effect":"b"}]}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[19],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"stateVariants","states":[{"condition":"","effect":"a"}]}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[19],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"stateVariants","stateActionId":4,"states":[{"condition":"A","effect":"a"}]}}""")]
    [InlineData("""{"id":"x","kind":"targetCount","metric":"damage","jobs":[31],"baseline":[{"series":[1]}],"candidate":[{"series":[2]}],"practical":{"kind":"damageOverTime","states":[{"condition":"A","effect":"a"}]}}""")]
    public void InvalidRules_AreReported(string rule)
    {
        var rules = ComparisonRuleSet.Parse(RuleJson(rule));

        Assert.Empty(rules.Rules);
        Assert.Single(rules.Issues);
    }

    private static string RuleJson(string rule) => $$"""{"schemaVersion":1,"rules":[{{rule}}]}""";
}
