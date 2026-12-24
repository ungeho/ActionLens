// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Areas;
using ActionLens.Core.Combos;
using ActionLens.Core.Comparison;
using ActionLens.Core.Effects;
using ActionLens.Core.Healing;
using ActionLens.Core.Potency;
using ActionLens.Core.Settings;
using ActionLens.Core.Speed;
using ActionLens.Core.Sustained;
using ActionLens.Core.Timing;
using ActionLens.Core.WorldPreviews;
using ActionLens.Localization;
using ActionLens.Previews;
using ActionLens.Simulation;
using ActionLens.Timing;
using ActionLens.Tooltip;
using ActionLens.Windows;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ParamGrow = Lumina.Excel.Sheets.ParamGrow;

namespace ActionLens;

/// <summary>ActionLens のエントリポイント。</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/actionlens";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly IClientState clientState;
    private readonly IChatGui chatGui;
    private readonly IPluginLog log;

    private readonly Configuration configuration;
    private readonly Localizer localizer = new();
    private readonly WindowSystem windowSystem = new("ActionLens");
    private readonly ConfigWindow configWindow;
    private readonly ActionTooltipAugmenter tooltipAugmenter;
    private readonly TooltipHeaderLayout headerLayout;
    private readonly TooltipFigureOverlay figureOverlay;
    private readonly ActionTimingRecorder timingRecorder;
    private readonly TimingWindow timingWindow;
    private readonly SimulationWindow simulationWindow;
    private readonly SyncGuideWindow syncGuideWindow;
    private readonly PreviewWindow previewWindow;
    private readonly WorldPreviewOverlay worldPreview;
    private readonly ProfileShareWindow profileShareWindow;
    private readonly ProfileManageWindow profileManageWindow;

    // ImGui の機能は描画中に使う必要があるので、次の描画でクリップボードに入れる。
    private string? pendingClipboardText;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IAddonLifecycle addonLifecycle,
        IDataManager dataManager,
        IClientState clientState,
        IPlayerState playerState,
        IObjectTable objectTable,
        IPartyList partyList,
        IBuddyList buddyList,
        IFramework framework,
        IUnlockState unlockState,
        IChatGui chatGui,
        ICondition condition,
        IGameGui gameGui,
        ITextureProvider textureProvider,
        IGameInteropProvider interop,
        ISigScanner sigScanner,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.clientState = clientState;
        this.chatGui = chatGui;
        this.log = log;

        configuration = LoadConfiguration(pluginInterface, log);
        localizer.Update(configuration.Language, clientState.ClientLanguage);

        var corrections = CorrectionSet.LoadEmbedded();
        foreach (var issue in corrections.Issues)
        {
            log.Warning($"範囲の補正データに問題があります: {issue}");
        }

        var rules = ComparisonRuleSet.LoadEmbedded();
        foreach (var issue in rules.Issues)
        {
            log.Warning($"比較ルールに問題があります: {issue}");
        }

        var rangeEffects = RangeEffectMap.LoadEmbedded();
        foreach (var issue in rangeEffects.Issues)
        {
            log.Warning($"範囲と効果の対応データに問題があります: {issue}");
        }

        var sustainedEffects = SustainedEffectSet.LoadEmbedded();
        foreach (var issue in sustainedEffects.Issues)
        {
            log.Warning($"継続効果の例外データに問題があります: {issue}");
        }

        var healModels = HealModelSet.LoadEmbedded();
        foreach (var issue in healModels.Issues)
        {
            log.Warning($"HP換算のデータに問題があります: {issue}");
        }

        // 計算には内蔵の表だけを使う。ゲームの更新で値が変わったら、気付けるように記録する。
        var changedLevels = LevelParameters.All
            .Where(l => dataManager.GetExcelSheet<ParamGrow>().GetRowOrDefault((uint)l.Level) is { } row && (row.BaseSpeed != l.Sub || row.LevelModifier != l.Divisor))
            .Select(l => l.Level).ToList();
        if (changedLevels.Count > 0)
        {
            log.Warning($"レベルごとの基準値と除数が、ゲームデータと違います: Lv{string.Join(", ", changedLevels)}");
        }

        var hitTotals = HitTotalSet.LoadEmbedded();
        foreach (var issue in hitTotals.Issues)
        {
            log.Warning($"多段攻撃の例外データに問題があります: {issue}");
        }

        var comboRules = ComboRuleSet.LoadEmbedded();
        foreach (var issue in comboRules.Issues)
        {
            log.Warning($"コンボのルールに問題があります: {issue}");
        }

        var applicationDelays = ApplicationDelaySet.LoadEmbedded();
        foreach (var issue in applicationDelays.Issues)
        {
            log.Warning($"効果適用遅延のデータに問題があります: {issue}");
        }

        var delayPriorities = DelayPrioritySet.LoadEmbedded();
        foreach (var issue in delayPriorities.Issues)
        {
            log.Warning($"効果適用遅延を表示する技のデータに問題があります: {issue}");
        }

        var countdownAims = CountdownAimSet.LoadEmbedded();
        foreach (var issue in countdownAims.Issues)
        {
            log.Warning($"0秒着弾の目安のデータに問題があります: {issue}");
        }

        var defenseOnsets = DefenseOnsetSet.LoadEmbedded();
        foreach (var issue in defenseOnsets.Issues)
        {
            log.Warning($"防御効果の開始のデータに問題があります: {issue}");
        }

        var movementTimings = MovementTimingSet.LoadEmbedded();
        foreach (var issue in movementTimings.Issues)
        {
            log.Warning($"移動の時刻のデータに問題があります: {issue}");
        }

        var areaResolver = new AreaResolver(corrections);
        var sustainedResolver = new SustainedResolver(sustainedEffects);
        var potencies = new PotencyRepository(new SheetActionCatalog(dataManager), hitTotals);
        var comboEngine = new ComboEngine(comboRules, potencies, areaResolver, sustainedResolver);
        var relativeRules = RelativeRuleSet.LoadEmbedded();
        foreach (var issue in relativeRules.Issues)
        {
            log.Warning($"相対威力のルールに問題があります: {issue}");
        }

        var analyzer = new PerformanceAnalyzer(
            potencies, new ComparisonEngine(rules, potencies, areaResolver, sustainedResolver, comboEngine), sustainedResolver, new HealEstimator(healModels),
            comboEngine, new RelativePotencyEngine(relativeRules, potencies, areaResolver, sustainedResolver, comboEngine),
            new SpeedAdjuster(healModels));
        var statsReader = new CharacterStatsReader(dataManager, playerState, objectTable, partyList, buddyList, log);
        var rangeEffectResolver = new RangeEffectResolver(rangeEffects, areaResolver, potencies);
        tooltipAugmenter = new ActionTooltipAugmenter(
            addonLifecycle, dataManager, clientState, playerState, framework, unlockState, log, configuration, localizer, areaResolver,
            analyzer,
            rangeEffectResolver,
            applicationDelays,
            delayPriorities,
            countdownAims,
            defenseOnsets,
            movementTimings,
            new ActionRangeReader(playerState, objectTable, log),
            new ActionRecastReader(playerState, objectTable, log),
            statsReader,
            gameGui);

        headerLayout = new TooltipHeaderLayout(addonLifecycle, gameGui, framework, log, configuration, tooltipAugmenter);
        figureOverlay = new TooltipFigureOverlay(gameGui, log, configuration, tooltipAugmenter, headerLayout);

        // 能力値プロファイルは、プラグインの設定とは別のファイルに保存する。Tooltip とは計算の入力を共有しない。
        var profiles = new StatsProfileRepository(pluginInterface.ConfigDirectory.FullName, log);
        var pluginVersion = pluginInterface.Manifest.AssemblyVersion.ToString();
        var actionList = new SimulationActionList(dataManager);
        simulationWindow = new SimulationWindow(
            profiles, statsReader, actionList, analyzer, localizer, dataManager, textureProvider, pluginVersion);

        // 共有(書き出し・取り込み)は、同じプロファイルのファイルを使う別のウィンドウ。
        profileShareWindow = new ProfileShareWindow(
            profiles, localizer, dataManager, pluginVersion, () => simulationWindow.Selected, simulationWindow.AttributeName, simulationWindow.BonusText,
            simulationWindow.ImportMarker);
        windowSystem.AddWindow(profileShareWindow);
        simulationWindow.OpenShare = profileShareWindow.Show;
        profileManageWindow = new ProfileManageWindow(profiles, localizer, dataManager, simulationWindow.ImportMarker, () => simulationWindow.SelectionIds);
        windowSystem.AddWindow(profileManageWindow);
        simulationWindow.OpenManage = profileManageWindow.Show;
        syncGuideWindow = new SyncGuideWindow(dataManager, localizer, () => simulationWindow.Selected);
        windowSystem.AddWindow(syncGuideWindow);
        simulationWindow.OpenGuide = () =>
        {
            syncGuideWindow.IsOpen = true;
            syncGuideWindow.BringToFront();
        };
        windowSystem.AddWindow(simulationWindow);

        worldPreview = new WorldPreviewOverlay(pluginInterface, clientState, objectTable, condition, dataManager, gameGui, framework, log, localizer);
        previewWindow = new PreviewWindow(
            new PreviewActionList(dataManager, actionList), areaResolver, rangeEffectResolver, potencies, localizer, dataManager, playerState, gameGui, textureProvider, log, worldPreview);
        windowSystem.AddWindow(previewWindow);

        configWindow = new ConfigWindow(new SettingsEditor(configuration.ToSnapshot, configuration.Apply, OnConfigurationChanged), localizer, OpenSimulation, OpenPreview);
        windowSystem.AddWindow(configWindow);

        // フックは、画面で計測を始めるまで作らない。
        timingRecorder = new ActionTimingRecorder(pluginInterface, interop, sigScanner, framework, clientState, objectTable, playerState, dataManager, potencies, condition, chatGui, log);
        timingWindow = new TimingWindow(timingRecorder, localizer);
        windowSystem.AddWindow(timingWindow);

        commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = localizer.Get("Command.Help"),
        });

        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenConfigUi += configWindow.Toggle;
    }

    public void Dispose()
    {
        // 登録と逆順に解除する。
        pluginInterface.UiBuilder.OpenConfigUi -= configWindow.Toggle;
        pluginInterface.UiBuilder.Draw -= Draw;
        commandManager.RemoveHandler(CommandName);

        windowSystem.RemoveAllWindows();

        // 描画はすでに止まっているので、ワールド上には何も残らない。監視の解除だけを行う。
        worldPreview.Dispose();

        // 計測中なら保存し、フックを外す。
        timingRecorder.Dispose();

        // 「距離」「範囲」を標準の位置に戻す。
        headerLayout.Dispose();

        // Tooltip のリスナー解除と、追記した説明文の除去。
        tooltipAugmenter.Dispose();
    }

    private static Configuration LoadConfiguration(IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        if (pluginInterface.GetPluginConfig() is Configuration loaded)
        {
            if (loaded.Version != Configuration.CurrentVersion)
            {
                log.Information($"設定のバージョン {loaded.Version} を {Configuration.CurrentVersion} として読み込みます。");
            }

            loaded.Migrate();
            return loaded;
        }

        return new Configuration();
    }

    private void Draw()
    {
        if (pendingClipboardText is { } text)
        {
            pendingClipboardText = null;
            ImGui.SetClipboardText(text);
            chatGui.Print(localizer.Get("Command.JsonCopied"));
        }

        // 範囲の画面が、描く内容を先に決める。背景の描画リストに描くので、後で呼んでも画面の後ろに出る。
        windowSystem.Draw();
        worldPreview.Draw();
        figureOverlay.Draw();
    }

    /// <summary>設定の保存と再描画。<see cref="SettingsEditor"/> が、新しい値を <see cref="configuration"/> に入れた後に呼ぶ。</summary>
    private void OnConfigurationChanged()
    {
        pluginInterface.SavePluginConfig(configuration);
        localizer.Update(configuration.Language, clientState.ClientLanguage);
        tooltipAugmenter.RequestRefresh();
    }

    /// <summary>回復量シミュレーションを開く。開いていれば前面に出す(設定画面のボタン)。</summary>
    private void OpenSimulation()
    {
        simulationWindow.IsOpen = true;
        simulationWindow.BringToFront();
    }

    /// <summary>範囲プレビューを開く。開いていれば前面に出す(設定画面のボタン)。</summary>
    private void OpenPreview()
    {
        previewWindow.IsOpen = true;
        previewWindow.BringToFront();
    }

    /// <summary>ワールド上の表示を切り替える。何を表示しているか分かるよう、始めるときは範囲プレビューも開く。</summary>
    private void ToggleWorldPreview()
    {
        if (worldPreview.IsOn)
        {
            worldPreview.Stop();
            return;
        }

        var block = worldPreview.Start();
        if (block != WorldPreviewStop.None)
        {
            chatGui.Print(string.Format(localizer.Get("Preview.World.Blocked"), localizer.Get($"Preview.World.Stop.{block}")));
            return;
        }

        OpenPreview();
        previewWindow.Expand();
    }

    private void OnCommand(string command, string arguments)
    {
        if (arguments.Trim().Equals("dump", StringComparison.OrdinalIgnoreCase))
        {
            var lines = tooltipAugmenter.DumpStrings();
            if (lines == null)
            {
                chatGui.Print(localizer.Get("Command.DumpNoTooltip"));
                return;
            }

            foreach (var line in lines.Concat(figureOverlay.Describe()))
            {
                log.Information(line);
            }

            chatGui.Print(localizer.Get("Command.Dumped"));
            return;
        }

        if (arguments.Trim().Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            var json = tooltipAugmenter.CreateDiagnosticsJson(pluginInterface.Manifest.AssemblyVersion.ToString());
            if (json == null)
            {
                chatGui.Print(localizer.Get("Command.JsonUnavailable"));
                return;
            }

            log.Information(json);
            pendingClipboardText = json;
            return;
        }

        if (arguments.Trim().Equals("sim", StringComparison.OrdinalIgnoreCase))
        {
            simulationWindow.Toggle();
            return;
        }

        if (arguments.Trim().Equals("preview", StringComparison.OrdinalIgnoreCase))
        {
            previewWindow.Toggle();
            return;
        }

        if (arguments.Trim().Equals("world", StringComparison.OrdinalIgnoreCase))
        {
            ToggleWorldPreview();
            return;
        }

        if (arguments.Trim().Equals("timing", StringComparison.OrdinalIgnoreCase))
        {
            timingWindow.Toggle();
            return;
        }

        configWindow.Toggle();
    }
}
