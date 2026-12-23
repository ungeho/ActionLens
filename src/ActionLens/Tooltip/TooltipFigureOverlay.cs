// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Figures;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using ActionLens.Core.Tooltip;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace ActionLens.Tooltip;

/// <summary>表示中のアクション Tooltip の右上に、効果範囲の模式図を重ねて描く。</summary>
/// <remarks>
/// <para>
/// 方式: ゲームの UI は読み取るだけで、ノードの追加も書き換えもしない。位置は <see cref="TooltipHeaderLayout"/> が決める。
/// <see cref="Draw"/> は UiBuilder.Draw(メインスレッド)から毎フレーム呼ばれ、その時点の Tooltip の位置、倍率、
/// 不透明度に合わせて描く。描かなければ何も残らないので、Tooltip が閉じたときや無効化したときの後始末がない。
/// </para>
/// <para>addon のポインタはフレームをまたいで保持しない。</para>
/// </remarks>
internal sealed unsafe class TooltipFigureOverlay(
    IGameGui gameGui, IPluginLog log, Configuration configuration, ActionTooltipAugmenter augmenter, TooltipHeaderLayout layout)
{
    private readonly ImGuiFigureCanvas canvas = new();
    private bool loggedError;

    /// <summary>UiBuilder.Draw から呼ぶ。</summary>
    public void Draw()
    {
        try
        {
            if (!configuration.ShowAreaFigure || gameGui.GameUiHidden || augmenter.GetCurrentFigure() is not { } figure)
            {
                return;
            }

            // 中身が1つも表示されていなければ、Tooltip は見えていない。
            var addon = GetDrawnAddon();
            if (addon == null || layout.Figure is not { } place || !layout.HasContent)
            {
                return;
            }

            var root = addon->RootNode;
            var viewport = ImGuiHelpers.MainViewport;
            canvas.DrawList = ImGui.GetBackgroundDrawList(viewport);
            var origin = viewport.Pos + new Vector2(root->X + (place.Left * root->ScaleX), root->Y + (place.Top * root->ScaleY));

            // ぼやけないよう、ピクセルの境界にそろえる。
            origin = new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y));
            FigurePainter.Paint(figure, canvas, origin, MathF.Round(place.Size * root->ScaleX), root->Color.A / 255f);
        }
        catch (Exception ex)
        {
            if (!loggedError)
            {
                loggedError = true;
                log.Error(ex, "範囲の図形を描画できませんでした。");
            }
        }
        finally
        {
            canvas.DrawList = default;
        }
    }

    /// <summary>配置の問題を調べるための情報。</summary>
    public IReadOnlyList<string> Describe()
    {
        var addon = gameGui.GetAddonByName<AtkUnitBase>(ActionTooltipAugmenter.AddonName);
        if (addon == null || addon->RootNode == null)
        {
            return ["Figure: addon なし"];
        }

        var root = addon->RootNode;
        return
        [
            $"Figure: kind={augmenter.CurrentFigureKind?.ToString() ?? "なし"} enabled={configuration.ShowAreaFigure} visible={addon->IsVisible} " +
            $"pos=({root->X}, {root->Y}) scale={root->ScaleX} size={root->Width}x{root->Height} alpha={root->Color.A}",
            $"Figure addon: drawn={GetDrawState(addon).IsDrawn} {GetDrawState(addon)}",
            .. (augmenter.CurrentFigureEffects?.Ranges ?? []).Select(
                r => $"Figure effect: {r.Key} colors=[{string.Join(", ", r.Categories)}] basis={r.Basis} "
                    + $"effects=[{string.Join(", ", r.Effects.Select(e => $"{e.Kind}->{e.Recipient}:{e.Trigger}{(e.IsRadiusUnverified ? "(radius unverified)" : "")}"))}] "
                    + $"excluded=[{string.Join(", ", r.Excluded.Select(e => $"{e.Kind}:{e.Reason}"))}]"),
            .. augmenter.CurrentFigureEffects?.Supplements is { Count: > 0 } supplements
                ? new[] { $"Figure supplements: {string.Join(", ", supplements.Select(e => $"{e.Kind}->{e.Recipient}:{e.Trigger}"))}" }
                : [],
            .. augmenter.CurrentFigureEffects?.Movement is { } movement
                ? new[] { $"Figure movement: {movement.Kind} distance={movement.Distance?.ToString() ?? "unknown"} attack={movement.WithAttack}" }
                : [],
            .. augmenter.CurrentFigureEffects?.FollowUp is { } followUp
                ? new[] { $"Figure follow-up: {followUp.Relation} actions=[{string.Join(", ", followUp.ActionIds)}] kinds=[{string.Join(", ", followUp.Kinds)}] conditional=[{string.Join(", ", followUp.ConditionalKinds)}] "
                    + $"detected=[{string.Join(", ", augmenter.CurrentFigureEffects.Detected.Select(d => d.Kind).Distinct())}]" }
                : [],
            .. layout.Describe(),
        ];
    }

    private static TooltipDrawState GetDrawState(AtkUnitBase* addon)
    {
        var manager = RaptureAtkUnitManager.Instance();
        return new(
            (byte)addon->VisibilityState, addon->VisibilityFlags, addon->Flags1A0, addon->Flags1A2,
            manager != null && manager->Flags.HasFlag(AtkUnitManagerFlags.UiHidden), addon->IgnoreUIDisplayMode);
    }

    /// <summary>ゲームが実際に描いている Tooltip。IsVisible は、設定などで隠されていても真のままなので使わない。</summary>
    private AtkUnitBase* GetDrawnAddon()
    {
        var addon = gameGui.GetAddonByName<AtkUnitBase>(ActionTooltipAugmenter.AddonName);
        return addon != null && GetDrawState(addon).IsDrawn && addon->RootNode != null && addon->RootNode->IsVisible() && addon->RootNode->Color.A > 0
            ? addon
            : null;
    }
}
