// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using ActionLens.Core.WorldPreviews;

namespace WorldRenderReport;

/// <summary>標準の方式(<see cref="WorldPainter"/>)を画像に描く。ImGui の塗りつぶしと線の、簡単な代わり。</summary>
public sealed class ImageCanvas(SceneImage image) : IWorldCanvas
{
    public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color)
    {
        Vector2 min = points[0], max = points[0];
        foreach (var p in points)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        for (var y = Math.Max(0, (int)min.Y); y <= Math.Min(image.Height - 1, (int)max.Y); y++)
        {
            for (var x = Math.Max(0, (int)min.X); x <= Math.Min(image.Width - 1, (int)max.X); x++)
            {
                Vector2 at = new(x + 0.5f, y + 0.5f);
                var inside = true;
                for (var i = 0; i < points.Length && inside; i++)
                {
                    Vector2 a = points[i], b = points[(i + 1) % points.Length] - a, c = at - a;
                    inside = (b.X * c.Y) - (b.Y * c.X) >= 0;
                }

                if (inside)
                {
                    Blend(x, y, color, color.W);
                }
            }
        }
    }

    public void FillPatch(ReadOnlySpan<Vector2> points, Vector4 color) => FillConvex(points, color);

    public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness)
    {
        for (var i = 0; i < (closed ? points.Length : points.Length - 1); i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % points.Length], pad = new(thickness), min = Vector2.Min(a, b) - pad, max = Vector2.Max(a, b) + pad, d = b - a;
            for (var y = Math.Max(0, (int)min.Y); y <= Math.Min(image.Height - 1, (int)max.Y); y++)
            {
                for (var x = Math.Max(0, (int)min.X); x <= Math.Min(image.Width - 1, (int)max.X); x++)
                {
                    Vector2 at = new(x + 0.5f, y + 0.5f);
                    var t = Math.Clamp(Vector2.Dot(at - a, d) / MathF.Max(d.LengthSquared(), 1e-6f), 0, 1);
                    var alpha = Math.Clamp((thickness / 2) + 0.5f - Vector2.Distance(at, a + (d * t)), 0, 1);
                    Blend(x, y, color, alpha * color.W);
                }
            }
        }
    }

    public void Text(Vector2 position, string text, Vector4 color)
    {
    }

    public Vector2 Measure(string text) => default;

    /// <summary>ImGui と同じ式で重ねる。</summary>
    public static void Compose(SceneImage target, SceneImage overlay)
    {
        ImageCanvas canvas = new(target);
        for (var y = 0; y < target.Height; y++)
        {
            for (var x = 0; x < target.Width; x++)
            {
                var c = overlay[x, y];
                canvas.Blend(x, y, c, c.W);
            }
        }
    }

    /// <summary>画像を並べて PNG にする。</summary>
    public static byte[] Png(IReadOnlyList<SceneImage> images, int columns)
    {
        const int Gap = 6;
        int w = images[0].Width, h = images[0].Height, rows = (images.Count + columns - 1) / columns;
        int width = (w * columns) + (Gap * (columns - 1)), height = (h * rows) + (Gap * (rows - 1));
        var raw = new byte[((width * 3) + 1) * height];
        raw.AsSpan().Fill(255);
        for (var y = 0; y < height; y++)
        {
            raw[y * ((width * 3) + 1)] = 0;
        }

        for (var i = 0; i < images.Count; i++)
        {
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var to = ((((i / columns) * (h + Gap)) + y) * ((width * 3) + 1)) + 1 + ((((i % columns) * (w + Gap)) + x) * 3);
                    images[i].Pixels.AsSpan(((y * w) + x) * 4, 3).CopyTo(raw.AsSpan(to));
                }
            }
        }

        using MemoryStream file = new(), body = new();
        using (ZLibStream z = new(body, CompressionLevel.SmallestSize, true))
        {
            z.Write(raw);
        }

        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 2;
        Chunk("IHDR"u8, header);
        Chunk("IDAT"u8, body.ToArray());
        Chunk("IEND"u8, []);
        return file.ToArray();

        void Chunk(ReadOnlySpan<byte> type, byte[] data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            file.Write(number);
            byte[] all = [.. type, .. data];
            file.Write(all);
            var crc = uint.MaxValue;
            foreach (var b in all)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
                }
            }

            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            file.Write(number);
        }
    }

    private void Blend(int x, int y, Vector4 color, float alpha)
    {
        var i = ((y * image.Width) + x) * 4;
        for (var k = 0; k < 3; k++)
        {
            image.Pixels[i + k] = (byte)MathF.Round((image.Pixels[i + k] * (1 - alpha)) + (color[k] * 255 * alpha));
        }
    }
}
