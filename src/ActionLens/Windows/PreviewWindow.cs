// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Potency;
using ActionLens.Core.Comparison;
using ActionLens.Core.Previews;
using ActionLens.Core.Settings;
using ActionLens.Core.WorldPreviews;
using ActionLens.Localization;
using ActionLens.Previews;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace ActionLens.Windows;

/// <summary>
/// 範囲プレビュー。選んだアクションの射程と効果範囲を、メートルの目盛りの付いた図で示す。
/// 自分、対象、設置位置はすべて仮のもので、実際の対象や位置は参照しない。
/// </summary>
/// <remarks>
/// 範囲の解析と効果の対応は Tooltip と同じ処理を使い、この画面は寸法を持たない。
/// 選んだアクションや縮尺は画面の状態だけで、設定には保存しない。
/// </remarks>
public sealed class PreviewWindow : Window
{
    private const int MaxLevel = 100;

    private readonly PreviewActionList actions;
    private readonly AreaResolver areas;
    private readonly RangeEffectResolver effects;
    private readonly PotencyRepository potencies;
    private readonly Localizer localizer;
    private readonly IDataManager dataManager;
    private readonly IPlayerState playerState;
    private readonly IGameGui gameGui;
    private readonly ITextureProvider textures;
    private readonly IPluginLog log;
    private readonly WorldPreviewOverlay world;
    private readonly ImGuiPreviewCanvas canvas = new();
    private readonly HashSet<int> hidden = [];

    private uint job;
    private int level = MaxLevel;
    private uint selected;
    private string search = string.Empty;
    private bool showRange = true;
    private bool follow;
    private uint lastHovered;
    private float? span;
    private PreviewScene? scene;

    private readonly PreviewNavigator navigator = new();

    // 一覧の外から技・ジョブ・レベルが変わったとき、選んだ技が見える位置まで一覧を動かす。
    private bool revealSelected;

    private (uint Id, uint Job, int Level) key;
    private (ActionAreaInfo Area, ActionEffects Effects)? analysis;
    private bool loggedError;
    private Vector4 helpColor = new(0.8f, 0.8f, 0.8f, 1);

    public PreviewWindow(
        PreviewActionList actions, AreaResolver areas, RangeEffectResolver effects, PotencyRepository potencies, Localizer localizer,
        IDataManager dataManager, IPlayerState playerState, IGameGui gameGui, ITextureProvider textures, IPluginLog log, WorldPreviewOverlay world)
        : base("Area preview###ActionLensPreview")
    {
        this.actions = actions;
        this.world = world;
        this.areas = areas;
        this.effects = effects;
        this.potencies = potencies;
        this.localizer = localizer;
        this.dataManager = dataManager;
        this.playerState = playerState;
        this.gameGui = gameGui;
        this.textures = textures;
        this.log = log;
        Size = new Vector2(820, 700);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(480, 360), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
    }

    public override void PreDraw() => WindowName = $"{Get("Title")}###ActionLensPreview";

    /// <summary>畳まれていれば広げる。ワールド上に描く内容は、画面の中身を描くときに決まるため。</summary>
    public void Expand()
    {
        Collapsed = false;
        CollapsedCondition = ImGuiCond.Always;
    }

    /// <summary>消し忘れないよう、画面を閉じたらワールド上の表示も消す。畳んだだけなら残す。</summary>
    public override void OnClose() => world.Stop();

    public override void Draw()
    {
        // 広げ終わったら、利用者がまた畳めるようにする。
        Collapsed = null;

        var style = ImGui.GetStyle();
        var background = style.Colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        helpColor = ReadableColors.Help(ReadableColors.Over(style.Colors[(int)ImGuiCol.Text], background), background);

        if (job == 0)
        {
            var current = playerState.IsLoaded ? playerState.ClassJob.RowId : 0;
            job = actions.Jobs.Contains(current) ? current : actions.Jobs[0];
        }

        FollowHovered();
        DrawSelection();
        ImGui.Separator();

        var listWidth = Math.Min(ImGui.GetFontSize() * 14, ImGui.GetContentRegionAvail().X * 0.4f);
        using (var list = ImRaii.Child("##actions", new Vector2(listWidth, 0), true))
        {
            if (list)
            {
                DrawList();
            }
        }

        ImGui.SameLine();

        // スクロールバーが出たり消えたりすると、図の大きさが変わって縮尺が動くので、常に出す。
        using var detail = ImRaii.Child("##detail", Vector2.Zero, false, ImGuiWindowFlags.AlwaysVerticalScrollbar);
        if (detail)
        {
            DrawDetail();
        }
    }

    // ---- 選択 ----

    private void DrawSelection()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Get("Job"));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 9);
        using (var combo = ImRaii.Combo("##job", JobName(job)))
        {
            if (combo)
            {
                foreach (var id in actions.Jobs)
                {
                    if (ImGui.Selectable($"{JobName(id)}##{id}", id == job))
                    {
                        job = id;
                        revealSelected = true;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.TextUnformatted(Get("Level"));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 7);
        if (ImGui.InputInt("##level", ref level))
        {
            level = Math.Clamp(level, 1, MaxLevel);
            revealSelected = true;
        }

        ImGui.Checkbox(Get("Follow"), ref follow);
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(Get("FollowHelp"));
        }
    }

    /// <summary>カーソルを合わせたアクションが変わったときだけ切り替える。一覧から選び直した技を、同じ技の上に残ったカーソルで戻さない。</summary>
    private void FollowHovered()
    {
        if (navigator.Dragging != PreviewAnchor.None)
        {
            return;
        }

        var hovered = gameGui.HoveredAction is { DetailKind: DetailKind.Action } action ? (action.ActionId != 0 ? action.ActionId : action.BaseActionId) : 0;
        if (hovered == lastHovered)
        {
            return;
        }

        lastHovered = hovered;
        if (!follow || hovered == 0)
        {
            return;
        }

        if (!actions.Contains(job, hovered))
        {
            var current = playerState.IsLoaded ? playerState.ClassJob.RowId : 0;
            var owner = actions.Jobs.Contains(current) && actions.Contains(current, hovered) ? current : actions.Jobs.FirstOrDefault(j => actions.Contains(j, hovered));
            if (owner == 0)
            {
                return; // 採集・製作や PvP など、対象にしていないアクション。
            }

            job = owner;
        }

        revealSelected = true;
        Select(hovered);
    }

    private void Select(uint id)
    {
        if (id == selected)
        {
            return;
        }

        selected = id;
        scene = null;
        navigator.Reset();
        hidden.Clear();
    }

    /// <summary>選んでいる技。一覧のスクロールや絞り込みで行が見えなくても、常に分かるようにする。</summary>
    private void DrawSelected(IReadOnlyList<uint> found, Func<uint, bool> matches)
    {
        if (selected == 0)
        {
            return;
        }

        Help(Get("Selected"));
        var line = ImGui.GetTextLineHeightWithSpacing();
        if (actions.Icon(selected) is var icon and not 0)
        {
            ImGui.Image(textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, new Vector2(line));
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        }

        ImGui.TextWrapped(actions.Name(selected, localizer.DataLanguage));
        if (!found.Contains(selected))
        {
            Help(Get("SelectedNotListed"));
        }
        else if (!matches(selected))
        {
            Help(Get("SelectedFiltered"));
        }

        ImGui.Separator();
    }

    private void DrawList()
    {
        var found = actions.Find(job, level);
        bool Matches(uint id) => actions.Name(id, localizer.DataLanguage).Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase);
        DrawSelected(found, Matches);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##search", Get("Search"), ref search, 60);
        var line = ImGui.GetTextLineHeightWithSpacing();
        using var scroll = ImRaii.Child("##scroll", Vector2.Zero);
        if (!scroll)
        {
            return;
        }

        var any = false;
        foreach (var id in found)
        {
            var name = actions.Name(id, localizer.DataLanguage);
            if (!Matches(id))
            {
                continue;
            }

            any = true;
            var at = ImGui.GetCursorScreenPos();
            if (ImGui.Selectable($"##{id}", id == selected, ImGuiSelectableFlags.None, new Vector2(0, line)))
            {
                Select(id);
            }

            if (id == selected && revealSelected && !ImGui.IsItemVisible())
            {
                ImGui.SetScrollHereY(0.5f);
            }

            if (!ImGui.IsItemVisible())
            {
                continue;
            }

            var draw = ImGui.GetWindowDrawList();
            if (actions.Icon(id) is var icon and not 0)
            {
                draw.AddImage(textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty().Handle, at, at + new Vector2(line));
            }

            draw.AddText(at + new Vector2(line + ImGui.GetStyle().ItemInnerSpacing.X, (line - ImGui.GetTextLineHeight()) / 2), ImGui.GetColorU32(ImGuiCol.Text), name);
        }

        revealSelected = false;
        if (!any)
        {
            Help(Get("NoMatch"));
        }
    }

    // ---- 図と説明 ----

    private void DrawDetail()
    {
        if (selected == 0)
        {
            world.Clear();
            Help(Get("Select"));
            return;
        }

        if (Analyze() is not { } current)
        {
            world.Clear();
            Help(Get("Failed"));
            return;
        }

        var range = PreviewRange.Of(current.Area.Raw, job);
        if (navigator.Dragging == PreviewAnchor.None && world.PinnedScene() is { } pinned)
        {
            scene = pinned;
        }

        scene ??= PreviewScene.Default(range.Meters);
        var preview = ActionPreviewBuilder.Build(current.Area, current.Effects, range, scene);

        ImGui.TextUnformatted($"{actions.Name(selected, localizer.DataLanguage)}  (ID {selected})");
        if (DrawOptions(preview))
        {
            scene = PreviewScene.Default(range.Meters);
            navigator.Reset();
            preview = ActionPreviewBuilder.Build(current.Area, current.Effects, range, scene);
            if (world.IsPinned)
            {
                world.Pin(scene);
            }
        }

        DrawWorld(preview);

        preview = DrawFigure(preview, () => ActionPreviewBuilder.Build(current.Area, current.Effects, range, scene));
        if (world.IsPinned && navigator.Dragging != PreviewAnchor.None)
        {
            world.Pin(preview.Scene);
        }

        world.Show(preview, hidden, showRange);
        if (preview.Anchors.Count > 0)
        {
            Help(Get("DragHint"));
        }

        Help(Get("Legend"));
        ImGui.TextWrapped(PreviewText.Range(preview, localizer));
        if (PreviewText.Distance(preview, localizer) is { } distance)
        {
            ImGui.TextWrapped(distance);
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(Get("Regions"));
        ImGui.Separator();
        for (var i = 0; i < preview.Regions.Count; i++)
        {
            DrawRegion(preview, i);
        }

        var notes = PreviewText.Notes(preview, localizer);
        if (notes.Count > 0)
        {
            ImGui.Spacing();
            ImGui.TextUnformatted(Get("Notes"));
            ImGui.Separator();
            foreach (var note in notes)
            {
                Help(note);
            }
        }
    }

    /// <summary>ワールド上の表示の操作。</summary>
    private void DrawWorld(ActionPreview preview)
    {
        var block = world.IsOn ? WorldPreviewStop.None : world.Block;
        var on = world.IsOn;
        using (ImRaii.Disabled(block != WorldPreviewStop.None))
        {
            if (ImGui.Checkbox(Get("World.Show"), ref on))
            {
                if (on)
                {
                    world.Start();
                }
                else
                {
                    world.Stop();
                }
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(Get("World.ShowHelp"));
        }

        var backend = world.Backend == WorldBackend.Surface;
        if (!world.IsOn)
        {
            DrawBackend(ref backend);
            if (block != WorldPreviewStop.None)
            {
                Help(Fill("World.Blocked", Get($"World.Stop.{block}")));
            }
            else if (world.LastStop is not (WorldPreviewStop.None or WorldPreviewStop.User))
            {
                Help(Fill("World.Stopped", Get($"World.Stop.{world.LastStop}") + (world.LastStop == WorldPreviewStop.Renderer ? Get($"World.Failure.{world.LastFailure}") : string.Empty)));
            }

            return;
        }

        if (preview.Anchors.Count > 0)
        {
            ImGui.SameLine();
            var pin = world.IsPinned;
            if (ImGui.Checkbox(Get("World.Pin"), ref pin))
            {
                world.Pin(pin ? preview.Scene : null);
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Get("World.PinHelp"));
            }
        }

        DrawBackend(ref backend);
        Help(Get(backend ? "World.SurfaceLimits" : "World.Limits"));
        if (preview.Regions.Any(r => r.Accuracy == PreviewAccuracy.Partial))
        {
            Help(Get("World.Partial"));
        }

        Help(Fill("World.Cost", world.Cost.Milliseconds.ToString("0.00", CultureInfo.InvariantCulture), world.Cost.Bytes));
        if (backend)
        {
            Help(Get($"World.Visibility.{world.Visibility}"));
        }
    }

    /// <summary>描き方の切り替え。既定は標準の方式。</summary>
    private void DrawBackend(ref bool surface)
    {
        if (ImGui.Checkbox(Get("World.Surface"), ref surface))
        {
            world.Backend = surface ? WorldBackend.Surface : WorldBackend.Overlay;
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(Get("World.SurfaceHelp"));
        }
    }

    /// <summary>射程の円と縮尺の設定。戻り値は、位置を戻すボタンを押したか。</summary>
    private bool DrawOptions(ActionPreview preview)
    {
        ImGui.Checkbox(Get("ShowRange"), ref showRange);
        ImGui.SameLine();
        ImGui.TextUnformatted(Get("Scale"));
        var scaleHelp = ImGui.IsItemHovered();
        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 8);
        var auto = Fill("ScaleAuto", (span == null ? navigator.Current : null)?.Span ?? PreviewViewport.Fit(preview, Vector2.Zero, Vector2.One, null, showRange).Span);
        using (var combo = ImRaii.Combo("##scale", span is { } s ? Fill("Meters", s) : auto))
        {
            if (combo)
            {
                if (ImGui.Selectable(auto, span == null))
                {
                    span = null;
                }

                foreach (var option in PreviewViewport.Spans)
                {
                    if (ImGui.Selectable(Fill("Meters", option), span == option))
                    {
                        span = option;
                    }
                }
            }
        }

        if (scaleHelp || ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(Get("ScaleHelp"));
        }

        ImGui.SameLine();
        return ImGui.Button(Get("Reset"));
    }

    /// <summary>図を描き、印のドラッグを処理する。戻り値は、動かした後の内容。</summary>
    private ActionPreview DrawFigure(ActionPreview preview, Func<ActionPreview> rebuild)
    {
        var available = ImGui.GetContentRegionAvail();
        var minimum = ImGui.GetFontSize() * 14;
        var size = new Vector2(Math.Max(minimum, available.X), Math.Clamp(available.Y * 0.62f, minimum, Math.Max(minimum, available.X)));
        var origin = ImGui.GetCursorScreenPos();
        var scale = ImGuiHelpers.GlobalScale;
        var view = navigator.View(preview, origin, size, span, showRange);

        ImGui.InvisibleButton("##figure", view.Size);
        if (ImGui.IsItemActivated())
        {
            navigator.Press(preview, ImGui.GetMousePos(), 16 * scale);
        }
        else if (!ImGui.IsItemActive())
        {
            navigator.Release();
        }

        if (navigator.Dragging != PreviewAnchor.None)
        {
            // 描く前に反映し、印がカーソルから1フレーム遅れないようにする。
            scene = navigator.Move(preview.Scene, ImGui.GetMousePos());
            preview = rebuild();
        }

        var draw = ImGui.GetWindowDrawList();
        canvas.DrawList = draw;
        draw.PushClipRect(origin, origin + view.Size, true);
        PreviewPainter.Paint(preview, PreviewText.Labels(preview, localizer), view, canvas, hidden, showRange, scale);
        draw.PopClipRect();
        Help(PreviewText.Extent(view, localizer));
        return preview;
    }

    private void DrawRegion(ActionPreview preview, int index)
    {
        using var id = ImRaii.PushId(index);
        var text = PreviewText.Region(preview, index, localizer);
        var indent = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X;
        if (preview.Regions.Count > 1)
        {
            var visible = !hidden.Contains(index);
            if (ImGui.Checkbox("##visible", ref visible))
            {
                _ = visible ? hidden.Remove(index) : hidden.Add(index);
            }

            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        }
        else
        {
            var at = ImGui.GetCursorScreenPos();
            var box = ImGui.GetTextLineHeight();
            var color = EffectPalette.Color(preview.Regions[index].Effect?.Categories[0] ?? EffectCategory.Unknown);
            ImGui.GetWindowDrawList().AddRectFilled(at + new Vector2(box * 0.1f), at + new Vector2(box * 0.9f), ImGui.ColorConvertFloat4ToU32(color));
            ImGui.Dummy(new Vector2(ImGui.GetFrameHeight(), box));
            ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        }

        ImGui.TextWrapped(text.Title);
        ImGui.Indent(indent);
        ImGui.TextWrapped(text.Effects);
        Help(text.Accuracy);
        if (text.Sources.Length > 0)
        {
            Help(Fill("Sources", text.Sources));
        }

        ImGui.Unindent(indent);
        ImGui.Spacing();
    }

    // ---- 解析 ----

    private (ActionAreaInfo Area, ActionEffects Effects)? Analyze()
    {
        if (key == (selected, job, level))
        {
            return analysis;
        }

        key = (selected, job, level);
        hidden.Clear();
        navigator.Reset();
        try
        {
            analysis = null;
            if (actions.Raw(selected) is { } raw)
            {
                var area = areas.Resolve(raw, level);
                analysis = (area, effects.Resolve(area, potencies.Get(selected, (int)job, level)));
            }
        }
        catch (Exception ex)
        {
            if (!loggedError)
            {
                loggedError = true;
                log.Error(ex, $"範囲プレビューの解析に失敗しました(アクション {selected})。以降の同じエラーは記録しません。");
            }
        }

        return analysis;
    }

    private string JobName(uint id) =>
        dataManager.GetExcelSheet<ClassJob>(localizer.DataLanguage).GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);

    private string Get(string name) => localizer.Get($"Preview.{name}");

    private string Fill(string name, params object[] args) => string.Format(CultureInfo.InvariantCulture, Get(name), args);

    private void Help(string text)
    {
        using var color = ImRaii.PushColor(ImGuiCol.Text, helpColor);
        ImGui.TextWrapped(text);
    }
}
