using System.Globalization;
using System.Text;
using System.Text.Json;
using ActionLens.Core.Areas;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;
using Lumina.Data;
using Lumina.Excel.Sheets;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace ActionTimingReport;

/// <summary>
/// <c>--defense</c> の集計から、防御の効果が付く時点を、プラグインに組み込むデータに書き出す。
/// 状態が防御の効果かは、ゲームデータの状態の説明文(日本語)で判定する。
/// </summary>
static class DefenseAdoption
{
    /// <summary>防御の効果と判定する、状態の説明文の言葉。被ダメージの軽減、バリア、無効化、敵の与ダメージ低下、ブロック、HP が1より減らない。</summary>
    private static readonly string[] DefensiveWords = ["軽減", "無効化", "ダメージが低下", "ブロック", "ＨＰが1より減ることがない"];

    /// <summary>範囲を作るか、周囲に効く状態の言葉。</summary>
    private static readonly string[] AreaWords = ["発生させている", "周囲の"];

    private const int MinimumUses = 3, ConfirmedUses = 10;

    public static string Write(string dataFolder, IReadOnlyList<string> measurements, string sqpack, string target)
    {
        var timing = Load(dataFolder, "defense_timing");
        var version = timing.GetProperty("gameVersion").GetString()!;
        var areas = Load(dataFolder, "action_areas");
        var effects = Load(dataFolder, "action_effects");
        var priority = Load(dataFolder, "delay_priority");
        if (new[] { areas, effects, priority }.Any(d => d.GetProperty("gameVersion").GetString() != version))
        {
            throw new InvalidDataException("集計とアクションのデータのゲームバージョンが違う。");
        }

        var raw = areas.GetProperty("actions").EnumerateArray().ToDictionary(
            a => a.GetProperty("id").GetUInt32(), a => a.GetProperty("raw").Deserialize<RawActionData>(ActionDiagnostics.JsonOptions)!);
        var detected = effects.GetProperty("actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetUInt32());
        var game = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { PanicOnSheetChecksumMismatch = true });
        var statusJa = game.GetExcelSheet<Status>(Language.Japanese)!;
        var statusEn = game.GetExcelSheet<Status>(Language.English)!;
        var actionEn = game.GetExcelSheet<LuminaAction>(Language.English)!;

        var adopted = new List<DefenseOnsetData>();
        var others = new List<DefenseNotAdopted>();
        var report = new StringBuilder();
        foreach (var a in timing.GetProperty("actions").EnumerateArray())
        {
            var id = a.GetProperty("id").GetUInt32();
            var uses = a.GetProperty("uses").GetInt32();
            var statuses = a.GetProperty("statuses").EnumerateArray().Select(s =>
            {
                var statusId = uint.Parse(s.GetProperty("statusId").GetString()![2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var description = statusJa.GetRow(statusId).Description.ExtractText();
                return (Json: s, Onset: new DefenseStatusOnset(
                    statusId, statusJa.GetRow(statusId).Name.ExtractText(), statusEn.GetRow(statusId).Name.ExtractText(), DefensiveWords.Any(description.Contains),
                    s.GetProperty("timing").GetString() == "onUse" ? DefenseOnsetKind.OnUse : DefenseOnsetKind.Delayed, Timing(s.GetProperty("firstTarget"))),
                    IsArea: AreaWords.Any(description.Contains), Mixed: s.GetProperty("timing").GetString() == "mixed");
            }).ToList();
            var defensive = statuses.Where(s => s.Onset.IsDefensive).ToList();
            var primary = defensive.OrderByDescending(s => s.Onset.Timing.Count).ThenBy(s => s.Onset.StatusId).FirstOrDefault();
            var reason = uses == 0 ? "noRecord"
                : defensive.Count == 0 ? "noDefensiveStatus"
                : defensive.Any(s => s.Mixed) ? "mixed"
                : defensive.Select(s => s.Onset.Onset).Distinct().Count() > 1 ? "effectsDiffer"
                : primary.Onset.Timing.Count < MinimumUses ? "tooFew"
                : null;
            var first = primary.Onset?.Timing;
            var ticks = first == null ? 0 : DelayTicks.Of(first.MaxMs) - DelayTicks.Of(first.MinMs);
            if (reason == null && primary.Onset!.Onset == DefenseOnsetKind.Delayed && ticks > 1)
            {
                reason = "varied";
            }

            if (reason != null)
            {
                others.Add(new(id, reason));
                continue;
            }

            var json = primary.Json;
            var maxTargets = json.GetProperty("maxTargets").GetInt32();
            var holders = json.GetProperty("holders").GetString();
            var toAllies = detected.TryGetValue(id, out var d) && d.GetProperty("ranges").EnumerateArray()
                .Any(r => r.GetProperty("effects").EnumerateArray().Any(e => e.GetProperty("recipient").GetString() == "ally"));
            // 1人に付く技(自分にも使える)は、記録が自分だけでも Target。範囲のある技だけを Party とみなす。
            var recipients = maxTargets > 1 ? (holders == "enemies" ? DefenseRecipients.Enemies : DefenseRecipients.Party)
                : toAllies && raw[id].EffectRange > 0 ? DefenseRecipients.Party
                : holders is "enemy" or "ally" or "party" || raw[id].CanTargetParty ? DefenseRecipients.Target
                : DefenseRecipients.Self;
            var step = maxTargets > 1 && json.GetProperty("stepMs").ValueKind == JsonValueKind.Number ? json.GetProperty("stepMs").GetDouble() : (double?)null;
            var data = new DefenseOnsetData
            {
                ActionId = id,
                NameJa = a.GetProperty("nameJa").GetString()!,
                NameEn = actionEn.GetRow(id).Name.ExtractText(),
                Onset = primary.Onset!.Onset,
                IsReference = first!.Count < ConfirmedUses,
                IsRange = primary.Onset.Onset == DefenseOnsetKind.Delayed && ticks == 1,
                Uses = first.Count,
                First = first,
                Result = a.GetProperty("result").ValueKind == JsonValueKind.Object ? Timing(a.GetProperty("result")) : null,
                HasDamage = d.ValueKind == JsonValueKind.Object && d.GetProperty("detected").EnumerateArray()
                    .Any(e => e.GetProperty("kind").GetString() == "damage" && !e.GetProperty("isConditional").GetBoolean()),
                IsArea = defensive.Any(s => s.IsArea),
                Recipients = recipients,
                StepMs = step,
                Orders = maxTargets > 1
                    ? json.GetProperty("byOrder").EnumerateArray().Select(o => new DefenseOrderTiming(o.GetProperty("order").GetInt32(), Timing(o.GetProperty("range")))).ToList()
                    : [],
                Statuses = statuses.Select(s => s.Onset).ToList(),
                Raw = raw[id],
            };
            adopted.Add(data);
            var line = FormattableString.Invariant($"{data.NameJa}: {data.Onset} {data.First.MinMs}〜{data.First.MaxMs}ms {data.Uses}回 {data.Recipients}");
            report.AppendLine(line + (data.StepMs is { } s2 ? FormattableString.Invariant($" 1人ごと{s2}ms") : string.Empty)
                + (data.IsReference ? " 参考" : string.Empty) + (data.IsRange ? " 範囲" : string.Empty));
        }

        var file = new DefenseOnsetFile
        {
            SchemaVersion = DefenseOnsetSet.SupportedSchemaVersion,
            GameVersion = version,
            PeriodMs = timing.GetProperty("periodMs").GetDouble(),
            Source = "ACT network log (lines 21/22, 26, 37, 38/43). docs/防御技の効果適用タイミング.md",
            RequestToEffect = RequestToEffect(measurements),
            Actions = [.. adopted.OrderBy(a => a.ActionId)],
            NotAdopted = [.. others.OrderBy(o => o.ActionId)],
        };
        var problems = DefenseOnsetSet.Parse(JsonSerializer.Serialize(file, DefenseOnsetSet.JsonOptions)).Issues;
        if (problems.Count > 0)
        {
            throw new InvalidDataException("書き出すデータに問題がある: " + string.Join(" / ", problems));
        }

        var options = new JsonSerializerOptions(DefenseOnsetSet.JsonOptions) { WriteIndented = true, NewLine = "\n", Encoder = ActionDiagnostics.JsonOptions.Encoder };
        File.WriteAllText(target, JsonSerializer.Serialize(file, options) + "\n");
        return report.ToString()
            + $"{adopted.Count}種類を {target} に書き出した(採用しなかった {others.Count}種類: "
            + string.Join("、", others.GroupBy(o => o.Reason).Select(g => $"{g.Key} {g.Count()}")) + ")。"
            + $"使用→ActionEffect: {file.RequestToEffect.Count}回、5〜95% {file.RequestToEffect.P5Ms}〜{file.RequestToEffect.P95Ms}ms。";
    }

    private static JsonElement Load(string folder, string name) =>
        JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(folder, $"{name}_*.json").Single())).RootElement;

    private static DefenseTiming Timing(JsonElement r) =>
        new(r.GetProperty("count").GetInt32(), r.GetProperty("min").GetDouble(), r.GetProperty("median").GetDouble(), r.GetProperty("max").GetDouble());

    /// <summary>プラグインの計測から、即時発動の技の、使用要求から ActionEffect まで。先行入力を含む。</summary>
    private static DefenseRequestTiming RequestToEffect(IReadOnlyList<string> measurements)
    {
        var values = new List<double>();
        foreach (var path in measurements)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var m in doc.RootElement.GetProperty("measurements").EnumerateArray().Where(m => m.GetProperty("castMs").GetDouble() == 0))
            {
                var events = m.GetProperty("events").EnumerateArray().ToList();
                if (Time("request") is { } request && Time("effectReceived") is { } effect)
                {
                    values.Add(effect - request);
                }

                double? Time(string kind) => events.Where(e => e.GetProperty("kind").GetString() == kind).Select(e => (double?)e.GetProperty("ms").GetDouble()).FirstOrDefault();
            }
        }

        if (values.Count < 20)
        {
            throw new InvalidDataException("使用要求から ActionEffect までの計測が足りない。プラグインの計測結果を指定する。");
        }

        values.Sort();
        return new(values.Count, Math.Round(values[values.Count / 20]), Math.Round(DefenseReport.Median(values)), Math.Round(values[values.Count * 19 / 20]));
    }
}
