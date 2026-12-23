// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using ActionKind = ActionLens.Core.Speed.ActionKind;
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
    private readonly Dictionary<uint, HashSet<int>?> jobs = [];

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
            action.AdditionalCooldownGroup, action.MaxCharges)
        {
            Kind = action.ActionCategory.RowId is 2 or 3 or 4 ? (ActionKind)action.ActionCategory.RowId : ActionKind.Unknown,
            UsableJobs = UsableJobs(action.ClassJobCategory.RowId),
        };
    }

    /// <summary>ClassJobCategory の列(ジョブの略称)から、使えるクラス・ジョブを求める。</summary>
    private HashSet<int>? UsableJobs(uint category)
    {
        if (!jobs.TryGetValue(category, out var found))
        {
            found = dataManager.GetExcelSheet<ClassJobCategory>().GetRowOrDefault(category) is { } row
                ? [.. dataManager.GetExcelSheet<ClassJob>(ClientLanguage.English)
                    .Where(j => typeof(ClassJobCategory).GetProperty(j.Abbreviation.ExtractText())?.GetValue(row) is true).Select(j => (int)j.RowId)]
                : null;
            jobs[category] = found;
        }

        return found;
    }
}
