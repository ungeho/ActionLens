// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>カウントダウン0秒に着弾させる目安の、値、表示、設定、診断JSON。</summary>
public class CountdownAimTests
{
    private const uint ShieldLob = 24, Tomahawk = 46, Unmend = 3624, LightningShot = 16143;

    private static readonly CountdownAimSet Set = CountdownAimSet.LoadEmbedded();
    private static readonly ApplicationDelaySet Delays = ApplicationDelaySet.LoadEmbedded();

    private static CountdownAimInfo? Resolve(uint id, string version = AreaTestData.GameVersion) =>
        Set.Resolve(id, Delays.Resolve(AreaTestData.Resolve(id), version), version);

    private static IReadOnlyList<string> Format(
        uint id, TooltipDisplayMode mode = TooltipDisplayMode.Normal, bool show = true, DelayDisplayScope scope = DelayDisplayScope.Important,
        bool english = false, string version = AreaTestData.GameVersion) =>
        CountdownAimTooltipFormatter.Format(mode, show, scope, Resolve(id, version), english ? ResxLocalizer.English : ResxLocalizer.Japanese);

    [Theory]
    [InlineData(Tomahawk, "0.8")]
    [InlineData(LightningShot, "0.8")]
    [InlineData(ShieldLob, "0.9")]
    [InlineData(Unmend, "1.0")]
    public void Normal_ShowsOnlyTheAim(uint id, string aim)
    {
        Assert.Equal([$"0秒着弾の目安: 残り約{aim}秒"], Format(id));
        Assert.Equal([$"To land at 0: use at about {aim}s left"], Format(id, english: true));
        Assert.Equal(Format(id), Format(id, scope: DelayDisplayScope.AllMeasured));
    }

    /// <summary>測定した4種類だけ。効果適用遅延の値がある、ほかの167種類には出さない。</summary>
    [Fact]
    public void OnlyTheFourTankRangedActions()
    {
        Assert.Empty(Set.Issues);
        Assert.Equal([ShieldLob, Tomahawk, Unmend, LightningShot], Set.Entries.Select(e => e.ActionId).Order());
        Assert.All(Delays.Actions, a => Assert.Equal(Set.Entries.Any(e => e.ActionId == a.ActionId), Resolve(a.ActionId) != null));
        Assert.Empty(CountdownAimTooltipFormatter.Format(TooltipDisplayMode.Developer, true, DelayDisplayScope.AllMeasured, null, ResxLocalizer.Japanese));
        Assert.All(Set.Entries, e =>
        {
            var delay = Delays.Actions.Single(a => a.ActionId == e.ActionId);
            Assert.Equal((delay.NameJa, delay.NameEn), (e.NameJa, e.NameEn));
        });
    }

    [Theory]
    [InlineData(TooltipDisplayMode.Normal)]
    [InlineData(TooltipDisplayMode.Detailed)]
    [InlineData(TooltipDisplayMode.Developer)]
    public void Hidden_ByEitherSetting(TooltipDisplayMode mode)
    {
        Assert.Empty(Format(Tomahawk, mode, show: false));
        Assert.Empty(Format(Tomahawk, mode, scope: DelayDisplayScope.Hidden));
        Assert.NotEmpty(Format(Tomahawk, mode));
    }

    /// <summary>
    /// トマホークには実測だけ(これまでどおり1行)、ほかの技には、実測と推定を
    /// 「使用から効果適用まで」の見出しの下に、値の位置をそろえて示す。
    /// </summary>
    [Theory]
    [InlineData(Tomahawk, "0.74〜0.83秒・29件", null)]
    [InlineData(LightningShot, "0.77〜0.78秒・2件", "0.74〜0.83秒")]
    [InlineData(ShieldLob, "0.93〜0.94秒・2件", "0.92〜1.01秒")]
    [InlineData(Unmend, "1.02〜1.03秒・2件", "1.01〜1.10秒")]
    public void Detailed_SeparatesMeasuredAndEstimated(uint id, string measured, string? estimated)
    {
        var lines = TooltipRow.ToPlain(Format(id, TooltipDisplayMode.Detailed));
        if (estimated == null)
        {
            Assert.Contains($"使用から効果適用まで(この技の実測): {measured}", lines);
            Assert.DoesNotContain(lines, l => l.Contains("推定"));
            return;
        }

        Assert.Equal(
            [
                "使用から効果適用まで",
                $" ・この技の実測: {measured}",
                $" ・推定: {estimated}(トマホークの実測のばらつきを当てはめた範囲。この技の実測ではない)",
            ],
            lines.Skip(1).Take(3));
    }

    [Fact]
    public void Detailed_ExplainsTheLimits()
    {
        var lines = Format(Tomahawk, TooltipDisplayMode.Detailed);
        Assert.All(
            ["ACTログ上のActionEffectの時刻から", "早い着弾と遅い着弾のどちらも", "通信環境によって変わる", "最大で約0.6秒遅れる", "切り替わる瞬間との対応は未検証"],
            text => Assert.Single(lines, l => l.Contains(text)));
        Assert.Equal(7, lines.Count);
        Assert.Equal(lines, Format(Tomahawk, TooltipDisplayMode.Developer).Take(7));
        Assert.Equal(7, Format(Tomahawk, TooltipDisplayMode.Detailed, english: true).Count);
    }

    /// <summary>早い着弾を避けるための値は、Tooltip のどこにも出さない。</summary>
    [Theory]
    [InlineData(Tomahawk, "約0.7秒")]
    [InlineData(LightningShot, "約0.7秒")]
    [InlineData(ShieldLob, "約0.8秒")]
    [InlineData(Unmend, "約0.9秒")]
    public void LaterAim_IsNotShown(uint id, string later) =>
        Assert.DoesNotContain(later, string.Join('\n', Format(id, TooltipDisplayMode.Developer)), StringComparison.Ordinal);

    [Fact]
    public void AnotherVersion_IsMarkedUnverified()
    {
        Assert.Equal(["0秒着弾の目安: 残り約0.8秒(未検証)"], Format(Tomahawk, version: "2027.01.01.0000.0000"));
        Assert.Contains(Format(Tomahawk, TooltipDisplayMode.Detailed, version: "2027.01.01.0000.0000"), l => l.StartsWith("目安は 2026.11.25.0000.0000 で測定"));
    }

    /// <summary>効果適用遅延の値が使えなくなった技では、目安も出さない。診断JSONには残す。</summary>
    [Fact]
    public void ChangedAction_IsNotShown()
    {
        var delay = Delays.Resolve(AreaTestData.Resolve(Tomahawk), AreaTestData.GameVersion) with { Status = DelayAdoption.DataChanged };
        var info = Set.Resolve(Tomahawk, delay, AreaTestData.GameVersion)!;
        Assert.False(info.IsUsable);
        Assert.Empty(CountdownAimTooltipFormatter.Format(TooltipDisplayMode.Developer, true, DelayDisplayScope.AllMeasured, info, ResxLocalizer.Japanese));
    }

    /// <summary>推定でずらした量は、採用した効果適用遅延の差と、サーバーの1周期以内で合う。実測は推定の範囲に入る。</summary>
    [Fact]
    public void Estimates_AgreeWithTheDelaysAndMeasurements()
    {
        double Delay(uint id) => Delays.Actions.Single(a => a.ActionId == id).MedianMs;
        Assert.All(Set.Entries.Where(e => e.Estimated != null), e =>
        {
            Assert.InRange(e.Estimated!.ShiftMs - (Delay(e.ActionId) - Delay(Tomahawk)), -DelayTicks.PeriodMs, DelayTicks.PeriodMs);
            Assert.True(e.Estimated.MinMs <= e.Measured.MinMs && e.Measured.MaxMs <= e.Estimated.MaxMs);
        });
        Assert.Null(Set.Entries.Single(e => e.ActionId == Tomahawk).Estimated);
        Assert.All(Set.Entries, e => Assert.InRange((e.AimSeconds * 1000) - e.Measured.MedianMs, -50, 50));
    }

    [Fact]
    public void Json_HasTheValueAndTheEvidence()
    {
        var aim = Json(Unmend).GetProperty("countdownAim");
        Assert.Equal(1.0, aim.GetProperty("aimSeconds").GetDouble());
        Assert.Equal(("Request", "EffectResult"), (aim.GetProperty("from").GetString(), aim.GetProperty("to").GetString()));
        Assert.Equal(2, aim.GetProperty("measured").GetProperty("count").GetInt32());
        Assert.Equal((46u, 268d), (aim.GetProperty("estimated").GetProperty("basisActionId").GetUInt32(), aim.GetProperty("estimated").GetProperty("shiftMs").GetDouble()));
        Assert.Contains("fewSamples", aim.GetProperty("unverified").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(JsonValueKind.Null, Json(Tomahawk).GetProperty("countdownAim").GetProperty("estimated").ValueKind);
        Assert.Equal(JsonValueKind.Null, Json(23).GetProperty("countdownAim").ValueKind);

        static JsonElement Json(uint id)
        {
            var area = AreaTestData.Resolve(id);
            return JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(
                AreaTestData.GameVersion, "0.0.1.0", "x", AreaTestData.Info(area), area, countdownAim: Resolve(id)))).RootElement;
        }
    }

    [Fact]
    public void Parse_RejectsBrokenData()
    {
        var tomahawk = Set.Entries.Single(e => e.ActionId == Tomahawk);
        var unmend = Set.Entries.Single(e => e.ActionId == Unmend);
        Assert.Empty(Parse(tomahawk, unmend).Issues);
        Assert.NotEmpty(CountdownAimSet.Parse("{").Issues);
        Assert.NotEmpty(CountdownAimSet.Parse("""{"schemaVersion":9,"gameVersion":"x","source":"x","maxQueuedInputMs":1,"actions":[]}""").Issues);
        Assert.Empty(Parse(tomahawk, tomahawk).Entries);
        Assert.Single(Parse(unmend).Issues); // 推定の元の技がない
        Assert.Single(Parse(tomahawk, unmend with { Estimated = unmend.Estimated! with { ShiftMs = 100 } }).Issues);
        Assert.Single(Parse(tomahawk with { AimSeconds = 2 }).Issues);
        Assert.Single(Parse(tomahawk with { Measured = tomahawk.Measured with { Count = 0 } }).Issues);

        static CountdownAimSet Parse(params CountdownAimEntry[] entries) => CountdownAimSet.Parse(JsonSerializer.Serialize(
            new CountdownAimFile { SchemaVersion = 1, GameVersion = "x", Source = "x", MaxQueuedInputMs = 596, Actions = entries }, ActionDiagnostics.JsonOptions));
    }

    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void RequiredKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(CountdownAimTooltipFormatter.RequiredKeys.Concat(["Config.ShowCountdownAim", "Config.ShowCountdownAimHelp"]), key => Assert.NotEmpty(loc.Get(key)));
    }
}
