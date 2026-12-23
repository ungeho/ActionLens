// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Serialization;

using ActionLens.Core.Healing;

namespace ActionLens.Core.Profiles;

/// <summary>
/// ロールボーナスの5つの分類。公式の分類(パッチ5.0のパッチノートのパーティボーナスの表と、現在のジョブガイド)に従う。
/// 忍者・ヴァイパーは近接物理DPS。判定は <see cref="PartyRoleRules"/>。
/// </summary>
/// <remarks>
/// 保存ファイルには名前(camelCase)で書く。数値は保存しない。
/// ゲームデータの ClassJob.PartyBonus の列は、値の並びが主能力値の系統(忍者・ヴァイパーが吟遊詩人と同じ値)で、この分類には使わない。
/// </remarks>
public enum PartyBonusRole
{
    Tank = 1,
    Healer = 2,
    Melee = 3,
    PhysicalRanged = 4,
    MagicalRanged = 5,
}

/// <summary>キャプチャ時のロールボーナスの率が、どの程度確かか(設計文書 4.2)。</summary>
public enum BonusCertainty
{
    /// <summary>決められない。逆算もボーナスの変更もしない。</summary>
    Unknown,

    /// <summary>ActionLens が状況と規則から決めた。</summary>
    Estimated,

    /// <summary>利用者がロールを選んだ。</summary>
    UserSpecified,

    /// <summary>同じ装備のボーナスなしのキャプチャと比べて確かめた。第一段階では作らない(読み込みだけ受け付ける)。</summary>
    Confirmed,
}

/// <summary>率を決めた根拠。</summary>
public enum BonusBasis
{
    /// <summary>パーティを組んでいない(コンテンツの外)。</summary>
    Solo,

    /// <summary>パーティリストのメンバーのジョブから数えた。</summary>
    PartyList,

    /// <summary>利用者がロールを選んだ。</summary>
    UserSelected,

    /// <summary>コンテンツの中でパーティリストが空など、決められなかった(フェイスなどの可能性がある)。</summary>
    Undetermined,
}

/// <summary>キャプチャ時のロールボーナス。原本の一部として保存し、確かさを後から変えても能力値は変えない。</summary>
/// <param name="Roles">いたロール。<see cref="BonusCertainty.Unknown"/> では空。</param>
public sealed record CapturedRoleBonus(IReadOnlyList<PartyBonusRole> Roles, BonusCertainty Certainty, BonusBasis Basis)
{
    /// <summary>率(%)。不明なら null。</summary>
    [JsonIgnore]
    public int? Percent => Certainty == BonusCertainty.Unknown ? null : RoleBonusRules.Percent(Roles);
}

/// <summary>主武器。ActionLens がアイテムデータから読み、シンクの上限を当てはめた値(Tooltip と同じ計算)。</summary>
public sealed record CapturedWeapon(
    int PhysicalDamage, bool PhysicalSynced, int MagicDamage, bool MagicSynced, bool SyncUncertain, int ItemLevel, int EquipLevel, bool HighQuality);

/// <summary>キャプチャしたときの条件。名前、ワールド、ID、パーティメンバーの名前は持たない。</summary>
/// <param name="ItemLevelCap">
/// コンテンツ内で働く実効の IL の上限。上限がなければ null。武器が上限より低くても記録する(2026-12-22 の見直しより前に保存したプロファイルでは、武器が下がらないときに null のことがある)。
/// </param>
/// <param name="ContentFinderConditionId">コンテンツの ID。コンテンツの外なら 0。名前は表示のときにシートから引く。</param>
/// <param name="StatusIds">自分に付いていた状態の ID。</param>
/// <param name="ItemLevelCapSource">
/// <paramref name="ItemLevelCap"/> の根拠。この項目を追加する前(2026-12-22)に保存したプロファイルでは null(記録していない。そのころは下限アイテムレベルの設定を判定していなかった)。
/// </param>
/// <param name="DutyEntry">コンテンツファインダーで入ったときの設定。読めなかったか、記録していなければ null。</param>
/// <param name="ItemLevelCapUncertain">
/// <paramref name="ItemLevelCap"/> が確定できなかったか(武器ではなく上限そのものの確かさ)。この項目を追加する前に保存したプロファイルでは null(記録していない)。
/// </param>
public sealed record CaptureConditions(
    int ClassJobId,
    int Level,
    int TribeId,
    bool LevelSynced,
    int? ItemLevelCap,
    uint ContentFinderConditionId,
    IReadOnlyList<uint> StatusIds,
    bool HasFoodOrMedicine,
    int PartyListSize,
    string GameVersion,
    string PluginVersion,
    DateTimeOffset CapturedAtUtc,
    ItemLevelCapSource? ItemLevelCapSource = null,
    DutyEntrySettings? DutyEntry = null,
    bool? ItemLevelCapUncertain = null);

/// <summary>
/// 能力値プロファイル。ゲームから読んだ値(原本)と、キャプチャの条件だけを持つ。
/// 回復の特性、ジョブ係数などの派生値と、シミュレーションの結果は保存しない(計算のたびに作る)。
/// </summary>
/// <param name="Attributes">能力値の原本。キーはゲームの能力値の名前(<see cref="AttributeKeys"/>)。知らないキーも消さずに残す。保存後は書き換えない。</param>
/// <param name="Origin">
/// どこから来たか。null はこの環境でキャプチャしたもの(この項目を追加する前に保存したプロファイルを含む)。
/// 共有から取り込んだものは <see cref="ProfileOriginKind.Imported"/>(2026-12-22 追加。古い版はこの項目を知らない項目として残す)。
/// </param>
public sealed record StatsProfile(
    string Id,
    string Name,
    IReadOnlyDictionary<string, int> Attributes,
    CapturedWeapon Weapon,
    CaptureConditions Conditions,
    CapturedRoleBonus Bonus,

    // null(この環境のキャプチャ)は書かない。取り込みのないファイルは、この項目を追加する前と同じ内容になる。
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProfileOrigin? Origin = null)
{
    /// <summary>このプログラムが知らない項目。読み込んだときのまま保存し直す(新しい版で足した項目を消さない)。</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }

    public int? Attribute(string key) => Attributes.TryGetValue(key, out var v) ? v : null;
}

/// <summary>プロファイルの出どころ。</summary>
public enum ProfileOriginKind
{
    /// <summary>共有(クリップボードの JSON)から取り込んだ。中身は共有元のキャプチャで、この環境では確かめていない。</summary>
    Imported,
}

/// <summary>取り込んだときの記録。共有元の名前やキャラクターの情報は持たない。</summary>
/// <param name="ImportedAtUtc">取り込んだ日時(この環境の時計)。</param>
/// <param name="ImportedWithPluginVersion">取り込んだ ActionLens の版。</param>
public sealed record ProfileOrigin(ProfileOriginKind Kind, DateTimeOffset ImportedAtUtc, string ImportedWithPluginVersion);

/// <summary>能力値の表のキー。ゲームの PlayerAttribute の名前を camelCase にしたもの。</summary>
public static class AttributeKeys
{
    public const string Strength = "strength";
    public const string Dexterity = "dexterity";
    public const string Vitality = "vitality";
    public const string Intelligence = "intelligence";
    public const string Mind = "mind";
    public const string Piety = "piety";
    public const string CriticalHit = "criticalHit";
    public const string Determination = "determination";
    public const string DirectHitRate = "directHitRate";
    public const string Tenacity = "tenacity";
    public const string SkillSpeed = "skillSpeed";
    public const string SpellSpeed = "spellSpeed";
    public const string Defense = "defense";
    public const string MagicDefense = "magicDefense";

    /// <summary>最大HP・最大MP は、能力値ではなくキャラクターの値から読む。</summary>
    public const string MaximumHp = "maximumHp";
    public const string MaximumMp = "maximumMp";

    /// <summary>ロールボーナスが掛かる主能力値。</summary>
    public static IReadOnlyList<string> MainStats { get; } = [Strength, Dexterity, Vitality, Intelligence, Mind];

    /// <summary>この版が知っているキー(キャプチャで書くもの)。</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Strength, Dexterity, Vitality, Intelligence, Mind, Piety, CriticalHit, Determination, DirectHitRate, Tenacity, SkillSpeed, SpellSpeed,
        Defense, MagicDefense, MaximumHp, MaximumMp,
    ];
}
