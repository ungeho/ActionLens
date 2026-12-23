// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Profiles;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>回復量シミュレーターのプロファイル比較(A: 基準、B: 比較対象)。</summary>
public class ProfileComparisonTests
{
    private const uint Cure = 120;
    private const uint Regen = 137;
    private const uint DivineBenison = 7432;
    private const uint Asylum = 3569;

    private static readonly Dictionary<uint, ActionFacts> Samples = new[] { "heal_samples_source", "sustained_samples_source", "whm_potency_source" }
        .SelectMany(n => JsonDocument.Parse(DescriptionData.Read($"{n}_2026.11.25.json"))
            .RootElement.GetProperty("actions").EnumerateArray())
        .Select(e => e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!)
        .GroupBy(f => f.Id)
        .ToDictionary(g => g.Key, g => g.First());

    private static readonly HealModelSet Data = HealModelSet.LoadEmbedded();

    private static readonly ProfileDerivation WhiteMage = new(MainStatKind.Mind, 115, 30, 3, false);

    private static StatsProfile Profile(string id, int mind, int weapon = 139, bool food = false, int tribe = 1, int level = 100, int job = 24,
        CapturedRoleBonus? bonus = null, uint[]? statuses = null, bool? hasFoodOrMedicine = null, uint content = 0, DutyEntrySettings? entry = null,
        int? cap = null, ItemLevelCapSource? capSource = null, bool? capUncertain = null) => new(
        id, id,
        new Dictionary<string, int>
        {
            [AttributeKeys.Mind] = mind, [AttributeKeys.Vitality] = 3972, [AttributeKeys.Determination] = 2504, [AttributeKeys.CriticalHit] = 2526,
            [AttributeKeys.Tenacity] = 420, [AttributeKeys.SpellSpeed] = 1052, [AttributeKeys.MaximumHp] = 110513,
        },
        new CapturedWeapon(weapon, false, weapon, false, false, 710, 100, false),
        new CaptureConditions(
            job, level, tribe, false, cap, content, statuses ?? (food ? [48u] : []), hasFoodOrMedicine ?? food, 1, "2026.11.25.0000.0000", "0.0.0", DateTimeOffset.UnixEpoch,
            capSource, entry, capUncertain),
        bonus ?? new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));

    private static HealEstimate Estimate(uint id, StatsProfile p, RoleSelection? selection = null)
    {
        var stats = ProfileSimulation.ToHealStats(p, ProfileSimulation.Simulate(p, selection), WhiteMage);
        var profile = PotencyParser.Parse(id, Samples[id].EnglishDescription, stats.ClassJobId, stats.Level);
        return new HealEstimator(Data).Estimate(profile, new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile), stats)!;
    }

    private static readonly StatsProfile A = Profile("a", 4350);
    private static readonly StatsProfile B = Profile("b", 4567);

    /// <summary>差は通常時の中心値の B − A、変化率は A 基準。計算モデルの数値から求める(整形した文字列は使わない)。</summary>
    [Fact]
    public void Cure_DifferenceAndRatio_FromModelMidpoints()
    {
        var ea = Estimate(Cure, A);
        var eb = Estimate(Cure, B);
        var delta = Assert.Single(ProfileComparison.Compare(ea, eb));
        Assert.Equal(HealDeltaStatus.Computed, delta.Status);
        var ma = ea.Immediates[0].Normal!.Mid;
        var mb = eb.Immediates[0].Normal!.Mid;
        Assert.Equal(mb - ma, delta.Difference);
        Assert.Equal((mb - ma) / ma, delta.Ratio);
        Assert.True(delta.Ratio > 0);
        Assert.Equal(HealSummaryKind.Direct, delta.Shape.Kind);
    }

    /// <summary>直接回復、継続回復、バリアを混同しない(種類と発動条件で対応付け、種類どうしだけを比べる)。</summary>
    [Theory]
    [InlineData(Regen)]
    [InlineData(DivineBenison)]
    [InlineData(Asylum)]
    public void Values_AreMatchedByKindAndCondition(uint id)
    {
        var deltas = ProfileComparison.Compare(Estimate(id, A), Estimate(id, B));
        Assert.NotEmpty(deltas);
        Assert.All(deltas, d =>
        {
            Assert.NotNull(d.A);
            Assert.NotNull(d.B);
            Assert.Equal(d.A!.Key, d.B!.Key);
            Assert.Equal(d.A.Kind, d.B.Kind);
            Assert.Equal(d.A.Condition, d.B.Condition);
            Assert.Equal(d.A.Column, d.B.Column);
            Assert.Equal(d.A.Kind == HealSummaryKind.Barrier, d.A.Column == HealSummaryColumn.Barrier);
        });
        Assert.DoesNotContain(deltas, d => d.Shape.Kind == HealSummaryKind.Potency);
        Assert.Equal(deltas.Count, deltas.Select(d => d.Shape.Key).Distinct().Count());
    }

    [Fact]
    public void Values_IncludeConditionalHealsAndBarriersSeparately()
    {
        var e = Estimate(Cure, A);
        var conditional = e with
        {
            Immediates = [e.Immediates[0], e.Immediates[0] with { Condition = new PotencyCondition(PotencyConditionKind.State, "test") }],
        };
        var values = ProfileComparison.Values(conditional);
        Assert.Equal(2, values.Count);
        Assert.Null(values[0].Condition);
        Assert.Equal(PotencyConditionKind.State, values[1].Condition);
        Assert.NotEqual(values[0].Key, values[1].Key);

        Assert.Contains(ProfileComparison.Values(Estimate(DivineBenison, A)), v => v.Kind == HealSummaryKind.Barrier);
        Assert.Contains(ProfileComparison.Values(Estimate(Regen, A)), v => v.Kind is HealSummaryKind.SustainedTotal or HealSummaryKind.SustainedPerTick);
    }

    /// <summary>基準が 0 なら変化率を出さない。片方が計算できなければ差も出さない。片方にしかない値は比べない。</summary>
    [Fact]
    public void Ratio_IsOmittedForZeroOrUncomputableBase()
    {
        var a = Estimate(Cure, A);
        var b = Estimate(Cure, B);
        var zero = a with { Immediates = [a.Immediates[0] with { Normal = new HpRange(0, 0) }] };
        var baseZero = Assert.Single(ProfileComparison.Compare(zero, b));
        Assert.Equal(HealDeltaStatus.BaseZero, baseZero.Status);
        Assert.Null(baseZero.Ratio);
        Assert.Equal(b.Immediates[0].Normal!.Mid, baseZero.Difference);

        var missing = a with { Immediates = [a.Immediates[0] with { Normal = null, Critical = null, Unsupported = HpUnsupportedReason.LevelCoefficient }] };
        var notComputable = Assert.Single(ProfileComparison.Compare(missing, b));
        Assert.Equal(HealDeltaStatus.NotComputable, notComputable.Status);
        Assert.Null(notComputable.Difference);
        Assert.Null(notComputable.Ratio);
        Assert.Equal(HpUnsupportedReason.LevelCoefficient, notComputable.A!.Unsupported);

        Assert.All(ProfileComparison.Compare(a, Estimate(Regen, B)), d => Assert.Equal(HealDeltaStatus.Unmatched, d.Status));
        Assert.All(ProfileComparison.Compare(a, null), d => Assert.Equal(HealDeltaStatus.Unmatched, d.Status));
    }

    /// <summary>未検証の条件は A・B ごとに残す(差を出しても消さない)。</summary>
    [Fact]
    public void Unverified_IsKeptPerSide()
    {
        var a = Estimate(Cure, A);
        var b = Estimate(Cure, B);
        var marked = b with { Immediates = [b.Immediates[0] with { Unverified = [UnverifiedCondition.ItemLevelSync] }] };
        var delta = Assert.Single(ProfileComparison.Compare(a, marked));
        Assert.True(delta.HasUnverified);
        Assert.Contains(UnverifiedCondition.ItemLevelSync, delta.B!.Unverified);
        Assert.Equal(HealDeltaStatus.Computed, delta.Status);
    }

    [Fact]
    public void Compatibility_RequiresSameJobAndLevel()
    {
        Assert.Equal(ComparisonCompatibility.Comparable, ProfileComparison.Compatibility(A, B));
        Assert.Equal(ComparisonCompatibility.DifferentJob, ProfileComparison.Compatibility(A, Profile("x", 4350, job: 28)));
        Assert.Equal(ComparisonCompatibility.DifferentLevel, ProfileComparison.Compatibility(A, Profile("x", 4350, level: 90)));
    }

    /// <summary>装備以外の条件が違えば、差を装備だけによるものと断定しない(違いを列挙する)。</summary>
    [Fact]
    public void ConditionDifferences_AreListed()
    {
        string[] keys = [AttributeKeys.Mind, AttributeKeys.Determination];
        var same = ProfileComparison.Compare(A, ProfileSimulation.Simulate(A, null), B, ProfileSimulation.Simulate(B, null), keys);
        Assert.True(same.SameRecordedConditions);
        Assert.Empty(same.Unrecorded);
        var mind = same.Attributes.Single(x => x.Key == AttributeKeys.Mind);
        Assert.Equal(217, mind.Difference);

        var food = Profile("f", 4567, food: true, tribe: 2);
        var differs = ProfileComparison.Compare(A, ProfileSimulation.Simulate(A, null), food, ProfileSimulation.Simulate(food, null), keys);
        Assert.Contains(ProfileConditionDifference.Food, differs.Differences);
        Assert.Contains(ProfileConditionDifference.Tribe, differs.Differences);
        Assert.False(differs.SameRecordedConditions);
        Assert.Contains(ProfileConditionUnrecorded.FoodKind, ProfileComparison.Compare(food, ProfileSimulation.Simulate(food, null), food with { Id = "g" }, ProfileSimulation.Simulate(food, null), keys).Unrecorded);
    }

    /// <summary>ロールボーナスは既存の仕組みで A・B 別に変える。率や暫定値かどうかが違えば条件の違いとし、元のプロファイルは変えない。</summary>
    [Fact]
    public void RoleBonus_IsPerSide_AndProfilesStayUnchanged()
    {
        var original = new Dictionary<string, int>(B.Attributes);
        var selection = new RoleSelection(true, new HashSet<PartyBonusRole> { PartyBonusRole.Tank, PartyBonusRole.Healer, PartyBonusRole.MagicalRanged, PartyBonusRole.Melee, PartyBonusRole.PhysicalRanged });
        var simulatedB = ProfileSimulation.Simulate(B, selection);
        Assert.Equal(SimulationBonusStatus.Provisional, simulatedB.Status);
        Assert.Equal(original, B.Attributes);

        var summary = ProfileComparison.Compare(A, ProfileSimulation.Simulate(A, null), B, simulatedB, [AttributeKeys.Mind]);
        Assert.Contains(ProfileConditionDifference.RoleBonus, summary.Differences);
        Assert.Equal(RoleBonusRules.Apply(4567, 5), summary.Attributes.Single().B);

        var deltas = ProfileComparison.Compare(Estimate(Cure, A), Estimate(Cure, B, selection));
        Assert.True(Assert.Single(deltas).Difference > ProfileComparison.Compare(Estimate(Cure, A), Estimate(Cure, B)).Single().Difference);

        // キャプチャ時のボーナスが不明なら、同じとも違うとも言えない(記録なし。違いとも一致とも扱わない)。
        var unknown = Profile("u", 4567, bonus: new CapturedRoleBonus([], BonusCertainty.Unknown, BonusBasis.Solo));
        var withUnknown = ProfileComparison.Compare(A, ProfileSimulation.Simulate(A, null), unknown, ProfileSimulation.Simulate(unknown, null), []);
        Assert.DoesNotContain(ProfileConditionDifference.RoleBonus, withUnknown.Differences);
        Assert.Contains(ProfileConditionUnrecorded.RoleBonus, withUnknown.Unrecorded);
    }

    private static readonly RoleSelection FiveRoles =
        new(true, new HashSet<PartyBonusRole> { PartyBonusRole.Tank, PartyBonusRole.Healer, PartyBonusRole.Melee, PartyBonusRole.PhysicalRanged, PartyBonusRole.MagicalRanged });

    private static ProfileComparisonSummary Summary(StatsProfile a, StatsProfile b, RoleSelection? selectionB = null, string[]? keys = null) =>
        ProfileComparison.Compare(a, ProfileSimulation.Simulate(a, null), b, ProfileSimulation.Simulate(b, selectionB), keys ?? []);

    /// <summary>ロールボーナスを変えた側の最大HP は推定できない。差なし(±0)と区別し、原本は変えない。</summary>
    [Fact]
    public void MaximumHp_IsNotComparedWhenNotEstimable()
    {
        string[] keys = [AttributeKeys.MaximumHp];
        var same = Assert.Single(Summary(A, B, keys: keys).Attributes);
        Assert.Equal(0, same.Difference);
        Assert.False(same.NotEstimable);

        var changed = Assert.Single(Summary(A, B, FiveRoles, keys).Attributes);
        Assert.Equal(AttributeValueStatus.Available, changed.StatusA);
        Assert.Equal(AttributeValueStatus.NotEstimable, changed.StatusB);
        Assert.True(changed.NotEstimable);
        Assert.Null(changed.Difference);
        Assert.Null(changed.B);
        Assert.Equal(110513, B.Attribute(AttributeKeys.MaximumHp));

        var missing = Assert.Single(Summary(A, B, keys: [AttributeKeys.MaximumHp, AttributeKeys.Strength]).Attributes);
        Assert.Equal(AttributeKeys.MaximumHp, missing.Key);
    }

    /// <summary>食事と薬は、状態の記録(48・49)から別々に比べる。種類は記録していないので一致とは言わない。</summary>
    [Fact]
    public void FoodAndMedicine_AreComparedSeparately()
    {
        var foodOnly = Profile("f", 4350, statuses: [48], hasFoodOrMedicine: true);
        var medicineOnly = Profile("m", 4350, statuses: [49], hasFoodOrMedicine: true);
        var both = Profile("fm", 4350, statuses: [48, 49], hasFoodOrMedicine: true);

        var swapped = Summary(foodOnly, medicineOnly);
        Assert.Contains(ProfileConditionDifference.Food, swapped.Differences);
        Assert.Contains(ProfileConditionDifference.Medicine, swapped.Differences);
        Assert.DoesNotContain(ProfileConditionDifference.FoodOrMedicine, swapped.Differences);

        var addMedicine = Summary(foodOnly, both);
        Assert.Equal([ProfileConditionDifference.Medicine], addMedicine.Differences);
        Assert.Contains(ProfileConditionUnrecorded.FoodKind, addMedicine.Unrecorded);
        Assert.DoesNotContain(ProfileConditionUnrecorded.MedicineKind, addMedicine.Unrecorded);

        // 有無と状態の記録が合わない(手で直した保存値など): 有無だけを比べ、区別は記録なしとする。
        var inconsistent = Profile("x", 4350, statuses: [], hasFoodOrMedicine: true);
        var summary = Summary(inconsistent, foodOnly);
        Assert.Empty(summary.Differences);
        Assert.Contains(ProfileConditionUnrecorded.FoodOrMedicineSplit, summary.Unrecorded);
        Assert.Contains(ProfileConditionDifference.FoodOrMedicine, Summary(inconsistent, A).Differences);
    }

    /// <summary>入場の設定と上限の根拠は、両方に記録があるときだけ比べる。記録がなければ一致とは扱わない。</summary>
    [Fact]
    public void DutyEntryAndCapBasis_AreComparedOnlyWhenRecorded()
    {
        var all = new DutyEntrySettings(true, true, true, true);
        var noMinimum = all with { MinimumItemLevel = false };
        StatsProfile InDuty(string id, DutyEntrySettings? entry, ItemLevelCapSource? source = ItemLevelCapSource.MinimumItemLevel, bool? uncertain = false) =>
            Profile(id, 4350, content: 939, entry: entry, cap: 635, capSource: source, capUncertain: uncertain);

        var differs = Summary(InDuty("a", all), InDuty("b", noMinimum));
        Assert.Contains(ProfileConditionDifference.DutyEntry, differs.Differences);
        Assert.DoesNotContain(ProfileConditionUnrecorded.DutyEntry, differs.Unrecorded);

        var same = Summary(InDuty("a", all), InDuty("b", all));
        Assert.True(same.SameRecordedConditions);
        Assert.Empty(same.Unrecorded);

        var old = Summary(InDuty("a", all), InDuty("b", null, null, null));
        Assert.DoesNotContain(ProfileConditionDifference.DutyEntry, old.Differences);
        Assert.DoesNotContain(ProfileConditionDifference.ItemLevelCapBasis, old.Differences);
        Assert.Contains(ProfileConditionUnrecorded.DutyEntry, old.Unrecorded);
        Assert.Contains(ProfileConditionUnrecorded.ItemLevelCapBasis, old.Unrecorded);

        // コンテンツの外どうし: 入場の設定はもともとない。
        Assert.DoesNotContain(ProfileConditionUnrecorded.DutyEntry, Summary(A, B).Unrecorded);
    }

    /// <summary>A・B に同じプロファイルを選べる。ロールボーナスは A・B で別に計算し、元のプロファイルは変えない。</summary>
    [Fact]
    public void SameProfile_CanBeCompared_WithIndependentRoleBonus()
    {
        Assert.Equal(ComparisonCompatibility.Comparable, ProfileComparison.Compatibility(A, A));
        var original = new Dictionary<string, int>(A.Attributes);

        var unchanged = Summary(A, A, keys: [AttributeKeys.Mind]);
        Assert.True(unchanged.SameRecordedConditions);
        Assert.Empty(unchanged.Unrecorded);
        var delta = Assert.Single(ProfileComparison.Compare(Estimate(Cure, A), Estimate(Cure, A)));
        Assert.Equal(HealDeltaStatus.Computed, delta.Status);
        Assert.Equal(0m, delta.Difference);
        Assert.Equal(0m, delta.Ratio);

        var simulatedA = ProfileSimulation.Simulate(A, null);
        var simulatedB = ProfileSimulation.Simulate(A, FiveRoles);
        Assert.Equal(SimulationBonusStatus.Captured, simulatedA.Status);
        Assert.Equal(SimulationBonusStatus.Provisional, simulatedB.Status);
        var bonus = ProfileComparison.Compare(A, simulatedA, A, simulatedB, [AttributeKeys.Mind]);
        Assert.Equal([ProfileConditionDifference.RoleBonus], bonus.Differences);
        Assert.Empty(bonus.Unrecorded);
        Assert.True(bonus.Attributes.Single().Difference > 0);
        Assert.True(ProfileComparison.Compare(Estimate(Cure, A), Estimate(Cure, A, FiveRoles)).Single().Ratio > 0);
        Assert.Equal(original, A.Attributes);

        // 同じプロファイルなら、記録がない条件も同じ値なので「記録なし」に挙げない。
        var food = Profile("f", 4350, food: true, content: 939);
        Assert.Empty(Summary(food, food).Unrecorded);
    }

    [Theory]
    [InlineData(0.05128, "+5.13%")]
    [InlineData(-0.1, "-10.00%")]
    [InlineData(0, "±0.00%")]
    public void FormatRatio(double ratio, string expected) => Assert.Equal(expected, ProfileComparison.FormatRatio((decimal)ratio));

    [Fact]
    public void FormatAmount_MatchesTooltipRounding()
    {
        Assert.Equal("38.96k", ProfileComparison.FormatAmount(38960m));
        Assert.Equal("+2.00k", ProfileComparison.FormatDifference(2000m));
        Assert.Equal("-850", ProfileComparison.FormatDifference(-850m));
        Assert.Equal("±0", ProfileComparison.FormatDifference(0m));
    }

    [Fact]
    public void Keys_AreRequired() =>
        Assert.All(SimulationText.CompareKeys, k => Assert.Contains(k, SimulationText.RequiredKeys));
}
