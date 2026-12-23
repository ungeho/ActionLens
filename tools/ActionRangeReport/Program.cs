// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Ranges;
using Lumina.Data;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length != 1 || Environment.GetEnvironmentVariable("FFXIV_SQPACK") is not { Length: > 0 } sqpack)
{
    Console.Error.WriteLine("使い方: 環境変数 FFXIV_SQPACK に game\\sqpack を設定し、引数にデータのフォルダ(action_areas の JSON がある場所)を指定する。");
    return 2;
}

// 主武器の射程とみられる Item の列。Lumina では名前がない。GetActionRange が読む位置(2026.11.25)による。
const int WeaponRangeOffset = 0x57;

var game = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { PanicOnSheetChecksumMismatch = true });
var version = game.Repositories["ffxiv"].Version;
var shortVersion = string.Join('.', version.Split('.').Take(3));
var problems = new List<string>();

var actions = game.GetExcelSheet<LuminaAction>(Language.Japanese)!;
var english = game.GetExcelSheet<LuminaAction>(Language.English)!;
var classJobs = game.GetExcelSheet<ClassJob>(Language.Japanese)!;
var items = game.GetExcelSheet<Item>(Language.Japanese)!;
var rawItems = game.Excel.GetSheet<RawRow>(Language.Japanese, "Item");

// ジョブごとの、主武器(片手・両手)の射程。ジョブの武器を、基本クラスの武器で装備できる場合もまとめる。
var byUse = items.Where(i => i.EquipSlotCategory.RowId is 1 or 13 && i.Name.ExtractText().Length > 0)
    .GroupBy(i => i.ClassJobUse.RowId)
    .ToDictionary(g => g.Key, g => g.Select(i => (int)rawItems.GetRow(i.RowId).ReadUInt8(WeaponRangeOffset)).Distinct().ToList());

int? WeaponRange(uint job)
{
    var values = new[] { job, classJobs.GetRow(job).ClassJobParent.RowId }.Distinct()
        .SelectMany(j => byUse.GetValueOrDefault(j) ?? []).Distinct().ToList();
    if (values.Count == 1)
    {
        return values[0];
    }

    problems.Add($"ジョブ {job}: 主武器の射程が1つに決まらない({string.Join(", ", values)})");
    return null;
}

var source = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[0], $"action_areas_{shortVersion}.json"))).RootElement;
var jobRanges = new Dictionary<uint, int?>();
var entries = new List<Entry>();
foreach (var e in source.GetProperty("actions").EnumerateArray())
{
    var id = e.GetProperty("id").GetUInt32();
    var row = actions.GetRow(id);
    var jobs = e.GetProperty("jobs").EnumerateArray().Select(j => j.GetUInt32()).ToList();
    if (row.Range != e.GetProperty("raw").GetProperty("range").GetInt32())
    {
        problems.Add($"Action {id}: action_areas の range と、ゲームデータの値が違う");
    }

    if (row.Range < ActionRangeResolver.MainHandRange)
    {
        problems.Add($"Action {id}: 意味の分からない負の Range {row.Range}");
    }

    int? expected = row.Range;
    if (row.Range == ActionRangeResolver.MainHandRange)
    {
        foreach (var job in jobs.Where(j => !jobRanges.ContainsKey(j)))
        {
            jobRanges[job] = WeaponRange(job);
        }

        var values = jobs.Select(j => jobRanges[j]).Distinct().ToList();
        expected = values.Count == 1 ? values[0] : null;
        if (expected == null)
        {
            problems.Add($"Action {id}: ジョブによって予想される射程が違う");
        }
    }

    // 予想値をゲームの戻り値に見立てて、プラグインと同じ処理に通す。
    var info = ActionRangeResolver.Resolve(
        ActionRangeResolver.SelectId(id, id, 0), row.Range, new(expected, RangeFailure.None), 0, expected == null ? null : $"{expected}m");
    if (info.Status != RangeStatus.Resolved || info.TooltipMatch != RangeTooltipMatch.Matches)
    {
        problems.Add($"Action {id}: 解決の結果が想定と違う({info.Status}, {info.Failure}, {info.TooltipMatch})");
    }

    entries.Add(new(id, row.Name.ExtractText(), english.GetRow(id).Name.ExtractText(), jobs, row.Range, info.Basis, expected));
}

var compact = new JsonSerializerOptions(ActionDiagnostics.JsonOptions) { WriteIndented = false };
var json = new StringBuilder($"{{\"schemaVersion\":1,\"gameVersion\":\"{version}\",\"actions\":[\n");
json.AppendJoin(",\n", entries.Select(a => JsonSerializer.Serialize(a, compact))).Append("\n]}\n");
File.WriteAllText(Path.Combine(args[0], $"action_ranges_{shortVersion}.json"), json.ToString());

var md = new StringBuilder();
void Line(string s = "") => md.Append(s).Append('\n');
string JobNames(IEnumerable<uint> jobs) => string.Join("、", jobs.Select(j => classJobs.GetRow(j).Name.ExtractText()));
Line($"# 射程の集計({version})");
Line();
Line("`tools/ActionRangeReport` が生成する。手で編集しない。射程は、アクションの対象を指定できる距離。AA の射程、効果範囲、移動距離、ヒットボックスを含む距離ではない。");
Line();
Line("「予想」は、Action.Range が -1 のとき、主武器のデータから求めた値。ゲームの関数の戻り値ではなく、ゲーム内で確認したのは一部だけ。プラグインはこの表を使わず、その都度ゲームから取得する。");
Line();
Line($"アクション {entries.Count} 件。");
Line();
Line("| 生の Range | 件数 | 予想される射程 |");
Line("|---:|---:|---|");
foreach (var g in entries.GroupBy(e => e.RawRange).OrderBy(g => g.Key))
{
    Line($"| {g.Key} | {g.Count()} | {string.Join("、", g.GroupBy(e => e.ExpectedRange).OrderBy(x => x.Key).Select(x => $"{x.Key}m が {x.Count()} 件"))} |");
}

Line();
Line("## Range -1 のアクション(ジョブ別)");
Line();
Line("複数のジョブで使うものは、それぞれのジョブに数える。");
Line();
Line("| ジョブ | 主武器の射程 | 件数 | アクション |");
Line("|---|---:|---:|---|");
foreach (var (job, range) in jobRanges.OrderBy(p => p.Key))
{
    var set = entries.Where(e => e.RawRange == ActionRangeResolver.MainHandRange && e.Jobs.Contains(job)).ToList();
    Line($"| {classJobs.GetRow(job).Name.ExtractText()} | {range}m | {set.Count} | {string.Join("、", set.Select(e => $"{e.NameJa}({e.Id})"))} |");
}

Line();
Line("## 名前が同じで、射程の違うアクション");
Line();
Line("名前だけでは区別できない。プラグインは、標準 Tooltip が使うIDで区別する。");
Line();
Line("| 名前 | ジョブ | ID と生の Range |");
Line("|---|---|---|");
var sameNames = entries.GroupBy(e => e.NameJa).Where(g => g.Select(e => e.RawRange).Distinct().Count() > 1).ToList();
foreach (var g in sameNames)
{
    Line($"| {g.Key} | {JobNames(g.SelectMany(e => e.Jobs).Distinct())} | {string.Join("、", g.Select(e => $"{e.Id}: {e.RawRange}"))} |");
}

Line();
Line($"問題: {problems.Count} 件");
foreach (var p in problems)
{
    Line($"- {p}");
}

File.WriteAllText(Path.Combine(args[0], $"action_ranges_summary_{shortVersion}.md"), md.ToString());
Console.WriteLine($"{entries.Count} 件、Range -1: {entries.Count(e => e.RawRange == -1)} 件、同名で射程違い: {sameNames.Count} 組、問題: {problems.Count} 件");
problems.ForEach(Console.Error.WriteLine);
return problems.Count == 0 ? 0 : 1;

internal sealed record Entry(
    uint Id, string NameJa, string NameEn, IReadOnlyList<uint> Jobs, int RawRange, RangeBasis Basis, int? ExpectedRange);
