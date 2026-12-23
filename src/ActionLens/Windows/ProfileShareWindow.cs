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
/// 能力値プロファイルの共有(クリップボードの JSON のコピーと取り込み)。回復量シミュレーションの上部の「共有」から開く。
/// シミュレーションの画面を複雑にしないよう、別のウィンドウにする。コピーと取り込みは同じ画面の上部から直接行う。
/// </summary>
/// <remarks>
/// コピー: 一覧で選び、共有される名前とキャプチャ日時、検証の結果(共有しない項目、形式の制限)を一覧の上で確かめて、そのままコピーする
/// (開いたときは、シミュレーションで選択中のプロファイルを選んでおく。1件なら「共有」→「コピー」の2回)。
/// 取り込み: クリップボードを読んで確認の一覧を示し、選んだものだけを、新しいローカルの ID と「取り込み」の出どころを付けて、1回の保存で足す
/// (「共有」→「取り込む」→「選んだものを取り込む」の3回)。既存のプロファイルは変えない。
/// 広い幅では表、狭い幅では名前を主行、ジョブ・日時・取り込みの表示・状態を補助行にした縦積みにする(見切れを防ぐ。最小幅は広げない)。
/// 高さは中身に合わせる(少ないときに大きな空白を作らない)。多いときは一覧の中でスクロールする。
/// </remarks>
public sealed class ProfileShareWindow : Window
{
    /// <summary>一覧のスクロールなしで示す最大の行数(これを超えると一覧の中でスクロールする)。</summary>
    private const int MaximumRows = 12;

    /// <summary>絞り込みの欄を出す件数(少ないときは出さない)。</summary>
    private const int FilterThreshold = 8;

    private readonly StatsProfileRepository repository;
    private readonly Localizer localizer;
    private readonly IDataManager dataManager;
    private readonly string pluginVersion;
    private readonly Func<StatsProfile?> current;
    private readonly Func<string, string> attributeName;
    private readonly Func<CapturedRoleBonus, string> bonusText;
    private readonly Func<StatsProfile, string?> importMarker;
    private Vector4 helpColor = new(0.8f, 0.8f, 0.8f, 1);

    // コピー。
    private readonly HashSet<string> exportSelection = new(StringComparer.Ordinal);
    private string filter = string.Empty;
    private IReadOnlyList<StatsProfile>? checkSource;
    private Dictionary<string, ShareExportPreview> checks = new(StringComparer.Ordinal);

    // 取り込み。
    private IReadOnlyList<ImportCandidate>? candidates;
    private readonly HashSet<int> importSelection = [];
    private int? detailIndex;

    // 上部のメッセージ(コピーと取り込みの結果)。
    private readonly List<(string Text, Vector4? Color)> messages = [];

    // 中身の高さ(次のフレームでウィンドウの高さに使う)。
    private float contentHeight;

    /// <param name="attributeName">能力値の名前(シミュレーションの画面と同じ、シートの名前)。</param>
    /// <param name="bonusText">キャプチャ時のロールボーナスと、その確かさ・根拠の文(シミュレーションの画面と同じ)。</param>
    /// <param name="importMarker">取り込んだプロファイルの補助の表示(シミュレーションの画面と同じ)。</param>
    public ProfileShareWindow(
        StatsProfileRepository repository, Localizer localizer, IDataManager dataManager, string pluginVersion, Func<StatsProfile?> current,
        Func<string, string> attributeName, Func<CapturedRoleBonus, string> bonusText, Func<StatsProfile, string?> importMarker)
        : base("Share###ActionLensProfileShare")
    {
        this.importMarker = importMarker;
        this.attributeName = attributeName;
        this.bonusText = bonusText;
        this.repository = repository;
        this.localizer = localizer;
        this.dataManager = dataManager;
        this.pluginVersion = pluginVersion;
        this.current = current;
        Size = new Vector2(560, 300);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    /// <summary>開く。シミュレーションで選択中のプロファイルを選んでおく(なければ選ばない。0件でも取り込みのために開ける)。</summary>
    public void Show()
    {
        exportSelection.Clear();
        if (current() is { } selected)
        {
            exportSelection.Add(selected.Id);
        }

        messages.Clear();
        IsOpen = true;
        BringToFront();
    }

    public override void PreDraw()
    {
        WindowName = $"{Get("Title")}###ActionLensProfileShare";

        // 高さは中身に合わせる(幅は利用者が変えられる)。画面より高くはしない(超えた分はウィンドウの中でスクロールする)。
        var scale = ImGuiHelpers.GlobalScale;
        var minimumWidth = 360f;
        if (contentHeight <= 0)
        {
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(minimumWidth, 160), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
            return;
        }

        var height = Math.Min(contentHeight, ImGui.GetMainViewport().Size.Y * 0.9f) / scale;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(minimumWidth, height), MaximumSize = new Vector2(float.MaxValue, height) };
    }

    public override void Draw()
    {
        var style = ImGui.GetStyle();
        var background = style.Colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        helpColor = ReadableColors.Help(ReadableColors.Over(style.Colors[(int)ImGuiCol.Text], background), background);

        var profiles = repository.Profiles;
        exportSelection.IntersectWith(profiles.Select(p => p.Id));
        RefreshChecks(profiles);

        DrawActions(profiles);
        foreach (var (text, color) in messages)
        {
            Warning(text, color ?? helpColor);
        }

        ImGui.Separator();
        if (candidates is { } list)
        {
            DrawImportReview(list);
        }
        else
        {
            DrawExportList(profiles);
        }

        // ウィンドウの高さ(中身の下端 + 余白)。
        contentHeight = ImGui.GetCursorPosY() - style.ItemSpacing.Y + style.WindowPadding.Y;
    }

    // ---- 上部の操作 ----

    /// <summary>コピーと取り込みを、同じ画面の上部から直接行う。狭いときは折り返す。</summary>
    private void DrawActions(IReadOnlyList<StatsProfile> profiles)
    {
        var selected = profiles.Where(p => exportSelection.Contains(p.Id)).ToList();
        var copyable = selected.Count(p => checks.TryGetValue(p.Id, out var c) && c.Shared.Count > 0);
        var flow = new Flow();
        var copy = Fill("CopySelected", copyable);
        flow.Next(ButtonWidth(copy));
        using (ImRaii.Disabled(copyable == 0 || candidates != null))
        {
            if (ImGui.Button(copy))
            {
                Copy(selected);
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(Get("ExportSharedNote"));
        }

        var paste = Get("Paste");
        flow.Next(ButtonWidth(paste));
        if (ImGui.Button(paste))
        {
            Read(ImGui.GetClipboardText());
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(Get("PasteHelp"));
        }
    }

    /// <summary>選んだものを一覧の順で書き出す(検査は共有の形式と同じ。書き出せないものと共有しない項目は示す)。</summary>
    private void Copy(IReadOnlyList<StatsProfile> selected)
    {
        var preview = StatsProfileShare.Preview(selected);
        messages.Clear();
        if (preview.Shared.Count == 0)
        {
            return;
        }

        // 完成した JSON を、受け取った側と同じ検査に通してからコピーする(拒否される JSON をコピーの成功と扱わない)。
        var json = StatsProfileShare.Export(preview.Shared);
        if (StatsProfileShare.Import(json) is { Succeeded: false } check)
        {
            messages.Add((Fill("CopyFailed", Get($"Error.{check.Error}")), ImGuiColors.DalamudRed));
            return;
        }

        ImGui.SetClipboardText(json);
        messages.Add((Fill("CopiedCount", preview.Shared.Count), ImGuiColors.HealerGreen));
        var tooLarge = preview.Rejected.Count(x => x.Error == ShareImportError.TooLarge);
        if (tooLarge > 0)
        {
            messages.Add((Fill("ExportTooLarge", tooLarge), ImGuiColors.DalamudRed));
        }
        if (preview.ExcludedFields.Count > 0)
        {
            messages.Add((Fill("ExportExcluded", string.Join(Sim("ListSeparator"), preview.ExcludedFields.Select(x => $"{x.Profile}: {x.Field}"))), ImGuiColors.DalamudOrange));
        }

        if (preview.Rejected.Any(x => x.Error != ShareImportError.TooLarge))
        {
            messages.Add((Fill("ExportRejected", string.Join(Sim("ListSeparator"), preview.Rejected.Where(x => x.Error != ShareImportError.TooLarge).Select(Rejection))), ImGuiColors.DalamudRed));
        }
    }

    private string Rejection((string Profile, ShareImportError Error, string? Path) x) =>
        $"{x.Profile}: {Get($"Error.{x.Error}")}{(x.Path is { } at ? $" ({at})" : string.Empty)}";

    // ---- コピーの一覧 ----

    /// <summary>プロファイルごとの書き出しの検査(共有しない項目、形式の制限)。一覧が変わったときだけ求め直す。</summary>
    private void RefreshChecks(IReadOnlyList<StatsProfile> profiles)
    {
        if (ReferenceEquals(checkSource, profiles))
        {
            return;
        }

        checks = profiles.ToDictionary(p => p.Id, p => StatsProfileShare.Preview([p]), StringComparer.Ordinal);
        checkSource = profiles;
    }

    private void DrawExportList(IReadOnlyList<StatsProfile> profiles)
    {
        if (profiles.Count == 0)
        {
            Help(Get("NoProfiles"));
            return;
        }

        // 絞り込みは件数が多いときだけ。
        var shown = profiles;
        if (profiles.Count > FilterThreshold)
        {
            ImGui.SetNextItemWidth(Math.Min(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 14));
            ImGui.InputTextWithHint("##filter", Get("Filter"), ref filter, 64);
            shown = [.. profiles.Where(Matches)];
        }

        var flow = new Flow();
        void Button(string label, System.Action action, bool enabled = true)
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

        Button(Get("SelectAll"), () => exportSelection.UnionWith(profiles.Select(p => p.Id)), exportSelection.Count < profiles.Count);
        if (filter.Length > 0 && profiles.Count > FilterThreshold)
        {
            Button(Get("SelectShown"), () => exportSelection.UnionWith(shown.Select(p => p.Id)));
        }

        Button(Get("SelectNone"), exportSelection.Clear, exportSelection.Count > 0);
        var count = Fill("Shown", exportSelection.Count, profiles.Count);
        flow.Next(ImGui.CalcTextSize(count).X);
        ImGui.TextColored(helpColor, count);

        if (Narrow())
        {
            DrawExportStacked(shown);
        }
        else
        {
            DrawExportTable(shown);
        }

        Help(Get("ExportSharedNote"));
    }

    private bool Matches(StatsProfile p) =>
        filter.Length == 0
        || p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || JobName(p.Conditions.ClassJobId).Contains(filter, StringComparison.OrdinalIgnoreCase)
        || (p.Conditions.ContentFinderConditionId != 0 && ContentName(p.Conditions.ContentFinderConditionId).Contains(filter, StringComparison.OrdinalIgnoreCase));

    /// <summary>広い幅: 表(選択、名前、ジョブ、キャプチャ日時、確認)。</summary>
    private void DrawExportTable(IReadOnlyList<StatsProfile> shown)
    {
        using var table = ListTable("##export-list", 5, shown.Count, uniformRows: true);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##check", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn(Get("ColumnName"), ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableSetupColumn(Get("ColumnJob"), ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn(Get("ColumnCaptured"), ImGuiTableColumnFlags.WidthStretch, 1.4f);
        ImGui.TableSetupColumn(Get("ColumnCheck"), ImGuiTableColumnFlags.WidthStretch, 1.1f);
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
                ExportCheckbox(p);
                ImGui.TableNextColumn();
                var name = importMarker(p) is { } marker ? $"{p.Name} {marker}" : p.Name;
                ImGui.TextUnformatted(name);
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(name);
                }

                ImGui.TableNextColumn();
                ImGui.TextColored(helpColor, JobLevel(p));
                ImGui.TableNextColumn();
                ImGui.TextColored(helpColor, Date(p.Conditions.CapturedAtUtc));
                ImGui.TableNextColumn();
                DrawCheck(p, wrapped: false);
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    /// <summary>狭い幅: 名前を主行、ジョブ・キャプチャ日時・取り込みの表示を補助行、確認の結果をその下に示す(折り返して見切れない)。</summary>
    private void DrawExportStacked(IReadOnlyList<StatsProfile> shown)
    {
        using var table = ListTable("##export-stacked", 2, shown.Count, uniformRows: false);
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
            ExportCheckbox(p);
            ImGui.TableNextColumn();
            ImGui.TextWrapped(p.Name);
            var auxiliary = new List<string> { JobLevel(p), Date(p.Conditions.CapturedAtUtc) };
            if (importMarker(p) is { } marker)
            {
                auxiliary.Add(marker);
            }

            Help(string.Join(Separator, auxiliary));
            DrawCheck(p, wrapped: true);
        }
    }

    private void ExportCheckbox(StatsProfile p)
    {
        var on = exportSelection.Contains(p.Id);
        if (ImGui.Checkbox($"##sel{p.Id}", ref on))
        {
            if (on)
            {
                exportSelection.Add(p.Id);
            }
            else
            {
                exportSelection.Remove(p.Id);
            }
        }
    }

    /// <summary>検証の結果: 共有しない項目がある(コピーはできる)、形式の制限に合わずコピーできない。詳しくはホバーで。</summary>
    private void DrawCheck(StatsProfile p, bool wrapped)
    {
        if (!checks.TryGetValue(p.Id, out var check))
        {
            return;
        }

        string? label = null;
        string? detail = null;
        var color = ImGuiColors.DalamudOrange;
        if (check.Rejected.Count > 0)
        {
            (label, detail, color) = (Get("StateRejected"), string.Join("\n", check.Rejected.Select(Rejection)), ImGuiColors.DalamudRed);
        }
        else if (check.ExcludedFields.Count > 0)
        {
            (label, detail) = (Get("StateExcluded"), Fill("ExportExcluded", string.Join(Sim("ListSeparator"), check.ExcludedFields.Select(x => x.Field))));
        }

        if (label == null)
        {
            if (!wrapped)
            {
                ImGui.TextColored(helpColor, "-");
            }

            return;
        }

        Warning(label, color, wrapped);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(detail);
        }

        if (wrapped)
        {
            Warning(detail!, color);
        }
    }

    // ---- 取り込み ----

    private void DrawImportReview(IReadOnlyList<ImportCandidate> list)
    {
        if (!repository.CanSave)
        {
            Warning(Get("CannotSave"), ImGuiColors.DalamudRed);
        }

        Help(Fill("ImportList", list.Count));
        Warning(Get("ImportNote"), ImGuiColors.DalamudOrange);

        var flow = new Flow();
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

        Button(Get("SelectAll"), () => importSelection.UnionWith(list.Select(c => c.Index)), importSelection.Count < list.Count);
        Button(Get("SelectNone"), importSelection.Clear, importSelection.Count > 0);

        if (Narrow())
        {
            DrawCandidatesStacked(list);
        }
        else
        {
            DrawCandidateTable(list);
        }

        if (detailIndex is { } d && d < list.Count)
        {
            DrawCandidateDetails(list[d]);
        }

        var import = Fill("ImportSelected", importSelection.Count);
        var cancel = Get("Cancel");
        var buttons = new Flow();
        buttons.Next(ButtonWidth(import));
        using (ImRaii.Disabled(!repository.CanSave || importSelection.Count == 0))
        {
            if (ImGui.Button(import))
            {
                Commit(list);
            }
        }

        buttons.Next(ButtonWidth(cancel));
        if (ImGui.Button(cancel))
        {
            ClearImport();
            messages.Clear();
        }
    }

    private void Read(string? text)
    {
        ClearImport();
        messages.Clear();
        var result = StatsProfileShare.Import(text);
        if (!result.Succeeded)
        {
            var reason = Get($"Error.{result.Error}");
            messages.Add((result.Path is { } at ? Fill("ImportFailedAt", reason, at) : Fill("ImportFailed", reason), ImGuiColors.DalamudRed));
            return;
        }

        candidates = StatsProfileShare.Plan(result.Profiles!, repository.Profiles, GameVersion());

        // 内容の重複の候補は、初めは選ばない(選べば取り込める)。
        importSelection.UnionWith(candidates.Where(c => !c.IsDuplicate).Select(c => c.Index));
    }

    /// <summary>選んだものを1回の保存で足す。保存できなければ何も変えない(候補も残す)。</summary>
    private void Commit(IReadOnlyList<ImportCandidate> list)
    {
        if (!repository.CanSave)
        {
            return;
        }

        var added = StatsProfileShare.Resolve(list.Where(c => importSelection.Contains(c.Index)), repository.Profiles, DateTimeOffset.UtcNow, pluginVersion);
        messages.Clear();
        if (repository.AddRange(added))
        {
            ClearImport();
            messages.Add((Fill("Imported", added.Count), ImGuiColors.HealerGreen));
        }
        else
        {
            messages.Add((Fill("ImportSaveFailed", repository.LastError ?? string.Empty), ImGuiColors.DalamudRed));
        }
    }

    private void ClearImport()
    {
        candidates = null;
        importSelection.Clear();
        detailIndex = null;
    }

    /// <summary>広い幅: 表(選択、名前、ジョブ、状態の短いラベル)。名前のクリックで内容と、状態の詳しい説明を示す。</summary>
    private void DrawCandidateTable(IReadOnlyList<ImportCandidate> list)
    {
        using var table = ListTable("##import-list", 4, list.Count, uniformRows: true);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("##check", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn(Get("ColumnName"), ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableSetupColumn(Get("ColumnJob"), ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableSetupColumn(Get("ColumnState"), ImGuiTableColumnFlags.WidthStretch, 1.6f);
        ImGui.TableHeadersRow();
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(list.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var c = list[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImportCheckbox(c);
                ImGui.TableNextColumn();
                if (ImGui.Selectable($"{c.Incoming.Name}##detail{c.Index}", detailIndex == c.Index))
                {
                    ToggleDetail(c);
                }

                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip($"{c.Incoming.Name}\n{Get("Details")}");
                }

                ImGui.TableNextColumn();
                ImGui.TextColored(helpColor, JobLevel(c.Incoming));
                ImGui.TableNextColumn();
                DrawShortStates(c, wrapped: false);
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    /// <summary>狭い幅: 名前を主行、ジョブ・キャプチャ日時・状態を補助行にする。行のクリックで内容を示す。</summary>
    private void DrawCandidatesStacked(IReadOnlyList<ImportCandidate> list)
    {
        using var table = ListTable("##import-stacked", 2, list.Count, uniformRows: false);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("##check", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("##profile", ImGuiTableColumnFlags.WidthStretch);
        foreach (var c in list)
        {
            ImGui.TableNextRow();
            if (detailIndex == c.Index)
            {
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(ImGuiCol.Header));
            }

            ImGui.TableNextColumn();
            ImportCheckbox(c);
            ImGui.TableNextColumn();
            ImGui.BeginGroup();
            ImGui.TextWrapped(c.Incoming.Name);
            Help($"{JobLevel(c.Incoming)}{Separator}{Date(c.Incoming.Conditions.CapturedAtUtc)}");
            DrawShortStates(c, wrapped: true);
            ImGui.EndGroup();
            if (ImGui.IsItemClicked())
            {
                ToggleDetail(c);
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Get("Details"));
            }
        }
    }

    private void ToggleDetail(ImportCandidate c) => detailIndex = detailIndex == c.Index ? null : c.Index;

    private void ImportCheckbox(ImportCandidate c)
    {
        var on = importSelection.Contains(c.Index);
        if (ImGui.Checkbox($"##imp{c.Index}", ref on))
        {
            if (on)
            {
                importSelection.Add(c.Index);
            }
            else
            {
                importSelection.Remove(c.Index);
            }
        }
    }

    /// <summary>状態の短いラベル(内容の重複・共有の中の重複・同じ名前・版の違い・新規)。詳しい説明と重複先の名前は内容の表示とホバーで。</summary>
    private void DrawShortStates(ImportCandidate c, bool wrapped)
    {
        var labels = new List<string>();
        if (c.SameContentAs.Count > 0)
        {
            labels.Add(Get("ShortDuplicate"));
        }

        if (c.SameContentInShare != null)
        {
            labels.Add(Get("ShortDuplicateInShare"));
        }

        if (c.NameTaken)
        {
            labels.Add(Get("ShortNameTaken"));
        }

        if (c.GameVersionDiffers)
        {
            labels.Add(Get("ShortVersionDiffers"));
        }

        var warn = c.IsDuplicate || c.GameVersionDiffers;
        var text = labels.Count == 0 ? Get("StateNew") : string.Join(Separator, labels);
        Warning(text, warn ? ImGuiColors.DalamudOrange : helpColor, wrapped);
        if (labels.Count > 0 && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(string.Join("\n", StateDescriptions(c)));
        }
    }

    /// <summary>状態の詳しい説明(重複先の名前を含む)。</summary>
    private IEnumerable<string> StateDescriptions(ImportCandidate c)
    {
        if (c.SameContentAs.Count > 0)
        {
            var names = c.SameContentAs.Select(id => repository.Profiles.FirstOrDefault(p => p.Id == id)).OfType<StatsProfile>()
                .Select(p => importMarker(p) is { } marker ? $"{p.Name} {marker}" : p.Name);
            yield return Fill("DuplicateOfExisting", string.Join(Sim("ListSeparator"), names));
        }

        if (c.SameContentInShare is { } first)
        {
            yield return Fill("DuplicateInShare", first + 1);
        }

        if (c.NameTaken)
        {
            yield return Get("NameTaken");
        }

        if (c.GameVersionDiffers)
        {
            yield return Get("VersionDiffers");
        }
    }

    /// <summary>取り込む前に確かめる内容: 名前、ジョブとレベル、IL の上限、コンテンツ、主要な能力値、武器、取得の条件、ロールボーナス、版。</summary>
    private void DrawCandidateDetails(ImportCandidate candidate)
    {
        var p = candidate.Incoming;
        var c = p.Conditions;
        var rows = new List<(string Key, string Value)>
        {
            ("Name", p.Name),
            ("Job", Sim("JobLevel", JobName(c.ClassJobId), c.Level)),
            ("ItemLevelCap", Text(CaptureSyncDisplay.ItemLevelCap(c)) + (CaptureSyncDisplay.SummaryUncertain(c) ? Sim("SummaryUncertain", string.Empty) : string.Empty)),
            ("Content", c.ContentFinderConditionId == 0 ? Sim("OutsideContent") : ContentName(c.ContentFinderConditionId)),
            ("MainStat", string.Join(Sim("ListSeparator"), AttributeKeys.MainStats.Concat([AttributeKeys.Determination, AttributeKeys.CriticalHit, AttributeKeys.MaximumHp])
                .Where(k => p.Attributes.ContainsKey(k)).Select(k => $"{AttributeName(k)} {p.Attributes[k].ToString("N0", CultureInfo.CurrentCulture)}"))),
            ("Weapon", $"{Sim("WeaponValue", p.Weapon.MagicDamage, p.Weapon.PhysicalDamage)}{Sim("ListSeparator")}{Text(CaptureSyncDisplay.WeaponItemLevel(p.Weapon))}{Sim("ListSeparator")}{Text(CaptureSyncDisplay.WeaponSync(p.Weapon))}"),
            ("Conditions", string.Join(Sim("ListSeparator"), new[]
            {
                Sim(c.LevelSynced ? "Field.Sync" : "SummaryNoSync"),
                Sim(c.HasFoodOrMedicine ? "FoodYes" : "FoodNo"),
                c.DutyEntry is { } e ? Sim("Field.DutyEntry") + ": " + string.Join("/", new[] { e.UnrestrictedParty, e.LevelSync, e.MinimumItemLevel, e.SilenceEcho }.Select(v => Sim(v ? "Yes" : "No"))) : Sim("DutyEntryNone"),
                Sim("SummaryStatuses", c.StatusIds.Count),
            })),
            ("Bonus", bonusText(p.Bonus)),
            ("Captured", Date(c.CapturedAtUtc)),
            ("GameVersion", c.GameVersion),
            ("State", StateDescriptions(candidate).DefaultIfEmpty(Get("StateNew")).Aggregate((x, y) => $"{x}\n{y}")),
        };

        using var table = ImRaii.Table("##import-detail-table", 2, ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchProp);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("##k", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("##v", ImGuiTableColumnFlags.WidthStretch);
        foreach (var (key, value) in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Get($"Field.{key}"));
            ImGui.TableNextColumn();
            using (ImRaii.PushColor(ImGuiCol.Text, helpColor))
            {
                ImGui.TextWrapped(value);
            }
        }
    }

    // ---- 部品 ----

    private string Get(string key) => localizer.Get($"Share.{key}");

    private string Fill(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>シミュレーションの画面と同じ文言(条件の表示を合わせる)。</summary>
    private string Sim(string key, params object?[] args) =>
        args.Length == 0 ? localizer.Get($"Sim.{key}") : string.Format(CultureInfo.CurrentCulture, localizer.Get($"Sim.{key}"), args);

    private string Text(TextPart part) =>
        string.Format(CultureInfo.CurrentCulture, localizer.Get($"Sim.{part.Key}"), [.. part.Args.Select(a => a is string s ? localizer.Get($"Sim.{s}") : a)]);

    private void Help(string text)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, helpColor))
        {
            ImGui.TextWrapped(text);
        }
    }

    private static void Warning(string text, Vector4 color, bool wrapped = true)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, color))
        {
            if (wrapped)
            {
                ImGui.TextWrapped(text);
            }
            else
            {
                ImGui.TextUnformatted(text);
            }
        }
    }

    private static string Date(DateTimeOffset utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private string JobName(int id) =>
        dataManager.GetExcelSheet<ClassJob>(localizer.DataLanguage).GetRowOrDefault((uint)id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);

    private string ContentName(uint id) =>
        dataManager.GetExcelSheet<ContentFinderCondition>(localizer.DataLanguage).GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);

    private string AttributeName(string key) => attributeName(key);

    private string JobLevel(StatsProfile p) => Sim("JobLevel", JobName(p.Conditions.ClassJobId), p.Conditions.Level);

    private const string Separator = " · ";

    private static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2);

    /// <summary>表の列が見切れる幅(日本語・英語と UI 倍率に追従するよう、文字の大きさから決める)。これより狭ければ縦積みにする。</summary>
    private static bool Narrow() => ImGui.GetContentRegionAvail().X < ImGui.GetFontSize() * 30;

    /// <summary>
    /// 一覧の表。行が少ないときは中身の高さのまま(空白を作らない)。多いときは決まった行数の高さにして、表の中でスクロールする。
    /// 行の高さがそろう表(広い幅)は見えている行だけを描く。
    /// </summary>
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

    private string? GameVersion()
    {
        try
        {
            return dataManager.GameData.Repositories.TryGetValue("ffxiv", out var r) ? r.Version : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>項目を横に並べ、次の項目が入らなければ折り返す(シミュレーションの画面と同じ)。</summary>
    internal sealed class Flow
    {
        private float right;
        private bool first = true;

        public void Next(float width)
        {
            if (first)
            {
                right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
                first = false;
                return;
            }

            if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= right)
            {
                ImGui.SameLine();
            }
        }
    }
}
