using System.Text;
using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>全件集計の候補を、プラグインに組み込むデータにする。集計とは分け、確かめてから実行する。</summary>
static class Adoption
{
    // トマホークは、プラグインの計測でも19件を確かめた(docs/着弾遅延の計測.md の第10章)。
    private static readonly HashSet<uint> MeasuredByClient = [46];

    // BossMod(f078ceb)の値と1周期以上違う技。値は取り込まない(第12章、第13章)。
    private static readonly HashSet<uint> DiffersFromReference = [125, 16153, 16461, 16465, 25751, 25758, 36968];

    public static string Write(string dataFolder, string target)
    {
        var delays = JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(dataFolder, "action_delays_*.json").Single())).RootElement;
        var areas = JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(dataFolder, "action_areas_*.json").Single())).RootElement;
        var version = delays.GetProperty("gameVersion").GetString()!;
        if (areas.GetProperty("gameVersion").GetString() != version) throw new InvalidDataException("集計とアクションのデータのゲームバージョンが違う。");
        var raw = areas.GetProperty("actions").EnumerateArray().ToDictionary(
            a => a.GetProperty("id").GetUInt32(), a => a.GetProperty("raw").Deserialize<RawActionData>(ActionDiagnostics.JsonOptions)!);

        var adopted = new List<ApplicationDelayData>();
        var others = new List<DelayNotAdopted>();
        foreach (var a in delays.GetProperty("actions").EnumerateArray())
        {
            var id = a.GetProperty("id").GetUInt32();
            var first = a.GetProperty("firstTarget");
            var adoption = a.GetProperty("adoption").GetString();
            if (adoption != "candidate")
            {
                others.Add(new(id, adoption == "heldForOtherTargets"
                    ? DelayAdoption.HeldForOtherTargets
                    : Enum.Parse<DelayAdoption>(first.GetProperty("status").GetString()!, ignoreCase: true)));
                continue;
            }

            adopted.Add(new()
            {
                ActionId = id,
                NameJa = a.GetProperty("nameJa").GetString()!,
                NameEn = a.GetProperty("nameEn").GetString()!,
                MedianMs = first.GetProperty("medianMs").GetDouble(),
                MinMs = first.GetProperty("minMs").GetDouble(),
                MaxMs = first.GetProperty("maxMs").GetDouble(),
                Ticks = first.GetProperty("ticks")[0].GetProperty("ticks").GetInt32(),
                Count = first.GetProperty("count").GetInt32(),
                Zones = a.GetProperty("zones").EnumerateArray().Select(z => new DelayZone(z.GetProperty("logName").GetString()!, z.GetProperty("count").GetInt32())).ToList(),
                Effects = a.GetProperty("effects").EnumerateArray().Select(e => e.GetString()!).ToList(),
                MeasuredByClient = MeasuredByClient.Contains(id),
                DiffersFromReference = DiffersFromReference.Contains(id),
                Raw = raw[id],
            });
        }

        var before = File.Exists(target) ? ApplicationDelaySet.Parse(File.ReadAllText(target)).Actions.ToDictionary(a => a.ActionId) : [];
        var json = JsonSerializer.Serialize(
            new ApplicationDelayFile
            {
                SchemaVersion = ApplicationDelaySet.SupportedSchemaVersion, GameVersion = version, PeriodMs = delays.GetProperty("periodMs").GetDouble(),
                Source = "ACT network log (lines 21/22 to 37)", Actions = adopted, NotAdopted = others,
            },
            ActionDiagnostics.JsonOptions) + "\n";
        if (ApplicationDelaySet.Parse(json).Issues is { Count: > 0 } issues) throw new InvalidDataException(string.Join("\n", issues));
        File.WriteAllText(target, json);

        // 周期の数が変わった技は、ゲームの変更か、前の値の誤りなので、人が確かめる。
        var text = new StringBuilder($"{adopted.Count}種類を {Path.GetFullPath(target)} に書き出した。");
        var now = adopted.ToDictionary(a => a.ActionId);
        foreach (var a in adopted.Where(a => !before.ContainsKey(a.ActionId)).Where(_ => before.Count > 0)) text.Append($"\n追加: {a.NameJa} ({a.ActionId}) {a.Ticks}周期");
        foreach (var b in before.Values)
        {
            if (!now.TryGetValue(b.ActionId, out var a)) text.Append($"\n除外: {b.NameJa} ({b.ActionId})");
            else if (a.Ticks != b.Ticks) text.Append($"\n要確認: {b.NameJa} ({b.ActionId}) {b.Ticks}周期 → {a.Ticks}周期");
        }

        return text.ToString();
    }
}
