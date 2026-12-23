// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Numerics;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using WorldRenderReport;
using Xunit.Abstractions;
using static TerraFX.Interop.Windows.Windows;

namespace ActionLens.Graphics.Tests;

/// <summary>D3D11 の描画を、ゲームの外のデバイス(WARP)で確かめる。ゲーム内の深度や UI のアルファが前提どおりかは、ここでは分からない。</summary>
public sealed unsafe class WorldRendererTests(ITestOutputHelper output) : IDisposable
{
    private const int Width = 640, Height = 360;
    private const uint Holy = 139, Pneuma = 24318, Ring = 11420, DoomSpike = 86, Bioblaster = 16499;

    private static readonly SampleActions Actions = new(DataFolder());

    private readonly SceneHost host = new();

    public void Dispose() => host.Dispose();

    private static string DataFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "ActionLens.slnx")))
            {
                return Path.Combine(folder.FullName, "docs", "data");
            }
        }

        throw new DirectoryNotFoundException();
    }

    private SceneImage Render(WorldRenderer renderer, WorldFigure figure, SceneCamera camera, float scale = 1, WorldPose? pose = null) =>
        host.ReadView(renderer.Render(figure, pose ?? SceneModel.Pose, View(camera, scale), host.Depth, host.GameImage));

    private static WorldView View(SceneCamera camera, float scale = 1) => new(camera.Matrix, new(camera.Width, camera.Height), scale);

    /// <summary>面だけの図形。線に邪魔されずに塗った場所を調べる。</summary>
    private static WorldFigure FillsOnly(WorldFigure f) => f with { Lines = [], Dashes = [] };

    /// <summary>凸多角形の辺からの距離(m)。中なら正。</summary>
    private static float Inside(GroundPoint[] points, GroundPoint p)
    {
        var area = 0f;
        for (var i = 0; i < points.Length; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Length]);
            area += (a.X * b.Y) - (a.Y * b.X);
        }

        var least = float.MaxValue;
        for (var i = 0; i < points.Length; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Length]);
            if (a.DistanceTo(b) > 1e-5f)
            {
                least = MathF.Min(least, MathF.Sign(area) * (((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X))) / a.DistanceTo(b));
            }
        }

        return least;
    }

    private static void AssertNear(float expected, float actual, float tolerance, string where) =>
        Assert.True(MathF.Abs(expected - actual) <= tolerance, $"{where}: {expected} / {actual}");

    public static TheoryData<SceneKind, float, float> Scenes()
    {
        TheoryData<SceneKind, float, float> data = [];
        foreach (var kind in Enum.GetValues<SceneKind>())
        {
            data.Add(kind, 1, 0);
        }

        // 3D の解像度が画面より低い、または高い場合と、テクスチャに余りがある場合。
        data.Add(SceneKind.Slope, 0.5f, 0);
        data.Add(SceneKind.Wall, 0.67f, 0.4f);
        data.Add(SceneKind.Character, 1.5f, 0.25f);
        return data;
    }

    /// <summary>塗った場所を、CPU で別に求めた「見えている面の位置」と比べる。</summary>
    [Theory]
    [MemberData(nameof(Scenes))]
    public void 塗る場所が見えている地面の位置と一致する(SceneKind kind, float renderScale, float slack)
    {
        var scene = SceneModel.Create(kind);
        using WorldRenderer renderer = new(host.Device);
        int painted = 0, empty = 0;
        List<string> wrong = [];
        foreach (var id in new[] { Holy, Pneuma, Ring })
        {
            var figure = FillsOnly(Actions.Figure(id));
            foreach (var (yaw, distance, up) in new[] { (0f, 14f, 9f), (2f, 9f, 5f), (4f, 20f, 16f), (1f, 3f, 2.2f) })
            {
                var camera = SceneCamera.Behind(Width, Height, distance, up, yaw);
                host.Draw(scene, camera, renderScale, slack);
                var image = Render(renderer, figure, camera);
                (Vector3 Point, Vector3 Normal)? At(float x, float y) => scene.Cast(camera.Eye, camera.Ray(x, y));
                for (var y = 5; y < Height - 5; y += 9)
                {
                    for (var x = 5; x < Width - 5; x += 9)
                    {
                        // 物の縁では、どちらの面かが解像度で変わるので比べない。
                        var step = 1.6f / MathF.Min(1, renderScale);
                        var hit = At(x + 0.5f, y + 0.5f);
                        var around = new[] { At(x + 0.5f + step, y + 0.5f), At(x + 0.5f - step, y + 0.5f), At(x + 0.5f, y + 0.5f + step), At(x + 0.5f, y + 0.5f - step) };
                        if (around.Any(a => a.HasValue != hit.HasValue || (a is { } n && Vector3.Dot(n.Normal, hit!.Value.Normal) < 0.999f))
                            || (hit is { } c && around.Any(a => MathF.Abs(Vector3.Dot(a!.Value.Point - c.Point, c.Normal)) > 0.02f)))
                        {
                            continue;
                        }

                        var expected = 0f;
                        if (hit is { } h)
                        {
                            var ground = SceneModel.Pose.ToGround(h.Point);
                            var pixel = Vector3.Distance(h.Point, camera.Eye) * 0.0023f / MathF.Max(0.1f, MathF.Abs(Vector3.Dot(h.Normal, camera.Ray(x + 0.5f, y + 0.5f))));
                            var edges = figure.Fills.Select(f => Inside(f.Points, ground)).ToList();
                            float height = h.Point.Y - SceneModel.Pose.Position.Y, away = ground.DistanceTo(GroundPoint.Origin);
                            float top = MathF.Min(WorldRenderer.UpBase + (away * WorldRenderer.HeightSlope), WorldRenderer.HeightCap);
                            float bottom = -MathF.Min(WorldRenderer.DownBase + (away * WorldRenderer.HeightSlope), WorldRenderer.HeightCap);
                            if (figure.Fills.Zip(edges).Any(e => MathF.Abs(e.Second) < pixel && !e.First.IsPatch) || (MathF.Abs(edges.Max()) < pixel)
                                || MathF.Abs(height - top) < 0.4f || MathF.Abs(height - bottom) < 0.4f)
                            {
                                continue;
                            }

                            if (h.Normal.Y > 0.5f && height < top && height > bottom)
                            {
                                // 辺を共有する面は、まとめて1回だけ塗る。
                                var layers = figure.Fills.Zip(edges).Where(e => !e.First.IsPatch && e.Second > 0).Count() + (figure.Fills.Zip(edges).Any(e => e.First.IsPatch && e.Second > -1e-4f) ? 1 : 0);
                                expected = 1 - MathF.Pow(1 - 0.26f, layers);
                            }
                        }

                        var actual = image[x, y].W;
                        _ = expected > 0 ? painted++ : empty++;
                        if (MathF.Abs(actual - expected) > 0.012f)
                        {
                            wrong.Add($"{id} yaw {yaw} ({x}, {y}): {expected:0.000} / {actual:0.000} {hit}");
                        }
                    }
                }
            }
        }

        output.WriteLine($"塗る {painted} 点、塗らない {empty} 点、不一致 {wrong.Count}");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(12)));
        Assert.True(painted > 1000 && empty > 100);
    }

    [Fact]
    public void 壁とキャラクターの側面に描かず裏の線も透けない()
    {
        using WorldRenderer renderer = new(host.Device);
        foreach (var kind in new[] { SceneKind.Wall, SceneKind.Character })
        {
            var scene = SceneModel.Create(kind);
            var camera = SceneCamera.Behind(Width, Height, 13, 6);
            host.Draw(scene, camera);
            var image = Render(renderer, Actions.Figure(Holy), camera);
            var checkedPixels = 0;
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    if (scene.Cast(camera.Eye, camera.Ray(x + 0.5f, y + 0.5f)) is { } hit && MathF.Abs(hit.Normal.Y) < 0.1f
                        && Enumerable.Range(0, 4).All(i => scene.Cast(camera.Eye, camera.Ray(x + 0.5f + ((i % 2 * 4) - 2), y + 0.5f + ((i / 2 * 4) - 2))) is { } n && Vector3.Dot(n.Normal, hit.Normal) > 0.99f))
                    {
                        checkedPixels++;
                        Assert.Equal(0, image[x, y].W);
                    }
                }
            }

            Assert.True(checkedPixels > 300, $"{kind}: {checkedPixels}");
        }
    }

    [Fact]
    public void UIの濃さに応じて隠す()
    {
        using WorldRenderer renderer = new(host.Device);
        var camera = SceneCamera.Behind(Width, Height);
        var figure = FillsOnly(Actions.Figure(Holy));
        host.Draw(SceneModel.Create(SceneKind.Flat), camera, ui: [(200, 150, 60, 60, 1), (300, 150, 60, 60, 0.5f)]);
        var image = Render(renderer, figure, camera);
        Assert.Equal(0, image[230, 180].W);
        AssertNear(0.13f, image[330, 180].W, 0.006f, "半透明の UI");
        AssertNear(0.26f, image[280, 180].W, 0.006f, "UI の外");

        // 色はアルファを掛けていない値。ImGui が重ねるときに、もう一度掛ける。
        var color = figure.Fills[0].Color;
        AssertNear(color.X, image[280, 180].X, 0.02f, "赤");
        AssertNear(color.Y, image[280, 180].Y, 0.02f, "緑");
        AssertNear(color.Z, image[280, 180].Z, 0.02f, "青");
    }

    [Theory]
    [InlineData(1f, 1f)]
    [InlineData(2f, 1f)]
    [InlineData(1f, 0.5f)]
    public void 線の太さは画面のピクセルで決まりUIの倍率に従う(float scale, float renderScale)
    {
        using WorldRenderer renderer = new(host.Device);
        WorldFigure figure = new([], [new([new(-5, 0), new(5, 0)], false, Vector4.One, 3)], [], [], []);
        foreach (var (distance, up) in new[] { (0.5f, 12f), (10f, 8f), (18f, 6f) })
        {
            var camera = SceneCamera.Behind(Width, Height, distance, up);
            host.Draw(SceneModel.Create(SceneKind.Flat), camera, renderScale);
            var image = Render(renderer, figure, camera, scale);

            // 画面の中央を縦に横切る線の、濃さの合計が太さになる。
            var width = Enumerable.Range(0, Height).Sum(y => image[Width / 2, y].W);
            AssertNear(3 * scale, width, 0.35f * scale, $"距離 {distance}, 高さ {up}");
        }
    }

    [Fact]
    public void 破線の間は空き不明な寸法は塗らない()
    {
        using WorldRenderer renderer = new(host.Device);
        SceneCamera camera = new(SceneModel.Pose.Position + new Vector3(0.01f, 20, 0), SceneModel.Pose.Position, Width, Height);
        host.Draw(SceneModel.Create(SceneKind.Flat), camera);
        var view = new WorldProjection(camera.Matrix, default, new(Width, Height));
        var figure = Actions.Figure(DoomSpike, showRange: false);
        var image = Render(renderer, figure with { Fills = [], Lines = [] }, camera);
        var dashes = figure.Dashes[0];
        int on = 0, off = 0;
        for (var i = 2; i + 2 < dashes.Pairs.Length; i += 2)
        {
            GroundPoint a = dashes.Pairs[i], b = dashes.Pairs[i + 1], before = dashes.Pairs[i - 1];
            on += Alpha(new((a.X + b.X) / 2, (a.Y + b.Y) / 2)) > 0.9f ? 1 : 0;
            off += before.DistanceTo(a) > 0.3f && Alpha(new((a.X + before.X) / 2, (a.Y + before.Y) / 2)) < 0.05f ? 1 : 0;
        }

        Assert.True(on >= 5 && off >= 5, $"{on} / {off}");

        // 開き角が不明な扇形は、中心線だけ。
        Assert.Empty(Actions.Figure(Bioblaster).Fills);
        WorldMesh mesh = new();
        mesh.Build(Actions.Figure(Bioblaster));
        Assert.Equal(0, mesh.LineStart);

        float Alpha(GroundPoint p)
        {
            Assert.True(view.TryProject(SceneModel.Pose.ToWorld(p), out var at));
            return image[(int)at.X, (int)at.Y].W;
        }
    }

    [Fact]
    public void すべてのアクションの点をそのまま渡し描ける()
    {
        using WorldRenderer renderer = new(host.Device);
        SceneCamera camera = SceneCamera.Behind(64, 36);
        host.Draw(SceneModel.Create(SceneKind.Flat), camera);
        WorldMesh mesh = new();
        var count = 0;
        foreach (var id in Actions.Ids)
        {
            var figure = Actions.Figure(id);
            mesh.Build(figure);
            Assert.Equal(figure.Fills.Sum(f => f.Points.Length - 2), mesh.LineStart);
            var points = figure.Fills.SelectMany(f => f.Points).Concat(figure.Lines.SelectMany(l => l.Points)).Concat(figure.Dashes.SelectMany(d => d.Pairs)).Select(p => new Vector2(p.X, p.Y)).ToHashSet();
            foreach (var i in mesh.Instances)
            {
                Assert.True(points.Contains(i.A) && points.Contains(i.B) && (i.Width > 0 || points.Contains(i.C)));
            }

            Assert.NotEqual(0, renderer.Render(figure, SceneModel.Pose, View(camera), host.Depth, host.GameImage));
            count++;
        }

        Assert.Equal(1087, count);
    }

    [Fact]
    public void 図形と大きさと形式が変わったら古い内容を残さない()
    {
        using WorldRenderer renderer = new(host.Device);
        var scene = SceneModel.Create(SceneKind.Flat);
        var small = SceneCamera.Behind(Width, Height);
        host.Draw(scene, small);
        var first = Render(renderer, Actions.Figure(Holy), small);
        var other = Render(renderer, Actions.Figure(Ring), small);
        Assert.NotEqual(first.Pixels, other.Pixels);
        Assert.Equal(first.Pixels, Render(renderer, Actions.Figure(Holy), small).Pixels);

        // 何も描かない図形なら、前の絵が消える。
        Assert.All(Render(renderer, new([], [], [], [], []), small).Pixels, p => Assert.Equal(0, p));

        foreach (var (width, height, depth, image) in new[]
        {
            (800, 600, DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS, DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM),
            (320, 180, DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS, DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UNORM),
            (Width, Height, DXGI_FORMAT.DXGI_FORMAT_R32G8X24_TYPELESS, DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT),
        })
        {
            var camera = SceneCamera.Behind(width, height);
            host.Draw(scene, camera, depthFormat: depth, imageFormat: image);
            var result = Render(renderer, FillsOnly(Actions.Figure(Holy)), camera);
            Assert.Equal((width, height), (result.Width, result.Height));
            AssertNear(0.26f, result[width / 2, height / 2].W, 0.006f, $"{width}x{height}");
        }
    }

    [Fact]
    public void ゲームの描画の状態とテクスチャを変えない()
    {
        using WorldRenderer renderer = new(host.Device);
        var camera = SceneCamera.Behind(Width, Height);
        host.Draw(SceneModel.Create(SceneKind.Flat), camera, ui: [(10, 10, 50, 50, 1)]);
        var image = host.ReadGameImage();

        // ゲームが使っている途中の状態の代わり。深度は、書き込み用に結び付けたままにする。
        using ComPtr<ID3D11Texture2D> texture = default;
        using ComPtr<ID3D11RenderTargetView> target = default;
        using ComPtr<ID3D11DepthStencilView> depth = default;
        using ComPtr<ID3D11Buffer> buffer = default;
        using ComPtr<ID3D11RasterizerState> raster = default;
        var d = host.DevicePointer;
        D3D11_TEXTURE2D_DESC td = new() { Width = 8, Height = 8, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, SampleDesc = new(1, 0), BindFlags = 32 };
        Assert.True(d->CreateTexture2D(&td, null, texture.GetAddressOf()).SUCCEEDED);
        Assert.True(d->CreateRenderTargetView((ID3D11Resource*)host.GameImage, null, target.GetAddressOf()).SUCCEEDED);
        D3D11_DEPTH_STENCIL_VIEW_DESC dd = new() { Format = DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT, ViewDimension = D3D11_DSV_DIMENSION.D3D11_DSV_DIMENSION_TEXTURE2D };
        Assert.True(d->CreateDepthStencilView((ID3D11Resource*)host.Depth.Texture, &dd, depth.GetAddressOf()).SUCCEEDED);
        D3D11_BUFFER_DESC bd = new() { ByteWidth = 64, BindFlags = 1 | 4 };
        bd.BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_VERTEX_BUFFER;
        Assert.True(d->CreateBuffer(&bd, null, buffer.GetAddressOf()).SUCCEEDED);
        D3D11_RASTERIZER_DESC rd = new() { FillMode = D3D11_FILL_MODE.D3D11_FILL_WIREFRAME, CullMode = D3D11_CULL_MODE.D3D11_CULL_BACK };
        Assert.True(d->CreateRasterizerState(&rd, raster.GetAddressOf()).SUCCEEDED);

        var c = host.Context;
        var t = target.Get();
        var b = buffer.Get();
        uint stride = 12, offset = 4;
        D3D11_VIEWPORT viewport = new() { TopLeftX = 3, TopLeftY = 5, Width = 70, Height = 80, MinDepth = 0.25f, MaxDepth = 0.5f };
        c->OMSetRenderTargets(1, &t, depth.Get());
        c->RSSetState(raster.Get());
        c->RSSetViewports(1, &viewport);
        c->IASetVertexBuffers(0, 1, &b, &stride, &offset);
        c->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_LINESTRIP);
        c->OMSetDepthStencilState(null, 7);

        Assert.NotEqual(0, renderer.Render(Actions.Figure(Pneuma), SceneModel.Pose, View(camera), host.Depth, host.GameImage));

        using ComPtr<ID3D11RenderTargetView> nowTarget = default;
        using ComPtr<ID3D11DepthStencilView> nowDepth = default;
        using ComPtr<ID3D11RasterizerState> nowRaster = default;
        using ComPtr<ID3D11Buffer> nowBuffer = default;
        using ComPtr<ID3D11DepthStencilState> nowState = default;
        using ComPtr<ID3D11VertexShader> nowVertex = default;
        using ComPtr<ID3D11PixelShader> nowPixel = default;
        using ComPtr<ID3D11ShaderResourceView> nowSource = default;
        D3D11_VIEWPORT nowViewport;
        D3D_PRIMITIVE_TOPOLOGY topology;
        uint nowStride, nowOffset, reference, one = 1;
        c->OMGetRenderTargets(1, nowTarget.GetAddressOf(), nowDepth.GetAddressOf());
        c->RSGetState(nowRaster.GetAddressOf());
        c->RSGetViewports(&one, &nowViewport);
        c->IAGetVertexBuffers(0, 1, nowBuffer.GetAddressOf(), &nowStride, &nowOffset);
        c->IAGetPrimitiveTopology(&topology);
        c->OMGetDepthStencilState(nowState.GetAddressOf(), &reference);
        c->VSGetShader(nowVertex.GetAddressOf(), null, null);
        c->PSGetShader(nowPixel.GetAddressOf(), null, null);
        c->PSGetShaderResources(0, 1, nowSource.GetAddressOf());
        Assert.True(nowTarget.Get() == t && nowDepth.Get() == depth.Get() && nowRaster.Get() == raster.Get() && nowBuffer.Get() == b);
        Assert.Equal((viewport.TopLeftX, viewport.TopLeftY, viewport.Width, viewport.Height, viewport.MinDepth, viewport.MaxDepth),
            (nowViewport.TopLeftX, nowViewport.TopLeftY, nowViewport.Width, nowViewport.Height, nowViewport.MinDepth, nowViewport.MaxDepth));
        Assert.Equal((12u, 4u, 7u, D3D_PRIMITIVE_TOPOLOGY.D3D11_PRIMITIVE_TOPOLOGY_LINESTRIP), (nowStride, nowOffset, reference, topology));
        Assert.True(nowVertex.Get() == null && nowPixel.Get() == null && nowSource.Get() == null);
        c->ClearState();
        Assert.Equal(image.Pixels, host.ReadGameImage().Pixels);
    }

    [Fact]
    public void 解放するとゲームの資源への参照がすべて戻る()
    {
        var camera = SceneCamera.Behind(Width, Height);
        host.Draw(SceneModel.Create(SceneKind.Flat), camera);
        host.Context->ClearState();
        host.Context->Flush();
        host.Finish();
        var before = (Count(host.Device), Count(host.Depth.Texture), Count(host.GameImage));
        for (var i = 0; i < 5; i++)
        {
            WorldRenderer renderer = new(host.Device);
            Assert.NotEqual(0, renderer.Render(Actions.Figure(Pneuma), SceneModel.Pose, View(camera), host.Depth, host.GameImage));
            host.Finish();

            // スワップチェーンの作り直しを妨げないよう、描いている間も、ゲーム画面への参照は残さない。
            Assert.Equal(before.Item3, Count(host.GameImage));
            renderer.Dispose();
            renderer.Dispose();
            Assert.Throws<ObjectDisposedException>(() => renderer.Render(Actions.Figure(Pneuma), SceneModel.Pose, View(camera), host.Depth, host.GameImage));
        }

        host.Context->Flush();
        host.Finish();
        Assert.Equal(before, (Count(host.Device), Count(host.Depth.Texture), Count(host.GameImage)));

        static uint Count(nint handle)
        {
            ((IUnknown*)handle)->AddRef();
            return ((IUnknown*)handle)->Release();
        }
    }

    [Fact]
    public void 使えない資源なら理由を付けて止まる()
    {
        Assert.Equal(WorldRenderFailure.Device, Assert.Throws<WorldRenderException>(() => new WorldRenderer(0)).Reason);

        var camera = SceneCamera.Behind(Width, Height);
        host.Draw(SceneModel.Create(SceneKind.Flat), camera);
        Assert.Equal(WorldRenderFailure.Device, Assert.Throws<WorldRenderException>(() => new WorldRenderer(host.GameImage)).Reason);

        using WorldRenderer renderer = new(host.Device);
        var figure = Actions.Figure(Holy);
        WorldRenderFailure Fail(WorldDepth depth, nint image) => Assert.Throws<WorldRenderException>(() => renderer.Render(figure, SceneModel.Pose, View(camera), depth, image)).Reason;
        Assert.Equal(WorldRenderFailure.Depth, Fail(host.Depth with { Texture = 0 }, host.GameImage));
        Assert.Equal(WorldRenderFailure.Depth, Fail(host.Depth with { Texture = host.GameImage }, host.GameImage));
        Assert.Equal(WorldRenderFailure.Depth, Fail(host.Depth with { Width = 5000 }, host.GameImage));
        Assert.Equal(WorldRenderFailure.GameImage, Fail(host.Depth, 0));
        Assert.Equal(WorldRenderFailure.GameImage, Fail(host.Depth, host.Depth.Texture));

        // 次のフレームで直りうる値なら、止めずに、そのフレームだけ描かない。
        Assert.Equal(0, renderer.Render(figure, SceneModel.Pose, new(default, new(Width, Height)), host.Depth, host.GameImage));
        Assert.Equal(0, renderer.Render(figure, SceneModel.Pose, new(camera.Matrix, default), host.Depth, host.GameImage));
        Assert.Equal(0, renderer.Render(figure, SceneModel.Pose with { Rotation = float.NaN }, View(camera), host.Depth, host.GameImage));
        Assert.Equal(0, renderer.Render(figure, SceneModel.Pose, View(camera), host.Depth with { Width = 0 }, host.GameImage));

        // 失敗の後も、正しい資源を渡せば描ける。
        AssertNear(0.26f, Render(renderer, FillsOnly(figure), camera)[Width / 2, Height / 2].W, 0.006f, "失敗の後");
    }

    [Fact]
    public void 描いたものが見えない理由が分かる()
    {
        var camera = SceneCamera.Behind(Width, Height);
        Assert.Equal(WorldVisibility.Visible, Look(camera, []));
        Assert.Equal(WorldVisibility.Masked, Look(camera, [(0, 0, Width, Height, 1)]));
        Assert.Equal(WorldVisibility.NoSurface, Look(new(camera.Eye, camera.Eye + new Vector3(1, 3, 0), Width, Height), []));

        WorldVisibility Look(SceneCamera at, (int, int, int, int, float)[] ui)
        {
            using WorldRenderer renderer = new(host.Device);
            host.Draw(SceneModel.Create(SceneKind.Flat), at, ui: ui);
            Assert.Equal(WorldVisibility.Unknown, renderer.Visibility);
            for (var i = 0; i < 3; i++)
            {
                renderer.Render(Actions.Figure(Holy), SceneModel.Pose, View(at), host.Depth, host.GameImage);
                host.Finish();
            }

            return renderer.Visibility;
        }
    }

    [Fact]
    public void 同じ図形ならメモリを確保しない()
    {
        using WorldRenderer renderer = new(host.Device);
        var camera = SceneCamera.Behind(Width, Height);
        host.Draw(SceneModel.Create(SceneKind.Flat), camera);
        var figure = Actions.Figure(Pneuma);
        for (var i = 0; i < 50; i++)
        {
            renderer.Render(figure, SceneModel.Pose, View(camera), host.Depth, host.GameImage);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            renderer.Render(figure, SceneModel.Pose with { Rotation = i * 0.01f }, View(camera), host.Depth, host.GameImage);
        }

        Assert.InRange((GC.GetAllocatedBytesForCurrentThread() - before) / 100, 0, 64);
    }

    /// <summary>部品のポインタは、ネイティブの関数に書き込み先として渡す。呼び出し中に GC がオブジェクトを動かしても、書き込み先が変わってはいけない。</summary>
    [Fact]
    public void GCがオブジェクトを動かしても部品を作れる()
    {
        var stop = false;
        var collector = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                // 詰める先の隙間を作り、オブジェクトを動かす。
                for (var i = 0; i < 200; i++)
                {
                    GC.KeepAlive(new byte[1000]);
                }

                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            }
        });
        collector.Start();
        try
        {
            for (var i = 0; i < 30; i++)
            {
                using var scene = new SceneHost();
                using var renderer = new WorldRenderer(scene.Device);
                Assert.NotEqual(0, scene.Device);
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            collector.Join();
        }
    }
}
