// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class MovementTimingTests
{
    private const uint Onslaught = 7386, Intervene = 16461, PrimalRend = 25753, Shadowstride = 36926, Trajectory = 36934;

    private const uint DragonfireDive = 96, Gyoten = 7492, Stardiver = 16480, Thunderclap = 25762, ForkedRaiju = 25777, Slither = 34646, WingedGlide = 36951;

    private const uint ElusiveJump = 94, Yaten = 7493, Shukuchi = 2262, Ingress = 24401, Egress = 24402, Regress = 24403, HighJump = 16478;

    private const uint CorpsACorps = 7506, Displacement = 7515, Icarus = 24295, RepellingShot = 112, EnAvant = 16010, Smudge = 34684, AetherialShift = 37008, BetweenTheLines = 7419, CrimsonCyclone = 25835;

    private static readonly uint[] OtherApproach = [CorpsACorps, Icarus, CrimsonCyclone];

    private static readonly uint[] Tank = [Onslaught, Intervene, PrimalRend, Shadowstride, Trajectory];

    private static readonly uint[] MeleeApproach = [DragonfireDive, Gyoten, Stardiver, Thunderclap, ForkedRaiju, Slither, WingedGlide];

    private static readonly MovementTimingSet Set = MovementTimingSet.LoadEmbedded();

    private static MovementTimingInfo? Resolve(uint id, string? version = AreaTestData.GameVersion) => Set.Resolve(AreaTestData.Raw(id), version);

    private static IReadOnlyList<string> Format(MovementTimingInfo? info, TooltipDisplayMode mode = TooltipDisplayMode.Normal, bool english = false) =>
        MovementTooltipFormatter.Format(mode, info, english ? ResxLocalizer.English : ResxLocalizer.Japanese);

    [Fact]
    public void Embedded_HasOnlyTheMeasuredActions()
    {
        Assert.Empty(Set.Issues);
        Assert.Equal(
            Tank.Concat(MeleeApproach).Concat([ElusiveJump, Yaten, Shukuchi, Ingress, Egress, Regress, HighJump])
                .Concat(OtherApproach).Concat([Displacement, RepellingShot, EnAvant, Smudge, AetherialShift, BetweenTheLines]).Order(), Set.Actions.Select(a => a.ActionId).Order());
        Assert.Equal([17, 4, 8, 4, 4], Tank.Select(id => Resolve(id)!.Data.Count));
        Assert.Equal([3, 3, 4, 4, 5, 4, 4], MeleeApproach.Select(id => Resolve(id)!.Data.Count));
        Assert.All(Set.Actions, a =>
        {
            Assert.Equal(AreaTestData.Raw(a.ActionId), a.Raw);
            Assert.Equal(a.NameJa, AreaTestData.Dataset[a.ActionId].GetProperty("nameJa").GetString());
        });
    }

    /// <summary>停止位置は、大きさの違う2種類の対象で確かめた技だけを持つ。</summary>
    [Fact]
    public void Approach_StopsAtTheEdgeForBothTargetSizes()
    {
        Assert.Equal(Tank.Concat(MeleeApproach).Concat(OtherApproach).Order(), Set.Actions.Where(a => a.Destination == MovementDestination.TargetEdge).Select(a => a.ActionId).Order());
        Assert.All(Set.Actions.Where(a => a.Destination == MovementDestination.TargetEdge), a =>
        {
            Assert.Equal([1, 9], a.TargetRadii);
            Assert.InRange(a.StopToEdgeM!.Min, 0.49, 0.51);
            Assert.InRange(a.StopToEdgeM.Max, 0.49, 0.51);
        });
        Assert.Equal((3, 0), (Resolve(Onslaught)!.Data.OverlapStationaryCount, Resolve(PrimalRend)!.Data.OverlapStationaryCount));
    }

    [Fact]
    public void EveryOtherAction_ShowsNothing()
    {
        var measured = Set.Actions.Select(a => a.ActionId).ToHashSet();
        Assert.All(AreaTestData.Dataset.Keys.Where(id => !measured.Contains(id)), id => Assert.Empty(Format(Resolve(id), TooltipDisplayMode.Developer)));
    }

    /// <summary>幅の大きい値は範囲で、件数の少ない技は参考値として示す。</summary>
    [Theory]
    [InlineData(Onslaught, "移動(使用から): 開始 約0.08〜0.16秒 / 完了 約0.37〜0.41秒", "Movement (from use): starts about 0.08-0.16s / ends about 0.37-0.41s")]
    [InlineData(PrimalRend, "移動(使用から): 開始 約0.72秒 / 完了 約1.09秒(参考値)", "Movement (from use): starts about 0.72s / ends about 1.09s (reference value)")]
    [InlineData(Intervene, "移動(使用から): 開始 約0.28秒 / 完了 約0.45秒(参考値)", "Movement (from use): starts about 0.28s / ends about 0.45s (reference value)")]
    [InlineData(Shadowstride, "移動(使用から): 開始 約0.21秒 / 完了 約0.54秒(参考値)", "Movement (from use): starts about 0.21s / ends about 0.54s (reference value)")]
    [InlineData(Trajectory, "移動(使用から): 開始 約0.21〜0.26秒 / 完了 約0.55秒(参考値)", "Movement (from use): starts about 0.21-0.26s / ends about 0.55s (reference value)")]
    public void Normal_ShowsTimesAndDestination(uint id, string japanese, string english)
    {
        Assert.Equal([japanese, "移動先: 対象のタゲサ外縁から約0.5m手前"], Format(Resolve(id)));
        Assert.Equal([english, "Destination: about 0.5m short of the edge of the target's hitbox"], Format(Resolve(id), english: true));
    }

    /// <summary>
    /// 詳細表示では「移動(使用から)」を見出しにして、開始・完了・移動先の値の位置をそろえる。値は通常表示と同じ。
    /// 参考値の印は見出しに付ける。通常表示には、整列の印を入れない。
    /// </summary>
    [Fact]
    public void Detailed_GroupsTimesUnderAHeading()
    {
        Assert.Equal(
            ["移動(使用から)", " ・開始: 約0.08〜0.16秒", " ・完了: 約0.37〜0.41秒", " ・移動先: 対象のタゲサ外縁から約0.5m手前"],
            TooltipRow.ToPlain(Format(Resolve(Onslaught), TooltipDisplayMode.Detailed)).Take(4));
        Assert.Equal(
            ["移動(使用から、参考値)", " ・開始: 約0.72秒", " ・完了: 約1.09秒", " ・移動先: 対象のタゲサ外縁から約0.5m手前"],
            TooltipRow.ToPlain(Format(Resolve(PrimalRend), TooltipDisplayMode.Detailed)).Take(4));
        Assert.Equal(
            ["移動(敵が対象、使用から、参考値)", " ・開始: 約0.21秒", " ・完了: 約0.52秒", " ・移動先: 敵のタゲサ外縁から約0.5m手前"],
            TooltipRow.ToPlain(Format(Resolve(Thunderclap), TooltipDisplayMode.Detailed)).Take(4));
        Assert.Equal(
            ["Movement (from use, reference value)", " ・Starts: about 0.72s", " ・Ends: about 1.09s", " ・Destination: about 0.5m short of the edge of the target's hitbox"],
            TooltipRow.ToPlain(Format(Resolve(PrimalRend), TooltipDisplayMode.Detailed, english: true)).Take(4));

        foreach (var id in AreaTestData.Dataset.Keys.Where(id => Resolve(id) != null))
        {
            Assert.DoesNotContain(Format(Resolve(id)), l => l.Contains(TooltipRow.Start));
            Assert.DoesNotContain(Format(Resolve(id), english: true), l => l.Contains(TooltipRow.Start));
        }
    }

    [Theory]
    [InlineData(WingedGlide, "移動(使用から): 開始 約0.11秒 / 完了 約0.54秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(DragonfireDive, "移動(使用から): 開始 約0.11秒 / 完了 約0.74秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(Stardiver, "移動(使用から): 開始 約0.79秒 / 完了 約1.11〜1.14秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(ForkedRaiju, "移動(使用から): 開始 約0.26秒 / 完了 約0.55秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(Gyoten, "移動(使用から): 開始 約0.06秒 / 完了 約0.35秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(Thunderclap, "移動(敵が対象、使用から): 開始 約0.21秒 / 完了 約0.52秒(参考値)|移動先: 敵のタゲサ外縁から約0.5m手前")]
    [InlineData(Slither, "移動(敵が対象、使用から): 開始 約0.21秒 / 完了 約0.55秒(参考値)|移動先: 敵のタゲサ外縁から約0.5m手前")]
    [InlineData(Shukuchi, "移動(使用から): 開始 約0.42秒 / 完了 約0.75秒(参考値)|移動先: 指定した地点")]
    [InlineData(ElusiveJump, "移動(使用から): 開始 約0.09秒 / 完了 約0.75秒(参考値)|移動先: 自分の向きの後方へ約15m")]
    [InlineData(Yaten, "移動(使用から): 開始 約0.19秒 / 完了 約0.75秒(参考値)|移動先: 対象から離れる方向へ約10m")]
    [InlineData(Ingress, "移動(使用から): 開始 約0.22秒 / 完了 約0.75秒(参考値)|移動先: 自分の向きの前方へ約15m")]
    [InlineData(Egress, "移動(使用から): 開始 約0.22秒 / 完了 約0.75秒(参考値)|移動先: 自分の向きの後方へ約15m")]
    [InlineData(Regress, "移動(使用から): 開始 約0.23秒 / 完了 約0.74秒(参考値)|移動先: ヘルズゲートの位置")]
    [InlineData(HighJump, "移動: クライアント座標上では移動しない(参考値)")]
    public void Melee_ShowsTheMeasuredDestination(uint id, string expected)
    {
        Assert.Equal(expected.Split('|'), Format(Resolve(id)));
        Assert.All(Format(Resolve(id), TooltipDisplayMode.Developer, english: true), l => Assert.DoesNotMatch("[ぁ-んァ-ン一-龥]", l));
    }

    /// <summary>味方も対象にできる技は、敵だけで測った結果だと示す。</summary>
    [Fact]
    public void EnemyOnlyMeasurements_AreLimitedToEnemies()
    {
        Assert.All(Set.Actions, a => Assert.Equal(0, a.AllyCount));
        Assert.Equal([Icarus, Thunderclap, Slither], Set.Actions.Where(a => a.IsEnemyOnly).Select(a => a.ActionId).Order());
        foreach (var id in new[] { Icarus, Thunderclap, Slither })
        {
            Assert.Contains(MovementCondition.AllyTarget, Resolve(id)!.Unverified);
            Assert.Contains("味方が対象の場合は未確認", string.Join("\n", Format(Resolve(id), TooltipDisplayMode.Detailed)));
        }

        Assert.DoesNotContain("味方", string.Join("\n", Format(Resolve(WingedGlide), TooltipDisplayMode.Developer)));
    }

    [Fact]
    public void Direction_StatesTheBasisAndWhatWasNotMeasured()
    {
        string Text(uint id) => string.Join("\n", Format(Resolve(id), TooltipDisplayMode.Detailed));

        Assert.Contains("自分の向きが基準(選択中の敵の方向とは関係しない。2件で確認)", Text(ElusiveJump));
        Assert.Contains("移動距離15.0m", Text(ElusiveJump));
        // 対象を選ばずに測った技には、敵を選んだ場合のことを書かない。
        Assert.DoesNotContain("選択中の敵", Text(Ingress) + Text(Egress));
        Assert.Contains("対象の位置が基準", Text(Yaten));
        Assert.Contains("移動距離11.1〜19.4m", Text(Shukuchi));
        Assert.Contains(MovementCondition.NoTargetSelected, Resolve(ElusiveJump)!.Unverified);
        Assert.Contains(MovementCondition.EnemySelected, Resolve(Ingress)!.Unverified);
        Assert.Contains(MovementCondition.OtherTargetSize, Resolve(Yaten)!.Unverified);
        Assert.Contains(MovementCondition.OtherGateDistance, Resolve(Regress)!.Unverified);
        Assert.DoesNotContain(MovementCondition.MovingTarget, Resolve(Shukuchi)!.Unverified);
    }

    [Theory]
    [InlineData(CorpsACorps, "移動(使用から): 開始 約0.12秒 / 完了 約0.45秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(CrimsonCyclone, "移動(使用から): 開始 約0.22〜0.28秒 / 完了 約0.66〜0.71秒(参考値)|移動先: 対象のタゲサ外縁から約0.5m手前")]
    [InlineData(Icarus, "移動(敵が対象、使用から): 開始 約0.19秒 / 完了 約0.60秒(参考値)|移動先: 敵のタゲサ外縁から約0.5m手前")]
    [InlineData(Displacement, "移動(使用から): 開始 約0.06秒 / 完了 約0.75秒(参考値)|移動先: 対象から離れる方向へ約15m")]
    [InlineData(RepellingShot, "移動(使用から): 開始 約0.15秒 / 完了 約0.74秒(参考値)|移動先: 対象から離れる方向へ約10m")]
    [InlineData(EnAvant, "移動(使用から): 開始 約0.06秒 / 完了 約0.62秒(参考値)|移動先: 自分の向きの前方へ約10m")]
    [InlineData(Smudge, "移動(使用から): 開始 約0.13秒 / 完了 約0.76秒(参考値)|移動先: 自分の向きの前方へ約15m")]
    [InlineData(AetherialShift, "移動(使用から): 開始 約0.07秒 / 完了 約0.72秒(参考値)|移動先: 自分の向きの前方へ約15m")]
    [InlineData(BetweenTheLines, "移動(使用から): 開始 約0.08秒 / 完了 約0.72秒(参考値)|移動先: 黒魔紋の位置")]
    public void OtherJobs_ShowTheMeasuredDestination(uint id, string expected)
    {
        Assert.Equal(expected.Split('|'), Format(Resolve(id)));
        Assert.All(Format(Resolve(id), TooltipDisplayMode.Developer, english: true), l => Assert.DoesNotMatch("[ぁ-んァ-ン一-龥]", l));
    }

    [Fact]
    public void OtherJobs_StateTheBasis()
    {
        string Text(uint id) => string.Join("\n", Format(Resolve(id), TooltipDisplayMode.Detailed));

        // 敵を選んだ場合と選ばない場合の両方で測ったので、どちらも未確認に残さない。
        Assert.All(new[] { EnAvant, Smudge, AetherialShift }, id =>
        {
            Assert.Contains("選択中の敵の方向とは関係しない。1件で確認", Text(id));
            Assert.DoesNotContain(Resolve(id)!.Unverified, c => c is MovementCondition.EnemySelected or MovementCondition.NoTargetSelected);
        });
        Assert.All(new[] { Displacement, RepellingShot }, id =>
        {
            Assert.Contains("対象の位置が基準", Text(id));
            Assert.DoesNotContain(MovementCondition.OtherTargetSize, Resolve(id)!.Unverified);
        });
        Assert.Contains("・距離0.0m・対象の半径1.0/9.0m・移動距離15.0m", Text(Displacement));
        Assert.Contains("黒魔紋の中心かは説明文による", Text(BetweenTheLines));
    }

    /// <summary>測っていない技(エーテリアルステップ、ルーム、シールドチャージ)には表示しない。</summary>
    [Theory]
    [InlineData(155)]
    [InlineData(11401)]
    [InlineData(44893)]
    public void UnmeasuredActions_AreNotShown(uint id) => Assert.Null(Resolve(id));

    /// <summary>時刻は止まって使った2件だけによる。歩きながら使った1件は、方向の確認だけに使う。</summary>
    [Fact]
    public void Smudge_UsesOnlyStandingUsesForTimes()
    {
        var data = Resolve(Smudge)!.Data;

        Assert.Equal((2, 1), (data.Count, data.EnemySelectedCount));
        Assert.Equal((126, 135), (data.StartMs!.Min, data.StartMs.Max));
        Assert.Equal(new MeasuredSpan(15, 15, 15), data.TravelM);
    }

    /// <summary>対象が動いた使用も時刻の件数に入れるが、動く対象での停止位置は確かめていない。</summary>
    [Fact]
    public void CrimsonCyclone_KeepsMovingTargetUnverified()
    {
        var info = Resolve(CrimsonCyclone)!;

        Assert.Equal(5, info.Data.Count);
        Assert.Contains(MovementCondition.MovingTarget, info.Unverified);
    }

    [Fact]
    public void HighJump_SaysOnlyThatClientCoordinatesDoNotMove()
    {
        var text = string.Join("\n", Format(Resolve(HighJump), TooltipDisplayMode.Detailed));

        Assert.Contains("サーバー側の位置ではない。見た目の動きは含まない", text);
        Assert.Contains("移動の測定: 3件(10件未満のため参考値)・Lv100・距離0.0〜7.4m・対象の半径1.0m", text);
        Assert.DoesNotContain("開始", text);
        // 測っていないジャンプには、変化後のハイジャンプの結果を使わない。
        Assert.Null(Resolve(92));
    }

    [Fact]
    public void Detailed_ExplainsTheOriginErrorAndConditions()
    {
        var onslaught = string.Join("\n", Format(Resolve(Onslaught), TooltipDisplayMode.Detailed));
        Assert.Contains("使用要求が起点", onslaught);
        Assert.Contains("クライアント座標の測定値", onslaught);
        Assert.Contains("ダメージ適用の時刻ではない", onslaught);
        Assert.Contains("移動の測定: 17件・Lv100・距離1.0〜19.7m・対象の半径1.0/9.0m", onslaught);
        Assert.Contains("移動の測定誤差: 約1フレーム", onslaught);
        Assert.Contains("深く重なった位置からは移動しない(3件で確認)", onslaught);

        // 重なった位置で確かめていない技には、動かないと書かない。
        var primalRend = string.Join("\n", Format(Resolve(PrimalRend), TooltipDisplayMode.Detailed));
        Assert.Contains("8件(10件未満のため参考値)", primalRend);
        Assert.DoesNotContain("移動しない", primalRend);
        Assert.Contains("対象と重なった位置からの使用", string.Join("\n", Format(Resolve(PrimalRend), TooltipDisplayMode.Developer)));
    }

    [Theory]
    [InlineData("2027.01.20.0000.0000")]
    [InlineData(null)]
    public void OtherGameVersion_IsMarkedAsUnverified(string? version)
    {
        var info = Resolve(PrimalRend, version);

        Assert.Contains(MovementCondition.GameVersion, info!.Unverified);
        Assert.All(Format(info), l => Assert.EndsWith("(未検証)", l));
        Assert.Contains(Format(info, TooltipDisplayMode.Detailed), l => l.Contains("2026.11.25.0000.0000 で測定"));
    }

    [Fact]
    public void ChangedAction_IsNotShown()
    {
        var info = Set.Resolve(AreaTestData.Raw(PrimalRend) with { Range = 25 }, AreaTestData.GameVersion);

        Assert.Empty(Format(info));
        Assert.Empty(Format(info, TooltipDisplayMode.Detailed));
        Assert.Single(Format(info, TooltipDisplayMode.Developer));
    }

    [Fact]
    public void Json_IsSeparateFromTheApplicationDelay()
    {
        JsonElement Root(uint id)
        {
            var area = AreaTestData.Resolve(id);
            return JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(
                AreaTestData.GameVersion, "0.0.1.0", "x", AreaTestData.Info(area), area, movement: Resolve(id)))).RootElement;
        }

        var json = Root(Intervene);
        Assert.Equal(23, json.GetProperty("schemaVersion").GetInt32());
        var movement = json.GetProperty("movementTiming");
        Assert.Equal(("UseActionRequest", "client", true), (movement.GetProperty("from").GetString(), movement.GetProperty("position").GetString(), movement.GetProperty("isReference").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("applicationDelay").ValueKind);
        Assert.Equal(JsonValueKind.Null, Root(46).GetProperty("movementTiming").ValueKind);
    }

    [Fact]
    public void Parse_RejectsBrokenData()
    {
        Assert.NotEmpty(MovementTimingSet.Parse("{").Issues);

        var good = Set.Actions.Single(a => a.ActionId == PrimalRend);
        Assert.Empty(Parse(good).Issues);
        foreach (var bad in new[]
            {
                good with { Count = 0 }, good with { ActionId = 47 }, good with { Raw = good.Raw with { IsPvP = true } }, good with { TargetRadii = [] },
                good with { StartMs = new(720, 730, 740) }, good with { EndMs = new(700, 690, 710) },
                good with { StopToEdgeM = null }, good with { StartMs = null }, good with { Destination = MovementDestination.GroundLocation },
                good with { Destination = MovementDestination.NoPositionChange }, good with { EnemySelectedCount = 99 },
            })
        {
            var parsed = Parse(bad);
            Assert.Single(parsed.Issues);
            Assert.Empty(parsed.Actions);
        }

        Assert.Empty(Parse(good, good).Actions);
        Assert.NotEmpty(Parse(9, good).Issues);

        static MovementTimingSet Parse(params object[] items) => MovementTimingSet.Parse(JsonSerializer.Serialize(
            new MovementTimingFile
            {
                SchemaVersion = items.OfType<int>().FirstOrDefault(2), GameVersion = "x", Source = "x", Level = 100, SelfRadius = 0.5, TimingPlugins = [],
                Actions = items.OfType<MovementTimingData>().ToList(),
            },
            ActionDiagnostics.JsonOptions));
    }

    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void RequiredKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(MovementTooltipFormatter.RequiredKeys.Concat(["Config.ShowMovementTiming", "Config.ShowMovementTimingHelp"]), key => Assert.NotEmpty(loc.Get(key)));
    }
}
