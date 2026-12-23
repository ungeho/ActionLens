// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;
using ActionLens.Core.Potency;

namespace ActionLens.Core.Tests;

public class EffectTests
{
    /// <summary>tools/ActionEffectReport が出力した、代表的なアクションの説明文。</summary>
    private static readonly Dictionary<uint, (int Job, ActionFacts Facts)> Samples = JsonDocument
        .Parse(DescriptionData.Read("effect_samples_source_2026.11.25.json"))
        .RootElement.GetProperty("actions").EnumerateArray()
        .Select(e => (Job: e.GetProperty("job").GetInt32(), Facts: e.GetProperty("facts").Deserialize<ActionFacts>(ActionDiagnostics.JsonOptions)!))
        .ToDictionary(x => x.Facts.Id);

    private static readonly RangeEffectMap Map = RangeEffectMap.LoadEmbedded();

    private sealed class SampleCatalog : IActionCatalog
    {
        private readonly WhiteMageCatalog whiteMage = new();

        public ActionFacts? Find(uint actionId) =>
            Samples.TryGetValue(actionId, out var sample) ? sample.Facts : whiteMage.Find(actionId);
    }

    private static RangeEffectResolver Resolver(RangeEffectMap? map = null) =>
        new(map ?? Map, new AreaResolver(CorrectionSet.LoadEmbedded()), new PotencyRepository(new SampleCatalog()));

    private static PotencyProfile Profile(uint id, int level = 100) => Samples.TryGetValue(id, out var s)
        ? PotencyParser.Parse(id, s.Facts.EnglishDescription, s.Job, level)
        : WhiteMageCatalog.Parse(id, level);

    private static ActionEffects Resolve(uint id, RangeEffectMap? map = null) =>
        Resolver(map).Resolve(AreaTestData.Resolve(id), Profile(id));

    private static RangeEffectMap EmptyMap => RangeEffectMap.Parse("""{"schemaVersion":2,"actions":[],"followUps":[]}""");

    /// <summary>範囲が1つのアクションの、分類と受ける側。</summary>
    [Theory]
    [InlineData(9, EffectKind.Damage, EffectRecipient.Enemy, EffectCategory.Attack)] // ファストブレード
    [InlineData(7418, EffectKind.DamageOverTime, EffectRecipient.Enemy, EffectCategory.Attack)] // フレイムスロアー
    [InlineData(25874, EffectKind.Damage, EffectRecipient.Enemy, EffectCategory.Attack)] // マクロコスモス
    [InlineData(16003, EffectKind.Damage, EffectRecipient.Enemy, EffectCategory.Attack)] // スタンダードフィニッシュ(バフは本人とパートナーだけ)
    [InlineData(16534, EffectKind.Heal, EffectRecipient.Ally, EffectCategory.Recovery)] // ハート・オブ・ラプチャー
    [InlineData(137, EffectKind.HealOverTime, EffectRecipient.Ally, EffectCategory.Recovery)] // リジェネ
    [InlineData(3569, EffectKind.HealOverTime, EffectRecipient.Ally, EffectCategory.Recovery)] // アサイラム
    [InlineData(125, EffectKind.Resurrection, EffectRecipient.Ally, EffectCategory.Recovery)] // レイズ
    [InlineData(7568, EffectKind.StatusRemoval, EffectRecipient.Ally, EffectCategory.Recovery)] // エスナ
    [InlineData(7562, EffectKind.MpRestore, EffectRecipient.Self, EffectCategory.Recovery)] // ルーシッドドリーム
    [InlineData(158, EffectKind.MpRestore, EffectRecipient.Self, EffectCategory.Recovery)] // マナフォント
    [InlineData(2241, EffectKind.Barrier, EffectRecipient.Self, EffectCategory.Recovery)] // 残影
    [InlineData(65, EffectKind.HealingReceivedUp, EffectRecipient.Ally, EffectCategory.Recovery)] // マントラ
    [InlineData(3587, EffectKind.HealingPotencyUp, EffectRecipient.Self, EffectCategory.Recovery)] // 転化
    [InlineData(3585, EffectKind.Barrier, EffectRecipient.Ally, EffectCategory.Recovery)] // 展開戦術
    [InlineData(16160, EffectKind.DamageTakenDown, EffectRecipient.Ally, EffectCategory.Mitigation)] // ハート・オブ・ライト
    [InlineData(11417, EffectKind.DamageTakenDown, EffectRecipient.Self, EffectCategory.Mitigation)] // マイティガード(自分の与ダメージ低下は数えない)
    [InlineData(44, EffectKind.DamageTakenDown, EffectRecipient.Self, EffectCategory.Mitigation)] // ヴェンジェンス(反撃は条件付き)
    [InlineData(23273, EffectKind.DamageTakenDown, EffectRecipient.Self, EffectCategory.Mitigation)] // 玄結界
    [InlineData(25868, EffectKind.DamageTakenDown, EffectRecipient.Ally, EffectCategory.Mitigation)] // 疾風怒濤の計
    [InlineData(7535, EffectKind.EnemyDamageDown, EffectRecipient.Enemy, EffectCategory.Mitigation)] // リプライザル
    [InlineData(7549, EffectKind.EnemyDamageDown, EffectRecipient.Enemy, EffectCategory.Mitigation)] // 牽制
    [InlineData(22, EffectKind.AvoidanceUp, EffectRecipient.Self, EffectCategory.Mitigation)] // ブルワーク
    [InlineData(30, EffectKind.Invulnerability, EffectRecipient.Self, EffectCategory.Mitigation)] // インビンシブル
    [InlineData(27, EffectKind.Cover, EffectRecipient.Ally, EffectCategory.Mitigation)] // かばう
    [InlineData(7548, EffectKind.KnockbackImmunity, EffectRecipient.Self, EffectCategory.Mitigation)] // アームズレングス
    [InlineData(7559, EffectKind.CastProtection, EffectRecipient.Self, EffectCategory.Mitigation)] // 堅実魔
    [InlineData(34675, EffectKind.DamageUp, EffectRecipient.Ally, EffectCategory.AttackSupport)] // イマジンスカイ
    [InlineData(3557, EffectKind.CriticalHitUp, EffectRecipient.Ally, EffectCategory.AttackSupport)] // バトルリタニー
    [InlineData(11421, EffectKind.EnemyVulnerabilityUp, EffectRecipient.Enemy, EffectCategory.AttackSupport)] // 不思議な光
    [InlineData(7540, EffectKind.Stun, EffectRecipient.Enemy, EffectCategory.Disruption)] // ロウブロウ
    [InlineData(7538, EffectKind.Interrupt, EffectRecipient.Enemy, EffectCategory.Disruption)] // インタージェクト
    [InlineData(7553, EffectKind.Bind, EffectRecipient.Enemy, EffectCategory.Disruption)] // フットグレイズ
    [InlineData(7554, EffectKind.Heavy, EffectRecipient.Enemy, EffectCategory.Disruption)] // レッググレイズ
    [InlineData(25880, EffectKind.Sleep, EffectRecipient.Enemy, EffectCategory.Disruption)] // スリプル
    [InlineData(11412, EffectKind.Stun, EffectRecipient.Enemy, EffectCategory.Disruption)] // スティッキータン(本文は引き寄せだけ)
    [InlineData(46751, EffectKind.Cover, EffectRecipient.Ally, EffectCategory.Mitigation)] // ひきつけろ(敵を対象に選ぶ)
    [InlineData(24285, EffectKind.Heal, EffectRecipient.SpecificAlly, EffectCategory.Recovery)] // カルディア
    [InlineData(24294, EffectKind.HealingPotencyUp, EffectRecipient.Self, EffectCategory.Recovery)] // ソーテリア
    [InlineData(18302, EffectKind.EnemyBuffRemoval, EffectRecipient.Enemy, EffectCategory.Disruption)] // 怪音波
    public void SingleCategory(uint id, EffectKind kind, EffectRecipient recipient, EffectCategory category)
    {
        var effects = Resolve(id);
        var range = Assert.Single(effects.Ranges);
        Assert.Equal([category], range.Categories);
        Assert.Contains(range.Effects, e => (e.Kind, e.Recipient, e.IsRadiusUnverified) == (kind, recipient, false));
        Assert.Null(effects.FollowUp);
    }

    /// <summary>同じ範囲に及ぶ、違う分類の効果。本文の効果が先になる。</summary>
    [Theory]
    [InlineData(25860, new[] { EffectCategory.Attack, EffectCategory.Disruption })] // ホーリガ
    [InlineData(3571, new[] { EffectCategory.Attack, EffectCategory.Recovery })] // アサイズ
    [InlineData(7439, new[] { EffectCategory.Attack, EffectCategory.Recovery })] // アーサリースター
    [InlineData(8324, new[] { EffectCategory.Attack, EffectCategory.Recovery })] // ステラデトネーション
    [InlineData(24379, new[] { EffectCategory.Attack, EffectCategory.AttackSupport })] // ワーラル・オブ・デス
    [InlineData(36958, new[] { EffectCategory.Attack, EffectCategory.AttackSupport })] // 百雷銃
    [InlineData(188, new[] { EffectCategory.Mitigation, EffectCategory.Recovery })] // 野戦治療の陣
    [InlineData(24298, new[] { EffectCategory.Mitigation, EffectCategory.Recovery })] // ケーラコレ
    [InlineData(7531, new[] { EffectCategory.Mitigation, EffectCategory.Recovery })] // ランパート
    [InlineData(805, new[] { EffectCategory.Recovery, EffectCategory.Mitigation })] // フェイイルミネーション
    [InlineData(24310, new[] { EffectCategory.Recovery, EffectCategory.Mitigation })] // ホーリズム
    [InlineData(7389, new[] { EffectCategory.AttackSupport, EffectCategory.Mitigation })] // 原初の解放
    [InlineData(44899, new[] { EffectCategory.Mitigation, EffectCategory.Attack })] // シードサワー
    [InlineData(11388, new[] { EffectCategory.Disruption, EffectCategory.Attack, EffectCategory.Mitigation })] // 臭い息
    public void Compound_KeepsEveryCategory(uint id, EffectCategory[] categories) =>
        Assert.Equal(categories, Assert.Single(Resolve(id).Ranges).Categories);

    /// <summary>範囲に及ぶ根拠がない効果は、理由を付けて外す。見つけた効果としては残す。</summary>
    [Theory]
    [InlineData(16003, EffectKind.DamageUp, ExclusionReason.OtherRecipient)] // スタンダードフィニッシュ
    [InlineData(7548, EffectKind.Slow, ExclusionReason.OtherRecipient)] // アームズレングス(攻撃してきた敵だけ)
    [InlineData(44, EffectKind.Damage, ExclusionReason.Conditional)] // ヴェンジェンス
    [InlineData(7433, EffectKind.Heal, ExclusionReason.Conditional)] // インドゥルゲンティア
    [InlineData(3561, EffectKind.StatusImmunity, ExclusionReason.Conditional)] // 時神のピーアン
    public void UnsupportedEffects_AreExcludedWithAReason(uint id, EffectKind kind, ExclusionReason reason)
    {
        var effects = Resolve(id);
        var range = Assert.Single(effects.Ranges);
        Assert.Contains(new ExcludedEffect(kind, reason), range.Excluded);
        Assert.DoesNotContain(range.Effects, e => e.Kind == kind);
        Assert.Contains(effects.Detected, d => d.Kind == kind);
    }

    [Fact]
    public void DifferentRadiusInTheText_IsExcluded()
    {
        var profile = PotencyParser.Parse(
            16160,
            "Reduces magic damage taken by self and nearby party members by 10%.\nAdditional Effect: Restores HP of all party members within 5 yalms",
            37,
            100);
        var range = Assert.Single(Resolver().Resolve(AreaTestData.Resolve(16160), profile).Ranges);
        Assert.Equal([EffectCategory.Mitigation], range.Categories);
        Assert.Contains(new ExcludedEffect(EffectKind.Heal, ExclusionReason.DifferentRadius), range.Excluded);
    }

    /// <summary>条件付きの効果しかなければ、それを示し、決め方も区別する。</summary>
    [Fact]
    public void OnlyConditionalEffects_AreMarked()
    {
        var range = Assert.Single(Resolve(11418).Ranges); // アイススパイク
        Assert.Equal((EffectCategory.Attack, RangeEffectBasis.ConditionalOnly), (range.Categories.Single(), range.Basis));
    }

    /// <summary>種類と発生位置が同じでも、受ける側は区別する。</summary>
    [Fact]
    public void RecipientIsIndependentOfKindAndOrigin()
    {
        var reprisal = Assert.Single(Resolve(7535).Ranges);
        var samba = Assert.Single(Resolve(16012).Ranges); // 守りのサンバ
        Assert.Equal(reprisal.Categories, samba.Categories);
        Assert.True(reprisal.Affects(EffectRecipient.Enemy) && !reprisal.Affects(EffectRecipient.Ally));
        Assert.True(samba.Affects(EffectRecipient.Ally) && !samba.Affects(EffectRecipient.Enemy));
    }

    /// <summary>複数の範囲は、対応データだけで決める。</summary>
    [Theory]
    [InlineData(24318, "primary", EffectKind.Damage, "heal", EffectKind.Heal)] // プネウマ
    [InlineData(34681, "primary", EffectKind.Damage, "heal", EffectKind.Heal)] // スタープリズム
    [InlineData(16004, "primary", EffectKind.Damage, "party-buff", EffectKind.DamageUp)] // テクニカルフィニッシュ
    [InlineData(3613, "primary", EffectKind.DamageTakenDown, "wheel", EffectKind.HealOverTime)] // 運命の輪
    [InlineData(16536, "primary", EffectKind.HealingPotencyUp, "mitigation", EffectKind.DamageTakenDown)] // テンパランス
    [InlineData(16015, "primary", EffectKind.Heal, "partner", EffectKind.Heal)] // 癒やしのワルツ
    [InlineData(24404, "primary", EffectKind.Barrier, "crest-of-time-returned", EffectKind.HealOverTime)] // アルケインクレスト
    public void MultipleRanges_HaveTheirOwnEffects(uint id, string key1, EffectKind kind1, string key2, EffectKind kind2)
    {
        var ranges = Resolve(id).Ranges;
        Assert.Equal([(key1, kind1), (key2, kind2)], ranges.Select(r => (r.Key, r.Effects.Single().Kind)));
        Assert.All(ranges, r => Assert.Equal(RangeEffectBasis.Mapped, r.Basis));

        // 対応データがなければ、効果が分かっていても推測しない。
        var unmapped = Resolve(id, EmptyMap);
        Assert.NotEmpty(unmapped.Detected);
        Assert.All(unmapped.Ranges, r => Assert.Equal((EffectCategory.Unknown, RangeEffectBasis.Unmapped), (r.Categories.Single(), r.Basis)));
    }

    [Theory]
    [InlineData(155, RangeEffectBasis.NoEffect)] // エーテリアルステップ
    [InlineData(69, RangeEffectBasis.NoEffect)] // 踏鳴(後続の名称がない)
    [InlineData(7557, RangeEffectBasis.SingleRange)] // プロトン(移動速度だけ)
    public void Unclassifiable_IsUnknown(uint id, RangeEffectBasis basis)
    {
        var effects = Resolve(id);
        var range = Assert.Single(effects.Ranges);
        Assert.Equal((EffectCategory.Unknown, basis), (range.Categories.Single(), range.Basis));
        Assert.Null(effects.FollowUp);
    }

    [Fact]
    public void WithoutDescription_EverythingIsUnknown()
    {
        var effects = Resolver().Resolve(AreaTestData.Resolve(24318), null);
        Assert.Equal(2, effects.Ranges.Count);
        Assert.All(effects.Ranges, r => Assert.Equal((EffectCategory.Unknown, RangeEffectBasis.NoDescription), (r.Categories.Single(), r.Basis)));
    }

    /// <summary>説明文が変わり、対応データの効果がなくなったら使わない。</summary>
    [Fact]
    public void MappingWithoutEvidence_IsNotUsed()
    {
        var effects = Resolver().Resolve(
            AreaTestData.Resolve(24318), PotencyParser.Parse(24318, "Delivers an attack with a potency of 100.", 40, 100));
        Assert.Equal([EffectCategory.Attack, EffectCategory.Unknown], effects.Ranges.Select(r => r.Categories.Single()));
        Assert.Equal(RangeEffectBasis.Unmapped, effects.Ranges[1].Basis);
    }

    /// <summary>エウクラシアは、後続の攻撃と回復の性質だけを示し、自身の範囲には何も割り当てない。</summary>
    [Fact]
    public void Eukrasia_ShowsTheNatureOfItsFollowUps()
    {
        var effects = Resolve(24290);
        Assert.Equal((RangeEffectBasis.FollowUp, 0), (Assert.Single(effects.Ranges).Basis, effects.Ranges[0].Effects.Count));
        Assert.Equal(FollowUpRelation.Enables, effects.FollowUp!.Relation);
        Assert.Equal([EffectCategory.Attack, EffectCategory.Recovery], effects.FollowUp.Categories.Order());

        // レベル100の説明文にあるものだけ。下位の Dosis(24293)と Prognosis(24292)は含まない。
        Assert.Equal(new uint[] { 24291, 24314, 37032, 37034 }, effects.FollowUp.ActionIds.Order());

        // 根拠となる文言がなければ、後続を推測しない。
        var changed = Resolver().Resolve(AreaTestData.Resolve(24290), PotencyParser.Parse(24290, "Augments certain spells.", 40, 100));
        Assert.Null(changed.FollowUp);
        Assert.Equal([EffectCategory.Unknown], changed.Ranges.Single().Categories);
    }

    /// <summary>名称、または付与する状態と後続の使用条件でつながる後続。</summary>
    [Theory]
    [InlineData(52, new uint[] { 16463, 16465 }, new[] { EffectCategory.Attack })] // ウォークライ
    [InlineData(16013, new uint[] { 15991, 16009 }, new[] { EffectCategory.Attack })] // フラリッシュ(後続の一部だけをサンプルに持つ)
    [InlineData(25831, new uint[] { 16514, 16515, 16517 }, new[] { EffectCategory.Attack, EffectCategory.Recovery })] // サモン・フェニックス
    [InlineData(16545, new uint[] { 16548 }, new[] { EffectCategory.Recovery })] // サモン・セラフィム
    [InlineData(34674, new uint[] { 34678 }, new[] { EffectCategory.Attack })] // イマジンハンマー
    [InlineData(35348, new uint[] { 34674 }, new[] { EffectCategory.Attack })] // イマジンウェポン(2段先の攻撃)
    public void FollowUps_AreResolvedFromNamesAndStatuses(uint id, uint[] actionIds, EffectCategory[] categories)
    {
        var followUp = Resolve(id).FollowUp!;
        Assert.All(actionIds, a => Assert.Contains(a, Map.FindFollowUp(id)!.Targets.Select(t => t.ActionId)));
        Assert.Equal(actionIds, followUp.ActionIds.Order());
        Assert.Equal(categories, followUp.Categories);
    }

    /// <summary>武器スキルを当てたときの MP 回復を、ブラッドウェポンとブラッドデリリアムで同じように扱う。</summary>
    [Theory]
    [InlineData(100, new uint[] { 36928, 36931 })]
    [InlineData(80, new uint[] { 7391, 7392 })]
    public void Delirium_KeepsItsMpRecovery(int level, uint[] actionIds)
    {
        var delirium = Resolver().Resolve(AreaTestData.Resolve(7390), Profile(7390, level));
        Assert.Equal(actionIds, delirium.FollowUp!.ActionIds.Order());
        Assert.Equal([EffectCategory.Attack, EffectCategory.Recovery], delirium.FollowUp.Categories);

        // 直接の回復とも、後続の効果とも混同しない。
        Assert.Equal([EffectKind.Damage], delirium.FollowUp.Kinds);
        Assert.Equal([EffectKind.MpRestore, EffectKind.ResourceGain], delirium.FollowUp.ConditionalKinds);
        Assert.DoesNotContain(delirium.Detected, d => d.Kind == EffectKind.Heal);

        var weapon = Assert.Single(Resolver().Resolve(AreaTestData.Resolve(3625), Profile(3625, 60)).Ranges);
        Assert.Equal((EffectCategory.Recovery, RangeEffectBasis.ConditionalOnly), (weapon.Categories.Single(), weapon.Basis));
    }

    /// <summary>MP の回復、MP の消費軽減、固有リソースの獲得を、別の種類として扱う。</summary>
    [Theory]
    [InlineData(7562, EffectKind.MpRestore, EffectCategory.Recovery, true)] // ルーシッドドリーム
    [InlineData(7430, EffectKind.MpCostDown, EffectCategory.Recovery, true)] // シンエアー
    [InlineData(7495, EffectKind.ResourceGain, EffectCategory.Unknown, false)] // 葉隠
    [InlineData(24309, EffectKind.ResourceGain, EffectCategory.Unknown, false)] // リゾーマタ
    public void MpAndResources_AreDistinguished(uint id, EffectKind kind, EffectCategory category, bool isMpSupport)
    {
        var range = Assert.Single(Resolve(id).Ranges);
        Assert.Equal([new AssignedEffect(kind, EffectRecipient.Self)], range.Effects);
        Assert.Equal((category, RangeEffectBasis.SingleRange), (range.Categories.Single(), range.Basis));
        Assert.Equal(isMpSupport, EffectCategories.IsMpSupport(kind));
    }

    /// <summary>踊り子のステップは灰色のまま。ただし、効果が見つからないものとは区別する。</summary>
    [Fact]
    public void DancerSteps_AreIntentionallyPlain()
    {
        Assert.Equal(new uint[] { 15999, 16000, 16001, 16002 }, Map.IntentionallyPlain.Select(p => p.ActionId).Order());
        foreach (var id in new uint[] { 16000, 16001 })
        {
            var effects = Resolve(id);
            var range = Assert.Single(effects.Ranges);
            Assert.Equal((EffectCategory.Unknown, RangeEffectBasis.IntentionallyPlain), (range.Categories.Single(), range.Basis));
            Assert.Null(effects.FollowUp);
        }
    }

    /// <summary>自分の魔法だけの詠唱短縮を、範囲内の味方への効果にしない。</summary>
    [Fact]
    public void OwnSpeedUp_IsNotSharedWithAllies()
    {
        var range = Assert.Single(Resolve(34675).Ranges); // イマジンスカイ
        Assert.Equal([new AssignedEffect(EffectKind.DamageUp, EffectRecipient.Ally)], range.Effects);
        Assert.Contains(new ExcludedEffect(EffectKind.SpeedUp, ExclusionReason.OtherRecipient), range.Excluded);
    }

    /// <summary>リキャストの記載と同じ行にある、次の詠唱の短縮を見落とさない。</summary>
    [Fact]
    public void SpeedUpInAResourceLine_IsDetected()
    {
        var range = Assert.Single(Resolve(24401).Ranges); // ヘルズイングレス
        Assert.Equal((EffectCategory.AttackSupport, RangeEffectBasis.ConditionalOnly), (range.Categories.Single(), range.Basis));
    }

    [Theory]
    [InlineData("Augments Eukrasian Prognosis II.", "Eukrasian Prognosis", false)]
    [InlineData("Augments Eukrasian Prognosis II.", "Eukrasian Prognosis II", true)]
    [InlineData("Augments Eukrasian Prognosis.", "Eukrasian Prognosis", true)]
    [InlineData("Augments Eukrasian Dosis III.", "Eukrasian Dosis II", false)]
    public void Evidence_DistinguishesRomanNumerals(string description, string evidence, bool expected) =>
        Assert.Equal(expected, RangeEffectResolver.MentionsEvidence(PotencyParser.Parse(1, description, 40, 100), evidence));

    [Theory]
    [InlineData("Increases damage dealt when under an effect that raises something.")]
    [InlineData("Additional Effect: Increases enmity")]
    [InlineData("Grants Galvanize to target.")] // 状態の名前だけからは推測しない
    public void NotAnEffect(string description) =>
        Assert.Empty(EffectClassifier.Detect(PotencyParser.Parse(1, description, 24, 100)));

    [Fact]
    public void EveryKind_HasACategory_ExceptMovementSpeedResourcesAndEnmity()
    {
        var unknown = Enum.GetValues<EffectKind>().Where(k => EffectCategories.Of(k) == EffectCategory.Unknown);
        Assert.Equal([EffectKind.MovementSpeedUp, EffectKind.ResourceGain], unknown.Where(k => !EffectCategories.IsEnmity(k)));
        Assert.Equal(4, unknown.Count(EffectCategories.IsEnmity));
        Assert.Equal([EffectCategory.Unknown], EffectCategories.Of(Array.Empty<EffectKind>()));
        Assert.Equal([EffectCategory.Attack], EffectCategories.Of([EffectKind.MovementSpeedUp, EffectKind.Damage, EffectKind.DamageOverTime]));
    }

    [Theory]
    [InlineData(EffectCategory.Attack, 0xEAB35B)]
    [InlineData(EffectCategory.AttackSupport, 0xF08D77)]
    [InlineData(EffectCategory.Recovery, 0x65C9F5)]
    [InlineData(EffectCategory.Mitigation, 0x7995F5)]
    [InlineData(EffectCategory.Disruption, 0xD19BEC)]
    [InlineData(EffectCategory.Unknown, 0xA3A3A3)]
    public void Palette_MatchesTheSpecification(EffectCategory category, int rgb)
    {
        Assert.Equal(rgb, (int)EffectPalette.Rgb(category));
        Assert.Equal(0.5f, EffectPalette.Color(category, 0.5f).W);
    }

    [Fact]
    public void EmbeddedMap_IsValid_AndMatchesTheAreas()
    {
        Assert.Empty(Map.Issues);
        Assert.All(Map.Mappings, m => Assert.Equal(
            AreaTestData.Resolve(m.ActionId).Effects.Select(e => e.Key).Order(), m.Ranges.Select(r => r.Key).Order()));
        Assert.All(Map.FollowUps.SelectMany(f => f.Targets), t => Assert.Contains(t.ActionId, AreaTestData.Dataset.Keys));

        // 複数の範囲を持つものは、すべて対応データにある。
        var multiple = AreaTestData.Dataset.Keys.Where(id => AreaTestData.Resolve(id).Effects.Count > 1);
        Assert.All(multiple, id => Assert.NotNull(Map.Find(id)));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"schemaVersion":1,"actions":[],"followUps":[]}""")]
    [InlineData("""{"schemaVersion":2,"actions":[{"actionId":1,"nameJa":"","nameEn":"","ranges":[{"key":"primary","kinds":["typo"]}],"reason":"","gameVersion":""}],"followUps":[]}""")]
    public void BrokenMap_IsReported_NotThrown(string json)
    {
        var map = RangeEffectMap.Parse(json);
        Assert.Single(map.Issues);
        Assert.Empty(map.Mappings);
        Assert.Empty(map.FollowUps);
    }

    [Theory]
    [InlineData("""[]""", "1つも登録されていない")]
    [InlineData("""[{"actionId":1,"evidence":"x"}]""", "自分自身")]
    [InlineData("""[{"actionId":2,"evidence":"x"},{"actionId":3,"evidence":" "}]""", "3 の根拠がない")]
    public void BrokenFollowUp_IsReportedWithItsCause(string targets, string cause)
    {
        var map = RangeEffectMap.Parse(
            $$"""{"schemaVersion":2,"actions":[],"followUps":[{"actionId":1,"nameJa":"","nameEn":"","relation":"becomes","targets":{{targets}},"gameVersion":""}]}""");
        Assert.Contains(cause, Assert.Single(map.Issues));
        Assert.Empty(map.FollowUps);
    }

    /// <summary>2026-12-20 に、後続アクションが空のデータを含む途中のビルドで警告が出た。</summary>
    [Theory]
    [InlineData(37019, new uint[] { 37023, 37026 }, new[] { EffectCategory.AttackSupport })] // プレイI
    [InlineData(37020, new uint[] { 37024, 37027 }, new[] { EffectCategory.Recovery, EffectCategory.Mitigation })] // プレイII
    [InlineData(37021, new uint[] { 37025, 37028 }, new[] { EffectCategory.Recovery })] // プレイIII
    public void Play_ResolvesBothCards(uint id, uint[] cards, EffectCategory[] categories)
    {
        var mapping = Map.FindFollowUp(id)!;
        Assert.Equal(cards, mapping.Targets.Select(t => t.ActionId));
        Assert.All(mapping.Targets, t => Assert.False(string.IsNullOrWhiteSpace(t.Evidence)));

        // 習得したレベルでも、説明文の根拠が見つかり、同じ結果になる。
        foreach (var level in new[] { Samples[id].Facts.RequiredLevel, 100 })
        {
            var followUp = Resolver().Resolve(AreaTestData.Resolve(id), Profile(id, level)).FollowUp!;
            Assert.Equal(cards, followUp.ActionIds);
            Assert.Equal(categories, followUp.Categories);
        }
    }

    /// <summary>回復は十字、バリアは中が空の盾、両方なら十字の入った盾。どれも水色で、防御の青い盾とは別。</summary>
    [Theory]
    [InlineData(EffectKind.Heal, null, true, false)]
    [InlineData(EffectKind.HealOverTime, null, true, false)]
    [InlineData(EffectKind.Barrier, null, false, true)]
    [InlineData(EffectKind.Heal, EffectKind.Barrier, true, true)]
    [InlineData(EffectKind.HealingReceivedUp, null, false, false)]
    [InlineData(EffectKind.StatusRemoval, null, false, false)]
    [InlineData(EffectKind.DamageTakenDown, null, false, false)]
    [InlineData(EffectKind.DamageTakenDown, EffectKind.Barrier, false, true)]
    public void HealingAndBarrier_HaveDifferentMarks(EffectKind first, EffectKind? second, bool cross, bool shield)
    {
        List<AssignedEffect> assigned = [new(first, EffectRecipient.Ally)];
        if (second is { } kind)
        {
            assigned.Add(new(kind, EffectRecipient.Ally));
        }

        // メディカ(円)、ケアル(単体)、マバリア(自分)。
        foreach (var id in new uint[] { 124, 120, 157 })
        {
            var area = AreaTestData.Resolve(id);
            var figure = AreaFigureBuilder.Build(area, new([], [new(area.Primary.Key, assigned, RangeEffectBasis.SingleRange, [])]))!;
            var solids = figure.Elements.OfType<FigureSolid>().ToList();
            var symbols = figure.Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Symbol).ToList();
            Assert.Equal((cross ? 2 : 0, shield ? 1 : 0), (solids.Count, symbols.Count));
            Assert.All(solids, s => Assert.Equal(EffectCategory.Recovery, s.Category));
            Assert.All(symbols, s => Assert.Equal((EffectCategory.Recovery, false), (s.Category, s.Dashed)));
        }
    }

    /// <summary>主な範囲には含めず、相手と、いつ出るかを分けて持つ。</summary>
    [Theory]
    [InlineData(37011, EffectKind.HealOverTime, EffectRecipient.Ally, EffectTrigger.Delayed)] // ディヴァインカレス
    [InlineData(7433, EffectKind.Heal, EffectRecipient.Ally, EffectTrigger.Conditional)] // インドゥルゲンティア
    [InlineData(42, EffectKind.Heal, EffectRecipient.Self, EffectTrigger.Combo)] // シュトルムヴィント
    [InlineData(3632, EffectKind.Heal, EffectRecipient.Self, EffectTrigger.Combo)] // ソウルイーター
    [InlineData(15, EffectKind.MpRestore, EffectRecipient.Self, EffectTrigger.Combo)] // ライオットソード
    [InlineData(16457, EffectKind.MpRestore, EffectRecipient.Self, EffectTrigger.Combo)] // プロミネンス
    [InlineData(16139, EffectKind.Barrier, EffectRecipient.Self, EffectTrigger.Combo)] // ブルータルシェル
    [InlineData(3641, EffectKind.Heal, EffectRecipient.Self, EffectTrigger.OnUse)] // アビサルドレイン
    [InlineData(3641, EffectKind.MpRestore, EffectRecipient.Self, EffectTrigger.OnUse)]
    [InlineData(24298, EffectKind.MpRestore, EffectRecipient.Self, EffectTrigger.OnUse)] // ケーラコレ
    [InlineData(3541, EffectKind.Heal, EffectRecipient.Self, EffectTrigger.Conditional)] // クレメンシー
    [InlineData(24283, EffectKind.Heal, EffectRecipient.SpecificAlly, EffectTrigger.Conditional)] // ドシス(カルディアの相手)
    [InlineData(25874, EffectKind.Heal, EffectRecipient.Ally, EffectTrigger.Delayed)] // マクロコスモス
    [InlineData(16559, EffectKind.Barrier, EffectRecipient.Unspecified, EffectTrigger.Conditional)] // ニュートラルセクト
    [InlineData(23272, EffectKind.HealOverTime, EffectRecipient.Ally, EffectTrigger.Conditional)] // 天使のおやつ
    public void Supplements_KeepTheirRecipientAndTrigger(uint id, EffectKind kind, EffectRecipient recipient, EffectTrigger trigger)
    {
        var effects = Resolve(id);
        Assert.Contains(new SupplementalEffect(kind, recipient, trigger), effects.Supplements!);
        Assert.DoesNotContain(effects.Ranges, r => r.Effects.Any(e => e.Kind == kind && e.Recipient == recipient));
    }

    [Theory]
    [InlineData(9)] // ファストブレード
    [InlineData(124)] // メディカ
    [InlineData(185)] // 鼓舞激励の策(クリティカル時のバリアは、主なバリアと同じ種類)
    [InlineData(16015)] // 癒やしのワルツ(パートナーの回復は、2つ目の範囲)
    [InlineData(3625)] // ブラッドウェポン(主な効果)
    [InlineData(7390)] // 準備アクション
    public void Supplements_AreNotDuplicated(uint id) => Assert.Empty(Resolve(id).Supplements!);

    /// <summary>主な効果でも、後で、または条件を満たしたときに出るなら、即時と同じ記号にしない。</summary>
    [Theory]
    [InlineData(124, EffectKind.Heal, EffectTrigger.OnUse)] // メディカ
    [InlineData(3569, EffectKind.HealOverTime, EffectTrigger.OnUse)] // アサイラム
    [InlineData(25862, EffectKind.Heal, EffectTrigger.Conditional)] // リタージー・オブ・ベル
    [InlineData(7439, EffectKind.Heal, EffectTrigger.Delayed)] // アーサリースター
    [InlineData(7434, EffectKind.Heal, EffectTrigger.Delayed)] // 深謀遠慮の策
    [InlineData(25873, EffectKind.Heal, EffectTrigger.Delayed)] // エクザルテーション
    [InlineData(24305, EffectKind.Barrier, EffectTrigger.OnUse)] // ハイマ
    [InlineData(24305, EffectKind.Heal, EffectTrigger.Delayed)]
    [InlineData(24404, EffectKind.HealOverTime, EffectTrigger.Conditional)] // アルケインクレスト
    [InlineData(83, EffectKind.Heal, EffectTrigger.Conditional)] // ライフサージ
    [InlineData(3612, EffectKind.Heal, EffectTrigger.Conditional)] // シナストリー
    [InlineData(7542, EffectKind.Heal, EffectTrigger.Conditional)] // ブラッドバス
    [InlineData(16464, EffectKind.Barrier, EffectTrigger.OnUse)] // 原初の猛り
    [InlineData(16464, EffectKind.Heal, EffectTrigger.Conditional)]
    public void AssignedEffects_KeepTheirTrigger(uint id, EffectKind kind, EffectTrigger trigger)
    {
        var assigned = Resolve(id).Ranges.SelectMany(r => r.Effects).Where(e => e.Kind == kind).ToList();
        Assert.NotEmpty(assigned);
        Assert.All(assigned, e => Assert.Equal(trigger, e.Trigger));
    }

    /// <summary>条件や時間差のある効果だけを、破線ではない小さな円で囲む。</summary>
    [Theory]
    [InlineData(3569, 0)] // アサイラム
    [InlineData(25862, 1)] // リタージー・オブ・ベル
    [InlineData(37011, 1)]
    [InlineData(7433, 1)]
    [InlineData(15, 1)]
    [InlineData(16139, 2)] // ブルータルシェル(回復とバリア)
    [InlineData(3641, 0)]
    [InlineData(3638, 1)] // リビングデッド
    [InlineData(3625, 1)] // ブラッドウェポン
    [InlineData(7562, 0)] // ルーシッドドリーム
    public void OnlyConditionalOrDelayedEffects_AreRinged(uint id, int count)
    {
        var rings = Figure(id).Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Trigger).ToList();
        Assert.Equal(count, rings.Count);
        Assert.All(rings, r => Assert.False(r.Dashed));
    }

    /// <summary>付随効果を加えても、主な範囲の色、破線、種類、相手の印は変わらない。</summary>
    [Fact]
    public void Supplements_DoNotChangeTheRange()
    {
        foreach (var id in AreaTestData.Dataset.Keys.Where(Samples.ContainsKey))
        {
            var effects = Resolve(id);
            if (effects.Supplements is not { Count: > 0 })
            {
                continue;
            }

            var with = AreaFigureBuilder.Build(AreaTestData.Resolve(id), effects)!;
            var without = AreaFigureBuilder.Build(AreaTestData.Resolve(id), effects with { Supplements = [] })!;
            Assert.Equal(without.Kind, with.Kind);

            // 空きがないために省かれた付随効果はない。
            Assert.All(effects.Supplements, s => Assert.True(
                AreaFigureBuilder.Build(AreaTestData.Resolve(id), effects with { Supplements = effects.Supplements.Where(x => x != s).ToList() })!.Elements.Count < with.Elements.Count, $"{id}: {s}"));
            Assert.Equal(Outlines(without).Select(s => (s.Category, s.Dashed)), Outlines(with).Select(s => (s.Category, s.Dashed)));
            Assert.Equal(without.Elements.OfType<FigureMarker>().Count(m => m.Role == MarkerRole.Position), with.Elements.OfType<FigureMarker>().Count(m => m.Role == MarkerRole.Position));
        }
    }

    /// <summary>範囲のあるアクションのすべてで、付随効果の記号が、範囲の輪郭、位置の印、補助線、ほかの記号と重ならない。</summary>
    [Theory]
    [InlineData(EffectRecipient.Self, false)]
    [InlineData(EffectRecipient.SpecificAlly, false)]
    [InlineData(EffectRecipient.Self, true)]
    [InlineData(EffectRecipient.SpecificAlly, true)]
    public void SupplementMarks_OverlapNothing(EffectRecipient recipient, bool withMp)
    {
        List<SupplementalEffect> supplements = [new(EffectKind.Heal, recipient, EffectTrigger.Combo)];
        if (withMp)
        {
            supplements.Add(new(EffectKind.MpRestore, EffectRecipient.Self, EffectTrigger.Combo));
        }

        List<string> problems = [];
        var count = 0;
        foreach (var id in AreaTestData.Dataset.Keys)
        {
            var area = AreaTestData.Resolve(id);
            var enemy = area.Raw.CanTargetHostile;
            AssignedEffect main = enemy ? new(EffectKind.Damage, EffectRecipient.Enemy) : new(EffectKind.Barrier, EffectRecipient.Ally);
            var figure = AreaFigureBuilder.Build(area, new([], area.Effects.Select(e => new RangeEffect(e.Key, [main], RangeEffectBasis.Mapped, [])).ToList(), Supplements: supplements));

            // 2か所で発生するもの(癒やしのワルツ)には、空きがないので付けない。
            if (figure == null || area.Effects.Any(e => e.Origin == EffectOrigin.LinkedAlly))
            {
                continue;
            }

            count++;
            problems.AddRange(Overlaps(figure, supplements.Count).Select(p => $"{id}: {p}"));
        }

        Assert.True(count > 1000);
        Assert.True(problems.Count == 0, string.Join('\n', problems.Take(20)));
    }

    /// <summary>実際の効果の組み合わせでも重ならない。</summary>
    [Fact]
    public void RingedMarks_OverlapNothing_InTheSamples()
    {
        var problems = AreaTestData.Dataset.Keys.Where(Samples.ContainsKey).Concat([37011u, 7433u, 25862u, 3569u])
            .SelectMany(id => Overlaps(Figure(id), null).Select(p => $"{id}: {p}")).ToList();
        Assert.True(problems.Count == 0, string.Join('\n', problems.Take(20)));
    }

    private static IEnumerable<string> Overlaps(AreaFigure figure, int? ringCount)
    {
        var rings = figure.Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Trigger)
            .Select(s => (Center: s.Points.Aggregate(Vector2.Add) / s.Points.Count, Stroke: s))
            .Select(r => (r.Center, Radius: Vector2.Distance(r.Center, r.Stroke.Points[0]))).ToList();
        // 主な記号と合わせて3つになる実在しない組み合わせでは、2つ目を省くことがある。
        if (ringCount is { } expected && (rings.Count == 0 || rings.Count > expected))
        {
            yield return $"囲みが {rings.Count} 個";
        }

        foreach (var (center, radius) in rings)
        {
            // 同じ囲みの中の記号は除く。線は太さの半分(1.5)を見込む。
            bool Own(IReadOnlyList<Vector2> points) => points.All(p => Vector2.Distance(p, center) <= radius + 0.1f);
            foreach (var stroke in figure.Elements.OfType<FigureStroke>().Where(s => !Own(s.Points)))
            {
                var limit = radius + (stroke.Kind == StrokeKind.Trigger ? 1 : 1.5f);
                var last = stroke.Closed ? stroke.Points.Count : stroke.Points.Count - 1;
                for (var i = 0; i < last; i++)
                {
                    if (DistanceToSegment(center, stroke.Points[i], stroke.Points[(i + 1) % stroke.Points.Count]) < limit)
                    {
                        yield return $"{figure.Kind}: {stroke.Kind} と重なる";
                        break;
                    }
                }
            }

            foreach (var solid in figure.Elements.OfType<FigureSolid>().Where(s => !Own(s.Points)))
            {
                if (solid.Points.Any(p => Vector2.Distance(p, center) < radius + 1))
                {
                    yield return $"{figure.Kind}: {solid.Category} の記号と重なる";
                }
            }

            foreach (var marker in figure.Elements.OfType<FigureMarker>())
            {
                if (Vector2.Distance(marker.Position, center) < radius + (marker.Role == MarkerRole.Recipient ? 5 : 7))
                {
                    yield return $"{figure.Kind}: {marker.Kind} の印と重なる";
                }
            }
        }
    }

    private static float DistanceToSegment(Vector2 point, Vector2 from, Vector2 to)
    {
        var line = to - from;
        var t = Math.Clamp(Vector2.Dot(point - from, line) / MathF.Max(line.LengthSquared(), 0.0001f), 0, 1);
        return Vector2.Distance(point, from + (line * t));
    }

    private static AreaFigure Figure(uint id) => AreaFigureBuilder.Build(AreaTestData.Resolve(id), Resolve(id))!;

    private static List<FigureStroke> Outlines(AreaFigure figure) =>
        figure.Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Outline).ToList();

    private static IEnumerable<MarkerKind> Recipients(AreaFigure figure) =>
        figure.Elements.OfType<FigureMarker>().Where(m => m.Role == MarkerRole.Recipient).OrderBy(m => m.Position.X).Select(m => m.Kind);

    [Fact]
    public void Figure_ColorsEachRangeSeparately()
    {
        var fills = Figure(24318).Elements.OfType<FigureFill>().ToDictionary(f => f.Points.Count == 4, f => f.Category);
        Assert.Equal(EffectCategory.Attack, fills[true]); // 長方形
        Assert.Equal(EffectCategory.Recovery, fills[false]); // 円
    }

    /// <summary>複合効果は、どの色も全周を囲み、すき間なく接する。一部分だけの効果や、別の範囲には見せない。</summary>
    [Fact]
    public void CompoundCircle_StacksClosedOutlinesWithoutGaps()
    {
        var figure = Figure(24310); // ホーリズム
        Assert.Single(figure.Elements.OfType<FigureFill>());
        var outlines = Outlines(figure);
        Assert.Equal([EffectCategory.Recovery, EffectCategory.Mitigation], outlines.Select(s => s.Category));
        Assert.All(outlines, s => Assert.True(s.Closed));

        static float Radius(FigureStroke s) => s.Points.Max(p => p.X) - s.Points.Average(p => p.X);
        Assert.Equal(outlines[0].Width, Radius(outlines[0]) - Radius(outlines[1]), 0.05f);

        // 違う半径の範囲は、輪郭を離して描く。
        var separate = Outlines(Figure(3613)); // 運命の輪
        Assert.True(Radius(separate[0]) - Radius(separate[1]) > 12);
    }

    /// <summary>攻撃と一緒に味方を回復するものは、回復の半径が説明文にないので、回復の色だけを破線にする。</summary>
    [Theory]
    [InlineData(3571)] // アサイズ
    [InlineData(7439)] // アーサリースター
    [InlineData(8324)] // ステラデトネーション
    public void UnverifiedHealRadius_IsDashed(uint id)
    {
        Assert.Equal(
            [(EffectCategory.Attack, false), (EffectCategory.Recovery, true)],
            Outlines(Figure(id)).Select(s => (s.Category, s.Dashed)));
        Assert.Equal([EffectKind.Heal], Resolve(id).Ranges.Single().Effects.Where(e => e.IsRadiusUnverified).Select(e => e.Kind));
    }

    /// <summary>対象が同じ効果どうしと、攻撃が当たった敵への追加効果は、実線のままにする。</summary>
    [Theory]
    [InlineData(25860)] // ホーリガ
    [InlineData(24310)] // ホーリズム
    [InlineData(188)] // 野戦治療の陣
    public void OtherCompounds_StaySolid(uint id) => Assert.All(Outlines(Figure(id)), s => Assert.False(s.Dashed));

    /// <summary>3種類の効果がある扇形は、輪郭を主な分類の1色にし、ほかの分類は中の記号で示す。</summary>
    [Fact]
    public void ConeWithThreeCategories_UsesOneOutlineAndGlyphs()
    {
        var figure = Figure(11388); // 臭い息
        Assert.Equal([EffectCategory.Disruption], Outlines(figure).Select(s => s.Category).Distinct());
        var symbols = figure.Elements.OfType<FigureStroke>().Where(s => s.Kind == StrokeKind.Symbol).Select(s => s.Category)
            .Concat(figure.Elements.OfType<FigureSolid>().Select(f => f.Category)).ToHashSet();
        Assert.Superset(new HashSet<EffectCategory> { EffectCategory.Disruption, EffectCategory.Attack, EffectCategory.Mitigation }, symbols);
    }

    /// <summary>自分だけへのバリアは、範囲の輪郭ではなく、自分の印を囲む盾で示す。破線の輪郭は、条件付きの継続回復の範囲だけに使う。</summary>
    [Fact]
    public void SelfOnlyBarrier_IsAShieldAroundSelf()
    {
        var figure = Figure(24404); // アルケインクレスト
        var self = figure.Elements.OfType<FigureMarker>().Single(m => m.Kind == MarkerKind.Self && m.Role == MarkerRole.Position);
        Assert.Contains(figure.Elements.OfType<FigureFill>(), f =>
            f.Category == EffectCategory.Recovery && f.Points.Max(p => Vector2.Distance(p, self.Position)) < 25 && f.Points.Min(p => Vector2.Distance(p, self.Position)) > 6);
        Assert.Single(Outlines(figure).Select(s => s.Points.Max(p => Vector2.Distance(p, self.Position))).Distinct());
    }

    /// <summary>複数の範囲がある図形では、範囲ごとの受ける側の印を1つにして、記号の場所を空ける。</summary>
    [Theory]
    [InlineData(24318)] // プネウマ
    [InlineData(3613)] // 運命の輪
    public void InnerRange_ShowsOneRecipient(uint id) =>
        Assert.True(Recipients(Figure(id)).Count(k => k == MarkerKind.Ally) <= 3);

    /// <summary>扇形に2色を重ねても、各色が両脇と弧のすべてをたどり、枠の中に収まる。</summary>
    [Fact]
    public void CompoundCone_EveryColorFollowsTheWholeOutline()
    {
        var area = AreaTestData.Resolve(11388);
        var effects = new ActionEffects([], [new("primary", [new(EffectKind.Damage, EffectRecipient.Enemy), new(EffectKind.Stun, EffectRecipient.Enemy)], RangeEffectBasis.SingleRange, [])]);
        var groups = Outlines(AreaFigureBuilder.Build(area, effects)!).GroupBy(s => s.Category).ToList();
        Assert.Equal(2, groups.Count);
        foreach (var group in groups)
        {
            var strokes = group.ToList();
            Assert.Equal(3, strokes.Count);
            Assert.Equal(strokes[0].Points[^1], strokes[2].Points[0]);
            Assert.Equal(strokes[1].Points[^1], strokes[2].Points[^1]);
            Assert.Equal(strokes[0].Points[0], strokes[1].Points[0]);
            Assert.All(strokes.SelectMany(s => s.Points), p => Assert.InRange(p.X, 2, 98));
        }
    }

    /// <summary>受ける側の印。位置の印と同じものは重ねない。</summary>
    [Theory]
    [InlineData(7535, new[] { MarkerKind.Enemy, MarkerKind.Enemy })] // リプライザル
    [InlineData(16012, new[] { MarkerKind.Ally, MarkerKind.Ally })] // 守りのサンバ
    [InlineData(16536, new[] { MarkerKind.Ally, MarkerKind.Ally })] // テンパランス
    [InlineData(3571, new[] { MarkerKind.Enemy, MarkerKind.Ally })] // アサイズ
    [InlineData(16535, new MarkerKind[0])] // ハート・オブ・ミゼリ(中心が敵)
    [InlineData(9, new MarkerKind[0])]
    [InlineData(7559, new MarkerKind[0])]
    public void Recipients_AreShownOnlyWhereNotObvious(uint id, MarkerKind[] expected) =>
        Assert.Equal(expected, Recipients(Figure(id)));

    /// <summary>テンパランスの、自分だけの回復効果上昇も見えるようにする。</summary>
    [Fact]
    public void SelfOnlyEffect_IsShownNextToTheSurroundingEffect() =>
        Assert.Equal([EffectCategory.Mitigation, EffectCategory.Recovery], Outlines(Figure(16536)).Select(s => s.Category));

    /// <summary>専用の記号は、範囲の塗りも、寸法が未検証であることを示す破線の輪郭も持たない。</summary>
    [Theory]
    [InlineData(24290, FigureKind.FollowUp, new[] { EffectCategory.Attack, EffectCategory.Recovery })] // エウクラシア
    [InlineData(7390, FigureKind.FollowUp, new[] { EffectCategory.Attack, EffectCategory.Recovery })] // ブラッドデリリアム
    [InlineData(7389, FigureKind.FollowUp, new[] { EffectCategory.Attack, EffectCategory.AttackSupport })] // 原初の解放
    [InlineData(16013, FigureKind.FollowUp, new[] { EffectCategory.Attack })] // フラリッシュ
    [InlineData(37008, FigureKind.MoveForward, new EffectCategory[0])] // エーテリアルシフト
    [InlineData(24401, FigureKind.MoveForward, new[] { EffectCategory.AttackSupport })] // ヘルズイングレス
    [InlineData(94, FigureKind.MoveBackward, new EffectCategory[0])] // イルーシブジャンプ
    [InlineData(112, FigureKind.MoveAway, new EffectCategory[0])] // リペリングショット
    [InlineData(155, FigureKind.MoveToTarget, new EffectCategory[0])] // エーテリアルステップ
    [InlineData(2262, FigureKind.MoveToGround, new EffectCategory[0])] // 縮地
    [InlineData(44898, FigureKind.MoveToGround, new[] { EffectCategory.Mitigation })] // クラウドスキム
    [InlineData(24403, FigureKind.MoveReturn, new EffectCategory[0])] // リターン
    [InlineData(7571, FigureKind.PullAlly, new EffectCategory[0])] // 救出
    [InlineData(7533, FigureKind.EnmityUp, new EffectCategory[0])] // 挑発
    [InlineData(7537, FigureKind.EnmityTransfer, new EffectCategory[0])] // シャーク
    [InlineData(48, FigureKind.EnmityGenerationUp, new EffectCategory[0])] // ディフェンダー
    [InlineData(32065, FigureKind.EnmityGenerationRelease, new EffectCategory[0])] // アイアンウィル解除
    [InlineData(7559, FigureKind.Resistance, new[] { EffectCategory.Mitigation })] // 堅実魔(詠唱バー)
    public void Symbols_AreNotRanges(uint id, FigureKind kind, EffectCategory[] glyphs)
    {
        var figure = Figure(id);
        Assert.Equal(kind, figure.Kind);
        Assert.Empty(figure.Elements.OfType<FigureFill>());
        Assert.Empty(figure.Elements.OfType<FigureBand>());
        Assert.DoesNotContain(Outlines(figure), s => s.Dashed);
        Assert.Equal(glyphs, figure.Elements.OfType<FigureSolid>().Select(s => s.Category).Distinct().Order());
        Assert.Contains(figure.Elements.OfType<FigureMarker>(), m => m.Kind == MarkerKind.Self);
    }

    /// <summary>移動の方式と距離。距離は説明文の値で、射程を代わりに使わない。</summary>
    [Theory]
    [InlineData(37008, MovementKind.Forward, 15f, false)]
    [InlineData(24402, MovementKind.Backward, 15f, false)] // ヘルズイーグレス
    [InlineData(94, MovementKind.Backward, 15f, false)]
    [InlineData(112, MovementKind.AwayFromTarget, 10f, false)] // 射程は 15
    [InlineData(7493, MovementKind.Backward, 10f, true)] // 必殺剣・夜天(射程は 5)
    [InlineData(7506, MovementKind.ToTarget, null, true)] // コル・ア・コル
    [InlineData(24295, MovementKind.ToTarget, null, false)] // イカロス
    [InlineData(25753, MovementKind.ToTarget, null, true)] // プライマルレンド
    [InlineData(25835, MovementKind.Forward, null, true)] // クリムゾンサイクロン
    [InlineData(16478, MovementKind.ReturnAfterAttack, null, true)] // ハイジャンプ
    [InlineData(2262, MovementKind.ToGround, null, false)]
    [InlineData(44898, MovementKind.SelectedDirection, null, false)]
    [InlineData(7419, MovementKind.ToPlacedObject, null, false)] // ラインズステップ
    [InlineData(7571, MovementKind.PullAlly, null, false)]
    public void Movement_IsReadFromTheDescription(uint id, MovementKind kind, float? distance, bool withAttack)
    {
        var movement = Resolve(id).Movement!;
        Assert.Equal((kind, distance, withAttack), (movement.Kind, movement.Distance, movement.WithAttack));
    }

    /// <summary>行き先の書かれていない「jumping attack」、ペットの移動、移動のない攻撃では、移動を推測しない。</summary>
    [Theory]
    [InlineData(11389)] // 狂乱
    [InlineData(17206)] // クイーン・ローラーダッシュ
    [InlineData(25805)] // サモン・イフリート
    [InlineData(9)]
    public void Movement_IsNotGuessed(uint id) => Assert.Null(Resolve(id).Movement);

    /// <summary>移動を伴う攻撃は、攻撃の範囲の図形のまま。矢印を加えても、範囲の形と色は変わらない。</summary>
    [Theory]
    [InlineData(7506, FigureKind.SingleTarget)]
    [InlineData(7515, FigureKind.SingleTarget)]
    [InlineData(16478, FigureKind.SingleTarget)]
    [InlineData(25753, FigureKind.TargetCircle)]
    [InlineData(44893, FigureKind.TargetCircle)]
    public void MovementWithAttack_KeepsTheAttackRange(uint id, FigureKind kind)
    {
        var figure = Figure(id);
        Assert.Equal(kind, figure.Kind);
        Assert.Contains(figure.Elements.OfType<FigureStroke>(), s => s.Kind == StrokeKind.Motion);
        var still = AreaFigureBuilder.Build(AreaTestData.Resolve(id), Resolve(id) with { Movement = null })!;
        Assert.DoesNotContain(still.Elements.OfType<FigureStroke>(), s => s.Kind == StrokeKind.Motion);
        Assert.Equal(
            still.Elements.OfType<FigureFill>().Select(f => (f.Points.Count, f.Category)),
            figure.Elements.OfType<FigureFill>().Select(f => (f.Points.Count, f.Category)));
    }

    /// <summary>敵視の向き。画面では上が小さい値なので、上向きの山形は中央の点が最も小さい。</summary>
    [Theory]
    [InlineData(7533, new[] { true, true })]
    [InlineData(7537, new[] { false, false, true, true })] // シャーク。自分が減り、味方が増える
    [InlineData(48, new[] { true, true })]
    [InlineData(32065, new[] { true, true })] // 解除は下向きにしない
    public void EnmityChevrons_ShowTheDirection(uint id, bool[] up)
    {
        var strokes = Figure(id).Elements.OfType<FigureStroke>().ToList();
        Assert.Equal(up, strokes.Where(s => s.Kind == StrokeKind.Enmity).OrderBy(s => s.Points[1].X).Select(s => s.Points[1].Y < s.Points[0].Y));
        Assert.Equal(id == 32065, strokes.Any(s => s.Kind == StrokeKind.Cancel));
    }

    /// <summary>防御系を、ダメージ無効、致死回避、耐性に分ける。</summary>
    [Theory]
    [InlineData(30, EffectKind.Invulnerability, RangeEffectBasis.SingleRange, FigureKind.Invulnerability)]
    [InlineData(16152, EffectKind.Invulnerability, RangeEffectBasis.SingleRange, FigureKind.Invulnerability)] // ボーライド
    [InlineData(43, EffectKind.DeathPrevention, RangeEffectBasis.SingleRange, FigureKind.DeathPrevention)] // ホルムギャング
    [InlineData(3638, EffectKind.DeathPrevention, RangeEffectBasis.ConditionalOnly, FigureKind.DeathPrevention)] // リビングデッド
    [InlineData(7548, EffectKind.KnockbackImmunity, RangeEffectBasis.SingleRange, FigureKind.Resistance)]
    [InlineData(11424, EffectKind.DamageTakenDown, RangeEffectBasis.SingleRange, FigureKind.SingleSelf)] // 超硬化(軽減と耐性)
    [InlineData(11417, EffectKind.EnmityGenerationUp, RangeEffectBasis.SingleRange, FigureKind.SingleSelf)] // マイティガード
    public void Defenses_AreDistinguished(uint id, EffectKind kind, RangeEffectBasis basis, FigureKind figure)
    {
        var range = Assert.Single(Resolve(id).Ranges);
        Assert.Contains(kind, range.Effects.Select(e => e.Kind));
        Assert.Equal((basis, figure), (range.Basis, Figure(id).Kind));
    }

    /// <summary>原初の解放は、後続の攻撃と、使った時点の耐性の両方を持つ。</summary>
    [Fact]
    public void DirectEffects_RemainNextToTheFollowUp()
    {
        var effects = Resolve(7389);
        Assert.Equal([EffectKind.Damage], effects.FollowUp!.Kinds);
        Assert.Equal(
            [EffectKind.CriticalHitUp, EffectKind.DirectHitUp, EffectKind.KnockbackImmunity, EffectKind.StatusImmunity],
            effects.Ranges.Single().Effects.Select(e => e.Kind).Order());

        // 自身が別のアクションになるものの説明は、自身の効果として残さない。
        Assert.All(Resolve(44886).Ranges, r => Assert.Equal(RangeEffectBasis.FollowUp, r.Basis));
    }

    [Theory]
    [InlineData(7430, FigureKind.MpSupport)] // シンエアー
    [InlineData(7562, FigureKind.MpSupport)] // ルーシッドドリーム
    [InlineData(166, FigureKind.MpSupport)] // エーテルフロー
    [InlineData(37017, FigureKind.MpSupport)] // アストラルドロー
    [InlineData(2241, FigureKind.SingleSelf)] // 残影(MP ではない回復・維持支援)
    [InlineData(24309, FigureKind.SingleSelf)] // リゾーマタ(固有リソースは MP の支援ではない)
    [InlineData(16001, FigureKind.SingleSelf)] // 緑葉のジュテ(意図して灰色)
    public void MpSupport_HasItsOwnSymbol(uint id, FigureKind kind) => Assert.Equal(kind, Figure(id).Kind);

    /// <summary>実際の効果を付けた図形が、どれも枠に収まり、塗りが時計回りの凸多角形で、描画でメモリを確保しない。</summary>
    [Fact]
    public void SymbolFigures_AreDrawable()
    {
        var figures = AreaTestData.Dataset.Keys.Where(id => Samples.ContainsKey(id)).Select(Figure).ToList();
        Assert.True(figures.Select(f => f.Kind).Distinct().Count() > 20);
        foreach (var figure in figures)
        {
            var polygons = figure.Elements.OfType<FigureSolid>().Select(s => s.Points).Concat(figure.Elements.OfType<FigureFill>().Select(f => f.Points)).ToList();
            var points = polygons.SelectMany(p => p).Concat(figure.Elements.OfType<FigureStroke>().SelectMany(s => s.Points))
                .Concat(figure.Elements.OfType<FigureMarker>().Select(m => m.Position));
            Assert.All(points, p => Assert.True(p.X is >= 2 and <= 98 && p.Y is >= 2 and <= 98, $"{figure.Kind}: {p}"));
            Assert.All(polygons, p => Assert.All(Enumerable.Range(0, p.Count), i =>
            {
                Vector2 a = p[(i + 1) % p.Count] - p[i], b = p[(i + 2) % p.Count] - p[(i + 1) % p.Count];
                Assert.True((a.X * b.Y) - (a.Y * b.X) > -0.01f, $"{figure.Kind}: 時計回りの凸多角形ではない");
            }));
        }

        var canvas = new NullCanvas();
        var least = long.MaxValue;
        for (var round = 0; round < 6; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < figures.Count; i++)
            {
                FigurePainter.Paint(figures[i], canvas, Vector2.Zero, 30);
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, least);
    }

    private sealed class NullCanvas : IFigureCanvas
    {
        public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color)
        {
        }

        public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness)
        {
        }
    }

    /// <summary>どのアクションでも、3種類の効果が敵と味方に及ぶ場合まで、図形の種類は変わらず、枠に収まる。</summary>
    [Fact]
    public void AnyEffects_KeepTheFigureKind_AndStayInsideTheFrame()
    {
        AssignedEffect[] assigned =
        [
            new(EffectKind.Damage, EffectRecipient.Enemy), new(EffectKind.Heal, EffectRecipient.Ally), new(EffectKind.Barrier, EffectRecipient.Ally),
            new(EffectKind.DamageTakenDown, EffectRecipient.Ally),
        ];
        foreach (var id in AreaTestData.Dataset.Keys)
        {
            var area = AreaTestData.Resolve(id);
            var effects = new ActionEffects([], area.Effects.Select(e => new RangeEffect(e.Key, assigned, RangeEffectBasis.Mapped, [])).ToList());
            var plain = AreaFigureBuilder.Build(area);
            var colored = AreaFigureBuilder.Build(area, effects);
            Assert.Equal(plain?.Kind, colored?.Kind);
            foreach (var element in colored?.Elements ?? [])
            {
                var points = element switch
                {
                    FigureFill f => f.Points,
                    FigureStroke s => s.Points,
                    FigureSolid s => s.Points,
                    FigureMarker m => [m.Position],
                    _ => Enumerable.Empty<Vector2>(),
                };
                Assert.All(points, p => Assert.True(p.X is >= 2 and <= 98 && p.Y is >= 2 and <= 98, $"{id}: {p}"));
            }

            Assert.All(
                colored == null ? [] : Outlines(colored).GroupBy(s => s.Category),
                g => Assert.Contains(g.Key, new[] { EffectCategory.Attack, EffectCategory.Recovery, EffectCategory.Mitigation }));
        }
    }
}
