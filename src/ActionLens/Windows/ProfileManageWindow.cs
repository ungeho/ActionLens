// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Numerics;
using ActionLens.Core.Profiles;
using ActionLens.Core.Settings;
using ActionLens.Localization;
using ActionLens.Simulation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace ActionLens.Windows;

/// <summary>
/// 能力値プロファイルの管理(複数の名前の変更と削除)。回復量シミュレーションの「プロファイルを管理」から開く。
/// シミュレーションの選択に依存せず、全件を扱う。
/// </summary>
/// <remarks>
/// 名前は一覧の中で個別に編集し、選んだものには置換・接頭辞・接尾辞をまとめて当てられる(変更前と変更後を示してから一覧に反映)。
/// 保存は確認(変更前 → 変更後)の後に1回の保存で行い、削除も確認(件数と名前。検索で隠れた対象とシミュレーションで選択中のものを明示)の後に1回の保存で行う。
/// 保存できない状態(読めなかったファイル)では変更できない。保存の失敗とキャンセルでは、既存のデータを変えない。
/// 広い幅では表、狭い幅では名前を主行にした縦積み(共有の画面と同じ)。高さは中身に合わせる。
/// </remarks>
public sealed class ProfileManageWindow : Window
{
    private const int MaximumRows = 12;
    private const int NameBufferBytes = 1024;

    private readonly StatsProfileRepository repository;
    private readonly Localizer localizer;
    private readonly IDataManager dataManager;
    private readonly Func<StatsProfile, string?> importMarker;
    private readonly Func<(string? A, string? B)> simulatorSelection;
    private Vector4 helpColor = new(0.8f, 0.8f, 0.8f, 1);

    private readonly HashSet<string> selection = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> edits = new(StringComparer.Ordinal);
    private string filter = string.Empty;
    private string find = string.Empty;
    private string replacement = string.Empty;
    private string prefix = string.Empty;
    private string suffix = string.Empty;
    private readonly List<(string Text, Vector4 Color)> messages = [];
    private float contentHeight;

    // 確認の画面に出す内容(開いた時点のもの)。
    private IReadOnlyList<ProfileRename> pendingRenames = [];
    private IReadOnlyList<StatsProfile> pendingDeletes = [];

    /// <param name="importMarker">取り込んだプロファイルの補助の表示(シミュレーションの画面と同じ)。</param>
    /// <param name="simulatorSelection">シミュレーションで A・B に選択中のプロファイルの ID(削除の確認で示す)。</param>
    public ProfileManageWindow(
        StatsProfileRepository repository, Localizer localizer, IDataManager dataManager, Func<StatsProfile, string?> importMarker,
        Func<(string? A, string? B)> simulatorSelection)
        : base("Manage###ActionLensProfileManage")
    {
        this.repository = repository;
        this.localizer = localizer;
        this.dataManager = dataManager;
        this.importMarker = importMarker;
        this.simulatorSelection = simulatorSelection;
        Size = new Vector2(640, 320);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    /// <summary>開く。前の編集と選択は捨てる(保存していない編集は既存のデータに影響しない)。</summary>
    public void Show()
    {
        selection.Clear();
        edits.Clear();
        messages.Clear();
        IsOpen = true;
        BringToFront();
    }

    public override void PreDraw()
    {
        WindowName = $"{Get("Title")}###ActionLensProfileManage";

        // 高さは中身に合わせる(共有の画面と同じ)。
        const float minimumWidth = 360f;
        if (contentHeight <= 0)
        {
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(minimumWidth, 160), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
            return;
        }

        var height = Math.Min(contentHeight, ImGui.GetMainViewport().Size.Y * 0.9f) / ImGuiHelpers.GlobalScale;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(minimumWidth, height), MaximumSize = new Vector2(float.MaxValue, height) };
    }

    public override void Draw()
    {
        var style = ImGui.GetStyle();
        var background = style.Colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        helpColor = ReadableColors.Help(ReadableColors.Over(style.Colors[(int)ImGuiCol.Text], background), background);

        var profiles = repository.Profiles;
        var ids = profiles.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        selection.IntersectWith(ids);
        foreach (var gone in edits.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            edits.Remove(gone);
        }

        if (!repository.CanSave)
        {
            Warning(Get("CannotSave"), ImGuiColors.DalamudRed);
        }

        if (profiles.Count == 0)
        {
            Help(Get("NoProfiles"));
            DrawMessages();
            Measure();
            return;
        }

        using (ImRaii.Disabled(!repository.CanSave))
        {
            var shown = DrawFilterAndSelection(profiles);
            if (Narrow())
            {
                DrawStacked(shown);
            }
            else
            {
                DrawTable(shown);
            }

            DrawBulkRename(profiles);
            DrawMessages();
            DrawActions(profiles, shown);
        }

        DrawRenameConfirm();
        DrawDeleteConfirm();
        Measure();
    }

    private void Measure()
    {
        var style = ImGui.GetStyle();
        contentHeight = ImGui.GetCursorPosY() - style.ItemSpacing.Y + style.WindowPadding.Y;
    }

    // ---- 絞り込みと選択 ----

    private IReadOnlyList<StatsProfile> DrawFilterAndSelection(IReadOnlyList<StatsProfile> profiles)
    {
        ImGui.SetNextItemWidth(Math.Min(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 16));
        ImGui.InputTextWithHint("##filter", Get("Filter"), ref filter, 64);
        IReadOnlyList<StatsProfile> shown = filter.Length == 0 ? profiles : [.. profiles.Where(Matches)];

        var flow = new ProfileShareWindow.Flow();
        void Button(string label, System.Action action, bool enabled)
        {
            flow.Next(ButtonWidth(label));
            using (ImRaii.Disabled(!enabled))
            {
                if (ImGui.SmallButton(label))
                {
                    action();
                }
            }
        }

        Button(Get("SelectShown"), () => selection.UnionWith(shown.Select(p => p.Id)), shown.Any(p => !selection.Contains(p.Id)));
        Button(Get("SelectNone"), selection.Clear, selection.Count > 0);
        var hidden = selection.Count(id => shown.All(p => p.Id != id));
        var count = hidden > 0 ? Fill("SelectedHidden", selection.Count, hidden) : Fill("Selected", selection.Count);
        flow.Next(ImGui.CalcTextSize(count).X);
        ImGui.TextColored(helpColor, count);
        return shown;
    }

    private bool Matches(StatsProfile p) =>
        p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || JobName(p.Conditions.ClassJobId).Contains(filter, StringComparison.OrdinalIgnoreCase)
        || (p.Conditions.ContentFinderConditionId != 0 && ContentName(p.Conditions.ContentFinderConditionId).Contains(filter, StringComparison.OrdinalIgnoreCase));

    // ---- 一覧 ----

    /// <summary>広い幅: 表(選択、名前の編集、ジョブ、IL の上限、コンテンツ、キャプチャ日時、出どころ)。</summary>
    private void DrawTable(IReadOnlyList<StatsProfile> shown)
    {
        using var table = ListTable("##manage-list", 7, shown.Count, uniformRows: true);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##check", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn(Share("ColumnName"), ImGuiTableColumnFlags.WidthStretch, 3.2f);
        ImGui.TableSetupColumn(Share("ColumnJob"), ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableSetupColumn(Get("ColumnItemLevelCap"), ImGuiTableColumnFlags.WidthStretch, 0.9f);
        ImGui.TableSetupColumn(Get("ColumnContent"), ImGuiTableColumnFlags.WidthStretch, 1.6f);
        ImGui.TableSetupColumn(Share("ColumnCaptured"), ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableSetupColumn(Get("ColumnOrigin"), ImGuiTableColumnFlags.WidthStretch, 0.9f);
        ImGui.TableHeadersRow();
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(shown.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var p = shown[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                Checkbox(p);
                ImGui.TableNextColumn();
                NameInput(p);
                Cell(JobLevel(p));
                Cell(ItemLevelCap(p));
                Cell(Content(p));
                Cell(Date(p.Conditions.CapturedAtUtc));
                Cell(importMarker(p) ?? "-");
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private void Cell(string text)
    {
        ImGui.TableNextColumn();
        ImGui.TextColored(helpColor, text);
        if (ImGui.IsItemHovered() && ImGui.CalcTextSize(text).X > ImGui.GetItemRectSize().X - 1)
        {
            ImGui.SetTooltip(text);
        }
    }

    /// <summary>狭い幅: 名前の編集を主行、ジョブ・IL の上限・コンテンツ・キャプチャ日時・取り込みの表示を補助行にする(折り返して見切れない)。</summary>
    private void DrawStacked(IReadOnlyList<StatsProfile> shown)
    {
        using var table = ListTable("##manage-stacked", 2, shown.Count, uniformRows: false);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("##check", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("##profile", ImGuiTableColumnFlags.WidthStretch);
        foreach (var p in shown)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Checkbox(p);
            ImGui.TableNextColumn();
            NameInput(p);
            var auxiliary = new List<string> { JobLevel(p), ItemLevelCap(p), Content(p), Date(p.Conditions.CapturedAtUtc) };
            if (importMarker(p) is { } marker)
            {
                auxiliary.Add(marker);
            }

            Help(string.Join(Separator, auxiliary));
        }
    }

    private void Checkbox(StatsProfile p)
    {
        var on = selection.Contains(p.Id);
        if (ImGui.Checkbox($"##sel{p.Id}", ref on))
        {
            if (on)
            {
                selection.Add(p.Id);
            }
            else
            {
                selection.Remove(p.Id);
            }
        }
    }

    /// <summary>名前の編集欄。保存した名前から始める(取り込みの表示は入れない)。変えたものは色で、使えない名前は赤で示す。</summary>
    private void NameInput(StatsProfile p)
    {
        var text = edits.TryGetValue(p.Id, out var edited) ? edited : p.Name;
        var error = ProfileManagement.Check(text);
        var changed = text.Trim() != p.Name;
        ImGui.SetNextItemWidth(-1);
        using (ImRaii.PushColor(ImGuiCol.Text, error != null ? ImGuiColors.DalamudRed : ImGuiColors.DalamudOrange, changed || error != null))
        {
            if (ImGui.InputText($"##name{p.Id}", ref text, NameBufferBytes))
            {
                if (text == p.Name)
                {
                    edits.Remove(p.Id);
                }
                else
                {
                    edits[p.Id] = text;
                }
            }
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(error is { } e ? Get($"NameError.{e}") : changed ? Fill("NameChangedFrom", p.Name) : p.Name);
        }
    }

    // ---- 一括の名前の変更 ----

    /// <summary>選んだものに、置換・接頭辞・接尾辞をまとめて当てる。変更前と変更後を示し、「一覧に反映」で編集に入れる(保存はまだしない)。</summary>
    private void DrawBulkRename(IReadOnlyList<StatsProfile> profiles)
    {
        if (!ImGui.CollapsingHeader(Fill("BulkTitle", selection.Count)))
        {
            return;
        }

        // 入力欄の上に常に見えるラベルを付ける(ヒントの文字は入力すると消えるため。2026-12-22、ゲーム内確認の指摘)。
        // ラベルと入力欄を1組として横に並べ、入らなければ折り返す。
        var width = Math.Min(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 12);
        var flow = new ProfileShareWindow.Flow();
        void Input(string id, string label, ref string value)
        {
            flow.Next(width);
            ImGui.BeginGroup();
            ImGui.TextColored(helpColor, label);
            ImGui.SetNextItemWidth(width);
            ImGui.InputText(id, ref value, 256);
            ImGui.EndGroup();
        }

        Input("##find", Get("BulkFind"), ref find);
        Input("##replace", Get("BulkReplace"), ref replacement);
        Input("##prefix", Get("BulkPrefix"), ref prefix);
        Input("##suffix", Get("BulkSuffix"), ref suffix);

        // 今の編集(なければ保存した名前)に当てた結果。変わるものだけを示す。
        var preview = profiles.Where(p => selection.Contains(p.Id))
            .Select(p =>
            {
                var before = edits.TryGetValue(p.Id, out var e) ? e.Trim() : p.Name;
                return (p.Id, Before: before, After: ProfileManagement.Bulk(before, find, replacement, prefix, suffix));
            })
            .Where(x => x.After != x.Before)
            .ToList();
        if (selection.Count == 0)
        {
            Help(Get("BulkNoSelection"));
            return;
        }

        if (preview.Count == 0)
        {
            Help(Get("BulkNoChange"));
            return;
        }

        Help(Fill("BulkPreview", preview.Count));
        DrawRenameTable("##bulk-preview", preview.Select(x => (x.Before, x.After)).ToList());
        var invalid = preview.Any(x => ProfileManagement.Check(x.After) != null);
        using (ImRaii.Disabled(invalid))
        {
            if (ImGui.Button(Get("BulkApply")))
            {
                foreach (var x in preview)
                {
                    edits[x.Id] = x.After;
                }

                messages.Clear();
                messages.Add((Fill("BulkApplied", preview.Count), helpColor));
            }
        }
    }

    /// <summary>
    /// 変更前 → 変更後の表。2つの列は同じ幅にし、長い名前は折り返す。狭い幅では、1件ごとに「変更前」「変更後」を縦に積む。
    /// 使えない名前は赤で理由を示す。
    /// </summary>
    private void DrawRenameTable(string id, IReadOnlyList<(string Before, string After)> rows)
    {
        var stacked = ImGui.GetContentRegionAvail().X < ImGui.GetFontSize() * 24;
        using var table = ListTable(id, stacked ? 1 : 2, rows.Count, uniformRows: false);
        if (!table)
        {
            return;
        }

        if (stacked)
        {
            ImGui.TableSetupColumn("##rename", ImGuiTableColumnFlags.WidthStretch);
            foreach (var (before, after) in rows)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                Help($"{Get("Before")}: {before}");
                AfterText($"{Get("After")}: ", after);
            }

            return;
        }

        ImGui.TableSetupColumn(Get("Before"), ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableSetupColumn(Get("After"), ImGuiTableColumnFlags.WidthStretch, 1);
        ImGui.TableHeadersRow();
        foreach (var (before, after) in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Help(before);
            ImGui.TableNextColumn();
            AfterText(string.Empty, after);
        }
    }

    private void AfterText(string label, string after)
    {
        if (ProfileManagement.Check(after) is { } error)
        {
            Warning($"{label}{after}  ({Get($"NameError.{error}")})", ImGuiColors.DalamudRed);
        }
        else
        {
            ImGui.TextWrapped(label + after);
        }
    }

    // ---- 保存と削除 ----

    private void DrawActions(IReadOnlyList<StatsProfile> profiles, IReadOnlyList<StatsProfile> shown)
    {
        var renames = ProfileManagement.Changes(profiles, edits);
        var invalid = renames.Count(r => ProfileManagement.Check(r.After) != null);
        var flow = new ProfileShareWindow.Flow();

        var save = Fill("SaveNames", renames.Count);
        flow.Next(ButtonWidth(save));
        using (ImRaii.Disabled(renames.Count == 0 || invalid > 0))
        {
            if (ImGui.Button(save))
            {
                pendingRenames = renames;
                ImGui.OpenPopup("##rename-confirm");
            }
        }

        if (invalid > 0 && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(Fill("InvalidNames", invalid));
        }

        var discard = Get("DiscardEdits");
        flow.Next(ButtonWidth(discard));
        using (ImRaii.Disabled(edits.Count == 0))
        {
            if (ImGui.Button(discard))
            {
                edits.Clear();
                messages.Clear();
            }
        }

        var delete = Fill("DeleteSelected", selection.Count);
        flow.Next(ButtonWidth(delete));
        using (ImRaii.Disabled(selection.Count == 0))
        {
            if (ImGui.Button(delete))
            {
                pendingDeletes = [.. profiles.Where(p => selection.Contains(p.Id))];
                ImGui.OpenPopup("##delete-confirm");
            }
        }
    }

    /// <summary>名前の変更の確認(変更前 → 変更後)。保存は1回。失敗したら編集を残し、既存のデータは変えない。</summary>
    private void DrawRenameConfirm()
    {
        // 自動の大きさでは同じ幅の列が狭くなるので、開いたときに幅を決める(高さは中身に合わせる)。利用者が狭くすると縦積みになる。
        var viewport = ImGui.GetMainViewport().Size;
        ImGui.SetNextWindowSize(new Vector2(Math.Min(ImGui.GetFontSize() * 40, viewport.X * 0.9f), 0), ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(ImGui.GetFontSize() * 14, 0), new Vector2(viewport.X * 0.95f, viewport.Y * 0.8f));
        using var modal = ImRaii.PopupModal("##rename-confirm");
        if (!modal)
        {
            return;
        }

        Help(Fill("RenameConfirm", pendingRenames.Count));
        DrawRenameTable("##rename-confirm-table", pendingRenames.Select(r => (r.Before, r.After)).ToList());
        if (ImGui.Button(Get("Save")))
        {
            messages.Clear();
            if (repository.RenameRange(pendingRenames))
            {
                foreach (var r in pendingRenames)
                {
                    edits.Remove(r.Id);
                }

                messages.Add((Fill("Renamed", pendingRenames.Count), ImGuiColors.HealerGreen));
            }
            else
            {
                messages.Add((Fill("SaveFailed", repository.LastError ?? string.Empty), ImGuiColors.DalamudRed));
            }

            pendingRenames = [];
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button(Share("Cancel")))
        {
            pendingRenames = [];
            ImGui.CloseCurrentPopup();
        }
    }

    /// <summary>削除の確認: 件数と名前。検索で隠れているもの、シミュレーションで A・B に選択中のものを明示する。保存は1回。</summary>
    private void DrawDeleteConfirm()
    {
        ImGui.SetNextWindowSizeConstraints(new Vector2(ImGui.GetFontSize() * 20, 0), new Vector2(ImGui.GetFontSize() * 40, ImGui.GetMainViewport().Size.Y * 0.8f));
        using var modal = ImRaii.PopupModal("##delete-confirm", ImGuiWindowFlags.AlwaysAutoResize);
        if (!modal)
        {
            return;
        }

        var (a, b) = simulatorSelection();
        var shownIds = filter.Length == 0 ? null : repository.Profiles.Where(Matches).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        Warning(Fill("DeleteConfirm", pendingDeletes.Count), ImGuiColors.DalamudOrange);
        using (var table = ListTable("##delete-list", 1, pendingDeletes.Count, uniformRows: false))
        {
            if (table)
            {
                ImGui.TableSetupColumn("##name", ImGuiTableColumnFlags.WidthStretch);
                foreach (var p in pendingDeletes)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextWrapped(importMarker(p) is { } marker ? $"{p.Name} {marker}" : p.Name);
                    var notes = new List<string>();
                    if (shownIds != null && !shownIds.Contains(p.Id))
                    {
                        notes.Add(Get("HiddenByFilter"));
                    }

                    if (p.Id == a)
                    {
                        notes.Add(Get("SelectedAsA"));
                    }

                    if (p.Id == b)
                    {
                        notes.Add(Get("SelectedAsB"));
                    }

                    if (notes.Count > 0)
                    {
                        Warning(string.Join(Separator, notes), ImGuiColors.DalamudOrange);
                    }
                }
            }
        }

        if (ImGui.Button(Get("DeleteYes")))
        {
            messages.Clear();
            if (repository.RemoveRange([.. pendingDeletes.Select(p => p.Id)]))
            {
                messages.Add((Fill("Deleted", pendingDeletes.Count), ImGuiColors.HealerGreen));
                selection.ExceptWith(pendingDeletes.Select(p => p.Id));
            }
            else
            {
                messages.Add((Fill("SaveFailed", repository.LastError ?? string.Empty), ImGuiColors.DalamudRed));
            }

            pendingDeletes = [];
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button(Share("Cancel")))
        {
            pendingDeletes = [];
            ImGui.CloseCurrentPopup();
        }
    }

    private void DrawMessages()
    {
        foreach (var (text, color) in messages)
        {
            Warning(text, color);
        }
    }

    // ---- 部品 ----

    private const string Separator = " · ";

    private string Get(string key) => localizer.Get($"Manage.{key}");

    private string Fill(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    private string Share(string key) => localizer.Get($"Share.{key}");

    private string Sim(string key, params object?[] args) =>
        args.Length == 0 ? localizer.Get($"Sim.{key}") : string.Format(CultureInfo.CurrentCulture, localizer.Get($"Sim.{key}"), args);

    private string Text(TextPart part) =>
        string.Format(CultureInfo.CurrentCulture, localizer.Get($"Sim.{part.Key}"), [.. part.Args.Select(a => a is string s ? localizer.Get($"Sim.{s}") : a)]);

    private string JobLevel(StatsProfile p) => Sim("JobLevel", JobName(p.Conditions.ClassJobId), p.Conditions.Level);

    private string ItemLevelCap(StatsProfile p) => Text(CaptureSyncDisplay.ItemLevelCap(p.Conditions));

    private string Content(StatsProfile p) =>
        p.Conditions.ContentFinderConditionId == 0 ? Sim("OutsideContent") : ContentName(p.Conditions.ContentFinderConditionId);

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

    private static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2);

    /// <summary>表の列が見切れる幅(文字の大きさから決める)。これより狭ければ縦積みにする。</summary>
    private static bool Narrow() => ImGui.GetContentRegionAvail().X < ImGui.GetFontSize() * 44;

    /// <summary>一覧の表。少ないときは中身の高さ、多いときは決まった行数の高さで表の中をスクロールする(共有の画面と同じ)。</summary>
    private static ImRaii.TableDisposable ListTable(string id, int columns, int rows, bool uniformRows)
    {
        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.SizingStretchProp;
        var limit = uniformRows ? MaximumRows : MaximumRows / 2;
        if (rows <= limit)
        {
            return ImRaii.Table(id, columns, flags);
        }

        var style = ImGui.GetStyle();
        var row = uniformRows
            ? ImGui.GetFrameHeight() + (style.CellPadding.Y * 2)
            : (ImGui.GetTextLineHeightWithSpacing() * 3) + (style.CellPadding.Y * 2);
        var header = uniformRows ? ImGui.GetTextLineHeight() + (style.CellPadding.Y * 2) : 0;
        return ImRaii.Table(id, columns, flags | ImGuiTableFlags.ScrollY, new Vector2(0, header + (row * limit) + 2));
    }

    private static string Date(DateTimeOffset utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private string JobName(int id) =>
        dataManager.GetExcelSheet<ClassJob>(localizer.DataLanguage).GetRowOrDefault((uint)id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);

    private string ContentName(uint id) =>
        dataManager.GetExcelSheet<ContentFinderCondition>(localizer.DataLanguage).GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);
}
