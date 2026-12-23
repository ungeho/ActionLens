// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

// 使い方: AreaFigureReport <action_areas_*.json> <action_effects_*.json> <出力する SVG> [<大きさの比較の SVG> [<範囲プレビューの SVG> [<ワールド表示の SVG>]]]
// プラグインと同じ生成・描画処理(AreaFigureBuilder、FigurePainter、ActionPreviewBuilder、PreviewPainter)で見本を描く。
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;
using ActionLens.Core.Localization;
using ActionLens.Core.Previews;
using ActionLens.Core.WorldPreviews;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length is not (3 or 4 or 5 or 6))
{
    Console.Error.WriteLine("使い方: AreaFigureReport <action_areas_*.json> <action_effects_*.json> <出力する SVG> [<大きさの比較の SVG> [<範囲プレビューの SVG> [<ワールド表示の SVG>]]]");
    return 1;
}

var resolver = new AreaResolver(CorrectionSet.LoadEmbedded());
using var document = JsonDocument.Parse(File.ReadAllText(args[0]));
using var effectDocument = JsonDocument.Parse(File.ReadAllText(args[1]));
var effects = effectDocument.RootElement.GetProperty("actions").EnumerateArray().ToDictionary(
    e => e.GetProperty("id").GetUInt32(),
    e => new ActionEffects(
        [],
        e.GetProperty("ranges").Deserialize<List<RangeEffect>>(ActionDiagnostics.JsonOptions)!,
        e.GetProperty("followUp").Deserialize<FollowUpEffects>(ActionDiagnostics.JsonOptions),
        e.GetProperty("movement").Deserialize<MovementEffect>(ActionDiagnostics.JsonOptions),
        e.GetProperty("supplements").Deserialize<List<SupplementalEffect>>(ActionDiagnostics.JsonOptions)));
var actions = document.RootElement.GetProperty("actions").EnumerateArray()
    .Select(e => (
        Name: e.GetProperty("nameJa").GetString()!,
        Area: resolver.Resolve(e.GetProperty("raw").Deserialize<RawActionData>(ActionDiagnostics.JsonOptions)!, 100)))
    .Select(x => (x.Name, x.Area, Figure: AreaFigureBuilder.Build(x.Area, effects[x.Area.Raw.ActionId])))
    .ToList();

foreach (var group in actions.GroupBy(x => x.Figure?.Kind).OrderBy(g => g.Key is { } kind ? (int)kind : int.MaxValue))
{
    Console.WriteLine($"{group.Key?.ToString() ?? "(図形なし)"}\t{group.Count()}");
}

foreach (var action in actions.Where(x => x.Figure == null))
{
    Console.WriteLine($"図形なし: {action.Area.Raw.ActionId} {action.Name}");
}

// 見本にするアクション。種類を網羅し、B-3 の代表スキルを含める。
uint[] samples =
[
    // 設置型と、付随効果。囲みのある記号は、条件や時間差のある効果。
    3569, 25862, 188, 7439, 37011, 7433, 42, 15, 3632, 16139, 3641, 16458, 16457, 3643, 24283, 25874, 24298, 24296,
    24299, 3571, 3541, 25751, 25758, 24311, 36962, 16559, 24404, 7434, 25830, 24318, 24297, 18305, 37035, 23269, 24289, 3638,

    // 回復、バリア、その両方、無敵と致死回避。
    124, 137, 157, 185, 186, 3540, 120, 7393, 24318, 16015, 3613, 24404, 7388, 16536, 30, 43, 25867, 7430,

    // 移動。
    37008, 94, 112, 24295, 36926, 155, 2262, 24403, 7571, 24401, 34684, 44898,

    // 移動を伴う攻撃。
    7506, 7515, 92, 25753, 25835, 44893,

    // 敵視。
    7533, 7537, 48, 32066, 18307, 46750,

    // 防御系。
    30, 43, 3638, 7559, 7548, 11424, 11417, 44897,

    // MP の支援。
    7430, 7562, 166, 37017, 3625, 11409,

    // 準備。
    7390, 7389, 16013, 24290, 25831, 37019,

    // ここから範囲の図形。
    25860, 16535, 86, 7418, 16015, 25862,

    // 効果の分類と、効果を受ける側。
    7535, 16160, 7520, 34675, 16012, 16534, 3569, 188, 25880, 18302, 7540, 7559,

    // 1つの範囲への複合効果。
    805, 24310, 3571, 8324, 11388, 2270, 24379, 44899, 7531, 24303, 1584, 11420,

    // 範囲ごとに違う効果。
    24318, 34681, 16004, 3613, 16536, 24404,

    // 別のアクションを通じて効果が出るもの。
    24290, 25822, 7867, 37020, 155, 44886,
    7390, 25831, 52, 16001, 16013, 7430,
    .. actions.Where(x => x.Figure != null).GroupBy(x => (x.Figure!.Kind, x.Area.Primary.Origin, x.Area.Effects.Count, x.Area.Effects[^1].Origin, x.Area.Raw.CanTargetHostile))
        .Select(g => g.First().Area.Raw.ActionId),
];

const int columns = 6, cellWidth = 170, cellHeight = 170;
var cells = samples.Distinct().Select(id => actions.Single(x => x.Area.Raw.ActionId == id)).ToList();
var rows = (cells.Count + columns - 1) / columns;
var canvas = new SvgCanvas(columns * cellWidth, rows * cellHeight);
for (var i = 0; i < cells.Count; i++)
{
    var origin = new Vector2(i % columns * cellWidth, i / columns * cellHeight);

    // 左は拡大、右は UI 倍率 100% の Tooltip での大きさ。
    FigurePainter.Paint(cells[i].Figure!, canvas, origin + new Vector2(16, 12), 96);
    FigurePainter.Paint(cells[i].Figure!, canvas, origin + new Vector2(120, 12), 44);
    canvas.Text(origin + new Vector2(16, 126), $"{cells[i].Name}", 12, "#eee");
    canvas.Text(origin + new Vector2(16, 143), $"{cells[i].Area.Raw.ActionId} {Colors(effects[cells[i].Area.Raw.ActionId])}", 10, "#aaa");
}

File.WriteAllText(args[2], canvas.ToString());
if (args.Length >= 4)
{
    File.WriteAllText(args[3], SizeComparison());
}

if (args.Length >= 5)
{
    File.WriteAllText(args[4], Previews());
}

if (args.Length >= 6)
{
    File.WriteAllText(args[5], World());
}

return 0;

// 記号が多い図形と、比較のための単純な図形を、Tooltip の倍率ごとの実寸で並べる。右端は色を除いた明るさだけの見本。
string SizeComparison()
{
    uint[] complex = [24318, 24404, 16015, 3613, 11388, 44886, 7389, 16139, 16559, 16536, 34681, 16004, 25862, 3569, 11420, 24290, 25751, 25860, 7418, 7433];
    float[] scales = [0.6f, 0.8f, 1, 1.2f, 1.5f, 2];
    const int rowHeight = 100, left = 210;
    var known = complex.Where(id => actions.Any(x => x.Area.Raw.ActionId == id && x.Figure != null)).ToList();
    var sheet = new SvgCanvas(left + 620, 24 + (known.Count * rowHeight));
    for (var row = 0; row < known.Count; row++)
    {
        var (name, _, figure) = actions.Single(x => x.Area.Raw.ActionId == known[row]);
        var y = 24 + (row * rowHeight);
        sheet.Text(new(12, y + 28), name, 13, "#eee");
        sheet.Text(new(12, y + 46), $"{known[row]} {Colors(effects[known[row]])}", 10, "#aaa");
        var x = (float)left;
        foreach (var scale in scales)
        {
            var size = MathF.Round(44 * scale);
            if (row == 0)
            {
                sheet.Text(new(x, 16), $"{scale:P0}", 11, "#ccc");
            }

            FigurePainter.Paint(figure!, sheet, new(x, y), size);
            x += size + 20;
        }

        sheet.Gray = true;
        FigurePainter.Paint(figure!, sheet, new(x, y), 44);
        sheet.Gray = false;
        if (row == 0)
        {
            sheet.Text(new(x, 16), "色なし", 11, "#ccc");
        }
    }

    return sheet.ToString();
}

// 範囲プレビューの見本。形状、発生位置、未検証・不明の寸法、複数範囲を1つずつ含める。
string Previews()
{
    var loc = new ResourceText(Path.Combine(AppContext.BaseDirectory, "Strings.ja.resx"));
    (uint Id, uint Job)[] shown =
    [
        (25860, 24), (16535, 24), (25862, 24), (7418, 31), (86, 22), (11420, 34), (2270, 30), (25805, 27), (8324, 33),
        (24318, 40), (3613, 33), (16015, 38), (16004, 38), (16536, 24), (34581, 27), (11388, 36), (9, 19), (24403, 40),
    ];
    const int columns = 3, width = 400, figure = 380, height = 500;
    var known = shown.Where(s => actions.Any(x => x.Area.Raw.ActionId == s.Id)).ToList();
    var sheet = new SvgCanvas(columns * width, (known.Count + columns - 1) / columns * height);
    for (var i = 0; i < known.Count; i++)
    {
        var (name, area, _) = actions.Single(x => x.Area.Raw.ActionId == known[i].Id);
        var preview = ActionPreviewBuilder.Build(area, effects[known[i].Id], PreviewRange.Of(area.Raw, known[i].Job));
        var origin = new Vector2((i % columns * width) + 10, i / columns * height);
        sheet.Text(origin + new Vector2(0, 18), $"{name} ({known[i].Id})", 14, "#eee");
        PreviewPainter.Paint(preview, PreviewText.Labels(preview, loc), PreviewViewport.Fit(preview, origin + new Vector2(0, 28), new(figure, figure)), sheet);
        var y = 424;
        foreach (var line in preview.Regions.SelectMany((_, n) => new[] { PreviewText.Region(preview, n, loc).Title, "　" + PreviewText.Region(preview, n, loc).Accuracy }))
        {
            sheet.Text(origin + new Vector2(0, y), line, 9, "#ccc");
            y += 13;
        }
    }

    return sheet.ToString();
}

// ワールド表示の見本。平らな地面と、自分の後ろ上のカメラを仮定する。
string World()
{
    var loc = new ResourceText(Path.Combine(AppContext.BaseDirectory, "Strings.ja.resx"));

    // 最後の2つは、カメラが範囲の中にある場合と、低いカメラの場合。
    (uint Id, uint Job, float Distance, float Height)[] shown =
    [
        (25860, 24, 13, 9), (16535, 24, 22, 16), (25862, 24, 34, 26), (16499, 31, 15, 10), (86, 22, 13, 9),
        (11420, 34, 34, 26), (24318, 40, 30, 22), (16015, 38, 14, 11), (25805, 27, 15, 10), (25862, 24, 8, 4), (16535, 24, 16, 2.5f),
    ];
    const int columns = 3, width = 520, height = 350;
    var size = new Vector2(500, 300);
    var known = shown.Where(s => actions.Any(x => x.Area.Raw.ActionId == s.Id)).ToList();
    var painter = new WorldPainter();
    var pose = new WorldPose(new(10, 5, -20), 0.5f);
    var body = new StringBuilder();
    for (var i = 0; i < known.Count; i++)
    {
        var (id, job, distance, elevation) = known[i];
        var (name, area, _) = actions.Single(x => x.Area.Raw.ActionId == id);
        var preview = ActionPreviewBuilder.Build(area, effects[id], PreviewRange.Of(area.Raw, job));
        var center = pose.ToWorld(new(0, 3));
        var eye = pose.ToWorld(new(distance * 0.25f, 3 - distance)) + new Vector3(0, elevation, 0);
        var view = new WorldProjection(
            Matrix4x4.CreateLookAt(eye, center, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(0.9f, size.X / size.Y, 0.1f, 1000), Vector2.Zero, size);
        var cell = new SvgCanvas((int)size.X, (int)size.Y);

        // 5m ごとの線。見本の地面を示すだけで、プラグインは描かない。
        for (var line = -60; line <= 60; line += 5)
        {
            foreach (var (from, to) in new[] { (new GroundPoint(line, -60), new GroundPoint(line, 60)), (new GroundPoint(-60, line), new GroundPoint(60, line)) })
            {
                Vector4 a = view.ToClip(pose.ToWorld(from)), b = view.ToClip(pose.ToWorld(to));
                if (WorldProjection.ClipLine(ref a, ref b, out _, out _))
                {
                    cell.Polyline([view.ToScreen(a), view.ToScreen(b)], false, new(1, 1, 1, 0.12f), 1);
                }
            }
        }

        painter.Paint(WorldFigure.Build(preview, PreviewText.World(preview, loc)), pose, view, cell, 0.8f);
        int x = (i % columns * width) + 10, y = i / columns * height;
        body.Append(CultureInfo.InvariantCulture, $"<text x=\"{x}\" y=\"{y + 18}\" font-size=\"14\" fill=\"#eee\">{name} ({id})</text>\n<svg x=\"{x}\" y=\"{y + 28}\" width=\"{size.X}\" height=\"{size.Y}\">\n{cell}</svg>\n");
    }

    var total = (known.Count + columns - 1) / columns * height;
    return $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{columns * width}\" height=\"{total}\" viewBox=\"0 0 {columns * width} {total}\" font-family=\"sans-serif\">\n<rect width=\"100%\" height=\"100%\" fill=\"#222\"/>\n{body}</svg>\n";
}

static string Colors(ActionEffects effects) => effects.FollowUp is { } followUp
    ? $"→{string.Join("+", followUp.Categories.Select(Short))}"
    : string.Join(" / ", effects.Ranges.Select(r => string.Join("+", r.Categories.Select(Short))));

static string Short(EffectCategory category) => category switch
{
    EffectCategory.Attack => "攻撃",
    EffectCategory.AttackSupport => "支援",
    EffectCategory.Recovery => "回復",
    EffectCategory.Mitigation => "防御",
    EffectCategory.Disruption => "妨害",
    _ => "不明",
};

internal sealed class ResourceText(string path) : ILocalizer
{
    private readonly Dictionary<string, string> values = XDocument.Load(path).Root!.Elements("data")
        .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);

    public string Get(string key) => values[key];
}

internal sealed class SvgCanvas(int width, int height) : IWorldCanvas
{
    private readonly StringBuilder body = new();

    /// <summary>色を除き、明るさだけで描く。</summary>
    public bool Gray { get; set; }

    public void FillConvex(ReadOnlySpan<Vector2> points, Vector4 color) =>
        body.Append($"<polygon points=\"{Join(points)}\" fill=\"{Rgb(color)}\" fill-opacity=\"{N(color.W)}\"/>\n");

    public void FillPatch(ReadOnlySpan<Vector2> points, Vector4 color) =>
        body.Append($"<polygon points=\"{Join(points)}\" fill=\"{Rgb(color)}\" fill-opacity=\"{N(color.W)}\" shape-rendering=\"crispEdges\"/>\n");

    public void Polyline(ReadOnlySpan<Vector2> points, bool closed, Vector4 color, float thickness) =>
        body.Append($"<{(closed ? "polygon" : "polyline")} points=\"{Join(points)}\" fill=\"none\" stroke=\"{Rgb(color)}\" " +
            $"stroke-opacity=\"{N(color.W)}\" stroke-width=\"{N(thickness)}\"/>\n");

    public void Text(Vector2 position, string text, int size, string color) =>
        body.Append($"<text x=\"{N(position.X)}\" y=\"{N(position.Y)}\" font-size=\"{size}\" fill=\"{color}\">{System.Security.SecurityElement.Escape(text)}</text>\n");

    public void Text(Vector2 position, string text, Vector4 color) => Text(position + new Vector2(0, 10), text, 12, Rgb(color));

    /// <summary>文字の大きさの概算。半角は全角の半分とする。</summary>
    public Vector2 Measure(string text) => new(text.Sum(c => c < 0x80 ? 6.7f : 12), 13);

    public override string ToString() =>
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\" font-family=\"sans-serif\">\n" +
        $"<rect width=\"100%\" height=\"100%\" fill=\"#333\"/>\n{body}</svg>\n";

    private static string Join(ReadOnlySpan<Vector2> points)
    {
        var sb = new StringBuilder();
        foreach (var p in points)
        {
            sb.Append(N(p.X)).Append(',').Append(N(p.Y)).Append(' ');
        }

        return sb.ToString().TrimEnd();
    }

    private string Rgb(Vector4 color)
    {
        var luminance = (0.2126f * color.X) + (0.7152f * color.Y) + (0.0722f * color.Z);
        var c = Gray ? new Vector4(luminance, luminance, luminance, color.W) : color;
        return $"#{(int)MathF.Round(c.X * 255):x2}{(int)MathF.Round(c.Y * 255):x2}{(int)MathF.Round(c.Z * 255):x2}";
    }

    private static string N(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
