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

public class StatsProfileTests
{
    private static readonly Dictionary<uint, ActionFacts> Samples = new[] { "heal_samples_source", "sustained_samples_source", "whm_potency_source" }
        .SelectMany(n => JsonDocument.Parse(DescriptionData.Read($"{n}_2026.11.25.json"))
            .RootElement.GetProperty("actions").EnumerateArray())
        .Select(e => e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!)
        .ToDictionary(f => f.Id);

    private static readonly HealModelSet Data = HealModelSet.LoadEmbedded();

    private static readonly ProfileDerivation WhiteMageDerivation = new(MainStatKind.Mind, 115, 30, 3, false);

    /// <summary>12.7 のアレクサンドリア(フェイス3ロール)の白魔道士。値はユーザーの照合の結果。</summary>
    private static StatsProfile Profile(CapturedRoleBonus? bonus = null, int level = 100, int mind = 4350, int vitality = 3972, bool food = false) => new(
        "id1", "テスト",
        new Dictionary<string, int>
        {
            [AttributeKeys.Mind] = mind, [AttributeKeys.Vitality] = vitality, [AttributeKeys.Strength] = 300, [AttributeKeys.Dexterity] = 400,
            [AttributeKeys.Intelligence] = 500, [AttributeKeys.Determination] = 2504, [AttributeKeys.CriticalHit] = 2526,
            [AttributeKeys.Tenacity] = 420, [AttributeKeys.SpellSpeed] = 1052, [AttributeKeys.SkillSpeed] = 420, [AttributeKeys.MaximumHp] = 110513,
        },
        new CapturedWeapon(139, true, 139, true, true, 700, 100, false),
        new CaptureConditions(24, level, 1, false, 700, 1, [], food, 1, "2026.11.25.0000.0000", "0.0.0", DateTimeOffset.UnixEpoch),
        bonus ?? new CapturedRoleBonus([PartyBonusRole.Tank, PartyBonusRole.Healer, PartyBonusRole.MagicalRanged], BonusCertainty.UserSpecified, BonusBasis.UserSelected));

    private static RoleSelection Roles(params PartyBonusRole[] roles) => new(true, roles.ToHashSet());

    private static HealEstimate Estimate(uint id, CharacterStats stats) => TryEstimate(id, stats)!;

    private static HealEstimate? TryEstimate(uint id, CharacterStats stats)
    {
        var profile = PotencyParser.Parse(id, Samples[id].EnglishDescription, stats.ClassJobId, stats.Level);
        return new HealEstimator(Data).Estimate(profile, new SustainedResolver(SustainedEffectSet.LoadEmbedded()).Resolve(profile), stats);
    }

    /// <summary>12.7: フェイス3ロール→4ロールで MND 4350→4392、VIT 3972→4011。基準 4224・3857 で両方を説明できる。</summary>
    [Theory]
    [InlineData(4350, 3, 4224, 4, 4392)]
    [InlineData(3972, 3, 3857, 4, 4011)]
    public void RoleBonus_ReverseAndReapply_MatchesTheMeasurement(int captured, int from, int expectedBase, int to, int expected)
    {
        Assert.Equal(expectedBase, RoleBonusRules.Base(captured, from));
        Assert.Equal(expected, RoleBonusRules.Apply(expectedBase, to));
        Assert.Equal(captured, RoleBonusRules.Apply(expectedBase, from));
    }

    /// <summary>floor(b × 1.05) にならない値には、基準がない。逆算は一意(単調増加)。</summary>
    [Fact]
    public void RoleBonus_Base_IsUniqueOrMissing()
    {
        var reachable = Enumerable.Range(1000, 2000).Select(b => RoleBonusRules.Apply(b, 5)).ToHashSet();
        var missing = Enumerable.Range(1100, 1000).First(v => !reachable.Contains(v));
        Assert.Null(RoleBonusRules.Base(missing, 5));
        Assert.All(reachable.Where(v => v is > 1100 and < 2000), v => Assert.Equal(v, RoleBonusRules.Apply(RoleBonusRules.Base(v, 5)!.Value, 5)));
        Assert.Equal(1234, RoleBonusRules.Base(1234, 0));
        Assert.Equal(3, RoleBonusRules.Percent([PartyBonusRole.Tank, PartyBonusRole.Healer, PartyBonusRole.Healer, PartyBonusRole.Melee]));
        Assert.Equal(0, new RoleSelection(false, new HashSet<PartyBonusRole> { PartyBonusRole.Tank }).Percent);
    }

    [Fact]
    public void Simulation_KeepsTheCapturedValues_WhenTheBonusIsUnchanged()
    {
        var profile = Profile();
        var same = ProfileSimulation.Simulate(profile, Roles(PartyBonusRole.Tank, PartyBonusRole.Healer, PartyBonusRole.MagicalRanged));
        Assert.Equal(SimulationBonusStatus.Captured, same.Status);
        Assert.Same(profile.Attributes, same.Values);
        Assert.Empty(same.BaseValues);
        Assert.True(same.MaximumHpAvailable);
        Assert.Equal(SimulationBonusStatus.Captured, ProfileSimulation.Simulate(profile, null).Status);
    }

    /// <summary>逆算・掛け直しは暫定値として、原本とは別に返す。副能力値と原本は変えず、最大HP は使わない。</summary>
    [Fact]
    public void Simulation_ProvisionalValues_AreSeparateFromTheOriginal()
    {
        var profile = Profile();
        var sim = ProfileSimulation.Simulate(profile, Roles(PartyBonusRole.Tank, PartyBonusRole.Healer, PartyBonusRole.MagicalRanged, PartyBonusRole.Melee));

        Assert.Equal(SimulationBonusStatus.Provisional, sim.Status);
        Assert.Equal((3, 4, 4), (sim.CapturedPercent, sim.RequestedPercent, sim.AppliedPercent));
        Assert.Equal((4224, 4392), (sim.BaseValues[AttributeKeys.Mind], sim.Values[AttributeKeys.Mind]));
        Assert.Equal((3857, 4011), (sim.BaseValues[AttributeKeys.Vitality], sim.Values[AttributeKeys.Vitality]));
        Assert.Equal(2504, sim.Values[AttributeKeys.Determination]);
        Assert.Equal(4350, profile.Attributes[AttributeKeys.Mind]);
        Assert.False(sim.MaximumHpAvailable);

        var off = ProfileSimulation.Simulate(profile, new RoleSelection(false, new HashSet<PartyBonusRole>()));
        Assert.Equal((0, 4224), (off.AppliedPercent, off.Values[AttributeKeys.Mind]));
    }

    [Fact]
    public void Simulation_DoesNotForceAReverse_WhenTheCapturedBonusIsUnknownOrInconsistent()
    {
        var unknown = Profile(new CapturedRoleBonus([], BonusCertainty.Unknown, BonusBasis.Undetermined));
        var a = ProfileSimulation.Simulate(unknown, Roles(PartyBonusRole.Tank));
        Assert.Equal((SimulationBonusStatus.CapturedBonusUnknown, (int?)null), (a.Status, a.AppliedPercent));
        Assert.Same(unknown.Attributes, a.Values);
        Assert.True(a.MaximumHpAvailable);

        var missing = Enumerable.Range(4000, 500).First(v => RoleBonusRules.Base(v, 5) == null);
        var all = new CapturedRoleBonus(Enum.GetValues<PartyBonusRole>(), BonusCertainty.Estimated, BonusBasis.PartyList);
        var b = ProfileSimulation.Simulate(Profile(all, mind: missing), Roles(PartyBonusRole.Healer));
        Assert.Equal(SimulationBonusStatus.ReverseFailed, b.Status);
        Assert.Equal(missing, b.Values[AttributeKeys.Mind]);
        Assert.Equal(((int?)1, (int?)5), (b.RequestedPercent, b.AppliedPercent));
        Assert.True(b.MaximumHpAvailable);
    }

    /// <summary>同じ能力値なら、プロファイルからの推定は Tooltip(現在の能力値)の推定と同じになる。ジョブ・レベルはプロファイルのもの。</summary>
    [Fact]
    public void ProfileEstimate_EqualsTheTooltipEstimate_ForTheSameStats()
    {
        var solo = Profile(new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));
        var stats = ProfileSimulation.ToHealStats(solo, ProfileSimulation.Simulate(solo, null), WhiteMageDerivation);
        var tooltip = new CharacterStats(24, 100, MainStatKind.Mind, 4350, 115, 2504, 2526, 420, 1052, 139, true, true, null, 30, 3, 110513, 1, false, false) { SkillSpeed = stats.SkillSpeed };

        Assert.Equal(tooltip, stats);
        Assert.Equal(Estimate(120, tooltip).Immediates[0].Normal, Estimate(120, stats).Immediates[0].Normal);

        var lv90 = ProfileSimulation.ToHealStats(Profile(level: 90), ProfileSimulation.Simulate(Profile(level: 90), null), WhiteMageDerivation);
        Assert.Equal((24, 90), (lv90.ClassJobId, lv90.Level));
    }

    /// <summary>ボーナスを含む能力値はプレイヤーのパーティの未検証の条件を付け、食事の印は原本の条件のまま。最大HP は、変えたときだけ使わない。</summary>
    [Fact]
    public void ProfileEstimate_CarriesTheUnverifiedConditions()
    {
        var profile = Profile(food: true);
        var captured = ProfileSimulation.ToHealStats(profile, ProfileSimulation.Simulate(profile, null), WhiteMageDerivation);
        Assert.Contains(UnverifiedCondition.RoleBonus, Estimate(120, captured).Immediates[0].Unverified);
        Assert.Contains(UnverifiedCondition.FoodOrMedicine, Estimate(120, captured).Immediates[0].Unverified);

        var off = ProfileSimulation.ToHealStats(profile, ProfileSimulation.Simulate(profile, new RoleSelection(false, new HashSet<PartyBonusRole>())), WhiteMageDerivation);
        Assert.DoesNotContain(UnverifiedCondition.RoleBonus, Estimate(120, off).Immediates[0].Unverified);
        Assert.Null(off.MaximumHp);
        Assert.True(off.MaximumHpNotSimulated);

        // 最大HP 基準のバリア(ブラックナイト)。変えたときは推定せず、理由を示す。変えないときは原本の最大HP を使う。
        var drk = new ProfileDerivation(MainStatKind.Strength, 105, 0, 0, false);
        var tank = Profile() with { Conditions = Profile().Conditions with { ClassJobId = 32 } };
        var changed = ProfileSimulation.ToHealStats(tank, ProfileSimulation.Simulate(tank, Roles(PartyBonusRole.Tank)), drk);
        Assert.Equal(HpUnsupportedReason.MaximumHpNotSimulated, Assert.Single(Estimate(7393, changed).Barriers).Unsupported);
        var kept = ProfileSimulation.ToHealStats(tank, ProfileSimulation.Simulate(tank, null), drk);
        Assert.NotNull(Assert.Single(Estimate(7393, kept).Barriers).Normal);
    }

    /// <summary>最大HP 基準の効果を出さないとき、通常表示でも理由が分かる。</summary>
    [Theory]
    [InlineData(false, "回復量の推定: 未対応(最大HPに基づく効果。ロールボーナスを変えたときの最大HPの換算が未確認)")]
    [InlineData(true, "Healing estimate: unavailable (effect based on maximum HP; the maximum HP conversion for a changed role bonus is unverified)")]
    public void MaximumHpNotSimulated_IsExplainedInTheNormalView(bool english, string expected)
    {
        var tank = Profile() with { Conditions = Profile().Conditions with { ClassJobId = 32 } };
        var stats = ProfileSimulation.ToHealStats(tank, ProfileSimulation.Simulate(tank, Roles(PartyBonusRole.Tank)), new(MainStatKind.Strength, 105, 0, 0, false));
        var lines = TooltipRow.ToPlain(new HealTooltipFormatter(english ? ResxLocalizer.English : ResxLocalizer.Japanese).Format(TooltipDisplayMode.Normal, Estimate(7393, stats)));
        Assert.Contains(expected, lines);
    }

    /// <summary>
    /// 2026.11.25 のゲームデータの ClassJob(Role, PrimaryStat, PartyBonus)。ActionDataProbe で読んだ値。
    /// PartyBonus は比較のためだけに持つ(判定には使わない)。
    /// </summary>
    private static readonly Dictionary<string, (uint Id, byte Role, byte Primary, byte PartyBonus)> Jobs = new()
    {
        ["GLA"] = (1, 1, 1, 1), ["PGL"] = (2, 2, 1, 3), ["MRD"] = (3, 1, 1, 1), ["LNC"] = (4, 2, 1, 3), ["ARC"] = (5, 3, 2, 4), ["CNJ"] = (6, 4, 5, 2),
        ["THM"] = (7, 3, 4, 5), ["PLD"] = (19, 1, 1, 1), ["MNK"] = (20, 2, 1, 3), ["WAR"] = (21, 1, 1, 1), ["DRG"] = (22, 2, 1, 3), ["BRD"] = (23, 3, 2, 4),
        ["WHM"] = (24, 4, 5, 2), ["BLM"] = (25, 3, 4, 5), ["SMN"] = (27, 3, 4, 5), ["SCH"] = (28, 4, 5, 2), ["NIN"] = (30, 2, 2, 4), ["MCH"] = (31, 3, 2, 4),
        ["DRK"] = (32, 1, 1, 1), ["AST"] = (33, 4, 5, 2), ["SAM"] = (34, 2, 1, 3), ["RDM"] = (35, 3, 4, 5), ["BLU"] = (36, 3, 4, 5), ["GNB"] = (37, 1, 1, 1),
        ["DNC"] = (38, 3, 2, 4), ["RPR"] = (39, 2, 1, 3), ["SGE"] = (40, 4, 5, 2), ["VPR"] = (41, 2, 2, 4), ["PCT"] = (42, 3, 4, 5), ["BST"] = (43, 2, 1, 3),
    };

    /// <summary>公式の5分類(5.0のパッチノートのパーティボーナスの表と、7.5のジョブガイド)。</summary>
    private static readonly Dictionary<PartyBonusRole, string[]> Official = new()
    {
        [PartyBonusRole.Tank] = ["GLA", "PLD", "MRD", "WAR", "DRK", "GNB"],
        [PartyBonusRole.Healer] = ["CNJ", "WHM", "SCH", "AST", "SGE"],
        [PartyBonusRole.Melee] = ["PGL", "MNK", "LNC", "DRG", "NIN", "SAM", "RPR", "VPR", "BST"],
        [PartyBonusRole.PhysicalRanged] = ["ARC", "BRD", "MCH", "DNC"],
        [PartyBonusRole.MagicalRanged] = ["THM", "BLM", "SMN", "RDM", "BLU", "PCT"],
    };

    private static PartyBonusRole? RoleOf(string job) => PartyRoleRules.FromClassJob(Jobs[job].Role, Jobs[job].Primary);

    [Fact]
    public void PartyRole_FollowsTheOfficialFiveRoles_ForEveryClassAndJob()
    {
        Assert.Equal(Jobs.Keys.Order(), Official.Values.SelectMany(v => v).Order());
        Assert.All(Official, g => Assert.All(g.Value, job => Assert.Equal(g.Key, RoleOf(job))));
        Assert.Equal(PartyBonusRole.Melee, RoleOf("NIN"));
        Assert.Equal(PartyBonusRole.Melee, RoleOf("VPR"));
    }

    /// <summary>ClassJob.PartyBonus の列は、忍者・ヴァイパーを吟遊詩人と同じ値にしている。公式の分類とは違うので使わない(観測の記録)。</summary>
    [Fact]
    public void PartyBonusColumn_DiffersFromTheOfficialRoles_ForNinjaAndViper()
    {
        Assert.Equal(Jobs["BRD"].PartyBonus, Jobs["NIN"].PartyBonus);
        Assert.Equal(Jobs["BRD"].PartyBonus, Jobs["VPR"].PartyBonus);
        Assert.NotEqual(RoleOf("BRD"), RoleOf("NIN"));
    }

    [Theory]
    [InlineData(new[] { "WHM", "NIN", "SAM" }, 2)]
    [InlineData(new[] { "WHM", "NIN", "BRD" }, 3)]
    [InlineData(new[] { "WHM", "VPR", "MCH" }, 3)]
    [InlineData(new[] { "PLD", "WAR", "WHM", "SCH", "NIN", "VPR", "DNC", "PCT" }, 5)]
    [InlineData(new[] { "DRK", "AST", "RPR", "BRD", "BLM" }, 5)]
    [InlineData(new[] { "SGE", "NIN" }, 2)]
    public void Detect_CountsTheOfficialRolesInAPlayerParty(string[] party, int expected)
    {
        var bonus = PartyRoleRules.Detect([.. party.Select(RoleOf)], true);
        Assert.Equal((BonusCertainty.Estimated, BonusBasis.PartyList, (int?)expected), (bonus.Certainty, bonus.Basis, bonus.Percent));
    }

    /// <summary>チョコボはパーティリストに入らない(バディリストだけ)。ソロとして 0%。</summary>
    [Fact]
    public void Detect_SoloWithABuddyChocobo_IsZeroPercent()
    {
        var outside = PartyRoleRules.Detect([], false);
        Assert.Equal((BonusCertainty.Estimated, BonusBasis.Solo, (int?)0), (outside.Certainty, outside.Basis, outside.Percent));
        Assert.Equal(0, PartyRoleRules.Detect([RoleOf("WHM")], false).Percent);
    }

    /// <summary>フェイスなどの NPC はパーティリストに入らない。コンテンツの中で1人なら、ソロと区別できないので不明。</summary>
    [Fact]
    public void Detect_NpcPartyInsideContent_IsUnknown()
    {
        var trust = PartyRoleRules.Detect([], true);
        Assert.Equal((BonusCertainty.Unknown, BonusBasis.Undetermined, (int?)null), (trust.Certainty, trust.Basis, trust.Percent));
        Assert.Null(PartyRoleRules.Detect([RoleOf("WHM")], true).Percent);
    }

    /// <summary>分類できないクラス・ジョブ(採集・製作職や、未知の値)がいれば、率を決めない。分かったロールは記録に残す。</summary>
    [Fact]
    public void Detect_UnknownClassJob_MakesTheBonusUnknown()
    {
        Assert.Null(PartyRoleRules.FromClassJob(0, 0));
        Assert.Null(PartyRoleRules.FromClassJob(3, 1));
        Assert.Null(PartyRoleRules.FromClassJob(9, 2));
        var bonus = PartyRoleRules.Detect([RoleOf("WHM"), RoleOf("NIN"), null], true);
        Assert.Equal((BonusCertainty.Unknown, BonusBasis.PartyList, (int?)null), (bonus.Certainty, bonus.Basis, bonus.Percent));
        Assert.Equal([PartyBonusRole.Healer, PartyBonusRole.Melee], bonus.Roles);

        // 不明なら、選んだ条件は計算に使わず、選んだ率は表示のために返す。
        var sim = ProfileSimulation.Simulate(Profile(bonus), Roles(PartyBonusRole.Healer, PartyBonusRole.Tank));
        Assert.Equal((SimulationBonusStatus.CapturedBonusUnknown, (int?)2, (int?)null), (sim.Status, sim.RequestedPercent, sim.AppliedPercent));
    }

    /// <summary>
    /// シミュレーション画面で常に出す注意(暫定値、条件の未適用、推定できない理由など)は短い要約にする。長い説明は折りたたみの側に置く。
    /// 英語は日本語の2倍まで(表示ガイドライン 9.6)。
    /// </summary>
    [Theory]
    [InlineData("Sim.Notice")]
    [InlineData("Sim.StatusProvisional")]
    [InlineData("Sim.StatusUnknown")]
    [InlineData("Sim.StatusReverseFailed")]
    [InlineData("Sim.StatusUnknownUntouched")]
    [InlineData("Sim.NotApplied")]
    [InlineData("Sim.MaximumHpNotSimulated")]
    [InlineData("Sim.UnlockNote")]
    [InlineData("Sim.AppliedOriginalNotRequested")]
    public void SimulationNotes_AreShortSummaries(string key)
    {
        var ja = ResxLocalizer.Japanese.Get(key);
        var en = ResxLocalizer.English.Get(key);
        Assert.InRange(ja.Length, 1, 50);
        Assert.InRange(en.Length, 1, 120);
        Assert.True(ResxLocalizer.Japanese.Get("Sim.BonusRuleDetails").Length > ja.Length);
    }

    /// <summary>
    /// シミュレーション画面の表示: 前提と理論値の注記は一覧の上に1回、保存した条件による未検証の条件も上にまとめ、各アクションにはアクション固有の条件だけを書く。
    /// 見出しは「保存した能力値から計算」。Tooltip の表示は変わらない。
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SimulationView_SeparatesSharedAndActionSpecificNotes(bool english)
    {
        var loc = english ? ResxLocalizer.English : ResxLocalizer.Japanese;
        var formatter = new HealTooltipFormatter(loc);
        var profile = Profile(food: true);
        var stats = ProfileSimulation.ToHealStats(profile, ProfileSimulation.Simulate(profile, null), WhiteMageDerivation);
        var cure = Estimate(120, stats);
        // アクション固有の条件(回数、バリアの式、種類など)を持つ白魔道士の技を1つ選ぶ。
        var regen = new uint[] { 137, 133, 37010, 7432, 25861, 16536, 25862, 3570, 16531 }
            .Where(Samples.ContainsKey).Select(id => Estimate(id, stats))
            .First(e => e.Immediates.SelectMany(p => p.Unverified).Concat(e.Sustained.SelectMany(x => x.Unverified)).Concat(e.Barriers.SelectMany(b => b.Unverified))
                .Any(c => c is not (UnverifiedCondition.ItemLevelSync or UnverifiedCondition.RoleBonus or UnverifiedCondition.FoodOrMedicine)));
        var shared = HealTooltipFormatter.SharedConditions([cure, regen]);
        // テストのプロファイルは IL700 で武器の上限が掛かっている(アイテムレベルシンクの条件も付く)。
        Assert.Equal([UnverifiedCondition.ItemLevelSync, UnverifiedCondition.RoleBonus, UnverifiedCondition.FoodOrMedicine], shared.Order());
        var view = new HealSimulationView(shared);
        string Condition(UnverifiedCondition c) => loc.Get($"Hp.Condition.{c}");

        // Tooltip は従来どおり(前提、注記、「現在の能力値から計算」、共通の条件も各アクションに)。
        var tooltip = formatter.Format(TooltipDisplayMode.Detailed, cure);
        Assert.Contains(loc.Get("Hp.HeadingHeal"), tooltip);
        Assert.Contains(loc.Get("Hp.Premise"), tooltip);
        Assert.Contains(loc.Get("Hp.Note"), tooltip);
        Assert.Contains(tooltip, l => l.StartsWith(loc.Get("Hp.UnverifiedLabel"), StringComparison.Ordinal) && l.Contains(Condition(UnverifiedCondition.RoleBonus), StringComparison.Ordinal));
        Assert.EndsWith(loc.Get("Hp.HasUnverified"), Assert.Single(formatter.Format(TooltipDisplayMode.Normal, cure)), StringComparison.Ordinal);

        // シミュレーション: ケアルは共通の条件だけなので、固有の条件の行も通常表示の印もない。
        var simCure = formatter.Format(TooltipDisplayMode.Detailed, cure, view);
        Assert.Contains(loc.Get("Hp.SimHeadingHeal"), simCure);
        Assert.DoesNotContain(loc.Get("Hp.HeadingHeal"), simCure);
        Assert.DoesNotContain(loc.Get("Hp.Premise"), simCure);
        Assert.DoesNotContain(loc.Get("Hp.Note"), simCure);
        Assert.DoesNotContain(simCure, l => l.Contains(Condition(UnverifiedCondition.RoleBonus), StringComparison.Ordinal));
        Assert.DoesNotContain(loc.Get("Hp.HasUnverified"), Assert.Single(formatter.Format(TooltipDisplayMode.Normal, cure, view)), StringComparison.Ordinal);

        // 固有の条件だけを、固有の条件の見出しで残す。
        var simRegen = formatter.Format(TooltipDisplayMode.Detailed, regen, view);
        var own = Assert.Single(simRegen, l => l.StartsWith(loc.Get("Hp.SimOwnUnverified"), StringComparison.Ordinal));
        Assert.DoesNotContain(Condition(UnverifiedCondition.RoleBonus), own, StringComparison.Ordinal);
        Assert.DoesNotContain(Condition(UnverifiedCondition.FoodOrMedicine), own, StringComparison.Ordinal);
        Assert.Contains(formatter.Format(TooltipDisplayMode.Normal, regen, view), l => l.EndsWith(loc.Get("Hp.HasUnverified"), StringComparison.Ordinal));

        // 一覧の上の共通の注記。
        var notes = formatter.SimulationNotes(shared);
        Assert.Equal(loc.Get("Hp.SimPremise"), notes[0]);
        Assert.Equal(loc.Get("Hp.Note"), notes[1]);
        Assert.StartsWith(loc.Get("Hp.SimSharedUnverified"), notes[2], StringComparison.Ordinal);
        Assert.Contains(Condition(UnverifiedCondition.FoodOrMedicine), notes[2], StringComparison.Ordinal);
        Assert.DoesNotContain(english ? "current stats" : "現在の能力値", string.Join("\n", notes.Concat(simCure).Concat(simRegen)), StringComparison.Ordinal);
    }

    /// <summary>
    /// 通常表示の型付きの項目: Tooltip の通常表示はこの項目から作る(名前と値は同じ)。バリアはバリア量の列、注記(自分が対象など)は括弧の中の語。
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SummaryItems_MatchTheTooltipLines_AndSeparateColumns(bool english)
    {
        var loc = english ? ResxLocalizer.English : ResxLocalizer.Japanese;
        var formatter = new HealTooltipFormatter(loc);
        var profile = Profile();
        var whm = ProfileSimulation.ToHealStats(profile, ProfileSimulation.Simulate(profile, null), WhiteMageDerivation);
        var drk = ProfileSimulation.ToHealStats(profile, ProfileSimulation.Simulate(profile, null), new(MainStatKind.Strength, 105, 0, 0, false)) with { ClassJobId = 32 };
        var checkedItems = 0;
        foreach (var (id, stats) in Samples.Keys.Select(id => (id, whm)).Append((7393u, drk)))
        {
            if (TryEstimate(id, stats) is not { } e)
            {
                continue;
            }

            var items = formatter.SummaryItems(e);
            var lines = formatter.Format(TooltipDisplayMode.Normal, e);
            var composed = items.Where(i => i.Value != null).Select(i => $"{i.Label}: {i.Value}{(i.HasUnverified ? loc.Get("Hp.HasUnverified") : string.Empty)}");
            Assert.Equal(composed, lines.Take(composed.Count()));
            checkedItems += items.Count;
        }

        Assert.True(checkedItems > 20);

        var blackest = Assert.Single(formatter.SummaryItems(Estimate(7393, drk)));
        Assert.Equal(HealSummaryColumn.Barrier, blackest.Column);
        Assert.Equal([loc.Get("Hp.OnSelf")], blackest.Qualifiers);
        Assert.Equal(HealSummaryColumn.Heal, formatter.SummaryItems(Estimate(120, whm))[0].Column);
        Assert.Empty(formatter.SummaryItems(Estimate(120, whm))[0].Qualifiers);
    }

    /// <summary>
    /// 万魔殿パンデモニウム零式:天獄編2(939)に「下限アイテムレベルでの参加」で入ったときの白魔道士(2026-12-22、ユーザーの実測)。
    /// 武器の魔法基本性能はゲーム内で 126(IL635)。修正前は参加下限 IL を判定せず、レベルシンクの上限 IL660 の 131 で計算していた。
    /// ケアルの通常回復量の中心値は、131 で 13861、126 で 13465(約2.94% の差。ユーザーの報告)。
    /// このテストのキャラクターは種族などがユーザーと違い、絶対値は一致しない(約0.1%高い)ので、131 と 126 の比を確かめる。
    /// </summary>
    [Fact]
    public void AnabaseiosMinimumItemLevel_WeaponDamageChangesCureByReportedRatio()
    {
        var high = CureMid(131);
        var low = CureMid(126);
        Assert.InRange(high / low, (13861m / 13465m) - 0.0005m, (13861m / 13465m) + 0.0005m);
    }

    private static decimal CureMid(int weapon)
    {
        var profile = new StatsProfile(
            "id939", "テスト",
            new Dictionary<string, int>
            {
                [AttributeKeys.Mind] = 3005, [AttributeKeys.Vitality] = 2893, [AttributeKeys.Determination] = 2125, [AttributeKeys.CriticalHit] = 2135,
                [AttributeKeys.SpellSpeed] = 993, [AttributeKeys.Piety] = 527, [AttributeKeys.Tenacity] = 420, [AttributeKeys.MaximumHp] = 63972,
            },
            new CapturedWeapon(weapon, true, weapon, true, false, 700, 100, false),
            new CaptureConditions(24, 90, 1, true, weapon == 126 ? 635 : 660, 939, [], false, 1, "2026.11.25.0000.0000", "0.0.0", DateTimeOffset.UnixEpoch),
            new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));
        var stats = ProfileSimulation.ToHealStats(profile, ProfileSimulation.Simulate(profile, null), WhiteMageDerivation);
        Assert.Equal(weapon, stats.WeaponDamage);
        return Estimate(120, stats).Immediates.Single().Normal!.Mid;
    }

    /// <summary>係数の検証による条件(レベル)は、すべての結果に付くときだけ共通にする。</summary>
    [Fact]
    public void SharedConditions_IncludeLevelOnlyWhenAllResultsHaveIt()
    {
        var lv85 = Profile(level: 78, bonus: new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));
        var stats = ProfileSimulation.ToHealStats(lv85, ProfileSimulation.Simulate(lv85, null), WhiteMageDerivation);
        var cure = Estimate(120, stats);
        Assert.Contains(UnverifiedCondition.Level, cure.Immediates[0].Unverified);
        Assert.Contains(UnverifiedCondition.Level, HealTooltipFormatter.SharedConditions([cure, Estimate(137, stats)]));

        var lv100 = Profile(bonus: new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));
        var regen = Estimate(137, ProfileSimulation.ToHealStats(lv100, ProfileSimulation.Simulate(lv100, null), WhiteMageDerivation));
        Assert.DoesNotContain(UnverifiedCondition.EffectKind, HealTooltipFormatter.SharedConditions([Estimate(120, ProfileSimulation.ToHealStats(lv100, ProfileSimulation.Simulate(lv100, null), WhiteMageDerivation)), regen]));
    }

    /// <summary>Tooltip(現在の能力値)で最大HP が読めないときの理由は、従来どおり。</summary>
    [Fact]
    public void TooltipStats_WithoutMaximumHp_KeepTheOldReason()
    {
        var stats = new CharacterStats(32, 100, MainStatKind.Strength, 6000, 105, 2000, 2000, 420, 420, 150, false, false, null, 0, 0, null, 1, false, false);
        Assert.Equal(HpUnsupportedReason.StatsUnavailable, Assert.Single(Estimate(7393, stats).Barriers).Unsupported);
    }

    [Fact]
    public void Store_RoundTrips_AndKeepsUnknownFields()
    {
        var json = StatsProfileStore.Serialize([Profile()]);
        var withExtra = json.Replace("\"name\": \"テスト\"", "\"name\": \"テスト\",\n      \"futureField\": { \"a\": 1 }", StringComparison.Ordinal)
            .Replace("\"mind\": 4350", "\"mind\": 4350,\n        \"futureStat\": 7", StringComparison.Ordinal);
        var loaded = StatsProfileStore.Parse(withExtra);

        Assert.True(loaded.CanSave);
        Assert.Empty(loaded.Issues);
        var p = Assert.Single(loaded.Profiles);
        Assert.Equal(7, p.Attribute("futureStat"));
        Assert.Equal(Profile().Bonus.Roles, p.Bonus.Roles);
        Assert.Equal(BonusCertainty.UserSpecified, p.Bonus.Certainty);
        Assert.Equal(Profile().Conditions.CapturedAtUtc, p.Conditions.CapturedAtUtc);

        var again = StatsProfileStore.Serialize(loaded.Profiles);
        Assert.Contains("futureField", again, StringComparison.Ordinal);
        Assert.Contains("futureStat", again, StringComparison.Ordinal);
        Assert.Contains("\"schemaVersion\": 1", again, StringComparison.Ordinal);
        Assert.DoesNotContain("percent", again, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>新しい版、壊れたファイル、不正なプロファイルは、上書きしないよう保存を止める。空なら新しく作れる。</summary>
    [Theory]
    [InlineData("""{"schemaVersion":2,"profiles":[]}""")]
    [InlineData("""{"profiles":[]}""")]
    [InlineData("{")]
    [InlineData("""{"schemaVersion":1,"profiles":[{"id":"","name":"x"}]}""")]
    public void Store_StopsSaving_WhenTheFileCannotBeKept(string json)
    {
        var loaded = StatsProfileStore.Parse(json);
        Assert.False(loaded.CanSave);
        Assert.NotEmpty(loaded.Issues);
    }

    /// <summary>
    /// JSON として正しいが保存形式として不正な内容。例外を投げず、保存を止める(修正前は、ルートが配列などで InvalidOperationException、
    /// schemaVersion が小数や範囲外で FormatException が出て、プラグインの初期化で止まりうった)。
    /// </summary>
    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"schemaVersion":1,"profiles":[]}]""")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("""{"schemaVersion":"1","profiles":[]}""")]
    [InlineData("""{"schemaVersion":1.5,"profiles":[]}""")]
    [InlineData("""{"schemaVersion":1e40,"profiles":[]}""")]
    [InlineData("""{"schemaVersion":4294967297,"profiles":[]}""")]
    [InlineData("""{"schemaVersion":-1,"profiles":[]}""")]
    [InlineData("""{"schemaVersion":null,"profiles":[]}""")]
    [InlineData("""{"schemaVersion":1}""")]
    [InlineData("""{"schemaVersion":1,"profiles":null}""")]
    [InlineData("""{"schemaVersion":1,"profiles":{}}""")]
    [InlineData("""{"schemaVersion":1,"profiles":[null]}""")]
    [InlineData("""{"schemaVersion":1,"profiles":[1]}""")]
    [InlineData("""{"schemaVersion":1,"profiles":[],"futureRoot":1}""")]
    public void Store_MalformedButValidJson_DoesNotThrowAndStopsSaving(string json)
    {
        var loaded = StatsProfileStore.Parse(json);
        Assert.False(loaded.CanSave);
        Assert.NotEmpty(loaded.Issues);
        Assert.Empty(loaded.Profiles);
    }

    /// <summary>
    /// プロファイルの必須項目の欠落や不正な値。そのプロファイルだけを除き、正しいものは読む。保存は止める(除いたものを消さない)。
    /// 文字列で書いた数値("100")は、保存形式の設定(Web の既定)で数値として読むので、不正としない(値は失わない)。
    /// </summary>
    [Theory]
    [InlineData("\"id\": \"", "\"id\": null, \"x\": \"")]
    [InlineData("\"name\": \"テスト\",", "")]
    [InlineData("\"name\": \"テスト\"", "\"name\": \"   \"")]
    [InlineData("\"attributes\": {", "\"attributes\": null, \"old\": {")]
    [InlineData("\"level\": 100", "\"level\": 0")]
    [InlineData("\"level\": 100", "\"level\": 1e40")]
    [InlineData("\"mind\": 4350", "\"mind\": -1")]
    [InlineData("\"certainty\": \"userSpecified\"", "\"certainty\": 99")]
    [InlineData("\"certainty\": \"userSpecified\"", "\"certainty\": \"unknownValue\"")]
    [InlineData("\"statusIds\": [", "\"statusIds\": null, \"old\": [")]
    [InlineData("\"itemLevel\": 700", "\"itemLevel\": -5")]
    public void Store_InvalidProfile_IsSkippedAndSavingStops(string find, string replace)
    {
        var good = Profile() with { Id = "good" };
        var json = StatsProfileStore.Serialize([Profile(), good]);
        var first = json.IndexOf(find, StringComparison.Ordinal);
        Assert.True(first >= 0, find);
        var broken = json[..first] + replace + json[(first + find.Length)..];

        var loaded = StatsProfileStore.Parse(broken);
        Assert.False(loaded.CanSave);
        Assert.NotEmpty(loaded.Issues);
        Assert.Equal("good", Assert.Single(loaded.Profiles).Id);
    }

    [Fact]
    public void Store_RejectsDuplicateIds_AndAcceptsAnEmptyFile()
    {
        var json = StatsProfileStore.Serialize([Profile(), Profile()]);
        var loaded = StatsProfileStore.Parse(json);
        Assert.False(loaded.CanSave);
        Assert.Single(loaded.Profiles);

        Assert.True(StatsProfileStore.Parse(null).CanSave);
        Assert.True(StatsProfileStore.Parse("   ").CanSave);
    }

    /// <summary>プロファイルは、プラグインの設定のコピー・読み込みの対象にしない(別ファイル)。</summary>
    [Fact]
    public void Profiles_AreNotPartOfTheSettingsTransfer()
    {
        Assert.Equal("stats-profiles.json", StatsProfileStore.FileName);
        Assert.DoesNotContain(ActionLens.Core.Settings.SettingsTransfer.RequiredKeys, k => k.Contains("Profile", StringComparison.Ordinal));
    }
}
