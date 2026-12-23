// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace ActionLens.Tooltip;

/// <summary>ゲームデータの英語シートからアクションを引く。</summary>
/// <remarks>
/// 英語のシートは日本語クライアントのデータにも含まれる。
/// 常に英語版を解析するので、クライアントの言語で計算結果が変わらない。
/// </remarks>
public sealed class SheetActionCatalog(IDataManager dataManager) : IActionCatalog
{
    private readonly Dictionary<uint, ActionFacts?> cache = [];

    public ActionFacts? Find(uint actionId)
    {
        if (!cache.TryGetValue(actionId, out var facts))
        {
            cache[actionId] = facts = Load(actionId);
        }

        return facts;
    }

    public static RawActionData ToRaw(LuminaAction action) => new(
        action.RowId, action.CastType, action.Range, action.EffectRange, action.XAxisModifier,
        action.TargetArea, action.CanTargetSelf, action.CanTargetParty, action.CanTargetHostile, action.IsPvP);

    private ActionFacts? Load(uint actionId)
    {
        if (dataManager.GetExcelSheet<LuminaAction>(ClientLanguage.English).GetRowOrDefault(actionId) is not { } action)
        {
            return null;
        }

        var description = dataManager.GetExcelSheet<ActionTransient>(ClientLanguage.English)
            .GetRowOrDefault(actionId)?.Description.ToMacroString();
        return new ActionFacts(
            actionId, action.Name.ExtractText(), description ?? string.Empty,
            action.ClassJobLevel, action.Cast100ms, action.Recast100ms, action.CooldownGroup, action.UnlockLink.RowId, ToRaw(action),
            action.AdditionalCooldownGroup, action.MaxCharges);
    }
}
