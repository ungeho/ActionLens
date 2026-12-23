// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Localization;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class TooltipInfoFormatterTests
{
    /// <summary>キーをそのまま返す。文言に依存せず、構造だけを検証する。</summary>
    private sealed class KeyLocalizer : ILocalizer
    {
        public string Get(string key) => key;
    }

    private static ActionTooltipInfo GlareIII(uint? managerAdjusted = 25859, int? level = 100, bool synced = false) =>
        new(
            DisplayedActionId: 25859,
            AgentActionId: 25859,
            AgentOriginalId: 16533,
            AgentAdjustedId: 25859,
            ManagerAdjustedId: managerAdjusted,
            EffectiveLevel: level,
            IsLevelSynced: synced,
            CastType: 1,
            Range: 25,
            EffectRange: 0,
            XAxisModifier: 0);

    [Fact]
    public void FormatBody_ShowsIdsLevelAndGameData()
    {
        var lines = TooltipInfoFormatter.FormatBody(GlareIII(), new KeyLocalizer());

        Assert.Equal(
            [
                "Tooltip.ActionId: 25859 (Tooltip.Upgraded)",
                "Tooltip.OriginalId: 16533 / Tooltip.AdjustedId: 25859 / Tooltip.ManagerAdjustedId: 25859",
                "Tooltip.EffectiveLevel: 100",
                "Tooltip.GameData: CastType 1 / Range 25 / EffectRange 0 / XAxisModifier 0",
            ],
            lines);
    }

    [Fact]
    public void FormatBody_WhenNotUpgraded_HasNoUpgradeLabel()
    {
        var info = GlareIII() with { AgentOriginalId = 25859 };

        var lines = TooltipInfoFormatter.FormatBody(info, new KeyLocalizer());

        Assert.Equal("Tooltip.ActionId: 25859", lines[0]);
    }

    [Fact]
    public void FormatBody_ShowsSyncedAndUnavailableValues()
    {
        var lines = TooltipInfoFormatter.FormatBody(GlareIII(managerAdjusted: null, level: 80, synced: true), new KeyLocalizer());

        Assert.EndsWith("Tooltip.ManagerAdjustedId: Tooltip.Unavailable", lines[1]);
        Assert.Equal("Tooltip.EffectiveLevel: 80 (Tooltip.LevelSynced)", lines[2]);
    }

    [Fact]
    public void FormatBody_ShowsNegativeRange()
    {
        // 近接技の Range は -1(武器の射程)。
        var info = GlareIII() with { Range = -1 };

        var lines = TooltipInfoFormatter.FormatBody(info, new KeyLocalizer());

        Assert.Contains("Range -1", lines[3]);
    }

    [Fact]
    public void FormatBody_UsesOnlyRequiredKeys()
    {
        var used = new HashSet<string>();
        var recorder = new RecordingLocalizer(used);

        TooltipInfoFormatter.FormatBody(GlareIII(managerAdjusted: null, level: null, synced: true), recorder);

        Assert.Subset(TooltipInfoFormatter.RequiredKeys.ToHashSet(), used);
    }

    private sealed class RecordingLocalizer(HashSet<string> used) : ILocalizer
    {
        public string Get(string key)
        {
            used.Add(key);
            return key;
        }
    }
}
