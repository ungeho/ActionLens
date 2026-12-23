// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Profiles;
using ActionLens.Core.Sustained;

namespace ActionLens.Core.Tests;

/// <summary>
/// 共有の形式が許す値の境界での計算(独立したコードレビューの指摘、2026-12-22)。
/// 欠けた能力値は 0 とみなさない。計算式の範囲外の低い値で負の回復量や矛盾した範囲を出さない。上限付近で桁あふれしない。
/// </summary>
public class ProfileBoundaryTests
{
    private static readonly Dictionary<uint, ActionFacts> Samples = new[] { "heal_samples_source", "sustained_samples_source", "whm_potency_source" }
        .SelectMany(n => JsonDocument.Parse(DescriptionData.Read($"{n}_2026.11.25.json"))
            .RootElement.GetProperty("actions").EnumerateArray())
        .Select(e => e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!)
        .GroupBy(f => f.Id)
        .ToDictionary(g => g.Key, g => g.First());

    private static readonly HealModelSet Data = HealModelSet.LoadEmbedded();
    private static readonly ProfileDerivation WhiteMage = new(MainStatKind.Mind, 115, 30, 3, false);
    private const uint Cure = 120;

    private static StatsProfile Profile(int mind, int level = 100, int weapon = 139, int other = 2500, int maxHp = 110513, params string[] without)
    {
        var attributes = new Dictionary<string, int>
        {
            [AttributeKeys.Mind] = mind, [AttributeKeys.Vitality] = other, [AttributeKeys.Determination] = other, [AttributeKeys.CriticalHit] = other,
            [AttributeKeys.Tenacity] = other, [AttributeKeys.SpellSpeed] = other, [AttributeKeys.MaximumHp] = maxHp,
        };
        foreach (var key in without)
        {
            attributes.Remove(key);
        }

        return new(
            "p", "p", attributes, new CapturedWeapon(weapon, false, weapon, false, false, 710, 100, false),
            new CaptureConditions(24, level, 1, false, null, 0, [], false, 1, "2026.11.25.0000.0000", "0.0.0", new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero)),
            new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));
    }

    private static HealEstimate? Estimate(uint id, StatsProfile p)
    {
        var stats = ProfileSimulation.ToHealStats(p, ProfileSimulation.Simulate(p, null), WhiteMage);
        var profile = PotencyParser.Parse(id, Samples[id].EnglishDescription, stats.ClassJobId, stats.Level);
        return new HealEstimator(Data).Estimate(profile, new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile), stats);
    }

    private static IEnumerable<HpRange> Ranges(HealEstimate e) =>
        e.Immediates.SelectMany(i => new[] { i.Normal, i.Critical })
            .Concat(e.Sustained.SelectMany(s => new[] { s.Immediate, s.Initial, s.Periodic }).OfType<HpEstimate>().SelectMany(i => new[] { i.Normal, i.Critical }))
            .Concat(e.Barriers.SelectMany(b => new[] { b.Normal, b.Critical, b.CriticalExtra }))
            .OfType<HpRange>();

    // ---- 欠けた能力値 ----

    /// <summary>推定に必要な能力値(主能力値、意志力、クリティカル、不屈、速度)の欠けを示す。最大HP は含めない(最大HP の効果だけが推定不能になる)。</summary>
    [Fact]
    public void MissingAttributes_ListsRequiredKeysOnly()
    {
        Assert.Empty(ProfileSimulation.MissingAttributes(Profile(4350), MainStatKind.Mind));
        Assert.Equal(
            [AttributeKeys.Mind, AttributeKeys.Determination],
            ProfileSimulation.MissingAttributes(Profile(4350, without: [AttributeKeys.Mind, AttributeKeys.Determination, AttributeKeys.MaximumHp, AttributeKeys.Vitality]), MainStatKind.Mind));
        Assert.Equal([AttributeKeys.SpellSpeed], ProfileSimulation.MissingAttributes(Profile(4350, without: AttributeKeys.SpellSpeed), MainStatKind.Mind));
        Assert.Equal([AttributeKeys.SpellSpeed], ProfileSimulation.MissingAttributes(Profile(4350, without: AttributeKeys.SpellSpeed), MainStatKind.Strength).Skip(1));
    }

    /// <summary>欠けたプロファイルも読み込みは妨げない(保存ファイルと共有の両方)。</summary>
    [Fact]
    public void MissingAttributes_DoNotBlockLoading()
    {
        var partial = Profile(4350, without: [AttributeKeys.Determination, AttributeKeys.Tenacity]);
        var load = StatsProfileStore.Parse(StatsProfileStore.Serialize([partial]));
        Assert.True(load.CanSave);
        Assert.Equal(2, ProfileSimulation.MissingAttributes(Assert.Single(load.Profiles), MainStatKind.Mind).Count);

        var shared = StatsProfileShare.Import(StatsProfileShare.Export([partial]));
        Assert.True(shared.Succeeded);
        Assert.Equal(2, ProfileSimulation.MissingAttributes(Assert.Single(shared.Profiles!), MainStatKind.Mind).Count);
    }

    // ---- 極端に低い値 ----

    /// <summary>Lv90・MND 1 は型・範囲の検査には合格するが、主能力値の項が負になる。負の回復量を出さず、理由を示す。</summary>
    [Fact]
    public void MainStatTooLow_IsNotEstimated()
    {
        var low = Profile(1, level: 90);
        Assert.True(StatsProfileShare.Import(StatsProfileShare.Export([low])).Succeeded);

        foreach (var id in Samples.Keys)
        {
            if (Estimate(id, low) is not { } e)
            {
                continue;
            }

            Assert.All(Ranges(e), r => Assert.True(r.Minimum >= 0 && r.Minimum <= r.Maximum, $"{id}: {r}"));
        }

        var cure = Estimate(Cure, low)!;
        Assert.Equal(HpUnsupportedReason.MainStatTooLow, Assert.Single(cure.Immediates).Unsupported);
        Assert.Null(cure.Immediates[0].Normal);
    }

    /// <summary>主能力値の項がちょうど1以上なら推定する(境界)。通常の能力値の結果は変わらない。</summary>
    [Fact]
    public void MainStatTooLow_Boundary()
    {
        var level = Data.FindLevel(90)!;
        int Term(int main) => (int)decimal.Floor(100 + (level.Coefficient * (main - level.Main) / level.Main));
        var lowest = Enumerable.Range(1, level.Main).First(m => Term(m) >= 1);
        Assert.Equal(HpUnsupportedReason.MainStatTooLow, Estimate(Cure, Profile(lowest - 1, level: 90))!.Immediates[0].Unsupported);
        var ok = Estimate(Cure, Profile(lowest, level: 90))!.Immediates[0];
        Assert.Null(ok.Unsupported);
        Assert.True(ok.Normal!.Minimum >= 0 && ok.Normal.Minimum <= ok.Normal.Maximum);
    }

    // ---- 上限付近 ----

    /// <summary>
    /// 共有の形式が許す上限(能力値 9,999,999、武器 9,999、最大HP 9,999,999)で、単独の計算と A・B の比較、整形が桁あふれせずに終わる。
    /// 最大HP に基づくバリア(収録データでは最大 30%)は decimal で求める。
    /// </summary>
    [Fact]
    public void UpperBounds_SimulateCompareAndFormat()
    {
        var max = StatsProfileShare.MaximumAttribute;
        var high = Profile(max, weapon: StatsProfileShare.MaximumWeaponValue, other: max, maxHp: max);
        var normal = Profile(4350);
        Assert.True(StatsProfileShare.Import(StatsProfileShare.Export([high])).Succeeded);

        var maxHpBarriers = 0;
        foreach (var id in Samples.Keys)
        {
            if (Estimate(id, high) is not { } e)
            {
                continue;
            }

            Assert.All(Ranges(e), r => Assert.True(r.Minimum >= 0 && r.Minimum <= r.Maximum, $"{id}: {r}"));
            foreach (var b in e.Barriers.Where(b => b.Basis == BarrierBasis.PercentOfMaximumHp && b.Normal != null))
            {
                Assert.Equal(decimal.Floor((decimal)max * b.Value / 100), b.Normal!.Minimum);
                maxHpBarriers++;
            }

            foreach (var d in ProfileComparison.Compare(Estimate(id, normal), e))
            {
                if (d.Difference is { } diff)
                {
                    Assert.NotEmpty(ProfileComparison.FormatDifference(diff));
                    Assert.NotEmpty(ProfileComparison.FormatAmount(d.B!.Normal!.Mid));
                }

                if (d.Ratio is { } ratio)
                {
                    Assert.NotEmpty(ProfileComparison.FormatRatio(ratio));
                }
            }
        }

        Assert.True(maxHpBarriers > 0, "最大HP に基づくバリアのあるアクションが収録データにない");

        var summary = ProfileComparison.Compare(normal, ProfileSimulation.Simulate(normal, null), high, ProfileSimulation.Simulate(high, null), AttributeKeys.All);
        Assert.Contains(summary.Attributes, a => a.Key == AttributeKeys.Mind && a.Difference == max - 4350);
    }

    /// <summary>通常の能力値の結果は、境界の対応で変わらない(既存の期待値と同じ式)。</summary>
    [Fact]
    public void NormalStats_Unchanged()
    {
        var e = Estimate(Cure, Profile(4350))!;
        Assert.Null(e.Immediates[0].Unsupported);
        Assert.True(e.Immediates[0].Normal!.Minimum > 0);
    }
}
