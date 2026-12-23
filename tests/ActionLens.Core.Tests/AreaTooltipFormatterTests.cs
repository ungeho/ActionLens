// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class AreaTooltipFormatterTests
{
    private static IReadOnlyList<string> Format(uint id, TooltipDisplayMode mode, ResxLocalizer loc, int level = 100, bool synced = false)
    {
        var area = AreaTestData.Resolve(id, level);
        return AreaTooltipFormatter.Format(mode, AreaTestData.Info(area, level, synced), area, AreaTestData.Range(area), loc);
    }

    [Theory]
    [InlineData(25860, "範囲: 自己中心円形・半径8m")] // ホーリガ
    [InlineData(16535, "範囲: 対象中心円形・半径5m")] // ハート・オブ・ミゼリ
    [InlineData(25859, "範囲: 単体(対象)")] // グレアガ
    [InlineData(86, "範囲: 対象方向への長方形・長さ10m・全幅4m(未検証)")] // ドゥームスパイク
    [InlineData(7418, "範囲: 自分の正面への扇形・半径12m(未検証)")] // フレイムスロアー
    [InlineData(16014, "範囲: 自己中心円形(未検証)・半径8m(未検証)")] // インプロビゼーション
    [InlineData(106, "範囲: 対象方向への扇形・半径12m")] // クイックノック
    [InlineData(3569, "範囲: 地面指定位置中心円形・半径15m")] // アサイラム
    [InlineData(25862, "範囲: ペット・設置物基準の円形・半径20m")] // リタージー・オブ・ベル
    [InlineData(11420, "範囲: 自己中心ドーナツ形・内側半径8m・外側半径20m")] // 雷電の咆哮
    [InlineData(2262, "範囲: 移動のみ(範囲効果なし)")] // 縮地
    public void Normal_Japanese(uint id, string expected) =>
        Assert.Equal([expected], Format(id, TooltipDisplayMode.Normal, ResxLocalizer.Japanese));

    [Theory]
    [InlineData(25860, "Area: Circle centered on self, radius 8y")]
    [InlineData(86, "Area: Rectangle from self toward target, length 10y, full width 4y (unverified)")]
    [InlineData(25859, "Area: Single target")]
    public void Normal_English(uint id, string expected) =>
        Assert.Equal([expected], Format(id, TooltipDisplayMode.Normal, ResxLocalizer.English));

    /// <summary>全戦闘ジョブで、通常表示に出る未検証の値に必ず印が付き、それ以外には付かないこと。</summary>
    [Fact]
    public void Normal_MarksExactlyTheUnverifiedValues() =>
        Assert.All(AreaTestData.Dataset.Keys, id =>
        {
            var primary = AreaTestData.Resolve(id).Primary;
            var head = primary.UnverifiedFields.Any(f => f is AreaField.Shape or AreaField.Origin) ? 1 : 0;
            var dimensions = primary.UnverifiedFields.Count(f => primary.GetDimension(f) != null);

            var line = Format(id, TooltipDisplayMode.Normal, ResxLocalizer.Japanese)[0];

            Assert.Equal(head + dimensions, line.Split("(未検証)").Length - 1);
        });

    [Fact]
    public void Normal_MentionsAdditionalArea_WithoutDetails() =>
        Assert.Equal(
            ["範囲: 自己中心円形・半径5m", "ほかにも範囲効果あり"],
            Format(16015, TooltipDisplayMode.Normal, ResxLocalizer.Japanese));

    [Fact]
    public void Detailed_ShowsRangeUnknownAndUnverified() =>
        Assert.Equal(
            ["範囲: 対象方向への扇形・半径12m", "射程: 12m", "不明: 扇の開き角"],
            Format(106, TooltipDisplayMode.Detailed, ResxLocalizer.Japanese));

    [Fact]
    public void Detailed_ShowsAdditionalArea_AndResolvedRange()
    {
        Assert.Contains("追加の範囲: 特定の味方中心円形・半径5m", Format(16015, TooltipDisplayMode.Detailed, ResxLocalizer.Japanese));
        Assert.Contains("射程: 3m", Format(2890, TooltipDisplayMode.Detailed, ResxLocalizer.Japanese));
        Assert.Contains("未検証: 全幅", Format(86, TooltipDisplayMode.Detailed, ResxLocalizer.Japanese));
    }

    [Fact]
    public void UnknownShape_IsShownAsUnknown()
    {
        var area = new AreaResolver(CorrectionSet.Empty).Resolve(AreaTestData.Raw(7418), 100);

        var lines = AreaTooltipFormatter.Format(TooltipDisplayMode.Detailed, AreaTestData.Info(area), area, AreaTestData.Range(area), ResxLocalizer.Japanese);

        Assert.Equal(["範囲: 形状不明", "不明: 形状、発生位置"], lines);
    }

    [Theory]
    [InlineData(25860)]
    [InlineData(7418)]
    public void Developer_KeepsAllB1Lines(uint id)
    {
        var area = AreaTestData.Resolve(id);
        var info = AreaTestData.Info(area);

        var lines = AreaTooltipFormatter.Format(TooltipDisplayMode.Developer, info, area, AreaTestData.Range(area), ResxLocalizer.Japanese);

        Assert.Subset(lines.ToHashSet(), TooltipInfoFormatter.FormatBody(info, ResxLocalizer.Japanese).ToHashSet());
        Assert.Contains(lines, l => l.Contains("変化後ID: 0")); // 0 を別の意味に変換しない
        Assert.Contains(lines, l => l.StartsWith("情報源: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Developer_ShowsCorrectionAndOriginalClassification()
    {
        var lines = Format(25862, TooltipDisplayMode.Developer, ResxLocalizer.Japanese);

        Assert.Contains("補正: 適用", lines);
        Assert.Contains("補正前: 地面指定位置中心特殊な範囲", lines);
    }

    [Fact]
    public void LevelSync_ChangesAreaAndLevel()
    {
        var low = Format(25806, TooltipDisplayMode.Developer, ResxLocalizer.Japanese, 49, true); // サモン・タイタン
        var high = Format(25806, TooltipDisplayMode.Developer, ResxLocalizer.Japanese);

        Assert.Equal("範囲: 単体(対象)", low[0]);
        Assert.Contains("有効レベル: 49 (シンク中)", low);
        Assert.Equal("範囲: ペット・設置物基準の円形・半径5m", high[0]);
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.ja.resx")]
    public void RequiredKeys_ArePresent(string fileName)
    {
        var loc = new ResxLocalizer(fileName);
        string[] config = ["Config.DisplayMode", .. Enum.GetNames<TooltipDisplayMode>().SelectMany(m => new[] { $"Config.DisplayMode.{m}", $"Config.DisplayMode.{m}Help" })];

        Assert.All(AreaTooltipFormatter.RequiredKeys.Concat(config), key => Assert.NotEmpty(loc.Get(key)));
    }

    /// <summary>B-1 の追記処理が、モード切り替えと OFF でも二重追記せず元の文に戻ること。</summary>
    [Fact]
    public void SwitchingModes_NeverAccumulates_AndRestoresOriginal()
    {
        var original = Encoding.UTF8.GetBytes("自身の周囲の敵に無属性範囲魔法攻撃。");
        var patcher = new DescriptionPatcher();
        var current = original;
        foreach (var mode in new[] { TooltipDisplayMode.Normal, TooltipDisplayMode.Developer, TooltipDisplayMode.Detailed, TooltipDisplayMode.Normal })
        {
            var block = Encoding.UTF8.GetBytes("\n\n" + string.Join("\n", Format(25860, mode, ResxLocalizer.Japanese)));
            current = patcher.Apply(current, block) ?? current;
            Assert.Equal([.. original, .. block], current);
        }

        Assert.Equal(original, patcher.Apply(current, null));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void Visibility_ExcludesPvp(bool pvpAction, bool inPvp, bool expected) =>
        Assert.Equal(expected, TooltipVisibility.ShouldShow(pvpAction, inPvp));

    [Theory]
    [InlineData(0, false)]
    [InlineData(7, false)]
    [InlineData(8, true)]
    [InlineData(18, true)]
    [InlineData(19, false)]
    [InlineData(uint.MaxValue, false)]
    public void Visibility_DetectsCraftersAndGatherers(uint job, bool expected) =>
        Assert.Equal(expected, TooltipVisibility.IsCrafterOrGatherer(job));

    [Fact]
    public void Diagnostics_ContainRawResultCorrectionsAndUnknowns()
    {
        var area = AreaTestData.Resolve(7418);

        var json = ActionDiagnostics.ToJson(ActionDiagnostics.Create(AreaTestData.GameVersion, "0.0.1.0", "フレイムスロアー", AreaTestData.Info(area, 70, true), area));
        var root = System.Text.Json.JsonDocument.Parse(json).RootElement;

        Assert.Equal(AreaTestData.GameVersion, root.GetProperty("gameVersion").GetString());
        Assert.Equal(7418u, root.GetProperty("action").GetProperty("id").GetUInt32());
        Assert.Equal(0u, root.GetProperty("action").GetProperty("agentAdjustedId").GetUInt32());
        Assert.Equal(70, root.GetProperty("level").GetProperty("effective").GetInt32());
        var result = root.GetProperty("area");
        Assert.Equal(1, result.GetProperty("raw").GetProperty("castType").GetInt32());
        Assert.Equal("unknown", result.GetProperty("dataOnly").GetProperty("shape").GetString());
        Assert.Equal("cone", result.GetProperty("effects")[0].GetProperty("shape").GetString());
        Assert.Equal("coneAngle", result.GetProperty("effects")[0].GetProperty("missing")[0].GetString());
        Assert.NotEqual(0, result.GetProperty("corrections").GetArrayLength());
        Assert.Contains("フレイムスロアー", json);
    }
}
