// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.WorldPreviews;
using ActionLens.Graphics;
using Dalamud.Plugin;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;

namespace ActionLens.Previews;

/// <summary>実験的な描画方式(<see cref="WorldRenderer"/>)と、ゲームとの接続。</summary>
/// <remarks>
/// 参照するゲームの内部は、FFXIVClientStructs が公開している、シーンの深度テクスチャとバックバッファだけ。どちらも読むだけで、フックも使わない。
/// 描画の資源は、最初に描くときに作り、<see cref="Dispose"/> で捨てる。ゲームのテクスチャは毎フレーム取り直し、ポインターを次のフレームに持ち越さない。
/// </remarks>
internal sealed unsafe class GameSurface(IDalamudPluginInterface pluginInterface) : IDisposable
{
    private WorldRenderer? renderer;

    public WorldVisibility Visibility => renderer?.Visibility ?? WorldVisibility.Unknown;

    /// <returns>ImGui に渡せるテクスチャ。このフレームに描けなければ 0。</returns>
    /// <exception cref="WorldRenderException">続けられない。</exception>
    public nint Render(WorldFigure figure, WorldPose pose, Matrix4x4 matrix, Vector2 size, float scale)
    {
        var targets = RenderTargetManager.Instance();
        var device = Device.Instance();
        var depth = targets == null ? null : targets->DepthStencil;
        if (depth == null)
        {
            throw new WorldRenderException(WorldRenderFailure.Depth, "シーンの深度テクスチャがありません。");
        }

        if (device == null || device->SwapChain == null || device->SwapChain->BackBuffer == null)
        {
            throw new WorldRenderException(WorldRenderFailure.GameImage, "バックバッファがありません。");
        }

        renderer ??= new(pluginInterface.UiBuilder.DeviceHandle);
        return renderer.Render(
            figure, pose, new(matrix, size, scale), new((nint)depth->D3D11Texture2D, depth->ActualWidth, depth->ActualHeight), (nint)device->SwapChain->BackBuffer->D3D11Texture2D);
    }

    public void Dispose()
    {
        renderer?.Dispose();
        renderer = null;
    }
}
