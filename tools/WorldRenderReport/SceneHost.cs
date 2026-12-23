// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using ActionLens.Graphics;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.DirectX.DirectX;
using static TerraFX.Interop.Windows.Windows;

namespace WorldRenderReport;

/// <summary>RGBA 8ビットの画像。</summary>
public sealed record SceneImage(int Width, int Height, byte[] Pixels)
{
    public Vector4 this[int x, int y]
    {
        get
        {
            var i = ((y * Width) + x) * 4;
            return new Vector4(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]) / 255;
        }
    }
}

/// <summary>ゲームの代わりに、深度テクスチャとゲーム画面を用意する。</summary>
public sealed unsafe class SceneHost : IDisposable
{
    private const string Shader = """
        cbuffer C : register(b0) { row_major float4x4 m; };
        struct V { float4 p : SV_POSITION; float3 c : COLOR; };
        V vs(float3 p : POSITION, float3 c : COLOR) { V o; o.p = mul(float4(p, 1), m); o.c = c; return o; }
        float4 ps(V v) : SV_Target { return float4(v.c, 0); }
        """;

    /// <summary>
    /// D3D11 の部品のポインタ。フィールドのアドレスを、書き込み先としてネイティブの関数に渡すので、GC が動かさない領域に置く。
    /// 普通のフィールドに置くと、呼び出し中に GC がこのオブジェクトを動かしたとき、別のメモリに書き込まれる。
    /// </summary>
    private readonly Pointers[] pointers = GC.AllocateArray<Pointers>(1, pinned: true);

    private ref ComPtr<ID3D11Device> device => ref pointers[0].Device;
    private ref ComPtr<ID3D11DeviceContext> context => ref pointers[0].Context;
    private ref ComPtr<ID3D11VertexShader> vertex => ref pointers[0].Vertex;
    private ref ComPtr<ID3D11PixelShader> pixel => ref pointers[0].Pixel;
    private ref ComPtr<ID3D11InputLayout> layout => ref pointers[0].Layout;
    private ref ComPtr<ID3D11DepthStencilState> reverse => ref pointers[0].Reverse;
    private ref ComPtr<ID3D11RasterizerState> raster => ref pointers[0].Raster;
    private ref ComPtr<ID3D11Texture2D> depth => ref pointers[0].Depth;
    private ref ComPtr<ID3D11Texture2D> image => ref pointers[0].Image;
    private D3D11_VIEWPORT depthArea;

    /// <param name="hardware">実際の GPU を使う。使わなければ、環境に左右されない WARP(ソフトウェア)。</param>
    public SceneHost(bool hardware = false)
    {
        var level = D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0;
        ThrowIfFailed(D3D11CreateDevice(
            null, hardware ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE : D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, HMODULE.NULL, 0, &level, 1, D3D11.D3D11_SDK_VERSION,
            device.GetAddressOf(), null, context.GetAddressOf()));

        using ComPtr<ID3DBlob> vs = default, ps = default;
        Compile("vs", "vs_5_0", vs.GetAddressOf());
        Compile("ps", "ps_5_0", ps.GetAddressOf());
        ThrowIfFailed(device.Get()->CreateVertexShader(vs.Get()->GetBufferPointer(), vs.Get()->GetBufferSize(), null, vertex.GetAddressOf()));
        ThrowIfFailed(device.Get()->CreatePixelShader(ps.Get()->GetBufferPointer(), ps.Get()->GetBufferSize(), null, pixel.GetAddressOf()));
        fixed (byte* position = "POSITION\0"u8, color = "COLOR\0"u8)
        {
            var elements = stackalloc D3D11_INPUT_ELEMENT_DESC[2];
            elements[0] = new() { SemanticName = (sbyte*)position, Format = DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT };
            elements[1] = new() { SemanticName = (sbyte*)color, Format = DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT, AlignedByteOffset = 12 };
            ThrowIfFailed(device.Get()->CreateInputLayout(elements, 2, vs.Get()->GetBufferPointer(), vs.Get()->GetBufferSize(), layout.GetAddressOf()));
        }

        D3D11_DEPTH_STENCIL_DESC state = new() { DepthEnable = BOOL.TRUE, DepthWriteMask = D3D11_DEPTH_WRITE_MASK.D3D11_DEPTH_WRITE_MASK_ALL, DepthFunc = D3D11_COMPARISON_FUNC.D3D11_COMPARISON_GREATER };
        ThrowIfFailed(device.Get()->CreateDepthStencilState(&state, reverse.GetAddressOf()));
        D3D11_RASTERIZER_DESC r = new() { FillMode = D3D11_FILL_MODE.D3D11_FILL_SOLID, CullMode = D3D11_CULL_MODE.D3D11_CULL_NONE, DepthClipEnable = BOOL.TRUE };
        ThrowIfFailed(device.Get()->CreateRasterizerState(&r, raster.GetAddressOf()));
    }

    public nint Device => (nint)device.Get();

    public ID3D11Device* DevicePointer => device.Get();

    public ID3D11DeviceContext* Context => context.Get();

    public nint GameImage => (nint)image.Get();

    public WorldDepth Depth { get; private set; }

    /// <summary>場面を、深度とゲーム画面に描く。</summary>
    /// <param name="renderScale">画面に対する、3D の解像度の割合。</param>
    /// <param name="slack">深度テクスチャのうち、使わずに余っている割合(動的解像度)。</param>
    /// <param name="ui">UI の矩形とアルファ。</param>
    public void Draw(
        SceneModel scene, SceneCamera camera, float renderScale = 1, float slack = 0, IReadOnlyList<(int X, int Y, int Width, int Height, float Alpha)>? ui = null,
        DXGI_FORMAT depthFormat = DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS, DXGI_FORMAT imageFormat = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM)
    {
        uint width = (uint)MathF.Round(camera.Width * renderScale), height = (uint)MathF.Round(camera.Height * renderScale);
        CreateTexture((uint)(width * (1 + slack)), (uint)(height * (1 + slack)), depthFormat, D3D11_BIND_FLAG.D3D11_BIND_DEPTH_STENCIL | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE, ref depth);
        CreateTexture((uint)camera.Width, (uint)camera.Height, imageFormat, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET, ref image);
        Depth = new((nint)depth.Get(), width, height);

        List<float> data = [];
        foreach (var t in scene.Triangles)
        {
            var light = 0.55f + (0.45f * MathF.Abs(Vector3.Dot(t.Normal, Vector3.Normalize(new(0.4f, 1, 0.3f)))));
            foreach (var p in new[] { t.A, t.B, t.C })
            {
                data.AddRange([p.X, p.Y, p.Z, t.Color.X * light, t.Color.Y * light, t.Color.Z * light]);
            }
        }

        using ComPtr<ID3D11Buffer> vertices = default, constants = default;
        fixed (float* p = CollectionsMarshal.AsSpan(data))
        {
            D3D11_BUFFER_DESC d = new() { ByteWidth = (uint)data.Count * 4, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER };
            D3D11_SUBRESOURCE_DATA s = new() { pSysMem = p };
            ThrowIfFailed(device.Get()->CreateBuffer(&d, &s, vertices.GetAddressOf()));
        }

        var matrix = camera.Matrix;
        {
            D3D11_BUFFER_DESC d = new() { ByteWidth = 64, BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_CONSTANT_BUFFER };
            D3D11_SUBRESOURCE_DATA s = new() { pSysMem = &matrix };
            ThrowIfFailed(device.Get()->CreateBuffer(&d, &s, constants.GetAddressOf()));
        }

        using ComPtr<ID3D11DepthStencilView> depthView = default;
        D3D11_DEPTH_STENCIL_VIEW_DESC view = new()
        {
            Format = depthFormat == DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS ? DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT
                : depthFormat == DXGI_FORMAT.DXGI_FORMAT_R32G8X24_TYPELESS ? DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT_S8X24_UINT : DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT,
            ViewDimension = D3D11_DSV_DIMENSION.D3D11_DSV_DIMENSION_TEXTURE2D,
        };
        ThrowIfFailed(device.Get()->CreateDepthStencilView((ID3D11Resource*)depth.Get(), &view, depthView.GetAddressOf()));
        using ComPtr<ID3D11RenderTargetView> target = default;
        ThrowIfFailed(device.Get()->CreateRenderTargetView((ID3D11Resource*)image.Get(), null, target.GetAddressOf()));

        var c = context.Get();
        var sky = stackalloc float[] { 0.45f, 0.55f, 0.7f, 0 };
        c->ClearRenderTargetView(target.Get(), sky);
        c->ClearDepthStencilView(depthView.Get(), (uint)D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH, 0, 0);
        uint stride = 24, offset = 0;
        var vb = vertices.Get();
        var cb = constants.Get();
        c->IASetInputLayout(layout.Get());
        c->IASetVertexBuffers(0, 1, &vb, &stride, &offset);
        c->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        c->VSSetShader(vertex.Get(), null, 0);
        c->VSSetConstantBuffers(0, 1, &cb);
        c->RSSetState(raster.Get());
        c->OMSetDepthStencilState(reverse.Get(), 0);

        // 深度は 3D の解像度、色は画面の解像度で描く。色には、同じ大きさの別の深度を使う。
        depthArea = new() { Width = width, Height = height, MaxDepth = 1 };
        fixed (D3D11_VIEWPORT* v = &depthArea)
        {
            c->RSSetViewports(1, v);
        }

        c->PSSetShader(null, null, 0);
        c->OMSetRenderTargets(0, null, depthView.Get());
        c->Draw((uint)scene.Triangles.Count * 3, 0);

        using ComPtr<ID3D11Texture2D> full = default;
        using ComPtr<ID3D11DepthStencilView> fullView = default;
        D3D11_TEXTURE2D_DESC fd = new()
        {
            Width = (uint)camera.Width, Height = (uint)camera.Height, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT, SampleDesc = new(1, 0),
            BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_DEPTH_STENCIL,
        };
        ThrowIfFailed(device.Get()->CreateTexture2D(&fd, null, full.GetAddressOf()));
        ThrowIfFailed(device.Get()->CreateDepthStencilView((ID3D11Resource*)full.Get(), null, fullView.GetAddressOf()));
        c->ClearDepthStencilView(fullView.Get(), (uint)D3D11_CLEAR_FLAG.D3D11_CLEAR_DEPTH, 0, 0);
        D3D11_VIEWPORT screen = new() { Width = camera.Width, Height = camera.Height, MaxDepth = 1 };
        c->RSSetViewports(1, &screen);
        c->PSSetShader(pixel.Get(), null, 0);
        var rt = target.Get();
        c->OMSetRenderTargets(1, &rt, fullView.Get());
        c->Draw((uint)scene.Triangles.Count * 3, 0);
        c->ClearState();

        // UI はアルファを書き込む、という前提の代わり。
        if (ui != null)
        {
            using ComPtr<ID3D11DeviceContext1> c1 = default;
            ThrowIfFailed(context.Get()->QueryInterface(__uuidof<ID3D11DeviceContext1>(), (void**)c1.GetAddressOf()));
            var color = stackalloc float[] { 0.12f, 0.13f, 0.18f, 0 };
            foreach (var u in ui)
            {
                color[3] = u.Alpha;
                RECT rectangle = new(u.X, u.Y, u.X + u.Width, u.Y + u.Height);
                c1.Get()->ClearView((ID3D11View*)rt, color, &rectangle, 1);
            }
        }
    }

    public SceneImage ReadGameImage() => Read((ID3D11Resource*)image.Get());

    public SceneImage ReadView(nint view)
    {
        using ComPtr<ID3D11Resource> resource = default;
        ((ID3D11ShaderResourceView*)view)->GetResource(resource.GetAddressOf());
        return Read(resource.Get());
    }

    /// <summary>GPU の処理が終わるまで待つ。</summary>
    public void Finish()
    {
        using ComPtr<ID3D11Query> query = default;
        D3D11_QUERY_DESC d = new() { Query = D3D11_QUERY.D3D11_QUERY_EVENT };
        ThrowIfFailed(device.Get()->CreateQuery(&d, query.GetAddressOf()));
        context.Get()->End((ID3D11Asynchronous*)query.Get());
        BOOL done;
        while (context.Get()->GetData((ID3D11Asynchronous*)query.Get(), &done, (uint)sizeof(BOOL), 0) != S.S_OK)
        {
            Thread.Yield();
        }
    }

    public void Dispose()
    {
        image.Dispose();
        depth.Dispose();
        raster.Dispose();
        reverse.Dispose();
        layout.Dispose();
        pixel.Dispose();
        vertex.Dispose();
        context.Dispose();
        device.Dispose();
    }

    private void CreateTexture(uint width, uint height, DXGI_FORMAT format, D3D11_BIND_FLAG bind, ref ComPtr<ID3D11Texture2D> texture)
    {
        D3D11_TEXTURE2D_DESC d;
        if (texture.Get() != null)
        {
            texture.Get()->GetDesc(&d);
            if (d.Width == width && d.Height == height && d.Format == format)
            {
                return;
            }
        }

        d = new() { Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = format, SampleDesc = new(1, 0), BindFlags = (uint)bind };
        ThrowIfFailed(device.Get()->CreateTexture2D(&d, null, texture.ReleaseAndGetAddressOf()));
    }

    private SceneImage Read(ID3D11Resource* source)
    {
        D3D11_TEXTURE2D_DESC d;
        ((ID3D11Texture2D*)source)->GetDesc(&d);
        d.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
        d.BindFlags = 0;
        d.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        using ComPtr<ID3D11Texture2D> staging = default;
        ThrowIfFailed(device.Get()->CreateTexture2D(&d, null, staging.GetAddressOf()));
        context.Get()->CopyResource((ID3D11Resource*)staging.Get(), source);
        D3D11_MAPPED_SUBRESOURCE map;
        ThrowIfFailed(context.Get()->Map((ID3D11Resource*)staging.Get(), 0, D3D11_MAP.D3D11_MAP_READ, 0, &map));
        var pixels = new byte[d.Width * d.Height * 4];
        for (var y = 0; y < d.Height; y++)
        {
            new ReadOnlySpan<byte>((byte*)map.pData + (y * map.RowPitch), (int)d.Width * 4).CopyTo(pixels.AsSpan(y * (int)d.Width * 4));
        }

        context.Get()->Unmap((ID3D11Resource*)staging.Get(), 0);
        return new((int)d.Width, (int)d.Height, pixels);
    }

    private static void Compile(string entry, string profile, ID3DBlob** blob)
    {
        var source = Encoding.UTF8.GetBytes(Shader);
        fixed (byte* s = source, e = Encoding.ASCII.GetBytes(entry + '\0'), p = Encoding.ASCII.GetBytes(profile + '\0'))
        {
            ThrowIfFailed(D3DCompile(s, (nuint)source.Length, null, null, null, (sbyte*)e, (sbyte*)p, 0, 0, blob, null));
        }
    }

    private static void ThrowIfFailed(HRESULT result) => Marshal.ThrowExceptionForHR(result);

    /// <summary><see cref="pointers"/> の中身。</summary>
    private struct Pointers
    {
        public ComPtr<ID3D11Device> Device;
        public ComPtr<ID3D11DeviceContext> Context;
        public ComPtr<ID3D11VertexShader> Vertex;
        public ComPtr<ID3D11PixelShader> Pixel;
        public ComPtr<ID3D11InputLayout> Layout;
        public ComPtr<ID3D11DepthStencilState> Reverse;
        public ComPtr<ID3D11RasterizerState> Raster;
        public ComPtr<ID3D11Texture2D> Depth;
        public ComPtr<ID3D11Texture2D> Image;
    }
}
