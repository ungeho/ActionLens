// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Text;
using Lumina.Data;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length != 1 || Environment.GetEnvironmentVariable("FFXIV_SQPACK") is not { Length: > 0 } sqpack)
{
    Console.Error.WriteLine("使い方: 環境変数 FFXIV_SQPACK に game\\sqpack を設定し、引数に出力フォルダを指定する。");
    return 2;
}

const int Level = 100;
var game = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { PanicOnSheetChecksumMismatch = true });
var version = game.Repositories["ffxiv"].Version;
var ja = game.GetExcelSheet<LuminaAction>(Language.Japanese)!;
var en = game.GetExcelSheet<LuminaAction>(Language.English)!;
var descriptions = game.GetExcelSheet<ActionTransient>(Language.Japanese)!;
var jobs = game.GetExcelSheet<ClassJob>(Language.Japanese)!
    .Where(j => j.RowId != 0 && j.ClassJobCategory.RowId is 30 or 31)
    .Select(j => (Id: j.RowId, Name: j.Name.ExtractText(), Abbreviation: game.GetExcelSheet<ClassJob>(Language.English)!.GetRow(j.RowId).Abbreviation.ExtractText()))
    .ToList();
var categories = game.GetExcelSheet<ClassJobCategory>(Language.English)!;
var flags = jobs.ToDictionary(j => j.Id, j => typeof(ClassJobCategory).GetProperty(j.Abbreviation));

// Lumina.Excel にまだ列がないジョブ(7.5.1 では魔獣使い BST)は、区分の英語名に略号が含まれるかで判定する。
bool Includes(ClassJobCategory category, (uint Id, string Name, string Abbreviation) job) =>
    flags[job.Id] is { } property
        ? (bool)property.GetValue(category)!
        : category.Name.ExtractText().Split(' ').Contains(job.Abbreviation);

bool IsCombat(LuminaAction a) => a.ClassJob.RowId is not (>= 8 and <= 18) && JobsOf(a).Count > 0;
IReadOnlyList<uint> JobsOf(LuminaAction a) => jobs.Where(j => Includes(categories.GetRow(a.ClassJobCategory.RowId), j)).Select(j => j.Id).ToList();
string RawDescription(uint id) => Regex.Replace(descriptions.GetRow(id).Description.ToMacroString(), @"<(?:edge)?colortype\(\d+\)>", string.Empty);

// 対象: (A) ホットバーに登録できる PvE アクション。
//       (B) A と同じ ClassJobCategory を持ち、説明文がある変化先などのアクション。特殊コンテンツ専用のものは含まない。
// ClassJobCategory が 0 の行は、現在の PvE では使えない旧データとみなして除く。
var playable = ja.Where(a => a.IsPlayerAction && !a.IsPvP).ToList();
var registered = playable.Where(a => a.ClassJobCategory.RowId != 0 && IsCombat(a)).ToList();
var usedCategories = registered.Select(a => a.ClassJobCategory.RowId).ToHashSet();
var replacements = ja.Where(a => !a.IsPlayerAction && !a.IsPvP && usedCategories.Contains(a.ClassJobCategory.RowId)
    && a.ClassJob.RowId is not (>= 8 and <= 18) && a.Name.ExtractText().Length > 0 && RawDescription(a.RowId).Length > 0).ToList();
var excludedLegacy = playable.Count(a => a.ClassJobCategory.RowId == 0);

var corrections = CorrectionSet.LoadEmbedded();
var resolver = new AreaResolver(corrections);
var problems = new List<string>(corrections.Issues);

RawActionData ToRaw(LuminaAction a) => new(a.RowId, a.CastType, a.Range, a.EffectRange, a.XAxisModifier,
    a.TargetArea, a.CanTargetSelf, a.CanTargetParty, a.CanTargetHostile, a.IsPvP);

foreach (var c in corrections.Actions)
{
    if (ja.GetRowOrDefault(c.ActionId) is not { } row)
    {
        problems.Add($"Action {c.ActionId}: ゲームデータに存在しない");
        continue;
    }

    if (row.Name.ExtractText() != c.NameJa || en.GetRow(c.ActionId).Name.ExtractText() != c.NameEn)
    {
        problems.Add($"Action {c.ActionId}: 名称がゲームデータと違う");
    }

    foreach (var level in Enumerable.Range(1, Level))
    {
        var info = resolver.Resolve(ToRaw(row), level);
        if (info.CorrectionState is CorrectionState.Stale or CorrectionState.Rejected)
        {
            problems.Add($"Action {c.ActionId}: 補正を適用できない({info.CorrectionState}) {string.Join(", ", info.CorrectionErrors)}");
            break;
        }
    }
}

var entries = registered.Select(a => (Action: a, Kind: "registered"))
    .Concat(replacements.Select(a => (Action: a, Kind: "replacement")))
    .OrderBy(x => x.Action.RowId)
    .Select(x => new Entry(x.Action.RowId, x.Action.Name.ExtractText(), en.GetRow(x.Action.RowId).Name.ExtractText(),
        x.Kind, x.Action.ClassJobLevel, JobsOf(x.Action), resolver.Resolve(ToRaw(x.Action), Level)))
    .ToList();

// 説明文は分類に使っていないので、独立した照合材料になる。
var mismatches = new List<string>();
var confirmed = 0;
foreach (var e in entries)
{
    var job = (int)e.Jobs[^1];
    var text = DescriptionMacroEvaluator.Evaluate(RawDescription(e.Id), job, Level).Text.Replace("\n", "/");
    var expected = ExpectedFromText(text);
    var p = e.Area.Primary;
    if (expected is { } x)
    {
        if (x.Shape == p.Shape && x.Origins.Contains(p.Origin))
        {
            confirmed++;
        }
        else
        {
            mismatches.Add($"{e.Id} {e.NameJa}: 説明文={x.Shape}/{string.Join("|", x.Origins)} 分類={p.Shape}/{p.Origin}");
        }
    }
    else if (p.Shape == AreaShape.SingleTarget && Regex.IsMatch(text, "周囲|扇範囲|直線範囲") && e.Area.Effects.Count == 1)
    {
        mismatches.Add($"{e.Id} {e.NameJa}: 単体に分類したが、説明文が範囲に触れている");
    }
    else if (p.Shape is not (AreaShape.SingleTarget or AreaShape.Special))
    {
        mismatches.Add($"{e.Id} {e.NameJa}: {p.Shape}/{p.Origin} を裏付ける定型の文言がない");
    }

    // 説明文が半径を数値で書いている場合は、その値も照合する。
    foreach (Match m in Regex.Matches(text, @"周囲([0-9]+)[mｍ]以内(?!には)"))
    {
        if (!e.Area.Effects.Any(f => f.Radius == float.Parse(m.Groups[1].Value)))
        {
            mismatches.Add($"{e.Id} {e.NameJa}: 説明文の半径 {m.Groups[1].Value}m に対応する範囲がない");
        }
    }
}

Directory.CreateDirectory(args[0]);
var shortVersion = string.Join('.', version.Split('.').Take(3));
var data = new
{
    schemaVersion = 1,
    gameVersion = version,
    level = Level,
    actions = entries.Select(e => new
    {
        id = e.Id, nameJa = e.NameJa, nameEn = e.NameEn, kind = e.Kind, classJobLevel = e.ClassJobLevel, jobs = e.Jobs,
        raw = e.Area.Raw, category = e.Area.Category, correctionState = e.Area.CorrectionState,
        dataOnly = EffectDiagnostic.From(e.Area.DataOnly), effects = e.Area.Effects.Select(EffectDiagnostic.From),
    }),
};

// 差分を見やすくするため、1アクションを1行にする。
var compact = new JsonSerializerOptions(ActionDiagnostics.JsonOptions) { WriteIndented = false };
var json = new StringBuilder($"{{\"schemaVersion\":1,\"gameVersion\":\"{version}\",\"level\":{Level},\"actions\":[\n");
json.AppendJoin(",\n", data.actions.Select(a => JsonSerializer.Serialize(a, compact))).Append("\n]}\n");
File.WriteAllText(Path.Combine(args[0], $"action_areas_{shortVersion}.json"), json.ToString());

string Count(IEnumerable<Entry> set, AreaCategory c) => set.Count(e => e.Area.Category == c).ToString();
var md = new StringBuilder();
void Line(string s = "") => md.Append(s).Append('\n');
Line($"# 範囲分類の集計({version})");
Line();
Line("`tools/ActionAreaReport` が生成する。手で編集しない。有効レベル100で解決した結果。");
Line();
Line("## 全体");
Line();
Line("| 区分 | 登録可能 | 変化先など | 合計 |");
Line("|---|---:|---:|---:|");
var a1 = entries.Where(e => e.Kind == "registered").ToList();
var b1 = entries.Where(e => e.Kind == "replacement").ToList();
void Row(string name, Func<Entry, bool> f) => Line($"| {name} | {a1.Count(f)} | {b1.Count(f)} | {entries.Count(f)} |");
Row("対象アクション", _ => true);
Row("分類済み(Classified)", e => e.Area.Category == AreaCategory.Classified);
Row("寸法の一部が不明(MissingDimension)", e => e.Area.Category == AreaCategory.MissingDimension);
Row("特殊(Special)", e => e.Area.Category == AreaCategory.Special);
Row("未分類(Unclassified)", e => e.Area.Category == AreaCategory.Unclassified);
Row("うち補正を適用", e => e.Area.CorrectionState == CorrectionState.Applied);
Row("うち複数の範囲を持つ", e => e.Area.Effects.Count > 1);
Row("補正なしでは未分類", e => e.Area.DataOnly.Shape == AreaShape.Unknown || e.Area.DataOnly.Origin == EffectOrigin.Unknown);
Line();
Line($"除外: ClassJobCategory が 0 の旧データ {excludedLegacy} 件。PvP、採集・製作、特殊コンテンツ専用、リミットブレイクも含まない。");
Line();
Line("## 形状と発生位置(主効果)");
Line();
Line("| 形状 | 発生位置 | 件数 |");
Line("|---|---|---:|");
foreach (var g in entries.GroupBy(e => (e.Area.Primary.Shape, e.Area.Primary.Origin)).OrderBy(g => g.Key)) Line($"| {g.Key.Shape} | {g.Key.Origin} | {g.Count()} |");
Line();
Line("## ジョブ別");
Line();
Line("ロールアクションなど複数のジョブで使うものは、それぞれのジョブに数える。");
Line();
Line("| ID | ジョブ | 対象 | 分類済み | 寸法不明 | 特殊 | 未分類 | 補正適用 |");
Line("|---:|---|---:|---:|---:|---:|---:|---:|");
foreach (var j in jobs)
{
    var set = entries.Where(e => e.Jobs.Contains(j.Id)).ToList();
    Line($"| {j.Id} | {j.Name} | {set.Count} | {Count(set, AreaCategory.Classified)} | {Count(set, AreaCategory.MissingDimension)} | {Count(set, AreaCategory.Special)} | {Count(set, AreaCategory.Unclassified)} | {set.Count(e => e.Area.CorrectionState == CorrectionState.Applied)} |");
}

Line();
Line("## 分類済み以外のアクション");
Line();
Line("| ID | 名称 | 区分 | 形状 / 発生位置 | 不明な項目 |");
Line("|---:|---|---|---|---|");
foreach (var e in entries.Where(e => e.Area.Category != AreaCategory.Classified)) Line($"| {e.Id} | {e.NameJa} | {e.Area.Category} | {e.Area.Primary.Shape} / {e.Area.Primary.Origin} | {string.Join(", ", e.Area.Effects.SelectMany(x => x.MissingFields).Distinct())} |");
Line();
Line("## 説明文との照合");
Line();
Line($"説明文の定型文言から読み取れる形状・発生位置と、主効果の分類が一致: {confirmed} 件。要確認: {mismatches.Count} 件。");
Line();
foreach (var m in mismatches) Line($"- {m}");
Line();
Line("## 補正データの検査");
Line();
Line($"補正データ {corrections.Actions.Count} アクション。問題: {problems.Count} 件。");
Line();
foreach (var p in problems) Line($"- {p}");
File.WriteAllText(Path.Combine(args[0], $"action_areas_summary_{shortVersion}.md"), md.ToString().TrimEnd('\n') + "\n");

Console.WriteLine($"対象 {entries.Count} 件、説明文と一致 {confirmed} 件、要確認 {mismatches.Count} 件、補正の問題 {problems.Count} 件");
return problems.Count == 0 ? 0 : 1;

static (AreaShape Shape, EffectOrigin[] Origins)? ExpectedFromText(string text)
{
    // 最初に出てくる文言を主効果とみなす。
    (string Pattern, AreaShape Shape, EffectOrigin[] Origins)[] rules =
    [
        ("対象に向かって[^/。]*扇範囲", AreaShape.Cone, [EffectOrigin.SelfTowardTarget]),
        ("対象に向かって[^/。]*直線範囲", AreaShape.Rectangle, [EffectOrigin.SelfTowardTarget]),
        ("自身の(前方|前方から側面)[^/。]*扇範囲", AreaShape.Cone, [EffectOrigin.SelfFront]),
        ("自身の前方[^/。]*直線範囲", AreaShape.Rectangle, [EffectOrigin.SelfFront]),
        ("自身の後方扇範囲", AreaShape.Cone, [EffectOrigin.SelfBack]),
        ("対象(とその|の)周囲|対象を中心に", AreaShape.Circle, [EffectOrigin.Target]),
        ("自身(の|と)周囲", AreaShape.Circle, [EffectOrigin.Self]),
        ("指定した地面", AreaShape.Circle, [EffectOrigin.Ground, EffectOrigin.PetOrObject]),
        ("自身の足元|自身を中心にダメージエリア", AreaShape.Circle, [EffectOrigin.SelfPlaced]),
    ];
    return rules.Select(r => (Match: Regex.Match(text, r.Pattern), r.Shape, r.Origins))
        .Where(x => x.Match.Success)
        .OrderBy(x => x.Match.Index)
        .Select(x => ((AreaShape, EffectOrigin[])?)(x.Shape, x.Origins))
        .FirstOrDefault();
}

internal sealed record Entry(uint Id, string NameJa, string NameEn, string Kind, byte ClassJobLevel, IReadOnlyList<uint> Jobs, ActionAreaInfo Area);
