// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Runtime.InteropServices;
using ActionLens.Core.Areas;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Figures;
using ActionLens.Core.Ranges;
using ActionLens.Core.Timing;
using ActionLens.Localization;
using ActionLens.Core.Tooltip;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text;
using Lumina.Text.ReadOnly;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace ActionLens.Tooltip;

/// <summary>
/// アクション Tooltip(addon "ActionDetail")の説明文に、補足情報を追記する。
/// </summary>
/// <remarks>
/// <para>
/// 方式: <see cref="IAddonLifecycle"/> の <see cref="AddonEvent.PreRequestedUpdate"/> で、
/// addon が StringArrayData を読む直前に説明文の欄へ追記する。
/// フックやシグネチャを自前で持たないので、パッチごとの保守が少ない。
/// </para>
/// <para>
/// 安全策: StringArrayData の欄の位置は、SimpleTweaks の ActionTooltipField(0 = 名前、13 = 説明文)に基づく。
/// 欄の位置がずれた場合にレイアウトを壊さないよう、0 番の名前がゲームデータのアクション名と一致したときだけ追記する。
/// </para>
/// </remarks>
public sealed unsafe class ActionTooltipAugmenter : IDisposable
{
    public const string AddonName = "ActionDetail";
    internal const int NameField = 0;
    internal const int RangeField = 4;
    internal const int DescriptionField = 13;

    // ゲームの Tooltip が見出しに使っている色(説明文マクロの colortype(504) / edgecolortype(505))。
    private const ushort LabelColor = 504;
    private const ushort LabelEdgeColor = 505;

    // 強調する行の色。
    private const ushort EmphasisColor = 506;
    private const ushort EmphasisEdgeColor = 507;

    private readonly IAddonLifecycle addonLifecycle;
    private readonly IDataManager dataManager;
    private readonly IClientState clientState;
    private readonly IPlayerState playerState;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly Configuration configuration;
    private readonly IUnlockState unlockState;
    private readonly Localizer localizer;
    private readonly AreaResolver areaResolver;
    private readonly PerformanceAnalyzer performanceAnalyzer;
    private readonly RangeEffectResolver rangeEffectResolver;
    private readonly ApplicationDelaySet applicationDelays;
    private readonly DelayPrioritySet delayPriorities;
    private readonly CountdownAimSet countdownAims;
    private readonly DefenseOnsetSet defenseOnsets;
    private readonly MovementTimingSet movementTimings;
    private readonly string? gameVersion;
    private readonly ActionRangeReader rangeReader;
    private readonly ActionRecastReader recastReader;
    private readonly CharacterStatsReader statsReader;
    private readonly PerformanceTooltipFormatter performanceFormatter;
    private readonly DescriptionPatcher patcher = new();
    private readonly GameTextMeasurer textMeasurer;

    private CurrentFigure? currentFigure;
    private uint lastLoggedMismatchId;
    private bool loggedArgsCheck;
    private bool loggedPerformanceError;
    private bool loggedFigureError;

    public ActionTooltipAugmenter(
        IAddonLifecycle addonLifecycle,
        IDataManager dataManager,
        IClientState clientState,
        IPlayerState playerState,
        IFramework framework,
        IUnlockState unlockState,
        IPluginLog log,
        Configuration configuration,
        Localizer localizer,
        AreaResolver areaResolver,
        PerformanceAnalyzer performanceAnalyzer,
        RangeEffectResolver rangeEffectResolver,
        ApplicationDelaySet applicationDelays,
        DelayPrioritySet delayPriorities,
        CountdownAimSet countdownAims,
        DefenseOnsetSet defenseOnsets,
        MovementTimingSet movementTimings,
        ActionRangeReader rangeReader,
        ActionRecastReader recastReader,
        CharacterStatsReader statsReader,
        IGameGui gameGui)
    {
        this.addonLifecycle = addonLifecycle;
        this.dataManager = dataManager;
        this.clientState = clientState;
        this.playerState = playerState;
        this.framework = framework;
        this.log = log;
        this.configuration = configuration;
        this.localizer = localizer;
        this.areaResolver = areaResolver;
        this.unlockState = unlockState;
        this.performanceAnalyzer = performanceAnalyzer;
        this.rangeEffectResolver = rangeEffectResolver;
        this.applicationDelays = applicationDelays;
        this.delayPriorities = delayPriorities;
        this.countdownAims = countdownAims;
        this.defenseOnsets = defenseOnsets;
        this.movementTimings = movementTimings;
        gameVersion = dataManager.GameData.Repositories.TryGetValue("ffxiv", out var repository) ? repository.Version : null;
        this.rangeReader = rangeReader;
        this.recastReader = recastReader;
        this.statsReader = statsReader;
        performanceFormatter = new PerformanceTooltipFormatter(localizer, GetActionName);
        textMeasurer = new GameTextMeasurer(gameGui);

        addonLifecycle.RegisterListener(AddonEvent.PreRequestedUpdate, AddonName, OnPreRequestedUpdate);
    }

    public void Dispose()
    {
        addonLifecycle.UnregisterListener(AddonEvent.PreRequestedUpdate, AddonName, OnPreRequestedUpdate);

        // 追記した説明文が残らないよう、元に戻す。
        RunOnFramework(() => Refresh(forceRemove: true));
    }

    /// <summary>
    /// 設定変更などのあと、表示中の Tooltip に現在の設定を反映する。
    /// 値を書き換えたときは addon に更新を通知する(suppressUpdates = false)。
    /// </summary>
    public void RequestRefresh() => RunOnFramework(() => Refresh(forceRemove: false));

    /// <summary>Tooltip の今の内容に、図形があるか。内容の更新と同じ時点で変わる。</summary>
    /// <remarks>消える途中に配置だけが戻らないよう、<see cref="GetCurrentFigure"/> と違ってゲーム側の対象は見ない。</remarks>
    public bool HasFigure => currentFigure != null;

    /// <summary>最後に作った図形の種類(診断用)。</summary>
    public FigureKind? CurrentFigureKind => currentFigure?.Figure.Kind;

    /// <summary>最後に作った図形の、範囲ごとの効果(診断用)。</summary>
    public ActionEffects? CurrentFigureEffects => currentFigure?.Effects;

    /// <summary>Tooltip が今表示しているアクションの図形。対象外なら null。</summary>
    /// <remarks>図形を作った後にゲーム側の対象が変わっていれば、前のアクションの図形を出さないよう null を返す。</remarks>
    public AreaFigure? GetCurrentFigure()
    {
        var agent = AgentActionDetail.Instance();
        return currentFigure is { } current && agent != null && agent->ActionKind == DetailKind.Action && !agent->IsLovmActionDetail
            && agent->ActionId == current.ActionId && agent->OriginalId == current.OriginalId
            ? current.Figure
            : null;
    }

    /// <summary>ActionDetail の StringArrayData の全欄を、ログ用の文字列にする。</summary>
    public IReadOnlyList<string>? DumpStrings()
    {
        var array = GetStringArray(null);
        if (array == null)
        {
            return null;
        }

        var agent = AgentActionDetail.Instance();
        var lines = new List<string>
        {
            agent == null
                ? "AgentActionDetail: null"
                : $"AgentActionDetail: Kind={agent->ActionKind} ActionId={agent->ActionId} OriginalId={agent->OriginalId} AdjustedId={agent->AdjustedId} IsLovm={agent->IsLovmActionDetail}",
            $"StringArrayData: Size={array->Size}",
        };
        for (var i = 0; i < array->Size; i++)
        {
            var bytes = ReadString(array, i);
            lines.Add($"[{i}] {new ReadOnlySeString(bytes.ToArray()).ToMacroString()}");
        }

        return lines;
    }

    /// <summary>直前に Tooltip を表示したアクションの診断情報。対象がなければ null。</summary>
    public string? CreateDiagnosticsJson(string pluginVersion)
    {
        var array = GetStringArray(null);
        if (array == null || Analyze(array) is not { } analysis)
        {
            return null;
        }

        return ActionDiagnostics.ToJson(
            ActionDiagnostics.Create(
                gameVersion ?? "unknown", pluginVersion, analysis.Name, analysis.Info, analysis.Area, analysis.Performance, analysis.Range, analysis.Delay,
                analysis.Movement, analysis.DelayPriority, analysis.CountdownAim, analysis.DefenseOnset));
    }

    private void OnPreRequestedUpdate(AddonEvent type, AddonArgs args)
    {
        try
        {
            if (args is not AddonRequestedUpdateArgs updateArgs)
            {
                return;
            }

            var array = GetStringArray(updateArgs);
            if (array == null)
            {
                return;
            }

            // 直後に addon がこの値を読むので、更新通知は抑止する(再度 RequestedUpdate が起きるのを避ける)。
            Patch(array, suppressUpdates: true, forceRemove: false);
        }
        catch (Exception ex)
        {
            currentFigure = null;
            log.Error(ex, "ActionDetail の Tooltip 更新中に例外が発生しました。");
        }
    }

    private void Refresh(bool forceRemove)
    {
        var array = GetStringArray(null);
        if (array != null)
        {
            Patch(array, suppressUpdates: false, forceRemove);
        }
    }

    private void Patch(StringArrayData* array, bool suppressUpdates, bool forceRemove)
    {
        currentFigure = null;
        if (array->Size <= DescriptionField)
        {
            return;
        }

        var analysis = !forceRemove && (configuration.ShowTooltipInfo || configuration.ShowAreaFigure) ? Analyze(array) : null;
        if (analysis != null && configuration.ShowAreaFigure && !TooltipVisibility.IsCrafterOrGatherer(analysis.ClassJobId))
        {
            currentFigure = BuildFigure(analysis);
        }

        var block = analysis != null && configuration.ShowTooltipInfo ? BuildBlock(analysis) : null;
        var current = ReadString(array, DescriptionField);
        var newValue = patcher.Apply(current, block);
        if (newValue == null)
        {
            return;
        }

        // SetValue は NUL 終端の文字列として複製する(managed = true)。
        var terminated = new byte[newValue.Length + 1];
        newValue.CopyTo(terminated, 0);
        array->SetValue(DescriptionField, terminated, readBeforeWrite: false, managed: true, suppressUpdates: suppressUpdates);
    }

    /// <summary>追記するブロックを組み立てる。対象外のアクションなら null。</summary>
    private byte[]? BuildBlock(Analysis analysis)
    {
        var mode = configuration.DisplayMode;
        if (mode != TooltipDisplayMode.Developer && TooltipVisibility.IsCrafterOrGatherer(analysis.ClassJobId))
        {
            return null;
        }

        // 各機能の情報を、種類を付けたブロックのまま集める。機能別の表示設定は、ここで従来どおり当てはめる。
        var lines = TooltipOrder.Arrange(
            area: TooltipLine.Required(AreaTooltipFormatter.Format(mode, analysis.Info, analysis.Area, analysis.Range, localizer)),
            timing: DefenseOnsetTooltipFormatter.Lines(mode, configuration.ApplicationDelayDisplay, analysis.Delay, analysis.DelayPriority, analysis.DefenseOnset, localizer),
            defensive: analysis.DefenseOnset is { IsUsable: true },
            countdown: CountdownAimTooltipFormatter.Lines(mode, configuration.ShowCountdownAim, configuration.ApplicationDelayDisplay, analysis.CountdownAim, localizer),
            movement: configuration.ShowMovementTiming ? MovementTooltipFormatter.Lines(mode, analysis.Movement, localizer) : [],
            performance: analysis.Performance is { } performance
                ? performanceFormatter.Lines(mode, analysis.Info.DisplayedActionId, performance, configuration.ShowHpEstimate, configuration.ShowSpeedAdjusted)
                : []);

        // 情報ブロックの表示設定を当てはめてから、用語解説を足し、共通の整列処理に渡す(開発者表示では全情報)。
        return Encode(Align(mode, TooltipBlocks.Compose(mode, lines, configuration.InfoBlocks, localizer)));
    }

    /// <summary>
    /// 箇条書きの項目を、まとまりごとに、説明文のノードで測った文字幅に合わせて空白でそろえる。
    /// 整列を切ったとき、ノードが見つからないときは、空白でそろえずに中点と字下げだけを付ける。
    /// </summary>
    private IReadOnlyList<string> Align(TooltipDisplayMode mode, IReadOnlyList<string> lines)
    {
        var bullet = localizer.Get(TooltipAligner.KeyBullet);
        if (!lines.Any(l => l.Length > 0 && l[0] == TooltipRow.Start))
        {
            return lines;
        }

        // 通常表示の箇条書き(威力比較の条件ごとの行など)は、そろえずに「 ・項目名: 値」の形にする(整列の設定は詳細表示などに使う)。
        if (mode == TooltipDisplayMode.Normal)
        {
            return TooltipAligner.Plain(lines, bullet);
        }

        var laid = configuration.AlignTooltipRows ? textMeasurer.Layout(lines, bullet) : null;
        if (laid is not { Result: var result, NodeWidth: var width, FontSize: var size })
        {
            var plain = TooltipAligner.Plain(lines, bullet);
            return mode == TooltipDisplayMode.Developer
                ? [.. plain, localizer.Get(configuration.AlignTooltipRows ? "Tooltip.DevAlignmentUnavailable" : "Tooltip.DevAlignmentOff")]
                : plain;
        }

        // 開発者表示では、実機で確かめるための値を出す(ずれと折り返しは、測った幅による)。
        return mode == TooltipDisplayMode.Developer
            ? [.. result.Lines, string.Format(
                System.Globalization.CultureInfo.InvariantCulture, localizer.Get("Tooltip.DevAlignment"),
                result.Groups, result.Rows, result.WrappedRows, result.MaxSpread, result.MaxWrapError, result.SpaceWidth.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
                width, size, textMeasurer.LastCalls, textMeasurer.LastMilliseconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture),
                textMeasurer.MaxMilliseconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture))]
            : result.Lines;
    }

    /// <summary>Tooltip が表示しているアクションを特定し、範囲を解析する。対象外なら null。</summary>
    private Analysis? Analyze(StringArrayData* array)
    {
        if (array->Size <= DescriptionField)
        {
            return null;
        }

        var agent = AgentActionDetail.Instance();
        if (agent == null || agent->ActionKind != DetailKind.Action || agent->IsLovmActionDetail)
        {
            return null;
        }

        var displayedName = new ReadOnlySeString(ReadString(array, NameField).ToArray()).ExtractText();
        var sheet = dataManager.GetExcelSheet<LuminaAction>(clientState.ClientLanguage);

        // Tooltip が実際に表示しているアクションを、名前の一致で特定する。
        uint displayedId = 0;
        foreach (var candidate in new[] { agent->AdjustedId, agent->ActionId, agent->OriginalId })
        {
            if (candidate != 0 && sheet.GetRowOrDefault(candidate) is { } row && row.Name.ExtractText() == displayedName)
            {
                displayedId = candidate;
                break;
            }
        }

        if (displayedId == 0)
        {
            // 欄の位置が想定と違う、または特殊な Tooltip。レイアウトを壊さないよう追記しない。
            if (lastLoggedMismatchId != agent->ActionId)
            {
                lastLoggedMismatchId = agent->ActionId;
                log.Debug(
                    $"Tooltip の名前がゲームデータと一致しないため追記しません: name=\"{displayedName}\" " +
                    $"ActionId={agent->ActionId} OriginalId={agent->OriginalId} AdjustedId={agent->AdjustedId}");
            }

            return null;
        }

        var action = sheet.GetRow(displayedId);
        if (!TooltipVisibility.ShouldShow(action.IsPvP, clientState.IsPvPExcludingDen))
        {
            return null;
        }

        var actionManager = ActionManager.Instance();
        uint? managerAdjusted = actionManager != null && agent->OriginalId != 0
            ? actionManager->GetAdjustedActionId(agent->OriginalId)
            : null;

        var info = new ActionTooltipInfo(
            DisplayedActionId: displayedId,
            AgentActionId: agent->ActionId,
            AgentOriginalId: agent->OriginalId,
            AgentAdjustedId: agent->AdjustedId,
            ManagerAdjustedId: managerAdjusted,
            EffectiveLevel: playerState.IsLoaded ? playerState.EffectiveLevel : null,
            IsLevelSynced: playerState.IsLoaded && playerState.IsLevelSynced,
            CastType: action.CastType,
            Range: action.Range,
            EffectRange: action.EffectRange,
            XAxisModifier: action.XAxisModifier);

        var area = areaResolver.Resolve(SheetActionCatalog.ToRaw(action), info.EffectiveLevel);
        var performance = AnalyzePerformance(displayedId, info.EffectiveLevel);
        var delay = applicationDelays.Resolve(area, gameVersion);
        return new Analysis(
            info, area, ResolveRange(array, info, action), performance, delay,
            delayPriorities.Classify(displayedId, performance?.Profile),
            countdownAims.Resolve(area.Raw.ActionId, delay, gameVersion),
            defenseOnsets.Resolve(area.Raw, gameVersion),
            movementTimings.Resolve(area.Raw, gameVersion),
            displayedName, action.ClassJob.RowId);
    }

    /// <summary>射程を解決し、標準 Tooltip の「距離」と照合する。</summary>
    /// <remarks>範囲や威力のIDとは別に決める。名前の一致は、射程のIDの根拠にしない。</remarks>
    private ActionRangeInfo ResolveRange(StringArrayData* array, ActionTooltipInfo info, LuminaAction displayed)
    {
        var id = ActionRangeResolver.SelectId(info.DisplayedActionId, info.AgentActionId, info.AgentAdjustedId);
        int? raw = dataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(id.ActionId)?.Range;
        var (reading, stacks) = id.ActionId != 0 && raw != null
            ? rangeReader.Read(id.ActionId)
            : (new RangeReading(null, RangeFailure.None), null);

        // 採集・製作のアクションでは、ゲームが「距離」の欄を更新しない。前の値が残っている場合があるので照合しない。
        var hasRangeField = displayed.ActionCategory.RowId is not (6 or 7) && !TooltipVisibility.IsCrafterOrGatherer(displayed.ClassJob.RowId);
        var text = hasRangeField ? new ReadOnlySeString(ReadString(array, RangeField).ToArray()).ExtractText() : null;
        return ActionRangeResolver.Resolve(id, raw, reading, stacks, text);
    }

    /// <summary>図形を作る。失敗しても、補足の文には影響させない。</summary>
    private CurrentFigure? BuildFigure(Analysis analysis)
    {
        try
        {
            var effects = rangeEffectResolver.Resolve(analysis.Area, analysis.Performance?.Profile);
            return AreaFigureBuilder.Build(analysis.Area, effects) is { } figure
                ? new CurrentFigure(figure, effects, analysis.Info.AgentActionId, analysis.Info.AgentOriginalId)
                : null;
        }
        catch (Exception ex)
        {
            if (!loggedFigureError)
            {
                loggedFigureError = true;
                log.Error(ex, $"範囲の図形を作れませんでした: Action {analysis.Info.DisplayedActionId}");
            }

            return null;
        }
    }

    /// <summary>威力・回復力を解析する。失敗しても、範囲の表示には影響させない。</summary>
    private PerformanceInfo? AnalyzePerformance(uint actionId, int? level)
    {
        if (level is not { } effectiveLevel)
        {
            return null;
        }

        try
        {
            var context = new ComparisonContext((int)playerState.ClassJob.RowId, effectiveLevel, IsUnlocked) { CurrentRecastMs = recastReader.Read };
            return performanceAnalyzer.Analyze(actionId, context, statsReader.Read());
        }
        catch (Exception ex)
        {
            if (!loggedPerformanceError)
            {
                loggedPerformanceError = true;
                log.Error(ex, $"威力の解析に失敗しました: Action {actionId}");
            }

            return null;
        }
    }

    private bool? IsUnlocked(uint actionId) =>
        dataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId) is { } row ? unlockState.IsActionUnlocked(row) : null;

    private string GetActionName(uint actionId) =>
        dataManager.GetExcelSheet<LuminaAction>(localizer.DataLanguage).GetRowOrDefault(actionId)?.Name.ExtractText() ?? $"#{actionId}";

    private sealed record Analysis(
        ActionTooltipInfo Info, ActionAreaInfo Area, ActionRangeInfo Range, PerformanceInfo? Performance, ApplicationDelayInfo Delay,
        DelayPriority DelayPriority,
        CountdownAimInfo? CountdownAim,
        DefenseOnsetInfo? DefenseOnset,
        MovementTimingInfo? Movement,
        string Name, uint ClassJobId);

    private sealed record CurrentFigure(AreaFigure Figure, ActionEffects Effects, uint ActionId, uint OriginalId);

    private byte[] Encode(IReadOnlyList<string> lines)
    {
        var sb = new SeStringBuilder();

        // 元の説明文との間に空行を入れる。
        sb.AppendNewLine().AppendNewLine();
        sb.PushColorType(LabelColor).PushEdgeColorType(LabelEdgeColor)
            .Append(localizer.Get(TooltipInfoFormatter.KeyHeader))
            .PopEdgeColorType().PopColorType();

        // 文言はマクロ文字列として解釈させず、通常のテキストとして追加する。
        foreach (var line in lines)
        {
            sb.AppendNewLine();
            if (line.Length > 0 && line[0] == TooltipRow.Emphasized)
            {
                sb.PushColorType(EmphasisColor).PushEdgeColorType(EmphasisEdgeColor).Append(line[1..]).PopEdgeColorType().PopColorType();
            }
            else
            {
                sb.Append(line);
            }
        }

        return sb.ToArray();
    }

    /// <summary>ActionDetail が読む StringArrayData を取得する。</summary>
    /// <remarks>
    /// RequestedUpdate の引数は「全 StringArrayData の配列」(AtkStage と同じ StringArrayData**)と推測している。
    /// 推測が外れていても不正なメモリを読まないよう、添字アクセスは AtkStage の型付きアクセサで行い、
    /// 引数との一致は診断ログにだけ使う。
    /// </remarks>
    private StringArrayData* GetStringArray(AddonRequestedUpdateArgs? args)
    {
        var stage = AtkStage.Instance();
        if (stage == null)
        {
            return null;
        }

        if (args != null && !loggedArgsCheck)
        {
            loggedArgsCheck = true;
            log.Debug($"RequestedUpdate の StringArrayData 引数が AtkStage の配列と一致: {args.StringArrayData == (nint)stage->GetStringArrayData()}");
        }

        return stage->GetStringArrayData(StringArrayType.ActionDetail);
    }

    private static ReadOnlySpan<byte> ReadString(StringArrayData* array, int index)
    {
        var ptr = ((byte**)array->StringArray)[index];
        return ptr == null ? [] : MemoryMarshal.CreateReadOnlySpanFromNullTerminated(ptr);
    }

    private void RunOnFramework(System.Action action)
    {
        try
        {
            if (!framework.RunOnFrameworkThread(action).Wait(TimeSpan.FromSeconds(5)))
            {
                log.Warning("Tooltip の再適用がタイムアウトしました。");
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "Tooltip の再適用に失敗しました。");
        }
    }
}
