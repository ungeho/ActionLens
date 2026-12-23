// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Profiles;

namespace ActionLens.Core.Tests;

/// <summary>特性の説明文からの恒常的な上位置換。説明文は 2026.11.25 のゲームデータ(英語、TraitTransient)。</summary>
public class TraitUpgradeTests
{
    private static readonly JobAction[] WhiteMage =
    [
        new(119, "Stone", 1), new(127, "Stone II", 18), new(3568, "Stone III", 54), new(7431, "Stone IV", 64), new(16533, "Glare", 72), new(25859, "Glare III", 82),
        new(124, "Medica", 10), new(133, "Medica II", 50), new(37010, "Medica III", 96), new(120, "Cure", 2), new(135, "Cure II", 30),
    ];

    private static TraitText Trait(uint id, int level, string text) => new(id, 24, level, text);

    private static readonly TraitText MedicaMastery = Trait(624, 96, "Upgrades Medica II to Medica III.");

    [Fact]
    public void MedicaII_IsHiddenFromLevel96_ButNotAt95()
    {
        var (upgrades, unresolved) = TraitUpgrades.Resolve([MedicaMastery], WhiteMage);
        Assert.Empty(unresolved);
        Assert.Equal(new ActionUpgrade(133, 37010, 624, 96), Assert.Single(upgrades));
        Assert.DoesNotContain(133u, TraitUpgrades.Replaced(upgrades, WhiteMage, 95));
        Assert.Equal([133u], TraitUpgrades.Replaced(upgrades, WhiteMage, 96));
        Assert.Equal([133u], TraitUpgrades.Replaced(upgrades, WhiteMage, 100));
    }

    /// <summary>連鎖は各組を数える。置換先が習得レベルに達していなければ隠さない。</summary>
    [Fact]
    public void Chains_AreResolvedPairByPair()
    {
        var traits = new[]
        {
            Trait(179, 18, "Upgrades Stone to Stone II."), Trait(181, 54, "Upgrades Stone II to Stone III."), Trait(182, 64, "Upgrades Stone III to Stone IV."),
            Trait(308, 72, "Upgrades Stone IV to Glare."), Trait(487, 82, "Upgrades Glare to Glare III."),
        };
        var (upgrades, _) = TraitUpgrades.Resolve(traits, WhiteMage);
        Assert.Equal([119u, 127u, 3568u, 7431u], TraitUpgrades.Replaced(upgrades, WhiteMage, 72).Order());
        Assert.Equal([119u, 127u, 3568u, 7431u, 16533u], TraitUpgrades.Replaced(upgrades, WhiteMage, 100).Order());

        var late = new ActionUpgrade(124, 37010, 1, 50);
        Assert.Empty(TraitUpgrades.Replaced([late], WhiteMage, 60));
    }

    [Fact]
    public void Respectively_CommaLists_AndExtraClauses_AreParsed()
    {
        JobAction[] bard = [new(100, "Venomous Bite", 6), new(113, "Windbite", 30), new(7406, "Caustic Bite", 64), new(7407, "Stormbite", 64)];
        var (a, _) = TraitUpgrades.Resolve([new(168, 23, 64, "Upgrades Venomous Bite and Windbite to Caustic Bite and Stormbite respectively.")], bard);
        Assert.Equal([(100u, 7406u), (113u, 7407u)], a.Select(u => (u.FromId, u.ToId)));

        JobAction[] sage = [new(24306, "Dosis II", 72), new(24312, "Dosis III", 82), new(24297, "Dyskrasia", 46), new(24315, "Dyskrasia II", 82), new(24304, "Toxikon", 66), new(24316, "Toxikon II", 82)];
        var (b, unresolvedB) = TraitUpgrades.Resolve(
            [new(376, 40, 82, "Upgrades Dosis II to Dosis III, Phlegma II to Phlegma III, Eukrasian Dosis II to Eukrasian Dosis III, Dyskrasia to Dyskrasia II, and Toxikon to Toxikon II.")], sage);
        Assert.Equal([(24306u, 24312u), (24297u, 24315u), (24304u, 24316u)], b.Select(u => (u.FromId, u.ToId)));

        // 一覧にない名前(派生の技)は組にしない。除外もしない。
        Assert.Equal(2, unresolvedB.Count);

        JobAction[] scholar = [new(3584, "Broil", 54), new(7435, "Broil II", 64), new(17870, "Ruin II", 38)];
        var (c, unresolvedC) = TraitUpgrades.Resolve([new(184, 28, 64, "Upgrades Broil to Broil II and increases the potency of Ruin II to 180.")], scholar);
        Assert.Equal((3584u, 7435u), (Assert.Single(c).FromId, c[0].ToId));
        Assert.Empty(unresolvedC);

        // 2文目以降は読まない。改行は CRLF。
        JobAction[] redMage = [new(7505, "Verthunder", 4), new(25855, "Verthunder III", 82), new(7507, "Veraero", 10), new(25856, "Veraero III", 82), new(7525, "Verflare", 68)];
        var (d, _) = TraitUpgrades.Resolve(
            [new(483, 35, 82, "Upgrades Verthunder to Verthunder III and Veraero to Veraero III.\r\nUpon gaining 3 Mana Stacks, Verthunder III is upgraded to Verflare and Veraero III is upgraded to Verholy.")], redMage);
        Assert.Equal([(7505u, 25855u), (7507u, 25856u)], d.Select(u => (u.FromId, u.ToId)));
    }

    /// <summary>条件付きの置換は恒常的な置換として扱わない。</summary>
    [Theory]
    [InlineData("Upgrades Katon and Hyoton to Goka Mekkyaku and Hyosho Ranryu while under the effect of Kassatsu.")]
    [InlineData("Upgrades Summon Bahamut to Summon Phoenix when Demi-Bahamut returns from summoning.")]
    [InlineData("Upgrades Avalanche Axe to Brutal Rage, Mistral Axe to Hawkish Talons, Spinning Axe to Risen Fall, and Gale Axe to Calamity upon accumulating 250 TP.")]
    [InlineData("Upgrades Flood of Shadow executed by your simulacrum to Shadowbringer.")]
    public void ConditionalUpgrades_AreNotPermanent(string text)
    {
        JobAction[] actions =
        [
            new(2267, "Katon", 35), new(16491, "Goka Mekkyaku", 76), new(2263, "Hyoton", 45), new(16492, "Hyosho Ranryu", 76), new(7427, "Summon Bahamut", 70),
            new(25831, "Summon Phoenix", 80), new(1, "Avalanche Axe", 1), new(2, "Brutal Rage", 50), new(16469, "Flood of Shadow", 74), new(25757, "Shadowbringer", 90),
        ];
        var (upgrades, unresolved) = TraitUpgrades.Resolve([new(1, 0, 80, text)], actions);
        Assert.Empty(upgrades);
        Assert.Equal("conditional", Assert.Single(unresolved).Reason);
    }

    /// <summary>名前が1つに決まらないとき、名前に区切りの語を含むとき、「Upgrades」で始まらないときは、何も隠さない。</summary>
    [Fact]
    public void UnknownCases_HideNothing()
    {
        JobAction[] duplicated = [new(163, "Ruin", 1), new(9999, "Ruin", 1), new(3584, "Broil", 54)];
        var (a, ua) = TraitUpgrades.Resolve([new(214, 28, 54, "Upgrades Ruin to Broil.")], duplicated);
        Assert.Empty(a);
        Assert.Single(ua);

        JobAction[] named = [new(1, "Fang and Claw", 56), new(2, "Claw", 1), new(3, "Drakesbane", 64)];
        var (b, ub) = TraitUpgrades.Resolve([new(1, 22, 64, "Upgrades Fang and Claw to Drakesbane.")], named);
        Assert.Empty(b);
        Assert.Equal("ambiguous", Assert.Single(ub).Reason);

        var (c, uc) = TraitUpgrades.Resolve(
            [new(267, 21, 72, "Infuriate grants the effect of Nascent Chaos, upgrading Decimate to Chaotic Cyclone when the Beast Gauge is 50 or greater.")],
            [new(3550, "Decimate", 60), new(16463, "Chaotic Cyclone", 72)]);
        Assert.Empty(c);
        Assert.Empty(uc);
    }
}
