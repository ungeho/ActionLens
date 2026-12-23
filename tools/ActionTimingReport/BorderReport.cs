using System.Globalization;
using System.Text;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>
/// 軽減が間に合う境目の検証用。自分が受けた、詠唱のある敵の攻撃を1回ずつ並べ、防御の効果が付いた時刻を、
/// 攻撃の詠唱の完了、ActionEffect、着弾(EffectResult)と比べる。
/// 名前、キャラクターの ID は出力しない(状態とアクションの名前は、ゲームデータのもの)。
/// </summary>
static class BorderReport
{
    private const double CastSlackSeconds = 3, AfterLandingSeconds = 1.5;

    /// <summary>ACTログの時刻は受信の時刻。同じサーバーの周期(約44ms)の通知は、これより近い時刻に並ぶ。</summary>
    private const double SameTickSeconds = 0.02;

    private enum Phase { BeforeEffect, SameTick, BetweenEffectAndLanding, AfterLanding }

    /// <param name="AddT">状態の付与の行の時刻。</param>
    /// <param name="UseT">その状態を付けた自分のアクションの ActionEffect。見つからなければ null。</param>
    private sealed record Mitigation(uint Status, string Name, uint Action, double AddT, double? UseT);

    /// <param name="Run">ログの中で、エリアに入った回の番号。</param>
    /// <param name="Job">自分のジョブ(ClassJob の ID)。ジョブによって受けるダメージが大きく違うので、ジョブごとに比べる。</param>
    /// <param name="Others">攻撃の時点で付いていた、防御以外の状態。被ダメージ上昇などを見分けるため。</param>
    /// <param name="HpAtEffect">着弾の直前の自分の HP。ActionEffect の行の HP から始め、着弾までに届いた HP の行(自然回復など)で更新する。</param>
    /// <param name="ShieldBefore">ActionEffect より前に届いた最後のバリア残量(最大 HP に対する%)。ログの値は遅れて届くことがある。</param>
    /// <param name="ShieldAfter">着弾の後、2秒以内に届いた最初のバリア残量。</param>
    private sealed record Hit(
        int Log, int Run, uint Job, uint Action, string ActionName, double CastStart, double CastSeconds, double EffectT, double? LandT, long Damage, uint Flags,
        List<Mitigation> Mitigations, List<string> Others, int HpAtEffect, int? HpAtLanding, int? ShieldBefore, int? ShieldAtLanding, int? ShieldAfter);

    public static string Write(IReadOnlyList<string> logs, string folder, HashSet<uint>? enemyActions)
    {
        var defense = DefenseOnsetSet.LoadEmbedded();
        var statusToAction = defense.Entries.SelectMany(e => e.DefensiveStatuses.Select(s => (s.StatusId, e.ActionId))).GroupBy(x => x.StatusId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ActionId).ToHashSet());
        var hits = new List<Hit>();
        for (var i = 0; i < logs.Count; i++)
        {
            Read(logs[i], i, hits, statusToAction, enemyActions);
        }

        var text = new StringBuilder();
        text.AppendLine("# 軽減が間に合う境目の検証").AppendLine();
        text.AppendLine($"`ActionTimingReport --border` の出力。ACT のログ {logs.Count}件。手順は docs/防御技の効果適用タイミング.md の第12章。").AppendLine();
        text.AppendLine("- 時刻はサーバーの時刻(約44ms の刻み)。「詠唱の完了」は、詠唱の行の時刻に詠唱時間を足した値。");
        text.AppendLine("- 「使用」は、軽減の ActionEffect。ボタンを押したのは、その約0.03〜0.11秒前(1つの通信環境)。");
        text.AppendLine("- 「比」は、同じ攻撃・同じジョブで、防御の効果が何も付いていない回の中央値に対するダメージの比。ダメージには約±5%の乱数があり、被ダメージ上昇などの状態(「ほかの状態」)でも変わる。");
        text.AppendLine("- 「HPの減り」は、着弾の直前の HP(ActionEffect の行の HP を、間に届いた HP の行で更新した値)から、着弾(EffectResult)の HP を引いた値。");
        text.AppendLine("- 「バリア」は、バリア残量(最大 HP に対する%)の、ActionEffect の前 → 着弾 → 着弾の後。空欄は、ログに値がない。");
        text.AppendLine("- 既存のログでは、ActionEffect のダメージは、すでに付いていたバリアの吸収を引いた値で、HP の減りと同じだった(docs/防御技の効果適用タイミング.md 12.2)。").AppendLine();
        foreach (var group in hits.GroupBy(h => (h.Action, h.Job)).OrderBy(g => g.Key.Action).ThenByDescending(g => g.Count()))
        {
            var baseline = group.Where(h => h.Mitigations.All(m => Of(h, m) == Phase.AfterLanding))
                .Select(h => (double)h.Damage).Order().ToList();
            var median = baseline.Count == 0 ? (double?)null : DefenseReport.Median(baseline);
            var first = group.First();
            text.AppendLine(CultureInfo.InvariantCulture, $"## {first.ActionName} ({first.Action})・ジョブ {first.Job}").AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture,
                $"詠唱時間 {first.CastSeconds:0.0#}秒。防御の効果のない回 {baseline.Count}件、ダメージの中央値 {(median is { } md ? md.ToString("0", CultureInfo.InvariantCulture) : "—")}。").AppendLine();
            text.AppendLine("| 回 | 詠唱の完了→ActionEffect | ActionEffect→着弾 | ダメージ | 比 | HPの減り | バリア | 防御の効果 | 区分 | 使用は詠唱の完了の | 付与は ActionEffect の | 付与は着弾の | ほかの状態 |");
            text.AppendLine("|---|---:|---:|---:|---:|---:|---|---|---|---:|---:|---:|---|");
            foreach (var h in group.OrderBy(h => h.Log).ThenBy(h => h.EffectT))
            {
                var castEnd = h.CastStart + h.CastSeconds;
                var relevant = h.Mitigations.Where(m => m.AddT <= (h.LandT ?? h.EffectT) + AfterLandingSeconds).ToList();
                var ratio = median is { } b && b > 0 ? (h.Damage / b).ToString("0.00", CultureInfo.InvariantCulture) : "—";
                var head = FormattableString.Invariant(
                    $"| {h.Log + 1}-{h.Run} | {Ms(h.EffectT - castEnd)} | {(h.LandT is { } l ? Ms(l - h.EffectT) : "—")} | {h.Damage} | {ratio} | {(h.HpAtLanding is { } hl ? h.HpAtEffect - hl : "—")} | {P(h.ShieldBefore)}→{P(h.ShieldAtLanding)}→{P(h.ShieldAfter)} |");
                if (relevant.Count == 0)
                {
                    text.AppendLine(head + " なし | 軽減なし | — | — | — | " + string.Join("、", h.Others) + " |");
                    continue;
                }

                foreach (var m in relevant)
                {
                    text.AppendLine(head + FormattableString.Invariant(
                        $" {m.Name} | {Label(Of(h, m))} | {(m.UseT is { } u ? Signed(u - castEnd) : "—")} | {Signed(m.AddT - h.EffectT)} | {(h.LandT is { } land ? Signed(m.AddT - land) : "—")} | {string.Join("、", h.Others)} |"));
                }
            }

            text.AppendLine();
            text.AppendLine("| 区分 | 回数 | 比の中央値 | 比の範囲 |").AppendLine("|---|---:|---:|---:|");
            foreach (var phase in new[] { "軽減なし", Label(Phase.BeforeEffect), Label(Phase.SameTick), Label(Phase.BetweenEffectAndLanding), Label(Phase.AfterLanding) })
            {
                var ratios = group.Where(h => Classify(h) == phase && median > 0).Select(h => h.Damage / median!.Value).Order().ToList();
                if (ratios.Count > 0)
                {
                    text.AppendLine(FormattableString.Invariant($"| {phase} | {ratios.Count} | {DefenseReport.Median(ratios):0.00} | {ratios[0]:0.00}〜{ratios[^1]:0.00} |"));
                }
            }

            text.AppendLine();
        }

        var path = Path.Combine(folder, $"border-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.md");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, text.ToString().ReplaceLineEndings("\n"));
        return $"自分が受けた詠唱のある攻撃 {hits.Count}件を、{path} に書き出した。";

        // 1回の攻撃に防御の効果が2つ以上あれば、最も早い区分で分類する。
        static string Classify(Hit h)
        {
            var phases = h.Mitigations.Where(m => m.AddT <= (h.LandT ?? h.EffectT) + AfterLandingSeconds).Select(m => Of(h, m)).ToList();
            return phases.Count == 0 ? "軽減なし" : Label(phases.Min());
        }
    }

    private static Phase Of(Hit h, Mitigation m) =>
        m.AddT < h.EffectT - SameTickSeconds ? Phase.BeforeEffect
        : m.AddT <= h.EffectT + SameTickSeconds ? Phase.SameTick
        : h.LandT is not { } land || m.AddT < land - 0.0005 ? Phase.BetweenEffectAndLanding
        : Phase.AfterLanding;

    private static string Label(Phase phase) => phase switch
    {
        Phase.BeforeEffect => "ActionEffect より前に付いた",
        Phase.SameTick => "ActionEffect と同じ周期に付いた",
        Phase.BetweenEffectAndLanding => "ActionEffect の後、着弾の前に付いた",
        _ => "着弾の後に付いた",
    };

    private static string P(int? percent) => percent is { } p ? FormattableString.Invariant($"{p}%") : " ";

    private static string Ms(double seconds) => FormattableString.Invariant($"{Math.Round(seconds * 1000)} ms");

    private static string Signed(double seconds) => FormattableString.Invariant($"{(seconds >= 0 ? "+" : "−")}{Math.Abs(Math.Round(seconds * 1000))} ms");

    private static void Read(string file, int log, List<Hit> hits, Dictionary<uint, HashSet<uint>> statusToAction, HashSet<uint>? enemyActions)
    {
        var me = string.Empty;
        uint job = 0;
        var run = 0;
        var casts = new Dictionary<(string, uint), (double T, double Seconds)>();
        var active = new Dictionary<uint, (double T, string Name)>();
        var adds = new List<(double T, uint Status, string Name)>();
        var uses = new List<(double T, uint Action)>();
        var pending = new Dictionary<string, Hit>();
        int? shield = null;
        int? hpNow = null;
        var awaitingShield = new List<(double T, int Index)>();
        var runHits = new List<Hit>();
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('|');
            if (f.Length < 3 || !DateTimeOffset.TryParse(f[1], CultureInfo.InvariantCulture, out var time))
            {
                continue;
            }

            var t = time.ToUnixTimeMilliseconds() / 1000.0;
            switch (f[0])
            {
                case "01":
                    Finish();
                    run++;
                    active.Clear();
                    casts.Clear();
                    shield = null;
                    break;
                case "02": me = f[2]; break;
                case "03" when f.Length > 4 && f[2] == me: job = Hex(f[4]); break;
                case "20" when f.Length > 8 && f[2].StartsWith('4') && double.TryParse(f[8], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds):
                    casts[(f[2], Hex(f[4]))] = (t, seconds);
                    break;
                case "26" when f.Length > 7 && f[7] == me:
                    active[Hex(f[2])] = (t, f[3]);
                    adds.Add((t, Hex(f[2]), f[3]));
                    break;
                case "30" when f.Length > 7 && f[7] == me: active.Remove(Hex(f[2])); break;
                case "37" or "38" when f.Length > 9 && f[2] == me:
                    int? reported = int.TryParse(f[9], CultureInfo.InvariantCulture, out var s) ? s : null;
                    if (reported != null)
                    {
                        // 着弾の後に届いた最初のバリア残量を、着弾を待っていた攻撃に記録する。
                        foreach (var (landed, index) in awaitingShield.Where(a => t > a.T + 0.0005 && t <= a.T + 2).ToList())
                        {
                            runHits[index] = runHits[index] with { ShieldAfter = reported };
                            awaitingShield.Remove((landed, index));
                        }
                    }

                    if (f[0] == "37" && pending.Remove(f[4], out var hit))
                    {
                        runHits.Add(hit with { HpAtEffect = hpNow ?? hit.HpAtEffect, LandT = t, HpAtLanding = int.TryParse(f[5], CultureInfo.InvariantCulture, out var v) ? v : null, ShieldAtLanding = reported });
                        awaitingShield.Add((t, runHits.Count - 1));
                    }

                    shield = reported ?? shield;
                    hpNow = int.TryParse(f[5], CultureInfo.InvariantCulture, out var listed) ? listed : hpNow;
                    break;
                case "39" when f.Length > 4 && f[2] == me:
                    hpNow = int.TryParse(f[4], CultureInfo.InvariantCulture, out var updated) ? updated : hpNow;
                    break;
                case "21" or "22" when f.Length > 46:
                    var action = Hex(f[4]);
                    if (f[2] == me)
                    {
                        uses.Add((t, action));
                        break;
                    }

                    if (!f[2].StartsWith('4') || f[6] != me || (enemyActions != null && !enemyActions.Contains(action))
                        || !casts.TryGetValue((f[2], action), out var cast) || cast.Seconds <= 0 || t - cast.T > cast.Seconds + CastSlackSeconds)
                    {
                        break;
                    }

                    var effect = Enumerable.Range(4, 8).Select(i => (Flags: Hex(f[2 * i]), Value: Hex(f[(2 * i) + 1]))).FirstOrDefault(e => (e.Flags & 0xFF) == 3);
                    if (effect.Flags == 0)
                    {
                        break;
                    }

                    var damage = (effect.Value & 0x4000) != 0 ? ((effect.Value & 0xFF) << 16) | (effect.Value >> 16) : effect.Value >> 16;
                    var others = active.Where(a => !statusToAction.ContainsKey(a.Key)).Select(a => a.Value.Name).Order(StringComparer.Ordinal).ToList();
                    // 攻撃の時点で付いていた防御の効果。詠唱の前から付いていたものを含む。
                    var current = active.Where(a => statusToAction.ContainsKey(a.Key))
                        .Select(a => new Mitigation(a.Key, a.Value.Name, 0, a.Value.T, null)).ToList();
                    pending[f[44]] = new(log, run, job, action, f[5], cast.T, cast.Seconds, t, null, damage, effect.Flags, current, others,
                        int.TryParse(f[24], CultureInfo.InvariantCulture, out var hpBefore) ? hpBefore : 0, null, shield, null, null);
                    hpNow = hpBefore > 0 ? hpBefore : hpNow;
                    break;
            }
        }

        Finish();

        // 攻撃の詠唱の開始から、着弾の後までに付いた(または付いていた)防御の効果を、攻撃ごとに結び付ける。
        void Finish()
        {
            foreach (var h in runHits.Concat(pending.Values))
            {
                var land = h.LandT ?? h.EffectT;
                var related = adds.Where(a => statusToAction.ContainsKey(a.Status) && a.T > h.CastStart - 30 && a.T <= land + AfterLandingSeconds)
                    .GroupBy(a => a.Status).Select(g => g.Last(a => a.T <= land + AfterLandingSeconds)).ToList();
                foreach (var a in related)
                {
                    // 詠唱の前に付いたものは、攻撃の時点で付いていたもの(上)だけを使う。消えた後のものを数えないため。
                    var known = h.Mitigations.FindIndex(m => m.Status == a.Status && Math.Abs(m.AddT - a.T) < 0.0005);
                    if (a.T < h.CastStart - 0.0005 && known < 0)
                    {
                        continue;
                    }

                    if (known >= 0)
                    {
                        h.Mitigations.RemoveAt(known);
                    }

                    var use = uses.LastOrDefault(u => statusToAction[a.Status].Contains(u.Action) && u.T <= a.T + 0.0005 && u.T > a.T - 2);
                    h.Mitigations.Add(new(a.Status, a.Name, use.Action, a.T, use.Action == 0 ? null : use.T));
                }

                hits.Add(h);
            }

            runHits.Clear();
            pending.Clear();
            awaitingShield.Clear();
        }
    }

    private static uint Hex(string s) => uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
