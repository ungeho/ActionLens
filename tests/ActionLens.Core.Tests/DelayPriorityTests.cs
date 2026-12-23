// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Potency;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>効果適用遅延を標準で表示する技の判定、3種類の設定、以前の設定の移行。</summary>
public class DelayPriorityTests
{
    private const uint Bulwark = 22, ShieldLob = 24, HallowedGround = 30, Tomahawk = 46, FellCleave = 3549, BrutalShell = 16139, Bloodwhetting = 25751,
        CircleOfScorn = 23, Protraction = 25867, DivineBenison = 7432, Feint = 7549;

    private static readonly DelayPrioritySet Set = DelayPrioritySet.LoadEmbedded();
    private static readonly ApplicationDelaySet Delays = ApplicationDelaySet.LoadEmbedded();

    /// <summary>全アクションの、説明文から見つけた効果(tools/ActionEffectReport の出力)。</summary>
    private static readonly Dictionary<uint, IReadOnlyList<DetectedEffect>> Effects = Load("action_effects").ToDictionary(
        a => a.GetProperty("id").GetUInt32(),
        a => (IReadOnlyList<DetectedEffect>)a.GetProperty("detected").EnumerateArray().Select(d => new DetectedEffect(
            Get<EffectKind>(d, "kind"), Get<EffectTier>(d, "tier"), Get<EffectRecipient>(d, "recipient"), d.GetProperty("isConditional").GetBoolean(), "text",
            Get<EffectTrigger>(d, "trigger"))).ToList());

    private static readonly uint[] ShownByDefault =
    [
        22, 24, 30, 46, 185, 188, 3624, 7432, 7549, 16139, 16143, 16536, 24291, 25751, 25758, 25861, 36920, 36923,
    ];

    private static List<JsonElement> Load(string name) => JsonDocument
        .Parse(name.EndsWith("_source", StringComparison.Ordinal)
            ? DescriptionData.Read($"{name}_2026.11.25.json")
            : File.ReadAllText(Path.Combine(AreaTestData.Root, "docs", "data", $"{name}_2026.11.25.json")))
        .RootElement.GetProperty("actions").EnumerateArray().ToList();

    private static T Get<T>(JsonElement e, string name) where T : struct, Enum => Enum.Parse<T>(e.GetProperty(name).GetString()!, ignoreCase: true);

    private static DelayPriority Classify(uint id) => Set.Classify(id, Effects[id]);

    private static IReadOnlyList<string> Format(uint id, DelayDisplayScope scope, TooltipDisplayMode mode = TooltipDisplayMode.Normal, bool english = false) =>
        DelayTooltipFormatter.Format(
            mode, scope, Delays.Resolve(AreaTestData.Resolve(id), AreaTestData.GameVersion), Classify(id), english ? ResxLocalizer.English : ResxLocalizer.Japanese);

    [Theory]
    [InlineData(TooltipDisplayMode.Normal)]
    [InlineData(TooltipDisplayMode.Detailed)]
    public void Important_ShowsOnlyTheTankRangedAndDefensiveActions(TooltipDisplayMode mode) =>
        Assert.Equal(ShownByDefault, Effects.Keys.Where(id => Format(id, DelayDisplayScope.Important, mode).Count > 0).Order());

    [Theory]
    [InlineData(TooltipDisplayMode.Normal)]
    [InlineData(TooltipDisplayMode.Detailed)]
    public void AllMeasured_ShowsEveryAdoptedAction(TooltipDisplayMode mode)
    {
        var shown = Effects.Keys.Where(id => Format(id, DelayDisplayScope.AllMeasured, mode).Count > 0).Order().ToList();
        Assert.Equal(171, shown.Count);
        Assert.Equal(Delays.Actions.Select(a => a.ActionId).Order(), shown);
    }

    [Theory]
    [InlineData(TooltipDisplayMode.Normal)]
    [InlineData(TooltipDisplayMode.Detailed)]
    [InlineData(TooltipDisplayMode.Developer)]
    public void Hidden_ShowsNothingInAnyMode(TooltipDisplayMode mode) =>
        Assert.All(Effects.Keys, id => Assert.Empty(Format(id, DelayDisplayScope.Hidden, mode)));

    /// <summary>「重要な技のみ」でも、開発者表示では採用したすべての技の値を確かめられる。</summary>
    [Fact]
    public void Developer_ShowsEveryAdoptedValue_InBothScopes()
    {
        Assert.All(Effects.Keys, id =>
            Assert.Equal(Format(id, DelayDisplayScope.AllMeasured, TooltipDisplayMode.Developer), Format(id, DelayDisplayScope.Important, TooltipDisplayMode.Developer)));
        Assert.All(Delays.Actions, a => Assert.Contains(Format(a.ActionId, DelayDisplayScope.Important, TooltipDisplayMode.Developer), l => l.StartsWith("遅延の測定: 中央値")));
        Assert.Contains("遅延の標準表示: 対象外", Format(CircleOfScorn, DelayDisplayScope.Important, TooltipDisplayMode.Developer));
        Assert.Contains("遅延の標準表示: 被ダメージ軽減、バリア", Format(Bloodwhetting, DelayDisplayScope.Important, TooltipDisplayMode.Developer));
        Assert.Contains("遅延の標準表示: バリア(条件付き)", Format(BrutalShell, DelayDisplayScope.Important, TooltipDisplayMode.Developer));
    }

    /// <summary>どの設定でも、表示する値そのものは同じ。</summary>
    [Fact]
    public void Scope_DoesNotChangeTheText() => Assert.All(ShownByDefault, id =>
        Assert.Equal(Format(id, DelayDisplayScope.AllMeasured, TooltipDisplayMode.Detailed), Format(id, DelayDisplayScope.Important, TooltipDisplayMode.Detailed)));

    [Theory]
    [InlineData(ShieldLob, DelayPriorityCategory.TankRanged)]
    [InlineData(Tomahawk, DelayPriorityCategory.TankRanged)]
    [InlineData(3624u, DelayPriorityCategory.TankRanged)]
    [InlineData(16143u, DelayPriorityCategory.TankRanged)]
    [InlineData(Bulwark, DelayPriorityCategory.DamageTakenDown)]
    [InlineData(25861u, DelayPriorityCategory.DamageTakenDown)]
    [InlineData(Feint, DelayPriorityCategory.EnemyDamageDown)]
    [InlineData(DivineBenison, DelayPriorityCategory.Barrier)]
    [InlineData(HallowedGround, DelayPriorityCategory.Invulnerability)]
    [InlineData(43u, DelayPriorityCategory.Invulnerability)] // ホルムギャング
    [InlineData(3638u, DelayPriorityCategory.Invulnerability)] // リビングデッド
    [InlineData(7388u, DelayPriorityCategory.Barrier)] // シェイクオフ。色分けの分類では回復
    public void Classify_HasOneReason(uint id, DelayPriorityCategory category) =>
        Assert.Equal(category, Assert.Single(Classify(id).Reasons.Select(r => r.Category).Distinct()));

    [Theory]
    [InlineData(CircleOfScorn)]
    [InlineData(FellCleave)]
    [InlineData(Protraction)] // 最大HPと被回復量の上昇だけ
    [InlineData(140u)] // ベネディクション
    [InlineData(125u)] // レイズ
    [InlineData(16461u)] // インターヴィーン
    [InlineData(27u)] // かばう
    public void Classify_ExcludesOtherActions(uint id) => Assert.False(Classify(id).IsImportant);

    /// <summary>ほかの効果もある防御の技は、個々の効果が付く時刻を断定しない。単独の効果の技と攻撃には、この注記を付けない。</summary>
    [Theory]
    [InlineData(Bloodwhetting, true)]
    [InlineData(BrutalShell, true)]
    [InlineData(188u, true)]
    [InlineData(36920u, true)]
    [InlineData(DivineBenison, false)]
    [InlineData(Bulwark, false)]
    [InlineData(Tomahawk, false)]
    [InlineData(CircleOfScorn, false)]
    public void Detailed_NotesUnverifiedEffectTimes(uint id, bool expected)
    {
        bool Has(TooltipDisplayMode mode) => Format(id, DelayDisplayScope.AllMeasured, mode).Any(l => l.Contains("それぞれ付く時刻は未確認"));
        Assert.Equal((false, expected, expected), (Has(TooltipDisplayMode.Normal), Has(TooltipDisplayMode.Detailed), Has(TooltipDisplayMode.Developer)));
    }

    /// <summary>表示しているレベルの説明文で決める。Lv52 でバリアが付くまで、ブルータルシェルは攻撃と回復だけ。</summary>
    [Fact]
    public void Classify_UsesTheDescriptionOfTheLevel()
    {
        var sample = Load("effect_samples_source").Single(s => s.GetProperty("facts").GetProperty("id").GetUInt32() == BrutalShell);
        var text = sample.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!.EnglishDescription;
        DelayPriority At(int level) => Set.Classify(BrutalShell, PotencyParser.Parse(BrutalShell, text, 37, level));

        Assert.False(At(51).IsImportant);
        Assert.True(At(52).IsImportant);
    }

    [Fact]
    public void Classify_WithoutADescription_UsesOnlyTheExceptions()
    {
        Assert.True(Set.Classify(Tomahawk, (PotencyProfile?)null).IsImportant);
        var unknown = Set.Classify(Bloodwhetting, (PotencyProfile?)null);
        Assert.Equal((false, false), (unknown.IsImportant, unknown.IsDescriptionAvailable));
    }

    /// <summary>文書にした一覧が、今の分類と同じこと。</summary>
    [Fact]
    public void ReportedList_MatchesTheClassification()
    {
        var reported = Load("delay_priority").ToDictionary(e => e.GetProperty("id").GetUInt32());
        var expected = Effects.Keys.Where(id => Classify(id).IsImportant).Concat(Delays.Actions.Select(a => a.ActionId)).Distinct();
        Assert.Equal(expected.Order(), reported.Keys.Order());
        Assert.All(reported, p => Assert.Equal(Classify(p.Key).IsImportant, p.Value.GetProperty("isImportant").GetBoolean()));
        Assert.All(
            reported.Values.SelectMany(e => e.GetProperty("reasons").EnumerateArray()), r => Assert.NotEmpty(r.GetProperty("evidence").GetString()!));
    }

    [Fact]
    public void Exceptions_AreValid()
    {
        Assert.Empty(Set.Issues);
        Assert.Equal([22u, 24u, 46u, 3624u, 16143u, 44897u], Set.Entries.Select(e => e.ActionId).Order());
        Assert.NotEmpty(DelayPrioritySet.Parse("{").Issues);
        Assert.NotEmpty(DelayPrioritySet.Parse("""{"schemaVersion":9,"gameVersion":"x","actions":[]}""").Issues);

        var entry = Set.Entries.First();
        var twice = DelayPrioritySet.Parse(JsonSerializer.Serialize(
            new DelayPriorityFile { SchemaVersion = 1, GameVersion = "x", Actions = [entry, entry] }, ActionDiagnostics.JsonOptions));
        Assert.Single(twice.Issues);
        Assert.Empty(twice.Entries);
    }

    /// <summary>診断JSONには、設定に関係なく、標準の表示の対象でない技の値も根拠も出る。</summary>
    [Fact]
    public void Json_KeepsEveryMeasuredValue_WithTheClassification()
    {
        Assert.All(Delays.Actions, a =>
        {
            var json = Json(a.ActionId);
            Assert.Equal(a.MedianMs, json.GetProperty("medianMs").GetDouble());
            Assert.Equal(ShownByDefault.Contains(a.ActionId), json.GetProperty("priority").GetProperty("isImportant").GetBoolean());
        });

        var priority = Json(Bloodwhetting).GetProperty("priority");
        Assert.True(priority.GetProperty("hasUnverifiedEffectTimes").GetBoolean());
        Assert.Equal(["damageTakenDown", "damageTakenDown", "barrier"], priority.GetProperty("reasons").EnumerateArray().Select(r => r.GetProperty("category").GetString()));

        static JsonElement Json(uint id)
        {
            var area = AreaTestData.Resolve(id);
            return JsonDocument.Parse(ActionDiagnostics.ToJson(ActionDiagnostics.Create(
                AreaTestData.GameVersion, "0.0.1.0", "x", AreaTestData.Info(area), area,
                delay: Delays.Resolve(area, AreaTestData.GameVersion), delayPriority: Classify(id)))).RootElement.GetProperty("applicationDelay");
        }
    }

    [Theory]
    [InlineData(2, false, DelayDisplayScope.Hidden)] // 無効にしていた
    [InlineData(2, true, DelayDisplayScope.Important)]
    [InlineData(2, null, DelayDisplayScope.Important)] // 遅延の表示がなかったころの設定
    [InlineData(1, null, DelayDisplayScope.Important)]
    public void Migrate_KeepsADisabledSetting(int version, bool? legacy, DelayDisplayScope expected) =>
        Assert.Equal(expected, DelayDisplayScopes.Migrate(version, legacy, DelayDisplayScope.Important));

    [Theory]
    [InlineData(DelayDisplayScope.Important, DelayDisplayScope.Important)]
    [InlineData(DelayDisplayScope.AllMeasured, DelayDisplayScope.AllMeasured)]
    [InlineData(DelayDisplayScope.Hidden, DelayDisplayScope.Hidden)]
    [InlineData((DelayDisplayScope)9, DelayDisplayScope.Important)]
    public void Migrate_KeepsTheChoice_OnceItExists(DelayDisplayScope saved, DelayDisplayScope expected)
    {
        Assert.Equal(expected, DelayDisplayScopes.Migrate(3, null, saved));
        Assert.Equal(expected, DelayDisplayScopes.Migrate(3, false, saved));
    }

    /// <summary>設定には数値で保存されるので、値を変えない。</summary>
    [Fact]
    public void ScopeValues_AreFixed() =>
        Assert.Equal((0, 1, 2), ((int)DelayDisplayScope.Important, (int)DelayDisplayScope.AllMeasured, (int)DelayDisplayScope.Hidden));

    [Fact]
    public void English_IsSupported()
    {
        Assert.Equal(["Application delay: about 0.71s"], Format(Tomahawk, DelayDisplayScope.Important, english: true));
        Assert.Contains("Delay shown by default: damage reduction; barrier", Format(Bloodwhetting, DelayDisplayScope.Important, TooltipDisplayMode.Developer, english: true));
    }
}
