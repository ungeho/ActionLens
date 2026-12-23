// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;
using ActionLens.Core.Profiles;

namespace ActionLens.Core.Tests;

/// <summary>シミュレーションの画面で、IL の上限・確かさ・武器の IL・武器の補正を分けて示すこと。</summary>
public class CaptureSyncDisplayTests
{
    private static CaptureConditions Conditions(
        int? cap, ItemLevelCapSource? source, bool? uncertain, bool levelSynced = true, uint content = 939) =>
        new(24, 90, 1, levelSynced, cap, content, [], false, 1, "2026.11.25", "0.0.0", DateTimeOffset.UnixEpoch, source, null, uncertain);

    private static CapturedWeapon Weapon(bool synced, bool uncertain, int itemLevel = 710) =>
        new(131, synced, 131, synced, uncertain, itemLevel, 100, false);

    [Fact]
    public void Certainty_NullIsNotRecorded_NotCertain()
    {
        Assert.Equal(CapCertainty.Certain, CaptureSyncDisplay.Certainty(Conditions(635, ItemLevelCapSource.MinimumItemLevel, false)));
        Assert.Equal(CapCertainty.Uncertain, CaptureSyncDisplay.Certainty(Conditions(635, ItemLevelCapSource.ContentSync, true)));

        // 古い保存(null)は、根拠が確定の種類でも、不確かを表す種類でも「未記録」。根拠から補わない。
        Assert.Equal(CapCertainty.NotRecorded, CaptureSyncDisplay.Certainty(Conditions(635, ItemLevelCapSource.MinimumItemLevel, null)));
        Assert.Equal(CapCertainty.NotRecorded, CaptureSyncDisplay.Certainty(Conditions(660, ItemLevelCapSource.MinimumItemLevelUnknown, null)));
        Assert.Equal("CapCertainty.NotRecorded", CaptureSyncDisplay.CapCertaintyText(Conditions(660, null, null)).Key);
    }

    /// <summary>上限が不確かなら、要約でも分かる(「未確定」を添える)。確かさが未記録なだけでは添えない。</summary>
    [Fact]
    public void Summary_MarksUncertainCap()
    {
        var uncertain = CaptureSyncDisplay.Summary(Conditions(635, ItemLevelCapSource.ContentSync, true), out var marked);
        Assert.Equal(new TextPart("SummaryLevelSyncCap", 635).Key, uncertain.Key);
        Assert.True(marked);

        CaptureSyncDisplay.Summary(Conditions(635, ItemLevelCapSource.MinimumItemLevel, false), out var certain);
        Assert.False(certain);

        // 古い保存で、記録した根拠が不確かを表すとき(設定を読めなかった)は添える。
        CaptureSyncDisplay.Summary(Conditions(660, ItemLevelCapSource.MinimumItemLevelUnknown, null), out var oldUnknown);
        Assert.True(oldUnknown);

        // 古い保存で、根拠が確定の種類なら添えない(詳細で「未記録」と示す)。
        CaptureSyncDisplay.Summary(Conditions(660, ItemLevelCapSource.LevelSync, null), out var oldLevel);
        Assert.False(oldLevel);
    }

    [Fact]
    public void Summary_WithoutCap()
    {
        // 上限があるかどうかも未確定(制限解除でレベルシンクなし、下限の設定あり)。
        var unknown = CaptureSyncDisplay.Summary(Conditions(null, ItemLevelCapSource.MinimumItemLevelUnknown, true, levelSynced: false), out var marked);
        Assert.Equal("SummaryItemLevelCapUnknown", unknown.Key);
        Assert.False(marked);

        // 確定して上限なし。
        Assert.Equal("SummaryNoSync", CaptureSyncDisplay.Summary(Conditions(null, ItemLevelCapSource.None, false, levelSynced: false), out _).Key);
        Assert.Equal("SummaryNoSync", CaptureSyncDisplay.Summary(Conditions(null, null, null, levelSynced: false, content: 0), out _).Key);

        // 古い保存で、コンテンツの中なのに上限が null: 武器が下がらないとき上限を保存していなかった版なので「記録なし」。
        Assert.Equal("SummaryItemLevelCapNotRecorded", CaptureSyncDisplay.Summary(Conditions(null, null, null, levelSynced: false), out _).Key);
    }

    /// <summary>コンテンツの実効の上限は、武器が下がらなくても示す。古い保存の null は「記録なし」で、「なし」と断定しない。</summary>
    [Fact]
    public void ItemLevelCap_IsShownSeparatelyFromTheWeapon()
    {
        var c = Conditions(635, ItemLevelCapSource.ContentSync, false);
        Assert.Equal(new object[] { 635 }, CaptureSyncDisplay.ItemLevelCap(c).Args);
        Assert.Equal("WeaponNotReduced", CaptureSyncDisplay.WeaponSync(Weapon(false, false, 630)).Args[0]);

        Assert.Equal("ItemLevelCapNotRecorded", CaptureSyncDisplay.ItemLevelCap(Conditions(null, ItemLevelCapSource.None, null)).Key);
        Assert.Equal("NoSync", CaptureSyncDisplay.ItemLevelCap(Conditions(null, ItemLevelCapSource.None, false, levelSynced: false)).Key);
        Assert.Equal("ItemLevelCapUnknown", CaptureSyncDisplay.ItemLevelCap(Conditions(null, ItemLevelCapSource.MinimumItemLevelUnknown, true, levelSynced: false)).Key);
    }

    /// <summary>武器の補正の有無と確かさは、上限の確かさとは別(上限が不確かでも、武器は確定のことがある)。</summary>
    [Fact]
    public void WeaponSync_HasItsOwnCertainty()
    {
        Assert.Equal(new object[] { "WeaponReduced", "WeaponSyncUncertain" }, CaptureSyncDisplay.WeaponSync(Weapon(true, true)).Args);
        Assert.Equal(new object[] { "WeaponNotReduced", "WeaponSyncCertain" }, CaptureSyncDisplay.WeaponSync(Weapon(false, false)).Args);
        Assert.Equal(new object[] { 710, 100 }, CaptureSyncDisplay.WeaponItemLevel(Weapon(false, false)).Args);
        Assert.Equal("NoValue", CaptureSyncDisplay.WeaponItemLevel(Weapon(false, false, 0)).Key);
    }

    /// <summary>表示の文言は日本語・英語の両方にある(キーの網羅は LocalizationResourceTests でも確かめる)。</summary>
    [Fact]
    public void Keys_AreRequiredBySimulationText()
    {
        Assert.All(CaptureSyncDisplay.Keys, k => Assert.Contains(k, SimulationText.RequiredKeys));
        Assert.DoesNotContain("SyncValue", SimulationText.RequiredKeys);
    }
}
