// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Diagnostics;
using System.Numerics;
using ActionLens.Core.Areas;
using ActionLens.Core.Effects;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;
using ActionLens.Graphics;
using ActionLens.Localization;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using Lumina.Excel.Sheets;

namespace ActionLens.Previews;

/// <summary>範囲プレビューの内容を、ゲーム画面に重ねて描く。戦闘・コンテンツの外だけで動く。</summary>
/// <remarks>
/// ワールド座標を画面の座標に変換し、ImGui の背景の描画リストに描く。描画リストは毎フレーム作り直されるので、
/// 描かなければ何も残らない。ゲームの状態やオブジェクトは書き換えず、フックもシグネチャの検索も使わない。
/// 参照するのは自分の位置と向き、カメラの行列、表示条件だけで、敵や実際の対象は参照しない。
/// 利用者が実験的な方式を選んだときだけ、面と線を <see cref="GameSurface"/> で描く。印と文字はどちらの方式でも ImGui で描く。
/// </remarks>
public sealed class WorldPreviewOverlay : IDisposable
{
    // Dalamud の WorldToScreen と同じ行列を使うので、本来は一致する。違えば、構造の読み取りが壊れている。
    private const float ProjectionTolerance = 2;

    private static readonly ConditionFlag[] AreaChange = [ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.LoggingOut];

    private static readonly ConditionFlag[] Duty =
    [
        ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95, ConditionFlag.InDeepDungeon, ConditionFlag.DutyRecorderPlayback,
        ConditionFlag.RolePlaying, ConditionFlag.ChocoboRacing, ConditionFlag.PlayingLordOfVerminion, ConditionFlag.PlayingMiniGame,
        ConditionFlag.ParticipatingInCustomMatch,
    ];

    private static readonly ConditionFlag[] Pvp = [ConditionFlag.PvPDisplayActive, ConditionFlag.InDuelingArea];

    private static readonly ConditionFlag[] Cutscene =
        [ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.CreatingCharacter];

    private readonly IClientState clientState;
    private readonly IObjectTable objectTable;
    private readonly ICondition condition;
    private readonly IDataManager dataManager;
    private readonly IGameGui gameGui;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly Localizer localizer;

    private readonly WorldPreviewSession session = new();
    private readonly WorldPainter painter = new();
    private readonly ImGuiWorldCanvas canvas = new();
    private readonly GameSurface surface;

    private ActionPreview? preview;
    private HashSet<int> hidden = [];
    private bool showRange;
    private WorldPins? pins;

    private WorldFigure? figure;
    private (ActionAreaInfo Area, ActionEffects? Effects, PreviewRange Range, PreviewScene Scene, bool ShowRange, ClientLanguage Language)? figureKey;
    private WorldLabels? labels;
    private (ActionAreaInfo Area, ActionEffects? Effects, PreviewRange Range, ClientLanguage Language)? labelsKey;
    private (uint Territory, bool IsAllowed) place;

    private WorldBackend backend;

    public WorldPreviewOverlay(
        IDalamudPluginInterface pluginInterface,
        IClientState clientState, IObjectTable objectTable, ICondition condition, IDataManager dataManager, IGameGui gameGui, IFramework framework, IPluginLog log, Localizer localizer)
    {
        this.clientState = clientState;
        this.objectTable = objectTable;
        this.condition = condition;
        this.dataManager = dataManager;
        this.gameGui = gameGui;
        this.framework = framework;
        this.log = log;
        this.localizer = localizer;
        surface = new(pluginInterface);

        // UI を隠している間は描画が呼ばれない。その間に戦闘やエリア移動があっても消えるよう、別に監視する。
        framework.Update += OnUpdate;
        clientState.Logout += OnLogout;
        clientState.TerritoryChanged += OnTerritoryChanged;
        condition.ConditionChange += OnConditionChange;
    }

    public bool IsOn => session.IsOn;

    public WorldPreviewStop LastStop => session.LastStop;

    /// <summary><see cref="WorldPreviewStop.Renderer"/> で消した理由。</summary>
    public WorldRenderFailure LastFailure { get; private set; }

    /// <summary>描き方。保存しないので、プラグインを読み込むたびに既定の方式に戻る。</summary>
    public WorldBackend Backend
    {
        get => backend;
        set
        {
            if (backend != value)
            {
                backend = value;
                surface.Dispose();
            }
        }
    }

    /// <summary>実験的な方式で描いたものが、画面に出ているか。</summary>
    public WorldVisibility Visibility => surface.Visibility;

    /// <summary>今、表示を始められない理由。</summary>
    public WorldPreviewStop Block => ReadState().Block;

    /// <summary>仮の対象などを、ワールドに固定しているか。</summary>
    public bool IsPinned => pins != null;

    /// <summary>直前のフレームの描画にかかった時間(ミリ秒)と、確保したメモリ(バイト)。</summary>
    public (double Milliseconds, long Bytes) Cost { get; private set; }

    /// <summary>利用者の操作で表示する。</summary>
    public WorldPreviewStop Start() => session.Start(ReadState());

    public void Stop(WorldPreviewStop reason = WorldPreviewStop.User)
    {
        session.Stop(reason);
        if (!session.IsOn)
        {
            Release();
        }
    }

    /// <summary>描く内容。範囲の画面が、開いている間は毎フレーム、<see cref="Draw"/> より先に渡す。</summary>
    public void Show(ActionPreview content, IReadOnlySet<int> hiddenRegions, bool range)
    {
        if (!hidden.SetEquals(hiddenRegions))
        {
            hidden = [.. hiddenRegions];
            figureKey = null;
        }

        preview = content;
        showRange = range;
    }

    /// <summary>描く内容がない。</summary>
    public void Clear() => preview = null;

    /// <summary>仮の対象などを今の場所に固定する。null なら、自分に付いてくるようにする。</summary>
    public void Pin(PreviewScene? scene) => pins = scene != null && Pose() is { } pose ? WorldPins.From(scene, pose) : null;

    /// <summary>固定した位置を、今の自分から見た座標にしたもの。固定していなければ null。</summary>
    public PreviewScene? PinnedScene() => pins is { } p && Pose() is { } pose ? p.ToScene(pose) : null;

    /// <summary>範囲の画面を描いた後に呼ぶ。先に呼ぶと、選び直したときや再開したときに、1フレームだけ前の内容を描く。</summary>
    public void Draw()
    {
        if (!session.IsOn || !session.Update(ReadState()))
        {
            Release();
            return;
        }

        if (preview == null || Pose() is not { } pose)
        {
            return;
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (!TryGetProjection(pose, out var view, out var matrix))
            {
                return;
            }

            var scene = pins is { } p ? p.ToScene(pose) : preview.Scene;
            var content = Figure(preview, scene);
            canvas.DrawList = ImGui.GetBackgroundDrawList(ImGui.GetMainViewport());
            if (backend == WorldBackend.Surface)
            {
                var texture = surface.Render(content, pose, matrix, view.Size, ImGuiHelpers.GlobalScale);
                if (texture == 0)
                {
                    return;
                }

                canvas.DrawList.AddImage(new ImTextureID(texture), view.Origin, view.Origin + view.Size);
            }

            painter.Paint(content, pose, view, canvas, ImGuiHelpers.GlobalScale, shapes: backend == WorldBackend.Overlay);
        }
        catch (WorldRenderException ex)
        {
            log.Error(ex, $"実験的な描画方式を続けられないので、表示を消しました({ex.Reason})。");
            LastFailure = ex.Reason;
            Stop(WorldPreviewStop.Renderer);
        }
        catch (Exception ex)
        {
            // テクスチャを描画リストに渡した後かもしれない。このフレームでは捨てず、次の Draw の始めに捨てる。
            log.Error(ex, "ワールド上の範囲表示に失敗したので、表示を消しました。");
            session.Stop(WorldPreviewStop.Error);
        }
        finally
        {
            canvas.DrawList = default;
            Cost = (Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    public void Dispose()
    {
        condition.ConditionChange -= OnConditionChange;
        clientState.TerritoryChanged -= OnTerritoryChanged;
        clientState.Logout -= OnLogout;
        framework.Update -= OnUpdate;
        Stop();
        Release();
    }

    private void OnUpdate(IFramework _)
    {
        if (session.IsOn && !session.Update(ReadState()))
        {
            Release();
        }
    }

    private void OnLogout(int type, int code) => Stop(WorldPreviewStop.NoCharacter);

    private void OnTerritoryChanged(uint territory) => Stop(WorldPreviewStop.AreaChange);

    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        if (flag == ConditionFlag.InCombat && value)
        {
            Stop(WorldPreviewStop.Combat);
        }
    }

    /// <summary>位置、描いた内容、描画の資源を捨てる。次に始めたとき、前の内容や、別の場所に固定した位置を使わない。</summary>
    /// <remarks>
    /// <see cref="Draw"/> で描画リストに渡したテクスチャは、ImGui が同じフレームの終わりに使う。
    /// ここを呼ぶのは、範囲の画面の操作(<see cref="Draw"/> より先)、<see cref="Draw"/> の中の渡す前、描画の外の監視だけなので、使う前に捨てることはない。
    /// </remarks>
    private void Release()
    {
        surface.Dispose();
        preview = null;
        pins = null;
        figure = null;
        figureKey = null;
        labels = null;
        labelsKey = null;
        Cost = default;
    }

    /// <summary>範囲、位置、表示する範囲、言語が変わったときだけ作り直す。</summary>
    private WorldFigure Figure(ActionPreview content, PreviewScene scene)
    {
        var key = (content.Area, content.Effects, content.Range, scene, showRange, localizer.DataLanguage);
        if (figure == null || figureKey != key)
        {
            var placed = scene == content.Scene ? content : ActionPreviewBuilder.Build(content.Area, content.Effects, content.Range, scene);

            // 文字は位置によらない。固定した位置で歩くと図形は毎フレーム作り直すので、文字は使い回す。
            var textKey = (content.Area, content.Effects, content.Range, key.DataLanguage);
            if (labels == null || labelsKey != textKey)
            {
                labels = PreviewText.World(placed, localizer);
                labelsKey = textKey;
            }

            figure = WorldFigure.Build(placed, labels, hidden, showRange);
            figureKey = key;
        }

        return figure;
    }

    private WorldPose? Pose() =>
        ThreadSafety.IsMainThread && objectTable.LocalPlayer is { } player && new WorldPose(player.Position, player.Rotation) is { IsValid: true } pose ? pose : null;

    private unsafe bool TryGetProjection(WorldPose pose, out WorldProjection view, out Matrix4x4 matrix)
    {
        view = default;
        matrix = default;
        var control = Control.Instance();
        var device = Device.Instance();
        if (control == null || device == null)
        {
            return false;
        }

        matrix = control->ViewProjectionMatrix;
        view = new(matrix, ImGuiHelpers.MainViewport.Pos, new Vector2(device->Width, device->Height));
        if (!view.IsUsable)
        {
            return false;
        }

        // Dalamud の公開 API の結果と、自分の位置で比べる。カメラの後ろなら、どちらも座標を使わない。
        if (view.TryProject(pose.Position, out var own)
            && (!gameGui.WorldToScreen(pose.Position, out var expected, out _) || !(Vector2.Distance(own, expected) <= ProjectionTolerance)))
        {
            Stop(WorldPreviewStop.Projection);
            return false;
        }

        return true;
    }

    private WorldPreviewState ReadState()
    {
        if (!ThreadSafety.IsMainThread)
        {
            return default;
        }

        var territory = clientState.TerritoryType;
        if (place.Territory != territory)
        {
            var row = dataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory);
            place = (territory, row is { } r && WorldPreviewState.IsAllowedPlace(r.TerritoryIntendedUse.RowId, r.ContentFinderCondition.RowId));
        }

        return new(
            clientState.IsLoggedIn && objectTable.LocalPlayer != null, Any(AreaChange), condition[ConditionFlag.InCombat], Any(Duty), clientState.IsPvP || Any(Pvp),
            Any(Cutscene), clientState.IsGPosing, condition[ConditionFlag.Unconscious], territory, place.IsAllowed);
    }

    // ICondition.Any(params) は引数の配列を毎回作るので、使わない。
    private bool Any(ConditionFlag[] flags)
    {
        foreach (var flag in flags)
        {
            if (condition[flag])
            {
                return true;
            }
        }

        return false;
    }
}
