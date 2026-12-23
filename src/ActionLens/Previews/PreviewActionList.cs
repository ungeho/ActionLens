// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;
using ActionLens.Simulation;
using ActionLens.Tooltip;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace ActionLens.Previews;

/// <summary>プレビューで選べるジョブとアクション。</summary>
/// <remarks>
/// 対象は tools/ActionAreaReport と同じ: ホットバーに登録できる PvE アクションと、同じ区分の、説明文がある変化先などのアクション。
/// 現在のキャラクターの習得状況は使わない。
/// </remarks>
public sealed class PreviewActionList(IDataManager dataManager, SimulationActionList names)
{
    private readonly Dictionary<uint, IReadOnlyList<(uint Id, int Level)>> cache = [];
    private IReadOnlyList<uint>? jobs;
    private (uint Job, int Level, IReadOnlyList<uint> Actions)? last;

    /// <summary>戦闘クラス・ジョブ(ClassJobCategory が 30 か 31)。並びはゲームの表示順。</summary>
    public IReadOnlyList<uint> Jobs => jobs ??= [.. dataManager.GetExcelSheet<ClassJob>()
        .Where(j => j.RowId != 0 && j.ClassJobCategory.RowId is 30 or 31 && j.Name.ExtractText().Length > 0)
        .OrderBy(j => j.JobIndex == 0).ThenBy(j => j.UIPriority).ThenBy(j => j.RowId).Select(j => j.RowId)];

    /// <summary>習得レベルに達しているアクション。特性で置き換わった旧アクションは除く。</summary>
    public IReadOnlyList<uint> Find(uint job, int level)
    {
        // 画面が毎フレーム呼ぶので、最後の結果を使い回す。
        if (last is { } l && l.Job == job && l.Level == level)
        {
            return l.Actions;
        }

        var replaced = names.Find((int)job, level).Hidden.Select(u => u.FromId).ToHashSet();
        IReadOnlyList<uint> found = [.. ForJob(job).Where(a => a.Level <= level && !replaced.Contains(a.Id)).Select(a => a.Id)];
        last = (job, level, found);
        return found;
    }

    public bool Contains(uint job, uint actionId) => ForJob(job).Any(a => a.Id == actionId);

    public RawActionData? Raw(uint actionId) =>
        dataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId) is { } row ? SheetActionCatalog.ToRaw(row) : null;

    public string Name(uint actionId, ClientLanguage language) => names.Name(actionId, language);

    public uint Icon(uint actionId) => names.Icon(actionId);

    private IReadOnlyList<(uint Id, int Level)> ForJob(uint job)
    {
        if (cache.TryGetValue(job, out var found))
        {
            return found;
        }

        // Lumina.Excel にまだ列がないジョブは、区分の英語名に略号が含まれるかで判定する。
        var abbreviation = dataManager.GetExcelSheet<ClassJob>(ClientLanguage.English).GetRowOrDefault(job)?.Abbreviation.ExtractText() ?? string.Empty;
        var column = typeof(ClassJobCategory).GetProperty(abbreviation);
        var categories = dataManager.GetExcelSheet<ClassJobCategory>(ClientLanguage.English)
            .Where(c => c.RowId != 0 && (column != null ? column.GetValue(c) is true : c.Name.ExtractText().Split(' ').Contains(abbreviation)))
            .Select(c => c.RowId).ToHashSet();
        var actions = dataManager.GetExcelSheet<LuminaAction>()
            .Where(a => !a.IsPvP && a.ClassJob.RowId is not (>= 8 and <= 18) && categories.Contains(a.ClassJobCategory.RowId) && a.Name.ExtractText().Length > 0).ToList();
        var used = actions.Where(a => a.IsPlayerAction).Select(a => a.ClassJobCategory.RowId).ToHashSet();
        var descriptions = dataManager.GetExcelSheet<ActionTransient>();
        found = [.. actions
            .Where(a => a.IsPlayerAction || (used.Contains(a.ClassJobCategory.RowId) && descriptions.GetRowOrDefault(a.RowId)?.Description.IsEmpty == false))
            .Select(a => (a.RowId, (int)a.ClassJobLevel)).OrderBy(a => a.Item2).ThenBy(a => a.RowId)];
        cache[job] = found;
        return found;
    }
}
