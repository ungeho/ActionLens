// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Numerics;
using ActionLens.Core.Profiles;
using ActionLens.Core.Settings;
using ActionLens.Localization;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace ActionLens.Windows;

/// <summary>
/// シンク条件の再現ガイド(設計 13)。攻略先(絶・異聞・異聞零式)を選ぶと、実効レベル・IL の上限と、
/// 同じシンクになりうるキャプチャの場所の候補を示す。情報を示すだけで、コンテンツファインダーの操作はしない。
/// </summary>
/// <remarks>
/// 候補はゲームデータから版ごとに計算し、同梱の記録(確かめた事実)と分けて示す。記録のない候補を確認済みとして扱わない。
/// 選んだ攻略先は画面の状態だけで、プロファイルには保存しない(キャプチャ元と攻略先を混同しない)。
/// </remarks>
public sealed class SyncGuideWindow : Window
{
    private readonly IDataManager dataManager;
    private readonly Localizer localizer;
    private readonly Func<StatsProfile?> currentProfile;
    private readonly SyncRecordSet records = SyncRecordSet.LoadEmbedded();

    private Vector4 helpColor = new(0.8f, 0.8f, 0.8f, 1);
    private IReadOnlyList<DutySync>? duties;
    private IReadOnlyList<SyncTarget>? targets;
    private uint selected;

    public SyncGuideWindow(IDataManager dataManager, Localizer localizer, Func<StatsProfile?> currentProfile)
        : base("Sync guide###ActionLensSyncGuide")
    {
        this.dataManager = dataManager;
        this.localizer = localizer;
        this.currentProfile = currentProfile;
        Size = new Vector2(520, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(340, 300), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
    }

    public override void PreDraw() => WindowName = $"{Get("Title")}###ActionLensSyncGuide";

    public override void Draw()
    {
        var style = ImGui.GetStyle();
        var background = style.Colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        helpColor = ReadableColors.Help(ReadableColors.Over(style.Colors[(int)ImGuiCol.Text], background), background);

        duties ??= LoadDuties();
        targets ??= SyncGuide.Targets(duties);

        Help(Get("Intro"));
        ImGui.Spacing();
        DrawTargetCombo();
        if (targets.FirstOrDefault(t => t.Duty.Id == selected) is not { } target)
        {
            Help(Get("SelectTarget"));
            DrawGeneralNotes();
            return;
        }

        var result = SyncGuide.Find(target, duties, LevelItemLevel, records);
        Section();
        DrawTarget(target, result);
        DrawProfile(target);
        Section();
        DrawCandidates(result);
        Section();
        DrawGeneralNotes();
    }

    private void DrawTargetCombo()
    {
        var current = targets!.FirstOrDefault(t => t.Duty.Id == selected);
        ImGui.SetNextItemWidth(Math.Min(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 26));
        using var combo = ImRaii.Combo("##target", current != null ? TargetLabel(current) : Get("SelectTargetShort"));
        if (!combo)
        {
            return;
        }

        foreach (var group in targets!.GroupBy(t => t.Kind))
        {
            ImGui.TextDisabled(Get($"Kind.{group.Key}"));
            foreach (var t in group)
            {
                if (ImGui.Selectable($"{TargetLabel(t)}##{t.Duty.Id}", t.Duty.Id == selected))
                {
                    selected = t.Duty.Id;
                }
            }
        }
    }

    private void DrawTarget(SyncTarget target, SyncGuideResult result)
    {
        var d = target.Duty;
        ImGui.TextUnformatted(Name(d.Id));
        using (var table = ImRaii.Table("##target-info", 2, ImGuiTableFlags.SizingFixedFit))
        {
            if (table)
            {
                SetupColumns();
                Row(Get("Kind"), Get($"Kind.{target.Kind}"));
                Row(Get("Level"), d.Level > 0 ? d.Level.ToString(CultureInfo.CurrentCulture) : Get("Missing"));
                Row(Get("ItemLevelSync"), d.ItemLevelSync > 0 ? d.ItemLevelSync.ToString(CultureInfo.CurrentCulture) : Get("ItemLevelSyncMissingShort"));
            }
        }

        if (result.Missing is { } missing)
        {
            Warning(Get($"Missing.{missing}"), ImGuiColors.DalamudOrange);
        }
    }

    /// <summary>選んでいるプロファイルのキャプチャ元と攻略先を比べる(キャプチャ元は攻略先ではない)。</summary>
    private void DrawProfile(SyncTarget target)
    {
        if (currentProfile() is not { } profile)
        {
            return;
        }

        ImGui.Spacing();
        var c = profile.Conditions;
        var source = c.ContentFinderConditionId != 0 ? Name(c.ContentFinderConditionId) : Get("NoContent");
        var cap = c.ItemLevelCap is { } il ? il.ToString(CultureInfo.CurrentCulture) : Get("Unknown");
        Help(Fill("ProfileSource", profile.Name, source, c.Level, cap));
        var match = SyncGuide.Compare(profile, target.Duty, Duty(c.ContentFinderConditionId));
        var color = match switch
        {
            CaptureSyncMatch.SyncDiffers => ImGuiColors.DalamudOrange,
            CaptureSyncMatch.Unknown => helpColor,
            _ => ImGui.GetStyle().Colors[(int)ImGuiCol.Text],
        };
        Warning(Get($"Compare.{match}"), color);
    }

    private void DrawCandidates(SyncGuideResult result)
    {
        ImGui.TextUnformatted(Fill("Candidates", result.Candidates.Count));
        if (result.Missing != null)
        {
            return;
        }

        if (result.Candidates.Count == 0)
        {
            Help(Get("NoCandidates"));
            return;
        }

        foreach (var c in result.Candidates)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted($"{Name(c.Duty.Id)}  [{RecordLabel(c)}]");
            using var indent = ImRaii.PushIndent(ImGui.GetFontSize(), false);
            using (var table = ImRaii.Table($"##c{c.Duty.Id}{c.Match}", 2, ImGuiTableFlags.SizingFixedFit))
            {
                if (table)
                {
                    SetupColumns();
                    var il = c.Duty.ItemLevelSync > 0 ? c.Duty.ItemLevelSync.ToString(CultureInfo.CurrentCulture) : Get("ItemLevelSyncMissingShort");
                    Row(Get("Match"), Get($"Match.{c.Match}"));
                    Row(Get("CandidateSync"), Fill("CandidateSyncValue", c.Duty.Level, il, c.Duty.ItemLevelRequired));
                    Row(Get("Entry"), Get($"Entry.{c.Match}"));
                    Row(Get("AfterEntry"), Fill("AfterEntryValue", result.Target.Duty.Level, AfterEntryItemLevel(result.Target)));
                    Row(Get("Solo"), Get(c.SoloCandidate ? "SoloCandidate" : "SoloNo"));
                    Row(Get("SyncRecord"), SyncRecordText(c));
                    Row(Get("HealingInputs"), Get($"Repro.{c.HealingInputs}"));
                    Row(Get("MaxHpAndDefense"), Get($"Repro.{c.MaxHpAndDefense}") + (c.MaxHpByAnalogy ? Get("ByAnalogy") : string.Empty));
                }
            }

            DrawEntrySettings(c);

            if (c.Pair?.Note is { Length: > 0 } note && localizer.Get($"Sync.Note.{note}") is var text && text != $"Sync.Note.{note}")
            {
                Help(text);
            }

            if (c.VariantLike)
            {
                Warning(Get("VariantWarning"), ImGuiColors.DalamudOrange);
            }

            if (c.ObservationOutdated)
            {
                Warning(Get("ObservationOutdated"), ImGuiColors.DalamudOrange);
            }
        }
    }

    /// <summary>
    /// コンテンツファインダーの設定の ON・OFF(名前は Addon シートから引く)。記録があれば記録の値、なければ一致の種類からの目安。
    /// 分からない項目は「未記録」と書き、推測で埋めない。
    /// </summary>
    private void DrawEntrySettings(SyncCandidate c)
    {
        Help(Get(c.EntryRecorded ? "EntryRecorded" : "EntryDefault"));
        using var table = ImRaii.Table($"##entry{c.Duty.Id}{c.Match}", 2, ImGuiTableFlags.SizingFixedFit);
        if (!table)
        {
            return;
        }

        SetupColumns();
        var values = c.Entry.Values;
        for (var i = 0; i < SyncEntry.AddonRows.Count; i++)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(AddonText(SyncEntry.AddonRows[i]));
            ImGui.TableNextColumn();
            switch (values[i])
            {
                case true:
                    ImGui.TextColored(ImGuiColors.HealerGreen, Get("On"));
                    break;
                case false:
                    ImGui.TextUnformatted(Get("Off"));
                    break;
                default:
                    Help(Get("NotRecordedShort"));
                    break;
            }
        }
    }

    /// <summary>入場後に確かめる IL の上限(攻略先と同じ値になるはず。キャプチャの要約にも出る)。</summary>
    private static string AfterEntryItemLevel(SyncTarget target) => target.Duty.ItemLevelSync.ToString(CultureInfo.CurrentCulture);

    private string AddonText(uint row)
    {
        var language = localizer.DataLanguage == ClientLanguage.Japanese ? ClientLanguage.Japanese : ClientLanguage.English;
        var text = dataManager.GetExcelSheet<Addon>(language).GetRowOrDefault(row)?.Text.ExtractText();
        return string.IsNullOrWhiteSpace(text) ? $"Addon {row}" : text;
    }

    private void DrawGeneralNotes()
    {
        ImGui.Spacing();
        foreach (var key in new[] { "NoteSyncVsStats", "NoteSettings", "NoteEcho", "NoteSource", "NoteNoAutomation" })
        {
            Help("・" + Get(key));
        }
    }

    private string RecordLabel(SyncCandidate c) =>
        c.Pair is { } p ? Get($"Status.{p.Status}") : c.Observation != null && !c.ObservationOutdated ? Get("Status.SyncObserved") : Get("Status.DataOnly");

    private string SyncRecordText(SyncCandidate c)
    {
        if (c.Observation is not { } o)
        {
            return Get("SyncNotObserved");
        }

        var text = Fill("SyncObservedValue", o.Level, o.ItemLevelCap, Get($"Party.{o.Party}"), o.Date, o.GameVersion);
        return c.ObservationOutdated ? $"{text} {Get("OutdatedShort")}" : text;
    }

    private string TargetLabel(SyncTarget t) =>
        Fill("TargetLabel", Name(t.Duty.Id), t.Duty.Level, t.Duty.ItemLevelSync > 0 ? t.Duty.ItemLevelSync.ToString(CultureInfo.CurrentCulture) : "?");

    private IReadOnlyList<DutySync> LoadDuties() =>
    [
        .. dataManager.GetExcelSheet<ContentFinderCondition>().Where(c => c.ClassJobLevelSync > 0).Select(c => new DutySync(
            c.RowId, c.ContentType.RowId, c.ContentMemberType.RowId, c.ClassJobLevelSync, c.ItemLevelSync, c.ItemLevelRequired,
            c.AllowUndersized, c.AllowMinimumIL, c.PvP)),
    ];

    private DutySync? Duty(uint id) => id == 0 ? null : duties?.FirstOrDefault(d => d.Id == id);

    private int? LevelItemLevel(int level) =>
        dataManager.GetExcelSheet<ParamGrow>().GetRowOrDefault((uint)level) is { ItemLevelSync: > 0 } row ? row.ItemLevelSync : null;

    /// <summary>コンテンツの名前は、表示の言語のシートから引く(独自に訳さない)。</summary>
    private string Name(uint id)
    {
        var language = localizer.DataLanguage == ClientLanguage.Japanese ? ClientLanguage.Japanese : ClientLanguage.English;
        var name = dataManager.GetExcelSheet<ContentFinderCondition>(language).GetRowOrDefault(id)?.Name.ExtractText();
        return string.IsNullOrWhiteSpace(name) ? Fill("UnnamedContent", id) : name;
    }

    /// <summary>ラベルの列は文字に合わせ、値の列は残りの幅で折り返す。</summary>
    private static void SetupColumns()
    {
        ImGui.TableSetupColumn("##label", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("##value", ImGuiTableColumnFlags.WidthStretch);
    }

    private void Row(string label, string value)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        using (ImRaii.PushColor(ImGuiCol.Text, helpColor))
        {
            ImGui.TextUnformatted(label);
        }

        ImGui.TableNextColumn();
        ImGui.TextWrapped(value);
    }

    private static void Section()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void Help(string text)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, helpColor))
        {
            ImGui.TextWrapped(text);
        }
    }

    private static void Warning(string text, Vector4 color)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, color))
        {
            ImGui.TextWrapped(text);
        }
    }

    private string Get(string key) => localizer.Get($"Sync.{key}");

    private string Fill(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
