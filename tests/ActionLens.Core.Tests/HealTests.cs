// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class HealTests
{
    /// <summary>ゲーム内の記録から作った固定データ。名前や時刻などの個人情報は含まない。</summary>
    private static readonly JsonElement Observations = Read("heal_observations_2026.11.25.json").GetProperty("groups");

    private static readonly Dictionary<uint, ActionFacts> Samples = new[] { "heal_samples_source", "sustained_samples_source", "whm_potency_source" }
        .SelectMany(n => Read($"{n}_2026.11.25.json").GetProperty("actions").EnumerateArray())
        .Select(e => e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!)
        .ToDictionary(f => f.Id);

    private static readonly HealModelSet Data = HealModelSet.LoadEmbedded();

    private static readonly CharacterStats WhiteMage = Healer(24);

    private static CharacterStats Healer(int job) => new(
        job, 100, MainStatKind.Mind, 6516, 115, 2807, 3276, 420, 1160, 158, false, false, 158, 30, 3, 200000, 1, false, false);

    private static JsonElement Read(string name) =>
        JsonDocument.Parse(name.Contains("_source_", StringComparison.Ordinal)
            ? DescriptionData.Read(name)
            : File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", name))).RootElement;

    private static HealEstimate Estimate(uint id, CharacterStats? stats, int job = 0, int level = 0)
    {
        var profile = PotencyParser.Parse(id, Samples[id].EnglishDescription, stats?.ClassJobId ?? job, stats?.Level ?? level);
        return new HealEstimator(Data).Estimate(profile, new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile), stats)!;
    }

    /// <summary>そろえる行は、印を除いた「 ・項目名: 値」の形にして比べる。</summary>
    private static IReadOnlyList<string> Format(uint id, CharacterStats? stats, TooltipDisplayMode mode = TooltipDisplayMode.Normal) =>
        TooltipRow.ToPlain(new HealTooltipFormatter(ResxLocalizer.Japanese).Format(mode, Estimate(id, stats, 24, 100)));

    private static IEnumerable<HpEstimate> Parts(HealEstimate e) =>
        e.Immediates.Concat(e.Sustained.SelectMany(s => new[] { s.Initial, s.Periodic }).OfType<HpEstimate>());

    [Fact]
    public void EmbeddedData_IsValid()
    {
        Assert.Empty(Data.Issues);
        Assert.Equal([70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 90, 100], Data.Levels.Select(l => l.Level).Order());
        Assert.All(Data.Levels.Where(l => l.Basis == ValueBasis.Measured), l => Assert.Contains(l.Level, new[] { 76, 90, 100 }));
        Assert.Equal(179.25m, Data.FindLevel(100)!.Coefficient);
        Assert.Equal((390, 400, 1900, 146.4m), (Data.FindLevel(90)!.Main, Data.FindLevel(90)!.Sub, Data.FindLevel(90)!.Divisor, Data.FindLevel(90)!.Coefficient));
    }

    [Theory]
    [InlineData("""{"schemaVersion":9}""")]
    [InlineData("{")]
    [InlineData("""{"schemaVersion":1,"gameVersion":"","levels":[],"verified":[],"actors":[],"petFactor":0.96}""")]
    public void InvalidData_IsReported_AndDisablesTheEstimate(string json)
    {
        var data = HealModelSet.Parse(json);

        Assert.NotEmpty(data.Issues);
        Assert.Equal(HpUnsupportedReason.LevelCoefficient, new HealEstimator(data).BuildModel(WhiteMage, EffectActor.Player).Reason);
    }

    /// <summary>通常装備、低装備、Lv76・Lv90 シンク、妖精、非ヒーラーの実測413件と、モデルを決めた後の10件が、プラグインと同じ計算の範囲に入る。</summary>
    [Fact]
    public void EveryObservation_IsInsideTheEstimatedRange()
    {
        var (count, independent) = (0, 0);
        Assert.All(Observations.EnumerateArray(), g =>
        {
            var s = g.GetProperty("stats");
            int Stat(string name) => s.GetProperty(name).GetInt32();
            var stats = new CharacterStats(
                Stat("classJobId"), Stat("level"), MainStatKind.Mind, Stat("mainStat"), Stat("jobModifier"), Stat("determination"), Stat("criticalHit"),
                Stat("tenacity"), Stat("speed"), Stat("weaponDamage"), false, false, null, Stat("healingTraitPercent"), Stat("tribeMainStatBonus"),
                null, 1, false, false);
            var role = g.GetProperty("role").Deserialize<PartRole>(ActionDiagnostics.JsonOptions);
            var actor = g.GetProperty("actor").Deserialize<EffectActor>(ActionDiagnostics.JsonOptions);
            var part = Parts(Estimate(g.GetProperty("actionId").GetUInt32(), stats))
                .First(p => p.Role == role && p.Potency == g.GetProperty("potency").GetInt32());
            Assert.Equal(actor == EffectActor.Player, part.Actor == EffectActor.Player);
            Assert.Empty(part.Unverified);

            var range = (g.GetProperty("critical").GetBoolean() ? part.Critical! : part.Normal!)
                .Percent(100 + g.GetProperty("externalModifierPercent").GetInt32());
            foreach (var amount in g.GetProperty("amounts").EnumerateArray().Select(a => a.GetInt32()))
            {
                count++;
                independent += g.TryGetProperty("independent", out var after) && after.GetBoolean() ? 1 : 0;
                Assert.InRange(amount, range.Minimum, range.Maximum);
            }
        });
        Assert.Equal((423, 10), (count, independent));
    }

    /// <summary>公開資料の Lv100 の係数では、実測が範囲に入らない。係数の取り違えを、上のテストで検出できることの確認。</summary>
    [Fact]
    public void PublishedCoefficient_WouldNotMatchTheObservations()
    {
        var model = new HealEstimator(Data).BuildModel(WhiteMage, EffectActor.Player).Model!;
        var old = model with { LevelModel = model.LevelModel with { Coefficient = 170.8m } };
        var range = HealEstimator.Calculate(old, 500, false, 1, 3, false);

        var cures = Observations.EnumerateArray()
            .Where(g => g.GetProperty("actionId").GetInt32() == 120 && !g.GetProperty("critical").GetBoolean()
                && g.GetProperty("externalModifierPercent").GetInt32() == 0 && g.GetProperty("stats").GetProperty("level").GetInt32() == 100)
            .SelectMany(g => g.GetProperty("amounts").EnumerateArray().Select(a => a.GetInt32())).ToList();
        Assert.Contains(cures, a => a > range.Maximum);
    }

    /// <summary>
    /// Lv90 の実測41件は、プラグインの計算(最小は途中で切り捨て、最大は丸めない)では係数 145.19〜146.75 で範囲に入る。
    /// その外の係数では範囲を外れる値があることを確かめ、係数の取り違えを検出できることを示す。
    /// </summary>
    [Theory]
    [InlineData(145.18, false)]
    [InlineData(145.19, true)]
    [InlineData(146.4, true)]
    [InlineData(146.75, true)]
    [InlineData(146.76, false)]
    public void Level90Observations_FitOnlyNearTheAdoptedCoefficient(double coefficient, bool fits)
    {
        var groups = Observations.EnumerateArray().Where(g => g.GetProperty("stats").GetProperty("level").GetInt32() == 90).ToList();
        Assert.Equal(41, groups.Sum(g => g.GetProperty("amounts").GetArrayLength()));

        var all = groups.All(g =>
        {
            var s = g.GetProperty("stats");
            int Stat(string name) => s.GetProperty(name).GetInt32();
            var stats = WhiteMage with
            {
                Level = 90, MainStat = Stat("mainStat"), Determination = Stat("determination"), CriticalHit = Stat("criticalHit"),
                Tenacity = Stat("tenacity"), Speed = Stat("speed"), WeaponDamage = Stat("weaponDamage"),
            };
            var model = new HealEstimator(Data).BuildModel(stats, EffectActor.Player).Model!;
            model = model with { LevelModel = model.LevelModel with { Coefficient = (decimal)coefficient } };
            var range = HealEstimator.Calculate(model, 500, false, 1, 3, g.GetProperty("critical").GetBoolean());
            return g.GetProperty("amounts").EnumerateArray().All(a => a.GetInt32() >= range.Minimum && a.GetInt32() <= range.Maximum);
        });
        Assert.Equal(fits, all);
    }

    /// <summary>妖精と本体の比は、装備で変わる。固定の倍率にはならない。</summary>
    [Fact]
    public void FaerieRatio_DependsOnTheGear()
    {
        var estimator = new HealEstimator(Data);
        decimal Ratio(CharacterStats s)
        {
            decimal Mid(EffectActor actor) => HealEstimator.Calculate(estimator.BuildModel(s, actor).Model!, 10000, false, 1, 0, false).Mid;
            return Mid(EffectActor.Faerie) / Mid(EffectActor.Player);
        }

        var high = Healer(28);
        var low = high with { MainStat = 509, WeaponDamage = 9, Determination = 440, CriticalHit = 420, Speed = 420 };

        Assert.Equal(6447, estimator.BuildModel(high, EffectActor.Faerie).Model!.MainStat);
        Assert.Equal(440, estimator.BuildModel(low, EffectActor.Faerie).Model!.MainStat);
        Assert.InRange(Ratio(high), 0.955m, 0.965m);
        Assert.InRange(Ratio(low), 0.67m, 0.72m);
    }

    /// <summary>乱数の幅は、直接・設置型が±3%、付与型が±5%。速度は継続だけに効く。</summary>
    [Fact]
    public void VarianceAndSpeed_DependOnTheKind()
    {
        var cure = Assert.Single(Estimate(120, WhiteMage).Immediates);
        var regen = Assert.Single(Estimate(137, WhiteMage).Sustained).Periodic;
        var asylum = Assert.Single(Estimate(3569, WhiteMage).Sustained).Periodic;
        Assert.Equal((3m, 5m, 3m), (cure.VariancePercent!.Value, regen.VariancePercent!.Value, asylum.VariancePercent!.Value));
        Assert.Equal(ValueBasis.Assumed, regen.VariancePercent.Basis);

        var fast = WhiteMage with { Speed = 2000 };
        Assert.Equal(cure.Normal, Assert.Single(Estimate(120, fast).Immediates).Normal);
        Assert.True(Assert.Single(Estimate(137, fast).Sustained).Periodic.Normal!.Mid > regen.Normal!.Mid);
    }

    /// <summary>アサイラムの+10%は自身に乗り、ピュシスIIの+10%は乗らない。Lv76 のアサイラムには+10%がない。</summary>
    [Fact]
    public void OwnModifier_IsAppliedOnce_OnlyWhenMeasured()
    {
        var asylum = Assert.Single(Estimate(3569, WhiteMage).Sustained);
        Assert.Equal((1.1m, 1.1m), (asylum.Initial!.ModifierFactor, asylum.Periodic.ModifierFactor));
        Assert.Equal(100, asylum.Periodic.Potency);
        Assert.Equal(1m, Assert.Single(Estimate(24302, Healer(40)).Sustained).Periodic.ModifierFactor);
        Assert.Equal(1m, Assert.Single(Estimate(3569, WhiteMage with { Level = 76 }).Sustained).Periodic.ModifierFactor);
    }

    /// <summary>合計は、着弾・設置時・継続の最小の和と最大の和。</summary>
    [Fact]
    public void Total_IsTheSumOfItsParts()
    {
        var medica = Assert.Single(Estimate(37010, WhiteMage).Sustained);
        Assert.Equal(medica.Periodic.Normal!.Times(5, 5), medica.PeriodicTotal);
        Assert.Equal(medica.Immediate!.Normal! + medica.PeriodicTotal!, medica.Total);
        Assert.Contains(UnverifiedCondition.TickCount, medica.Unverified);

        var asylum = Assert.Single(Estimate(3569, WhiteMage).Sustained);
        Assert.Equal(asylum.Initial!.Normal! + asylum.Periodic.Normal!.Times(8, 8), asylum.Total);
    }

    /// <summary>
    /// Lv90 の暫定係数で確かめたのは、白魔道士のケアル(直接回復)だけ。ほかの種類・ジョブ・妖精には値を出すが、未検証の条件を付ける。
    /// </summary>
    [Fact]
    public void Level90_IsVerifiedOnlyForTheWhiteMageDirectHeal()
    {
        var lv90 = WhiteMage with { Level = 90, MainStat = 3372, Determination = 2225, CriticalHit = 2235, Tenacity = 400, Speed = 1021, WeaponDamage = 131 };
        IReadOnlyList<UnverifiedCondition> Of(uint id, CharacterStats s) => Parts(Estimate(id, s)).First().Unverified;

        var cure = Assert.Single(Estimate(120, lv90).Immediates);
        Assert.Equal(500, cure.Potency);
        Assert.Null(cure.Unsupported);
        Assert.Empty(cure.Unverified);
        Assert.Equal([UnverifiedCondition.EffectKind], Of(137, lv90)); // リジェネ(継続回復)
        Assert.Contains(UnverifiedCondition.EffectKind, Parts(Estimate(3569, lv90)).First().Unverified); // アサイラム(設置型)
        Assert.Contains(UnverifiedCondition.BarrierModel, Assert.Single(Estimate(7432, lv90).Barriers).Unverified);
        Assert.Equal([UnverifiedCondition.Level], Of(24284, lv90 with { ClassJobId = 40 })); // 賢者: Lv100 だけ測った
        Assert.Equal([UnverifiedCondition.Job], Of(120, lv90 with { ClassJobId = 33 }));
        Assert.Contains(UnverifiedCondition.Level, Of(803, Healer(28) with { Level = 90 })); // 妖精: Lv100 だけ測った
        Assert.Empty(Of(120, lv90 with { WeaponSynced = true }));
        Assert.Equal([UnverifiedCondition.ItemLevelSync], Of(120, lv90 with { WeaponSynced = true, WeaponSyncUncertain = true }));
    }

    [Theory]
    [InlineData(69, HpUnsupportedReason.LevelCoefficient)]
    [InlineData(80, HpUnsupportedReason.LevelCoefficient)]
    [InlineData(89, HpUnsupportedReason.LevelCoefficient)]
    [InlineData(91, HpUnsupportedReason.LevelCoefficient)]
    [InlineData(99, HpUnsupportedReason.LevelCoefficient)]
    public void UnknownLevels_AreNotEstimated(int level, HpUnsupportedReason reason)
    {
        var part = Assert.Single(Estimate(120, WhiteMage with { Level = level }).Immediates);

        Assert.Equal(reason, part.Unsupported);
        Assert.Null(part.Normal);
        Assert.Equal(["回復量の推定: 未対応(このレベルの係数が未検証)"], Format(120, WhiteMage with { Level = level }));
    }

    [Theory]
    [InlineData(16547, HpUnsupportedReason.PetModel)] // コンソレイション
    [InlineData(16550, HpUnsupportedReason.PetModel)] // 光輝の囁き
    [InlineData(7439, HpUnsupportedReason.UnknownActor)] // アーサリースター
    [InlineData(16014, HpUnsupportedReason.VarianceUnknown)] // インプロビゼーション
    public void UnknownMechanics_AreNotEstimated(uint id, HpUnsupportedReason reason) =>
        Assert.All(Parts(Estimate(id, WhiteMage)), p => Assert.Equal((reason, null), (p.Unsupported!.Value, p.Normal)));

    [Fact]
    public void LimitedJob_AndMissingStats_AreNotEstimated()
    {
        Assert.Equal(HpUnsupportedReason.LimitedJob, Assert.Single(Estimate(120, WhiteMage with { IsLimitedJob = true }).Immediates).Unsupported);
        Assert.Equal(HpUnsupportedReason.StatsUnavailable, Assert.Single(Estimate(120, null, 24, 100).Immediates).Unsupported);
        Assert.Equal(HpUnsupportedReason.StatsUnavailable, Assert.Single(Estimate(120, WhiteMage with { WeaponDamage = 0 }).Immediates).Unsupported);
    }

    /// <summary>実測の条件から外れたら、値は出すが、確かめたものとして扱わない。</summary>
    [Fact]
    public void DifferencesFromTheMeasurement_AreListed()
    {
        IReadOnlyList<UnverifiedCondition> Of(uint id, CharacterStats s) => Parts(Estimate(id, s)).First().Unverified;

        Assert.Empty(Of(120, WhiteMage));
        Assert.Equal([UnverifiedCondition.Level], Of(120, WhiteMage with { Level = 75 }));
        Assert.Equal([UnverifiedCondition.Job], Of(120, WhiteMage with { ClassJobId = 33 }));
        Assert.Equal([UnverifiedCondition.EffectKind], Of(25746, WhiteMage with { ClassJobId = 19 }));
        Assert.Equal([UnverifiedCondition.RoleBonus, UnverifiedCondition.FoodOrMedicine], Of(120, WhiteMage with { PartySize = 4, HasFoodOrMedicine = true }));
        Assert.Equal([UnverifiedCondition.PetRoleBonus], Of(803, Healer(28) with { PartySize = 4 }));
        Assert.Equal([UnverifiedCondition.ItemLevelSync], Of(120, WhiteMage with { WeaponSynced = true }));
        Assert.Empty(Of(120, WhiteMage with { Level = 76, WeaponSynced = true }));
        Assert.Equal([UnverifiedCondition.ItemLevelSync], Of(120, WhiteMage with { Level = 76, WeaponSynced = true, WeaponSyncUncertain = true }));
    }

    /// <summary>バリアの3つの基準を区別し、クリティカル時だけの追加バリアを通常の値に混ぜない。</summary>
    [Fact]
    public void Barriers_KeepTheirBasisAndConditions()
    {
        var adloquium = Estimate(185, Healer(28));
        var heal = Assert.Single(adloquium.Immediates);
        var barrier = Assert.Single(adloquium.Barriers);
        Assert.Equal((BarrierBasis.PercentOfHealing, 180), (barrier.Basis, barrier.Value));
        Assert.Equal(heal.Normal!.Percent(180), barrier.Normal);
        Assert.Equal(heal.Critical!.Percent(180), barrier.Critical);
        Assert.Equal(heal.Critical.Percent(180), barrier.CriticalExtra);
        Assert.Null(Assert.Single(Estimate(186, Healer(28)).Barriers).CriticalExtra);

        var benison = Assert.Single(Estimate(7432, WhiteMage).Barriers);
        Assert.Equal(BarrierBasis.EquivalentPotency, benison.Basis);
        Assert.Null(benison.Critical);
        Assert.Contains(UnverifiedCondition.BarrierModel, benison.Unverified);

        var blackest = Assert.Single(Estimate(7393, WhiteMage with { ClassJobId = 32 }).Barriers);
        Assert.Equal((MaximumHpOwner.Target, new HpRange(50000, 50000)), (blackest.HpOwner!.Value, blackest.Normal!));
        Assert.Contains(UnverifiedCondition.TargetMaximumHp, blackest.Unverified);
        Assert.Equal(MaximumHpOwner.Self, Assert.Single(Estimate(3540, WhiteMage with { ClassJobId = 19 }).Barriers).HpOwner);

        // 星天交差のバリアは、ニュートラルセクト中だけ。
        Assert.NotNull(Assert.Single(Estimate(16556, Healer(33)).Barriers).Condition);
    }

    [Fact]
    public void HealingTrait_IgnoresDamageOnlyTraits()
    {
        (int, string)[] traits =
        [
            (20, "Increases base action damage and HP restoration by 10%."), (40, "Increases base action damage and HP restoration by 30%."),
            (20, "Increases base action damage by 10%."), (78, "Adds an additional effect to Asylum that increases HP recovery via healing actions by 10%."),
        ];

        Assert.Equal((0, 10, 30), (CharacterStatRules.HealingTraitPercent(traits, 19), CharacterStatRules.HealingTraitPercent(traits, 39), CharacterStatRules.HealingTraitPercent(traits, 100)));
    }

    [Theory]
    [InlineData(553, 588, "571 ± 18")]
    [InlineData(84110, 92130, "88.12k ± 4.01k")]
    [InlineData(980, 1040, "1.01k ± 0.03k")]
    [InlineData(20000, 20000, "20.00k")]
    public void Range_IsCompact(int minimum, int maximum, string expected) =>
        Assert.Equal(expected, new HealTooltipFormatter(ResxLocalizer.Japanese).Describe(new HpRange(minimum, maximum)));

    [Fact]
    public void Normal_IsOneLinePerResult()
    {
        Assert.Equal(["推定回復量: 38.96k ± 1.17k"], Format(120, WhiteMage));
        Assert.Equal(["推定回復量: 89.97k ± 4.12k〔未検証の条件あり〕"], Format(37010, WhiteMage));
        Assert.Equal(["推定回復量: 23.38k ± 0.70k", "推定バリア量: 42.08k ± 1.27k〔未検証の条件あり〕"], Format(185, Healer(28)));
        Assert.Empty(Format(24314, Healer(40))); // カルディアの回復は、攻撃の通常表示には出さない
        Assert.Equal(2, Format(16557, Healer(33)).Distinct().Count());
    }

    /// <summary>
    /// 詳細表示では、推定値であることと前提を共通の見出しに1回だけ書く。前提(装備・シンク・パーティボーナスで変わること)は、
    /// 詳しい条件を隠しても短い注記で残る。通常表示は1行のまま。
    /// </summary>
    [Fact]
    public void Detailed_StatesThePremiseOnce_AndKeepsItWhenDetailsAreHidden()
    {
        foreach (var loc in new[] { ResxLocalizer.Japanese, ResxLocalizer.English })
        {
            var formatter = new HealTooltipFormatter(loc);
            var checkedActions = 0;
            foreach (var id in Samples.Keys)
            {
                var estimate = Estimate(id, WhiteMage, 24, 100);
                if (estimate == null)
                {
                    continue;
                }

                var lines = formatter.Lines(TooltipDisplayMode.Detailed, estimate);
                var all = TooltipBlocks.Render(lines, TooltipInfoSettings.All);
                var none = TooltipBlocks.Render(lines, TooltipInfoSettings.None);
                var hasValue = all.Any(l => l.Length > 0 && l[0] == TooltipRow.Start);
                Assert.Equal(hasValue ? 1 : 0, all.Count(l => l == loc.Get("Hp.Premise")));
                Assert.Equal(hasValue ? 1 : 0, none.Count(l => l == loc.Get("Hp.PremiseShort")));
                Assert.DoesNotContain(loc.Get("Hp.PremiseShort"), all);
                Assert.DoesNotContain(loc.Get("Hp.Premise"), none);
                if (hasValue)
                {
                    checkedActions++;
                    Assert.Contains(all[0], new[] { loc.Get("Hp.HeadingHeal"), loc.Get("Hp.HeadingBarrier"), loc.Get("Hp.HeadingBoth") });
                    Assert.Equal(all[0], none[0]);
                    Assert.Contains(loc.Get("Hp.Note"), none);

                    // 「推定」は見出しに1回だけ。値の種類の見出しには繰り返さない。
                    Assert.DoesNotContain(all.Skip(1), l => l.StartsWith(loc.Get("Hp.Heal"), StringComparison.Ordinal) || l.StartsWith(loc.Get("Hp.Barrier"), StringComparison.Ordinal));
                }

                Assert.DoesNotContain(formatter.Format(TooltipDisplayMode.Normal, estimate), l => l == loc.Get("Hp.Premise") || l == loc.Get("Hp.PremiseShort"));
            }

            Assert.True(checkedActions > 20);
        }
    }

    /// <summary>
    /// 詳細表示の前提は短く保ち、能力値の取得方法の詳しい説明は開発者表示(と設定画面)に置く。開発者表示では前提と詳しい説明の両方を出す。
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StatReadingDetails_AreInTheDeveloperView_NotInTheDetailedView(bool english)
    {
        var loc = english ? ResxLocalizer.English : ResxLocalizer.Japanese;
        var formatter = new HealTooltipFormatter(loc);
        var estimate = Samples.Keys.Select(id => Estimate(id, WhiteMage, 24, 100)).First(e => e.Stats != null && formatter.Format(TooltipDisplayMode.Detailed, e).Contains(loc.Get("Hp.Premise")));
        var detailed = formatter.Format(TooltipDisplayMode.Detailed, estimate);
        var developer = formatter.Format(TooltipDisplayMode.Developer, estimate);
        Assert.DoesNotContain(loc.Get("Hp.DevPremise"), detailed);
        Assert.Single(developer, l => l == loc.Get("Hp.DevPremise"));
        Assert.Single(developer, l => l == loc.Get("Hp.Premise"));
        Assert.True(loc.Get("Hp.Premise").Length < loc.Get("Hp.DevPremise").Length + 40);
        Assert.True(loc.Get("Hp.Premise").Length <= (english ? 260 : 110));
        Assert.Contains(english ? "party bonus" : "パーティボーナス", loc.Get("Hp.Premise"));
        Assert.DoesNotContain(english ? "capped" : "上限", loc.Get("Hp.Premise"));
        Assert.Contains(english ? "capped" : "上限", loc.Get("Hp.DevPremise"));
    }

    /// <summary>条件付きの回復は「直接回復量」と呼ばない。「回復力」(説明文の威力)と「回復量」(能力値からの推定)の言葉を混ぜない。</summary>
    [Fact]
    public void ConditionalHealing_IsNotCalledDirect()
    {
        var conditional = 0;
        foreach (var id in Samples.Keys)
        {
            var estimate = Estimate(id, WhiteMage, 24, 100);
            if (estimate == null)
            {
                continue;
            }

            var lines = TooltipRow.ToPlain(new HealTooltipFormatter(ResxLocalizer.Japanese).Format(TooltipDisplayMode.Detailed, estimate));
            foreach (var p in estimate.Immediates.Where(p => p.Normal != null && p.Condition is { Kind: not PotencyConditionKind.ScalingMaximum }))
            {
                conditional++;
                Assert.DoesNotContain(lines, l => l.StartsWith("直接回復量(" + ResxLocalizer.Japanese.Get($"Perf.ConditionKind.{p.Condition!.Kind}"), StringComparison.Ordinal));
                Assert.Contains(lines, l => l.StartsWith("条件付き回復量", StringComparison.Ordinal));
            }

            Assert.DoesNotContain(lines, l => l.Contains("HP回復", StringComparison.Ordinal) || l.Contains("着弾", StringComparison.Ordinal) || l.Contains("回復力相当量", StringComparison.Ordinal));
        }

        Assert.True(conditional > 0);
    }

    [Fact]
    public void Detailed_SeparatesPartsAndCritical()
    {
        var lines = Format(3569, WhiteMage, TooltipDisplayMode.Detailed);

        Assert.Equal(
            [
                "推定回復量(現在の能力値から計算)",
                "設置時回復量",
                " ・通常: 8.86k ± 0.27k",
                " ・クリティカル: 14.22k ± 0.43k",
                "継続回復量",
                " ・通常: 1回あたり8.86k ± 0.27k、8回合計70.89k ± 2.14k",
                " ・クリティカル: 1回あたり14.22k ± 0.43k",
                "合計回復量",
                " ・通常: 79.75k ± 2.41k(クリティカルなし)",
                "推定は装備・シンク・パーティボーナスで変わる(取得した能力値はシンクとパーティボーナスを含む。フェイスで確認済み、プレイヤーのパーティは未確認)。同じ条件なら、スキル間の回復量の比較に使える",
                "推定は理論値(オーバーヒール込み・回復量アップ等の状態は除く)",
            ],
            lines);
    }

    /// <summary>クリティカル時に同時に付く2つのバリアは、内訳と合計を出す。追加のない技では合計と書かない。</summary>
    [Fact]
    public void CriticalBarriers_ShowTheTotal()
    {
        foreach (var (id, job) in new[] { (185u, 28), (37015u, 28), (24291u, 40) })
        {
            var barrier = Assert.Single(Estimate(id, Healer(job)).Barriers);
            Assert.Equal(barrier.Critical! + barrier.CriticalExtra!, barrier.CriticalTotal);
        }

        var adloquium = Format(185, Healer(28), TooltipDisplayMode.Detailed);
        Assert.Equal(
            ["バリア量", " ・通常: 42.08k ± 1.27k(回復量の180%)", " ・クリティカル: 合計135.06k ± 4.06k(67.53k ± 2.03k+追加67.53k ± 2.03k)"],
            adloquium.SkipWhile(l => l != "バリア量").Take(3));
        Assert.Equal("推定回復量・バリア量(現在の能力値から計算)", adloquium[0]);

        Assert.Null(Assert.Single(Estimate(186, Healer(28)).Barriers).CriticalTotal);
        Assert.DoesNotContain(Format(186, Healer(28), TooltipDisplayMode.Detailed), l => l.Contains("バリア合計"));
    }

    /// <summary>対象しだいで変わる値は、何を前提にした推定かを書く。</summary>
    /// <summary>通常表示は簡潔なまま。整列の印も見出しも入れない。</summary>
    [Fact]
    public void Normal_HasNoAlignedRows()
    {
        foreach (var id in Samples.Keys)
        {
            foreach (var loc in new[] { ResxLocalizer.Japanese, ResxLocalizer.English })
            {
                var estimate = Estimate(id, WhiteMage, 24, 100);
                if (estimate != null)
                {
                    Assert.DoesNotContain(new HealTooltipFormatter(loc).Format(TooltipDisplayMode.Normal, estimate), l => l.Contains(TooltipRow.Start));
                }
            }
        }
    }

    [Fact]
    public void Assumptions_AreStated()
    {
        var darkKnight = WhiteMage with { ClassJobId = 32 };
        Assert.Equal(["推定バリア量(自分が対象): 50.00k〔未検証の条件あり〕"], Format(7393, darkKnight));
        Assert.Equal(
            ["推定バリア量(現在の能力値から計算)", "バリア量", " ・通常: 50.00k(最大HPの25%、自分を対象とした推定値)"], Format(7393, darkKnight, TooltipDisplayMode.Detailed).Take(3));

        Assert.Equal(["推定回復量(フェアリー): 43.32k ± 2.19k"], Format(16537, Healer(28)));
        Assert.Contains("フェアリー時の推定値(セラフィム時は未対応)", Format(16537, Healer(28), TooltipDisplayMode.Detailed));
        Assert.DoesNotContain(Format(137, WhiteMage, TooltipDisplayMode.Detailed), l => l.Contains("フェアリー"));
    }

    [Fact]
    public void Developer_ShowsInputsModelAndRange()
    {
        var lines = Format(803, Healer(28), TooltipDisplayMode.Developer);

        Assert.Contains(lines, l => l.Contains("Mind=6516") && l.Contains("weapon=158/158"));
        Assert.Contains(lines, l => l.Contains("フェアリー main=6447 coef=179.25 weapon=202"));
        Assert.Contains(lines, l => l.Contains("±5% 仮定"));
    }

    /// <summary>HP換算を無効にしても、ほかの行は変わらない。JSON には、表示の設定にかかわらず入る。</summary>
    [Fact]
    public void Setting_OnlyRemovesTheHpLines_AndJsonKeepsTheBasis()
    {
        var catalog = new WhiteMageCatalog();
        var info = new PerformanceAnalyzer(
                new PotencyRepository(catalog), catalog.Engine(), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(Data))
            .Analyze(3569, new ComparisonContext(24, 100, _ => true), WhiteMage)!;
        var formatter = new PerformanceTooltipFormatter(ResxLocalizer.Japanese, WhiteMageCatalog.NameJa);
        foreach (var mode in Enum.GetValues<TooltipDisplayMode>())
        {
            var on = formatter.Format(mode, 3569, info, showHpEstimate: true);
            var hp = new HealTooltipFormatter(ResxLocalizer.Japanese).Format(mode, info.Healing!);
            Assert.NotEmpty(hp);
            Assert.Equal(on.Where(l => !hp.Contains(l)), formatter.Format(mode, 3569, info, showHpEstimate: false));
        }

        var healing = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions).GetProperty("healing");
        Assert.Equal(6516, healing.GetProperty("stats").GetProperty("mainStat").GetInt32());
        Assert.Equal(179.25m, healing.GetProperty("models")[0].GetProperty("levelModel").GetProperty("coefficient").GetDecimal());
        Assert.NotEmpty(healing.GetProperty("models")[0].GetProperty("verified").GetProperty("source").GetString()!);
        var total = healing.GetProperty("sustained")[0].GetProperty("total");
        Assert.Equal(
            (total.GetProperty("minimum").GetDecimal() + total.GetProperty("maximum").GetDecimal()) / 2, total.GetProperty("mid").GetDecimal());
        Assert.False(healing.GetProperty("sustained")[0].GetProperty("periodic").TryGetProperty("component", out _));
    }

    /// <summary>
    /// リタージー・オブ・ベルは、本人の能力値と特性で計算する(フェアリーの式は使わない)。
    /// 被弾時は回復力400を最大5回、終了時・再使用時は回復力200 × 残りスタック数。総回復力は 1000〜2000。
    /// </summary>
    [Fact]
    public void LiturgyOfTheBell_UsesYourOwnStats_PerTriggerAndPerRemainingStack()
    {
        var e = Estimate(25862, WhiteMage);
        var bell = e.Stacked!;
        Assert.Empty(e.Immediates);
        Assert.Equal((EffectActor.Player, 400, 5, 200), (bell.Triggered.Actor, bell.Triggered.Potency, bell.Stacks, bell.PotencyPerRemainingStack));

        // 本人のケアル(回復力500)と同じ倍率。設置物固有の補正は含めない。
        var model = new HealEstimator(Data).BuildModel(WhiteMage, EffectActor.Player).Model!;
        Assert.Equal(EffectActor.Player, Assert.Single(e.Models).Actor);
        Assert.Equal(HealEstimator.Calculate(model, 400, false, 1, 3, false), bell.Triggered.Normal);
        Assert.Equal(HealEstimator.Calculate(model, 200, false, 1, 3, false), bell.PerStackNormal);
        Assert.Equal(HealEstimator.Calculate(model, 200, false, 1, 3, true), bell.PerStackCritical);
        Assert.NotEqual(new HealEstimator(Data).BuildModel(WhiteMage, EffectActor.Faerie).Model!.MainStat, model.MainStat);

        Assert.Equal([0, 1, 2, 3, 4, 5], bell.Outcomes.Select(o => o.Triggers));
        Assert.Equal([5, 4, 3, 2, 1, 0], bell.Outcomes.Select(o => o.RemainingStacks));
        Assert.Equal([1000, 1200, 1400, 1600, 1800, 2000], bell.Outcomes.Select(o => o.Potency));
        Assert.Equal((1000, 2000), (bell.MinimumPotency, bell.MaximumPotency));

        // 終了時の回復は、残りスタック数を掛けた回復力で1回分として計算する。
        var two = bell.Outcomes[2];
        Assert.Equal(bell.Triggered.Normal!.Times(2, 2) + HealEstimator.Calculate(model, 600, false, 1, 3, false), two.Normal);
        Assert.Equal(bell.Triggered.Normal.Times(5, 5), bell.Outcomes[5].Normal);
        Assert.Contains(UnverifiedCondition.PlacedObjectModifier, bell.Unverified);
        Assert.Equal((0.963m, 1.036m), (bell.ObservedRatioMinimum, bell.ObservedRatioMaximum));
    }

    [Fact]
    public void LiturgyOfTheBell_NormalIsShort_DetailedHasTheBreakdownAndTheBasis()
    {
        var normal = Format(25862, WhiteMage);
        Assert.Equal(3, normal.Count);
        Assert.Matches(@"^推定回復量\(被弾時\): [\d.]+k ± [\d.]+k/回、最大5回〔未検証の条件あり〕$", normal[0]);
        Assert.Matches(@"^推定回復量\(終了時・再使用時\): [\d.]+k ± [\d.]+k/残り1スタック〔未検証の条件あり〕$", normal[1]);
        Assert.Equal("総回復力: 1000〜2000(発動回数による)", normal[2]);
        Assert.DoesNotContain(normal, l => l.Contains("内訳", StringComparison.Ordinal) || l.Contains("0.963", StringComparison.Ordinal));

        var detailed = Format(25862, WhiteMage, TooltipDisplayMode.Detailed);
        // 回復力と回数は見出しに書き、その下に通常とクリティカルの値をそろえる。
        var hit = detailed.ToList().IndexOf("被弾時の回復量(回復力400/回、最大5回)");
        Assert.Matches(@"^ ・通常: [\d.]+k ± [\d.]+k/回$", detailed[hit + 1]);
        Assert.Matches(@"^ ・クリティカル: [\d.]+k ± [\d.]+k/回$", detailed[hit + 2]);
        var remaining = detailed.ToList().IndexOf("終了時・再使用時の回復量(回復力200/残り1スタック)");
        Assert.Matches(@"^ ・通常: [\d.]+k ± [\d.]+k/残り1スタック$", detailed[remaining + 1]);
        Assert.Matches(@"^ ・クリティカル: [\d.]+k ± [\d.]+k/残り1スタック$", detailed[remaining + 2]);
        var breakdown = detailed.ToList().IndexOf("内訳(回復力と回復量、クリティカルなし)");
        Assert.Equal(6, detailed.Skip(breakdown + 1).TakeWhile(l => l.StartsWith(" ・回復発動", StringComparison.Ordinal)).Count());
        Assert.Matches(@"^ ・回復発動0回、残り5スタック: 1000  [\d.]+k ± [\d.]+k$", detailed[breakdown + 1]);
        Assert.Matches(@"^ ・回復発動5回、残り0スタック: 2000  [\d.]+k ± [\d.]+k$", detailed[breakdown + 6]);
        Assert.Contains(detailed, l => l.StartsWith("推定の未検証条件: ", StringComparison.Ordinal) && l.Contains("設置物固有の補正(含めていない)", StringComparison.Ordinal));
        Assert.Contains(
            "本人の能力値と特性による参考値。ベル固有の補正は未確定(含めていない)。既存ログでは本人の回復の0.963〜1.036倍だったが、これは今回の実測範囲で、将来の回復量を保証しない",
            detailed);

        var english = new HealTooltipFormatter(ResxLocalizer.English).Format(TooltipDisplayMode.Normal, Estimate(25862, WhiteMage));
        Assert.Equal("Total cure potency: 1000–2000 (depends on how many times it triggers)", english[2]);
        Assert.Contains(Format(25862, WhiteMage, TooltipDisplayMode.Developer), l => l.Contains("PerRemainingStack 200: ", StringComparison.Ordinal));
    }

    [Fact]
    public void LiturgyOfTheBell_WithoutStats_GivesTheReason_AndTheReuseActionIsTheSame()
    {
        var none = Estimate(25862, null, 24, 100);
        Assert.Equal(HpUnsupportedReason.StatsUnavailable, none.Stacked!.Triggered.Unsupported);
        Assert.All(none.Stacked.Outcomes, o => Assert.Null(o.Normal));
        Assert.DoesNotContain(UnverifiedCondition.PlacedObjectModifier, none.Stacked.Unverified);
        Assert.Equal(["総回復力: 1000〜2000(発動回数による)", "回復量の推定: 未対応(能力値を取得できない)"], Format(25862, null));

        var reuse = PotencyParser.Parse(28509, Samples[25862].EnglishDescription, 24, 100);
        var e = new HealEstimator(Data).Estimate(reuse, new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(reuse), WhiteMage)!;
        Assert.Equal(Estimate(25862, WhiteMage).Stacked!.Outcomes, e.Stacked!.Outcomes);
    }

    /// <summary>説明文の回復力がデータと違えば、スタック型として扱わない(ゲームの更新で変わった場合)。</summary>
    [Fact]
    public void LiturgyOfTheBell_IsNotStacked_WhenTheDescriptionChanged()
    {
        var changed = Samples[25862].EnglishDescription.Replace("200 for every remaining stack", "250 for every remaining stack", StringComparison.Ordinal);
        Assert.NotEqual(Samples[25862].EnglishDescription, changed);
        var profile = PotencyParser.Parse(25862, changed, 24, 100);
        var e = new HealEstimator(Data).Estimate(profile, new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile), WhiteMage)!;
        Assert.Null(e.Stacked);
        Assert.Equal(400, Assert.Single(e.Immediates).Potency);
    }

    [Fact]
    public void LiturgyOfTheBell_IsInTheDiagnosticJson()
    {
        var catalog = new WhiteMageCatalog();
        var info = new PerformanceAnalyzer(
                new PotencyRepository(catalog), catalog.Engine(), new SustainedResolver(SustainedEffectSet.LoadEmbedded()), new HealEstimator(Data))
            .Analyze(25862, new ComparisonContext(24, 100, _ => true), WhiteMage)!;
        var stacked = JsonSerializer.SerializeToElement(PerformanceDiagnostic.From(info), ActionDiagnostics.JsonOptions).GetProperty("healing").GetProperty("stacked");
        Assert.Equal(400, stacked.GetProperty("triggered").GetProperty("potency").GetInt32());
        Assert.Equal("player", stacked.GetProperty("triggered").GetProperty("actor").GetString());
        Assert.Equal(200, stacked.GetProperty("potencyPerRemainingStack").GetInt32());
        Assert.Equal((1000, 2000), (stacked.GetProperty("minimumPotency").GetInt32(), stacked.GetProperty("maximumPotency").GetInt32()));
        Assert.Equal(6, stacked.GetProperty("outcomes").GetArrayLength());
        Assert.Equal(0.963m, stacked.GetProperty("observedRatioMinimum").GetDecimal());
        Assert.Contains("placedObjectModifier", stacked.GetProperty("unverified").EnumerateArray().Select(x => x.GetString()));
    }

    /// <summary>回復・バリアを持つ全アクションで、値か未対応の理由のどちらか一方だけがある。</summary>
    [Fact]
    public void EveryAction_HasAValueOrAReason() => Assert.All(Samples.Keys, id =>
    {
        if (Estimate(id, WhiteMage) is not { } e)
        {
            return;
        }

        Assert.All(Parts(e).Append(e.Stacked?.Triggered).OfType<HpEstimate>(), p => Assert.True((p.Normal == null) == (p.Unsupported != null)));
        Assert.All(e.Barriers, b => Assert.True((b.Normal == null) == (b.Unsupported != null)));
    });
}
