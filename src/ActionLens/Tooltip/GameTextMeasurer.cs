// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Diagnostics;
using System.Text;
using ActionLens.Core.Tooltip;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace ActionLens.Tooltip;

/// <summary>
/// アクション Tooltip の説明文のノードで、文字列の描画幅を測る(Tooltip の整列の B 方式)。
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AtkTextNode.GetTextDrawSize"/> に文字列を渡し、ノードと同じフォント・大きさ・カーニングで測る。
/// ノードの文字や設定は変えない。UI 倍率をかける前の大きさ(considerScale = false)を使い、ノードの幅と同じ単位にする。
/// </para>
/// <para>
/// 測った幅は文字列ごとに覚える。フォントの切り替えなどで同じ文字列の幅が変わったら、覚えた値を捨てる。
/// addon のポインタはフレームをまたいで保持しない。フレームのスレッドからだけ呼ぶ。
/// </para>
/// </remarks>
internal sealed unsafe class GameTextMeasurer(IGameGui gameGui)
{
    // ActionDetail.uld(2026.11.25)の説明文のノード。番号だけを信用せず、種類と折り返しの設定も確かめる。
    private const uint DescriptionNodeId = 19;
    private const int MaxCacheSize = 4096;
    private const string Probe = "ActionLens 0123456789 ・•: 漢字かな";

    private readonly Dictionary<string, int> cache = new(StringComparer.Ordinal);
    private int probeWidth = -1;

    /// <summary>直前の整列で、実際にゲームの関数を呼んだ回数(覚えた値を使った分は含まない)。</summary>
    public int LastCalls { get; private set; }

    /// <summary>直前の整列で、文字幅の取得と整列にかかった時間(ミリ秒)。</summary>
    public double LastMilliseconds { get; private set; }

    /// <summary>これまでの最大の時間(ミリ秒)。</summary>
    public double MaxMilliseconds { get; private set; }

    /// <summary>
    /// 説明文のノードで測って、行をそろえる。ノードが見つからなければ null(呼び出し側は空白でそろえずに表示する)。
    /// </summary>
    public (TooltipAlignmentResult Result, int NodeWidth, int FontSize)? Layout(IReadOnlyList<string> lines, string bullet)
    {
        var started = Stopwatch.GetTimestamp();
        var node = FindNode();
        if (node == null)
        {
            return null;
        }

        var measurer = new NodeMeasurer(node, this);
        var probe = measurer.Raw(Probe);
        measurer.LineHeight = measurer.LastHeight;
        if (probe != probeWidth)
        {
            cache.Clear();
            probeWidth = probe;
        }
        else if (cache.Count > MaxCacheSize)
        {
            cache.Clear();
        }

        var width = node->AtkResNode.Width;
        var result = TooltipAligner.Layout(lines, measurer, new TooltipAlignmentOptions(bullet, MaxWidth: Math.Max(1, width - 2)));
        LastCalls = measurer.Calls;
        LastMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        MaxMilliseconds = Math.Max(MaxMilliseconds, LastMilliseconds);
        return (result, width, node->FontSize);
    }

    private AtkTextNode* FindNode()
    {
        var addon = gameGui.GetAddonByName<AtkUnitBase>(ActionTooltipAugmenter.AddonName);
        if (addon == null)
        {
            return null;
        }

        var node = addon->GetNodeById(DescriptionNodeId);
        if (node == null || node->Type != NodeType.Text || node->Width == 0)
        {
            return null;
        }

        var text = (AtkTextNode*)node;
        return (text->TextFlags & TextFlags.MultiLine) != 0 ? text : null;
    }

    private sealed class NodeMeasurer(AtkTextNode* node, GameTextMeasurer owner) : ITextMeasurer
    {
        public int Calls { get; private set; }

        public int LastHeight { get; private set; }

        /// <summary>1行の高さ。これより高ければ、ノードの折り返しの設定で折り返して測ったとみなす。</summary>
        public int LineHeight { get; set; }

        public int Measure(string text)
        {
            if (!owner.cache.TryGetValue(text, out var width))
            {
                width = Raw(text);
                owner.cache[text] = width;
            }

            return width;
        }

        public int Raw(string text)
        {
            Calls++;
            var bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
            Encoding.UTF8.GetBytes(text, bytes);
            ushort width = 0, height = 0;
            fixed (byte* p = bytes)
            {
                node->GetTextDrawSize(&width, &height, p, 0, -1, false);
            }

            LastHeight = height;

            // 折り返して測られた文字列は、1行に収まらない。幅を大きくして、呼び出し側で折り返させる。
            return LineHeight > 0 && height > LineHeight * 3 / 2 ? Math.Max(width, (int)node->AtkResNode.Width) * 2 : width;
        }
    }
}
