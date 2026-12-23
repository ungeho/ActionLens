// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Xml.Linq;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>プラグインの翻訳リソース(resx)の網羅性を確認する。</summary>
public class LocalizationResourceTests
{
    private static string ResourceDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ActionLens.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir.FullName, "src", "ActionLens", "Resources");
    }

    private static Dictionary<string, string> Load(string fileName) =>
        XDocument.Load(Path.Combine(ResourceDirectory(), fileName))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? string.Empty);

    [Fact]
    public void EnglishAndJapanese_HaveTheSameKeys()
    {
        var en = Load("Strings.resx");
        var ja = Load("Strings.ja.resx");

        Assert.Equal(en.Keys.Order(), ja.Keys.Order());
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.ja.resx")]
    public void AllValues_AreNotEmpty(string fileName)
    {
        Assert.All(Load(fileName), kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), kv.Key));
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.ja.resx")]
    public void TooltipKeys_ArePresent(string fileName)
    {
        var keys = Load(fileName).Keys.ToHashSet();

        Assert.All(TooltipInfoFormatter.RequiredKeys.Concat(HealTooltipFormatter.RequiredKeys).Concat(ActionLens.Core.Settings.SettingsTransfer.RequiredKeys).Concat(ActionLens.Core.Figures.LegendFigures.RequiredKeys).Concat(ActionLens.Core.Profiles.SimulationText.ResourceKeys), key => Assert.Contains(key, keys));
    }
}
