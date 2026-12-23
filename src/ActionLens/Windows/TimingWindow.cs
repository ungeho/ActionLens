// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Numerics;
using ActionLens.Core.Localization;
using ActionLens.Core.Timing;
using ActionLens.Timing;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace ActionLens.Windows;

/// <summary>アクションの時刻を計測する、開発者向けの画面。「/actionlens timing」で開く。</summary>
public sealed class TimingWindow : Window
{
    private const int RecentCount = 12;

    private readonly ActionTimingRecorder recorder;
    private readonly ILocalizer localizer;

    public TimingWindow(ActionTimingRecorder recorder, ILocalizer localizer)
        : base("Timing###ActionLensTiming")
    {
        this.recorder = recorder;
        this.localizer = localizer;
        Size = new Vector2(760, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void PreDraw() => WindowName = $"{Get("Title")}###ActionLensTiming";

    public override void Draw()
    {
        ImGui.TextWrapped(Get("Notice"));
        ImGui.Spacing();

        if (ImGui.Button(Get(recorder.IsRunning ? "Stop" : "Start")))
        {
            if (recorder.IsRunning)
            {
                recorder.Stop();
            }
            else
            {
                recorder.Start();
            }
        }

        ImGui.SameLine();
        ImGui.TextUnformatted(Get(recorder.IsRunning ? "Running" : "Stopped"));

        if (recorder.LastError is { } error)
        {
            ImGui.TextWrapped(Fill("Error", error));
        }

        if (!recorder.IsRunning && recorder.LastFile is { } file)
        {
            ImGui.TextWrapped(Fill("Saved", file));
        }

        var measurements = recorder.Measurements;
        var counters = recorder.Counters;
        ImGui.TextUnformatted(Fill("Counts", measurements.Count, recorder.PendingCount, counters.InputsNotExecuted, counters.EffectsWithoutRequest, counters.UnmatchedEffects));
        ImGui.TextUnformatted(Fill(
            "Results", counters.ResultPackets + counters.ResultBasicPackets, counters.ResultEntries, counters.ResultsMatched, counters.ResultsNotTracked,
            counters.ResultsWithoutSequence));
        if (measurements.Any(m => m.Status == MeasurementStatus.NoResult))
        {
            ImGui.TextWrapped(Get("NoResultHint"));
        }

        ImGui.TextUnformatted(Fill("Frames", Ms(recorder.Frames.AverageMs), Ms(recorder.Frames.MaxMs)));

        ImGui.Spacing();
        ImGui.TextUnformatted(Get("Summary"));
        if (ImGui.BeginTable("##timing-summary", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            Header("Action", "Distance", "Count", "RequestToEffect", "EffectToApplied", "RequestToApplied");
            foreach (var group in TimingAggregator.Aggregate(measurements))
            {
                Row(
                    Name(group.ActionId, group.ActionName), group.Band.ToString(), Fill("CountCell", group.EffectToApplied?.Count ?? 0, group.Excluded),
                    Cell(group.RequestToEffect), Cell(group.EffectToApplied), Cell(group.RequestToApplied));
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(Get("Recent"));
        if (ImGui.BeginTable("##timing-recent", 7, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            Header("Action", "Distance", "Targets", "RequestToEffect", "EffectToApplied", "RequestToApplied", "State");
            foreach (var m in measurements.Reverse().Take(RecentCount))
            {
                var first = m.Targets.FirstOrDefault();
                Row(
                    Name(m.ActionId, m.ActionName),
                    (first?.Distance ?? m.Distance) is { } d ? d.Edge.ToString("0.0", CultureInfo.InvariantCulture) + "m" : "-",
                    m.Targets.Count.ToString(CultureInfo.InvariantCulture), Ms(m.RequestToEffectMs),
                    Ms(first == null ? null : m.EffectToAppliedMs(first)), Ms(first == null ? null : m.RequestToAppliedMs(first)),
                    string.Join(", ", m.Issues.Select(i => i.ToString()).Prepend(m.Status.ToString())));
            }

            ImGui.EndTable();
        }

        DrawCountdown();
        DrawMovement(measurements);
    }

    private void DrawCountdown()
    {
        if (recorder.CountdownCount == 0 && !recorder.IsCounting)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(Fill("Countdown", recorder.CountdownCount));
        ImGui.TextWrapped(Get(recorder.IsRunning ? "CountdownRunning" : "CountdownNotice"));
        if (recorder.IsRunning || recorder.CountdownUses.Count == 0 || !ImGui.BeginTable("##timing-countdown", 7, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            return;
        }

        Header("Action", "CountdownInput", "CountdownRequest", "CountdownEffect", "CountdownApplied", "CountdownCombat", "CountdownTargetCombat");
        foreach (var u in recorder.CountdownUses.Reverse().Take(RecentCount))
        {
            Row(
                Name(u.Measurement.ActionId, u.Measurement.ActionName), Signed(u.InputMs), Signed(u.RequestMs), Signed(u.EffectMs), Signed(u.AppliedMs),
                Signed(u.SelfCombatMs), Signed(u.TargetCombatMs));
        }

        ImGui.EndTable();
    }

    private static string Signed(double? value) => value is { } v ? v.ToString("+0;-0;0", CultureInfo.InvariantCulture) : "-";

    private void DrawMovement(IReadOnlyList<ActionMeasurement> measurements)
    {
        var moves = measurements.Where(m => m.Movement != null).Reverse().Take(RecentCount).ToList();
        if (moves.Count == 0)
        {
            return;
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(Get("Movement"));
        ImGui.TextWrapped(Get("MovementNotice"));
        if (ImGui.BeginTable("##timing-movement", 9, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            Header("Action", "Distance", "Moved", "RequestToMove", "EffectToMove", "MoveDuration", "MoveToApplied", "StopToEdge", "State");
            foreach (var m in moves)
            {
                var move = m.Movement!;
                var start = TimingAggregator.MoveStart(m);
                Row(
                    Name(m.ActionId, m.ActionName), Meters(m.Distance?.Edge), Meters(move.Distance),
                    Ms(start - m.TimeOf(TimelineEventKind.Request)), Ms(start - m.TimeOf(TimelineEventKind.EffectReceived)), Ms(move.DurationMs),
                    Ms(m.Targets.FirstOrDefault()?.AppliedMs - TimingAggregator.MoveEnd(m)),
                    move.AtEnd is { } stop ? stop.ToTargetEdge.ToString("0.00", CultureInfo.InvariantCulture) + "m" : "-",
                    string.Join(", ", move.Issues.Select(i => i.ToString()).Prepend(move.IsStationary ? Get("Stationary") : move.Class.ToString())));
            }

            ImGui.EndTable();
        }
    }

    private static string Meters(double? value) => value is { } v ? v.ToString("0.0", CultureInfo.InvariantCulture) + "m" : "-";

    private void Header(params string[] keys)
    {
        foreach (var key in keys)
        {
            ImGui.TableSetupColumn(Get($"Column.{key}"));
        }

        ImGui.TableHeadersRow();
    }

    private static void Row(params string[] cells)
    {
        ImGui.TableNextRow();
        foreach (var cell in cells)
        {
            ImGui.TableNextColumn();
            ImGui.TextWrapped(cell);
        }
    }

    private static string Name(uint id, string? name) => string.IsNullOrEmpty(name) ? id.ToString(CultureInfo.InvariantCulture) : $"{name} ({id})";

    private string Cell(TimingSummary? s) => s == null ? "-" : Fill("SummaryCell", Ms(s.Median), Ms(s.Minimum), Ms(s.Maximum));

    private static string Ms(double? value) => value is { } v ? v.ToString("0", CultureInfo.InvariantCulture) : "-";

    private string Get(string key) => localizer.Get($"Timing.{key}");

    private string Fill(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, Get(key), args);
}
