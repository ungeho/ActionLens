using System.Globalization;
using System.Text;
using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;
using ActionTimingReport;
using ActLogReport;

Console.OutputEncoding = Encoding.UTF8;

// トマホーク、シールドロブ、アンメンド、サンダーバレット
var actions = new HashSet<uint> { 46, 24, 3624, 16143 };
var files = new List<string>();
var output = "verification-logs";
var act = false;
string? folderArgument = null;
string? compareLog = null;
string? allData = null;
string? adoptData = null;
string? defenseData = null;
string? adoptDefense = null;
var border = false;
HashSet<uint>? enemyActions = null;
string? adoptMovement = null;
var countdown = false;
try
{
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--act": act = true; break;
            case "--countdown": act = countdown = true; break;
            case "--all": act = true; allData = args[++i]; break;
            case "--defense": act = true; defenseData = args[++i]; break;
            case "--adopt-defense": adoptDefense = args[++i]; break;
            case "--border": act = border = true; break;
            case "--enemy-action": enemyActions = args[++i].Split(',').Select(x => uint.Parse(x, CultureInfo.InvariantCulture)).ToHashSet(); break;
            case "--adopt": adoptData = args[++i]; break;
            case "--adopt-movement": adoptMovement = args[++i]; break;
            case "--action": actions = args[++i].Split(',').Select(x => uint.Parse(x, CultureInfo.InvariantCulture)).ToHashSet(); break;
            case "--folder": folderArgument = args[++i]; break;
            case "--compare": compareLog = args[++i]; break;
            case "--out": output = args[++i]; break;
            case var a when a.StartsWith('-'): return Fail($"不明な引数: {a}");
            default: files.Add(args[i]); break;
        }
    }
}
catch (Exception e) when (e is IndexOutOfRangeException or FormatException) { return Fail("引数の値が正しくない。"); }

if (adoptData != null)
{
    try { Console.WriteLine(Adoption.Write(adoptData, Path.Combine("src", "ActionLens.Core", "Data", "application-delays.json"))); return 0; }
    catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException) { return Fail(e.Message); }
}

if (files.FirstOrDefault(f => !File.Exists(f)) is { } missing) return Fail($"ファイルがない: {missing}");
if (compareLog != null && !File.Exists(compareLog)) return Fail($"ファイルがない: {compareLog}");
if (files.Count == 0)
{
    string folder;
    try
    {
        folder = act
            ? LogLocator.Find(folderArgument, Path.Combine(output, "settings.json"), LogLocator.ActFolder).Path
            : folderArgument ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "ActionLens", "measurements");
    }
    catch (InvalidDataException e) { return Fail(e.Message); }
    if (Directory.Exists(folder)) files.AddRange(Directory.GetFiles(folder, act ? "Network_*.log" : "timing-*.json").Order(StringComparer.Ordinal));
    if (files.Count == 0) return Fail($"{folder} に{(act ? "ログ" : "計測結果")}がない。--folder かファイルのパスで指定する。");
}

if (adoptDefense != null)
{
    if (Environment.GetEnvironmentVariable("FFXIV_SQPACK") is not { Length: > 0 } sqpack) return Fail("状態の名前と説明文を読むため、環境変数 FFXIV_SQPACK に game\\sqpack を設定する。");
    try { Console.WriteLine(DefenseAdoption.Write(adoptDefense, files, sqpack, Path.Combine("src", "ActionLens.Core", "Data", "defense-onsets.json"))); return 0; }
    catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException) { return Fail(e.Message); }
}

if (border)
{
    Console.WriteLine(BorderReport.Write(files, output, enemyActions));
    return 0;
}

if (defenseData != null)
{
    if (!Directory.Exists(defenseData)) return Fail($"フォルダーがない: {defenseData}");
    Console.WriteLine(DefenseReport.Write(files, defenseData));
    return 0;
}

if (allData != null)
{
    if (!Directory.Exists(allData)) return Fail($"フォルダーがない: {allData}");
    if (Environment.GetEnvironmentVariable("FFXIV_SQPACK") is not { Length: > 0 } sqpack) return Fail("ジョブ名を読むため、環境変数 FFXIV_SQPACK に game\\sqpack を設定する。");
    Console.WriteLine(AllActions.Write(files, allData, sqpack));
    return 0;
}

// 集計のたびに新しいフォルダーへ書き、前の結果を上書きしない。
var result = Path.Combine(output, $"timing-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}{(act ? "-act" : "")}");
if (countdown)
{
    Directory.CreateDirectory(result);
    File.WriteAllText(Path.Combine(result, "countdown.md"), CountdownReport.FromAct(files, actions));
    Console.WriteLine($"ログ {files.Count}件を調べ、{Path.GetFullPath(Path.Combine(result, "countdown.md"))} に書き出した。");
    return 0;
}

if (act)
{
    var (samples, unmatched) = ActTiming.Read(files, actions);
    Directory.CreateDirectory(result);
    File.WriteAllText(Path.Combine(result, "summary.md"), ActTiming.Report(samples, unmatched, files.Count));
    File.WriteAllText(
        Path.Combine(result, "samples.csv"),
        "action_id,center_m,delay_ms\n" + string.Concat(samples.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.ActionId},{s.Center:0.000},{s.DelayMs:0.000}\n"))));
    Console.WriteLine($"ログ {files.Count}件から {samples.Count}件を {Path.GetFullPath(result)} に書き出した。");
    return 0;
}

var sessions = new List<(string, TimingSession)>();
foreach (var file in files)
{
    try
    {
        var session = JsonSerializer.Deserialize<TimingSession>(File.ReadAllText(file), ActionDiagnostics.JsonOptions);
        if (session is not { SchemaVersion: TimingSession.CurrentSchemaVersion }) return Fail($"{file} の schemaVersion に対応していない。");
        // 停止位置を持たない古い記録は、軌跡から測り直す。
        sessions.Add((Path.GetFileName(file), session with { Measurements = session.Measurements.Select(MovementAnalyzer.Reanalyze).ToList() }));
    }
    catch (JsonException e) { return Fail($"{file} を読めない: {e.Message}"); }
}

if (adoptMovement != null)
{
    try { Console.WriteLine(MovementAdoption.Write(adoptMovement, sessions.Select(s => s.Item2).ToList(), Path.Combine("src", "ActionLens.Core", "Data", "movement-timings.json"))); return 0; }
    catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException or KeyNotFoundException) { return Fail(e.Message); }
}

Directory.CreateDirectory(result);
File.WriteAllText(
    Path.Combine(result, "summary.md"),
    SessionReport.Summary(sessions) + CountdownReport.FromSessions(sessions) + (compareLog == null ? "" : string.Concat(sessions.Select(s =>
    {
        var matches = ActTiming.Compare([compareLog], s.Item2);
        return ActTiming.CompareReport(s.Item1, s.Item2, matches) + CountdownReport.Compare(s.Item1, s.Item2, compareLog, matches);
    }))));
File.WriteAllText(Path.Combine(result, "measurements.csv"), SessionReport.Csv(sessions), new UTF8Encoding(true));
Console.WriteLine($"計測 {sessions.Count}件、記録 {sessions.Sum(s => s.Item2.Measurements.Count)}件を {Path.GetFullPath(result)} に書き出した。");
return 0;

static int Fail(string message) { Console.Error.WriteLine(message); return 1; }
