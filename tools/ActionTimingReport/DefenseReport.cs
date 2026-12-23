using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>
/// 防御技の効果が付く時刻を、ACT のログから集計する。名前、キャラクターの ID、時刻は出力しない。
/// <list type="bullet">
/// <item>状態の付与(26)、EffectResult(37)、サーバーが送る状態の一覧(38・43)を、アクションの行(21・22)からの時間で比べる。</item>
/// <item>敵の攻撃の行のダメージを、軽減がないときの同じ攻撃と比べ、軽減が効き始める時点を調べる(<see cref="DefenseDamage"/>)。</item>
/// </list>
/// </summary>
static class DefenseReport
{
    /// <summary>この時間(ms)までなら、使用と同時とみなす。サーバーの1周期(約44ms)と、時刻の誤差の分。</summary>
    private const double SimultaneousMs = 60;

    public const double ResultTimeoutSeconds = 4;

    /// <summary>使った時点でバリアを付ける技。ほかの技の後のシールドは、別の人のバリアかもしれないので調べない。</summary>
    private static readonly HashSet<uint> Barriers =
        [157, 185, 2241, 3540, 7388, 7393, 7432, 16464, 16547, 16548, 16556, 24291, 24305, 24310, 24311, 25751, 25841, 34685, 36920, 37011, 37013, 37025, 37034];

    /// <param name="AddMs">状態の付与の行まで。</param>
    /// <param name="ResultMs">同じ対象の EffectResult の行まで。なければ null。</param>
    /// <param name="Holder">効果を受けた人。self(使用者)、ally(ほかの味方)、enemy。</param>
    private sealed record Row(uint Action, uint Status, string Use, int Index, double AddMs, double? ResultMs, string Holder);

    private sealed class Tally
    {
        public int ListedBefore, MissingBefore;
        public string Name = "";
    }

    public sealed record Range(int Count, double Min, double Median, double Max);

    /// <summary>1つの状態の、付く時点。</summary>
    /// <param name="Timing">onUse(使用と同時)、onResult(EffectResult と同時)、mixed。</param>
    /// <param name="FirstTarget">先頭の対象での、使用から付与まで。ms。</param>
    /// <param name="StepMs">2人目以降の、1人ごとの遅れの中央値。1人だけの記録なら null。</param>
    /// <param name="ListedBeforeResult">EffectResult より前にサーバーが送った状態の一覧に、この状態があった回数。</param>
    /// <param name="Holders">効果を受けた人。self、party(使用者とほかの味方)、enemies(複数の敵)、enemy、ally。</param>
    /// <param name="FirstIsSelf">先頭の対象が使用者だった使用の回数。複数の人に付いた使用だけを数える。</param>
    /// <param name="ByOrder">対象の順番(1が先頭)ごとの、使用から付与まで。</param>
    private sealed record StatusTiming(
        string StatusId, string Name, string Timing, int Count, Range FirstTarget, double? StepMs, int MaxTargets, int ListedBeforeResult, int MissingBeforeResult,
        string Holders, int FirstIsSelf, int MultiTargetUses, IReadOnlyList<OrderRange> ByOrder);

    public sealed record OrderRange(int Order, Range Range);

    /// <param name="Reliability">confirmed(10回以上)、reference(3〜9回)、few(1〜2回)、noRecord。</param>
    /// <param name="Result">先頭の対象の、使用から EffectResult まで。ない技では null。</param>
    private sealed record ActionTiming(
        uint Id, string NameJa, int Uses, string Reliability, Range? Result, IReadOnlyList<StatusTiming> Statuses, Range? ShieldRise, string? ShieldTiming);

    public static string Write(IReadOnlyList<string> logs, string dataFolder)
    {
        var source = Directory.GetFiles(dataFolder, "delay_priority_*.json").Single();
        var version = Path.GetFileNameWithoutExtension(source)["delay_priority_".Length..];
        var root = JsonNode.Parse(File.ReadAllText(source))!;
        var defenses = root["actions"]!.AsArray()
            .Where(a => a!["isImportant"]!.GetValue<bool>() && a["reasons"]!.AsArray().Any(r => r!["category"]!.GetValue<string>() != "tankRanged"))
            .ToDictionary(a => a!["id"]!.GetValue<uint>(), a => a!["nameJa"]!.GetValue<string>());

        var rows = new List<Row>();
        var tallies = new Dictionary<(uint, uint), Tally>();
        var shields = new Dictionary<uint, List<(double Ms, bool AtResult)>>();
        var uses = new Dictionary<uint, HashSet<string>>();
        var damage = new DefenseDamage();
        for (var i = 0; i < logs.Count; i++)
        {
            var events = DefenseLog.Read(logs[i]);
            Statuses(events, i, defenses, rows, tallies, shields, uses);
            damage.Add(events, i);
        }

        var observed = damage.Compare();
        var actions = defenses.OrderBy(d => d.Key).Select(d => Describe(d.Key, d.Value, uses.GetValueOrDefault(d.Key)?.Count ?? 0, rows, tallies, shields)).ToList();
        var name = $"defense_timing_{version}";
        var json = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["gameVersion"] = root["gameVersion"]!.GetValue<string>(),
            ["periodMs"] = DelayTicks.PeriodMs,
            ["logCount"] = logs.Count,
            ["actions"] = JsonSerializer.SerializeToNode(actions, ActionDiagnostics.JsonOptions),
            ["damage"] = JsonSerializer.SerializeToNode(observed, ActionDiagnostics.JsonOptions),
        };
        File.WriteAllText(Path.Combine(dataFolder, name + ".json"), json.ToJsonString(ActionDiagnostics.JsonOptions) + "\n");
        File.WriteAllText(Path.Combine(dataFolder, name + ".md"), (Markdown(actions, logs.Count) + damage.Markdown(observed, defenses) + Missing(actions)).ReplaceLineEndings("\n"));
        return $"防御技 {defenses.Count}種類のうち、記録のある {actions.Count(a => a.Uses > 0)}種類を集計し、{Path.Combine(dataFolder, name)}.json / .md に書き出した。";
    }

    public static double Median(IReadOnlyList<double> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2;

    public static string N(double v, string format = "0") => v.ToString(format, CultureInfo.InvariantCulture);

    private static Range? Summary(IEnumerable<double> values)
    {
        var v = values.Order().ToList();
        return v.Count == 0 ? null : new(v.Count, Math.Round(v[0]), Math.Round(Median(v)), Math.Round(v[^1]));
    }

    private static ActionTiming Describe(
        uint id, string name, int uses, List<Row> rows, Dictionary<(uint, uint), Tally> tallies, Dictionary<uint, List<(double Ms, bool AtResult)>> shields)
    {
        var mine = rows.Where(r => r.Action == id).ToList();
        var statuses = mine.GroupBy(r => r.Status).OrderBy(g => g.Key).Select(g =>
        {
            var instant = g.Count(r => r.AddMs < SimultaneousMs);
            var byUse = g.GroupBy(r => r.Use).Select(u => u.OrderBy(r => r.Index).ToList()).ToList();
            var steps = byUse.SelectMany(u => u.Zip(u.Skip(1), (a, b) => (b.AddMs - a.AddMs) / Math.Max(1, b.Index - a.Index))).Order().ToList();
            var tally = tallies[(id, g.Key)];
            var kinds = g.Select(r => r.Holder).ToHashSet();
            var multi = byUse.Where(u => u.Count > 1).ToList();
            var holders = kinds.Contains("enemy") ? (multi.Count > 0 ? "enemies" : "enemy") : kinds.Contains("ally") ? (kinds.Contains("self") ? "party" : "ally") : "self";
            return new StatusTiming(
                "0x" + g.Key.ToString("X", CultureInfo.InvariantCulture), tally.Name, instant == g.Count() ? "onUse" : instant == 0 ? "onResult" : "mixed", g.Count(),
                Summary(byUse.Select(u => u[0].AddMs))!, steps.Count == 0 ? null : Math.Round(Median(steps)), byUse.Max(u => u.Count), tally.ListedBefore, tally.MissingBefore,
                holders, multi.Count(u => u[0].Holder == "self"), multi.Count,
                byUse.SelectMany(u => u.Select((r, i) => (Order: i + 1, r.AddMs))).GroupBy(x => x.Order).OrderBy(o => o.Key)
                    .Select(o => new OrderRange(o.Key, Summary(o.Select(x => x.AddMs))!)).ToList());
        }).ToList();
        var shield = shields.GetValueOrDefault(id);
        return new(
            id, name, uses, uses >= DelayTicks.MinimumCount ? "confirmed" : uses >= 3 ? "reference" : uses > 0 ? "few" : "noRecord",
            Summary(mine.Where(r => r.ResultMs != null && r.Index == 0).DistinctBy(r => r.Use).Select(r => r.ResultMs!.Value)), statuses,
            shield == null ? null : Summary(shield.Select(s => s.Ms)),
            shield == null ? null : shield.All(s => s.Ms < SimultaneousMs) ? "onUse" : shield.All(s => s.AtResult) ? "onResult" : "mixed");
    }

    /// <summary>防御技が付けた状態を、付与の行、EffectResult、状態の一覧と結び付ける。</summary>
    private static void Statuses(
        List<LogEvent> events, int log, Dictionary<uint, string> defenses, List<Row> rows, Dictionary<(uint, uint), Tally> tallies,
        Dictionary<uint, List<(double, bool)>> shields, Dictionary<uint, HashSet<string>> uses)
    {
        var adds = events.Where(e => e.Kind == LogKind.Add).ToLookup(e => (Target: e.B, e.Id, Source: e.A));
        var results = events.Where(e => e.Kind == LogKind.Result).ToLookup(e => (e.Sequence, e.A));
        var lists = events.Where(e => e.Kind == LogKind.List).ToLookup(e => e.A);
        foreach (var e in events.Where(e => e.Kind == LogKind.Action && defenses.ContainsKey(e.Id)))
        {
            var use = $"{log}:{e.Sequence}";
            if (!uses.TryGetValue(e.Id, out var set))
            {
                uses[e.Id] = set = [];
            }

            set.Add(use);
            var result = results[(e.Sequence, e.B)].FirstOrDefault(r => r.T >= e.T && r.T < e.T + ResultTimeoutSeconds);

            // 0x0E は対象に、0x0F は使用者に付く。
            foreach (var (flags, value) in e.Effects!.Where(x => (x.Flags & 0xFF) is 0x0E or 0x0F))
            {
                var status = value >> 16;
                var holder = (flags & 0xFF) == 0x0E ? e.B : e.A;
                if (adds[(holder, status, e.A)].FirstOrDefault(a => a.T > e.T - 0.05 && a.T < e.T + ResultTimeoutSeconds) is not { } add)
                {
                    continue;
                }

                rows.Add(new(
                    e.Id, status, use, e.Index, Math.Max(0, (add.T - e.T) * 1000), result == null ? null : (result.T - e.T) * 1000,
                    holder == e.A ? "self" : holder.StartsWith('4') ? "enemy" : "ally"));
                if (!tallies.TryGetValue((e.Id, status), out var tally))
                {
                    tallies[(e.Id, status)] = tally = new();
                }

                tally.Name = add.Text;
                if (lists[holder].LastOrDefault(l => l.T < e.T - 0.001 && l.T > e.T - 10) is { } last && Has(last))
                {
                    // 前の使用の効果が残っていて、区別できない。
                    continue;
                }

                var inside = lists[holder].Where(l => l.T >= e.T - 0.0005 && l.T < (result?.T ?? (e.T + 0.6)) - 0.0005).ToList();
                tally.ListedBefore += inside.Count(Has);
                tally.MissingBefore += inside.Count(l => !Has(l));

                bool Has(LogEvent l) => l.Statuses!.Contains((status, e.A));
            }

            if (Barriers.Contains(e.Id) && lists[e.B].LastOrDefault(l => l.Shield >= 0 && l.T < e.T - 0.001 && l.T > e.T - 8) is { } before)
            {
                var rise = lists[e.B].Where(l => l.T >= e.T - 0.001 && l.T < e.T + 3).Concat(result == null ? [] : [result])
                    .Where(x => x.Shield > before.Shield).MinBy(x => x.T);
                var atResult = rise != null && result != null && Math.Abs(rise.T - result.T) < 0.003;
                if (rise != null && (atResult || rise.T - e.T < SimultaneousMs / 1000))
                {
                    if (!shields.TryGetValue(e.Id, out var list))
                    {
                        shields[e.Id] = list = [];
                    }

                    list.Add((Math.Max(0, (rise.T - e.T) * 1000), atResult));
                }
            }
        }
    }

    private static string Markdown(List<ActionTiming> actions, int logCount)
    {
        var text = new StringBuilder();
        text.AppendLine("# 防御技の効果が付く時刻").AppendLine();
        text.AppendLine($"`ActionTimingReport --defense` の出力。ACT のログ {logCount}件。考え方と結論は[防御技の効果適用タイミング](../防御技の効果適用タイミング.md)を参照。").AppendLine();
        text.AppendLine("- 時間は、アクションの行(ActionEffect)から。使用してから ActionEffect までの通信・処理待ちは含まない。");
        text.AppendLine("- **使用と同時**: 状態の付与の行が、ActionEffect から60ms以内。**EffectResult**: それより後で付くもの。");
        text.AppendLine("- 「一覧」は、EffectResult より前にサーバーが送った状態の一覧(38・43)に、その状態があった回数 / なかった回数。前の使用の効果が残っていたものは除く。");
        text.AppendLine("- 根拠: 確認 = 10回以上、参考 = 3〜9回、少数 = 1〜2回。");
        Table("onUse", "## 使用と同時に付く効果");
        Table("onResult", "## EffectResult で付く効果");
        Table("mixed", "## 両方の記録がある効果");

        text.AppendLine().AppendLine("## 複数の人に付く効果の、順番ごとの時刻").AppendLine();
        text.AppendLine("順番は ActionEffect の対象の並び(1が先頭)。「先頭が使用者」は、2人以上に付いた使用のうち、先頭が使用者だった回数。2番目以降の並びが何で決まるかは調べていない。").AppendLine();
        text.AppendLine("| アクション | 効果 | 受けた人 | 先頭が使用者 | 1人ごとの遅れ | 順番ごとの中央値 ms(回数) |").AppendLine("|---|---|---|---:|---:|---|");
        foreach (var (a, s) in actions.SelectMany(a => a.Statuses.Where(s => s.MaxTargets > 1).Select(s => (a, s))))
        {
            text.AppendLine($"| {a.NameJa} ({a.Id}) | {s.Name} ({s.StatusId}) | {s.Holders} | {s.FirstIsSelf} / {s.MultiTargetUses} | {(s.StepMs is { } step ? N(step) + " ms" : "—")} | "
                + string.Join("、", s.ByOrder.Select(o => $"{o.Order}: {N(o.Range.Median)}({o.Range.Count})")) + " |");
        }

        text.AppendLine().AppendLine("## バリアの量が増えた時刻").AppendLine();
        text.AppendLine("サーバーが送るシールドの割合が、使用の前より増えた最初の行まで。複数人の技は、全員を含む。使用と同時でも EffectResult でもないものは、別の人のバリアの可能性があるので除く。").AppendLine();
        text.AppendLine("| アクション | 時点 | 件数 | 中央値 ms(最小〜最大) |").AppendLine("|---|---|---:|---:|");
        foreach (var a in actions.Where(a => a.ShieldRise != null))
        {
            text.AppendLine($"| {a.NameJa} ({a.Id}) | {a.ShieldTiming switch { "onUse" => "使用と同時", "onResult" => "EffectResult", _ => "両方" }} | {a.ShieldRise!.Count} | {Span(a.ShieldRise)} |");
        }

        return text.ToString();

        void Table(string timing, string title)
        {
            text.AppendLine().AppendLine(title).AppendLine();
            text.AppendLine("| アクション | 根拠(使用) | 効果 | 付くまで ms(先頭の対象) | 1人ごとの遅れ | 最大人数 | 一覧 あり / なし | EffectResult ms(先頭の対象) |");
            text.AppendLine("|---|---|---|---:|---:|---:|---:|---:|");
            foreach (var (a, s) in actions.SelectMany(a => a.Statuses.Where(s => s.Timing == timing).Select(s => (a, s))))
            {
                text.AppendLine($"| {a.NameJa} ({a.Id}) | {a.Reliability switch { "confirmed" => "確認", "reference" => "参考", _ => "少数" }}({a.Uses}) | {s.Name} ({s.StatusId}) | {Span(s.FirstTarget)} | "
                    + $"{(s.StepMs is { } step ? N(step) + " ms" : "—")} | {s.MaxTargets} | {s.ListedBeforeResult} / {s.MissingBeforeResult} | {(a.Result is { } r ? Span(r) : "行がない")} |");
            }
        }

        static string Span(Range r) => $"{N(r.Median)}({N(r.Min)}〜{N(r.Max)})";
    }

    private static string Missing(List<ActionTiming> actions)
    {
        var text = new StringBuilder();
        text.AppendLine().AppendLine("## 記録のない技").AppendLine();
        text.AppendLine(string.Join("、", actions.Where(a => a.Uses == 0).Select(a => $"{a.NameJa} ({a.Id})")));
        var unknown = actions.Where(a => a.Uses > 0 && a.Statuses.Count == 0).ToList();
        if (unknown.Count > 0)
        {
            text.AppendLine().AppendLine("使用の記録はあるが、アクションの行に状態がなく、付く時刻を調べられない技: " + string.Join("、", unknown.Select(a => $"{a.NameJa} ({a.Id})")));
        }

        return text.ToString();
    }
}

enum LogKind { Zone, Name, Cast, Action, Result, Add, Remove, List }

/// <param name="A">使用者、状態を付けた人など、行の主体の ID。照合だけに使い、出力しない。</param>
/// <param name="B">対象の ID。</param>
/// <param name="Statuses">状態の一覧(ID、付けた人)。</param>
/// <param name="Effects">アクションの行の効果(下位の1バイトが種類、内容)。</param>
sealed record LogEvent(
    LogKind Kind, double T, string A, string B, uint Id, string Text, string Sequence = "", int Index = 0, int Hp = -1, int MaxHp = 0, int Shield = -1,
    double Seconds = 0, IReadOnlyList<(uint Id, string By)>? Statuses = null, IReadOnlyList<(uint Flags, uint Value)>? Effects = null);

static class DefenseLog
{
    public static List<LogEvent> Read(string file)
    {
        var events = new List<LogEvent>();
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var type = line.AsSpan(0, Math.Max(0, line.IndexOf('|')));
            if (type is not ("01" or "03" or "20" or "21" or "22" or "26" or "30" or "37" or "38" or "43"))
            {
                continue;
            }

            var f = line.Split('|');
            if (!DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time))
            {
                continue;
            }

            var t = time.ToUnixTimeMilliseconds() / 1000.0;
            switch (f[0])
            {
                case "01": events.Add(new(LogKind.Zone, t, "", "", 0, "")); break;
                case "03": events.Add(new(LogKind.Name, t, f[2], "", 0, f[3])); break;
                case "20":
                    events.Add(new(LogKind.Cast, t, f[2], f[6], Hex(f[4]), "", Seconds: double.TryParse(f[8], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 0));
                    break;
                case "21" or "22" when f.Length > 46:
                    events.Add(new(
                        LogKind.Action, t, f[2], f[6], Hex(f[4]), f[5], f[44], Int(f[45]), MaxHp: Int(f[25]),
                        Effects: Enumerable.Range(4, 8).Select(i => (Hex(f[2 * i]), Hex(f[(2 * i) + 1]))).Where(e => e.Item1 != 0).ToList()));
                    break;
                case "26": events.Add(new(LogKind.Add, t, f[5], f[7], Hex(f[2]), f[3])); break;
                case "30": events.Add(new(LogKind.Remove, t, f[5], f[7], Hex(f[2]), "")); break;
                case "37": events.Add(new(LogKind.Result, t, f[2], "", 0, "", f[4], Hp: Int(f[5]), MaxHp: Int(f[6]), Shield: Int(f[9]))); break;
                case "38" or "43":
                    events.Add(new(
                        LogKind.List, t, f[2], "", 0, "", Hp: Int(f[5]), MaxHp: Int(f[6]), Shield: Int(f[9]),
                        Statuses: Enumerable.Range(0, Math.Max(0, (f.Length - 16) / 3)).Select(i => 15 + (3 * i)).Where(i => f[i].Length > 0 && f[i] != "0")
                            .Select(i => (Hex(f[i][Math.Max(0, f[i].Length - 4)..]), f[i + 2])).ToList()));
                    break;
            }
        }

        return events;

        static uint Hex(string s) => uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static int Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : -1;
    }
}
