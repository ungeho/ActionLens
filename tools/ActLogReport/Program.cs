using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ActLogReport;

Console.OutputEncoding = Encoding.UTF8;
var logs = new List<string>();
TimeOnly? from = null, to = null;
var output = "verification-logs";
string? folderArgument = null;
try
{
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--from": from = TimeOnly.Parse(args[++i], CultureInfo.InvariantCulture); break;
            case "--to": to = TimeOnly.Parse(args[++i], CultureInfo.InvariantCulture); break;
            case "--out": output = args[++i]; break;
            case "--log-folder": folderArgument = args[++i]; break;
            case var a when a.StartsWith('-'): return Fail($"不明な引数: {a}");
            default: logs.Add(args[i]); break;
        }
    }
}
catch (Exception e) when (e is IndexOutOfRangeException or FormatException) { return Fail("引数の値が正しくない。時刻は HH:mm または HH:mm:ss。"); }

if (logs.Count == 0)
{
    LogFolder folder;
    try { folder = LogLocator.Find(folderArgument, Path.Combine(output, "settings.json"), LogLocator.ActFolder); }
    catch (InvalidDataException e) { return Fail(e.Message); }
    Console.WriteLine($"保存先: {folder.Path}({folder.Source})");

    // 見つからなくても、ほかのフォルダーの古いログを代わりに読まない。
    if (LogLocator.Latest(folder.Path) is not { } latest) return Fail("この保存先に Network_*.log がない。--log-folder か settings.json の logFolder で指定する。");
    if (DateTime.Now - latest.LastWriteTime > TimeSpan.FromDays(1)) Console.WriteLine($"注意: 最新のログの更新が {latest.LastWriteTime:yyyy-MM-dd HH:mm}。保存先が今の ACT と違う可能性がある。");
    logs.Add(latest.FullName);
}

if (logs.FirstOrDefault(l => !File.Exists(l)) is { } missing) return Fail($"ファイルがない: {missing}");
foreach (var log in logs) Console.WriteLine($"読み込み: {Path.GetFileName(log)}");
var data = LogReader.Read(logs, from, to);
Report.GuessCrits(data);

// 集計のたびに新しいフォルダーへ書き、前の結果を上書きしない。conditions.json だけは共有する。
var result = Path.Combine(output, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
Directory.CreateDirectory(result);
var options = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var conditionsPath = Path.Combine(output, "conditions.json");
List<Condition> conditions;
try { conditions = File.Exists(conditionsPath) ? JsonSerializer.Deserialize<List<Condition>>(File.ReadAllText(conditionsPath), options) ?? [] : []; }
catch (JsonException e) { return Fail($"conditions.json を読めない({e.Message})。上書きせずに終了する。"); }

// 見つかった条件の組だけ、記入欄を足す。既存の記入は変えない。
var added = 0;
foreach (var s in data.Uses.Select(u => u.Situation).Where(s => s.Stats is not null))
{
    if (conditions.Any(c => c.Matches(s))) continue;
    conditions.Add(Condition.For(s, conditions.LastOrDefault(c => c.Tribe is not null)?.Tribe));
    added++;
}

if (added > 0) File.WriteAllText(conditionsPath, JsonSerializer.Serialize(conditions, options));
File.WriteAllText(Path.Combine(result, "summary.md"), Report.Summary(data, conditions));
File.WriteAllText(Path.Combine(result, "observations.csv"), Report.Csv(data, conditions), new UTF8Encoding(true));
foreach (var w in data.Warnings) Console.WriteLine($"注意: {w}");
Console.WriteLine($"使用 {data.Uses.Count}件、回復・ダメージ {data.Uses.Sum(u => u.Hits.Count)}件を {Path.GetFullPath(result)} に書き出した。");
if (added > 0) Console.WriteLine($"conditions.json に記入欄を {added}件追加した。種族・武器などを記入して、もう一度実行する。");
return 0;

static int Fail(string message) { Console.Error.WriteLine(message); return 1; }
