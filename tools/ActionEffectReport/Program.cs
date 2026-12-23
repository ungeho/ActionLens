// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Potency;
using ActionLens.Core.Timing;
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
var shortVersion = string.Join('.', version.Split('.').Take(3));

// 対象アクションの選び方を二重に持たないよう、tools/ActionAreaReport の出力をそのまま使う。
var areaPath = Path.Combine(args[0], $"action_areas_{shortVersion}.json");
if (!File.Exists(areaPath))
{
    Console.Error.WriteLine($"{areaPath} がない。先に tools/ActionAreaReport を実行する。");
    return 2;
}

var ja = game.GetExcelSheet<LuminaAction>(Language.Japanese)!;
var en = game.GetExcelSheet<LuminaAction>(Language.English)!;
var textEn = game.GetExcelSheet<ActionTransient>(Language.English)!;
var jobNames = game.GetExcelSheet<ClassJob>(Language.Japanese)!.ToDictionary(j => (int)j.RowId, j => j.Name.ExtractText());

// プラグイン本体のカタログと同じ読み取り方をする。
var catalog = new Catalog(id => en.GetRowOrDefault(id) is { } a
    ? new ActionFacts(id, a.Name.ExtractText(), textEn.GetRow(id).Description.ToMacroString(), a.ClassJobLevel, a.Cast100ms, a.Recast100ms,
        a.CooldownGroup, a.UnlockLink.RowId, new RawActionData(id, a.CastType, a.Range, a.EffectRange, a.XAxisModifier,
            a.TargetArea, a.CanTargetSelf, a.CanTargetParty, a.CanTargetHostile, a.IsPvP), a.AdditionalCooldownGroup, a.MaxCharges)
    : null);
var output = new ReportOutput(args[0], shortVersion, game);
var areas = new AreaResolver(CorrectionSet.LoadEmbedded());
var map = RangeEffectMap.LoadEmbedded();
var potencies = new PotencyRepository(catalog);
var resolver = new RangeEffectResolver(map, areas, potencies);
var problems = map.Issues.ToList();

ActionEffects Resolve(uint id, int job, int level) => resolver.Resolve(
    areas.Resolve(catalog.Find(id)!.Area, level), potencies.Get(id, job, level));

var entries = new List<Entry>();
var changes = new List<string>();
foreach (var e in JsonDocument.Parse(File.ReadAllText(areaPath)).RootElement.GetProperty("actions").EnumerateArray())
{
    var id = e.GetProperty("id").GetUInt32();
    var jobs = e.GetProperty("jobs").EnumerateArray().Select(j => j.GetInt32()).ToList();
    jobs.ForEach(job => output.AddEvaluated(catalog.Find(id)!.EnglishDescription, job));
    var name = ja.GetRow(id).Name.ExtractText();
    entries.Add(new Entry(id, name, catalog.Find(id)!.EnglishName, jobs, Resolve(id, jobs[^1], Level)));

    // ジョブやレベルで色が変わるものを記録する。
    foreach (var job in jobs)
    {
        string? previous = null;
        foreach (var level in Enumerable.Range(1, Level).Where(l => l >= catalog.Find(id)!.RequiredLevel))
        {
            var current = string.Join(", ", Describe(Resolve(id, job, level)));
            if (previous != null && current != previous)
            {
                changes.Add($"| {id} | {name} | {jobNames[job]} | {level} | {previous} | {current} |");
            }

            previous = current;
        }
    }
}

static IEnumerable<string> Describe(ActionEffects effects) => effects.FollowUp is { } followUp
    ? [$"{followUp.Relation}={string.Join("+", followUp.Categories)}", .. effects.Ranges.Where(r => r.Effects.Count > 0).Select(r => $"{r.Key}={string.Join("+", r.Categories)}")]
    : effects.Ranges.Select(r => $"{r.Key}={string.Join("+", r.Categories)}");

// 対応データの名称と根拠を確かめる。
foreach (var mapping in map.Mappings)
{
    var label = $"{mapping.ActionId} {mapping.NameJa}";
    if (entries.Find(e => e.Id == mapping.ActionId) is not { } entry || entry.NameJa != mapping.NameJa || entry.NameEn != mapping.NameEn)
    {
        problems.Add($"{label}: 名称がゲームデータと一致しない");
        continue;
    }

    var keys = areas.Resolve(catalog.Find(mapping.ActionId)!.Area, Level).Effects.Select(e => e.Key);
    if (!mapping.Ranges.Select(r => r.Key).Order().SequenceEqual(keys.Order()))
    {
        problems.Add($"{label}: 範囲のキーが範囲の解析結果と一致しない");
    }

    var evidence = Detect(mapping.RelatedActionId ?? mapping.ActionId);
    foreach (var kind in mapping.Ranges.SelectMany(r => r.Kinds)
        .Select(k => k == EffectKind.EnmityGenerationRelease ? EffectKind.EnmityGenerationUp : k).Where(k => evidence.All(d => d.Kind != k)))
    {
        problems.Add($"{label}: {kind} が根拠の説明文から見つからない");
    }
}

foreach (var mapping in map.IntentionallyPlain.Concat(map.PetMovements))
{
    if (entries.Find(e => e.Id == mapping.ActionId) is not { } entry || entry.NameJa != mapping.NameJa || entry.NameEn != mapping.NameEn)
    {
        problems.Add($"{mapping.ActionId} {mapping.NameJa}: 名称がゲームデータと一致しない");
    }
}

foreach (var mapping in map.FollowUps)
{
    var label = $"{mapping.ActionId} {mapping.NameJa}";
    if (entries.Find(e => e.Id == mapping.ActionId) is not { } entry || entry.NameJa != mapping.NameJa || entry.NameEn != mapping.NameEn)
    {
        problems.Add($"{label}: 名称がゲームデータと一致しない");
        continue;
    }

    // どの後続アクションも、いずれかのレベルの説明文に根拠があること。
    var profiles = Enumerable.Range(1, Level).Select(l => potencies.Get(mapping.ActionId, entry.Jobs[^1], l)!).ToList();
    foreach (var target in mapping.Targets)
    {
        if (entries.All(e => e.Id != target.ActionId) || !profiles.Any(p => RangeEffectResolver.MentionsEvidence(p, target.Evidence)))
        {
            problems.Add($"{label}: 後続アクション {target.ActionId} の根拠「{target.Evidence}」が見つからない");
            continue;
        }

        var followUp = catalog.Find(target.ActionId)!;
        var status = target.Evidence.Replace(" Effect", "", StringComparison.Ordinal);
        if (!target.Evidence.Contains(followUp.EnglishName, StringComparison.OrdinalIgnoreCase)
            && !Enumerable.Range(1, Level).Any(l => RangeEffectResolver.MentionsEvidence(potencies.Get(target.ActionId, entry.Jobs[^1], l)!, status)))
        {
            problems.Add($"{label}: 根拠「{target.Evidence}」が、後続アクション {target.ActionId} の名称にも説明文にもない");
        }
    }

    if (entry.Effects.FollowUp == null)
    {
        problems.Add($"{label}: レベル {Level} で、後続アクションの効果が見つからない");
    }
}

IReadOnlyList<DetectedEffect> Detect(uint id) =>
    EffectClassifier.Detect(potencies.Get(id, entries.Find(e => e.Id == id)!.Jobs[^1], Level)!);

var compact = new JsonSerializerOptions(ActionDiagnostics.JsonOptions) { WriteIndented = false };
string Json(IEnumerable<object> actions) =>
    $"{{\"schemaVersion\":2,\"gameVersion\":\"{version}\",\"actions\":[\n{string.Join(",\n", actions.Select(a => JsonSerializer.Serialize(a, compact)))}\n]}}\n";
void WriteJson(string name, IEnumerable<object> actions) => output.Write($"{name}_{shortVersion}.json", Json(actions));

// 公式の説明文そのものを含むので、リポジトリには入れない。
void WriteSource(string name, IEnumerable<object> actions) => output.WriteLocal($"{name}_{shortVersion}.json", Json(actions));

WriteJson("action_effects", entries.Select(e => (object)new
{
    id = e.Id, nameJa = e.NameJa, nameEn = e.NameEn, jobs = e.Jobs, level = Level,
    ranges = e.Effects.Ranges,
    followUp = e.Effects.FollowUp,
    movement = e.Effects.Movement,
    supplements = e.Effects.Supplements ?? [],
    detected = e.Effects.Detected.Select(d => new { kind = d.Kind, tier = d.Tier, recipient = d.Recipient, isConditional = d.IsConditional, trigger = d.Trigger }),
}));

// 自動テストが、ゲームなしで代表的なアクションの分類を再現するための元データ。白魔道士は whm_potency_source にある。
uint[] samples =
[
    9, 22, 27, 30, 40, 44, 65, 69, 83, 86, 155, 158, 185, 188, 805, 2241, 2270, 2876, 3557, 3561, 3569, 3573, 3585, 3587, 3613, 3632, 7385, 7389,
    7396, 7405, 7418, 7427, 7433, 7436, 7439, 7520, 7531, 7535, 7538, 7540, 7548, 7549, 7553, 7554, 7557, 7559, 7562, 7568, 7867, 8324, 11388,
    11417, 11418, 11420, 11421, 15997, 16003, 16004, 16012, 16015, 16160, 16464, 18302, 18322, 23273, 24283, 24290, 24291, 24293, 24298, 24302, 24303,
    24308, 24310, 24314, 24318, 24379, 24387, 24404, 25805, 25822, 25857, 25868, 25874, 25880, 34577, 34675, 34681, 34684, 36958, 36988, 37032, 37034, 24292,
    52, 3625, 7390, 7430, 7495, 16000, 24309, 36928, 36931, 7391, 7392, 7414, 7403, 16001, 16013, 15991, 16009, 16463, 16465, 16517, 16545, 16548, 24401, 25831, 16514, 16515, 34674, 34678, 35348,
    43, 92, 94, 112, 2262, 3549, 3550, 3629, 3638, 7419, 7493, 7506, 7515, 7533, 7537, 7571, 11401, 11409, 11424, 16010, 16152, 16478, 17206, 18307, 24295, 24402, 24403,
    25753, 25762, 25835, 32065, 32067, 36924, 36926, 37008, 37017, 37019, 37020, 37021, 37023, 37024, 37025, 37026, 37027, 37028, 44893, 44897, 44898, 46750, 48, 166, 7546, 11389,
    15, 42, 3541, 3612, 3641, 7434, 7542, 16139, 16457, 16559, 23272, 24305, 25862, 25873, 36962, 37011,
    24285, 24294, 24385, 44886, 44896, 44899, 11412, 46751,
];
WriteSource("effect_samples_source", samples.Select(id => entries.Find(e => e.Id == id)!).Select(e => (object)new
{
    nameJa = e.NameJa, job = e.Jobs[^1], facts = catalog.Find(e.Id),
}));

var md = new StringBuilder();
void Line(string s = "") => md.Append(s).Append('\n');
string Colors(IEnumerable<EffectCategory> categories) => string.Join("+", categories);
string Assigned(RangeEffect range) => string.Join("、", range.Effects.Select(e => $"{e.Kind}→{e.Recipient}{(e.IsRadiusUnverified ? "(半径は未検証)" : "")}"));
string Names(IEnumerable<Entry> list) => string.Join("、", list.Select(e => $"{e.NameJa}({e.Id})"));
var ranges = entries.SelectMany(e => e.Effects.Ranges.Select(r => (Entry: e, Range: r))).ToList();
var categories = Enum.GetValues<EffectCategory>();
Line($"# 効果の分類の集計({version})");
Line();
Line("`tools/ActionEffectReport` が生成する。手で編集しない。有効レベル100の英語の説明文による。");
Line();
Line($"アクション {entries.Count} 件、範囲 {ranges.Count} 件。");
Line();
Line("## 範囲ごとの分類");
Line();
Line("複数の分類の効果が及ぶ範囲は、それぞれの分類に数える。");
Line();
Line("| 分類 | 範囲の数 | うち、この分類だけ |");
Line("|---|---:|---:|");
foreach (var category in categories)
{
    Line($"| {category} | {ranges.Count(r => r.Range.Categories.Contains(category))} | {ranges.Count(r => r.Range.Categories is [var only] && only == category)} |");
}

Line();
Line("| 1つの範囲の分類の数 | 範囲の数 |");
Line("|---:|---:|");
foreach (var g in ranges.GroupBy(r => r.Range.Categories.Count).OrderBy(g => g.Key))
{
    Line($"| {g.Key} | {g.Count()} |");
}

Line();
Line("| 決め方 | 範囲の数 |");
Line("|---|---:|");
foreach (var basis in Enum.GetValues<RangeEffectBasis>())
{
    Line($"| {basis} | {ranges.Count(r => r.Range.Basis == basis)} |");
}

Line();
Line("## ジョブ別");
Line();
Line("複数のジョブで使うものは、それぞれのジョブに数える。");
Line();
Line($"| ID | ジョブ | 範囲 | {string.Join(" | ", categories)} | 複合 | FollowUp |");
Line($"|---:|---|---:|{string.Concat(categories.Select(_ => "---:|"))}---:|---:|");
foreach (var job in entries.SelectMany(e => e.Jobs).Distinct().Order())
{
    var set = ranges.Where(r => r.Entry.Jobs.Contains(job)).Select(r => r.Range).ToList();
    Line($"| {job} | {jobNames[job]} | {set.Count} | {string.Join(" | ", categories.Select(c => set.Count(r => r.Categories.Contains(c))))} "
        + $"| {set.Count(r => r.Categories.Count > 1)} | {set.Count(r => r.Basis == RangeEffectBasis.FollowUp)} |");
}

Line();
Line("## 効果の種類");
Line();
Line("| 種類 | 分類 | 範囲の数 | 例 |");
Line("|---|---|---:|---|");
foreach (var g in ranges.SelectMany(r => r.Range.Effects.Select(e => e.Kind).Distinct().Select(k => (r.Entry, Kind: k))).GroupBy(x => x.Kind).OrderBy(g => g.Key))
{
    Line($"| {g.Key} | {EffectCategories.Of(g.Key)} | {g.Count()} | {g.First().Entry.NameJa} ({g.First().Entry.Id}) |");
}

Line();
Line("## 複合効果");
Line();
Line("同じ範囲に、違う分類の効果が及ぶもの。「→」の後は、効果を受ける側。");
Line();
Line("| ID | 名称 | 範囲 | 分類 | 効果 |");
Line("|---:|---|---|---|---|");
foreach (var (entry, range) in ranges.Where(r => r.Range.Categories.Count > 1))
{
    Line($"| {entry.Id} | {entry.NameJa} | {range.Key} | {Colors(range.Categories)} | {Assigned(range)} |");
}

Line();
Line("## 対応データによるもの");
Line();
Line("| ID | 名称 | 範囲 | 分類 | 効果 | 根拠 |");
Line("|---:|---|---|---|---|---|");
foreach (var (entry, range) in ranges.Where(r => r.Range.Basis == RangeEffectBasis.Mapped))
{
    Line($"| {entry.Id} | {entry.NameJa} | {range.Key} | {Colors(range.Categories)} | {Assigned(range)} | {map.Find(entry.Id)!.Reason} |");
}

Line();
Line("## 別のアクションを通じて効果が出るもの");
Line();
Line("使った時点で自身に出る効果があるもの(原初の解放)は、「範囲ごとの分類」にも数える。「条件付き」は、後続の命中時などに出る、このアクション自身の効果。Enables は後のアクションを変化させるもの、Becomes は自身が別のアクションになるもの。");
Line();
Line("| ID | 名称 | 関係 | 分類 | 種類 | 後続・変化先 |");
Line("|---:|---|---|---|---|---|");
foreach (var e in entries.Where(e => e.Effects.FollowUp != null))
{
    var followUp = e.Effects.FollowUp!;
    Line($"| {e.Id} | {e.NameJa} | {followUp.Relation} | {Colors(followUp.Categories)} | {string.Join("、", followUp.Kinds)}{(followUp.ConditionalKinds.Count > 0 ? $"、条件付き: {string.Join("、", followUp.ConditionalKinds)}" : "")} | {Names(followUp.ActionIds.Select(id => entries.Find(x => x.Id == id)!))} |");
}

Line();
Line("## 条件付きの効果しかないもの");
Line();
Line("| ID | 名称 | 分類 | 効果 |");
Line("|---:|---|---|---|");
foreach (var (entry, range) in ranges.Where(r => r.Range.Basis == RangeEffectBasis.ConditionalOnly))
{
    Line($"| {entry.Id} | {entry.NameJa} | {Colors(range.Categories)} | {Assigned(range)} |");
}

Line();
Line("## MP と固有リソース");
Line();
Line("MP の回復と消費軽減は「回復・維持支援」、固有リソースの獲得は色なし。攻撃などに付く本人だけの効果は含まない。準備アクションが使った時点で獲得するリソースは含む。");
Line();
Line("| 種類 | 条件 | アクション |");
Line("|---|---|---|");
foreach (var kind in new[] { EffectKind.MpRestore, EffectKind.MpCostDown, EffectKind.ResourceGain })
{
    var direct = ranges.Where(r => r.Range.Effects.Any(e => e.Kind == kind)).ToLookup(r => r.Range.Basis == RangeEffectBasis.ConditionalOnly, r => r.Entry);
    Line($"| {kind} | なし | {Names(direct[false].Concat(entries.Where(e => e.Effects.FollowUp != null && e.Effects.Detected.Any(d => d.Kind == kind && !d.IsConditional))))} |");
    Line($"| {kind} | 条件付き | {Names(direct[true].Concat(entries.Where(e => e.Effects.FollowUp?.ConditionalKinds.Contains(kind) == true)))} |");
}

Line();
Line("## 移動");
Line();
Line("距離は、移動距離として説明文に書かれた値。射程ではない。「攻撃」は、攻撃と一緒に移動するもの。");
Line();
Line("| ID | 名称 | 方式 | 距離 | 攻撃 | 根拠 |");
Line("|---:|---|---|---:|---|---|");
foreach (var e in entries.Where(e => e.Effects.Movement != null).OrderBy(e => e.Effects.Movement!.Kind))
{
    var m = e.Effects.Movement!;
    Line($"| {e.Id} | {e.NameJa} | {m.Kind} | {m.Distance?.ToString() ?? "-"} | {(m.WithAttack ? "あり" : "")} | {m.SourceText.Split(". ")[0]} |");
}

Line();
Line("## 敵視と、専用の記号で示す防御効果");
Line();
Line("| 種類 | 条件 | アクション |");
Line("|---|---|---|");
foreach (var kind in Enum.GetValues<EffectKind>().Where(k => EffectCategories.IsEnmity(k) || EffectCategories.IsResistance(k) || k is EffectKind.Invulnerability or EffectKind.DeathPrevention))
{
    foreach (var g in ranges.Where(r => r.Range.Effects.Any(e => e.Kind == kind)).GroupBy(r => r.Range.Basis == RangeEffectBasis.ConditionalOnly).OrderBy(g => g.Key))
    {
        Line($"| {kind} | {(g.Key ? "条件付き" : "なし")} | {Names(g.Select(r => r.Entry))} |");
    }
}

Line();
Line("## 意図して専用の表示を付けないもの");
Line();
Line("性質は分かっているので、未分類には含めない。図形は灰色のまま。");
Line();
Line("| ID | 名称 | 理由 |");
Line("|---:|---|---|");
foreach (var mapping in map.IntentionallyPlain)
{
    Line($"| {mapping.ActionId} | {mapping.NameJa} | {mapping.Reason} |");
}

Line();
Line("## 未分類");
Line();
Line("移動と敵視の専用図形があるものは除く。");
Line();
Line("効果は見つかったが、どの分類にも当てはまらないもの。");
Line();
Line(Names(ranges.Where(r => r.Range.Categories[0] == EffectCategory.Unknown && r.Range.Effects.Count > 0
    && r.Entry.Effects.Movement == null && !r.Range.Effects.Any(e => EffectCategories.IsEnmity(e.Kind))).Select(r => r.Entry)));
Line();
Line("説明文から、範囲に及ぶ効果が見つからないもの。理由は B-3 の文書を参照。");
Line();
Line(Names(ranges.Where(r => (r.Range.Basis is RangeEffectBasis.NoEffect or RangeEffectBasis.NoDescription or RangeEffectBasis.Unmapped)
    && r.Entry.Effects.Movement == null).Select(r => r.Entry)));
Line();
Line("## 範囲に割り当てなかった効果");
Line();
Line("見つけたが、図形の色に出さないもの。分類が、範囲の分類に含まれないものだけを挙げる。");
Line();
Line("| ID | 名称 | 範囲の分類 | 割り当てなかった効果と理由 |");
Line("|---:|---|---|---|");
foreach (var (entry, range) in ranges)
{
    var hidden = range.Excluded.Where(x => EffectCategories.Of(x.Kind) != EffectCategory.Unknown && !range.Categories.Contains(EffectCategories.Of(x.Kind))).ToList();
    if (hidden.Count > 0)
    {
        Line($"| {entry.Id} | {entry.NameJa} | {Colors(range.Categories)} | {string.Join("、", hidden.Select(x => $"{x.Kind}:{x.Reason}"))} |");
    }
}

Line();
Line("## 付随効果");
Line();
Line("主な範囲には含めず、小さな記号で示す HP と MP の回復、バリア。Combo はコンボの成立時、Delayed は効果時間の終了時など、Conditional はそのほかの条件。");
Line();
Line("| ID | 名称 | 範囲の分類 | 付随効果(相手、いつ出るか) |");
Line("|---:|---|---|---|");
foreach (var entry in entries.Where(e => e.Effects.Supplements is { Count: > 0 }))
{
    Line($"| {entry.Id} | {entry.NameJa} | {string.Join(" / ", entry.Effects.Ranges.Select(r => Colors(r.Categories)))} | "
        + $"{string.Join("、", entry.Effects.Supplements!.Select(s => $"{s.Kind}→{s.Recipient}({s.Trigger})"))} |");
}

Line();
Line("### 主な範囲の効果のうち、使ったときには出ない回復とバリア");
Line();
Line("| ID | 名称 | 効果 |");
Line("|---:|---|---|");
foreach (var (entry, range) in ranges.Where(r => r.Range.Effects.Any(e => e.Trigger != EffectTrigger.OnUse)))
{
    Line($"| {entry.Id} | {entry.NameJa} | {string.Join("、", range.Effects.Where(e => e.Trigger != EffectTrigger.OnUse).Select(e => $"{e.Kind}→{e.Recipient}({e.Trigger})"))} |");
}

Line();
Line("## ジョブ・レベルによる変化");
Line();
Line("全ジョブの、習得レベル以上のすべてのレベルを比べた。");
Line();
Line("| ID | 名称 | ジョブ | 変わるレベル | 前 | 後 |");
Line("|---:|---|---|---:|---|---|");
foreach (var change in changes)
{
    Line(change);
}

output.Write($"action_effects_summary_{shortVersion}.md", md.ToString());
WriteDelayPriorities();
foreach (var problem in problems)
{
    Console.Error.WriteLine(problem);
}

Console.WriteLine($"{entries.Count} 件、問題 {problems.Count} 件");
return problems.Count == 0 ? 0 : 1;

// 効果適用遅延を標準で表示する技と、その根拠。
void WriteDelayPriorities()
{
    var set = DelayPrioritySet.LoadEmbedded();
    var delays = ApplicationDelaySet.LoadEmbedded();
    problems.AddRange(set.Issues.Concat(delays.Issues));
    foreach (var item in set.Entries)
    {
        if (entries.Find(e => e.Id == item.ActionId) is not { } entry || entry.NameJa != item.NameJa || entry.NameEn != item.NameEn
            || !catalog.Find(item.ActionId)!.EnglishDescription.Contains(item.Evidence, StringComparison.Ordinal))
        {
            problems.Add($"{item.ActionId} {item.NameJa}: 名称か根拠の文言がゲームデータと一致しない");
        }
    }

    DelayPriority Classify(Entry e, int job, int level) => set.Classify(e.Id, potencies.Get(e.Id, job, level));
    var rows = entries.Select(e => (Entry: e, Priority: Classify(e, e.Jobs[^1], Level), Delay: delays.Resolve(areas.Resolve(catalog.Find(e.Id)!.Area, Level), version))).ToList();
    WriteJson("delay_priority", rows.Where(r => r.Priority.IsImportant || r.Delay.Status == DelayAdoption.Adopted).Select(r => (object)new
    {
        id = r.Entry.Id, nameJa = r.Entry.NameJa, jobs = r.Entry.Jobs, level = Level, isImportant = r.Priority.IsImportant,
        delayStatus = r.Delay.Status, medianMs = r.Delay.Data?.MedianMs, reasons = r.Priority.Reasons,
        hasUnverifiedEffectTimes = r.Priority.HasUnverifiedEffectTimes,
    }));

    md.Clear();
    var important = rows.Where(r => r.Priority.IsImportant).ToList();
    var adopted = rows.Where(r => r.Delay.Status == DelayAdoption.Adopted).ToList();
    Line($"# 効果適用遅延を標準で表示する技({version})");
    Line();
    Line("`tools/ActionEffectReport` が生成する。手で編集しない。有効レベル100の英語の説明文による。");
    Line();
    Line($"- 分類で対象になる技: {important.Count} 件");
    Line($"- そのうち、遅延の固定値があり、設定「重要な技のみ」で表示する技: {important.Count(r => r.Delay.Status == DelayAdoption.Adopted)} 件");
    Line($"- 遅延の固定値がある技: {adopted.Count} 件");
    Line();
    Line("遅延は EffectResult までの1つの値。「個々の時刻」が「未確認」の技は、ほかの効果もあり、バリアや軽減がそれぞれ付く時刻は分からない。");
    Line();
    Line("## 標準で表示する技");
    Line();
    Line("| ID | 名称 | ジョブ | 遅延 | 分類 | 根拠 | ほかの効果 | 個々の時刻 |");
    Line("|---:|---|---|---:|---|---|---|---|");
    foreach (var r in important.Where(r => r.Delay.Status == DelayAdoption.Adopted))
    {
        Line($"| {r.Entry.Id} | {r.Entry.NameJa} | {Jobs(r.Entry)} | {r.Delay.Data!.MedianMs / 1000:0.00}秒 | {Reasons(r.Priority)} | {Evidence(r.Priority)} | {Others(r.Entry)} | {(r.Priority.HasUnverifiedEffectTimes ? "未確認" : "")} |");
    }

    Line();
    Line("## 対象だが、固定値がないので表示しない技");
    Line();
    Line("値は推定しない。測定して採用条件を満たせば、分類を変えなくても表示の対象になる。");
    Line();
    Line("| ID | 名称 | ジョブ | 値がない理由 | 分類 | 根拠 |");
    Line("|---:|---|---|---|---|---|");
    foreach (var r in important.Where(r => r.Delay.Status != DelayAdoption.Adopted))
    {
        Line($"| {r.Entry.Id} | {r.Entry.NameJa} | {Jobs(r.Entry)} | {r.Delay.Status} | {Reasons(r.Priority)} | {Evidence(r.Priority)} |");
    }

    Line();
    Line("## 防御に関わるが、対象にしない技");
    Line();
    Line("ダメージそのものを減らす、または防ぐ効果ではないもの。最大HPの上昇、かばう、回避など。");
    Line();
    Line("| ID | 名称 | ジョブ | 遅延 | 効果 |");
    Line("|---:|---|---|---|---|");
    EffectKind[] related = [EffectKind.MaximumHpUp, EffectKind.Cover, EffectKind.AvoidanceUp, EffectKind.KnockbackImmunity];
    foreach (var r in rows.Where(r => !r.Priority.IsImportant && r.Entry.Effects.Detected.Any(d => related.Contains(d.Kind))))
    {
        Line($"| {r.Entry.Id} | {r.Entry.NameJa} | {Jobs(r.Entry)} | {r.Delay.Status} | {Others(r.Entry)} |");
    }

    Line();
    Line("## 検出漏れの確認");
    Line();
    Line("対象にならなかったが、説明文に、軽減・バリア・無敵で使う語がある技。内容は人が確かめる。");
    Line();
    Line("| ID | 名称 | 遅延 | 該当する文 |");
    Line("|---:|---|---|---|");
    foreach (var r in rows.Where(r => !r.Priority.IsImportant))
    {
        var found = potencies.Get(r.Entry.Id, r.Entry.Jobs[^1], Level)!.Lines.Select(l => l.Text)
            .Where(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"damage taken|barrier|damage dealt|impervious|vulnerability|absorb|nullif|invulnerab|mitigat|[Bb]lock|suffer|damage reduction", System.Text.RegularExpressions.RegexOptions.None)).ToList();
        if (found.Count > 0)
        {
            Line($"| {r.Entry.Id} | {r.Entry.NameJa} | {r.Delay.Status} | {string.Join(" / ", found)} |");
        }
    }

    Line();
    Line("## 固定値があるが、標準では表示しない技");
    Line();
    Line("設定「測定済みの全アクション」、開発者表示、診断JSON では確認できる。");
    Line();
    Line(Names(adopted.Where(r => !r.Priority.IsImportant).Select(r => r.Entry)));
    Line();
    Line("## レベルで対象かどうかが変わる技");
    Line();
    Line("| ID | 名称 | ジョブ | 対象になるレベル |");
    Line("|---:|---|---|---|");
    foreach (var r in rows)
    {
        foreach (var job in r.Entry.Jobs)
        {
            var levels = Enumerable.Range(1, Level).Where(l => l >= catalog.Find(r.Entry.Id)!.RequiredLevel).ToLookup(l => Classify(r.Entry, job, l).IsImportant);
            if (levels[true].Any() && levels[false].Any())
            {
                Line($"| {r.Entry.Id} | {r.Entry.NameJa} | {jobNames[job]} | {levels[true].Min()}〜{levels[true].Max()} |");
            }
        }
    }

    output.Write($"delay_priority_{shortVersion}.md", md.ToString());

    string Jobs(Entry e) => string.Join("、", e.Jobs.Select(j => jobNames[j]));
    string Reasons(DelayPriority p) => string.Join("、", p.Reasons
        .Select(r => $"{r.Category}{(r.Kind == null ? "(ID指定)" : r.Kind == EffectKind.DeathPrevention ? "(DeathPrevention)" : "")}{(r.IsConditional ? "(条件付き)" : "")}").Distinct());
    string Evidence(DelayPriority p) => string.Join(" / ", p.Reasons.Select(r => r.Evidence).Distinct());
    string Others(Entry e) => string.Join("、", e.Effects.Detected.Where(d => DelayPrioritySet.Of(d.Kind) == null).Select(d => d.Kind).Distinct());
}

internal sealed record Entry(uint Id, string NameJa, string NameEn, IReadOnlyList<int> Jobs, ActionEffects Effects);

internal sealed class Catalog(Func<uint, ActionFacts?> load) : IActionCatalog
{
    private readonly Dictionary<uint, ActionFacts?> cache = [];

    public ActionFacts? Find(uint actionId)
    {
        if (!cache.TryGetValue(actionId, out var facts))
        {
            cache[actionId] = facts = load(actionId);
        }

        return facts;
    }
}
