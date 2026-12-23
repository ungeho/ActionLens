using System.Globalization;
using System.Text;
using System.Text.Json;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Timing;
using Lumina.Data;
using Lumina.Excel.Sheets;

namespace ActionTimingReport;

/// <summary>プレイヤーの全アクションの着弾遅延を、ACT のログから集計する。名前、キャラクターの ID、日時は残さない。</summary>
static class AllActions
{
    private const int SequenceField = 44, TargetIndexField = 45;
    private const double MaximumDelayMs = 10000;

    sealed record TickCount(int Ticks, int Count);

    sealed record ZoneCount(uint Id, string LogName, int Count);

    /// <summary>1つの ID。名前が同じでも、置き換わる技や別版は ID ごとに分ける。</summary>
    /// <param name="Kind">registered(登録できる技)か replacement(置き換わった後の技)。</param>
    /// <param name="Adoption">固定値として扱えるか。<paramref name="FirstTarget"/> の値とは独立に決める。</param>
    /// <param name="Uses">先頭の対象の行の数。EffectResult がなかったものも含む。</param>
    /// <param name="Zones">先頭の対象の遅延の、エリアごとの件数。</param>
    /// <param name="Effects">ActionEffect に入っていた効果。status だけの技では、値は状態が付くまでの時間で、継続ダメージの発生ではない。</param>
    /// <param name="RepeatedResults">同じ使用と対象に2回目以降に届いた EffectResult。多段の可能性がある。値には最初の1回だけを使う。</param>
    sealed record Entry(
        uint Id, string NameJa, string NameEn, string Kind, IReadOnlyList<uint> Jobs, Adoption Adoption, int Uses, FirstTarget FirstTarget, AllTargets AllTargets,
        IReadOnlyList<ZoneCount> Zones, IReadOnlyList<string> Effects, int RepeatedResults);

    enum Adoption
    {
        /// <summary>固定値の初期採用候補。10件以上で、記録のあるすべての対象が同じ周期の数。</summary>
        Candidate,

        /// <summary>先頭の対象は一定だが、2体目以降で違う。先頭の対象の値は <see cref="FirstTarget"/> に残す。</summary>
        HeldForOtherTargets,

        /// <summary>先頭の対象の値が、固定値の条件を満たさない。</summary>
        None,
    }

    /// <summary>
    /// ActionEffect の中で番号が 0 の対象の、遅延。ほかの対象の値に関係なく残す。
    /// 番号は届いた順番で、プレイヤーが指定した対象(主対象)と同じとは限らない。
    /// </summary>
    sealed record FirstTarget(DelayStatus Status, int Count, double? MedianMs, double? MinMs, double? MaxMs, IReadOnlyList<TickCount> Ticks);

    /// <param name="Ticks">2体目以降も含めた、対象ごとの分布。</param>
    /// <param name="MultiTargetUses">2体以上で遅延を求められた使用。</param>
    /// <param name="Spread">1回の使用の中での、対象による周期の数の差の分布。</param>
    sealed record AllTargets(IReadOnlyList<TickCount> Ticks, int MultiTargetUses, IReadOnlyList<TickCount> Spread);

    /// <param name="LargestLogShare">件数が最も多いログの割合。大きいほど、特定の日と場所に偏っている。</param>
    /// <param name="ExcludedActions">データにない ID。オートアタック、アイテム、エリア専用の技、PvP など。</param>
    sealed record Document(
        int SchemaVersion, string GameVersion, double PeriodMs, int MinimumCount, int LogCount, double LargestLogShare, IReadOnlyList<ZoneCount> Zones,
        int ExcludedActions, int ExcludedUses, IReadOnlyList<Entry> Actions);

    sealed class Totals
    {
        public List<int> PerLog { get; } = [];
        public Dictionary<(uint Id, string Name), int> Zones { get; } = [];
        public Dictionary<uint, int> Excluded { get; } = [];
    }

    sealed class Collected
    {
        public int Uses;
        public List<double> Delays { get; } = [];
        public List<List<int>> Multi { get; } = [];
        public List<int> AllTargets { get; } = [];
        public SortedSet<string> Effects { get; } = new(StringComparer.Ordinal);
        public Dictionary<(uint Id, string Name), int> Zones { get; } = [];
        public int Repeated;
    }

    public static string Write(IReadOnlyList<string> logs, string dataFolder, string sqpack)
    {
        var source = Directory.GetFiles(dataFolder, "action_areas_*.json").Single();
        var root = JsonDocument.Parse(File.ReadAllText(source)).RootElement;
        var names = root.GetProperty("actions").EnumerateArray().ToDictionary(
            a => a.GetProperty("id").GetUInt32(), a => (Ja: a.GetProperty("nameJa").GetString()!, En: a.GetProperty("nameEn").GetString()!, Kind: a.GetProperty("kind").GetString()!,
                Jobs: a.GetProperty("jobs").EnumerateArray().Select(j => j.GetUInt32()).ToList()));
        var collected = names.Keys.ToDictionary(id => id, _ => new Collected());
        var totals = new Totals();
        foreach (var log in logs)
        {
            var before = collected.Values.Sum(c => c.Delays.Count);
            Read(log, collected, totals);
            totals.PerLog.Add(collected.Values.Sum(c => c.Delays.Count) - before);
        }

        var entries = collected.Where(p => p.Value.Uses > 0).OrderBy(p => p.Key).Select(p =>
        {
            var ticks = p.Value.Delays.Select(DelayTicks.Of).ToList();
            var summary = TimingSummary.Of(p.Value.Delays);
            var status = DelayTicks.Classify(ticks);
            return new Entry(
                p.Key, names[p.Key].Ja, names[p.Key].En, names[p.Key].Kind, names[p.Key].Jobs,
                status != DelayStatus.Constant ? Adoption.None : p.Value.AllTargets.Distinct().Count() == 1 ? Adoption.Candidate : Adoption.HeldForOtherTargets,
                p.Value.Uses, new FirstTarget(status, ticks.Count, summary?.Median, summary?.Minimum, summary?.Maximum, Counts(ticks)),
                new AllTargets(Counts(p.Value.AllTargets), p.Value.Multi.Count, Counts(p.Value.Multi.Select(m => m.Max() - m.Min()))),
                Zones(p.Value.Zones), p.Value.Effects.ToList(), p.Value.Repeated);
        }).ToList();

        var version = root.GetProperty("gameVersion").GetString()!;
        var suffix = string.Join('.', version.Split('.').Take(3));
        var document = new Document(
            2, version, DelayTicks.PeriodMs, DelayTicks.MinimumCount, logs.Count, Math.Round((double)totals.PerLog.Max() / Math.Max(1, totals.PerLog.Sum()), 4),
            Zones(totals.Zones),
            totals.Excluded.Count, totals.Excluded.Values.Sum(), entries);
        File.WriteAllText(
            Path.Combine(dataFolder, $"action_delays_{suffix}.json"),
            JsonSerializer.Serialize(document, ActionDiagnostics.JsonOptions).ReplaceLineEndings("\n") + "\n");
        File.WriteAllText(Path.Combine(dataFolder, $"action_delays_summary_{suffix}.md"), Summary(document, names.Count).ReplaceLineEndings("\n"));
        var jobs = new Lumina.GameData(sqpack, new Lumina.LuminaOptions { PanicOnSheetChecksumMismatch = true }).GetExcelSheet<ClassJob>(Language.Japanese)!;
        File.WriteAllText(
            Path.Combine(dataFolder, $"action_delays_candidates_{suffix}.md"), ByJob(document, id => jobs.GetRow(id).Name.ExtractText(), id => jobs.GetRow(id).ClassJobParent.RowId).ReplaceLineEndings("\n"));
        return $"ログ {logs.Count}件から、{entries.Count}種類、遅延 {entries.Sum(e => e.FirstTarget.Count)}件を {Path.GetFullPath(dataFolder)} に書き出した。";
    }

    private static List<ZoneCount> Zones(Dictionary<(uint Id, string Name), int> zones) =>
        zones.OrderByDescending(z => z.Value).ThenBy(z => z.Key.Id).Select(z => new ZoneCount(z.Key.Id, z.Key.Name, z.Value)).ToList();

    private static List<TickCount> Counts(IEnumerable<int> ticks) => ticks.GroupBy(t => t).OrderBy(g => g.Key).Select(g => new TickCount(g.Key, g.Count())).ToList();

    private static void Read(string log, Dictionary<uint, Collected> collected, Totals totals)
    {
        var done = new Dictionary<(string Sequence, string Target), uint>();
        var zone = (Id: 0u, Name: "");
        var pending = new Dictionary<(string Sequence, string Target), (DateTimeOffset Time, uint Id, bool First, List<int> Group)>();
        var groups = new Dictionary<string, (Collected Owner, List<int> Ticks)>();
        using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("01|", StringComparison.Ordinal))
            {
                // 通し番号はサーバーごとに振り直される。
                Flush();
                var f = line.Split('|');
                zone = (uint.TryParse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var z) ? z : 0, f[3]);
            }
            else if (line.StartsWith("21|", StringComparison.Ordinal) || line.StartsWith("22|", StringComparison.Ordinal))
            {
                var f = line.Split('|');
                if (f.Length <= TargetIndexField || !uint.TryParse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id)
                    || f[SequenceField] == "00000000" || !DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time))
                {
                    continue;
                }

                var first = f[TargetIndexField] == "0";
                if (!collected.TryGetValue(id, out var entry))
                {
                    if (first && f[2].StartsWith("10", StringComparison.Ordinal)) totals.Excluded[id] = totals.Excluded.GetValueOrDefault(id) + 1;
                    continue;
                }

                AddEffects(entry.Effects, f);
                if (first)
                {
                    entry.Uses++;
                    if (groups.Remove(f[SequenceField], out var old)) Close(old);
                }

                if (!groups.TryGetValue(f[SequenceField], out var group))
                {
                    groups[f[SequenceField]] = group = (entry, []);
                }

                pending[(f[SequenceField], f[6])] = (time, id, first, group.Ticks);
            }
            else if (line.StartsWith("37|", StringComparison.Ordinal))
            {
                var f = line.Split('|', 6);
                if (f.Length > 5 && done.TryGetValue((f[4], f[2]), out var earlier)) collected[earlier].Repeated++;
                if (f.Length > 5 && pending.Remove((f[4], f[2]), out var start) && DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time)
                    && (time - start.Time).TotalMilliseconds is >= 0 and <= MaximumDelayMs and var delay)
                {
                    done[(f[4], f[2])] = start.Id;
                    start.Group.Add(DelayTicks.Of(delay));
                    collected[start.Id].AllTargets.Add(DelayTicks.Of(delay));
                    if (start.First)
                    {
                        collected[start.Id].Delays.Add(delay);
                        totals.Zones[zone] = totals.Zones.GetValueOrDefault(zone) + 1;
                        collected[start.Id].Zones[zone] = collected[start.Id].Zones.GetValueOrDefault(zone) + 1;
                    }
                }
            }
        }

        Flush();

        void Flush()
        {
            foreach (var group in groups.Values) Close(group);
            groups.Clear();
            pending.Clear();
            done.Clear();
        }

        static void Close((Collected Owner, List<int> Ticks) group)
        {
            if (group.Ticks.Count > 1) group.Owner.Multi.Add(group.Ticks);
        }
    }

    /// <summary>ActionEffect の行の、最初の対象の8つの効果。下1桁(2桁)が種類。</summary>
    private static void AddEffects(SortedSet<string> effects, string[] f)
    {
        for (var i = 8; i < 24; i += 2)
        {
            if (uint.TryParse(f[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var flags) && flags != 0)
            {
                switch (flags & 0xFF)
                {
                    case 0x03 or 0x05 or 0x06: effects.Add("damage"); break;
                    case 0x04: effects.Add("heal"); break;
                    case 0x0E or 0x0F: effects.Add("status"); break;
                    default: effects.Add("other"); break;
                }
            }
        }
    }

    /// <summary>採用候補をジョブごとにまとめる。クラスの技はジョブの側に載せる。</summary>
    private static string ByJob(Document document, Func<uint, string> nameOf, Func<uint, uint> parentOf)
    {
        // 上位のジョブがあるクラスは、技を両方が持つので省く。
        var all = document.Actions.SelectMany(a => a.Jobs).Distinct().ToList();
        var parents = all.Where(j => parentOf(j) != j).Select(parentOf).ToHashSet();
        var groups = document.Actions
            .Select(a => (Action: a, Jobs: a.Jobs.Where(j => !parents.Contains(j)).DefaultIfEmpty(a.Jobs[0]).ToList()))
            .GroupBy(x => x.Jobs.Count == 1 ? x.Jobs[0] : 0)
            .OrderBy(g => g.Key == 0 ? uint.MaxValue : g.Key)
            .Select(g => (Name: g.Key == 0 ? "複数のジョブで共通" : nameOf(g.Key), Actions: g.Select(x => x.Action).ToList())).ToList();
        var main = document.Zones[0];

        var text = new StringBuilder();
        text.AppendLine("# 着弾遅延の固定値の候補(ジョブ別)").AppendLine();
        text.AppendLine($"- ゲームバージョン: {document.GameVersion}。`tools/ActionTimingReport` が生成する。手で編集しない。Tooltip に表示するのは、区分が「候補」の技を `--adopt` で組み込んだものだけ。");
        text.AppendLine("- 値は、ActionEffect から EffectResult までの、先頭の対象の時間。**先頭の対象は、アクションの主対象と同じとは限らない。**");
        text.AppendLine($"- 「別エリア」は、{main.LogName} 以外での件数。0 なら、1つのエリアでしか確かめていない。");
        text.AppendLine("- 「複数対象」は、2体以上に届いた使用の回数。0 なら、2体目以降の遅れは分からない。").AppendLine();
        text.AppendLine("| ジョブ | 候補 | 保留 | 2周期 | ばらつく | 件数不足 | 適用時刻未取得 |").AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        foreach (var (name, actions) in groups)
        {
            text.AppendLine($"| {name} | {actions.Count(a => a.Adoption == Adoption.Candidate)} | {actions.Count(a => a.Adoption == Adoption.HeldForOtherTargets)} | "
                + string.Join(" | ", new[] { DelayStatus.TwoAdjacent, DelayStatus.Varied, DelayStatus.TooFew, DelayStatus.NotObserved }.Select(s => actions.Count(a => a.FirstTarget.Status == s))) + " |");
        }

        foreach (var (name, actions) in groups)
        {
            var listed = actions.Where(a => a.Adoption != Adoption.None).OrderBy(a => a.Adoption).ThenBy(a => a.Id).ToList();
            if (listed.Count == 0) continue;
            text.AppendLine().AppendLine($"## {name}").AppendLine();
            text.AppendLine("| アクション | 区分 | 件数 | 中央値 ms | 最小〜最大 | 周期 | 別エリア | 複数対象 | 効果 |").AppendLine("|---|---|---:|---:|---|---:|---:|---:|---|");
            foreach (var a in listed)
            {
                var f = a.FirstTarget;
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| {a.NameJa} ({a.Id}) | {(a.Adoption == Adoption.Candidate ? "候補" : "保留")} | {f.Count} | {f.MedianMs:0} | {f.MinMs:0}〜{f.MaxMs:0} | {f.Ticks[0].Ticks} | {a.Zones.Where(z => z.Id != main.Id).Sum(z => z.Count)} | {a.AllTargets.MultiTargetUses} | {string.Join(" ", a.Effects)} |"));
            }
        }

        return text.ToString();
    }

    private static string Summary(Document document, int known)
    {
        var entries = document.Actions;
        var text = new StringBuilder();
        text.AppendLine("# 全アクションの着弾遅延").AppendLine();
        text.AppendLine($"- ゲームバージョン: {document.GameVersion}。ACT のログ {document.LogCount}件(自分以外の使用も含む)");
        text.AppendLine("- 値は、ActionEffect から EffectResult までの、先頭の対象の時間。**先頭は ActionEffect の中の順番で、プレイヤーが指定した対象とは限らない。** 使用要求や詠唱の時間は含まない。");
        text.AppendLine($"- **偏り: 遅延の {document.LargestLogShare * 100:0.0}% が1つのログ、最も多いエリアは {document.Zones[0].LogName}({document.Zones[0].Count}件)。** ほかの日やエリアで同じになるかは、ほとんど確かめていない。");
        text.AppendLine("- 名前が同じでも ID ごとに分けている。継続効果の発生(通し番号 0)は含まない。複数の対象は先頭の1体だけを中央値などに使い、全対象の分布は JSON に残す。");
        text.AppendLine("- 対象ごとの差が、サーバーでダメージや効果が決まる時刻にあるのか、通知と HP の反映の時刻だけにあるのかは**未確認**。");
        text.AppendLine($"- データにない ID(オートアタック、アイテム、エリア専用の技など)は含めない: {document.ExcludedActions}種類、{document.ExcludedUses}回。データに PvP 版はない。");
        text.AppendLine($"- サーバーの周期は約 {DelayTicks.PeriodMs.ToString(CultureInfo.InvariantCulture)}ms とみなす(観測によるモデルで、仕様として確認したものではない)。**これより細かい差は分からない。**");
        text.AppendLine($"- 対象の {known}種類のうち、ログにあったもの {entries.Count}種類、遅延を求められたもの {entries.Count(e => e.FirstTarget.Count > 0)}種類。");
        text.AppendLine("- `tools/ActionTimingReport` で作り直せる。Tooltip に表示するのは、固定値の候補を `--adopt` で組み込んだものだけ。").AppendLine();
        text.AppendLine("| 分類 | 意味 | 種類 |").AppendLine("|---|---|---:|");
        text.AppendLine($"| 一定 | {DelayTicks.MinimumCount}件以上で、すべて同じ周期の数。**固定値の初期採用候補** | {entries.Count(e => e.Adoption == Adoption.Candidate)} |");
        text.AppendLine($"| 一定(保留) | 先頭の対象では一定だが、2体目以降で違う。先頭の対象の値は残す | {entries.Count(e => e.Adoption == Adoption.HeldForOtherTargets)} |");
        text.AppendLine($"| 2周期 | {DelayTicks.MinimumCount}件以上で、隣り合う2つの周期に分かれる | {N(DelayStatus.TwoAdjacent)} |");
        text.AppendLine($"| ばらつく | {DelayTicks.MinimumCount}件以上で、上のどちらでもない | {N(DelayStatus.Varied)} |");
        text.AppendLine($"| 件数不足 | {DelayTicks.MinimumCount}件未満 | {N(DelayStatus.TooFew)} |");
        text.AppendLine($"| 適用時刻未取得 | EffectResult を1件も観測できなかった。遅延がないという意味ではない | {N(DelayStatus.NotObserved)} |");
        Table("一定(固定値の初期採用候補)", e => e.Adoption == Adoption.Candidate);
        Table("一定(保留。対象によって違う)", e => e.Adoption == Adoption.HeldForOtherTargets);
        Table("2周期", e => e.FirstTarget.Status == DelayStatus.TwoAdjacent);
        Table("ばらつく", e => e.FirstTarget.Status == DelayStatus.Varied);
        Table("件数不足(参考)", e => e.FirstTarget.Status == DelayStatus.TooFew);
        text.AppendLine().AppendLine("## 同じ名前で ID の違う技").AppendLine();
        text.AppendLine("遅延を求められた ID が2つ以上ある名前。").AppendLine();
        text.AppendLine("| 名前 | ID ごとの最多の周期(件数) |").AppendLine("|---|---|");
        foreach (var g in entries.Where(e => e.FirstTarget.Count > 0).GroupBy(e => e.NameJa).Where(g => g.Count() > 1))
        {
            text.AppendLine($"| {g.Key} | {string.Join("、", g.Select(e => $"{e.Id}: {e.FirstTarget.Ticks.MaxBy(t => t.Count)!.Ticks}({e.FirstTarget.Count})"))} |");
        }

        text.AppendLine().AppendLine("## エリア").AppendLine();
        text.AppendLine("名前は ACT のログのまま。").AppendLine().AppendLine("| エリア | 遅延の件数 |").AppendLine("|---|---:|");
        foreach (var z in document.Zones) text.AppendLine($"| {z.LogName} (0x{z.Id:X}) | {z.Count} |");
        text.AppendLine().AppendLine("## 適用時刻未取得").AppendLine();
        text.AppendLine(string.Join("、", entries.Where(e => e.FirstTarget.Count == 0).Select(e => $"{e.NameJa}({e.Id}、{e.Uses}回)")));
        return text.ToString();

        int N(DelayStatus s) => entries.Count(e => e.FirstTarget.Status == s);

        void Table(string title, Func<Entry, bool> filter)
        {
            text.AppendLine().AppendLine($"## {title}").AppendLine();
            text.AppendLine("| アクション | 件数 | 中央値 ms | 最小〜最大 | 周期の数(件数) | 効果 | 複数対象の差(周期: 回数) | 2回目の結果 |").AppendLine("|---|---:|---:|---|---|---|---|---:|");
            foreach (var e in entries.Where(filter))
            {
                text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"| {e.NameJa} ({e.Id}) | {e.FirstTarget.Count} | {e.FirstTarget.MedianMs:0} | {e.FirstTarget.MinMs:0}〜{e.FirstTarget.MaxMs:0} | {string.Join("、", e.FirstTarget.Ticks.Select(t => $"{t.Ticks}({t.Count})"))} | {string.Join(" ", e.Effects)} | {string.Join("、", e.AllTargets.Spread.Select(t => $"{t.Ticks}: {t.Count}"))} | {(e.RepeatedResults == 0 ? "" : e.RepeatedResults)} |"));
            }
        }
    }
}
