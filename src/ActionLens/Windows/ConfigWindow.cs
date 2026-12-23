// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Numerics;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;
using ActionLens.Core.Localization;
using ActionLens.Core.Settings;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;
using ActionLens.Tooltip;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace ActionLens.Windows;

/// <summary>
/// 設定画面。最上部に全体の設定(補足情報の有効化、表示モード、表示言語)を置き、機能ごとの設定と説明をタブに分ける。
/// </summary>
/// <remarks>
/// 構成と表示の規則は docs/Tooltip表示ガイドライン.md の「設定画面」の章にある。
/// 設定項目の下には短い説明だけを置き、長い説明は「詳しい説明」の折りたたみか、凡例・用語解説のタブに置く。
/// 長い説明文は、翻訳文の「## 」(小見出し)と「- 」(箇条書き)で分けて描く(<see cref="HelpText"/>)。
/// 大きさはすべて文字の高さと ImGui の余白から決め、固定のピクセルを使わない(UI 倍率とフォントの大きさに追従する)。
/// </remarks>
public sealed class ConfigWindow : Window
{
    private static readonly DisplayLanguage[] Languages = [DisplayLanguage.Auto, DisplayLanguage.Japanese, DisplayLanguage.English];

    private static readonly TooltipDisplayMode[] Modes = [TooltipDisplayMode.Normal, TooltipDisplayMode.Detailed, TooltipDisplayMode.Developer];

    private static readonly DelayDisplayScope[] DelayScopes = [DelayDisplayScope.Important, DelayDisplayScope.AllMeasured, DelayDisplayScope.Hidden];

    private static readonly EffectCategory[] Categories =
        [
            EffectCategory.Attack, EffectCategory.AttackSupport, EffectCategory.Recovery,
            EffectCategory.Mitigation, EffectCategory.Disruption, EffectCategory.Unknown,
        ];

    /// <summary>開発者向けのコマンドと、その用途の翻訳キー。</summary>
    private static readonly (string Command, string PurposeKey)[] Commands =
        [
            ("/actionlens", "Config.Command.Open"),
            ("/actionlens dump", "Config.Command.Dump"),
            ("/actionlens json", "Config.Command.Json"),
            ("/actionlens timing", "Config.Command.Timing"),
            ("/actionlens sim", "Config.Command.Sim"),
            ("/actionlens preview", "Config.Command.Preview"),
            ("/actionlens world", "Config.Command.World"),
        ];

    /// <summary>
    /// 回復量シミュレーションを開くボタン(主要な機能なので、どのタブからも見える共通の上部に置く)。表示モードの行の右端に置き、
    /// 入らなければ次の行に送る。開いていれば前面に出す(閉じない)。「/actionlens sim」でも開けることは補足説明で示す。
    /// 範囲プレビューのボタンは、同じ形で表示言語の行に置く。
    /// </summary>
    private void DrawOpenButton(string labelKey, System.Action? open, float rowStart, float rowWidth)
    {
        if (open == null)
        {
            return;
        }

        var label = localizer.Get(labelKey);
        var width = ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2);
        ImGui.SameLine();
        var used = ImGui.GetCursorPosX() - rowStart;
        if (rowWidth - used >= width)
        {
            ImGui.SameLine(rowStart + rowWidth - width);
        }
        else
        {
            ImGui.NewLine();
        }

        if (ImGui.Button(label))
        {
            open();
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(localizer.Get($"{labelKey}Short"));
        }
    }

    /// <summary>無効な項目の不透明度。補足説明(不透明で、本文より少し控えめな色)とはっきり違う薄さにする。</summary>
    private const float DisabledAlpha = 0.4f;

    /// <summary>コピーの結果を表示する時間(秒)。</summary>
    private const double CopyNoticeSeconds = 1.5;

    private readonly Configuration configuration;
    private readonly ILocalizer localizer;
    private readonly System.Action onChanged;
    private readonly System.Action? openSimulation;
    private readonly System.Action? openPreview;
    private readonly ImGuiFigureCanvas canvas = new();

    // 確認待ちの変更(読み込み・初期化)。確認するまで設定は変えない。
    private SettingsSnapshot? pending;
    private string pendingTitleKey = string.Empty;
    private bool openConfirm;

    // 設定の管理の結果(コピーした、読み込めなかった、など)。
    private string? status;
    private bool statusIsError;

    // 描画のたびに、利用者のテーマから決める文字色。
    private Vector4 helpColor = new(0.8f, 0.8f, 0.8f, 1);
    private Vector4 linkColor = new(0.45f, 0.8f, 1, 1);

    // 最後にコピーしたコマンドと、結果を表示する期限。
    private (string? Command, bool Succeeded, double Until) copyResult;

    public ConfigWindow(Configuration configuration, ILocalizer localizer, System.Action onChanged, System.Action? openSimulation = null, System.Action? openPreview = null)
        : base("ActionLens###ActionLensConfig")
    {
        this.configuration = configuration;
        this.localizer = localizer;
        this.onChanged = onChanged;
        this.openSimulation = openSimulation;
        this.openPreview = openPreview;

        // 大きさは Dalamud の Window が UI 倍率を掛けるものとして扱う(ソースでは未確認)。
        Size = new Vector2(520, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 320), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
    }

    public override void PreDraw()
    {
        // ウィンドウIDは固定のまま、見出しだけ言語に合わせる。
        WindowName = $"{localizer.Get("Config.WindowTitle")}###ActionLensConfig";
    }

    public override void Draw()
    {
        var style = ImGui.GetStyle();
        var background = style.Colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        helpColor = ReadableColors.Help(ReadableColors.Over(style.Colors[(int)ImGuiCol.Text], background), background);
        linkColor = ReadableColors.Link(background);

        DrawGeneral();
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.BeginTabBar("##ActionLensTabs"))
        {
            DrawTab("Config.Tab.Content", "content", DrawContentTab);
            DrawTab("Config.Tab.Detailed", "detailed", DrawDetailedTab);
            DrawTab("Config.Tab.Legend", "legend", DrawLegendTab);
            DrawTab("Config.Tab.Glossary", "glossary", DrawGlossaryTab);
            DrawTab("Config.Tab.Manage", "manage", DrawManageTab);
            DrawTab("Config.Tab.Developer", "developer", DrawDeveloperTab);
            ImGui.EndTabBar();
        }

        DrawConfirm();
    }

    /// <summary>最上部: 補足情報の有効化、表示モード、表示言語。タブを切り替えても常に見える。</summary>
    private void DrawGeneral()
    {
        var show = configuration.ShowTooltipInfo;
        if (Checkbox("Config.ShowTooltipInfo", ref show, "Config.ShowTooltipInfoHelp"))
        {
            configuration.ShowTooltipInfo = show;
        }

        ImGui.Spacing();

        // 表示モードと表示言語は、ラベルの列をそろえる。選択欄の幅は、選択肢の最も長い文字に合わせる(言語と UI 倍率に追従し、横に伸ばさない)。
        var labelWidth = Math.Max(ImGui.CalcTextSize(localizer.Get("Config.DisplayMode")).X, ImGui.CalcTextSize(localizer.Get("Config.Language")).X)
            + (ImGui.GetStyle().ItemSpacing.X * 2);
        var comboWidth = ComboWidth(Modes.Select(m => localizer.Get($"Config.DisplayMode.{m}")).Concat(Languages.Select(LanguageLabel)));

        var rowStart = ImGui.GetCursorPosX();
        var rowWidth = ImGui.GetContentRegionAvail().X;
        LabeledCombo("Config.DisplayMode", labelWidth, comboWidth, localizer.Get($"Config.DisplayMode.{configuration.DisplayMode}"), () =>
        {
            foreach (var mode in Modes)
            {
                if (ImGui.Selectable(localizer.Get($"Config.DisplayMode.{mode}"), mode == configuration.DisplayMode))
                {
                    configuration.DisplayMode = mode;
                    onChanged();
                }
            }
        });
        DrawOpenButton("Config.OpenSimulation", openSimulation, rowStart, rowWidth);
        Help($"Config.DisplayMode.{configuration.DisplayMode}Help", labelWidth);

        LabeledCombo("Config.Language", labelWidth, comboWidth, LanguageLabel(configuration.Language), () =>
        {
            foreach (var language in Languages)
            {
                if (ImGui.Selectable(LanguageLabel(language), language == configuration.Language))
                {
                    configuration.Language = language;
                    onChanged();
                }
            }
        });
        DrawOpenButton("Config.OpenPreview", openPreview, rowStart, rowWidth);
    }

    /// <summary>表示内容: 機能ごとの表示の設定。</summary>
    private void DrawContentTab()
    {
        var showFigure = configuration.ShowAreaFigure;
        if (Checkbox("Config.ShowAreaFigure", ref showFigure, "Config.ShowAreaFigureShort", "Config.ShowAreaFigureHelp"))
        {
            configuration.ShowAreaFigure = showFigure;
        }

        Gap();
        var showHp = configuration.ShowHpEstimate;
        if (Checkbox("Config.ShowHpEstimate", ref showHp, "Config.ShowHpEstimateShort", "Config.ShowHpEstimateHelp"))
        {
            configuration.ShowHpEstimate = showHp;
        }

        Gap();
        var showSpeed = configuration.ShowSpeedAdjusted;
        if (Checkbox("Config.ShowSpeedAdjusted", ref showSpeed, "Config.ShowSpeedAdjustedShort", "Config.ShowSpeedAdjustedHelp"))
        {
            configuration.ShowSpeedAdjusted = showSpeed;
        }

        Gap();
        Heading("Config.DelayDisplay");
        foreach (var scope in DelayScopes)
        {
            if (ImGui.RadioButton(localizer.Get($"Config.DelayDisplay.{scope}"), configuration.ApplicationDelayDisplay == scope))
            {
                configuration.ApplicationDelayDisplay = scope;
                onChanged();
            }
        }

        Help("Config.DelayDisplayShort");
        Details("delay", $"Config.DelayDisplay.{configuration.ApplicationDelayDisplay}Help", "Config.DelayDisplayHelp");

        // 遅延に続けて出すので、遅延が非表示の間は選べない。選んでいた値は残す。
        // 無効な項目は補足説明より薄くし、選べない理由を補足説明の色で添える(薄い文字だけで区別しない)。
        ImGui.Indent();
        var delayHidden = configuration.ApplicationDelayDisplay == DelayDisplayScope.Hidden;
        ImGui.PushStyleVar(ImGuiStyleVar.DisabledAlpha, DisabledAlpha);
        ImGui.BeginDisabled(delayHidden);
        var showAim = configuration.ShowCountdownAim;
        if (Checkbox("Config.ShowCountdownAim", ref showAim, "Config.ShowCountdownAimShort", "Config.ShowCountdownAimHelp"))
        {
            configuration.ShowCountdownAim = showAim;
        }

        ImGui.EndDisabled();
        ImGui.PopStyleVar();
        if (delayHidden)
        {
            Help("Config.DisabledBecauseDelayHidden", ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X);
        }

        ImGui.Unindent();

        Gap();
        var showMovement = configuration.ShowMovementTiming;
        if (Checkbox("Config.ShowMovementTiming", ref showMovement, "Config.ShowMovementTimingShort", "Config.ShowMovementTimingHelp"))
        {
            configuration.ShowMovementTiming = showMovement;
        }

        ResetButton(SettingsSection.Content);
    }

    /// <summary>詳細表示: 整列と、情報ブロックごとの表示。</summary>
    private void DrawDetailedTab()
    {
        var align = configuration.AlignTooltipRows;
        if (Checkbox("Config.AlignTooltipRows", ref align, "Config.AlignTooltipRowsShort", "Config.AlignTooltipRowsHelp"))
        {
            configuration.AlignTooltipRows = align;
        }

        Gap();
        Heading("Config.InfoBlocks");
        Help("Config.InfoBlocksShort");
        Details("blocks", "Config.InfoBlocksDetails");
        ImGui.Spacing();

        var evidence = configuration.ShowInfoEvidence;
        if (Checkbox("Config.ShowEvidence", ref evidence, "Config.ShowEvidenceHelp"))
        {
            configuration.ShowInfoEvidence = evidence;
        }

        var conditions = configuration.ShowInfoConditions;
        if (Checkbox("Config.ShowConditions", ref conditions, "Config.ShowConditionsHelp"))
        {
            configuration.ShowInfoConditions = conditions;
        }

        var supplements = configuration.ShowInfoSupplements;
        if (Checkbox("Config.ShowSupplements", ref supplements, "Config.ShowSupplementsHelp"))
        {
            configuration.ShowInfoSupplements = supplements;
        }

        var glossary = configuration.ShowInfoGlossary;
        if (Checkbox("Config.ShowGlossary", ref glossary, "Config.ShowGlossaryHelp"))
        {
            configuration.ShowInfoGlossary = glossary;
        }

        ResetButton(SettingsSection.Detailed);
    }

    /// <summary>設定の管理: クリップボードへのコピーと読み込み、すべての設定の初期化。</summary>
    private void DrawManageTab()
    {
        Heading("Config.Manage.Clipboard");
        Help("Config.Manage.ClipboardShort");
        Details("manage", "Config.Manage.ClipboardDetails");
        ImGui.Spacing();
        if (ImGui.Button(localizer.Get("Config.Manage.Copy")))
        {
            ImGui.SetClipboardText(SettingsTransfer.Export(configuration.ToSnapshot()));
            SetStatus("Config.Manage.Copied", false);
        }

        ImGui.SameLine();
        if (ImGui.Button(localizer.Get("Config.Manage.Import")))
        {
            Import(ImGui.GetClipboardText());
        }

        if (status != null)
        {
            ImGui.Spacing();
            ImGui.PushStyleColor(ImGuiCol.Text, statusIsError ? new Vector4(1f, 0.6f, 0.5f, 1f) : helpColor);
            ImGui.TextWrapped(status);
            ImGui.PopStyleColor();
        }

        Gap();
        Heading("Config.Manage.Reset");
        Help("Config.Manage.ResetShort");
        ImGui.Spacing();
        if (ImGui.Button(localizer.Get("Config.Manage.ResetAll")))
        {
            Confirm(SettingsSnapshot.Default, "Config.Manage.ResetAllTitle");
        }
    }

    /// <summary>クリップボードの文字列を検証する。不正なら理由を出し、設定は変えない。正しければ、変更点を確認してから適用する。</summary>
    private void Import(string? text)
    {
        var result = SettingsTransfer.Import(text, configuration.ToSnapshot());
        if (result.Settings is not { } settings)
        {
            var reason = localizer.Get($"Config.Manage.Error.{result.Error}");
            status = string.Format(
                CultureInfo.InvariantCulture,
                localizer.Get(result.Setting == null ? "Config.Manage.ImportFailed" : "Config.Manage.ImportFailedAt"),
                reason,
                result.Setting);
            statusIsError = true;
            return;
        }

        Confirm(settings, "Config.Manage.ImportTitle");
    }

    /// <summary>タブの末尾の「このタブの設定を初期化」。確認してから初期化する。</summary>
    private void ResetButton(SettingsSection section)
    {
        Gap();
        ImGui.Separator();
        ImGui.Spacing();
        if (ImGui.Button($"{localizer.Get("Config.Manage.ResetTab")}###reset-{section}"))
        {
            Confirm(configuration.ToSnapshot().Reset(section), "Config.Manage.ResetTabTitle");
        }
    }

    /// <summary>変更の確認を求める。変わる設定がなければ、確認せずにそう伝える。</summary>
    private void Confirm(SettingsSnapshot settings, string titleKey)
    {
        if (configuration.ToSnapshot().Differences(settings).Count == 0)
        {
            SetStatus("Config.Manage.NoChanges", false);
            return;
        }

        pending = settings;
        pendingTitleKey = titleKey;
        openConfirm = true;
    }

    /// <summary>
    /// 変更の確認の画面。変わる設定ごとに、設定・今の値・新しい値を表で並べる。「適用」を選ぶまで設定は変えない。
    /// 大きさを内容に合わせる画面なので、説明文は文字の大きさから決めた幅で折り返す(幅が決まらず1文字ずつ折り返すのを防ぐ)。
    /// </summary>
    private void DrawConfirm()
    {
        const string id = "###ActionLensConfirm";
        if (openConfirm)
        {
            openConfirm = false;
            ImGui.OpenPopup(id, ImGuiPopupFlags.None);
        }

        if (pending is not { } target)
        {
            return;
        }

        var open = true;
        if (!ImGui.BeginPopupModal($"{localizer.Get(pendingTitleKey)}{id}", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (!open)
            {
                pending = null;
            }

            return;
        }

        var wrap = ImGui.GetFontSize() * 26;
        var current = configuration.ToSnapshot();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.TextUnformatted(localizer.Get("Config.Manage.ConfirmChanges"));
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        if (ImGui.BeginTable("##changes", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit))
        {
            ImGui.TableSetupColumn(localizer.Get("Config.Manage.Column.Setting"));
            ImGui.TableSetupColumn(localizer.Get("Config.Manage.Column.Current"));
            ImGui.TableSetupColumn(localizer.Get("Config.Manage.Column.New"));
            ImGui.TableHeadersRow();
            foreach (var field in current.Differences(target))
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(localizer.Get(field.LabelKey));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(ValueLabel(field.Get(current)));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(ValueLabel(field.Get(target)));
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        Help("Config.Manage.ConfirmNote", 0, wrap);
        ImGui.Spacing();
        if (ImGui.Button(localizer.Get("Config.Manage.Apply")))
        {
            configuration.Apply(target);
            onChanged();
            pending = null;
            SetStatus("Config.Manage.Applied", false);
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button(localizer.Get("Config.Manage.Cancel")))
        {
            pending = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>確認の画面に出す値。画面と同じ言葉にする。</summary>
    private string ValueLabel(object value) => value switch
    {
        bool b => localizer.Get(b ? "Config.Manage.On" : "Config.Manage.Off"),
        TooltipDisplayMode mode => localizer.Get($"Config.DisplayMode.{mode}"),
        DisplayLanguage language => LanguageLabel(language),
        DelayDisplayScope scope => localizer.Get($"Config.DelayDisplay.{scope}"),
        _ => value.ToString() ?? string.Empty,
    };

    private void SetStatus(string key, bool error)
    {
        status = localizer.Get(key);
        statusIsError = error;
    }

    /// <summary>
    /// 凡例: 色(効果の種類)と、輪郭・位置の印・記号を種類ごとに分け、Tooltip と同じ描画処理で描いた見本と名称・説明を横に並べる。
    /// 以前の文章での説明は、最後の折りたたみに残す。
    /// </summary>
    private void DrawLegendTab()
    {
        var swatch = ImGui.GetTextLineHeight();
        Heading("Config.LegendColors");
        foreach (var category in Categories)
        {
            var at = ImGui.GetCursorScreenPos();
            var list = ImGui.GetWindowDrawList();
            var min = at + new Vector2(0, swatch * 0.1f);
            var max = min + new Vector2(swatch * 0.8f);
            list.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(EffectPalette.Color(category, 0.34f)), 0, ImDrawFlags.None);
            list.AddRect(min, max, ImGui.ColorConvertFloat4ToU32(EffectPalette.Color(category)), 0, ImDrawFlags.None, Math.Max(1.5f, swatch * 0.1f));
            ImGui.Dummy(new Vector2(swatch));
            ImGui.SameLine();
            ImGui.TextWrapped(localizer.Get($"Effect.{category}"));
        }

        var size = MathF.Round(ImGui.GetTextLineHeightWithSpacing() * 2.4f);
        foreach (var group in LegendFigures.Groups)
        {
            Gap();
            Heading(group.HeadingKey);
            if (!ImGui.BeginTable($"##legend-{group.Name}", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX))
            {
                continue;
            }

            ImGui.TableSetupColumn("##figure", ImGuiTableColumnFlags.WidthFixed, size);
            ImGui.TableSetupColumn("##text", ImGuiTableColumnFlags.WidthStretch);
            foreach (var entry in group.Entries)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                canvas.DrawList = ImGui.GetWindowDrawList();
                FigurePainter.Paint(entry.Figure, canvas, ImGui.GetCursorScreenPos(), size);
                ImGui.Dummy(new Vector2(size));
                ImGui.TableNextColumn();
                ImGui.TextWrapped(localizer.Get(entry.LabelKey));
                Help(entry.HelpKey);
            }

            ImGui.EndTable();
        }

        Gap();
        Heading("Config.LegendSymbols");
        if (ImGui.TreeNode($"{localizer.Get("Config.Legend.FullText")}###legend-text"))
        {
            Prose(localizer.Get("Config.AreaFigureLegend"));
            ImGui.TreePop();
        }
    }

    /// <summary>用語解説: 共通の用語集。</summary>
    private void DrawGlossaryTab()
    {
        Prose(localizer.Get("Glossary.Intro"));
        foreach (var (term, text) in GlossaryFormatter.Entries(localizer))
        {
            Gap();
            ImGui.TextUnformatted(term);
            ImGui.Indent();
            Paragraph(text);
            ImGui.Unindent();
        }
    }

    /// <summary>開発者: 開発版の注意、全情報を確認する方法、コマンドと用途の一覧。</summary>
    private void DrawDeveloperTab()
    {
        ImGui.TextWrapped(localizer.Get("Config.DevNotice"));
        Gap();
        Help("Config.DeveloperFullInfo");
        Gap();
        Heading("Config.DeveloperCommands");
        if (ImGui.BeginTable("##commands", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            ImGui.TableSetupColumn(localizer.Get("Config.Command.Column.Command"), ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn(localizer.Get("Config.Command.Column.Purpose"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();
            foreach (var (command, purpose) in Commands)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                CopyableCommand(command);
                ImGui.TableNextColumn();
                ImGui.TextWrapped(localizer.Get(purpose));
            }

            ImGui.EndTable();
        }
    }

    /// <summary>左クリックでクリップボードにコピーするコマンド名。コマンドは実行しない。</summary>
    private void CopyableCommand(string command)
    {
        var at = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"##copy-{command}", ImGui.CalcTextSize(command));
        var hovered = ImGui.IsItemHovered();
        ImGui.GetWindowDrawList().AddText(at, ImGui.ColorConvertFloat4ToU32(hovered ? linkColor : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]), command);
        if (clicked)
        {
            // 設定には失敗しても知らせがないので、読み直して確かめる。
            ImGui.SetClipboardText(command);
            copyResult = (command, ImGui.GetClipboardText() == command, ImGui.GetTime() + CopyNoticeSeconds);
        }

        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip(localizer.Get(copyResult.Command != command || ImGui.GetTime() >= copyResult.Until ? "Config.Command.Copy"
                : copyResult.Succeeded ? "Config.Command.Copied" : "Config.Command.CopyFailed"));
        }
    }

    /// <summary>タブの中身はスクロールする子領域に描き、最上部の設定は常に見えるようにする。</summary>
    private void DrawTab(string labelKey, string id, System.Action draw)
    {
        if (!ImGui.BeginTabItem($"{localizer.Get(labelKey)}###{id}"))
        {
            return;
        }

        ImGui.BeginChild($"##{id}", Vector2.Zero);
        ImGui.Spacing();
        draw();
        ImGui.EndChild();
        ImGui.EndTabItem();
    }

    /// <summary>チェックボックスと、その下の短い説明、必要なら「詳しい説明」の折りたたみ。変更したら保存と再描画を求める。</summary>
    private bool Checkbox(string labelKey, ref bool value, string helpKey, params string[] detailKeys)
    {
        var changed = ImGui.Checkbox(localizer.Get(labelKey), ref value);
        var indent = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X;
        Help(helpKey, indent);
        if (detailKeys.Length > 0)
        {
            ImGui.Indent(indent);
            Details(labelKey, detailKeys);
            ImGui.Unindent(indent);
        }

        if (changed)
        {
            onChanged();
        }

        return changed;
    }

    /// <summary>選択欄の幅。選択肢の最も長い文字と、枠の余白・矢印の幅から決める。</summary>
    private static float ComboWidth(IEnumerable<string> options)
    {
        var style = ImGui.GetStyle();
        var text = options.Max(o => ImGui.CalcTextSize(o).X);
        return text + (style.FramePadding.X * 2) + ImGui.GetFrameHeight() + style.ItemInnerSpacing.X;
    }

    /// <summary>ラベルを左の列に、選択欄をその右に置く。選択欄は、決めた幅と残りの幅の小さい方にする。</summary>
    private void LabeledCombo(string labelKey, float labelWidth, float width, string current, System.Action items)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(localizer.Get(labelKey));
        ImGui.SameLine(labelWidth);
        ImGui.SetNextItemWidth(Math.Min(width, ImGui.GetContentRegionAvail().X));
        if (ImGui.BeginCombo($"##{labelKey}", current))
        {
            items();
            ImGui.EndCombo();
        }
    }

    /// <summary>
    /// 設定項目の説明。操作部品の文字の位置にそろえて字下げし、小見出し・箇条書き・段落に分けて描く。
    /// <paramref name="wrapWidth"/> が 0 ならウィンドウの幅で折り返す。
    /// </summary>
    private void Help(string key, float indent = 0, float wrapWidth = 0)
    {
        if (indent > 0)
        {
            ImGui.Indent(indent);
        }

        Prose(localizer.Get(key), wrapWidth);
        if (indent > 0)
        {
            ImGui.Unindent(indent);
        }
    }

    /// <summary>説明文を、小見出し(本文の色)、箇条書き・段落(補足説明の色)に分けて描く。</summary>
    private void Prose(string text, float wrapWidth = 0)
    {
        var first = true;
        foreach (var block in HelpText.Parse(text))
        {
            switch (block.Kind)
            {
                case HelpBlockKind.Heading:
                    if (!first)
                    {
                        ImGui.Spacing();
                    }

                    Wrapped(block.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.Text], wrapWidth);
                    break;
                case HelpBlockKind.Bullet:
                    Bullet(block, wrapWidth);
                    break;
                default:
                    Paragraph(block.Text, wrapWidth);
                    break;
            }

            first = false;
        }
    }

    private void Paragraph(string text, float wrapWidth = 0) => Wrapped(text, helpColor, wrapWidth);

    /// <summary>箇条書きの項目。2行目以降も項目の文字の位置にそろえる。「項目名: 説明」の項目名は本文の色にする。</summary>
    private void Bullet(HelpBlock block, float wrapWidth)
    {
        var lineHeight = ImGui.GetTextLineHeight();
        var indent = lineHeight * 1.1f;
        var at = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddCircleFilled(at + new Vector2(indent * 0.45f, lineHeight * 0.55f), Math.Max(1.5f, lineHeight * 0.12f), ImGui.ColorConvertFloat4ToU32(helpColor));
        ImGui.Indent(indent);
        if (block.Label.Length > 0)
        {
            Wrapped(block.Label, ImGui.GetStyle().Colors[(int)ImGuiCol.Text], wrapWidth);
            ImGui.Indent(indent);
            Wrapped(block.Text, helpColor, wrapWidth);
            ImGui.Unindent(indent);
        }
        else
        {
            Wrapped(block.Text, helpColor, wrapWidth);
        }

        ImGui.Unindent(indent);
    }

    private static void Wrapped(string text, Vector4 color, float wrapWidth)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        if (wrapWidth > 0)
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrapWidth);
            ImGui.TextUnformatted(text);
            ImGui.PopTextWrapPos();
        }
        else
        {
            ImGui.TextWrapped(text);
        }

        ImGui.PopStyleColor();
    }

    /// <summary>長い説明の折りたたみ。初めは閉じている。</summary>
    private void Details(string id, params string[] keys)
    {
        if (ImGui.TreeNode($"{localizer.Get("Config.Details")}###details-{id}"))
        {
            for (var i = 0; i < keys.Length; i++)
            {
                if (i > 0)
                {
                    ImGui.Spacing();
                }

                Prose(localizer.Get(keys[i]));
            }

            ImGui.TreePop();
        }
    }

    /// <summary>まとまりの見出し。</summary>
    private void Heading(string key)
    {
        ImGui.TextUnformatted(localizer.Get(key));
        ImGui.Separator();
    }

    /// <summary>設定項目の間の余白。</summary>
    private static void Gap()
    {
        ImGui.Spacing();
        ImGui.Spacing();
    }

    private string LanguageLabel(DisplayLanguage language) => language switch
    {
        DisplayLanguage.Japanese => localizer.Get("Config.Language.Japanese"),
        DisplayLanguage.English => localizer.Get("Config.Language.English"),
        _ => localizer.Get("Config.Language.Auto"),
    };
}
