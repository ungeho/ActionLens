// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>防御の効果が付く時点の、データ、表示、設定、診断JSON。攻撃の効果適用遅延と0秒着弾の表示が変わらないこと。</summary>
public class DefenseOnsetTests
{
    private const uint Bulwark = 22, HallowedGround = 30, Tomahawk = 46, Rampart = 7531, Reprisal = 7535, Indulgentia = 7433, BrutalShell = 16139,
        HeartOfLight = 16160, Temperance = 16536, Tactician = 16889, Kerachole = 24298, HolySheltron = 25746, Bloodwhetting = 25751, Corundum = 25758,
        Prognosis = 37034, Feint = 7549, Holmgang = 43, LivingDead = 3638;

    private static readonly DefenseOnsetSet Set = DefenseOnsetSet.LoadEmbedded();
    private static readonly ApplicationDelaySet Delays = ApplicationDelaySet.LoadEmbedded();
    private static readonly DelayPrioritySet Priorities = DelayPrioritySet.LoadEmbedded();

    private static readonly Dictionary<uint, IReadOnlyList<DetectedEffect>> Effects = JsonDocument
        .Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "action_effects_2026.11.25.json")))
        .RootElement.GetProperty("actions").EnumerateArray().ToDictionary(
            a => a.GetProperty("id").GetUInt32(),
            a => (IReadOnlyList<DetectedEffect>)a.GetProperty("detected").EnumerateArray().Select(d => new DetectedEffect(
                Get<EffectKind>(d, "kind"), Get<EffectTier>(d, "tier"), Get<EffectRecipient>(d, "recipient"), d.GetProperty("isConditional").GetBoolean(), "text",
                Get<EffectTrigger>(d, "trigger"))).ToList());

    private static T Get<T>(JsonElement e, string name) where T : struct, Enum => Enum.Parse<T>(e.GetProperty(name).GetString()!, ignoreCase: true);

    private static DefenseOnsetInfo? Resolve(uint id, string version = AreaTestData.GameVersion) => Set.Resolve(AreaTestData.Resolve(id).Raw, version);

    private static IReadOnlyList<string> Format(
        uint id, TooltipDisplayMode mode = TooltipDisplayMode.Normal, DelayDisplayScope scope = DelayDisplayScope.Important, bool english = false,
        string version = AreaTestData.GameVersion, DelayPriority? priority = null, DefenseOnsetInfo? defense = null) =>
        TooltipRow.ToPlain(DefenseOnsetTooltipFormatter.Format(
            mode, scope, Delays.Resolve(AreaTestData.Resolve(id), version), priority ?? Priorities.Classify(id, Effects[id]), defense ?? Resolve(id, version),
            english ? ResxLocalizer.English : ResxLocalizer.Japanese));

    [Fact]
    public void Data_IsValid_AndCoversOnlyDefensiveActions()
    {
        Assert.Empty(Set.Issues);
        Assert.Equal(46, Set.Entries.Count);
        var priority = JsonDocument.Parse(File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", "delay_priority_2026.11.25.json")))
            .RootElement.GetProperty("actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetUInt32());
        Assert.All(Set.Entries, e =>
        {
            Assert.True(priority[e.ActionId].GetProperty("isImportant").GetBoolean());
            Assert.Equal(priority[e.ActionId].GetProperty("nameJa").GetString(), e.NameJa);
            Assert.True(Resolve(e.ActionId)!.IsUsable);
        });
        Assert.DoesNotContain(Set.Entries, e => e.ActionId is Tomahawk or 24 or 3624 or 16143);
    }

    /// <summary>記録の少ない技と、記録のない技は、推定で埋めない。</summary>
    [Theory]
    [InlineData(Holmgang, "tooFew")]
    [InlineData(LivingDead, "noRecord")]
    public void NotAdopted_IsNotGuessed(uint id, string reason)
    {
        Assert.Null(Resolve(id));
        Assert.Equal(reason, Set.NotAdopted.Single(n => n.ActionId == id).Reason);
    }

    [Theory]
    [InlineData(HallowedGround, "防御効果の開始: 使用成立時", "Defense starts: when the use is accepted")]
    [InlineData(Bulwark, "防御効果の開始: 使用成立時", "Defense starts: when the use is accepted")]
    [InlineData(HolySheltron, "防御効果の開始: 使用成立時", "Defense starts: when the use is accepted")]
    [InlineData(Prognosis, "防御効果の開始: 使用成立時", "Defense starts: when the use is accepted")]
    [InlineData(Rampart, "防御効果の適用遅延: 約0.62〜0.67秒", "Defense delay: about 0.62-0.67s")]
    [InlineData(Bloodwhetting, "防御効果の適用遅延: 約0.58秒", "Defense delay: about 0.58s")]
    [InlineData(Feint, "防御効果の適用遅延: 約0.53秒", "Defense delay: about 0.53s")]
    [InlineData(Reprisal, "防御効果の適用遅延: 約0.62〜0.67秒(敵1体目)", "Defense delay: about 0.62-0.67s (first enemy)")]
    [InlineData(Kerachole, "防御効果の適用遅延: 使用者 約0.80秒 / 8人目 約1.73秒", "Defense delay: you about 0.80s / member 8 about 1.73s")]
    [InlineData(Indulgentia, "防御効果の適用遅延: 使用者 約0.80秒 / 8人目 約1.72秒(計算値)", "Defense delay: you about 0.80s / member 8 about 1.72s (calculated)")]
    [InlineData(HeartOfLight, "防御効果の適用遅延: 使用者 約0.61〜0.66秒(参考値) / 8人目 約1.55秒(計算値)",
        "Defense delay: you about 0.61-0.66s (reference) / member 8 about 1.55s (calculated)")]
    public void Normal_ReplacesTheDelayLine_ForDefensiveActions(uint id, string ja, string en)
    {
        Assert.Equal([ja], Format(id));
        Assert.Equal([en], Format(id, english: true));
        Assert.Equal(Format(id), Format(id, scope: DelayDisplayScope.AllMeasured));
    }

    /// <summary>攻撃でもある技では、攻撃の効果適用遅延の行を残す。</summary>
    [Fact]
    public void Normal_KeepsTheAttackDelay_ForBrutalShell() =>
        Assert.Equal(["効果適用遅延: 約1.07秒", "防御効果の開始: 使用成立時"], Format(BrutalShell));

    [Theory]
    [InlineData(TooltipDisplayMode.Normal)]
    [InlineData(TooltipDisplayMode.Detailed)]
    [InlineData(TooltipDisplayMode.Developer)]
    public void Hidden_ShowsNothing(TooltipDisplayMode mode) => Assert.All(Set.Entries, e => Assert.Empty(Format(e.ActionId, mode, DelayDisplayScope.Hidden)));

    /// <summary>「重要な技のみ」では、標準で表示しない技(Lv51 以下のブルータルシェルなど)に出さない。開発者表示では出す。</summary>
    [Fact]
    public void Important_FollowsThePriority()
    {
        var none = new DelayPriority([], false, true);
        Assert.Empty(Format(BrutalShell, priority: none));
        Assert.Empty(Format(BrutalShell, TooltipDisplayMode.Detailed, priority: none));
        Assert.Contains(" ・防御効果の開始: 使用成立時", Format(BrutalShell, TooltipDisplayMode.Developer, priority: none));
        Assert.Contains("防御効果の開始: 使用成立時", Format(BrutalShell, scope: DelayDisplayScope.AllMeasured, priority: none));
    }

    /// <summary>防御の効果のデータがない技(攻撃、0秒着弾のある遠隔攻撃など)では、効果適用遅延の表示がそのまま。</summary>
    [Fact]
    public void OtherActions_AreUnchanged()
    {
        foreach (var a in Delays.Actions.Where(a => Resolve(a.ActionId) == null))
        {
            foreach (var mode in Enum.GetValues<TooltipDisplayMode>())
            {
                foreach (var scope in Enum.GetValues<DelayDisplayScope>())
                {
                    var priority = Priorities.Classify(a.ActionId, Effects[a.ActionId]);
                    Assert.Equal(
                        DelayTooltipFormatter.Format(mode, scope, Delays.Resolve(AreaTestData.Resolve(a.ActionId), AreaTestData.GameVersion), priority, ResxLocalizer.Japanese),
                        Format(a.ActionId, mode, scope, priority: priority));
                }
            }
        }

        Assert.Equal(["効果適用遅延: 約0.71秒"], Format(Tomahawk));
    }

    [Fact]
    public void Detailed_ExplainsWhenTheUseIsAccepted()
    {
        var lines = Format(HallowedGround, TooltipDisplayMode.Detailed);
        Assert.Contains("使用成立時は、このアクションのActionEffect(アクションの結果の通知)の時点。ボタンを押した瞬間ではなく、押してから約0.03〜0.11秒後(ActionLensの計測。1つの通信環境での5〜95%)", lines);
        Assert.Equal(
            ["時刻(ACTログ上、ActionEffectから)", " ・防御効果の開始: 使用成立時", " ・EffectResultの時刻: 約0.62秒後(ACTログ上。防御効果の開始とは別。回復などのHPの変化は、この通知で反映される)"],
            lines.Take(3));
        Assert.Contains("根拠: ACTログ 12回(すべてActionEffectと同時)", lines);
        Assert.DoesNotContain(lines, l => l.Contains("効果適用遅延:"));
        Assert.Contains("EffectResultは届かない(防御効果は使用成立時に付く)", Format(HolySheltron, TooltipDisplayMode.Detailed));
    }

    [Fact]
    public void Detailed_Delayed()
    {
        var lines = Format(Rampart, TooltipDisplayMode.Detailed);
        Assert.Contains("ACTログ上のActionEffectの時刻からの時間。押してからActionEffectまでの約0.03〜0.11秒(ActionLensの計測。1つの通信環境での5〜95%)は含まない", lines);
        Assert.Contains("防御効果は、EffectResultと同じ時刻に付く(ACTログ上)", lines);
        Assert.Contains("根拠: ACTログ 123回(先頭の対象 0.62〜0.67秒)", lines);
        Assert.Contains("敵の攻撃のActionEffectより前に付いていないと、その攻撃には効かない(ACTログからの推定。サーバー内部の判定時刻は未確認)", lines);
        Assert.Contains("根拠: ACTログ 5回(先頭の対象 0.62〜0.63秒)。10回未満なので参考値", Format(7560, TooltipDisplayMode.Detailed));
    }

    /// <summary>複数の防御の効果は、同時に付くものだけをまとめて示す。防御でない状態(継続回復など)は含めない。</summary>
    [Fact]
    public void Detailed_ListsSimultaneousDefensiveEffects()
    {
        Assert.Contains("防御効果はすべて同時に付く: 原初の血気、原初の血潮、原初の血煙", Format(Bloodwhetting, TooltipDisplayMode.Detailed));
        Assert.Contains("All defensive effects apply at the same time: Bloodwhetting; Stem the Flow; Stem the Tide", Format(Bloodwhetting, TooltipDisplayMode.Detailed, english: true));
        Assert.Contains("防御効果はすべて同時に付く: ハート・オブ・コランダム、クラリティー・オブ・コランダム", Format(Corundum, TooltipDisplayMode.Detailed));
        Assert.DoesNotContain(Format(Kerachole, TooltipDisplayMode.Detailed), l => l.StartsWith("防御効果はすべて同時"));

        var temperance = Resolve(Temperance)!.Data;
        Assert.Equal(DefenseOnsetKind.Delayed, temperance.Onset);
        Assert.Contains(temperance.Statuses, s => s is { StatusId: 0xF29, IsDefensive: false, Onset: DefenseOnsetKind.OnUse });
        Assert.False(Resolve(Kerachole)!.Data.Statuses.Single(s => s.StatusId == 0xB7A).IsDefensive);
        Assert.False(Resolve(HolySheltron)!.Data.Statuses.Single(s => s.StatusId == 0xA74).IsDefensive);
    }

    /// <summary>攻撃でもある技では、EffectResult までの値は効果適用遅延の行に任せ、重ねて出さない。「それぞれの時刻は未確認」の注記も出さない。</summary>
    [Fact]
    public void Detailed_BrutalShell()
    {
        var lines = Format(BrutalShell, TooltipDisplayMode.Detailed);
        // 時刻の値は見出しの下にそろえ、説明はその後に書く。
        Assert.Equal(["時刻(ACTログ上、ActionEffectから)", " ・効果適用遅延: 約1.07秒", " ・防御効果の開始: 使用成立時"], lines.Take(3));
        Assert.DoesNotContain(lines, l => l.Contains("EffectResultの時刻:"));
        Assert.Contains("効果適用遅延は、攻撃のダメージや回復を知らせるEffectResultまでの時間(ACTログ上の時刻の差)。防御効果の開始とは別", lines);
        Assert.DoesNotContain("効果適用遅延は、攻撃のダメージや回復を知らせるEffectResultまでの時間(ACTログ上の時刻の差)。防御効果の開始とは別", Format(Rampart, TooltipDisplayMode.Detailed));
        Assert.DoesNotContain(lines, l => l.Contains("それぞれ付く時刻は未確認"));

        // 専門用語は残したまま、詳細表示の末尾に説明が付く。通常表示には付かない。
        var terms = GlossaryFormatter.Find(lines, ResxLocalizer.Japanese);
        Assert.Contains(GlossaryTerm.ActionEffect, terms);
        Assert.Contains(GlossaryTerm.EffectResult, terms);
        Assert.Contains(GlossaryTerm.ApplicationDelay, terms);
        Assert.Contains(GlossaryTerm.UseAccepted, terms);
        Assert.Empty(GlossaryFormatter.Format(TooltipDisplayMode.Normal, Format(BrutalShell), ResxLocalizer.Japanese));
    }

    [Fact]
    public void Detailed_PartyAndEnemies()
    {
        var kerachole = Format(Kerachole, TooltipDisplayMode.Detailed);
        Assert.Contains("使用者が最初に付き、ほかの人は1人ごとに約0.13秒遅れる(使用者より後の並びの決まり方は未確認)", kerachole);
        Assert.Contains("8人目: 約1.73秒(実測 3回)", kerachole);
        Assert.Contains("4人のときの最後: 約1.20秒(実測)", kerachole);

        var indulgentia = Format(Indulgentia, TooltipDisplayMode.Detailed);
        Assert.Contains("8人目: 約1.72秒(計算値。8人目の実測は0回)", indulgentia);
        Assert.Contains("4人のときの最後: 約1.20秒(計算値)", indulgentia);
        Assert.Contains("8人目: 約1.55秒(計算値。8人目の実測は1回)", Format(HeartOfLight, TooltipDisplayMode.Detailed));

        Assert.Contains("敵1体ごとに約0.13秒遅れる(6体目まで実測)", Format(Reprisal, TooltipDisplayMode.Detailed));
        Assert.Contains("全員に同時に付く", Format(Prognosis, TooltipDisplayMode.Detailed));
        Assert.Contains("ほかのメンバーに付く時刻は記録がない", Format(Tactician, TooltipDisplayMode.Detailed));
        Assert.Contains("範囲内のほかの人には、範囲に入った後に付く", Format(Temperance, TooltipDisplayMode.Detailed));
    }

    /// <summary>最後の対象の時刻は、3回以上の実測があればそれを使い、なければ1人ごとの遅れから計算する。</summary>
    [Fact]
    public void LastTarget_SeparatesMeasuredAndComputed()
    {
        Assert.Equal(new DefenseLastTarget(8, 1734, true, 3), Resolve(Kerachole)!.LastTarget());
        Assert.Equal(new DefenseLastTarget(8, 800 + (7 * 132), false, 0), Resolve(Indulgentia)!.LastTarget());
        Assert.Equal(new DefenseLastTarget(2, 930, true, 4), Resolve(Indulgentia)!.LastTarget(2));
        Assert.Null(Resolve(Prognosis)!.LastTarget()); // 全員同時
        Assert.Null(Resolve(Rampart)!.LastTarget());
        Assert.Contains(DefenseOnsetCondition.LastTargetComputed, Resolve(Indulgentia)!.Unverified);
        Assert.DoesNotContain(DefenseOnsetCondition.LastTargetComputed, Resolve(Kerachole)!.Unverified);
    }

    [Fact]
    public void Recipients()
    {
        Assert.Equal(
            [DefenseRecipients.Self, DefenseRecipients.Enemies, DefenseRecipients.Target, DefenseRecipients.Party, DefenseRecipients.Party, DefenseRecipients.Self],
            new[] { Rampart, Reprisal, Corundum, Kerachole, Tactician, BrutalShell }.Select(id => Resolve(id)!.Data.Recipients));
        Assert.All(Set.Entries.Where(e => e.Onset == DefenseOnsetKind.OnUse), e => Assert.True(e.First.MaxMs < 60));
        Assert.All(Set.Entries.Where(e => e.Onset == DefenseOnsetKind.Delayed), e => Assert.Equal(e.First.MedianMs, e.Result!.MedianMs, 0));
    }

    [Fact]
    public void OtherVersion_AndChangedData()
    {
        var lines = Format(Rampart, TooltipDisplayMode.Detailed, version: "2099.01.01.0000.0000");
        Assert.Equal("防御効果の適用遅延: 約0.62〜0.67秒(未検証)", lines[0]);
        Assert.Contains("防御効果の時刻は2026.11.25.0000.0000で測定(2099.01.01.0000.0000では未確認)", lines);

        var changed = Set.Resolve(AreaTestData.Resolve(Rampart).Raw with { EffectRange = 99 }, AreaTestData.GameVersion)!;
        Assert.False(changed.IsUsable);
        Assert.Empty(Format(Rampart, defense: changed));
        Assert.Contains("防御効果の開始: 測定の後にアクションのデータが変わったため表示しない", Format(Rampart, TooltipDisplayMode.Developer, defense: changed));
    }

    [Fact]
    public void Developer_ShowsStatusesAndConditions()
    {
        var lines = Format(Temperance, TooltipDisplayMode.Developer);
        Assert.Contains("防御効果の状態: 0x750 テンパランス 約0.62秒・17回", lines);
        Assert.Contains(lines, l => l.StartsWith("防御以外の状態: 0xF29 ディヴァインカレス実行可 使用成立時"));
        Assert.Contains(lines, l => l.StartsWith(" ・効果適用遅延: 約0.62秒"));
        Assert.Contains(lines, l => l.StartsWith("防御効果の未確認: "));
    }

    [Fact]
    public void Json_ContainsTheDefenseOnset()
    {
        var area = AreaTestData.Resolve(Kerachole);
        var info = new ActionTooltipInfo(Kerachole, Kerachole, Kerachole, 0, null, 100, false, 1, 0, 15, 0);
        var json = JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(
            AreaTestData.GameVersion, "test", "ケーラコレ", info, area, delay: Delays.Resolve(area, AreaTestData.GameVersion), defenseOnset: Resolve(Kerachole)))).RootElement;
        Assert.Equal(24, json.GetProperty("schemaVersion").GetInt32());
        var d = json.GetProperty("defenseOnset");
        Assert.Equal("delayed", d.GetProperty("onset").GetString());
        Assert.Equal("ActionEffect", d.GetProperty("from").GetString());
        Assert.Equal("party", d.GetProperty("recipients").GetString());
        Assert.True(d.GetProperty("lastOfEight").GetProperty("isMeasured").GetBoolean());
        Assert.Equal(571, d.GetProperty("requestToEffect").GetProperty("count").GetInt32());

        var tomahawk = AreaTestData.Resolve(Tomahawk);
        var plain = JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(AreaTestData.GameVersion, "test", "x", info, tomahawk))).RootElement;
        Assert.Equal(JsonValueKind.Null, plain.GetProperty("defenseOnset").ValueKind);
    }

    [Fact]
    public void Parse_RejectsBrokenData()
    {
        var rampart = Resolve(Rampart)!.Data;
        var sheltron = Resolve(HolySheltron)!.Data;
        Assert.Empty(Parse(rampart, sheltron).Issues);
        Assert.NotEmpty(DefenseOnsetSet.Parse("{").Issues);
        Assert.Empty(Parse(rampart, rampart).Entries);
        Assert.Single(Parse(rampart with { Uses = 2 }).Issues);
        Assert.Single(Parse(rampart with { IsReference = true }).Issues);
        Assert.Single(Parse(rampart with { Onset = DefenseOnsetKind.OnUse }).Issues);
        Assert.Single(Parse(sheltron with { First = sheltron.First with { MaxMs = 600 } }).Issues);
        Assert.Single(Parse(rampart with { Statuses = [.. rampart.Statuses.Select(s => s with { IsDefensive = false })] }).Issues);

        static DefenseOnsetSet Parse(params DefenseOnsetData[] entries) => DefenseOnsetSet.Parse(JsonSerializer.Serialize(
            new DefenseOnsetFile
            {
                SchemaVersion = 1, GameVersion = "x", PeriodMs = 44.4, Source = "x", RequestToEffect = new(1, 1, 1, 1), Actions = entries, NotAdopted = [],
            },
            DefenseOnsetSet.JsonOptions));
    }

    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void RequiredKeys_ArePresent(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(DefenseOnsetTooltipFormatter.RequiredKeys, key => Assert.NotEmpty(loc.Get(key)));
    }
}
