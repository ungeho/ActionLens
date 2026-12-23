// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class ApplicationDelayTests
{
    private const uint Tomahawk = 46, ShieldLob = 24, Unmend = 3624, LightningShot = 16143, CircleOfScorn = 23, Bulwark = 22;
    private const uint FellCleave = 3549, Assize = 3571, HeartOfCorundum = 25758;

    private static readonly DelayPriority NotImportant = new([], false, true);

    private static readonly ApplicationDelaySet Set = ApplicationDelaySet.LoadEmbedded();

    private static readonly IReadOnlyList<JsonElement> Measured = JsonDocument
        .Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "action_delays_2026.11.25.json")))
        .RootElement.GetProperty("actions").EnumerateArray().ToList();

    private static ApplicationDelayInfo Resolve(uint id, string? version = AreaTestData.GameVersion) => Set.Resolve(AreaTestData.Resolve(id), version);

    private static IReadOnlyList<string> Format(ApplicationDelayInfo info, TooltipDisplayMode mode = TooltipDisplayMode.Normal, bool english = false) =>
        DelayTooltipFormatter.Format(mode, DelayDisplayScope.AllMeasured, info, NotImportant, english ? ResxLocalizer.English : ResxLocalizer.Japanese);

    [Fact]
    public void Embedded_HasOnlyTheCandidates_WithTheMeasuredValues()
    {
        Assert.Empty(Set.Issues);
        var candidates = Measured.Where(a => a.GetProperty("adoption").GetString() == "candidate").ToDictionary(a => a.GetProperty("id").GetUInt32());

        Assert.Equal(171, Set.Actions.Count);
        Assert.Equal(candidates.Keys.Order(), Set.Actions.Select(a => a.ActionId).Order());
        Assert.All(Set.Actions, a =>
        {
            var first = candidates[a.ActionId].GetProperty("firstTarget");
            Assert.Equal(first.GetProperty("medianMs").GetDouble(), a.MedianMs);
            Assert.Equal((first.GetProperty("count").GetInt32(), first.GetProperty("ticks")[0].GetProperty("ticks").GetInt32()), (a.Count, a.Ticks));
            Assert.Equal(AreaTestData.Raw(a.ActionId), a.Raw);
            Assert.Equal(a.NameJa, AreaTestData.Dataset[a.ActionId].GetProperty("nameJa").GetString());
        });
    }

    /// <summary>全アクションで、採用した技だけが1行になり、ほかの技は何も出ない。</summary>
    [Fact]
    public void EveryAction_ShowsAValueOnlyWhenAdopted()
    {
        var adopted = Set.Actions.Select(a => a.ActionId).ToHashSet();
        Assert.All(AreaTestData.Dataset.Keys, id =>
        {
            var info = Resolve(id);
            Assert.Equal(adopted.Contains(id), info.Status == DelayAdoption.Adopted);
            Assert.Equal(adopted.Contains(id) ? 1 : 0, Format(info).Count);
            Assert.Equal(adopted.Contains(id), Format(info, TooltipDisplayMode.Detailed).Count > 0);
            Assert.NotEmpty(Format(info, TooltipDisplayMode.Developer));
        });

        // 記録があって採用しなかった技は、理由が分かる。
        Assert.All(
            Measured.Where(a => !adopted.Contains(a.GetProperty("id").GetUInt32())),
            a => Assert.True(Resolve(a.GetProperty("id").GetUInt32()).Status is not (DelayAdoption.NoRecord or DelayAdoption.Adopted)));
    }

    [Theory]
    [InlineData(Tomahawk, "効果適用遅延: 約0.71秒", "Application delay: about 0.71s")]
    [InlineData(ShieldLob, "効果適用遅延: 約0.89秒", "Application delay: about 0.89s")]
    [InlineData(Unmend, "効果適用遅延: 約0.98秒", "Application delay: about 0.98s")]
    [InlineData(LightningShot, "効果適用遅延: 約0.71秒", "Application delay: about 0.71s")]
    [InlineData(CircleOfScorn, "効果適用遅延: 約1.02秒(対象1体の記録)", "Application delay: about 1.02s (measured on one target)")]
    public void Normal_IsOneShortLine(uint id, string japanese, string english)
    {
        Assert.Equal([japanese], Format(Resolve(id)));
        Assert.Equal([english], Format(Resolve(id), english: true));
    }

    [Theory]
    [InlineData(FellCleave, DelayAdoption.TwoAdjacent, "効果適用遅延: 固定値なし(2つの周期に分かれる)")]
    [InlineData(Assize, DelayAdoption.Varied, "効果適用遅延: 固定値なし(値がばらつく)")]
    [InlineData(36924u, DelayAdoption.HeldForOtherTargets, "効果適用遅延: 固定値なし(対象によって異なる)")]
    [InlineData(43u, DelayAdoption.NotObserved, "効果適用遅延: 固定値なし(適用時刻未取得)")]
    public void NotAdopted_IsShownOnlyToDevelopers(uint id, DelayAdoption status, string developer)
    {
        var info = Resolve(id);

        Assert.Equal(status, info.Status);
        Assert.Null(info.Data);
        Assert.Empty(Format(info));
        Assert.Empty(Format(info, TooltipDisplayMode.Detailed));
        Assert.Equal([developer, "遅延の標準表示: 対象外"], Format(info, TooltipDisplayMode.Developer));
    }

    [Fact]
    public void Detailed_ExplainsWhatIsMeasured()
    {
        var single = Format(Resolve(Tomahawk), TooltipDisplayMode.Detailed);
        Assert.Equal(2, single.Count);
        Assert.Contains("ACTログ上の、ActionEffectとEffectResultのサーバー通知時刻の差", single[1]);
        Assert.Contains("使用要求からActionEffectまでの待ち時間は含まない", single[1]);

        Assert.Contains(Format(Resolve(CircleOfScorn), TooltipDisplayMode.Detailed), l => l.Contains("1体だけに適用された記録"));
        Assert.Contains(Format(Resolve(Bulwark), TooltipDisplayMode.Detailed), l => l.Contains("状態が付くまで"));
    }

    [Fact]
    public void Developer_ShowsTheEvidence()
    {
        var text = string.Join("\n", Format(Resolve(HeartOfCorundum), TooltipDisplayMode.Developer));

        Assert.Contains("15周期: 57件(1周期は約44.4ms)", text);
        Assert.Contains("中央値 666ms(662〜670)・57件", text);
        Assert.Contains("Heritage Found 5", text);
        Assert.Contains("ACT network log", text);
        Assert.Contains("BossModの値と異なる理由", text);
        Assert.DoesNotContain("別のエリア", text);
    }

    /// <summary>ゲームが更新されたら、測り直すまで未検証として示す。</summary>
    [Theory]
    [InlineData("2027.01.20.0000.0000")]
    [InlineData(null)]
    public void OtherGameVersion_IsMarkedAsUnverified(string? version)
    {
        var info = Resolve(Tomahawk, version);

        Assert.Equal(DelayAdoption.Adopted, info.Status);
        Assert.Contains(DelayCondition.GameVersion, info.Unverified);
        Assert.Equal(["効果適用遅延: 約0.71秒(未検証)"], Format(info));
        Assert.Contains(Format(info, TooltipDisplayMode.Detailed), l => l.Contains("2026.11.25.0000.0000 で測定"));
    }

    /// <summary>同じ ID でもアクションのデータが変わっていたら、別の技とみなして表示しない。</summary>
    [Fact]
    public void ChangedAction_IsNotShown()
    {
        var area = AreaTestData.Resolve(Tomahawk);
        var info = Set.Resolve(area with { Raw = area.Raw with { Range = 25 } }, AreaTestData.GameVersion);

        Assert.Equal(DelayAdoption.DataChanged, info.Status);
        Assert.Empty(Format(info));
        Assert.Empty(Format(info, TooltipDisplayMode.Detailed));
    }

    [Fact]
    public void Json_HasTheEvidence_AndTheUnverifiedConditions()
    {
        JsonElement Root(uint id)
        {
            var area = AreaTestData.Resolve(id);
            return JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(
                AreaTestData.GameVersion, "0.0.1.0", "x", AreaTestData.Info(area), area, delay: Resolve(id)))).RootElement.GetProperty("applicationDelay");
        }

        var json = Root(CircleOfScorn);
        Assert.Equal(("adopted", "ActionEffect", "EffectResult"), (json.GetProperty("status").GetString(), json.GetProperty("from").GetString(), json.GetProperty("to").GetString()));
        Assert.Equal((23, 598), (json.GetProperty("distribution")[0].GetProperty("ticks").GetInt32(), json.GetProperty("distribution")[0].GetProperty("count").GetInt32()));
        Assert.True(json.GetProperty("singleTargetOnly").GetBoolean());
        Assert.True(json.GetProperty("versionMatches").GetBoolean());
        Assert.Contains("multipleTargets", json.GetProperty("unverified").EnumerateArray().Select(e => e.GetString()));
        Assert.NotEmpty(json.GetProperty("source").GetString()!);

        var held = Root(FellCleave);
        Assert.Equal("twoAdjacent", held.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, held.GetProperty("medianMs").ValueKind);
    }

    [Fact]
    public void Parse_RejectsBrokenData()
    {
        Assert.NotEmpty(ApplicationDelaySet.Parse("{").Issues);
        Assert.NotEmpty(ApplicationDelaySet.Parse("""{"schemaVersion":9,"gameVersion":"x","periodMs":44.4,"source":"x","actions":[],"notAdopted":[]}""").Issues);

        var good = Set.Actions.Single(a => a.ActionId == Tomahawk);
        Assert.Empty(Parse(good).Issues);
        foreach (var bad in new[]
            {
                good with { Count = 9 }, good with { Ticks = 17 }, good with { MaxMs = 800 }, good with { ActionId = 47 }, good with { Raw = good.Raw with { IsPvP = true } },
            })
        {
            var parsed = Parse(bad);
            Assert.Single(parsed.Issues);
            Assert.Empty(parsed.Actions);
        }

        Assert.Empty(Parse(good, good).Actions);

        static ApplicationDelaySet Parse(params ApplicationDelayData[] actions) => ApplicationDelaySet.Parse(JsonSerializer.Serialize(
            new ApplicationDelayFile { SchemaVersion = 1, GameVersion = "x", PeriodMs = 44.4, Source = "x", Actions = actions, NotAdopted = [] }, ActionDiagnostics.JsonOptions));
    }

    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void RequiredKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(
            DelayTooltipFormatter.RequiredKeys.Concat(["Config.DelayDisplay", "Config.DelayDisplayHelp"])
                .Concat(Enum.GetNames<DelayDisplayScope>().SelectMany(n => new[] { $"Config.DelayDisplay.{n}", $"Config.DelayDisplay.{n}Help" })),
            key => Assert.NotEmpty(loc.Get(key)));
    }
}
