// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Figures;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace ActionLens.Tooltip;

/// <summary>アクション Tooltip の「距離」「範囲」を図形の左へ寄せ、図形の位置を決める。</summary>
/// <remarks>
/// <para>
/// ゲームの UI に書き込むのは、この2つの組(親ノード)の位置だけ。ノードの追加、文字や大きさの変更はしない。
/// ゲームは内容の更新時に、この2つの表示と文字だけを変え、位置は変えない(2026.11.25 の実行ファイルで確認)。
/// そのため、図形を出さないときと無効化するときに、ここでもとの位置へ戻す。
/// </para>
/// <para>addon のポインタはフレームをまたいで保持しない。</para>
/// </remarks>
internal sealed unsafe class TooltipHeaderLayout : IDisposable
{
    // ActionDetail.uld(2026.11.25)のノードID。番号だけを信用せず、使う前に構造も確かめる。
    private const uint IconNodeId = 4;
    private const uint DistanceNodeId = 7;
    private const uint RadiusNodeId = 10;

    private const int MaxDepth = 16;

    private readonly IAddonLifecycle addonLifecycle;
    private readonly IGameGui gameGui;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly Configuration configuration;
    private readonly ActionTooltipAugmenter augmenter;
    private readonly List<TooltipRect> obstacles = [];
    private readonly MovedNode distanceNode = new();
    private readonly MovedNode radiusNode = new();
    private bool loggedError;

    public TooltipHeaderLayout(
        IAddonLifecycle addonLifecycle, IGameGui gameGui, IFramework framework, IPluginLog log, Configuration configuration,
        ActionTooltipAugmenter augmenter)
    {
        this.addonLifecycle = addonLifecycle;
        this.gameGui = gameGui;
        this.framework = framework;
        this.log = log;
        this.configuration = configuration;
        this.augmenter = augmenter;

        // 内容の更新の直後に置くので、切り替えた最初のフレームから新しい配置になる。
        // PreDraw は、設定の変更や、ほかのプラグインによる文字の変更に追従するため。
        addonLifecycle.RegisterListener(AddonEvent.PostRequestedUpdate, ActionTooltipAugmenter.AddonName, OnUpdate);
        addonLifecycle.RegisterListener(AddonEvent.PreDraw, ActionTooltipAugmenter.AddonName, OnUpdate);
        addonLifecycle.RegisterListener(AddonEvent.PreFinalize, ActionTooltipAugmenter.AddonName, OnFinalize);
    }

    /// <summary>図形の位置。図形がない、または空きがなければ null。</summary>
    public FigurePlacement? Figure { get; private set; }

    /// <summary>表示中の文字やアイコンが1つでもあるか。なければ Tooltip は見えていない。</summary>
    public bool HasContent => obstacles.Count > 0;

    public void Dispose()
    {
        addonLifecycle.UnregisterListener(AddonEvent.PostRequestedUpdate, ActionTooltipAugmenter.AddonName, OnUpdate);
        addonLifecycle.UnregisterListener(AddonEvent.PreDraw, ActionTooltipAugmenter.AddonName, OnUpdate);
        addonLifecycle.UnregisterListener(AddonEvent.PreFinalize, ActionTooltipAugmenter.AddonName, OnFinalize);

        // Tooltip が隠れていても addon は残るので、表示の有無に関わらず戻す。
        try
        {
            if (!framework.RunOnFrameworkThread(() => Restore(gameGui.GetAddonByName<AtkUnitBase>(ActionTooltipAugmenter.AddonName)))
                .Wait(TimeSpan.FromSeconds(5)))
            {
                log.Warning("Tooltip の配置の復元がタイムアウトしました。");
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "Tooltip の配置を復元できませんでした。");
        }
    }

    /// <summary>配置の問題を調べるための情報。</summary>
    public IReadOnlyList<string> Describe()
    {
        var addon = gameGui.GetAddonByName<AtkUnitBase>(ActionTooltipAugmenter.AddonName);
        if (addon == null || addon->RootNode == null)
        {
            return [];
        }

        var plan = CreatePlan(addon);
        return
        [
            $"Header: arrangement={plan.Arrangement} figure={plan.Figure?.ToString() ?? "空きなし"}",
            DescribeNode(addon, "distance", DistanceNodeId, distanceNode),
            DescribeNode(addon, "range", RadiusNodeId, radiusNode),
            $"Header icon: {GetIcon(addon)?.ToString() ?? "見つからない"}",
            .. obstacles.Select(o => $"Header obstacle: {o}"),
        ];
    }

    private static string DescribeNode(AtkUnitBase* addon, string name, uint id, MovedNode moved)
    {
        var node = GetStatNode(addon, id);
        return node == null
            ? $"Header {name}: 想定した構造のノードがない"
            : $"Header {name}: visible={node->IsVisible()} pos={Position(node)} original={moved.GetOriginal(Position(node))}";
    }

    private void OnUpdate(AddonEvent type, AddonArgs args)
    {
        var addon = (AtkUnitBase*)args.Addon.Address;
        try
        {
            Apply(addon);
        }
        catch (Exception ex)
        {
            Figure = null;
            if (!loggedError)
            {
                loggedError = true;
                log.Error(ex, "Tooltip の配置を変更できませんでした。");
            }
        }
    }

    private void OnFinalize(AddonEvent type, AddonArgs args)
    {
        Figure = null;
        obstacles.Clear();
        distanceNode.Forget();
        radiusNode.Forget();
    }

    private void Apply(AtkUnitBase* addon)
    {
        Figure = null;
        if (addon == null || addon->RootNode == null)
        {
            return;
        }

        if (!configuration.ShowAreaFigure || !augmenter.HasFigure)
        {
            Restore(addon);
            return;
        }

        var plan = CreatePlan(addon);
        Move(GetStatNode(addon, DistanceNodeId), distanceNode, plan.Distance);
        Move(GetStatNode(addon, RadiusNodeId), radiusNode, plan.Radius);
        Figure = plan.Figure;
    }

    private void Restore(AtkUnitBase* addon)
    {
        if (addon != null && addon->RootNode != null)
        {
            Move(GetStatNode(addon, DistanceNodeId), distanceNode, null);
            Move(GetStatNode(addon, RadiusNodeId), radiusNode, null);
        }
    }

    private static void Move(AtkResNode* node, MovedNode moved, Vector2? target)
    {
        if (node != null && moved.MoveTo(target, Position(node)) is { } position)
        {
            node->SetPositionFloat(position.X, position.Y);
        }
    }

    private static Vector2 Position(AtkResNode* node) => new(node->X, node->Y);

    private HeaderPlan CreatePlan(AtkUnitBase* addon)
    {
        obstacles.Clear();
        var root = addon->RootNode;
        ref var manager = ref addon->UldManager;
        if (manager.NodeList == null)
        {
            return default;
        }

        var distance = GetStatNode(addon, DistanceNodeId);
        var radius = GetStatNode(addon, RadiusNodeId);
        for (var i = 0; i < manager.NodeListCount; i++)
        {
            var node = manager.NodeList[i];
            if (node == null || node == root || node == (AtkResNode*)addon->WindowNode || node->Type is NodeType.Res or NodeType.Collision
                || (distance != null && node->ParentNode == distance) || (radius != null && node->ParentNode == radius))
            {
                continue;
            }

            // Tooltip 全体を覆うものは背景とみなす。
            if (TryGetRect(node, root, out var rect)
                && !(rect.Right - rect.Left >= root->Width * 0.9f && rect.Bottom - rect.Top >= root->Height * 0.9f))
            {
                obstacles.Add(rect);
            }
        }

        // 2つの組の構造が想定と違えば、標準の配置のまま空きを探す(そのときは、上のループで障害物に入っている)。
        var known = distance != null && radius != null;
        return HeaderPlanner.Plan(
            root->Width, root->Height, known ? GetIcon(addon) : null, GetStat(distance, distanceNode), GetStat(radius, radiusNode), obstacles);
    }

    /// <summary>「距離」「範囲」の親ノード。ルートの直下にあり、子が文字だけであることを確かめる。</summary>
    private static AtkResNode* GetStatNode(AtkUnitBase* addon, uint id)
    {
        var node = addon->GetNodeById(id);
        if (node == null || node->Type != NodeType.Res || node->ParentNode != addon->RootNode || node->ChildNode == null)
        {
            return null;
        }

        var count = 0;
        for (var child = node->ChildNode; child != null; child = child->PrevSiblingNode)
        {
            if (child->Type != NodeType.Text || ++count > 2)
            {
                return null;
            }
        }

        return count == 2 ? node : null;
    }

    private static TooltipRect? GetIcon(AtkUnitBase* addon)
    {
        var node = addon->GetNodeById(IconNodeId);
        return node != null && (ushort)node->Type >= 1000 && TryGetRect(node, addon->RootNode, out var rect) ? rect : null;
    }

    private static HeaderStat? GetStat(AtkResNode* node, MovedNode moved)
    {
        if (node == null || !node->IsVisible())
        {
            return null;
        }

        // 倍率が変えられていれば、文字の範囲を正しく見積もれない。ゲームの標準は常に1。
        TooltipRect? text = null;
        for (var child = node->ChildNode; child != null; child = child->PrevSiblingNode)
        {
            if (TryGetRect(child, node, out var rect))
            {
                text = text is { } t
                    ? new(MathF.Min(t.Left, rect.Left), MathF.Min(t.Top, rect.Top), MathF.Max(t.Right, rect.Right), MathF.Max(t.Bottom, rect.Bottom))
                    : rect;
            }
        }

        return text is { } bounds ? new(moved.GetOriginal(Position(node)), node->Height, bounds) : null;
    }

    /// <summary>表示中のノードの矩形を、<paramref name="ancestor"/> の中の座標で求める。</summary>
    private static bool TryGetRect(AtkResNode* node, AtkResNode* ancestor, out TooltipRect rect)
    {
        rect = default;
        float left = 0, top = 0, right = node->Width, bottom = node->Height;
        if (node->Type == NodeType.Text && !TryGetTextBounds((AtkTextNode*)node, ref left, ref top, ref right, ref bottom))
        {
            return false;
        }

        // 親の位置と倍率を、基準のノードの手前まで重ねる。
        var current = node;
        for (var depth = 0; current != ancestor; depth++)
        {
            if (current == null || depth >= MaxDepth || !current->IsVisible())
            {
                return false;
            }

            left = current->X + (left * current->ScaleX);
            right = current->X + (right * current->ScaleX);
            top = current->Y + (top * current->ScaleY);
            bottom = current->Y + (bottom * current->ScaleY);
            current = current->ParentNode;
        }

        rect = new TooltipRect(left, top, right, bottom);
        return true;
    }

    /// <summary>文字が実際に占める範囲に絞る。空の文字列なら false。</summary>
    private static bool TryGetTextBounds(AtkTextNode* text, ref float left, ref float top, ref float right, ref float bottom)
    {
        if (text->NodeText.IsEmpty)
        {
            return false;
        }

        ushort width = 0, height = 0;
        text->GetTextDrawSize(&width, &height);
        if (width == 0 || height == 0)
        {
            // 大きさが分からなければ、ノード全体を文字とみなす。
            return true;
        }

        // AlignmentType は、上段・中段・下段 × 左・中央・右 の 0〜8。
        var alignment = (int)text->AlignmentType;
        Narrow(ref left, ref right, width, alignment % 3);
        Narrow(ref top, ref bottom, height, alignment / 3);
        return true;
    }

    private static void Narrow(ref float start, ref float end, float size, int alignment)
    {
        var free = end - start - size;
        if (alignment is < 0 or > 2)
        {
            return;
        }

        // 文字がノードからはみ出すときは、はみ出した分も含める。
        start += alignment switch { 1 => free / 2, 2 => free, _ => 0 };
        end = start + size;
    }
}
