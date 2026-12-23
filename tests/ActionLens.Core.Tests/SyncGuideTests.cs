// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;
using ActionLens.Core.Profiles;

namespace ActionLens.Core.Tests;

/// <summary>シンク条件の再現ガイド、実効の IL の上限、プロファイルの初期名。</summary>
public class SyncGuideTests
{
    // ContentFinderCondition の値(2026.11.25)。名前は持たない(表示のときにシートから引く)。
    private static readonly DutySync Omega = new(908, 28, 3, 90, 635, 0, false, false, false);
    private static readonly DutySync Sildihn = new(868, 30, 11, 90, 635, 575, true, false, false);
    private static readonly DutySync AnotherSildihn = new(878, 30, 31, 90, 635, 610, false, false, false);
    private static readonly DutySync AnotherSildihnSavage = new(879, 30, 2, 90, 635, 0, false, false, false);
    private static readonly DutySync Excitatron = new(819, 9, 3, 90, 635, 0, true, false, false);
    // 万魔殿パンデモニウム零式:天獄編2(Anabaseios: The Tenth Circle (Savage))。実測した場所。煉獄編2(881、Abyssos)ではない。
    private static readonly DutySync Anabaseios10 = new(939, 5, 3, 90, 0, 635, true, true, false);
    // 星霊間欠 ハーム島(the Aetherfont)。ダンジョン(ContentType 2)。
    private static readonly DutySync Aetherfont = new(822, 2, 3, 90, 0, 605, true, true, false);
    private static readonly DutySync Excitatron6000MinIl = new(5001, 9, 3, 90, 635, 600, true, true, false);
    private static readonly DutySync Rokkon = new(945, 30, 11, 90, 665, 605, true, false, false);
    private static readonly DutySync DancingMad = new(1094, 28, 3, 100, 0, 0, false, false, false);
    private static readonly DutySync PvP = new(9999, 6, 3, 90, 635, 0, true, false, true);

    private static readonly DutySync[] Duties = [Omega, Sildihn, AnotherSildihn, AnotherSildihnSavage, Excitatron, Anabaseios10, Aetherfont, Rokkon, DancingMad, PvP];

    [Fact]
    public void TestDuties_UseTheMeasuredContentId()
    {
        // 実測は 939(天獄編2)。881(煉獄編2、参加下限 605)と取り違えない。
        Assert.Equal(939u, Anabaseios10.Id);
        Assert.Equal(635, Anabaseios10.ItemLevelRequired);
        var records = SyncRecordSet.LoadEmbedded();
        Assert.Equal([939u, 939u], records.Observations.Where(o => o.Entry is { LevelSync: true } && o.Party == "solo" && o.Content != 822).Select(o => o.Content));
        Assert.DoesNotContain(records.Observations, o => o.Content == 881);
        Assert.DoesNotContain(records.Pairs, p => p.Alternative == 881);
    }

    private static int? LevelItemLevel(int level) => level switch { 90 => 660, 100 => 690, _ => null };

    private static SyncTarget Target(DutySync d) => SyncGuide.Targets(Duties).Single(t => t.Duty.Id == d.Id);

    // ---- 実効の IL の上限 ----

    private static ItemLevelCapInput Inside(DutySync d, DutyEntrySettings? entry, bool levelSynced = true) =>
        new(levelSynced, 90, 660, d.Id, d.ItemLevelSync, d.ItemLevelRequired, d.AllowMinimumIL, entry);

    /// <summary>
    /// 修正前の再現: 入場の設定を見ないと、天獄編2 ではレベルシンクの上限 IL660(武器 131)になる。
    /// 修正後は、設定を読めないときは同じ値のまま「未確認」と示す(確定した値として扱わない)。
    /// </summary>
    [Fact]
    public void Anabaseios10_WithoutEntrySettings_FallsBackToLevelCapAsUnverified()
    {
        var cap = ItemLevelCapRules.Resolve(Inside(Anabaseios10, null));
        Assert.Equal(660, cap.Cap);
        Assert.Equal(ItemLevelCapSource.MinimumItemLevelUnknown, cap.Source);
        Assert.True(cap.Uncertain);
    }

    /// <summary>4つの設定を ON にして入ると IL635(ゲーム内の魔法基本性能 126。2026-12-22 の実測)。</summary>
    [Fact]
    public void Anabaseios10_MinimumItemLevelOn_UsesRequiredItemLevel()
    {
        var cap = ItemLevelCapRules.Resolve(Inside(Anabaseios10, new(true, true, true, true)));
        Assert.Equal(new ItemLevelCap(635, ItemLevelCapSource.MinimumItemLevel, false), cap);
    }

    /// <summary>下限の設定なしでは IL660(ハーム島と同じ能力値。2026-12-22 の実測)。参加下限 IL を常には当てはめない。</summary>
    [Fact]
    public void Anabaseios10_MinimumItemLevelOff_UsesLevelCap()
    {
        var cap = ItemLevelCapRules.Resolve(Inside(Anabaseios10, new(true, true, false, true)));
        Assert.Equal(new ItemLevelCap(660, ItemLevelCapSource.LevelSync, false), cap);
    }

    [Fact]
    public void ContentCap_IsCertainOnlyWhenEntryIsReadAndNotUnrestricted()
    {
        Assert.Equal(new ItemLevelCap(635, ItemLevelCapSource.ContentSync, false), ItemLevelCapRules.Resolve(Inside(Sildihn, new(false, false, false, false))));
        Assert.True(ItemLevelCapRules.Resolve(Inside(Sildihn, null)).Uncertain);
        Assert.True(ItemLevelCapRules.Resolve(Inside(Sildihn, new(true, true, false, false))).Uncertain);
    }

    /// <summary>
    /// 武器の IL が参加下限 IL 以下なら、下限の設定によらず武器は下がらない(武器は確定)。
    /// ただしコンテンツの上限は武器によらないので、下限の設定を読めなかったことは残す。
    /// </summary>
    [Fact]
    public void MinimumItemLevel_WeaponBelowRequired_WeaponIsCertainButCapStaysUnverified()
    {
        var input = Inside(Anabaseios10, null, levelSynced: false);
        Assert.Equal(new WeaponItemLevelSync(630, 630, false), ItemLevelCapRules.ResolveWeapon(input, 630, 90));
        var cap = ItemLevelCapRules.Resolve(input);
        Assert.Equal(ItemLevelCapSource.MinimumItemLevelUnknown, cap.Source);
        Assert.True(cap.Uncertain);
    }

    /// <summary>
    /// コンテンツの上限は武器によらない。IL635 のシンクで IL630 の武器を使っても、上限は 635 のまま(武器は下がらない)。
    /// 修正前は、武器が下がらないとき上限が null になり、シンクの条件が消えていた。
    /// </summary>
    [Fact]
    public void ContentCap_IsKeptWhenWeaponIsBelowIt()
    {
        var input = Inside(Sildihn, new(false, false, false, false));
        Assert.Equal(new ItemLevelCap(635, ItemLevelCapSource.ContentSync, false), ItemLevelCapRules.Resolve(input));
        var weapon = ItemLevelCapRules.ResolveWeapon(input, 630, 90);
        Assert.Equal(new WeaponItemLevelSync(630, 630, false), weapon);
        Assert.False(weapon.Reduced);

        var higher = ItemLevelCapRules.ResolveWeapon(input, 710, 100);
        Assert.Equal(new WeaponItemLevelSync(710, 635, false), higher);
        Assert.True(higher.Reduced);
    }

    /// <summary>上限が不確かでも、どの場合でも武器が同じなら武器は確定。武器が上限を超えるときだけ武器も不確か。</summary>
    [Fact]
    public void UncertainContentCap_WeaponUncertainOnlyWhenItMatters()
    {
        var input = Inside(Sildihn, null);
        Assert.Equal(new ItemLevelCap(635, ItemLevelCapSource.ContentSync, true), ItemLevelCapRules.Resolve(input));
        Assert.False(ItemLevelCapRules.ResolveWeapon(input, 630, 90).Uncertain);
        Assert.True(ItemLevelCapRules.ResolveWeapon(input, 710, 100).Uncertain);
    }

    /// <summary>レベルシンクの上限は、装備レベルが有効レベル以下の武器には働かない。コンテンツの上限はそれでも働く。</summary>
    [Fact]
    public void LevelCap_OnlyForWeaponsAboveLevel_ContentCapStillApplies()
    {
        var outside = new ItemLevelCapInput(true, 90, 660, 0, 0, 0, false, null);
        Assert.Equal(new ItemLevelCap(660, ItemLevelCapSource.LevelSync, false), ItemLevelCapRules.Resolve(outside));
        Assert.False(ItemLevelCapRules.ResolveWeapon(outside, 665, 90).Reduced);
        Assert.Equal(660, ItemLevelCapRules.ResolveWeapon(outside, 665, 91).EffectiveItemLevel);

        // コンテンツの上限 690 > レベルの上限 660: 実効の上限は 660。装備レベル 90 の IL700 の武器は、コンテンツの上限で 690 になる。
        var duty = new ItemLevelCapInput(true, 90, 660, 5002, 690, 0, false, new(false, true, false, true));
        Assert.Equal(new ItemLevelCap(660, ItemLevelCapSource.LevelSync, false), ItemLevelCapRules.Resolve(duty));
        Assert.Equal(690, ItemLevelCapRules.ResolveWeapon(duty, 700, 90).EffectiveItemLevel);
    }

    [Fact]
    public void OutsideContent_UsesLevelSyncOnly()
    {
        var cap = ItemLevelCapRules.Resolve(new(true, 90, 660, 0, 0, 0, false, null));
        Assert.Equal(new ItemLevelCap(660, ItemLevelCapSource.LevelSync, false), cap);
        Assert.Equal(ItemLevelCapSource.None, ItemLevelCapRules.Resolve(new(false, 100, 690, 0, 0, 0, false, null)).Source);
    }

    /// <summary>制限解除でレベルシンクなしの入場では、コンテンツの上限も参加下限 IL も当てはめない。</summary>
    [Fact]
    public void UnrestrictedWithoutLevelSync_AppliesNoContentSync()
    {
        Assert.Equal(new ItemLevelCap(null, ItemLevelCapSource.None, false), ItemLevelCapRules.Resolve(Inside(Sildihn, new(true, false, false, false), levelSynced: false)));
        Assert.Equal(new ItemLevelCap(null, ItemLevelCapSource.None, false), ItemLevelCapRules.Resolve(Inside(Anabaseios10, new(true, false, false, false), levelSynced: false)));

        // 下限の設定との組み合わせは未確認: 上限を決めず、不確かとする。
        var withMinimum = ItemLevelCapRules.Resolve(Inside(Anabaseios10, new(true, false, true, false), levelSynced: false));
        Assert.Null(withMinimum.Cap);
        Assert.True(withMinimum.Uncertain);
    }

    /// <summary>コンテンツ固有の上限と下限の設定が両方あるとき: 下限の設定 ON なら参加下限 IL で計算し、不確かとする。OFF ならコンテンツの上限。</summary>
    [Fact]
    public void ContentCapAndMinimumItemLevel_Coexisting()
    {
        var on = ItemLevelCapRules.Resolve(Inside(Excitatron6000MinIl, new(false, false, true, true)));
        Assert.Equal(new ItemLevelCap(600, ItemLevelCapSource.MinimumItemLevelWithContentSync, true), on);
        Assert.False(ProfileNaming.IsConfirmedCap(on.Source));

        var off = ItemLevelCapRules.Resolve(Inside(Excitatron6000MinIl, new(false, false, false, true)));
        Assert.Equal(new ItemLevelCap(635, ItemLevelCapSource.ContentSync, false), off);

        // 参加下限 IL がコンテンツの上限以上なら、コンテンツの上限のまま。
        var higher = ItemLevelCapRules.Resolve(Inside(Excitatron6000MinIl with { ItemLevelRequired = 640 }, new(false, false, true, true)));
        Assert.Equal(ItemLevelCapSource.ContentSync, higher.Source);

    }

    /// <summary>
    /// コンテンツ固有の上限と下限の設定が両方あり、入場の設定を読めないとき: コンテンツの上限で計算し、不確かとする。
    /// 下限の設定 OFF とも ON とも決めない(参加下限 IL も、制限解除で上限が外れる場合もありうる)。
    /// </summary>
    [Fact]
    public void ContentCapAndMinimumItemLevel_EntryUnknown_IsUnverified()
    {
        var input = Inside(Excitatron6000MinIl, null);
        var cap = ItemLevelCapRules.Resolve(input);
        Assert.Equal(new ItemLevelCap(635, ItemLevelCapSource.MinimumItemLevelUnknownWithContentSync, true), cap);
        Assert.False(ProfileNaming.IsConfirmedCap(cap.Source));

        // 武器が参加下限 IL 以下なら、武器はどの場合でも同じ。
        Assert.False(ItemLevelCapRules.ResolveWeapon(input, 600, 90).Uncertain);
        Assert.True(ItemLevelCapRules.ResolveWeapon(input, 620, 90).Uncertain);
        Assert.True(ItemLevelCapRules.ResolveWeapon(input, 710, 100).Uncertain);

        // コンテンツの上限がレベルシンクの上限以上なら、残る不確かさは下限の設定だけ。
        var high = ItemLevelCapRules.Resolve(Inside(Excitatron6000MinIl with { ItemLevelSync = 670 }, null));
        Assert.Equal(new ItemLevelCap(660, ItemLevelCapSource.MinimumItemLevelUnknown, true), high);
    }

    // ---- 対象と候補 ----

    [Fact]
    public void Targets_AreUltimatesAndCriterion()
    {
        var targets = SyncGuide.Targets(Duties);
        Assert.Equal([908u, 1094u, 878u, 879u], targets.Select(t => t.Duty.Id));
        Assert.Equal(SyncTargetKind.Criterion, Target(AnotherSildihn).Kind);
        Assert.Equal(SyncTargetKind.CriterionSavage, Target(AnotherSildihnSavage).Kind);
        Assert.DoesNotContain(targets, t => t.Duty.Id == Sildihn.Id || t.Duty.Id == Rokkon.Id);
    }

    /// <summary>天獄編2 の下限の設定を、最大HP・防御に特殊な補正が疑われるシラディハ水道より前に出す。どちらも確認済みにはしない。</summary>
    [Fact]
    public void Omega_PrefersAnabaseiosMinimumItemLevelOverSildihn()
    {
        var result = SyncGuide.Find(Target(Omega), Duties, LevelItemLevel, SyncRecordSet.LoadEmbedded());
        Assert.Null(result.Missing);
        var ids = result.Candidates.Select(c => c.Duty.Id).ToList();
        Assert.True(ids.IndexOf(939) < ids.IndexOf(868));
        Assert.DoesNotContain(result.Candidates, c => c.Pair?.Status == SyncRecordStatus.Verified);
        Assert.DoesNotContain(result.Candidates, c => c.Duty.Id == 9999);

        var anabaseios = result.Candidates.First(c => c.Duty.Id == 939);
        Assert.Equal(SyncMatchKind.MinimumItemLevel, anabaseios.Match);
        Assert.True(anabaseios.EntryRecorded);
        Assert.Equal(new SyncEntry(true, true, true, true), anabaseios.Entry);
        Assert.Equal(635, anabaseios.Observation!.ItemLevelCap);
        Assert.Equal(SyncReproduction.Unverified, anabaseios.HealingInputs);
        Assert.Equal(SyncRecordStatus.Candidate, anabaseios.Pair!.Status);

        var sildihn = result.Candidates.First(c => c.Duty.Id == 868);
        Assert.True(sildihn.VariantLike);
        Assert.Equal(SyncReproduction.SuspectedDifferent, sildihn.MaxHpAndDefense);
        Assert.Equal(SyncReproduction.Unverified, sildihn.HealingInputs);
        Assert.False(sildihn.EntryRecorded);
    }

    [Fact]
    public void DataOnlyCandidate_IsNotRecorded_AndUsesDefaultEntry()
    {
        var result = SyncGuide.Find(Target(Omega), Duties, LevelItemLevel, SyncRecordSet.LoadEmbedded());
        var excitatron = result.Candidates.Single(c => c.Duty.Id == 819);
        Assert.Null(excitatron.Pair);
        Assert.Null(excitatron.Observation);
        Assert.Equal(SyncReproduction.NotRecorded, excitatron.HealingInputs);
        Assert.Equal(SyncReproduction.NotRecorded, excitatron.MaxHpAndDefense);
        Assert.False(excitatron.EntryRecorded);
        Assert.Equal(SyncGuide.DefaultEntry(SyncMatchKind.SameItemLevelSync), excitatron.Entry);
        Assert.Null(excitatron.Entry.UnrestrictedParty);
    }

    /// <summary>ほかのヴァリアントダンジョンは測っていない。最大HP・防御は類推の「疑い」として示し、回復の入力は記録なしのまま。</summary>
    [Fact]
    public void UnmeasuredVariant_IsSuspectedByAnalogyOnly()
    {
        var target = new SyncTarget(new DutySync(946, 30, 31, 90, 665, 640, false, false, false), SyncTargetKind.Criterion);
        var rokkon = SyncGuide.Find(target, Duties, LevelItemLevel, SyncRecordSet.LoadEmbedded()).Candidates.Single(c => c.Duty.Id == 945);
        Assert.True(rokkon.MaxHpByAnalogy);
        Assert.Equal(SyncReproduction.SuspectedDifferent, rokkon.MaxHpAndDefense);
        Assert.Equal(SyncReproduction.NotRecorded, rokkon.HealingInputs);
    }

    /// <summary>IL の上限が 0 の絶は、上限なしと決めつけず、候補を出さない。</summary>
    [Fact]
    public void MissingItemLevelSync_ShowsNoCandidates()
    {
        var result = SyncGuide.Find(Target(DancingMad), Duties, LevelItemLevel, SyncRecordSet.LoadEmbedded());
        Assert.Equal(SyncMissing.ItemLevelSyncUnknown, result.Missing);
        Assert.Empty(result.Candidates);

        var noLevel = SyncGuide.Find(new SyncTarget(Omega with { Level = 0 }, SyncTargetKind.Ultimate), Duties, LevelItemLevel, SyncRecordSet.Empty);
        Assert.Equal(SyncMissing.LevelUnknown, noLevel.Missing);
    }

    [Fact]
    public void LevelSyncOnly_MatchesWhenLevelItemLevelEqualsTargetCap()
    {
        var target = new SyncTarget(new DutySync(5000, 28, 3, 90, 660, 0, false, false, false), SyncTargetKind.Ultimate);
        var result = SyncGuide.Find(target, Duties, LevelItemLevel, SyncRecordSet.LoadEmbedded());
        var kier = result.Candidates.Single(c => c.Duty.Id == 822);
        Assert.Equal(SyncMatchKind.LevelSyncOnly, kier.Match);
        Assert.Equal(660, kier.Observation!.ItemLevelCap);

        // 天獄編2 の下限の設定なし(IL660)の記録は、レベルシンクだけの候補として使う(下限の設定ありの記録と混ぜない)。
        var anabaseios = result.Candidates.Single(c => c.Duty.Id == 939);
        Assert.Equal(SyncMatchKind.LevelSyncOnly, anabaseios.Match);
        Assert.Equal(660, anabaseios.Observation!.ItemLevelCap);
        Assert.Equal(false, anabaseios.Observation.Entry!.MinimumItemLevel);
    }

    /// <summary>版の更新で候補の IL が変わったら、記録を古いものとして扱う(記録の値を信じない)。</summary>
    [Fact]
    public void ChangedGameData_MarksObservationOutdated()
    {
        var changed = Duties.Select(d => d.Id == 868 ? d with { ItemLevelSync = 640 } : d).ToArray();
        var target = new SyncTarget(Omega with { ItemLevelSync = 640 }, SyncTargetKind.Ultimate);
        var sildihn = SyncGuide.Find(target, changed, LevelItemLevel, SyncRecordSet.LoadEmbedded()).Candidates.Single(c => c.Duty.Id == 868);
        Assert.True(sildihn.ObservationOutdated);
        Assert.False(sildihn.EntryRecorded);
    }

    // ---- 記録の読み込み ----

    [Fact]
    public void EmbeddedRecords_LoadWithoutIssues_AndHaveResourceKeys()
    {
        var records = SyncRecordSet.LoadEmbedded();
        Assert.Empty(records.Issues);
        Assert.NotEmpty(records.Pairs);
        Assert.All(records.Observations, o => Assert.Contains(o.Party, SimulationText.SyncParties));
        Assert.All(records.Pairs, p => Assert.Contains(p.Note!, SimulationText.SyncNotes));

        // 同梱の記録に、確認済みの対応はまだない(攻略先の中の能力値と照合していない)。
        Assert.DoesNotContain(records.Pairs, p => p.Status == SyncRecordStatus.Verified);
    }

    [Fact]
    public void Records_RejectBrokenInput_AndDowngradeInconsistentVerified()
    {
        Assert.NotEmpty(SyncRecordSet.Parse("{").Issues);
        Assert.NotEmpty(SyncRecordSet.Parse("""{"schemaVersion":2}""").Issues);
        var parsed = SyncRecordSet.Parse("""
            {"schemaVersion":1,
             "observations":[{"content":0,"level":90,"itemLevelCap":635,"party":"solo","gameVersion":"x","date":"d","maxHpAndDefense":"unverified"}],
             "pairs":[{"target":908,"alternative":868,"status":"verified","healingInputs":"matches","maxHpAndDefense":"unverified"},
                      {"target":908,"alternative":908,"status":"candidate","healingInputs":"unverified","maxHpAndDefense":"unverified"}]}
            """);
        Assert.Empty(parsed.Observations);
        Assert.Equal(SyncRecordStatus.Candidate, Assert.Single(parsed.Pairs).Status);
        Assert.Equal(3, parsed.Issues.Count);
    }

    // ---- キャプチャ元と攻略先 ----

    private static CaptureConditions Conditions(uint content, int level, bool synced, int? cap, ItemLevelCapSource? source = null) =>
        new(24, level, 1, synced, cap, content, [], false, 1, "2026.11.25", "0.0.0", DateTimeOffset.UnixEpoch, source);

    private static StatsProfile Captured(uint content, int level, int? cap, ItemLevelCapSource? source, bool uncertain = false) => new(
        "id", "p", new Dictionary<string, int>(), new CapturedWeapon(126, true, 126, true, uncertain, 710, 100, false),
        Conditions(content, level, true, cap, source), new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));

    private static DutySync? DutyOf(uint id) => Duties.FirstOrDefault(d => d.Id == id);

    private static CaptureSyncMatch Compare(StatsProfile p, DutySync target) => SyncGuide.Compare(p, target, DutyOf(p.Conditions.ContentFinderConditionId));

    [Fact]
    public void Compare_SeparatesCaptureSourceFromTarget()
    {
        Assert.Equal(CaptureSyncMatch.SameContent, Compare(Captured(908, 90, 635, ItemLevelCapSource.ContentSync), Omega));
        Assert.Equal(CaptureSyncMatch.SyncMatches, Compare(Captured(939, 90, 635, ItemLevelCapSource.MinimumItemLevel), Omega));
        Assert.Equal(CaptureSyncMatch.SyncDiffers, Compare(Captured(939, 90, 660, ItemLevelCapSource.LevelSync), Omega));
        Assert.Equal(CaptureSyncMatch.Unknown, Compare(Captured(939, 90, null, ItemLevelCapSource.None), Omega));
        Assert.Equal(CaptureSyncMatch.Unknown, Compare(Captured(939, 100, 735, ItemLevelCapSource.LevelSync), DancingMad));
    }

    /// <summary>同じコンテンツでも、入場の設定でシンクが違えば一致としない。</summary>
    [Fact]
    public void Compare_SameContentWithDifferentSync_IsNotAMatch()
    {
        var target = new SyncTarget(Anabaseios10 with { ItemLevelSync = 635 }, SyncTargetKind.Ultimate).Duty;
        Assert.Equal(CaptureSyncMatch.SyncDiffers, SyncGuide.Compare(Captured(939, 90, 660, ItemLevelCapSource.LevelSync), target, Anabaseios10));
        Assert.Equal(CaptureSyncMatch.SameContent, SyncGuide.Compare(Captured(939, 90, 635, ItemLevelCapSource.MinimumItemLevel), target, Anabaseios10));
    }

    /// <summary>実効の上限が不確かなプロファイル(設定を読めない、判定の前の保存、不確かな武器)は比べない。</summary>
    [Fact]
    public void Compare_UncertainCapture_IsUnknown()
    {
        Assert.Equal(CaptureSyncMatch.Unknown, Compare(Captured(939, 90, 660, ItemLevelCapSource.MinimumItemLevelUnknown, uncertain: true), Omega));
        Assert.Equal(CaptureSyncMatch.Unknown, Compare(Captured(939, 90, 660, null), Omega));
        Assert.Equal(CaptureSyncMatch.Unknown, Compare(Captured(868, 90, 635, ItemLevelCapSource.ContentSync, uncertain: true), Omega));
    }

    /// <summary>天獄編2 の IL635 の記録は候補にすぎず、絶オメガの中の能力値と一致したとは扱わない。</summary>
    [Fact]
    public void Anabaseios_IsOnlyACandidateForOmega()
    {
        var pair = SyncRecordSet.LoadEmbedded().Pairs.Single(p => p.Target == 908 && p.Alternative == 939);
        Assert.Equal(SyncRecordStatus.Candidate, pair.Status);
        Assert.Equal(SyncReproduction.Unverified, pair.HealingInputs);
        Assert.Equal(SyncReproduction.Unverified, pair.MaxHpAndDefense);
        Assert.Equal(SyncMatchKind.MinimumItemLevel, pair.Match);
    }

    /// <summary>同じコンテンツの記録でも、入場の設定(下限の設定の有無)が違う記録は混ぜない。記録の並び順にもよらない。</summary>
    [Fact]
    public void Observations_AreChosenByEntrySettings_NotByContentAlone()
    {
        var records = SyncRecordSet.LoadEmbedded();
        var reversed = new SyncRecordSet([.. records.Observations.Reverse()], records.Pairs, []);
        foreach (var set in new[] { records, reversed })
        {
            var minimum = SyncGuide.Find(Target(Omega), Duties, LevelItemLevel, set).Candidates.Single(c => c.Duty.Id == 939);
            Assert.Equal(635, minimum.Observation!.ItemLevelCap);
            Assert.True(minimum.Observation.Entry!.MinimumItemLevel);
        }

        // 下限の設定ありの記録しかなければ、レベルシンクだけの候補には記録を使わない。
        var onlyMinimum = new SyncRecordSet([.. records.Observations.Where(o => o.Content == 939 && o.Entry!.MinimumItemLevel == true)], [], []);
        var target660 = new SyncTarget(new DutySync(5000, 28, 3, 90, 660, 0, false, false, false), SyncTargetKind.Ultimate);
        var levelOnly = SyncGuide.Find(target660, Duties, LevelItemLevel, onlyMinimum).Candidates.Single(c => c.Duty.Id == 939);
        Assert.Null(levelOnly.Observation);
        Assert.False(levelOnly.EntryRecorded);
    }

    private static SyncObservation Observed(int cap, SyncEntry? entry, string date = "2026-12-22", uint content = 939) =>
        new(content, 90, cap, "solo", "2026.11.25", date, [], SyncReproduction.NotRecorded, entry);

    /// <summary>
    /// 4つの設定のどれか1つでも違う記録は使わない。修正前は、下限の設定 ON でさえあれば制限解除 OFF や超える力 OFF の記録も同じものとして使っていた。
    /// </summary>
    [Fact]
    public void ObservationFits_AnyDifferentSettingIsNotTheSameRecord()
    {
        Assert.True(SyncGuide.ObservationFits(Observed(635, new(true, true, true, true)), SyncMatchKind.MinimumItemLevel, out var none));
        Assert.Equal(0, none);
        Assert.False(SyncGuide.ObservationFits(Observed(635, new(false, true, true, true)), SyncMatchKind.MinimumItemLevel, out _));
        Assert.False(SyncGuide.ObservationFits(Observed(635, new(true, false, true, true)), SyncMatchKind.MinimumItemLevel, out _));
        Assert.False(SyncGuide.ObservationFits(Observed(635, new(true, true, true, false)), SyncMatchKind.MinimumItemLevel, out _));
        Assert.False(SyncGuide.ObservationFits(Observed(660, new(true, true, false, true)), SyncMatchKind.MinimumItemLevel, out _));

        Assert.True(SyncGuide.ObservationFits(Observed(660, new(true, true, false, true)), SyncMatchKind.LevelSyncOnly, out _));
        Assert.False(SyncGuide.ObservationFits(Observed(660, new(true, true, true, true)), SyncMatchKind.LevelSyncOnly, out _));
        Assert.False(SyncGuide.ObservationFits(Observed(660, new(true, true, false, false)), SyncMatchKind.LevelSyncOnly, out _));

        // 制限解除でレベルシンクなしは、シンクが働かない。どの種類の記録にもしない。
        Assert.False(SyncGuide.ObservationFits(Observed(635, new(true, false, false, true)), SyncMatchKind.SameItemLevelSync, out _));
    }

    /// <summary>未記録の設定は OFF とみなさない。種類を決める設定が未記録なら、その種類の記録にしない。ほかの項目の未記録は数えて、記録のあるものを先にする。</summary>
    [Fact]
    public void ObservationFits_UnrecordedSettingsStayUnrecorded()
    {
        // 下限の設定が未記録: 下限の記録にも、レベルシンクだけの記録にもしない(OFF とも ON ともみなさない)。
        Assert.False(SyncGuide.ObservationFits(Observed(660, new(true, true, null, true)), SyncMatchKind.MinimumItemLevel, out _));
        Assert.False(SyncGuide.ObservationFits(Observed(660, new(true, true, null, true)), SyncMatchKind.LevelSyncOnly, out _));

        // 超える力が未記録: 使えるが、未記録として数える。
        Assert.True(SyncGuide.ObservationFits(Observed(660, new(true, true, false, null)), SyncMatchKind.LevelSyncOnly, out var unknown));
        Assert.Equal(1, unknown);

        // 設定をまったく記録していない観測は、通常の IL シンクの記録としてだけ使う(シラディハ水道の記録)。
        Assert.True(SyncGuide.ObservationFits(Observed(635, null, content: 868), SyncMatchKind.SameItemLevelSync, out var all));
        Assert.Equal(2, all);
        Assert.False(SyncGuide.ObservationFits(Observed(635, null), SyncMatchKind.MinimumItemLevel, out _));

        // 選ばれた記録の設定は、記録のまま(未記録は null のまま)表示に渡す。
        var target660 = new SyncTarget(new DutySync(5000, 28, 3, 90, 660, 0, false, false, false), SyncTargetKind.Ultimate);
        var set = new SyncRecordSet([Observed(660, new(true, true, false, null))], [], []);
        var candidate = SyncGuide.Find(target660, Duties, LevelItemLevel, set).Candidates.Single(c => c.Duty.Id == 939);
        Assert.True(candidate.EntryRecorded);
        Assert.Null(candidate.Entry.SilenceEcho);
    }

    /// <summary>複数の記録は、並び順ではなく、データとの一致、未記録の少なさ、日付で選ぶ。結果の違う記録が並べば、どれとも決めない。</summary>
    [Fact]
    public void SelectObservation_DoesNotDependOnArrayOrder()
    {
        var partial = Observed(660, new(null, true, false, true));
        var full = Observed(660, new(true, true, false, true));
        var older = Observed(660, new(true, true, false, true), date: "2026-12-01");
        var outdated = Observed(650, new(true, true, false, true), date: "2026-12-30");
        foreach (var list in new[] { new[] { partial, full, older, outdated }, [outdated, older, full, partial] })
        {
            Assert.Same(full, SyncGuide.SelectObservation(list, Anabaseios10, SyncMatchKind.LevelSyncOnly, 660));
        }

        // 同じ条件で並び、結果(IL)が違う記録: どちらが正しいか決められないので選ばない。
        var conflictA = Observed(660, new(true, true, false, null));
        var conflictB = Observed(660, new(null, true, false, true)) with { MaxHpAndDefense = SyncReproduction.Differs };
        Assert.Null(SyncGuide.SelectObservation([conflictA, conflictB], Anabaseios10, SyncMatchKind.LevelSyncOnly, 660));
        Assert.Null(SyncGuide.SelectObservation([conflictB, conflictA], Anabaseios10, SyncMatchKind.LevelSyncOnly, 660));

        // 結果が同じなら、設定の並びで決まった1件(並び順によらない)。
        var sameA = Observed(660, new(true, true, false, null));
        var sameB = Observed(660, new(null, true, false, true));
        Assert.Same(SyncGuide.SelectObservation([sameA, sameB], Anabaseios10, SyncMatchKind.LevelSyncOnly, 660),
            SyncGuide.SelectObservation([sameB, sameA], Anabaseios10, SyncMatchKind.LevelSyncOnly, 660));
    }

    /// <summary>同じ場所・同じ設定で結果の違う記録は、読み込みで問題として示す。同梱の記録にはない。</summary>
    [Fact]
    public void Records_FlagConflictingObservations()
    {
        Assert.Empty(SyncRecordSet.LoadEmbedded().Issues);
        var json = """
            {"schemaVersion":1,"observations":[
              {"content":939,"level":90,"itemLevelCap":635,"party":"solo","gameVersion":"2026.11.25","date":"2026-12-22","locationStatusIds":[],"maxHpAndDefense":"notRecorded","entry":{"unrestrictedParty":true,"levelSync":true,"minimumItemLevel":true,"silenceEcho":true}},
              {"content":939,"level":90,"itemLevelCap":660,"party":"solo","gameVersion":"2026.11.25","date":"2026-12-22","locationStatusIds":[],"maxHpAndDefense":"notRecorded","entry":{"unrestrictedParty":true,"levelSync":true,"minimumItemLevel":true,"silenceEcho":true}}
            ],"pairs":[]}
            """;
        Assert.Contains(SyncRecordSet.Parse(json).Issues, i => i.Contains("939", StringComparison.Ordinal));
    }

    /// <summary>上限そのものが不確かと記録したプロファイルは比べない。記録のない古いプロファイル(null)は、武器の不確かさで判断する(従来どおり)。</summary>
    [Fact]
    public void Compare_RecordedCapUncertainty_IsUnknown()
    {
        var captured = Captured(868, 90, 635, ItemLevelCapSource.ContentSync);
        Assert.Equal(CaptureSyncMatch.SyncMatches, Compare(captured, Omega));
        Assert.Equal(CaptureSyncMatch.Unknown, Compare(captured with { Conditions = captured.Conditions with { ItemLevelCapUncertain = true } }, Omega));
        Assert.Equal(CaptureSyncMatch.SyncMatches, Compare(captured with { Conditions = captured.Conditions with { ItemLevelCapUncertain = false } }, Omega));
    }

    // ---- プロファイルの初期名 ----

    private static string Name(int? cap, ItemLevelCapSource? source, string? content, params string[] existing) =>
        ProfileNaming.DefaultName("白魔道士", 90, cap, source, content, existing, "{0} Lv{1}", "IL{0}", "・", "{0} ({1})");

    [Fact]
    public void DefaultName_IncludesConfirmedCapAndContent()
    {
        Assert.Equal("白魔道士 Lv90・IL635・万魔殿パンデモニウム零式：天獄編2", Name(635, ItemLevelCapSource.MinimumItemLevel, "万魔殿パンデモニウム零式：天獄編2"));
        Assert.Equal("白魔道士 Lv90・IL660", Name(660, ItemLevelCapSource.LevelSync, null));
    }

    /// <summary>実効の上限を確定できないときは、IL を名前に入れない(装備の平均 IL も使わない)。</summary>
    [Theory]
    [InlineData(ItemLevelCapSource.MinimumItemLevelUnknown)]
    [InlineData(ItemLevelCapSource.ContentSync)]
    [InlineData(ItemLevelCapSource.None)]
    public void DefaultName_OmitsUnconfirmedCap(ItemLevelCapSource source) =>
        Assert.Equal("白魔道士 Lv90・場所", Name(660, source, "場所"));

    [Fact]
    public void DefaultName_NumbersOnlyDuplicates()
    {
        Assert.Equal("白魔道士 Lv90", Name(null, null, null, "別の名前"));
        Assert.Equal("白魔道士 Lv90 (2)", Name(null, null, null, "白魔道士 Lv90"));
        Assert.Equal("白魔道士 Lv90 (3)", Name(null, null, null, "白魔道士 Lv90", "白魔道士 Lv90 (2)"));
    }

    // ---- 保存済みのプロファイル ----

    private static StatsProfile Saved(uint content, int? cap, ItemLevelCapSource? source) => new(
        "id", "保存済み", new Dictionary<string, int>(), new CapturedWeapon(131, true, 131, true, false, 710, 100, false),
        Conditions(content, 90, true, cap, source), new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo));

    /// <summary>判定の前に天獄編2 で保存した IL660・131 のプロファイルは、影響のおそれとして示す(保存値は書き換えない)。</summary>
    [Fact]
    public void OldAnabaseiosProfile_IsFlagged_WithoutRewriting()
    {
        var old = Saved(939, 660, null);
        Assert.True(ProfileNaming.MayHaveMissedMinimumItemLevel(old, Anabaseios10));
        Assert.Equal(131, old.Weapon.MagicDamage);

        Assert.False(ProfileNaming.MayHaveMissedMinimumItemLevel(Saved(939, 660, ItemLevelCapSource.LevelSync), Anabaseios10));
        Assert.False(ProfileNaming.MayHaveMissedMinimumItemLevel(Saved(868, 635, null), Sildihn));
        Assert.False(ProfileNaming.MayHaveMissedMinimumItemLevel(Saved(0, 660, null), null));
    }

    [Fact]
    public void OldProfileJson_WithoutNewFields_StillLoads()
    {
        // この項目を追加する前の保存形式(3つの項目がない)。
        var json = System.Text.RegularExpressions.Regex.Replace(
            StatsProfileStore.Serialize([Saved(939, 660, null)]), @",\s*""itemLevelCapSource"": null,\s*""dutyEntry"": null,\s*""itemLevelCapUncertain"": null", string.Empty);
        Assert.DoesNotContain("itemLevelCapSource", json, StringComparison.Ordinal);
        Assert.DoesNotContain("itemLevelCapUncertain", json, StringComparison.Ordinal);
        var loaded = StatsProfileStore.Parse(json);
        Assert.Empty(loaded.Issues);
        var profile = Assert.Single(loaded.Profiles);
        Assert.Null(profile.Conditions.ItemLevelCapSource);
        Assert.Null(profile.Conditions.ItemLevelCapUncertain);
        Assert.Null(profile.Conditions.DutyEntry);
        Assert.Equal(131, profile.Weapon.MagicDamage);
    }
}
