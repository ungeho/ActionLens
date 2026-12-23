// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

// 使い方: WorldRenderReport <docs/data> <出力する PNG> [measure]
// ワールド表示の2つの描画方式を、同じ場面で比べた画像を出力する。場面は検証用で、ゲームの画面ではない。
// measure を付けると、この PC の GPU で描画の時間も測る。
using System.Diagnostics;
using System.Numerics;
using System.Text;
using ActionLens.Core.WorldPreviews;
using ActionLens.Graphics;
using WorldRenderReport;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length is not (2 or 3))
{
    Console.Error.WriteLine("使い方: WorldRenderReport <docs/data> <出力する PNG> [measure]");
    return 1;
}

const int Width = 620, Height = 350;
SampleActions actions = new(args[0]);
(SceneKind Kind, uint Id, float Distance, float Up)[] samples =
[
    (SceneKind.Flat, 24318, 22, 17), (SceneKind.Slope, 139, 15, 13), (SceneKind.Stairs, 139, 15, 9), (SceneKind.Wall, 139, 15, 8),
    (SceneKind.Character, 11420, 13, 7), (SceneKind.Ledge, 139, 15, 11),
];
List<SceneImage> images = [];
using (SceneHost host = new())
{
    using WorldRenderer renderer = new(host.Device);
    foreach (var s in samples)
    {
        var camera = SceneCamera.Behind(Width, Height, s.Distance, s.Up);
        host.Draw(SceneModel.Create(s.Kind), camera, ui: [(12, 240, 190, 98, 1), (430, 12, 178, 70, 0.6f)]);
        var figure = actions.Figure(s.Id);
        var before = host.ReadGameImage();
        new WorldPainter().Paint(figure, SceneModel.Pose, new WorldProjection(camera.Matrix, default, new(Width, Height)), new ImageCanvas(before));
        images.Add(before);

        var after = host.ReadGameImage();
        var view = renderer.Render(figure, SceneModel.Pose, new(camera.Matrix, new(Width, Height)), host.Depth, host.GameImage);
        ImageCanvas.Compose(after, host.ReadView(view));
        images.Add(after);
        Console.WriteLine($"{s.Kind}\t{actions.Name(s.Id)}");
    }
}

File.WriteAllBytes(args[1], ImageCanvas.Png(images, 2));
if (args.Length == 3)
{
    foreach (var (width, height) in new[] { (1920, 1080), (3840, 2160) })
    {
        using SceneHost host = new(hardware: true);
        var camera = SceneCamera.Behind(width, height);
        host.Draw(SceneModel.Create(SceneKind.Stairs), camera);
        var start = Stopwatch.GetTimestamp();
        using WorldRenderer renderer = new(host.Device);
        Console.WriteLine($"{width}x{height}\t初期化 {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0.0}ms");
        foreach (var id in new uint[] { 25860, 25862, 24318, 11420, 86 })
        {
            var figure = actions.Figure(id);
            WorldView view = new(camera.Matrix, new Vector2(width, height));
            for (var i = 0; i < 100; i++)
            {
                renderer.Render(figure, SceneModel.Pose, view, host.Depth, host.GameImage);
            }

            host.Finish();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            const int Count = 500;
            for (var i = 0; i < Count; i++)
            {
                renderer.Render(figure, SceneModel.Pose, view, host.Depth, host.GameImage);
            }

            var cpu = Stopwatch.GetElapsedTime(start).TotalMilliseconds / Count;
            host.Finish();
            var total = Stopwatch.GetElapsedTime(start).TotalMilliseconds / Count;
            Console.WriteLine($"{width}x{height}\t{actions.Name(id)}\tCPU {cpu:0.000}ms\t全体(GPU の完了まで) {total:0.000}ms\t確保 {(GC.GetAllocatedBytesForCurrentThread() - bytes) / Count} バイト");
        }
    }
}

return 0;
