// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Figures;
using ActionLens.Core.Settings;

namespace ActionLens.Core.Tests;

/// <summary>設定画面の説明文の構造、文字色のコントラスト、凡例の見本。描画そのものはゲーム内でしか確かめられない。</summary>
public sealed class SettingsWindowTextTests
{
    /// <summary>小見出しと箇条書きに分けた説明文。1つのまとまりが長くなりすぎないようにする。</summary>
    private static readonly string[] Structured =
    [
        "Config.ShowHpEstimateHelp", "Config.ShowSpeedAdjustedHelp", "Config.ShowAreaFigureHelp", "Config.DelayDisplayHelp", "Config.DelayDisplay.ImportantHelp",
        "Config.ShowCountdownAimHelp", "Config.ShowMovementTimingHelp", "Config.AlignTooltipRowsHelp", "Config.InfoBlocksDetails",
        "Config.Manage.ClipboardDetails", "Glossary.Intro", "Config.AreaFigureLegend",
    ];

    [Fact]
    public void Parse_SplitsHeadingsBulletsAndParagraphs()
    {
        var blocks = HelpText.Parse("段落です。\n\n## 見出し\n- **回復力**: 威力\n- 項目\r\n");
        Assert.Equal(
            [
                new HelpBlock(HelpBlockKind.Paragraph, "段落です。"),
                new HelpBlock(HelpBlockKind.Heading, "見出し"),
                new HelpBlock(HelpBlockKind.Bullet, "威力", "回復力"),
                new HelpBlock(HelpBlockKind.Bullet, "項目"),
            ],
            blocks);
        Assert.Equal("段落です。\n見出し\n回復力: 威力\n項目", HelpText.Plain("段落です。\n\n## 見出し\n- **回復力**: 威力\n- 項目"));
        Assert.Empty(HelpText.Parse(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongExplanations_AreSplitIntoShortBlocks(bool english)
    {
        var loc = english ? ResxLocalizer.English : ResxLocalizer.Japanese;
        foreach (var key in Structured)
        {
            var blocks = HelpText.Parse(loc.Get(key));
            Assert.True(blocks.Count >= 2, key);
            Assert.Contains(blocks, b => b.Kind == HelpBlockKind.Bullet);
            Assert.All(blocks, b => Assert.True(b.Text.Length <= (english ? 260 : 130), $"{key}: {b.Text}"));
        }
    }

    /// <summary>推定回復量・バリア量の説明は、数値の意味、変動する条件、計算に含まれないもの、未検証の条件、利用方法に分ける。</summary>
    [Fact]
    public void HealingExplanation_HasTheRequestedSections()
    {
        var ja = HelpText.Parse(ResxLocalizer.Japanese.Get("Config.ShowHpEstimateHelp"));
        Assert.Equal(
            ["数値の意味", "変動する条件", "計算に含まれないもの", "能力値の扱い", "未検証の条件", "利用方法"],
            ja.Where(b => b.Kind == HelpBlockKind.Heading).Select(b => b.Text));
        Assert.Equal(["回復力", "回復量", "推定幅"], ja.Where(b => b.Label.Length > 0).Select(b => b.Label));

        var plain = HelpText.Plain(ResxLocalizer.Japanese.Get("Config.ShowHpEstimateHelp"));
        foreach (var kept in new[] { "最小値と最大値の半分の差", "満タンを超える分も含む", "暫定値", "レベルシンク・アイテムレベルシンク", "パーティボーナス",
            "ソロとパーティでは条件が違います", "補正を重ねません", "シンクの上限", "未確認", "スキル間の回復量の比較", "回復力の表示は残ります" })
        {
            Assert.Contains(kept, plain);
        }

        var en = HelpText.Parse(ResxLocalizer.English.Get("Config.ShowHpEstimateHelp"));
        Assert.Equal(6, en.Count(b => b.Kind == HelpBlockKind.Heading));
        Assert.Equal(3, en.Count(b => b.Label.Length > 0));
    }

    /// <summary>以前の凡例の文章は、箇条書きにしても内容を変えずに残す。</summary>
    [Fact]
    public void OldLegendText_IsKeptAsBullets()
    {
        var blocks = HelpText.Parse(ResxLocalizer.Japanese.Get("Config.AreaFigureLegend"));
        Assert.All(blocks, b => Assert.Equal(HelpBlockKind.Bullet, b.Kind));
        Assert.Contains(blocks, b => b.Text.StartsWith("緑の丸は自分", StringComparison.Ordinal));
        Assert.Contains(blocks, b => b.Text.StartsWith("しずく: MPの回復", StringComparison.Ordinal));
    }

    /// <summary>凡例は記号が示す効果を簡潔に書き、効果に含まれないもの(「ダメージは減らない」など)を列挙しない。文章版も同じ。</summary>
    [Fact]
    public void Legend_DescribesWhatASymbolShows_NotWhatItDoesNot()
    {
        var keys = LegendFigures.Groups.SelectMany(g => g.Entries).Select(e => e.HelpKey).Append("Config.AreaFigureLegend").ToList();
        foreach (var key in keys)
        {
            Assert.DoesNotContain("ダメージは減", ResxLocalizer.Japanese.Get(key));
            Assert.DoesNotContain("reduce damage", ResxLocalizer.English.Get(key));
            Assert.DoesNotContain("not reduced", ResxLocalizer.English.Get(key));
        }

        Assert.Equal("吹き飛ばし・引き寄せの無効", ResxLocalizer.Japanese.Get("Config.Legend.KnockbackHelp"));
        Assert.Equal("行動妨害の無効", ResxLocalizer.Japanese.Get("Config.Legend.StatusImmunityHelp"));
        Assert.Equal("詠唱中断の防止", ResxLocalizer.Japanese.Get("Config.Legend.CastProtectionHelp"));
        Assert.Equal("Casting cannot be interrupted", ResxLocalizer.English.Get("Config.Legend.CastProtectionHelp"));
    }

    [Theory]
    [InlineData(1f, 1f, 1f, 0.06f, 0.06f, 0.06f)]
    [InlineData(0.9f, 0.9f, 0.9f, 0.13f, 0.13f, 0.15f)]
    [InlineData(0f, 0f, 0f, 1f, 1f, 1f)]
    [InlineData(0.9f, 0.85f, 0.7f, 0.1f, 0.08f, 0.05f)]
    public void HelpColor_IsReadable_AndDistinctFromDisabledItems(float tr, float tg, float tb, float br, float bg, float bb)
    {
        var text = new Vector4(tr, tg, tb, 1);
        var background = new Vector4(br, bg, bb, 1);
        var help = ReadableColors.Help(text, background);
        Assert.True(ReadableColors.Contrast(help, background) >= ReadableColors.HelpContrast);
        Assert.True(ReadableColors.Contrast(help, background) <= ReadableColors.Contrast(text, background) + 0.001f);

        // 無効な項目(本文の色を不透明度 0.4 で重ねた色)は、補足説明よりはっきり薄い。
        var disabled = ReadableColors.Over(text with { W = 0.4f }, background);
        Assert.True(ReadableColors.Contrast(disabled, background) < ReadableColors.Contrast(help, background) * 0.6f);
    }

    /// <summary>コマンド名にマウスを合わせたときの色は、暗いテーマでも明るいテーマでも読める。</summary>
    [Theory]
    [InlineData(0.06f)]
    [InlineData(0.2f)]
    [InlineData(0.94f)]
    public void LinkColor_IsReadable(float background)
    {
        Vector4 back = new(background, background, background, 1);
        Assert.True(ReadableColors.Contrast(ReadableColors.Link(back), back) >= 4.5f);
    }

    [Fact]
    public void HelpColor_FallsBackToTheTextColor_WhenTheThemeIsLowContrast()
    {
        var text = new Vector4(0.55f, 0.55f, 0.55f, 1);
        var background = new Vector4(0.3f, 0.3f, 0.3f, 1);
        Assert.Equal(text, ReadableColors.Help(text, background));
    }

    /// <summary>凡例の見本は Tooltip と同じ部品から作る。名称と説明があり、図形の座標は枠の中に収まる。</summary>
    [Fact]
    public void Legend_ListsEverySymbolWithAFigure()
    {
        var entries = LegendFigures.Groups.SelectMany(g => g.Entries).ToList();
        Assert.Equal(entries.Count, entries.Select(e => e.Name).Distinct().Count());
        Assert.Equal(["Outline", "Position", "Healing", "Movement", "Defense", "Glyph"], LegendFigures.Groups.Select(g => g.Name));

        // 位置の印は、すべての種類を載せる。
        var markers = entries.SelectMany(e => e.Figure.Elements).OfType<FigureMarker>().Select(m => m.Kind).ToHashSet();
        Assert.Equal(Enum.GetValues<MarkerKind>().ToHashSet(), markers);
        Assert.Contains(entries, e => e.Figure.Elements.OfType<FigureStroke>().Any(s => s.Kind == StrokeKind.Outline && s.Dashed));
        Assert.Contains(entries, e => e.Figure.Elements.OfType<FigureStroke>().Any(s => s.Kind == StrokeKind.Trigger));
        Assert.Contains(entries, e => e.Figure.Elements.OfType<FigureStroke>().Any(s => s.Kind == StrokeKind.Cancel));

        foreach (var entry in entries)
        {
            Assert.NotEmpty(entry.Figure.Elements);
            var points = entry.Figure.Elements.SelectMany(e => e switch
            {
                FigureFill f => f.Points,
                FigureSolid s => s.Points,
                FigureBand b => b.Points,
                FigureStroke s => s.Points,
                FigureMarker m => [m.Position],
                _ => [],
            });
            Assert.All(points, p => Assert.True(p.X is >= 0 and <= AreaFigure.Extent && p.Y is >= 0 and <= AreaFigure.Extent, $"{entry.Name}: {p}"));
            foreach (var loc in new[] { ResxLocalizer.Japanese, ResxLocalizer.English })
            {
                Assert.NotEmpty(loc.Get(entry.LabelKey));
                Assert.NotEmpty(loc.Get(entry.HelpKey));
            }
        }
    }
}
