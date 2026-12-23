using System.Globalization;
using System.Text;
using ActionLens.Core.Timing;

namespace ActionTimingReport;

/// <summary>プラグインの計測結果の集計。</summary>
static class SessionReport
{
    public static string Summary(IReadOnlyList<(string File, TimingSession Session)> sessions)
    {
        var text = new StringBuilder();
        var all = sessions.SelectMany(s => s.Session.Measurements).ToList();
        text.AppendLine("# アクションの時刻の計測").AppendLine();
        text.AppendLine("値は中央値 [最小〜最大] ms。すべて、このクライアントが処理した時刻から求めた。").AppendLine();
        text.AppendLine("| ファイル | ゲーム | 記録 | フレーム間隔 平均/最大 ms | 計測に影響しうるプラグイン | 停止 |").AppendLine("|---|---|---:|---|---|---|");
        foreach (var (file, s) in sessions)
        {
            text.AppendLine($"| {file} | {s.GameVersion} | {s.Measurements.Count} | {N(s.Frames.AverageMs, 1)} / {N(s.Frames.MaxMs, 1)} | {(s.TimingPlugins.Count == 0 ? "なし" : string.Join("、", s.TimingPlugins))} | {s.StopReason} |");
        }

        if (sessions.Select(s => s.Session.GameVersion).Distinct().Count() > 1)
        {
            text.AppendLine().AppendLine("**注意: ゲームのバージョンが違う計測が混ざっている。** 下の集計は分けていない。");
        }

        text.AppendLine().AppendLine("## 距離ごと").AppendLine();
        text.AppendLine("距離は、双方のヒットボックスを除いた水平距離。範囲攻撃は、先頭の対象の1件だけを使う。").AppendLine();
        Table(TimingAggregator.Aggregate(all), g => g.Band.ToString());
        text.AppendLine().AppendLine("## 全距離").AppendLine();
        Table(TimingAggregator.Aggregate(all, byDistance: false), _ => "全体");

        var spreads = all.Where(m => m.IsReliable && TimingAggregator.SpreadMs(m) != null).GroupBy(m => m.ActionId).OrderBy(g => g.Key).ToList();
        if (spreads.Count > 0)
        {
            text.AppendLine().AppendLine("## 複数の対象での、最初と最後の適用の差").AppendLine();
            text.AppendLine("| アクション | 差 ms | 件数 |").AppendLine("|---|---|---:|");
            foreach (var g in spreads)
            {
                var s = TimingSummary.Of(g.Select(m => TimingAggregator.SpreadMs(m)!.Value))!;
                text.AppendLine($"| {Name(g.First())} | {Cell(s)} | {s.Count} |");
            }
        }

        Movement(text, all);
        text.AppendLine().AppendLine("## 結果と注意").AppendLine();
        text.AppendLine("| 項目 | 件数 |").AppendLine("|---|---:|");
        foreach (var g in all.GroupBy(m => m.Status).OrderBy(g => g.Key)) text.AppendLine($"| 状態 {g.Key} | {g.Count()} |");
        foreach (var g in all.SelectMany(m => m.Issues).GroupBy(i => i).OrderBy(g => g.Key)) text.AppendLine($"| 注意 {g.Key} | {g.Count()} |");
        text.AppendLine($"| 実行されなかった入力 | {sessions.Sum(s => s.Session.Counters.InputsNotExecuted)} |");
        text.AppendLine($"| 予約済みの再入力 | {sessions.Sum(s => s.Session.Counters.RepeatedInputs)} |");
        text.AppendLine($"| 入力によらない自分の ActionEffect | {sessions.Sum(s => s.Session.Counters.EffectsWithoutRequest)} |");
        text.AppendLine($"| 対応付けできない ActionEffect | {sessions.Sum(s => s.Session.Counters.UnmatchedEffects)} |");
        text.AppendLine($"| 別スレッドで届いた出来事 | {sessions.Sum(s => s.Session.Counters.OffThreadEvents)} |");
        Diagnostics(text, sessions, all);
        return text.ToString();

        void Table(IReadOnlyList<TimingGroup> groups, Func<TimingGroup, string> label)
        {
            text.AppendLine("| アクション | 距離 | 件数 | 除外 | 要求→ActionEffect | ActionEffect→適用 | 要求→適用 |").AppendLine("|---|---|---:|---:|---|---|---|");
            foreach (var g in groups)
            {
                text.AppendLine($"| {g.ActionName} ({g.ActionId}) | {label(g)} | {g.EffectToApplied?.Count ?? 0} | {g.Excluded} | {Cell(g.RequestToEffect)} | {Cell(g.EffectToApplied)} | {Cell(g.RequestToApplied)} |");
            }
        }
    }

    private static void Movement(StringBuilder text, IReadOnlyList<ActionMeasurement> all)
    {
        var moves = all.Where(m => m.Movement != null).ToList();
        if (moves.Count == 0)
        {
            return;
        }

        text.AppendLine().AppendLine("## 移動スキル").AppendLine();
        text.AppendLine("このクライアントの座標をフレームごとに調べた値で、サーバー側の位置ではない。距離は要求した時点のもの。開始の誤差は、動く前と動いた後の確認の間隔。").AppendLine();
        text.AppendLine("移動の成否は、効果の適用(EffectResult)とは別に判定する。「適用なし」は、状態が NoResult でも移動は測れたもので、除外には数えない。").AppendLine();
        text.AppendLine("| アクション | 距離 | 移動 | うち適用なし | 移動なし | 除外 | 入力→開始(先行入力を除く) | 要求→開始 | 要求→0.1m | ActionEffect→開始 | 移動時間 | 要求→完了 | 完了→適用 | 移動距離 m | 開始の誤差 | 開始が ActionEffect より 前/同じフレーム/後 |");
        text.AppendLine("|---|---|---:|---:|---:|---:|---|---|---|---|---|---|---|---|---|---|");
        foreach (var g in TimingAggregator.AggregateMovement(moves))
        {
            var used = g.BeforeEffect + g.SameFrame + g.AfterEffect;
            text.AppendLine($"| {g.ActionName} ({g.ActionId}) | {g.Band} | {used} | {g.WithoutResult} | {g.Stationary} | {g.Excluded} | {Cell(g.InputToStart)} | {Cell(g.RequestToStart)} | {Cell(g.RequestToMoved)} | {Cell(g.EffectToStart)} | {Cell(g.Duration)} | {Cell(g.RequestToEnd)} | {Cell(g.EndToApplied)} | {Cell(g.Distance)} | {Cell(g.Uncertainty)} | {g.BeforeEffect}/{g.SameFrame}/{g.AfterEffect} |");
        }

        text.AppendLine().AppendLine("### 停止位置(対象が動かなかった移動。m)").AppendLine();
        text.AppendLine("距離は水平。「対象の外縁まで」は自分の中心から、「すき間」は自分の外縁から測る。").AppendLine();
        text.AppendLine("| アクション | 方式 | 対象 | 自分の半径 | 対象の半径 | 件数 | 中心間 | 対象の外縁まで | すき間 |").AppendLine("|---|---|---|---:|---:|---:|---|---|---|");
        foreach (var g in TimingAggregator.AggregateStops(moves))
        {
            text.AppendLine($"| {g.ActionName} ({g.ActionId}) | {g.Kind?.ToString() ?? "記録なし"} | {g.TargetKind?.ToString() ?? "記録なし"} | {N(g.SelfRadius, 2)} | {N(g.TargetRadius, 2)} | {g.Center.Count} | {Meters(g.Center)} | {Meters(g.ToTargetEdge)} | {Meters(g.Gap)} |");
        }

        var still = TimingAggregator.AggregateStationary(moves);
        if (still.Count > 0)
        {
            text.AppendLine().AppendLine("### 移動しなかった使用(正常な結果。要求した時点の距離 m)").AppendLine();
            text.AppendLine("使用が認められ、要求から1.3秒以上の間、座標が変わらなかったもの。負の値は、対象のヒットボックスとの重なり。").AppendLine();
            text.AppendLine("| アクション | 自分の半径 | 対象の半径 | 件数 | 中心間 | 対象の外縁まで | すき間 | 要求→適用 ms |").AppendLine("|---|---:|---:|---:|---|---|---|---|");
            foreach (var g in still)
            {
                text.AppendLine($"| {g.ActionName} ({g.ActionId}) | {N(g.SelfRadius, 2)} | {N(g.TargetRadius, 2)} | {g.Center.Count} | {Meters(g.Center)} | {Meters(g.ToTargetEdge)} | {Meters(g.Gap)} | {Cell(g.RequestToApplied)} |");
            }
        }

        text.AppendLine().AppendLine("### 1回ごと(除外したものも含む。時刻は要求からの ms)").AppendLine();
        text.AppendLine("内部の印は、ゲームが持つ値をそのまま並べたもの。移動スキルとの関係は、この表で確かめる。").AppendLine();
        text.AppendLine("| # | アクション | 距離 m | ActionEffect | 開始 | 完了 | 適用 | 移動 m | 最高速 m/s | 対象の方向との角度 | 自分の向きとの角度 | 停止: 中心間 m | 停止: 対象の外縁まで m | 指定した地点との差 m | 経路移動の印 | ノックバックの印 | 分類と注意 |");
        text.AppendLine("|---:|---|---:|---:|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|---|---|");
        foreach (var m in moves)
        {
            var v = m.Movement!;
            var zero = m.TimeOf(TimelineEventKind.Request) ?? 0;
            text.AppendLine($"| {m.Index} | {Name(m)} | {N(m.Distance?.Edge, 1)} | {N(m.RequestToEffectMs, 0)} | {Range(v.Start, zero)} | {Range(v.End, zero)} | {(m.Targets.FirstOrDefault()?.AppliedMs is { } applied ? N(applied - zero, 0) : "なし")} | {N(v.Distance, 2)} | {N(v.PeakSpeed, 0)} | {N(v.AngleToTarget, 0)} | {N(v.AngleToFacing, 0)} | {N(v.AtEnd?.Center, 3)} | {N(v.AtEnd?.ToTargetEdge, 3)} | {N(v.EndToLocation, 3)} | {Spans(v.ForcedSpans, zero)} | {Spans(v.KnockbackSpans, zero)} | {string.Join(" ", v.Issues.Select(i => i.ToString()).Prepend(v.Class.ToString()))} |");
        }
    }

    private static string Meters(TimingSummary s) => $"{N(s.Median, 3)} [{N(s.Minimum, 3)}〜{N(s.Maximum, 3)}]";

    private static string Range(FrameEdge? edge, double zero) => edge == null ? "—" : $"{N(edge.AfterMs - zero, 0)}〜{N(edge.Ms - zero, 0)}";

    private static string Spans(IReadOnlyList<SignalSpan>? spans, double zero) => spans == null ? "読めない"
        : spans.Count == 0 ? "立たない"
        : string.Join("、", spans.Select(s => $"{N(s.On.Ms - zero, 0)}→{(s.Off == null ? "?" : N(s.Off.Ms - zero, 0))}"));

    /// <summary>EffectResult が届いていないのか、届いたのに対応付けできなかったのかを分ける。</summary>
    private static void Diagnostics(StringBuilder text, IReadOnlyList<(string File, TimingSession Session)> sessions, IReadOnlyList<ActionMeasurement> all)
    {
        text.AppendLine().AppendLine("## EffectResult の診断").AppendLine();
        text.AppendLine("| ファイル | フック | 呼び出し 通常/Basic | 件数 | 対応 | ほかのアクション | 通し番号なし | 再生 |").AppendLine("|---|---|---|---:|---:|---:|---:|---:|");
        foreach (var (file, s) in sessions)
        {
            var c = s.Counters;
            text.AppendLine(s.Hooks == null
                ? $"| {file} | 記録なし(診断を加える前の計測) | — | — | — | — | — | — |"
                : $"| {file} | {string.Join("、", s.Hooks.Select(h => $"{h.Name} {h.Rva} {(h.Enabled ? "有効" : "無効")}"))} | {c.ResultPackets} / {c.ResultBasicPackets} | {c.ResultEntries} | {c.ResultsMatched} | {c.ResultsNotTracked} | {c.ResultsWithoutSequence} | {c.ResultsFromReplay} |");
        }

        var missing = all.Where(m => m.Targets.Any(t => t.AppliedMs == null)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        text.AppendLine().AppendLine("適用を観測できなかった使用。「待つ間の件数」は、ほかのキャラクターの分も含む EffectResult の件数。").AppendLine();
        text.AppendLine("| アクション | 対象の種類の ID | 最大 HP | 状態 | 件数 | 待つ間の件数 |").AppendLine("|---|---:|---:|---|---:|---:|");
        foreach (var g in missing.SelectMany(m => m.Targets.Where(t => t.AppliedMs == null).Select(t => (M: m, T: t))).GroupBy(x => (Name(x.M), x.T.BaseId, x.T.MaxHp, x.M.Status)))
        {
            text.AppendLine($"| {g.Key.Item1} | {g.Key.BaseId} | {g.Key.MaxHp?.ToString(CultureInfo.InvariantCulture) ?? "—"} | {g.Key.Status} | {g.Count()} | {g.Sum(x => x.M.ResultsWhileWaiting)} |");
        }

        if (missing.Any(m => m.Targets.Any(t => t.AppliedMs == null && t.BaseId == HpLockedDummy)))
        {
            text.AppendLine().AppendLine($"種類の ID {HpLockedDummy} は、HP の減らない木人。ダメージだけの攻撃では EffectResult が送られないことを、最大 HP 44 のもので確かめている。HP の減る敵で測り直す。");
        }
    }

    /// <summary>最大 HP が 44 の木人。ACT のログで、ダメージだけの攻撃 476 件のすべてに 37 行がなかった。</summary>
    private const uint HpLockedDummy = 901;

    /// <summary>1行が、1回の使用の1体分。対象のない使用も1行残す。</summary>
    public static string Csv(IReadOnlyList<(string File, TimingSession Session)> sessions)
    {
        var text = new StringBuilder("file,index,action_id,action_name,job,level,cast_ms,input,status,issues,reliable,target_index,target_count,target_kind,base_id,edge_m,center_m,vertical_m,"
            + "input_to_request_ms,request_to_effect_ms,effect_to_applied_ms,request_to_applied_ms,hp_changed,is_basic,lock_after_request_s,lock_before_effect_s,lock_packet_s,lock_after_effect_s,max_frame_ms,target_max_hp,global_sequence,waited_ms,results_while_waiting,hp_at_effect,hp_after_effect,hp_before_result,hp_packet,hp_after_result,effect_to_hp_changed_ms,"
            + "request_edge_m,move_class,move_issues,move_reliable,move_order,request_to_move_start_ms,move_start_uncertainty_ms,effect_to_move_start_ms,request_to_move_end_ms,move_duration_ms,move_end_to_applied_ms,move_distance_m,move_peak_mps,move_angle_to_target,move_final_edge_m,move_target_moved_m,move_max_frame_ms,move_kind,move_target_kind,self_radius_m,target_radius_m,request_to_moved_ms,start_center_m,end_center_m,end_to_target_edge_m,end_gap_m,start_target_toward_m,end_target_toward_m,end_to_location_m,move_stationary,request_center_m,request_to_target_edge_m,request_gap_m,move_angle_to_facing\n");
        foreach (var (file, session) in sessions)
        foreach (var m in session.Measurements)
        foreach (var t in m.Targets.Cast<TargetMeasurement?>().DefaultIfEmpty())
        {
            var d = t?.Distance ?? m.Distance;
            var a = m.AnimationLock;
            var v = m.Movement;
            text.AppendJoin(',', file, m.Index, m.ActionId, '"' + m.ActionName?.Replace("\"", "\"\"") + '"', m.Job, m.Level, m.CastMs, m.Input, m.Status, string.Join(' ', m.Issues), m.IsReliable,
                t?.Index, m.Targets.Count, t?.Kind, t?.BaseId, N(d?.Edge, 3), N(d?.Center, 3), N(d?.Vertical, 3),
                N(m.TimeOf(TimelineEventKind.Request) - m.TimeOf(TimelineEventKind.Input), 3), N(m.RequestToEffectMs, 3),
                N(t == null ? null : m.EffectToAppliedMs(t), 3), N(t == null ? null : m.RequestToAppliedMs(t), 3), t?.HpChanged, t?.IsBasic,
                N(a.AfterRequest, 3), N(a.BeforeEffect, 3), N(a.Packet, 3), N(a.AfterEffect, 3), N(m.MaxFrameMs, 3),
                t?.MaxHp, m.GlobalSequence?.ToString("X8", CultureInfo.InvariantCulture), N(m.WaitedMs, 3), m.ResultsWhileWaiting,
                t?.Hp?.AtEffect, t?.Hp?.AfterEffect, t?.Hp?.BeforeResult, t?.Hp?.Packet, t?.Hp?.AfterResult,
                N(m.Events.FirstOrDefault(e => e.Kind == TimelineEventKind.HpChanged && e.TargetIndex == t?.Index)?.Ms - m.TimeOf(TimelineEventKind.EffectReceived), 3),
                N(m.Distance?.Edge, 3), v?.Class, v == null ? null : string.Join(' ', v.Issues), v?.IsReliable, v?.Order,
                N(v?.Start?.Ms - m.TimeOf(TimelineEventKind.Request), 3), N(v?.Start?.UncertaintyMs, 3), N(v?.Start?.Ms - m.TimeOf(TimelineEventKind.EffectReceived), 3),
                N(v?.End?.Ms - m.TimeOf(TimelineEventKind.Request), 3), N(v?.DurationMs, 3), N(t?.AppliedMs - v?.End?.Ms, 3), N(v?.Distance, 3), N(v?.PeakSpeed, 1),
                N(v?.AngleToTarget, 1), N(v?.FinalEdge, 3), N(v?.TargetMoved, 3), N(v?.MaxFrameMs, 3),
                v?.Kind, v?.TargetKind, N(m.Distance?.SelfRadius, 3), N(m.Distance?.TargetRadius, 3), N(v?.Moved?.Ms - m.TimeOf(TimelineEventKind.Request), 3),
                N(v?.AtStart?.Center, 4), N(v?.AtEnd?.Center, 4), N(v?.AtEnd?.ToTargetEdge, 4), N(v?.AtEnd?.Gap, 4), N(v?.AtStart?.TargetToward, 3), N(v?.AtEnd?.TargetToward, 3), N(v?.EndToLocation, 3),
                v?.IsStationary, N(v?.AtRequest?.Center, 4), N(v?.AtRequest?.ToTargetEdge, 4), N(v?.AtRequest?.Gap, 4), N(v?.AngleToFacing, 1)).Append('\n');
        }

        return text.ToString();
    }

    static string Name(ActionMeasurement m) => $"{m.ActionName} ({m.ActionId})";

    static string Cell(TimingSummary? s) => s == null ? "—" : $"{N(s.Median, 1)} [{N(s.Minimum, 1)}〜{N(s.Maximum, 1)}]";

    static string N(double? value, int digits) => value is { } v ? v.ToString("F" + digits, CultureInfo.InvariantCulture) : string.Empty;
}
