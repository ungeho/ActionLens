// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Ranges;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class ActionRangeTests
{
    private const uint FastBlade = 9;
    private const uint Riposte = 7527; // エンリポスト
    private const uint LongRiposte = 45960; // エンリポスト(マナフィケーション中)

    private static ActionRangeInfo Resolve(
        int? raw, float? value, int? stacks = 0, string? tooltip = null, RangeFailure failure = RangeFailure.None, uint id = FastBlade) =>
        ActionRangeResolver.Resolve(ActionRangeResolver.SelectId(id, id, 0), raw, new(value, failure), stacks, tooltip);

    private static IReadOnlyList<string> Format(ActionRangeInfo range, TooltipDisplayMode mode, ResxLocalizer? loc = null)
    {
        var area = AreaTestData.Resolve(FastBlade);
        return AreaTooltipFormatter.Format(mode, AreaTestData.Info(area), area, range, loc ?? ResxLocalizer.Japanese);
    }

    [Theory]
    [InlineData(-1, 3f, RangeBasis.MainHandWeapon, "射程: 3m")] // ファストブレード
    [InlineData(-1, 25f, RangeBasis.MainHandWeapon, "射程: 25m")] // 遠隔物理
    [InlineData(20, 20f, RangeBasis.SheetValue, "射程: 20m")]
    [InlineData(40, 30f, RangeBasis.GameValue, "射程: 30m")] // ゲームが固定値を返すもの
    public void Resolved_KeepsRawValueAndShowsTheNumber(int raw, float value, RangeBasis basis, string expected)
    {
        var range = Resolve(raw, value, tooltip: $"{value}m");

        Assert.Equal(
            (RangeStatus.Resolved, basis, (int?)raw, (float?)value, RangeTooltipMatch.Matches),
            (range.Status, range.Basis, range.RawRange, range.ResolvedRange, range.TooltipMatch));
        Assert.Contains(expected, Format(range, TooltipDisplayMode.Detailed));
    }

    [Theory]
    [InlineData(20, 8, 10f, "10m", "射程: 10m")]
    [InlineData(25, 1, 23.4375f, "23m", "射程: 23.44m")] // 標準 Tooltip は整数に丸める
    [InlineData(-1, 8, 1.5f, "2m", "射程: 1.5m")]
    public void ReductionStatus_AppliesToPositiveAndWeaponRanges(int raw, int stacks, float value, string tooltip, string expected)
    {
        var range = Resolve(raw, value, stacks, tooltip);

        Assert.Equal(RangeStatus.Resolved, range.Status);
        Assert.NotEqual(RangeBasis.GameValue, range.Basis);
        Assert.Equal(RangeTooltipMatch.Matches, range.TooltipMatch);
        Assert.Contains(expected, Format(range, TooltipDisplayMode.Detailed));
        Assert.Contains(Format(range, TooltipDisplayMode.Developer), l => l.Contains($"水鏡で短縮 {stacks}/16"));
    }

    [Theory]
    [InlineData(0, 0, RangeStatus.Resolved)]
    [InlineData(0, null, RangeStatus.Resolved)]
    [InlineData(-1, 16, RangeStatus.Resolved)] // 水鏡の上限
    [InlineData(20, 16, RangeStatus.Resolved)]
    [InlineData(-1, 0, RangeStatus.AmbiguousZero)] // 主武器が未読込の可能性
    [InlineData(-1, null, RangeStatus.AmbiguousZero)]
    [InlineData(20, 0, RangeStatus.AmbiguousZero)]
    public void Zero_IsNotTreatedAsFailure_AndIsAlwaysKept(int raw, int? stacks, RangeStatus expected)
    {
        var range = Resolve(raw, 0, stacks, "0m");

        Assert.Equal(expected, range.Status);
        Assert.Equal(0f, range.ResolvedRange);
        Assert.Equal(RangeFailure.None, range.Failure);

        // 正常に解決した 0m は、詳細表示では省き、開発者表示には残す。
        var detailed = Format(range, TooltipDisplayMode.Detailed);
        if (expected == RangeStatus.Resolved)
        {
            Assert.DoesNotContain(detailed, l => l.StartsWith("射程"));
            Assert.Contains("射程: 0m", Format(range, TooltipDisplayMode.Developer));
        }
        else
        {
            Assert.Contains("射程: 0m(確定できません)", detailed);
        }
    }

    /// <summary>標準 Tooltip と食い違う 0m と、照合の文字を読めない 0m は、診断として残す。</summary>
    [Theory]
    [InlineData("3m", "射程: 0m(標準Tooltipの表示は3m)")]
    [InlineData("", "射程: 0m")]
    public void Zero_IsShown_WhenTheTooltipCheckFails(string tooltip, string expected) =>
        Assert.Contains(expected, Format(Resolve(0, 0, tooltip: tooltip), TooltipDisplayMode.Detailed));

    /// <summary>照合の対象外(採集・製作など)の 0m は、不一致ではないので省く。</summary>
    [Fact]
    public void Zero_IsOmitted_WhenNotCompared() =>
        Assert.DoesNotContain(Format(Resolve(0, 0, tooltip: null), TooltipDisplayMode.Detailed), l => l.StartsWith("射程"));

    [Theory]
    [InlineData(RangeFailure.NotMainThread)]
    [InlineData(RangeFailure.PlayerNotLoaded)]
    [InlineData(RangeFailure.CallFailed)]
    public void ReadFailure_IsShown_AndRecorded(RangeFailure failure)
    {
        var weapon = Resolve(-1, null, null, "3m", failure);

        Assert.Equal((RangeStatus.Unavailable, failure, RangeBasis.Unknown), (weapon.Status, weapon.Failure, weapon.Basis));
        Assert.Equal((-1, (int?)3, RangeTooltipMatch.NotCompared), (weapon.RawRange, weapon.TooltipRange, weapon.TooltipMatch));
        Assert.Contains("射程: 取得できません(装備中の主武器で決まる)", Format(weapon, TooltipDisplayMode.Detailed));
        Assert.Contains("射程: 取得できません(データ上は20m)", Format(Resolve(20, null, failure: failure), TooltipDisplayMode.Detailed));
    }

    [Theory]
    [InlineData(float.NaN, null)]
    [InlineData(float.PositiveInfinity, null)]
    [InlineData(-1f, -1f)]
    public void InvalidValues_AreRejected_AndSerializable(float value, float? kept)
    {
        var range = Resolve(-1, value);

        Assert.Equal((RangeStatus.Unavailable, RangeFailure.InvalidValue, kept), (range.Status, range.Failure, range.ResolvedRange));
        Assert.NotEmpty(JsonSerializer.Serialize(range, ActionDiagnostics.JsonOptions));
    }

    [Fact]
    public void UnknownIds_AreReported()
    {
        var none = ActionRangeResolver.Resolve(ActionRangeResolver.SelectId(FastBlade, 0, 0), null, default, null, "3m");
        Assert.Equal((RangeFailure.ActionIdUnresolved, RangeIdStatus.Unresolved, 0u), (none.Failure, none.IdStatus, none.ActionId));
        Assert.Contains("射程: 取得できません", Format(none, TooltipDisplayMode.Detailed));

        Assert.Equal(RangeFailure.ActionNotFound, Resolve(null, null).Failure);
    }

    /// <summary>名前が同じでも、ゲームが使うIDで区別すること。</summary>
    [Theory]
    [InlineData(Riposte, 3f)]
    [InlineData(LongRiposte, 25f)]
    public void SameName_IsDistinguishedByTheAgentId(uint agentId, float value)
    {
        Assert.Equal(
            AreaTestData.Dataset[Riposte].GetProperty("nameJa").GetString(), AreaTestData.Dataset[LongRiposte].GetProperty("nameJa").GetString());

        var id = ActionRangeResolver.SelectId(agentId, agentId, 0);
        var range = ActionRangeResolver.Resolve(id, AreaTestData.Raw(id.ActionId).Range, new(value, RangeFailure.None), 0, $"{value}m");

        Assert.Equal((agentId, RangeIdSource.AgentActionId, RangeIdStatus.MatchesDisplayed), (range.ActionId, range.IdSource, range.IdStatus));
        Assert.Equal((RangeStatus.Resolved, RangeTooltipMatch.Matches), (range.Status, range.TooltipMatch));
    }

    /// <summary>名前の照合で別のIDが選ばれていても、射程はゲームが使うIDで計算し、違いを残すこと。</summary>
    [Fact]
    public void NameBasedId_DoesNotDecideTheRange()
    {
        var id = ActionRangeResolver.SelectId(displayedId: Riposte, agentActionId: LongRiposte, agentAdjustedId: 0);
        Assert.Equal((LongRiposte, RangeIdStatus.DiffersFromDisplayed), (id.ActionId, id.Status));

        var range = ActionRangeResolver.Resolve(id, 25, new(25, RangeFailure.None), 0, "25m");
        Assert.Contains("射程の解決: 生の値 25 / 解決値 25 / ID 45960 (ActionId、表示中のIDと異なる)", Format(range, TooltipDisplayMode.Developer));
    }

    /// <summary>はなつ(44890)など: ゲームが AdjustedId を設定したときは、距離をそのIDで計算する。AdjustedId の値は例。</summary>
    [Fact]
    public void AdjustedId_TakesPrecedence_WhenTheGameSetsIt() =>
        Assert.Equal(
            new RangeActionId(47092, RangeIdSource.AgentAdjustedId, RangeIdStatus.DiffersFromDisplayed),
            ActionRangeResolver.SelectId(44890, 44890, 47092));

    [Fact]
    public void TooltipMismatch_KeepsBothValues_AndIsShown()
    {
        var range = Resolve(-1, 25, tooltip: "3m"); // 着替えた直後に、標準 Tooltip が古い場合など

        Assert.Equal((RangeTooltipMatch.Differs, 25f, 3), (range.TooltipMatch, range.ResolvedRange, range.TooltipRange));
        Assert.Contains("射程: 25m(標準Tooltipの表示は3m)", Format(range, TooltipDisplayMode.Detailed));
        Assert.Contains("射程の根拠: 装備中の主武器 / 標準Tooltip: 不一致 [3m]", Format(range, TooltipDisplayMode.Developer));
    }

    [Theory]
    [InlineData("3m", 3)]
    [InlineData("25y", 25)]
    [InlineData("0m", 0)]
    [InlineData("", null)]
    [InlineData("3m 5m", null)]
    [InlineData("1.5m", null)]
    [InlineData("99999999999m", null)]
    [InlineData(null, null)]
    public void TooltipText_IsParsedStrictly(string? text, int? expected) =>
        Assert.Equal(expected, ActionRangeResolver.ParseTooltip(text));

    [Theory]
    [InlineData("", RangeTooltipMatch.TextUnreadable)]
    [InlineData(null, RangeTooltipMatch.NotCompared)]
    public void TooltipWithoutNumber_DoesNotChangeTheResult(string? text, RangeTooltipMatch expected)
    {
        var range = Resolve(-1, 3, tooltip: text);

        Assert.Equal((RangeStatus.Resolved, expected), (range.Status, range.TooltipMatch));
        Assert.Contains("射程: 3m", Format(range, TooltipDisplayMode.Detailed));
    }

    [Fact]
    public void NormalMode_DoesNotShowTheRange() =>
        Assert.DoesNotContain(Format(Resolve(-1, 3), TooltipDisplayMode.Normal), l => l.Contains("射程"));

    [Fact]
    public void English_IsSupported() =>
        Assert.Contains("Range: 3y", Format(Resolve(-1, 3), TooltipDisplayMode.Detailed, ResxLocalizer.English));

    /// <summary>既存の項目を残したまま、range を加えること。</summary>
    [Fact]
    public void Json_AddsRange_AndKeepsExistingProperties()
    {
        var area = AreaTestData.Resolve(FastBlade);
        JsonElement Root(ActionRangeInfo? range) => JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(
            AreaTestData.GameVersion, "0.0.1.0", "ファストブレード", AreaTestData.Info(area), area, range: range))).RootElement;

        var root = Root(Resolve(-1, 3, tooltip: "3m"));
        Assert.Equal(
            ["schemaVersion", "gameVersion", "pluginVersion", "action", "level", "area", "performance", "range", "applicationDelay", "movementTiming", "countdownAim", "defenseOnset"],
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(-1, root.GetProperty("area").GetProperty("raw").GetProperty("range").GetInt32());

        var json = root.GetProperty("range");
        Assert.Equal((FastBlade, -1, 3f), (json.GetProperty("actionId").GetUInt32(), json.GetProperty("rawRange").GetInt32(), json.GetProperty("resolvedRange").GetSingle()));
        Assert.Equal(
            ["agentActionId", "matchesDisplayed", "resolved", "none", "mainHandWeapon", "matches"],
            new[] { "idSource", "idStatus", "status", "failure", "basis", "tooltipMatch" }.Select(n => json.GetProperty(n).GetString()));
        Assert.Equal(JsonValueKind.Null, Root(null).GetProperty("range").ValueKind);
    }

    /// <summary>tools/ActionRangeReport が実際のゲームデータから出力した、全件の結果。</summary>
    [Fact]
    public void Dataset_CoversEveryAction()
    {
        var entries = JsonDocument.Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "action_ranges_2026.11.25.json")))
            .RootElement.GetProperty("actions").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetUInt32());

        Assert.Equal(AreaTestData.Dataset.Keys.Order(), entries.Keys.Order());
        Assert.All(entries, p =>
        {
            var raw = p.Value.GetProperty("rawRange").GetInt32();
            var expected = p.Value.GetProperty("expectedRange").GetInt32();
            Assert.Equal(AreaTestData.Raw(p.Key).Range, raw);
            Assert.True(raw == -1 ? expected is 3 or 25 : expected == raw);
            Assert.Equal(raw == -1 ? "mainHandWeapon" : "sheetValue", p.Value.GetProperty("basis").GetString());
        });

        // ゲーム内で確認した値(2026-12-20): ファストブレード、ヒートスラッグショット、エンリポスト。
        int Expected(uint id) => entries[id].GetProperty("expectedRange").GetInt32();
        Assert.Equal([3, 25, 3, 25], new uint[] { FastBlade, 7412, Riposte, LongRiposte }.Select(Expected));
    }
}
