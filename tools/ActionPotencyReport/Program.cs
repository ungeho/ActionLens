// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Sustained;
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
const int WhiteMage = 24;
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
var textJa = game.GetExcelSheet<ActionTransient>(Language.Japanese)!;
var textEn = game.GetExcelSheet<ActionTransient>(Language.English)!;
var jobNames = game.GetExcelSheet<ClassJob>(Language.Japanese)!.ToDictionary(j => (int)j.RowId, j => j.Name.ExtractText());
string Name(uint id) => ja.GetRow(id).Name.ExtractText();

var catalog = new Catalog(id => en.GetRowOrDefault(id) is { } a
    ? new ActionFacts(id, a.Name.ExtractText(), textEn.GetRow(id).Description.ToMacroString(), a.ClassJobLevel, a.Cast100ms, a.Recast100ms,
        a.CooldownGroup, a.UnlockLink.RowId, new RawActionData(id, a.CastType, a.Range, a.EffectRange, a.XAxisModifier,
            a.TargetArea, a.CanTargetSelf, a.CanTargetParty, a.CanTargetHostile, a.IsPvP), a.AdditionalCooldownGroup, a.MaxCharges)
    : null);
var output = new ReportOutput(args[0], shortVersion, game);
var hitTotals = HitTotalSet.LoadEmbedded();
var repository = new PotencyRepository(catalog, hitTotals);
var problems = new List<string>();
var entries = new List<Entry>();

foreach (var e in JsonDocument.Parse(File.ReadAllText(areaPath)).RootElement.GetProperty("actions").EnumerateArray())
{
    var id = e.GetProperty("id").GetUInt32();
    var jobs = e.GetProperty("jobs").EnumerateArray().Select(j => j.GetInt32()).ToList();
    var japanese = textJa.GetRow(id).Description.ToMacroString();
    var profile = repository.Get(id, jobs[^1], Level)!;
    foreach (var job in jobs)
    {
        output.AddEvaluated(catalog.Find(id)!.EnglishDescription, job);
        output.AddEvaluated(japanese, job);
    }

    entries.Add(new Entry(
        id, Name(id), catalog.Find(id)!.EnglishName, e.GetProperty("kind").GetString()!, jobs, catalog.Find(id)!.UnlockLink, profile,
        CrossLanguageCheck.Compare(profile, japanese)));

    // すべてのジョブと、習得レベル以上のすべてのレベルで、日英の数値を照合する。
    foreach (var job in jobs)
    {
        foreach (var level in Enumerable.Range(1, Level).Where(l => l >= catalog.Find(id)!.RequiredLevel))
        {
            var p = repository.Get(id, job, level)!;
            if (p.Status is PotencyStatus.Parsed or PotencyStatus.NoPotency && CrossLanguageCheck.Compare(p, japanese) is [var first, ..])
            {
                problems.Add($"{id} {Name(id)} (ジョブ{job}, Lv{level}): {first}");
                break;
            }
        }
    }
}

output.WriteOfficialTexts();
var rules = ComparisonRuleSet.LoadEmbedded();
problems.AddRange(rules.Issues);
problems.AddRange(hitTotals.Issues);
var areas = new AreaResolver(CorrectionSet.LoadEmbedded());
var comboRules = ComboRuleSet.LoadEmbedded();
var comboEngine = new ComboEngine(comboRules, repository, areas, new SustainedResolver(SustainedEffectSet.LoadEmbedded()));
var engine = new ComparisonEngine(rules, repository, areas, new SustainedResolver(SustainedEffectSet.LoadEmbedded()), comboEngine);
var relativeRules = RelativeRuleSet.LoadEmbedded();
problems.AddRange(relativeRules.Issues);
var relativeEngine = new RelativePotencyEngine(relativeRules, repository, areas, new SustainedResolver(SustainedEffectSet.LoadEmbedded()), comboEngine);

// 単体・範囲の比較。根拠を、消費の列とリキャストグループで照合する。
var traitNames = game.GetExcelSheet<Trait>(Language.Japanese)!;
var recastTraits = game.GetExcelSheet<TraitTransient>(Language.English)!
    .Select(t => (t.RowId, Match: Regex.Match(t.Description.ExtractText(), @"^Reduces (?<names>.+?) recast timer? to (?<s>\d+) seconds")))
    .Where(t => t.Match.Success && traitNames.GetRow(t.RowId).ClassJob.RowId != 0)
    .Select(t => new RecastTrait(
        t.RowId, traitNames.GetRow(t.RowId).Name.ExtractText(), traitNames.GetRow(t.RowId).Level,
        t.Match.Groups["names"].Value.Split(" and "), int.Parse(t.Match.Groups["s"].Value)))
    .ToList();
var comparisonReport = new ComparisonReport(
    rules, engine, repository, areas, Name,
    id => en.GetRow(id) is var a ? new ActionCost((int)a.PrimaryCostType, a.PrimaryCostValue, (int)a.SecondaryCostType, (int)a.SecondaryCostValue.RowId) : null!,
    jobNames, version, hitTotals, recastTraits);
output.Write($"comparison_summary_{shortVersion}.md", comparisonReport.Run(entries));
problems.AddRange(comparisonReport.Problems);

// 通常の範囲攻撃を 1.00 とした相対威力。
// 範囲攻撃(減衰があるか、範囲の形が単体でない技)で、直接ダメージか継続ダメージのあるもの。分類の漏れを確認する。
IReadOnlyList<(int Job, uint Id)> AreaAttacks() => [.. entries
    .SelectMany(e => e.Jobs.Select(j => (Job: j, e.Id)))
    .Where(x => Enumerable.Range(1, Level).Any(level => repository.Get(x.Id, x.Job, level) is { } p
        && p.Components.Where(c => c.Kind is PotencyKind.Damage or PotencyKind.DamageOverTime).ToList() is { Count: > 0 } damage
        && (damage.Any(c => c.Falloff != null) || areas.Resolve(catalog.Find(x.Id)!.Area, level).Primary.Shape != AreaShape.SingleTarget)))];
var relativeReport = new RelativeReport(relativeRules, relativeEngine, comboRules, id => catalog.Find(id)!, Name, jobNames, version);
output.Write($"relative_potency_summary_{shortVersion}.md", relativeReport.Run(Level, AreaAttacks()));
problems.AddRange(relativeReport.Problems);
problems.AddRange(ElementalStateCheck.Run(relativeRules, game, id => catalog.Find(id)!));
problems.AddRange(PetAttackCheck.Run(relativeRules, game, id => catalog.Find(id)!));

// コンボどうしの比較。
problems.AddRange(comboRules.Issues);
var statusJa = game.GetExcelSheet<Status>(Language.Japanese)!;
var statusEn = game.GetExcelSheet<Status>(Language.English)!;
var comboReport = new ComboReport(
    comboRules, comboEngine, repository, Name,
    id => en.GetRow(id).ActionCombo.RowId, id => (statusJa.GetRow(id).Name.ExtractText(), statusEn.GetRow(id).Name.ExtractText()),
    (id, job, level) => DescriptionMacroEvaluator.Evaluate(textJa.GetRow(id).Description.ToMacroString(), job, level).Text, jobNames, version);
output.Write($"combo_summary_{shortVersion}.md", comboReport.Run(entries));
problems.AddRange(comboReport.Problems);

var compact = new JsonSerializerOptions(ActionDiagnostics.JsonOptions) { WriteIndented = false };
string Json(IEnumerable<object> actions) =>
    $"{{\"schemaVersion\":1,\"gameVersion\":\"{version}\",\"actions\":[\n{string.Join(",\n", actions.Select(a => JsonSerializer.Serialize(a, compact)))}\n]}}\n";
void WriteJson(string name, IEnumerable<object> actions) => output.Write($"{name}_{shortVersion}.json", Json(actions));

// 公式の説明文そのものを含むので、リポジトリには入れない。
void WriteSource(string name, IEnumerable<object> actions) => output.WriteLocal($"{name}_{shortVersion}.json", Json(actions));

WriteJson("action_potency", entries.Select(e => (object)new
{
    id = e.Id, nameJa = e.NameJa, nameEn = e.NameEn, kind = e.Kind, jobs = e.Jobs, level = Level, unlockLink = e.UnlockLink,
    status = e.Profile.Status,
    components = e.Profile.Components.Select(PotencyComponentDiagnostic.From),
    unsupported = e.Profile.Unsupported,
    crossLanguageMismatches = e.Mismatches,
}));

var sustainedReport = new SustainedReport(catalog, repository, Name, version);
var sustained = sustainedReport.Run(entries);
WriteJson("sustained_effects", sustained.Select(x => SustainedJson.From(x.Entry, x.Timeline)));
output.Write($"sustained_effects_summary_{shortVersion}.md", sustainedReport.Summary(sustained));
problems.AddRange(sustainedReport.Problems);

// 自動テストが、継続効果と妖精の直接回復をゲームなしで再現するための元データ。白魔道士は whm_potency_source にある。
uint[] petHeals = [16543, 16546];
WriteSource("sustained_samples_source", entries.Where(e => !e.Jobs.Contains(WhiteMage) && (sustained.Any(x => x.Entry == e) || petHeals.Contains(e.Id)))
    .Select(e => (object)new { nameJa = e.NameJa, job = e.Jobs[^1], facts = catalog.Find(e.Id) }));

// HP換算。能力値は、全ジョブ共通の架空の値。
var classJobs = game.GetExcelSheet<ClassJob>()!;
var traitText = game.GetExcelSheet<TraitTransient>(Language.English)!;
CharacterStats StatsOf(int job)
{
    var row = classJobs.GetRow((uint)job);
    var kind = CharacterStatRules.MainStatOf(row.PrimaryStat)!.Value;
    var traits = game.GetExcelSheet<Trait>()!.Where(t => t.ClassJob.RowId != 0 && (t.ClassJob.RowId == row.RowId || t.ClassJob.RowId == row.ClassJobParent.RowId))
        .Select(t => ((int)t.Level, traitText.GetRow(t.RowId).Description.ExtractText()));
    int modifier = kind switch
    {
        MainStatKind.Strength => row.ModifierStrength, MainStatKind.Dexterity => row.ModifierDexterity,
        MainStatKind.Intelligence => row.ModifierIntelligence, _ => row.ModifierMind,
    };
    return new(
        job, Level, kind, 6516, modifier, 2807, 3276, 420, 1160, 158, false, false, null, CharacterStatRules.HealingTraitPercent(traits, Level), 0,
        200000, 1, false, row.IsLimitedJob);
}

var healReport = new HealReport(repository, Name, StatsOf, new SustainedReport.Resx(), version);
output.Write(
    $"heal_estimates_summary_{shortVersion}.md",
    healReport.Run(entries, Path.Combine(args[0], $"heal_observations_{shortVersion}.json"), jobNames));
problems.AddRange(healReport.Problems);

// 自動テストが、回復・バリアをゲームなしで再現するための元データ。ほかの2つにあるものは除く。
WriteSource("heal_samples_source", entries
    .Where(e => !e.Jobs.Contains(WhiteMage) && sustained.All(x => x.Entry != e) && !petHeals.Contains(e.Id)
        && (e.Profile.Has(PotencyKind.Heal) || e.Profile.Has(PotencyKind.Barrier)))
    .Select(e => (object)new { nameJa = e.NameJa, job = e.Jobs[^1], facts = catalog.Find(e.Id) }));

// 自動テストが、全ジョブの比較と減衰をゲームなしで再現するための元データ。
var compared = rules.Rules.SelectMany(r => r.Baseline.Concat(r.Candidate)).SelectMany(s => s.Series)
    .Concat(rules.Rules.Select(r => r.Practical).OfType<PracticalSpec>().SelectMany(p => p.ReducedActions.Concat(p.FollowUps).SelectMany(s => s.Series)
        .Concat(p.Extras.SelectMany(e => e.Series.Append(e.Requires))).Concat(p.StateActionId is { } s ? [s] : [])))
    .Concat(comboRules.Rules.SelectMany(r => r.Single.Concat(r.Area)).SelectMany(r => r.Segments).SelectMany(s => s.Steps).SelectMany(s => s.Series))
    .Concat(comboRules.Rules.SelectMany(r => r.AlsoShowOn))
    .Concat(comboRules.Rules.Select(r => r.Gauge).OfType<ComboGaugeSpec>().SelectMany(g => g.Spenders.Concat(g.FollowUps)).SelectMany(s => s.Series))
    .Concat(relativeRules.Rules.SelectMany(r => r.Actions.SelectMany(s => s.Series).Concat(r.Baseline.Series))).ToHashSet();
// 複数回攻撃(1回分×回数、合計とみなした値)と、効果中に回数を変える効果・その対象の技も含める。
var multiHit = hitTotals.Grants.SelectMany(g => g.ActionIds.Append(g.SourceActionId))
    .Concat(entries.Where(e => e.Profile.Components.Any(c => c.Hits > 1 || c.HitsInTotal != null)).Select(e => e.Id)).ToHashSet();
WriteSource("comparison_samples_source", entries
    .Where(e => !e.Jobs.Contains(WhiteMage)
        && (compared.Contains(e.Id) || multiHit.Contains(e.Id) || e.Profile.Components.Any(c => c is { Kind: PotencyKind.Damage, Falloff: not null })))
    .Select(e => (object)new { nameJa = e.NameJa, job = e.Jobs[^1], facts = catalog.Find(e.Id) }));

// 自動テストが、ゲームなしでレベルごとの比較を再現するための元データ。
WriteSource("whm_potency_source", entries.Where(e => e.Jobs.Contains(WhiteMage)).Select(e => (object)new
{
    nameJa = e.NameJa, facts = catalog.Find(e.Id), descriptionJa = textJa.GetRow(e.Id).Description.ToMacroString(),
}));

var md = new StringBuilder();
void Line(string s = "") => md.Append(s).Append('\n');
int Count(IEnumerable<Entry> set, PotencyStatus s) => set.Count(e => e.Profile.Status == s);
Line($"# 威力・回復力の解析の集計({version})");
Line();
Line("`tools/ActionPotencyReport` が生成する。手で編集しない。有効レベル100の英語の説明文を解析した結果。");
Line();
Line("「構造化済み」は、説明文の威力に関わる行をすべて分類できたことを表す。実際のダメージや挙動と一致することは意味しない。");
Line();
Line("## 全体");
Line();
Line("| 状態 | 登録可能 | 変化先など | 合計 |");
Line("|---|---:|---:|---:|");
foreach (var (status, label) in new[]
{
    (PotencyStatus.Parsed, "構造化済み(Parsed)"), (PotencyStatus.Partial, "一部だけ構造化(Partial)"),
    (PotencyStatus.Unsupported, "未対応(Unsupported)"), (PotencyStatus.NoPotency, "威力・回復力の記載なし(NoPotency)"),
    (PotencyStatus.NoDescription, "説明文なし(NoDescription)"),
})
{
    Line($"| {label} | {Count(entries.Where(e => e.Kind == "registered"), status)} | {Count(entries.Where(e => e.Kind != "registered"), status)} | {Count(entries, status)} |");
}

Line($"| 合計 | {entries.Count(e => e.Kind == "registered")} | {entries.Count(e => e.Kind != "registered")} | {entries.Count} |");
Line();
var withDamage = entries.Where(e => e.Profile.Has(PotencyKind.Damage)).ToList();
Line($"直接攻撃の威力を持つ {withDamage.Count} 件のうち、無条件の値を1つに決められる: {withDamage.Count(e => e.Profile.FindPrimary(PotencyKind.Damage) != null)} 件。決められないものは比較に使わない。");
Line();
Line($"レベル以外の習得条件(UnlockLink)を持つ: {entries.Count(e => e.UnlockLink != 0)} 件。");
Line();
Line("## ジョブ別");
Line();
Line("複数のジョブで使うものは、それぞれのジョブに数える。");
Line();
Line("| ID | ジョブ | 対象 | 構造化済み | 一部 | 未対応 | 記載なし |");
Line("|---:|---|---:|---:|---:|---:|---:|");
foreach (var job in entries.SelectMany(e => e.Jobs).Distinct().Order())
{
    var set = entries.Where(e => e.Jobs.Contains(job)).ToList();
    Line($"| {job} | {jobNames[job]} | {set.Count} | {Count(set, PotencyStatus.Parsed)} | {Count(set, PotencyStatus.Partial)} | {Count(set, PotencyStatus.Unsupported)} | {Count(set, PotencyStatus.NoPotency)} |");
}

Line();
Line("## 構造化した値の種類と条件");
Line();
Line("| 種類 | 条件 | 値の数 | アクション数 | 例 |");
Line("|---|---|---:|---:|---|");
foreach (var g in entries.SelectMany(e => e.Profile.Components.Select(c => (Entry: e, Component: c)))
    .GroupBy(x => (x.Component.Kind, Condition: x.Component.Condition?.Kind)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Condition))
{
    Line($"| {g.Key.Kind} | {g.Key.Condition?.ToString() ?? "なし"} | {g.Count()} | {g.Select(x => x.Entry.Id).Distinct().Count()} | {g.First().Entry.NameJa} ({g.First().Entry.Id}) |");
}

Line();
Line("## 追加対象への減衰");
Line();
Line("| 書き方 | 割合 | 追加対象に残る割合 | アクション数 |");
Line("|---|---:|---:|---:|");
foreach (var g in entries.SelectMany(e => e.Profile.Components.Where(c => c.Falloff != null).Select(c => c.Falloff!).DistinctBy(f => (f.Form, f.Percent)))
    .GroupBy(f => (f.Form, f.Percent)).OrderBy(g => g.Key))
{
    Line($"| {g.Key.Form} | {g.Key.Percent}% | {g.First().RemainingRatio * 100:0}% | {g.Count()} |");
}

Line();
Line("## 複数回攻撃");
Line();
Line("1回の使用で同じ対象に複数回攻撃する値。全ジョブ・習得レベル以上の全レベルを調べ、値か回数が変わるレベルごとに載せる。合計は主対象への1回の使用の値。");
Line("「1回分×回数」は説明文が1回あたりの威力を書くもの(英語の each hit)、「合計とみなす」は個別の例外で説明文の値をそのまま合計とするもの、");
Line("「効果中」は別のアクションの効果の説明文が回数を書くもの。継続ダメージ、追加効果、派生技、範囲の対象数は攻撃回数に含めない。");
Line();
Line("| ID | 名称 | ジョブ | 有効レベル | 種類 | 条件 | 1回分 | 回数 | 合計 | 減衰 |");
Line("|---:|---|---|---|---|---|---:|---:|---:|---|");
foreach (var e in entries)
{
    foreach (var job in e.Jobs)
    {
        var rows = Enumerable.Range(1, Level).Where(l => l >= catalog.Find(e.Id)!.RequiredLevel)
            .Select(l => (Level: l, Parts: repository.Get(e.Id, job, l)!.Components
                .Where(c => c is { Kind: PotencyKind.Damage or PotencyKind.Heal, BarrierBasis: null } && (c.Hits > 1 || c.HitsInTotal != null))
                .Select(c => (
                    Kind: c.HitsInTotal != null ? "合計とみなす" : c.GrantedByActionId is { } by ? $"効果中({Name(by)})" : "1回分×回数",
                    Condition: c.Condition is { } k ? $"{k.Kind}: {k.Text}" : "なし",
                    PerHit: c.HitsInTotal != null ? "—" : c.Value.ToString(CultureInfo.InvariantCulture),
                    Hits: c.HitsInTotal ?? c.Hits,
                    Total: PotencyCalculator.MainTarget(c),
                    Falloff: c.Falloff is { } f ? $"2体目以降{f.RemainingRatio * 100:0}%" : "なし"))
                .ToList()))
            .Where(x => x.Parts.Count > 0).ToList();
        for (var start = 0; start < rows.Count;)
        {
            var end = start;
            while (end + 1 < rows.Count && rows[end + 1].Level == rows[end].Level + 1 && rows[end + 1].Parts.SequenceEqual(rows[start].Parts))
            {
                end++;
            }

            foreach (var p in rows[start].Parts)
            {
                Line($"| {e.Id} | {e.NameJa} | {jobNames[job]} | {rows[start].Level}〜{rows[end].Level} | {p.Kind} | {p.Condition} | {p.PerHit} | {p.Hits} | {p.Total:0.##} | {p.Falloff} |");
            }

            start = end + 1;
        }
    }
}

Line();
Line("この説明文の値の攻撃回数としては読まなかった、回数を含む行(有効レベル100)。ほかのアクションや状態の名前に含まれる語、判定できない回数、");
Line("別の技の回数を変える効果(対象の技の「効果中」の値として上の表に載せたもの)。");
Line();
foreach (var e in entries)
{
    foreach (var l in e.Profile.Lines.Where(l => l.Class != LineClass.Component
        && Regex.IsMatch(l.Text, @"(?i)\b(two|three|four|five|six|seven|eight)fold\b|each hit|strike the selected target \w+ times")))
    {
        var granted = hitTotals.Grants.Where(g => g.SourceActionId == e.Id).SelectMany(g => g.ActionIds).Select(Name).ToList();
        Line($"- {e.Id} {e.NameJa}({l.Class}{(l.Reason is { } r ? $", {r}" : string.Empty)}{(granted.Count > 0 ? $"。{string.Join("・", granted)}の効果中の値に使う" : string.Empty)}): {l.Text.Replace("|", "\\|")}");
    }
}

Line();
Line("## 解釈できない行");
Line();
Line("| ID | 名称 | 理由 | 原文(英語) |");
Line("|---:|---|---|---|");
foreach (var e in entries)
{
    foreach (var l in e.Profile.Unsupported)
    {
        Line($"| {e.Id} | {e.NameJa} | {l.Reason} | {l.Text.Replace("|", "\\|")} |");
    }
}

Line();
Line("## 日英の数値の照合");
Line();
Line("日本語の説明文は計算に使っていない。威力・回復力・残存割合の数値の集合を比べた。");
Line();
Line($"- レベル100で一致: {entries.Count(e => e.Mismatches.Count == 0)} 件、不一致: {entries.Count(e => e.Mismatches.Count > 0)} 件");
Line($"- 構造化済み・記載なしのアクションを、全ジョブ・習得レベル以上の全レベルで照合した結果の不一致: {problems.Count} 件");
Line();
foreach (var e in entries.Where(e => e.Mismatches.Count > 0))
{
    Line($"- {e.Id} {e.NameJa}({e.Profile.Status}): {string.Join("、", e.Mismatches)}");
}

Line();
Line("## 比較ルールの結果(レベルごと)");
Line();
Line($"ジョブクエスト等は、すべて達成済みとして計算した。結果が変わるレベルだけを載せる。全ジョブの単体・範囲の比較は [comparison_summary](comparison_summary_{shortVersion}.md) に分けた。");
foreach (var rule in rules.Rules.Where(r => r.Jobs.Contains(WhiteMage)))
{
    Line();
    Line($"### {rule.Id}");
    Line();
    Line("| 有効レベル | 比べる側 | 基準側 | 1体 | 2体 | 3体 | 同値の対象数 | 上回る対象数 | 状態 |");
    Line("|---|---|---|---|---|---|---|---|---|");
    foreach (var job in rule.Jobs)
    {
        var results = Enumerable.Range(1, Level).Select(l => (Level: l, Text: Describe(engine.Evaluate(rule, ComparisonContext.ForLevel(job, l))))).ToList();
        for (var start = 0; start < results.Count;)
        {
            var end = start;
            while (end + 1 < results.Count && results[end + 1].Text == results[start].Text)
            {
                end++;
            }

            Line($"| {results[start].Level}〜{results[end].Level} | {results[start].Text} |");
            start = end + 1;
        }
    }
}

Line();
Line("## 問題");
Line();
Line($"{problems.Count} 件。");
foreach (var p in problems)
{
    Line($"- {p}");
}

output.Write($"action_potency_summary_{shortVersion}.md", md.ToString());
Console.WriteLine($"対象 {entries.Count} 件: " + string.Join("、", Enum.GetValues<PotencyStatus>().Select(s => $"{s} {Count(entries, s)}")) + $"、問題 {problems.Count} 件");
return problems.Count == 0 ? 0 : 1;

string Describe(ComparisonResult r)
{
    if (r.Table is not { } t)
    {
        return $"- | - | - | - | - | - | - | {r.Status}: {string.Join("、", r.Reasons.Select(x => $"{x.Reason} {(x.Detail == 0 ? string.Empty : Name(x.Detail))}".Trim()).Distinct())}";
    }

    string Steps(IReadOnlyList<ResolvedStep> steps) => string.Join(" + ", steps.Select(s =>
        $"{Name(s.ActionId)} {(s.Component is { } c ? PotencyText.Of(c) : "0")}{(s.Count > 1 ? $"×{s.Count}回" : string.Empty)}"));
    var rows = t.Rows.Take(3).Select(x => $"{x.Candidate:0.##} 対 {x.Baseline:0.##}");
    return $"{Steps(r.Candidate)} | {Steps(r.Baseline)} | {string.Join(" | ", rows)} | {(t.EqualTargets.Count == 0 ? "なし" : string.Join(", ", t.EqualTargets))} | {t.FirstHigher?.ToString() ?? "なし"} | {r.Status}";
}

internal sealed record Entry(
    uint Id, string NameJa, string NameEn, string Kind, IReadOnlyList<int> Jobs, uint UnlockLink, PotencyProfile Profile, IReadOnlyList<string> Mismatches);

internal sealed class Catalog(Func<uint, ActionFacts?> load) : IActionCatalog
{
    private readonly Dictionary<uint, ActionFacts?> cache = [];

    public ActionFacts? Find(uint actionId) => cache.TryGetValue(actionId, out var facts) ? facts : cache[actionId] = load(actionId);
}
