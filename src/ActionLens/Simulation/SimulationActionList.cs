// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Profiles;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace ActionLens.Simulation;

/// <summary>シミュレーションで示すアクションと、恒常的な上位置換で隠したアクション。</summary>
public sealed record SimulationActions(IReadOnlyList<uint> Visible, IReadOnlyList<ActionUpgrade> Hidden);

/// <summary>
/// プロファイルのジョブ・実効レベルで習得レベルに達しているアクション。ジョブクエストなどの習得条件は判定しない(現在のキャラクターの状態を使わない)。
/// 特性による恒常的な上位置換(<see cref="TraitUpgrades"/>)で置き換わった旧アクションは隠す。
/// </summary>
public sealed class SimulationActionList(IDataManager dataManager)
{
    private readonly Dictionary<uint, (IReadOnlyList<JobAction> Actions, IReadOnlyList<ActionUpgrade> Upgrades)> cache = [];

    public SimulationActions Find(int classJobId, int level)
    {
        var (all, upgrades) = ForJob((uint)classJobId);
        var replaced = TraitUpgrades.Replaced(upgrades, all, level);
        var learned = all.Where(a => a.Level <= level).ToList();
        return new(
            [.. learned.Where(a => !replaced.Contains(a.Id)).Select(a => a.Id)],
            [.. upgrades.Where(u => replaced.Contains(u.FromId) && u.Level <= level && learned.Any(a => a.Id == u.FromId))]);
    }

    /// <summary>アクションのアイコンの ID(Action シートの Icon)。ゲーム内のアイコンを Dalamud のテクスチャ取得で表示する。</summary>
    public uint Icon(uint actionId) => dataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId)?.Icon ?? 0;

    public string Name(uint actionId, ClientLanguage language) =>
        dataManager.GetExcelSheet<LuminaAction>(language).GetRowOrDefault(actionId)?.Name.ExtractText() ?? actionId.ToString();

    private (IReadOnlyList<JobAction> Actions, IReadOnlyList<ActionUpgrade> Upgrades) ForJob(uint classJobId)
    {
        if (cache.TryGetValue(classJobId, out var found))
        {
            return found;
        }

        var job = dataManager.GetExcelSheet<ClassJob>(ClientLanguage.English).GetRowOrDefault(classJobId);
        var parent = job?.ClassJobParent.RowId ?? 0;
        bool OfJob(uint id) => id == classJobId || (parent != 0 && id == parent);

        // ロールアクションなどは ClassJobCategory の列(ジョブの略称)で判定する。
        var column = job is { } j ? typeof(ClassJobCategory).GetProperty(j.Abbreviation.ExtractText()) : null;
        var categories = dataManager.GetExcelSheet<ClassJobCategory>();
        bool InCategory(uint row) =>
            column != null && categories.GetRowOrDefault(row) is { } c && column.GetValue(c) is true;

        var actions = dataManager.GetExcelSheet<LuminaAction>(ClientLanguage.English)
            .Where(a => a.IsPlayerAction && !a.IsPvP && a.ClassJobLevel > 0 && (OfJob(a.ClassJob.RowId) || InCategory(a.ClassJobCategory.RowId)))
            .Select(a => new JobAction(a.RowId, a.Name.ExtractText(), a.ClassJobLevel))
            .OrderBy(a => a.Level).ThenBy(a => a.Id)
            .ToList();

        // 置換は英語の特性の説明文から読む(ゲームデータに置換の列はない)。読めない特性では何も隠さない。
        var transient = dataManager.GetExcelSheet<TraitTransient>(ClientLanguage.English);
        var traits = dataManager.GetExcelSheet<Trait>(ClientLanguage.English)
            .Where(t => t.Level > 0 && OfJob(t.ClassJob.RowId))
            .Select(t => new TraitText(t.RowId, (int)t.ClassJob.RowId, t.Level, transient.GetRowOrDefault(t.RowId)?.Description.ExtractText() ?? string.Empty));
        var (upgrades, _) = TraitUpgrades.Resolve(traits, actions);

        found = (actions, upgrades);
        cache[classJobId] = found;
        return found;
    }
}
