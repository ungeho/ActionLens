// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>ゲームが addon をこのフレームに描くかどうかを決める値。</summary>
/// <remarks>
/// <para>
/// AtkUnitBase.IsVisible は、表示の要求があるかどうかだけを示す。HUD の表示設定などで隠された addon は、
/// 表示中の状態のまま描画の対象から外れるので、IsVisible では区別できない。
/// </para>
/// <para>
/// 条件は、ゲーム 2026.11.25.0000.0000 の、addon を順に描く処理と AtkUnitBase.Draw を読んで合わせた。
/// 何が隠したか(ゲームの設定、ほかのプラグイン)には依存しない。
/// </para>
/// </remarks>
/// <param name="VisibilityState">AtkUnitBase.VisibilityState。1=切り替え完了、2=表示、4=非表示。</param>
/// <param name="VisibilityFlags">AtkUnitBase.VisibilityFlags。下位 12 ビットのどれかが立つと描かれない。</param>
/// <param name="Flags1A0">AtkUnitBase.Flags1A0。</param>
/// <param name="Flags1A2">AtkUnitBase.Flags1A2。</param>
/// <param name="IsUiHidden">UI 全体が隠されている。</param>
/// <param name="IgnoresUiHidden">UI 全体が隠されても描かれる addon か。</param>
public readonly record struct TooltipDrawState(
    byte VisibilityState, ushort VisibilityFlags, byte Flags1A0, byte Flags1A2, bool IsUiHidden, bool IgnoresUiHidden)
{
    private const byte Show = 2;
    private const byte ShowComplete = 3;

    /// <summary>消える途中。完了すると 5 になり、描かれなくなる。</summary>
    private const byte Hiding = 4;

    private const ushort HiddenMask = 0x0FFF;
    private const byte DrawableMask = 0x14;
    private const byte LoadedMask = 0x04;

    /// <summary>ゲームが描くか。フェード中も含む。不透明度は含まないので、別に反映する。</summary>
    public bool IsDrawn =>
        VisibilityState is Show or ShowComplete or Hiding
        && (VisibilityFlags & HiddenMask) == 0
        && (Flags1A0 & DrawableMask) == DrawableMask
        && (Flags1A2 & LoadedMask) != 0
        && (!IsUiHidden || IgnoresUiHidden);
}
