// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;
using ActionLens.Core.Profiles;
using Dalamud.Game;
using Dalamud.Game.Player;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace ActionLens.Tooltip;

/// <summary>HP換算に使う、現在のキャラクターの値を読む。名前などの個人情報は読まない。</summary>
/// <remarks>装備、シンク、食事で変わるので、結果を保存せず、必要になるたびに読む。読むだけで、ゲームの値は変えない。</remarks>
public sealed class CharacterStatsReader(
    IDataManager dataManager, IPlayerState playerState, IObjectTable objectTable, IPartyList partyList, IBuddyList buddyList, IPluginLog log)
{
    private const uint FoodStatusId = 48;
    private const uint MedicineStatusId = 49;
    private const uint PhysicalDamageParam = 12;
    private const uint MagicDamageParam = 13;

    private readonly Dictionary<uint, IReadOnlyList<(int Level, string Description)>> traits = [];
    private bool loggedError;

    /// <summary>戦闘職でないときや、読めないときは null。例外は投げない。</summary>
    public CharacterStats? Read()
    {
        if (!ThreadSafety.IsMainThread || !playerState.IsLoaded || objectTable.LocalPlayer is not { } player)
        {
            return null;
        }

        try
        {
            if (playerState.ClassJob.ValueNullable is not { } job || CharacterStatRules.MainStatOf(job.PrimaryStat) is not { } kind)
            {
                return null;
            }

            int level = playerState.EffectiveLevel;
            var magic = CharacterStatRules.UsesMagic(kind);
            var weapon = ReadWeapon(level, magic);
            var tribe = playerState.Tribe.ValueNullable;
            int Attribute(PlayerAttribute attribute) => playerState.GetAttribute(attribute);
            var (main, modifier, bonus) = kind switch
            {
                MainStatKind.Strength => (PlayerAttribute.Strength, job.ModifierStrength, tribe?.STR),
                MainStatKind.Dexterity => (PlayerAttribute.Dexterity, job.ModifierDexterity, tribe?.DEX),
                MainStatKind.Intelligence => (PlayerAttribute.Intelligence, job.ModifierIntelligence, tribe?.INT),
                _ => (PlayerAttribute.Mind, job.ModifierMind, tribe?.MND),
            };
            return new CharacterStats(
                (int)job.RowId, level, kind, Attribute(main), modifier, Attribute(PlayerAttribute.Determination), Attribute(PlayerAttribute.CriticalHit),
                Attribute(PlayerAttribute.Tenacity), Attribute(PlayerAttribute.SpellSpeed),
                weapon.Damage, weapon.Synced, weapon.Uncertain, Attribute(magic ? PlayerAttribute.MagicDamage : PlayerAttribute.PhysicalDamage),
                CharacterStatRules.HealingTraitPercent(TraitsOf(job), level), bonus ?? 0, (int)player.MaxHp,
                Math.Max(partyList.Length, 1 + buddyList.Length),
                player.StatusList.Any(s => s.StatusId is FoodStatusId or MedicineStatusId), job.IsLimitedJob)
            {
                WeaponItemLevelCap = weapon.CapInfo,
                DutyEntry = ReadDutyEntry(ContentFinderConditionId()),
                SkillSpeed = Attribute(PlayerAttribute.SkillSpeed),
            };
        }
        catch (Exception ex)
        {
            // ゲームの更新で値を読めなくなった場合など。HP換算のほかの表示は続ける。
            if (!loggedError)
            {
                loggedError = true;
                log.Error(ex, "HP換算に使う能力値を取得できませんでした。");
            }

            return null;
        }
    }

    /// <summary>
    /// 能力値プロファイルのキャプチャ。ゲームから読んだ値(原本)と条件だけを返す。名前、ワールド、ID、パーティメンバーの名前は読まない。
    /// 戦闘職でないときや、読めないときは null。
    /// </summary>
    public StatsProfile? Capture(string name, string gameVersion, string pluginVersion)
    {
        if (!ThreadSafety.IsMainThread || !playerState.IsLoaded || objectTable.LocalPlayer is not { } player)
        {
            return null;
        }

        try
        {
            if (playerState.ClassJob.ValueNullable is not { } job || CharacterStatRules.MainStatOf(job.PrimaryStat) is null)
            {
                return null;
            }

            int level = playerState.EffectiveLevel;
            var attributes = new Dictionary<string, int>();
            foreach (var (key, attribute) in CapturedAttributes)
            {
                attributes[key] = playerState.GetAttribute(attribute);
            }

            attributes[AttributeKeys.MaximumHp] = (int)player.MaxHp;
            attributes[AttributeKeys.MaximumMp] = (int)player.MaxMp;

            var physical = ReadWeapon(level, false);
            var magic = ReadWeapon(level, true);
            var item = ReadWeaponItem();
            var content = ContentFinderConditionId();
            var statuses = player.StatusList.Where(s => s.StatusId != 0).Select(s => s.StatusId).Distinct().ToList();
            var cap = magic.Cap ?? physical.Cap;
            var capInfo = magic.CapInfo ?? physical.CapInfo;
            return new StatsProfile(
                Guid.NewGuid().ToString("N"), name, attributes,
                new CapturedWeapon(
                    physical.Damage, physical.Synced, magic.Damage, magic.Synced, magic.Uncertain || physical.Uncertain,
                    item.ItemLevel, item.EquipLevel, item.HighQuality),
                new CaptureConditions(
                    (int)job.RowId, level, (int)playerState.Tribe.RowId, playerState.IsLevelSynced, cap, content, statuses,
                    statuses.Any(s => s is FoodStatusId or MedicineStatusId), partyList.Length, gameVersion, pluginVersion, DateTimeOffset.UtcNow,
                    capInfo?.Source, ReadDutyEntry(content), capInfo?.Uncertain),
                CaptureBonus(content));
        }
        catch (Exception ex)
        {
            log.Error(ex, "能力値プロファイルのキャプチャに失敗しました。");
            return null;
        }
    }

    /// <summary>プロファイルのジョブ・レベル・種族から、回復量の計算に要る派生値をゲームデータで求める。現在のキャラクターの値は使わない。</summary>
    public ProfileDerivation? Derive(int classJobId, int level, int tribeId)
    {
        var job = dataManager.GetExcelSheet<ClassJob>().GetRowOrDefault((uint)classJobId);
        if (job is not { } j || CharacterStatRules.MainStatOf(j.PrimaryStat) is not { } kind)
        {
            return null;
        }

        var tribe = dataManager.GetExcelSheet<Tribe>().GetRowOrDefault((uint)tribeId);
        var (modifier, bonus) = kind switch
        {
            MainStatKind.Strength => (j.ModifierStrength, tribe?.STR),
            MainStatKind.Dexterity => (j.ModifierDexterity, tribe?.DEX),
            MainStatKind.Intelligence => (j.ModifierIntelligence, tribe?.INT),
            _ => (j.ModifierMind, tribe?.MND),
        };
        return new(kind, modifier, CharacterStatRules.HealingTraitPercent(TraitsOf(j), level), bonus ?? 0, j.IsLimitedJob);
    }

    /// <summary>
    /// ジョブのロールボーナスの分類(公式の5分類。ClassJob の Role と PrimaryStat から)。分類できなければ null。
    /// ClassJob.PartyBonus の列は、忍者・ヴァイパーを吟遊詩人と同じ値にしていて公式の分類と合わないので使わない。
    /// </summary>
    public PartyBonusRole? RoleOf(uint classJobId) =>
        dataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(classJobId) is { } j ? PartyRoleRules.FromClassJob(j.Role, j.PrimaryStat) : null;

    private static readonly (string Key, PlayerAttribute Attribute)[] CapturedAttributes =
    [
        (AttributeKeys.Strength, PlayerAttribute.Strength), (AttributeKeys.Dexterity, PlayerAttribute.Dexterity),
        (AttributeKeys.Vitality, PlayerAttribute.Vitality), (AttributeKeys.Intelligence, PlayerAttribute.Intelligence),
        (AttributeKeys.Mind, PlayerAttribute.Mind), (AttributeKeys.Piety, PlayerAttribute.Piety),
        (AttributeKeys.CriticalHit, PlayerAttribute.CriticalHit), (AttributeKeys.Determination, PlayerAttribute.Determination),
        (AttributeKeys.DirectHitRate, PlayerAttribute.DirectHitRate), (AttributeKeys.Tenacity, PlayerAttribute.Tenacity),
        (AttributeKeys.SkillSpeed, PlayerAttribute.SkillSpeed), (AttributeKeys.SpellSpeed, PlayerAttribute.SpellSpeed),
        (AttributeKeys.Defense, PlayerAttribute.Defense), (AttributeKeys.MagicDefense, PlayerAttribute.MagicDefense),
    ];

    /// <summary>
    /// キャプチャ時のロールボーナス。プレイヤーのパーティならメンバーのジョブから数える(推定)。
    /// コンテンツの中でパーティリストが空なら、フェイスなどの可能性があるので不明とする。
    /// </summary>
    private CapturedRoleBonus CaptureBonus(uint content) =>
        PartyRoleRules.Detect([.. partyList.Select(m => RoleOf(m.ClassJob.RowId))], content != 0);

    private static unsafe uint ContentFinderConditionId()
    {
        var main = GameMain.Instance();
        return main == null ? 0 : (uint)main->CurrentContentFinderConditionId;
    }

    private unsafe (int ItemLevel, int EquipLevel, bool HighQuality) ReadWeaponItem()
    {
        var manager = InventoryManager.Instance();
        var slot = manager == null ? null : manager->GetInventorySlot(InventoryType.EquippedItems, 0);
        return slot == null || slot->ItemId == 0 || dataManager.GetExcelSheet<Item>().GetRowOrDefault(slot->GetBaseItemId()) is not { } item
            ? (0, 0, false)
            : ((int)item.LevelItem.RowId, item.LevelEquip, slot->IsHighQuality());
    }

    /// <summary>主武器の基本性能。装備していなければ 0。</summary>
    /// <remarks>
    /// 実効の IL の上限は <see cref="ItemLevelCapRules.Resolve"/>、武器に当てはめた結果は <see cref="ItemLevelCapRules.ResolveWeapon"/> で決める(レベルによる上限、コンテンツ固有の上限、参加下限 IL と入場の設定を区別する)。
    /// レベルシンクでは、装備レベルが有効レベルを超える武器だけが、そのレベルの上限のアイテムレベルまで下がる。実測で確かめたのは Lv76・Lv90。
    /// </remarks>
    /// <returns>Uncertain は武器の基本性能が不確かか。Cap と CapInfo はコンテンツの実効の上限(武器が下がらなくても持つ)。</returns>
    private unsafe (int Damage, bool Synced, bool Uncertain, int? Cap, ItemLevelCap? CapInfo) ReadWeapon(int level, bool magic)
    {
        var manager = InventoryManager.Instance();
        var slot = manager == null ? null : manager->GetInventorySlot(InventoryType.EquippedItems, 0);
        if (slot == null || slot->ItemId == 0 || dataManager.GetExcelSheet<Item>().GetRowOrDefault(slot->GetBaseItemId()) is not { } item)
        {
            return (0, false, false, null, null);
        }

        int damage = magic ? item.DamageMag : item.DamagePhys;
        if (slot->IsHighQuality())
        {
            var param = magic ? MagicDamageParam : PhysicalDamageParam;
            for (var i = 0; i < item.BaseParamSpecial.Count; i++)
            {
                damage += item.BaseParamSpecial[i].RowId == param ? item.BaseParamValueSpecial[i] : 0;
            }
        }

        var contentId = ContentFinderConditionId();
        var content = contentId != 0 ? dataManager.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(contentId) : null;
        var input = new ItemLevelCapInput(
            playerState.IsLevelSynced, level, dataManager.GetExcelSheet<ParamGrow>().GetRowOrDefault((uint)level)?.ItemLevelSync,
            content != null ? contentId : 0, content?.ItemLevelSync ?? 0, content?.ItemLevelRequired ?? 0, content?.AllowMinimumIL ?? false,
            ReadDutyEntry(contentId));

        // コンテンツの上限(武器によらない)と、武器に当てはめた結果を分けて持つ。武器が上限より低くても、上限は消さない。
        var info = ItemLevelCapRules.Resolve(input);
        var weapon = ItemLevelCapRules.ResolveWeapon(input, (int)item.LevelItem.RowId, item.LevelEquip);
        var cap = info.Cap is > 0 ? info.Cap : null;

        if (!weapon.Reduced || dataManager.GetExcelSheet<ItemLevel>().GetRowOrDefault((uint)weapon.EffectiveItemLevel) is not { } limit)
        {
            return (damage, false, weapon.Uncertain, cap, info);
        }

        int capped = magic ? limit.MagicalDamage : limit.PhysicalDamage;
        return capped < damage ? (capped, true, weapon.Uncertain, cap, info) : (damage, false, weapon.Uncertain, cap, info);
    }

    /// <summary>
    /// 今のコンテンツに入ったときのコンテンツファインダーの設定(ContentsFinderQueueInfo の Popped 系の値)。
    /// 申し込んだコンテンツ(PoppedQueueEntry)が今のコンテンツと一致するときだけ返す。ルーレット、一致しないとき、読めないときは null。
    /// 申し込みの画面の今のチェック(ContentsFinder.IsMinimalIL など)は、入場後に変えられるので使わない。
    /// 突入後もこの値が残るか(ログインし直し、再接続のあと)はゲーム内で未確認。
    /// </summary>
    private static unsafe DutyEntrySettings? ReadDutyEntry(uint contentId)
    {
        if (contentId == 0)
        {
            return null;
        }

        var finder = FFXIVClientStructs.FFXIV.Client.Game.UI.ContentsFinder.Instance();
        if (finder == null)
        {
            return null;
        }

        var queue = finder->QueueInfo;
        if (queue.PoppedQueueEntry.ContentType != FFXIVClientStructs.FFXIV.Client.UI.Agent.ContentsType.Regular || queue.PoppedQueueEntry.Id != contentId)
        {
            return null;
        }

        return new DutyEntrySettings(
            queue.PoppedContentIsUnrestrictedParty, queue.PoppedContentIsLevelSync, queue.PoppedContentIsMinimalIL, queue.PoppedContentIsSilenceEcho);
    }

    /// <summary>ジョブと、その元のクラスの特性。常に英語の説明文を使う。</summary>
    private IReadOnlyList<(int Level, string Description)> TraitsOf(ClassJob job)
    {
        if (!traits.TryGetValue(job.RowId, out var found))
        {
            var text = dataManager.GetExcelSheet<TraitTransient>(ClientLanguage.English);
            traits[job.RowId] = found = dataManager.GetExcelSheet<Trait>()
                .Where(t => t.ClassJob.RowId != 0 && (t.ClassJob.RowId == job.RowId || t.ClassJob.RowId == job.ClassJobParent.RowId))
                .Select(t => ((int)t.Level, text.GetRowOrDefault(t.RowId)?.Description.ExtractText() ?? string.Empty)).ToList();
        }

        return found;
    }
}
