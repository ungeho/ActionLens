// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace ActionLens.Graphics;

/// <summary>描画を始められない、または続けられない理由。</summary>
public enum WorldRenderFailure
{
    None,

    /// <summary>デバイスがない、機能が足りない、または失われた。</summary>
    Device,
    Shader,

    /// <summary>深度テクスチャがない、または知らない形式。</summary>
    Depth,

    /// <summary>ゲーム画面のテクスチャがない、または知らない形式。</summary>
    GameImage,

    /// <summary>テクスチャやバッファを作れない。</summary>
    Resource,
}

public sealed class WorldRenderException(WorldRenderFailure reason, string message) : Exception(message)
{
    public WorldRenderFailure Reason { get; } = reason;
}

/// <summary>描いたものが画面に出ているか。数フレーム遅れて分かる。</summary>
public enum WorldVisibility
{
    Unknown,
    Visible,

    /// <summary>描ける地面が画面にない。</summary>
    NoSurface,

    /// <summary>描いたものが、すべてゲームの UI として抜かれた。</summary>
    Masked,
}

/// <param name="Texture">ID3D11Texture2D。借りるだけで、所有しない。</param>
/// <param name="Width">テクスチャのうち、実際に描かれている部分。動的解像度では、テクスチャより小さい。</param>
public readonly record struct WorldDepth(nint Texture, uint Width, uint Height);

/// <param name="Matrix">ビュー行列と射影行列の積(行ベクトル、逆 Z)。</param>
/// <param name="Size">画面の大きさ。</param>
/// <param name="Scale">線の太さの倍率(UI の倍率)。</param>
public readonly record struct WorldView(Matrix4x4 Matrix, Vector2 Size, float Scale = 1);

/// <summary><see cref="WorldFigure"/> の面と線を、深度テクスチャから求めた地面の上に描き、透明な背景のテクスチャにする。</summary>
/// <remarks>
/// 命令は遅延コンテキストに記録し、実行のときに元の状態を復元させるので、ゲームと ImGui の描画の状態を変えない。
/// ゲームのテクスチャには書き込まない。深度はビューを作って読み、ゲーム画面は写しを作って読む。
/// ゲーム画面への参照は残さない(残すと、解像度を変えるときのスワップチェーンの作り直しを妨げる)。
/// 方式(深度からの復元、バックバッファのアルファによる UI の判定)は Pictomancy を参考にした。コードは取り込んでいない。
/// </remarks>
public sealed unsafe class WorldRenderer : IDisposable
{
    /// <summary>足元から上に描く高さ(m)と、離れるごとに増やす割合。近くのキャラクターの肩や頭に描かないよう、近いほど狭くする。</summary>
    public const float UpBase = 1.0f;

    /// <summary>足元から下に描く高さ(m)。跳んでいる間も地面に残るよう、上より広くする。</summary>
    public const float DownBase = 4.0f;

    public const float HeightSlope = 0.8f;

    /// <summary>上下に描く高さの上限(m)。別の階や、谷の底に描かない。</summary>
    public const float HeightCap = 12;

    private const DXGI_FORMAT TargetFormat = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM;

    private readonly WorldMesh mesh = new();

    /// <summary>
    /// D3D11 の部品のポインタ。フィールドのアドレスを、書き込み先としてネイティブの関数に渡すので、GC が動かさない領域に置く。
    /// 普通のフィールドに置くと、呼び出し中に GC がこのオブジェクトを動かしたとき、別のメモリに書き込まれる。
    /// </summary>
    private readonly Pointers[] pointers = GC.AllocateArray<Pointers>(1, pinned: true);

    private ref ComPtr<ID3D11Device> device => ref pointers[0].Device;
    private ref ComPtr<ID3D11DeviceContext> immediate => ref pointers[0].Immediate;
    private ref ComPtr<ID3D11DeviceContext> context => ref pointers[0].Context;
    private ref ComPtr<ID3D11VertexShader> fillVertex => ref pointers[0].FillVertex;
    private ref ComPtr<ID3D11VertexShader> lineVertex => ref pointers[0].LineVertex;
    private ref ComPtr<ID3D11VertexShader> screenVertex => ref pointers[0].ScreenVertex;
    private ref ComPtr<ID3D11PixelShader> fillPixel => ref pointers[0].FillPixel;
    private ref ComPtr<ID3D11PixelShader> linePixel => ref pointers[0].LinePixel;
    private ref ComPtr<ID3D11PixelShader> screenPixel => ref pointers[0].ScreenPixel;
    private ref ComPtr<ID3D11InputLayout> layout => ref pointers[0].Layout;
    private ref ComPtr<ID3D11Buffer> constants => ref pointers[0].Constants;
    private ref ComPtr<ID3D11RasterizerState> backFaces => ref pointers[0].BackFaces;
    private ref ComPtr<ID3D11RasterizerState> allFaces => ref pointers[0].AllFaces;
    private ref ComPtr<ID3D11BlendState> blend => ref pointers[0].Blend;
    private ref ComPtr<ID3D11DepthStencilState> once => ref pointers[0].Once;
    private ref ComPtr<ID3D11DepthStencilState> noDepth => ref pointers[0].NoDepth;
    private ref ComPtr<ID3D11Query> drawnQuery => ref pointers[0].DrawnQuery;
    private ref ComPtr<ID3D11Query> shownQuery => ref pointers[0].ShownQuery;

    private ref ComPtr<ID3D11Buffer> instances => ref pointers[0].Instances;
    private uint instanceCapacity;
    private WorldFigure? uploaded;

    private ref ComPtr<ID3D11RenderTargetView> drawnTarget => ref pointers[0].DrawnTarget;
    private ref ComPtr<ID3D11ShaderResourceView> drawnView => ref pointers[0].DrawnView;
    private ref ComPtr<ID3D11RenderTargetView> resultTarget => ref pointers[0].ResultTarget;
    private ref ComPtr<ID3D11ShaderResourceView> resultView => ref pointers[0].ResultView;
    private ref ComPtr<ID3D11DepthStencilView> stencil => ref pointers[0].Stencil;
    private (uint Width, uint Height) targetSize;

    private ref ComPtr<ID3D11ShaderResourceView> depthView => ref pointers[0].DepthView;
    private nint depthTexture;
    private (uint Width, uint Height) depthSize;

    private ref ComPtr<ID3D11Texture2D> gameCopy => ref pointers[0].GameCopy;
    private ref ComPtr<ID3D11ShaderResourceView> gameView => ref pointers[0].GameView;
    private (uint Width, uint Height, DXGI_FORMAT Format) gameKey;

    private bool isQueryPending;

    /// <param name="deviceHandle">ID3D11Device を持つ COM オブジェクト。参照を1つ増やし、<see cref="Dispose"/> で戻す。</param>
    public WorldRenderer(nint deviceHandle)
    {
        try
        {
            if (deviceHandle == 0)
            {
                throw new WorldRenderException(WorldRenderFailure.Device, "デバイスがありません。");
            }

            Check(((IUnknown*)deviceHandle)->QueryInterface(__uuidof<ID3D11Device>(), (void**)device.ReleaseAndGetAddressOf()), WorldRenderFailure.Device, "ID3D11Device");
            if (device.Get()->GetFeatureLevel() < D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0)
            {
                throw new WorldRenderException(WorldRenderFailure.Device, $"機能レベルが足りません: {device.Get()->GetFeatureLevel()}");
            }

            device.Get()->GetImmediateContext(immediate.ReleaseAndGetAddressOf());
            Check(device.Get()->CreateDeferredContext(0, context.ReleaseAndGetAddressOf()), WorldRenderFailure.Device, "CreateDeferredContext");
            CreateShaders();
            CreateStates();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public WorldVisibility Visibility { get; private set; }

    /// <summary>描いて、結果のテクスチャ(ID3D11ShaderResourceView)を返す。次に <see cref="Render"/> か <see cref="Dispose"/> を呼ぶまで有効。</summary>
    /// <param name="gameImage">UI まで描き終わったゲーム画面(ID3D11Texture2D)。アルファに UI の濃さが入っている前提。</param>
    /// <returns>描けなければ 0(行列が使えないなど、次のフレームで直りうる場合)。</returns>
    /// <exception cref="WorldRenderException">続けられない。</exception>
    public nint Render(WorldFigure figure, WorldPose pose, in WorldView view, in WorldDepth depth, nint gameImage)
    {
        ObjectDisposedException.ThrowIf(context.Get() == null, this);
        if (!TryGetConstants(pose, view, depth, out var values))
        {
            return 0;
        }

        ReadQueries();
        UpdateDepthView(depth);
        UpdateGameCopy((ID3D11Texture2D*)gameImage);
        UpdateTargets((uint)view.Size.X, (uint)view.Size.Y);
        Upload(figure);

        var c = context.Get();
        try
        {
            Record(c, values, (ID3D11Resource*)gameImage);
        }
        finally
        {
            // 途中で失敗しても、記録を捨てて参照を残さない。
            using ComPtr<ID3D11CommandList> commands = default;
            var finished = c->FinishCommandList(BOOL.FALSE, commands.ReleaseAndGetAddressOf());
            if (finished.SUCCEEDED)
            {
                immediate.Get()->ExecuteCommandList(commands.Get(), BOOL.TRUE);
            }
            else
            {
                c->ClearState();
            }

            Check(finished, WorldRenderFailure.Device, "FinishCommandList");
        }

        Check(device.Get()->GetDeviceRemovedReason(), WorldRenderFailure.Device, "GetDeviceRemovedReason");
        return (nint)resultView.Get();
    }

    public void Dispose()
    {
        uploaded = null;
        depthTexture = 0;
        gameView.Dispose();
        gameCopy.Dispose();
        depthView.Dispose();
        stencil.Dispose();
        resultView.Dispose();
        resultTarget.Dispose();
        drawnView.Dispose();
        drawnTarget.Dispose();
        instances.Dispose();
        shownQuery.Dispose();
        drawnQuery.Dispose();
        noDepth.Dispose();
        once.Dispose();
        blend.Dispose();
        allFaces.Dispose();
        backFaces.Dispose();
        constants.Dispose();
        layout.Dispose();
        screenPixel.Dispose();
        linePixel.Dispose();
        fillPixel.Dispose();
        screenVertex.Dispose();
        lineVertex.Dispose();
        fillVertex.Dispose();
        context.Dispose();
        immediate.Dispose();
        device.Dispose();
    }

    private static void Check(HRESULT result, WorldRenderFailure reason, string what)
    {
        if (result.FAILED)
        {
            throw new WorldRenderException(reason, $"{what}: 0x{(uint)result.Value:X8}");
        }
    }

    private static bool TryGetConstants(WorldPose pose, in WorldView view, in WorldDepth depth, out Constants values)
    {
        values = default;
        if (!pose.IsValid || !(view.Size.X >= 1) || !(view.Size.Y >= 1) || !(view.Size.X <= 16384) || !(view.Size.Y <= 16384) || depth.Width == 0 || depth.Height == 0)
        {
            return false;
        }

        // 自分の位置を原点にする。平行移動の行だけが変わる。大きな数の引き算なので、倍精度で求める。
        var m = view.Matrix;
        Span<double> a = stackalloc double[16];
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                a[(row * 4) + column] = m[row, column];
            }
        }

        for (var column = 0; column < 4; column++)
        {
            a[12 + column] += (pose.Position.X * a[column]) + (pose.Position.Y * a[4 + column]) + (pose.Position.Z * a[8 + column]);
        }

        Span<double> inverse = stackalloc double[16];
        if (!TryInvert(a, inverse))
        {
            return false;
        }

        // カメラの位置は、x・y・w がすべて 0 になる点。
        if (!(Math.Abs(inverse[11]) > 1e-12))
        {
            return false;
        }

        Vector3 eye = new((float)(inverse[8] / inverse[11]), (float)(inverse[9] / inverse[11]), (float)(inverse[10] / inverse[11]));
        var size = view.Size;
        Vector3 center = Ray(inverse, default, eye), next = Ray(inverse, new(2 / size.X, 0), eye), below = Ray(inverse, new(0, 2 / size.Y), eye);

        // 図形の軸の向きは、変換を持つ WorldPose に尋ねる。
        var origin = pose with { Position = default };
        Vector3 right = origin.ToWorld(new GroundPoint(1, 0)), front = origin.ToWorld(new GroundPoint(0, 1));
        values = new()
        {
            ViewProjection = ToMatrix(a), Inverse = ToMatrix(inverse), Eye = eye, LineScale = view.Scale,
            TargetSize = new(MathF.Floor(size.X), MathF.Floor(size.Y)), DepthSize = new(depth.Width, depth.Height),
            Right = new(right.X, right.Z), Front = new(front.X, front.Z), UpBase = UpBase, DownBase = DownBase, Slope = HeightSlope, HeightCap = HeightCap,
            PixelAngle = MathF.Max(Vector3.Distance(center, next), Vector3.Distance(center, below)),
        };
        return float.IsFinite(eye.LengthSquared()) && float.IsFinite(values.PixelAngle) && values.PixelAngle > 0;
    }

    private static Vector3 Ray(ReadOnlySpan<double> inverse, Vector2 ndc, Vector3 eye)
    {
        const double Depth = 0.01;
        Span<double> h = stackalloc double[4];
        for (var i = 0; i < 4; i++)
        {
            h[i] = (ndc.X * inverse[i]) + (ndc.Y * inverse[4 + i]) + (Depth * inverse[8 + i]) + inverse[12 + i];
        }

        return Vector3.Normalize(new Vector3((float)(h[0] / h[3]), (float)(h[1] / h[3]), (float)(h[2] / h[3])) - eye);
    }

    private static Matrix4x4 ToMatrix(ReadOnlySpan<double> m)
    {
        Matrix4x4 result = default;
        for (var i = 0; i < 16; i++)
        {
            result[i / 4, i % 4] = (float)m[i];
        }

        return result;
    }

    private static bool TryInvert(ReadOnlySpan<double> source, Span<double> inverse)
    {
        Span<double> a = stackalloc double[16];
        source.CopyTo(a);
        inverse.Clear();
        for (var i = 0; i < 4; i++)
        {
            inverse[i * 5] = 1;
        }

        for (var column = 0; column < 4; column++)
        {
            var pivot = column;
            for (var row = column + 1; row < 4; row++)
            {
                if (Math.Abs(a[(row * 4) + column]) > Math.Abs(a[(pivot * 4) + column]))
                {
                    pivot = row;
                }
            }

            var value = a[(pivot * 4) + column];
            if (!double.IsFinite(value) || Math.Abs(value) < 1e-12)
            {
                return false;
            }

            for (var k = 0; k < 4; k++)
            {
                (a[(column * 4) + k], a[(pivot * 4) + k]) = (a[(pivot * 4) + k], a[(column * 4) + k]);
                (inverse[(column * 4) + k], inverse[(pivot * 4) + k]) = (inverse[(pivot * 4) + k], inverse[(column * 4) + k]);
            }

            for (var k = 0; k < 4; k++)
            {
                a[(column * 4) + k] /= value;
                inverse[(column * 4) + k] /= value;
            }

            for (var row = 0; row < 4; row++)
            {
                var factor = a[(row * 4) + column];
                if (row == column || factor == 0)
                {
                    continue;
                }

                for (var k = 0; k < 4; k++)
                {
                    a[(row * 4) + k] -= factor * a[(column * 4) + k];
                    inverse[(row * 4) + k] -= factor * inverse[(column * 4) + k];
                }
            }
        }

        foreach (var value in inverse)
        {
            if (!double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }

    private void Record(ID3D11DeviceContext* c, Constants values, ID3D11Resource* gameImage)
    {
        c->UpdateSubresource((ID3D11Resource*)constants.Get(), 0, null, &values, 0, 0);
        c->CopyResource((ID3D11Resource*)gameCopy.Get(), gameImage);

        var clear = stackalloc float[4];
        c->ClearRenderTargetView(drawnTarget.Get(), clear);
        c->ClearRenderTargetView(resultTarget.Get(), clear);
        c->ClearDepthStencilView(stencil.Get(), (uint)(D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH | D3D11_CLEAR_FLAG.D3D11_CLEAR_STENCIL), 0, 0);

        D3D11_VIEWPORT viewport = new() { Width = values.TargetSize.X, Height = values.TargetSize.Y, MaxDepth = 1 };
        c->RSSetViewports(1, &viewport);
        c->RSSetState(backFaces.Get());
        c->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        var buffer = constants.Get();
        c->VSSetConstantBuffers(0, 1, &buffer);
        c->PSSetConstantBuffers(0, 1, &buffer);

        var query = !isQueryPending;
        if (query)
        {
            c->Begin((ID3D11Asynchronous*)drawnQuery.Get());
        }

        if (mesh.Instances.Length > 0)
        {
            var vertices = instances.Get();
            uint stride = (uint)sizeof(WorldInstance), offset = 0;
            c->IASetInputLayout(layout.Get());
            c->IASetVertexBuffers(0, 1, &vertices, &stride, &offset);
            var target = drawnTarget.Get();
            var source = depthView.Get();
            c->OMSetRenderTargets(1, &target, stencil.Get());
            c->OMSetBlendState(blend.Get(), null, uint.MaxValue);
            c->PSSetShaderResources(0, 1, &source);

            c->VSSetShader(fillVertex.Get(), null, 0);
            c->PSSetShader(fillPixel.Get(), null, 0);
            var start = 0;
            for (var i = 0; i < mesh.FillEnds.Count; i++)
            {
                // まとまりごとに番号を変え、同じ番号の付いたピクセルは塗らない。
                c->OMSetDepthStencilState(once.Get(), (uint)(i % 255) + 1);
                c->DrawInstanced(24, (uint)(mesh.FillEnds[i] - start), 0, (uint)start);
                start = mesh.FillEnds[i];
            }

            c->VSSetShader(lineVertex.Get(), null, 0);
            c->PSSetShader(linePixel.Get(), null, 0);
            c->OMSetDepthStencilState(noDepth.Get(), 0);
            if (mesh.Instances.Length > start)
            {
                c->DrawInstanced(36, (uint)(mesh.Instances.Length - start), 0, (uint)start);
            }
        }

        if (query)
        {
            c->End((ID3D11Asynchronous*)drawnQuery.Get());
            c->Begin((ID3D11Asynchronous*)shownQuery.Get());
        }

        var result = resultTarget.Get();
        var sources = stackalloc ID3D11ShaderResourceView*[2];
        c->PSSetShaderResources(0, 2, sources);
        c->OMSetRenderTargets(1, &result, null);
        c->OMSetBlendState(null, null, uint.MaxValue);
        c->OMSetDepthStencilState(noDepth.Get(), 0);
        c->RSSetState(allFaces.Get());
        c->IASetInputLayout(null);
        sources[0] = drawnView.Get();
        sources[1] = gameView.Get();
        c->PSSetShaderResources(0, 2, sources);
        c->VSSetShader(screenVertex.Get(), null, 0);
        c->PSSetShader(screenPixel.Get(), null, 0);
        c->Draw(3, 0);
        if (query)
        {
            c->End((ID3D11Asynchronous*)shownQuery.Get());
            isQueryPending = true;
        }
    }

    /// <summary>結果が出ていれば読む。待たない。</summary>
    private void ReadQueries()
    {
        if (!isQueryPending)
        {
            return;
        }

        ulong drawn, shown;
        var flags = (uint)D3D11_ASYNC_GETDATA_FLAG.D3D11_ASYNC_GETDATA_DONOTFLUSH;
        if (immediate.Get()->GetData((ID3D11Asynchronous*)shownQuery.Get(), &shown, sizeof(ulong), flags) == S.S_OK
            && immediate.Get()->GetData((ID3D11Asynchronous*)drawnQuery.Get(), &drawn, sizeof(ulong), flags) == S.S_OK)
        {
            Visibility = drawn == 0 ? WorldVisibility.NoSurface : shown == 0 ? WorldVisibility.Masked : WorldVisibility.Visible;
            isQueryPending = false;
        }
    }

    private void Upload(WorldFigure figure)
    {
        if (ReferenceEquals(figure, uploaded))
        {
            return;
        }

        uploaded = null;
        mesh.Build(figure);
        var count = (uint)mesh.Instances.Length;
        if (count > instanceCapacity || instances.Get() == null)
        {
            instanceCapacity = Math.Max(count, 512);
            D3D11_BUFFER_DESC description = new()
            {
                ByteWidth = instanceCapacity * (uint)sizeof(WorldInstance), Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER,
            };
            Check(device.Get()->CreateBuffer(&description, null, instances.ReleaseAndGetAddressOf()), WorldRenderFailure.Resource, "インスタンスのバッファ");
        }

        if (count > 0)
        {
            fixed (WorldInstance* data = mesh.Instances)
            {
                D3D11_BOX box = new() { right = count * (uint)sizeof(WorldInstance), bottom = 1, back = 1 };
                context.Get()->UpdateSubresource((ID3D11Resource*)instances.Get(), 0, &box, data, 0, 0);
            }
        }

        uploaded = figure;
    }

    /// <summary>深度テクスチャが作り直されたら、ビューも作り直す。ビューが古い方を保持するので、同じアドレスが使い回されることはない。</summary>
    private void UpdateDepthView(in WorldDepth depth)
    {
        if (depth.Texture == 0)
        {
            throw new WorldRenderException(WorldRenderFailure.Depth, "深度テクスチャがありません。");
        }

        var texture = (ID3D11Texture2D*)depth.Texture;
        if (depth.Texture != depthTexture || depthView.Get() == null)
        {
            depthTexture = 0;
            depthView.Reset();
            D3D11_TEXTURE2D_DESC d;
            texture->GetDesc(&d);
            var format = d.Format switch
            {
                DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS => DXGI_FORMAT.DXGI_FORMAT_R24_UNORM_X8_TYPELESS,
                DXGI_FORMAT.DXGI_FORMAT_R32G8X24_TYPELESS => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT_X8X24_TYPELESS,
                DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
                _ => DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
            };
            if (format == DXGI_FORMAT.DXGI_FORMAT_UNKNOWN || d.SampleDesc.Count != 1 || d.ArraySize != 1 || (d.BindFlags & (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE) == 0)
            {
                throw new WorldRenderException(WorldRenderFailure.Depth, $"深度テクスチャの形式に対応していません: {d.Format}, サンプル {d.SampleDesc.Count}, 配列 {d.ArraySize}, 用途 0x{d.BindFlags:X}");
            }

            D3D11_SHADER_RESOURCE_VIEW_DESC description = new() { Format = format, ViewDimension = D3D_SRV_DIMENSION.D3D11_SRV_DIMENSION_TEXTURE2D };
            description.Texture2D.MipLevels = 1;
            Check(device.Get()->CreateShaderResourceView((ID3D11Resource*)texture, &description, depthView.ReleaseAndGetAddressOf()), WorldRenderFailure.Depth, "深度テクスチャのビュー");
            depthTexture = depth.Texture;
            depthSize = (d.Width, d.Height);
        }

        if (depth.Width > depthSize.Width || depth.Height > depthSize.Height)
        {
            throw new WorldRenderException(WorldRenderFailure.Depth, $"深度テクスチャの大きさが合いません: {depth.Width}x{depth.Height} / {depthSize.Width}x{depthSize.Height}");
        }
    }

    private void UpdateGameCopy(ID3D11Texture2D* source)
    {
        if (source == null)
        {
            throw new WorldRenderException(WorldRenderFailure.GameImage, "ゲーム画面のテクスチャがありません。");
        }

        D3D11_TEXTURE2D_DESC d;
        source->GetDesc(&d);
        var key = (d.Width, d.Height, d.Format);
        if (key == gameKey && gameView.Get() != null)
        {
            return;
        }

        gameKey = default;
        gameView.Reset();
        var view = d.Format switch
        {
            DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM or DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM or DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UNORM => DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UNORM,
            DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT,
            _ => DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
        };
        if (view == DXGI_FORMAT.DXGI_FORMAT_UNKNOWN || d.SampleDesc.Count != 1)
        {
            throw new WorldRenderException(WorldRenderFailure.GameImage, $"ゲーム画面の形式に対応していません: {d.Format}, サンプル {d.SampleDesc.Count}");
        }

        D3D11_TEXTURE2D_DESC copy = new()
        {
            Width = d.Width, Height = d.Height, MipLevels = d.MipLevels, ArraySize = d.ArraySize, Format = view, SampleDesc = d.SampleDesc,
            Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE,
        };
        Check(device.Get()->CreateTexture2D(&copy, null, gameCopy.ReleaseAndGetAddressOf()), WorldRenderFailure.Resource, "ゲーム画面の写し");
        Check(device.Get()->CreateShaderResourceView((ID3D11Resource*)gameCopy.Get(), null, gameView.ReleaseAndGetAddressOf()), WorldRenderFailure.Resource, "ゲーム画面の写しのビュー");
        gameKey = key;
    }

    private void UpdateTargets(uint width, uint height)
    {
        if (targetSize == (width, height) && stencil.Get() != null)
        {
            return;
        }

        targetSize = default;
        stencil.Reset();
        CreateTarget(ref drawnTarget, ref drawnView);
        CreateTarget(ref resultTarget, ref resultView);

        using ComPtr<ID3D11Texture2D> texture = default;
        var description = Description(DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT, D3D11_BIND_FLAG.D3D11_BIND_DEPTH_STENCIL);
        Check(device.Get()->CreateTexture2D(&description, null, texture.GetAddressOf()), WorldRenderFailure.Resource, "ステンシル");
        Check(device.Get()->CreateDepthStencilView((ID3D11Resource*)texture.Get(), null, stencil.ReleaseAndGetAddressOf()), WorldRenderFailure.Resource, "ステンシルのビュー");
        targetSize = (width, height);

        D3D11_TEXTURE2D_DESC Description(DXGI_FORMAT format, D3D11_BIND_FLAG bind) => new()
        {
            Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = format, SampleDesc = new(1, 0), Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT, BindFlags = (uint)bind,
        };

        void CreateTarget(ref ComPtr<ID3D11RenderTargetView> target, ref ComPtr<ID3D11ShaderResourceView> view)
        {
            using ComPtr<ID3D11Texture2D> color = default;
            var d = Description(TargetFormat, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
            Check(device.Get()->CreateTexture2D(&d, null, color.GetAddressOf()), WorldRenderFailure.Resource, "描画先");
            Check(device.Get()->CreateRenderTargetView((ID3D11Resource*)color.Get(), null, target.ReleaseAndGetAddressOf()), WorldRenderFailure.Resource, "描画先のビュー");
            Check(device.Get()->CreateShaderResourceView((ID3D11Resource*)color.Get(), null, view.ReleaseAndGetAddressOf()), WorldRenderFailure.Resource, "描画先のビュー");
        }
    }

    private void CreateShaders()
    {
        using var stream = typeof(WorldRenderer).Assembly.GetManifestResourceStream("ActionLens.Graphics.WorldSurface.hlsl")
            ?? throw new WorldRenderException(WorldRenderFailure.Shader, "シェーダーがありません。");
        using MemoryStream memory = new();
        stream.CopyTo(memory);
        var source = memory.ToArray();

        using ComPtr<ID3DBlob> fillVS = default, lineVS = default, screenVS = default, fillPS = default, linePS = default, screenPS = default;
        fillVS.Attach(Compile(source, "FillVS", "vs_5_0"));
        lineVS.Attach(Compile(source, "LineVS", "vs_5_0"));
        screenVS.Attach(Compile(source, "ScreenVS", "vs_5_0"));
        fillPS.Attach(Compile(source, "FillPS", "ps_5_0"));
        linePS.Attach(Compile(source, "LinePS", "ps_5_0"));
        screenPS.Attach(Compile(source, "ScreenPS", "ps_5_0"));

        var d = device.Get();
        Check(d->CreateVertexShader(fillVS.Get()->GetBufferPointer(), fillVS.Get()->GetBufferSize(), null, fillVertex.GetAddressOf()), WorldRenderFailure.Shader, "FillVS");
        Check(d->CreateVertexShader(lineVS.Get()->GetBufferPointer(), lineVS.Get()->GetBufferSize(), null, lineVertex.GetAddressOf()), WorldRenderFailure.Shader, "LineVS");
        Check(d->CreateVertexShader(screenVS.Get()->GetBufferPointer(), screenVS.Get()->GetBufferSize(), null, screenVertex.GetAddressOf()), WorldRenderFailure.Shader, "ScreenVS");
        Check(d->CreatePixelShader(fillPS.Get()->GetBufferPointer(), fillPS.Get()->GetBufferSize(), null, fillPixel.GetAddressOf()), WorldRenderFailure.Shader, "FillPS");
        Check(d->CreatePixelShader(linePS.Get()->GetBufferPointer(), linePS.Get()->GetBufferSize(), null, linePixel.GetAddressOf()), WorldRenderFailure.Shader, "LinePS");
        Check(d->CreatePixelShader(screenPS.Get()->GetBufferPointer(), screenPS.Get()->GetBufferSize(), null, screenPixel.GetAddressOf()), WorldRenderFailure.Shader, "ScreenPS");

        fixed (byte* a = "A\0"u8, b = "B\0"u8, c = "C\0"u8, color = "COLOR\0"u8, width = "WIDTH\0"u8)
        {
            var elements = stackalloc D3D11_INPUT_ELEMENT_DESC[5];
            elements[0] = Element(a, DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT, 0);
            elements[1] = Element(b, DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT, 8);
            elements[2] = Element(c, DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT, 16);
            elements[3] = Element(color, DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT, 24);
            elements[4] = Element(width, DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT, 40);
            Check(d->CreateInputLayout(elements, 5, fillVS.Get()->GetBufferPointer(), fillVS.Get()->GetBufferSize(), layout.GetAddressOf()), WorldRenderFailure.Shader, "入力の配置");
        }

        static D3D11_INPUT_ELEMENT_DESC Element(byte* name, DXGI_FORMAT format, uint offset) => new()
        {
            SemanticName = (sbyte*)name, Format = format, AlignedByteOffset = offset, InputSlotClass = D3D11_INPUT_CLASSIFICATION.D3D11_INPUT_PER_INSTANCE_DATA, InstanceDataStepRate = 1,
        };
    }

    private static ID3DBlob* Compile(byte[] source, string entry, string profile)
    {
        ID3DBlob* code = null;
        using ComPtr<ID3DBlob> errors = default;
        fixed (byte* text = source, name = Encoding.ASCII.GetBytes(entry + '\0'), target = Encoding.ASCII.GetBytes(profile + '\0'))
        {
            var result = DirectX.D3DCompile(text, (nuint)source.Length, null, null, null, (sbyte*)name, (sbyte*)target, D3DCOMPILE.D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, errors.GetAddressOf());
            if (result.FAILED)
            {
                var message = errors.Get() == null ? "" : Marshal.PtrToStringUTF8((nint)errors.Get()->GetBufferPointer());
                throw new WorldRenderException(WorldRenderFailure.Shader, $"{entry}: 0x{(uint)result.Value:X8} {message}");
            }
        }

        return code;
    }

    private void CreateStates()
    {
        var d = device.Get();
        D3D11_BUFFER_DESC buffer = new() { ByteWidth = (uint)sizeof(Constants), Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER };
        Check(d->CreateBuffer(&buffer, null, constants.GetAddressOf()), WorldRenderFailure.Resource, "定数バッファ");

        // 深度で切らないので、奥行きの範囲を外れた柱も描かれる。カメラの後ろは、GPU が w で切る。
        D3D11_RASTERIZER_DESC raster = new() { FillMode = D3D11_FILL_MODE.D3D11_FILL_SOLID, CullMode = D3D11_CULL_MODE.D3D11_CULL_FRONT };
        Check(d->CreateRasterizerState(&raster, backFaces.GetAddressOf()), WorldRenderFailure.Resource, "ラスタライザ");
        raster.CullMode = D3D11_CULL_MODE.D3D11_CULL_NONE;
        Check(d->CreateRasterizerState(&raster, allFaces.GetAddressOf()), WorldRenderFailure.Resource, "ラスタライザ");

        D3D11_BLEND_DESC blending = default;
        blending.RenderTarget[0] = new()
        {
            BlendEnable = BOOL.TRUE,
            SrcBlend = D3D11_BLEND.D3D11_BLEND_ONE, DestBlend = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA, BlendOp = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            SrcBlendAlpha = D3D11_BLEND.D3D11_BLEND_ONE, DestBlendAlpha = D3D11_BLEND.D3D11_BLEND_INV_SRC_ALPHA, BlendOpAlpha = D3D11_BLEND_OP.D3D11_BLEND_OP_ADD,
            RenderTargetWriteMask = (byte)D3D11_COLOR_WRITE_ENABLE.D3D11_COLOR_WRITE_ENABLE_ALL,
        };
        Check(d->CreateBlendState(&blending, blend.GetAddressOf()), WorldRenderFailure.Resource, "合成");

        D3D11_DEPTH_STENCILOP_DESC mark = new()
        {
            StencilFailOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP, StencilDepthFailOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_KEEP,
            StencilPassOp = D3D11_STENCIL_OP.D3D11_STENCIL_OP_REPLACE, StencilFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_NOT_EQUAL,
        };
        D3D11_DEPTH_STENCIL_DESC state = new()
        {
            DepthFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_ALWAYS, StencilEnable = BOOL.TRUE, StencilReadMask = 0xFF, StencilWriteMask = 0xFF, FrontFace = mark, BackFace = mark,
        };
        Check(d->CreateDepthStencilState(&state, once.GetAddressOf()), WorldRenderFailure.Resource, "ステンシルの状態");
        state.StencilEnable = BOOL.FALSE;
        Check(d->CreateDepthStencilState(&state, noDepth.GetAddressOf()), WorldRenderFailure.Resource, "深度の状態");

        D3D11_QUERY_DESC query = new() { Query = D3D11_QUERY.D3D11_QUERY_OCCLUSION };
        Check(d->CreateQuery(&query, drawnQuery.GetAddressOf()), WorldRenderFailure.Resource, "クエリ");
        Check(d->CreateQuery(&query, shownQuery.GetAddressOf()), WorldRenderFailure.Resource, "クエリ");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Constants
    {
        public Matrix4x4 ViewProjection;
        public Matrix4x4 Inverse;
        public Vector3 Eye;
        public float LineScale;
        public Vector2 TargetSize;
        public Vector2 DepthSize;
        public Vector2 Right;
        public Vector2 Front;
        public float UpBase;
        public float DownBase;
        public float Slope;
        public float PixelAngle;
        public float HeightCap;
        private readonly Vector3 padding;
    }

    /// <summary><see cref="pointers"/> の中身。</summary>
    private struct Pointers
    {
        public ComPtr<ID3D11Device> Device;
        public ComPtr<ID3D11DeviceContext> Immediate;
        public ComPtr<ID3D11DeviceContext> Context;
        public ComPtr<ID3D11VertexShader> FillVertex;
        public ComPtr<ID3D11VertexShader> LineVertex;
        public ComPtr<ID3D11VertexShader> ScreenVertex;
        public ComPtr<ID3D11PixelShader> FillPixel;
        public ComPtr<ID3D11PixelShader> LinePixel;
        public ComPtr<ID3D11PixelShader> ScreenPixel;
        public ComPtr<ID3D11InputLayout> Layout;
        public ComPtr<ID3D11Buffer> Constants;
        public ComPtr<ID3D11RasterizerState> BackFaces;
        public ComPtr<ID3D11RasterizerState> AllFaces;
        public ComPtr<ID3D11BlendState> Blend;
        public ComPtr<ID3D11DepthStencilState> Once;
        public ComPtr<ID3D11DepthStencilState> NoDepth;
        public ComPtr<ID3D11Query> DrawnQuery;
        public ComPtr<ID3D11Query> ShownQuery;
        public ComPtr<ID3D11Buffer> Instances;
        public ComPtr<ID3D11RenderTargetView> DrawnTarget;
        public ComPtr<ID3D11ShaderResourceView> DrawnView;
        public ComPtr<ID3D11RenderTargetView> ResultTarget;
        public ComPtr<ID3D11ShaderResourceView> ResultView;
        public ComPtr<ID3D11DepthStencilView> Stencil;
        public ComPtr<ID3D11ShaderResourceView> DepthView;
        public ComPtr<ID3D11Texture2D> GameCopy;
        public ComPtr<ID3D11ShaderResourceView> GameView;
    }
}
