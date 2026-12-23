// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Profiles;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>相当回復力の表示、HP回復量の推定、シミュレーション、プロファイルの比較が、同じ速度の補正を1回だけ使うことと、tick の種類ごとの根拠。</summary>
public class SpeedConsistencyTests
{
    private static readonly HealModelSet Models = HealModelSet.LoadEmbedded();

    private static readonly Dictionary<uint, ActionFacts> Samples = new[] { "heal_samples_source", "sustained_samples_source", "whm_potency_source" }
        .SelectMany(n => JsonDocument.Parse(DescriptionData.Read($"{n}_2026.11.25.json")).RootElement.GetProperty("actions").EnumerateArray())
        .Select(e => e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!)
        .GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First());

    /// <summary>継続効果のあるアクションと、使うジョブ。</summary>
    private static readonly List<(uint Id, int Job)> Sustained =
        [.. JsonDocument.Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "sustained_effects_2026.11.25.json"))).RootElement.GetProperty("actions").EnumerateArray()
            .Select(e => (e.GetProperty("id").GetUInt32(), e.GetProperty("jobs").EnumerateArray().Last().GetInt32()))];

    private static MainStatKind MainStat(int job) => job switch
    {
        6 or 24 or 28 or 33 or 40 => MainStatKind.Mind,
        7 or 25 or 26 or 27 or 35 or 36 or 42 => MainStatKind.Intelligence,
        5 or 23 or 29 or 30 or 31 or 38 => MainStatKind.Dexterity,
        _ => MainStatKind.Strength,
    };

    /// <summary>スペルスピード1160(×1.034)、スキルスピード 700(×1.013)。取り違えると値が変わる。</summary>
    private static CharacterStats Stats(int job, int spell = 1160, int skill = 700, int level = 100) =>
        new(job, level, MainStat(job), 6516, 115, 2807, 3276, 420, spell, 158, false, false, null, MainStat(job) == MainStatKind.Mind ? 30 : 0, 3, 200000, 1, false, job == 36) { SkillSpeed = skill };

    private static PerformanceInfo Analyze(uint id, CharacterStats? stats, int? job = null, ActionKind kind = ActionKind.Ability, IReadOnlySet<int>? usable = null, int requiredLevel = 1)
    {
        var facts = Samples[id] with { Kind = kind, UsableJobs = usable, RequiredLevel = requiredLevel };
        return new PerformanceAnalyzer(
                new PotencyRepository(new OneAction(facts)), new WhiteMageCatalog().Engine(), new SustainedResolver(SustainedEffectSet.LoadEmbedded()),
                new HealEstimator(Models), speed: new SpeedAdjuster(Models))
            .Analyze(id, new ComparisonContext(job ?? stats!.ClassJobId, stats?.Level ?? 100, _ => true), stats)!;
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value, ActionDiagnostics.JsonOptions);

    // ---- 相当回復力と推定の一致 ----

    /// <summary>すべての継続回復で、相当回復力 = 回復力 × 自己補正 × 速度。推定は同じ2つの倍率をそれぞれ1回だけ使い、片方だけが補正することはない。</summary>
    [Fact]
    public void EveryHealOverTime_UsesTheSameFactorOnce()
    {
        var applied = new List<uint>();
        var refused = new List<uint>();
        foreach (var (id, job) in Sustained)
        {
            var info = Analyze(id, Stats(job));
            if (info.Healing is not { } healing)
            {
                continue;
            }

            Assert.All(healing.Immediates, i => Assert.Equal(1, i.SpeedFactor));
            foreach (var hp in healing.Sustained)
            {
                Assert.True(hp.Immediate is null or { SpeedFactor: 1 });
                var x = Assert.Single(info.Speed, s => ReferenceEquals(s.Effect.Component, hp.Periodic.Component));
                if (x.Multiplier is not { } multiplier)
                {
                    Assert.True(hp.Periodic is { Unsupported: not null, Normal: null }, $"{id}");
                    refused.Add(id);
                    continue;
                }

                Assert.Equal(1.034m, multiplier);
                Assert.Equal(x.Ticks!.Periodic, hp.Periodic.Potency * hp.Periodic.ModifierFactor * hp.Periodic.SpeedFactor);
                if (hp.Initial is { } initial)
                {
                    Assert.Equal(x.Placement!.Multiplier, initial.SpeedFactor);
                    Assert.Equal(x.Ticks.Initial, initial.Potency * initial.ModifierFactor * initial.SpeedFactor);
                }

                foreach (var part in new[] { hp.Initial, hp.Periodic }.OfType<HpEstimate>())
                {
                    var model = healing.Models.Single(m => m.Actor == part.Actor);
                    Assert.Equal(HealEstimator.Calculate(model, part.Potency, multiplier, part.ModifierFactor, part.VariancePercent!.Value, false), part.Normal);
                    Assert.Equal(HealEstimator.Calculate(model, part.Potency, multiplier, part.ModifierFactor, part.VariancePercent.Value, true), part.Critical);
                }

                applied.Add(id);
            }
        }

        // 直接回復を伴うもの、自己補正のあるもの、設置型、フェアリーが、どれも対象に入っている。
        Assert.Subset(applied.ToHashSet(), new HashSet<uint> { 133, 137, 188, 803, 3569, 3613, 16151, 16537, 24298, 24302 });
        Assert.Subset(refused.ToHashSet(), new HashSet<uint> { 16014, 16517, 16550, 37014 });
    }

    /// <summary>計算に使う値は丸めない。表示だけが小数第2位までになる。</summary>
    [Fact]
    public void AdjustedPotency_IsNotRounded_AndIsNotAnInputOfTheEstimate()
    {
        var facts = Samples[137] with { Id = 999999, EnglishDescription = "Grants healing over time effect to target.\nCure Potency: 33\nDuration: 18s", Kind = ActionKind.Spell };
        var profile = PotencyParser.Parse(facts.Id, facts.EnglishDescription, 24, 100);
        var timeline = new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile);
        var x = Assert.Single(new SpeedAdjuster(Models).Adjust(facts, timeline, Stats(24)));

        Assert.Equal(34.122m, x.Ticks!.Periodic);
        Assert.Equal(204.732m, x.Totals[0].Total.Maximum);
        Assert.Contains(new SustainedTooltipFormatter(ResxLocalizer.Japanese).Format(TooltipDisplayMode.Normal, timeline, [x]), l => l.StartsWith("速度補正後の相当回復力: 204.73〔", StringComparison.Ordinal));

        // 推定の途中の切り捨て(下限)は、説明文の回復力から始まり、34.122 や 34.12 からは始まらない。
        var hp = new HealEstimator(Models).Estimate(profile, timeline, Stats(24))!;
        Assert.Equal((33, 1.034m), (hp.Sustained[0].Periodic.Potency, hp.Sustained[0].Periodic.SpeedFactor));
        Assert.Equal(HealEstimator.Calculate(hp.Models[0], 33, 1.034m, 1, 5, false), hp.Sustained[0].Periodic.Normal);
    }

    /// <summary>今の能力値と無関係な技では、相当回復力も推定も出さない。使えるジョブが分からない技は、無関係と決めつけない。</summary>
    [Fact]
    public void Applicability_IsDecidedOnceForBoth()
    {
        var other = Analyze(3569, Stats(28), usable: new HashSet<int> { 24 });
        Assert.Equal(SpeedUnavailableReason.OtherJob, other.Speed[0].Reference.Reason);
        Assert.Equal(HpUnsupportedReason.OtherJob, other.Healing!.Sustained[0].Periodic.Unsupported);

        var above = Analyze(3569, Stats(24, level: 90), requiredLevel: 91);
        Assert.Equal(SpeedUnavailableReason.AboveLevel, above.Speed[0].Reference.Reason);
        Assert.Equal(HpUnsupportedReason.AboveLevel, above.Healing!.Sustained[0].Periodic.Unsupported);

        // 直接回復と、最大HPが基準のバリアも同じ。
        Assert.Equal(HpUnsupportedReason.OtherJob, Analyze(120, Stats(28), usable: new HashSet<int> { 24 }).Healing!.Immediates[0].Unsupported);

        var unknown = Analyze(3569, Stats(24), usable: null);
        Assert.Equal(1.034m, unknown.Speed[0].Multiplier);
        Assert.NotNull(unknown.Healing!.Sustained[0].Total);
    }

    /// <summary>暫定の規則を使った推定には、速度が未検証の条件として付く。確定している技には付かない。</summary>
    [Theory]
    [InlineData(16151, 37, true)] // オーロラ
    [InlineData(3569, 24, false)] // アサイラム
    public void ProvisionalSpeed_IsAnUnverifiedConditionOfTheEstimate(uint id, int job, bool provisional) =>
        Assert.Equal(provisional, Analyze(id, Stats(job)).Healing!.Sustained[0].Periodic.Unverified.Contains(UnverifiedCondition.SpeedStat));

    // ---- シミュレーションとプロファイルの比較 ----

    private static StatsProfile Profile(string id, int job, int spell, int skill)
    {
        var values = new Dictionary<string, int>
        {
            [AttributeKeys.Mind] = 6516, [AttributeKeys.Strength] = 6516, [AttributeKeys.Dexterity] = 6516, [AttributeKeys.Intelligence] = 6516,
            [AttributeKeys.Determination] = 2807, [AttributeKeys.CriticalHit] = 3276, [AttributeKeys.Tenacity] = 420,
            [AttributeKeys.SpellSpeed] = spell, [AttributeKeys.SkillSpeed] = skill, [AttributeKeys.MaximumHp] = 200000,
        };
        return new(
            id, id, values, new CapturedWeapon(158, false, 158, false, false, 795, 100, false),
            new CaptureConditions(job, 100, 1, false, null, 0, [], false, 1, "2026.11.25.0000.0000", "0.0.0", DateTimeOffset.UnixEpoch),
            new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));
    }

    private static PerformanceInfo Simulate(uint id, int job, int spell, int skill)
    {
        var profile = Profile($"{spell}-{skill}", job, spell, skill);
        return Analyze(id, ProfileSimulation.ToHealStats(
            profile, ProfileSimulation.Simulate(profile, null), new(MainStat(job), 115, MainStat(job) == MainStatKind.Mind ? 30 : 0, 3, false)));
    }

    /// <summary>同じ能力値なら、Tooltip とシミュレーションは同じ推定と同じ相当回復力になる。</summary>
    [Fact]
    public void Simulation_EqualsTheTooltip()
    {
        foreach (var (id, job) in Sustained.Append((Id: 120u, Job: 24)).Append((Id: 7432u, Job: 24)).Where(a => a.Job != 36))
        {
            var tooltip = Analyze(id, Stats(job));
            var simulated = Simulate(id, job, 1160, 700);
            Assert.Equal(Json(tooltip.Healing), Json(simulated.Healing));
            Assert.Equal(Json(tooltip.Speed), Json(simulated.Speed));
        }
    }

    /// <summary>
    /// スペルスピードだけを変えたプロファイルの比較。継続回復だけが倍率の比で変わり、直接回復とバリアは変わらない。
    /// 物理職でも同じで、スキルスピードを変えてもどの回復量も変わらない。
    /// </summary>
    [Theory]
    [InlineData(120, 24, false)] // ケアル(直接)
    [InlineData(7432, 24, false)] // ディヴァインベニゾン(バリア)
    [InlineData(3541, 19, false)] // クレメンシー(物理職の直接)
    [InlineData(137, 24, true)] // リジェネ(付与型)
    [InlineData(3569, 24, true)] // アサイラム(設置型、自己補正)
    [InlineData(188, 28, true)] // 野戦治療の陣(設置型)
    [InlineData(803, 28, true)] // 光の囁き(フェアリー)
    [InlineData(3613, 33, true)] // 運命の輪(範囲から付与)
    [InlineData(16151, 37, true)] // オーロラ(物理職)
    public void ProfileComparison_ChangesOnlyHealOverTime(uint id, int job, bool changes)
    {
        var a = Simulate(id, job, 420, 420).Healing;
        var spell = Assert.Single(ProfileComparison.Compare(a, Simulate(id, job, 1160, 420).Healing));
        Assert.Equal(HealDeltaStatus.Computed, spell.Status);
        if (changes)
        {
            Assert.InRange(spell.Ratio!.Value, 0.0339m, 0.0341m); // 1.034 倍。途中の切り捨ての分だけずれる
        }
        else
        {
            Assert.Equal(0, spell.Difference);
        }

        Assert.Equal(0, Assert.Single(ProfileComparison.Compare(a, Simulate(id, job, 420, 1160).Healing)).Difference);
    }

    /// <summary>直接と継続を合わせた技では、継続の分だけが増える。</summary>
    [Fact]
    public void ProfileComparison_MixedHeal_GrowsOnlyByThePeriodicPart()
    {
        var a = Simulate(133, 24, 420, 420).Healing!;
        var b = Simulate(133, 24, 1160, 420).Healing!;
        Assert.Equal(a.Sustained[0].Immediate!.Normal, b.Sustained[0].Immediate!.Normal);
        var delta = Assert.Single(ProfileComparison.Compare(a, b));
        Assert.Equal(b.Sustained[0].PeriodicTotal!.Mid - a.Sustained[0].PeriodicTotal!.Mid, delta.Difference);
    }

    // ---- tick の種類ごとの根拠 ----

    /// <summary>種類ごとに規則と根拠を分ける。測定した技の結果を、測定していない技の根拠にしない。</summary>
    [Theory]
    [InlineData(137, 24, ActionKind.Spell, EffectOrigin.AttachedTick, SpeedStat.SpellSpeed, ValueBasis.Measured, null)] // リジェネ
    [InlineData(133, 24, ActionKind.Spell, EffectOrigin.AttachedTick, SpeedStat.SpellSpeed, ValueBasis.PublicSource, null)] // メディカラ
    [InlineData(24298, 40, ActionKind.Ability, EffectOrigin.AttachedTick, SpeedStat.SpellSpeed, ValueBasis.Measured, null)] // ケーラコレ
    [InlineData(3569, 24, ActionKind.Ability, EffectOrigin.GroundTick, SpeedStat.SpellSpeed, ValueBasis.Measured, null)] // アサイラム
    [InlineData(188, 28, ActionKind.Ability, EffectOrigin.GroundTick, SpeedStat.SpellSpeed, ValueBasis.Measured, null)] // 野戦治療の陣
    [InlineData(3613, 33, ActionKind.Ability, EffectOrigin.AreaGrantedTick, SpeedStat.SpellSpeed, ValueBasis.PublicSource, null)] // 運命の輪
    [InlineData(16151, 37, ActionKind.Ability, EffectOrigin.AttachedTick, SpeedStat.SpellSpeed, ValueBasis.Assumed, null)] // オーロラ
    [InlineData(25837, 27, ActionKind.Spell, EffectOrigin.GroundTick, SpeedStat.SpellSpeed, ValueBasis.PublicSource, null)] // スリップストリーム
    [InlineData(7489, 34, ActionKind.Weaponskill, EffectOrigin.AttachedTick, SpeedStat.SkillSpeed, ValueBasis.PublicSource, null)] // 彼岸花
    [InlineData(3639, 32, ActionKind.Ability, EffectOrigin.GroundTick, null, null, SpeedUnavailableReason.AbilityDamage)] // ソルトアース
    [InlineData(18880, 30, ActionKind.Ability, EffectOrigin.GroundTick, null, null, SpeedUnavailableReason.AbilityDamage)] // 土遁の術
    [InlineData(23, 19, ActionKind.Ability, EffectOrigin.AttachedTick, null, null, SpeedUnavailableReason.AbilityDamage)] // サークル・オブ・ドゥーム
    [InlineData(7418, 31, ActionKind.Ability, EffectOrigin.ChanneledTick, null, null, SpeedUnavailableReason.Channeled)] // フレイムスロアー
    [InlineData(16014, 38, ActionKind.Ability, EffectOrigin.ChanneledTick, null, null, SpeedUnavailableReason.Channeled)] // インプロビゼーション
    public void PeriodicTick_KeepsTheEvidenceOfItsKind(
        uint id, int job, ActionKind kind, EffectOrigin origin, SpeedStat? stat, ValueBasis? basis, SpeedUnavailableReason? reason)
    {
        var x = Assert.Single(Analyze(id, Stats(job), kind: kind).Speed);
        Assert.Equal((origin, stat, basis, reason), (x.Reference.Origin, x.Reference.Stat, x.Reference.Basis, x.Reference.Reason));
        Assert.Equal(reason == null, x.Reference.Source.Length > 0);

        // 確定・暫定・保留は、データの上でも分ける。候補は確定していないときだけ持ち、必ず「効かない」場合を含む。
        var status = reason != null ? SpeedStatus.Pending : basis == ValueBasis.Assumed ? SpeedStatus.Provisional : SpeedStatus.Applied;
        Assert.Equal(status, x.Reference.Status);
        Assert.Equal(status == SpeedStatus.Applied ? [] : [(SpeedStat.SkillSpeed, 1.013m), (SpeedStat.SpellSpeed, 1.034m), (null, 1m)],
            x.Candidates.OrderBy(c => c.Stat ?? (SpeedStat)99).Select(c => (c.Stat, c.Multiplier)));
        var json = JsonSerializer.SerializeToElement(x, ActionDiagnostics.JsonOptions);
        Assert.Equal(JsonNamingPolicy.CamelCase.ConvertName($"{status}"), json.GetProperty("reference").GetProperty("status").GetString());
        Assert.Equal(x.Candidates.Count, json.GetProperty("candidates").GetArrayLength());
        Assert.Equal(stat switch { SpeedStat.SpellSpeed => 1.034m, SpeedStat.SkillSpeed => 1.013m, _ => null }, x.Multiplier);
    }

    /// <summary>設置時の tick は、周期の tick とは別に判定する。測定した技だけに掛ける。</summary>
    [Fact]
    public void PlacementTick_IsJudgedSeparately()
    {
        foreach (var (id, job) in new[] { (3569u, 24), (188u, 28) })
        {
            var x = Assert.Single(Analyze(id, Stats(job)).Speed);
            Assert.Equal((EffectOrigin.PlacementTick, ValueBasis.Measured, 1.034m), (x.Placement!.Reference.Origin, x.Placement.Reference.Basis!.Value, x.Placement.Multiplier!.Value));
        }

        // 別のレベルでは、測定した条件を示すだけで、測定済みとはしない。
        var lv90 = Assert.Single(Analyze(3569, Stats(24, level: 90)).Speed);
        Assert.Equal((ValueBasis.PublicSource, 1.052m), (lv90.Placement!.Reference.Basis!.Value, lv90.Placement.Multiplier!.Value));
        Assert.Contains("Lv100 でだけ測定", lv90.Placement.Reference.Source);

        Assert.Equal(SpeedUnavailableReason.AbilityDamage, Analyze(3639, Stats(32)).Speed[0].Placement!.Reference.Reason);
        Assert.Equal(SpeedUnavailableReason.Channeled, Analyze(7418, Stats(31)).Speed[0].Placement!.Reference.Reason);

        // 設置時の tick があるかどうか分からない技には、設置時の判定を作らない。
        Assert.Null(Analyze(18880, Stats(30)).Speed[0].Placement);
    }

    /// <summary>設置時の tick を測定していない技があれば、その分だけを補正せず、推定も合計を出さない。</summary>
    [Fact]
    public void UnmeasuredPlacementTick_IsExcluded()
    {
        var facts = Samples[3569] with { Kind = ActionKind.Ability };
        var profile = PotencyParser.Parse(facts.Id, facts.EnglishDescription, 24, 100);
        var timeline = new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile);
        var other = facts with { Id = 999999 };
        var x = Assert.Single(new SpeedAdjuster(Models).Adjust(other, timeline, Stats(24)));

        Assert.Equal((SpeedUnavailableReason.PlacementTick, 1.034m), (x.Placement!.Reference.Reason!.Value, x.Multiplier!.Value));
        Assert.Equal((110m, 113.74m), (x.Ticks!.Initial, x.Ticks.Periodic));
        Assert.Equal(110m + (8 * 113.74m), x.Totals[0].Total.Maximum);
        Assert.Contains(new SustainedTooltipFormatter(ResxLocalizer.Japanese).Format(TooltipDisplayMode.Normal, timeline, [x]), l => l.EndsWith("〔設置時の分は未検証のため保留し、補正前の値で合計〕", StringComparison.Ordinal));

        var hp = new HealEstimator(Models).Estimate(profile with { ActionId = 999999 }, timeline, Stats(24))!.Sustained[0];
        Assert.Equal((HpUnsupportedReason.SpeedUnknown, null), (hp.Initial!.Unsupported!.Value, hp.Total));
        Assert.NotNull(hp.Periodic.Normal);
    }

    /// <summary>
    /// 既存の実測を種類ごとに見直す。直接回復を1としたとき、付与型・設置時・設置後の tick は、どれも速度の倍率と合い、1倍とは合わない。
    /// 平均の許容幅は、一様な乱数を仮定した標準誤差の3倍。設置型の継続ダメージの実測はない。
    /// </summary>
    [Theory]
    [InlineData(120, "immediate", 0.03, false)]
    [InlineData(189, "immediate", 0.03, false)]
    [InlineData(24296, "immediate", 0.03, false)]
    [InlineData(137, "periodicTick", 0.05, true)]
    [InlineData(24298, "periodicTick", 0.05, true)]
    [InlineData(24302, "periodicTick", 0.05, true)]
    [InlineData(803, "periodicTick", 0.05, true)]
    [InlineData(3569, "initialTick", 0.03, true)]
    [InlineData(3569, "periodicTick", 0.03, true)]
    [InlineData(188, "initialTick", 0.03, true)]
    [InlineData(188, "periodicTick", 0.03, true)]
    public void Observations_SupportEachKind(uint id, string role, double width, bool speed)
    {
        var estimator = new HealEstimator(Models);
        var ratios = new List<decimal>();
        foreach (var g in JsonDocument.Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "heal_observations_2026.11.25.json"))).RootElement.GetProperty("groups").EnumerateArray())
        {
            var s = g.GetProperty("stats");
            int Get(string name) => s.GetProperty(name).GetInt32();
            if (g.GetProperty("actionId").GetUInt32() != id || g.GetProperty("role").GetString() != role || Get("level") != 100 || Get("speed") != 1160)
            {
                continue;
            }

            var stats = Stats(Get("classJobId")) with
            {
                MainStat = Get("mainStat"), JobModifier = Get("jobModifier"), Determination = Get("determination"), CriticalHit = Get("criticalHit"), Tenacity = Get("tenacity"),
                WeaponDamage = Get("weaponDamage"), HealingTraitPercent = Get("healingTraitPercent"), TribeMainStatBonus = Get("tribeMainStatBonus"),
            };
            var model = estimator.BuildModel(stats, g.GetProperty("actor").GetString() == "player" ? EffectActor.Player : EffectActor.Faerie).Model!;
            var modifier = (id == 3569 ? 1.1m : 1) * (100 + g.GetProperty("externalModifierPercent").GetInt32()) / 100;
            var expected = HealEstimator.Calculate(model, g.GetProperty("potency").GetInt32(), 1, modifier, 0, g.GetProperty("critical").GetBoolean()).Mid;
            ratios.AddRange(g.GetProperty("amounts").EnumerateArray().Select(a => a.GetInt32() / expected));
        }

        // 実測とする根拠の件数は、ここで比べた件数と同じにする。
        Assert.Equal(ratios.Count, Models.SpeedMeasurements.Where(m => m.ActionId == id && m.Level == 100 && m.Roles.Any(r => string.Equals($"{r}", role, StringComparison.OrdinalIgnoreCase)))
            .Sum(m => m.Roles.Count == 1 ? m.Observations : ratios.Count));
        var error = 3 * width / Math.Sqrt(3 * ratios.Count);
        Assert.InRange((double)ratios.Average(), (speed ? 1.034 : 1) - error, (speed ? 1.034 : 1) + error);
        Assert.False(Math.Abs((double)ratios.Average() - (speed ? 1 : 1.034)) <= error);
    }

    // ---- レベルの係数 ----

    /// <summary>基準値と除数は1つの表だけにあり、HP換算のモデルも同じ値を使う。</summary>
    [Fact]
    public void LevelParameters_AreTheOnlySource()
    {
        Assert.Equal(Enumerable.Range(1, 100), LevelParameters.All.Select(l => l.Level).Order());
        Assert.All(LevelParameters.All, l => Assert.True(l is { Sub: > 0, Divisor: > 0 }));
        Assert.Equal((420, 2780), (LevelParameters.Find(100)!.Sub, LevelParameters.Find(100)!.Divisor));
        Assert.Null(LevelParameters.Find(101));
        Assert.Null(SpeedRules.Multiplier(1160, 101));
        Assert.Empty(Models.Issues);
        Assert.All(Models.Levels, l => Assert.Equal((LevelParameters.Find(l.Level)!.Sub, LevelParameters.Find(l.Level)!.Divisor), (l.Sub, l.Divisor)));

        var json = File.ReadAllText(Path.Combine(AreaTestData.Root, "src", "ActionLens.Core", "Data", "heal-model.json"));
        Assert.DoesNotContain("\"divisor\"", json);
        Assert.DoesNotContain("\"sub\"", json);
    }

    private sealed class OneAction(ActionFacts facts) : IActionCatalog
    {
        public ActionFacts? Find(uint actionId) => actionId == facts.Id ? facts : null;
    }
}
