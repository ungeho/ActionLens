// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using ActionLens.Core.Comparison;
using ActionLens.Core.Diagnostics;
using ActionLens.Core.Effects;
using ActionLens.Core.Timing;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GameFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;
using LuminaAction = Lumina.Excel.Sheets.Action;
using ObjectKind = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind;

namespace ActionLens.Timing;

/// <summary>自分のアクションの時刻を記録する、開発者向けの計測。手動で開始したときだけ動く。</summary>
/// <remarks>
/// 読むだけで、引数、戻り値、ゲームの値は変えず、元の処理を必ず1回だけ呼ぶ。
/// フックは最初の開始まで作らず、停止中は無効にする。フレームごとの処理も計測中だけ登録する。
/// </remarks>
public sealed unsafe class ActionTimingRecorder : IDisposable
{
    /// <summary>止め忘れに備えた上限。</summary>
    private const int MaximumMeasurements = 1000;

    private const double MaximumDurationMs = 30 * 60 * 1000;

    private const uint InvalidEntityId = 0xE0000000;
    private const int EffectsPerTarget = 8;

    // EffectResult のパケット: 先頭の1バイトが件数、+4 から一定の幅で並ぶ。件ごとに +4 通し番号、+8 対象、+0xC HP。
    // 配置は公開実装(Splatoon、BossMod)の記載を参考にし、2026.11.25 の実行ファイルで、HP の書き込みまで一致することを確かめた。
    private const string EffectResultSignature = "48 8B C4 44 88 40 18 89 48 08 53 55 57 48 81 EC ?? ?? ?? ?? 83 3D ?? ?? ?? ?? 03";
    private const string EffectResultBasicSignature = "40 53 41 54 41 55 48 83 EC 40 83 3D ?? ?? ?? ?? 03 45 0F B6 E0 48 8B DA 44 8B E9";
    private const int ResultStride = 0x58;
    private const int ResultTargetIndexOffset = 0x16;
    private const int BasicStride = 0x10;
    private const int BasicTargetIndexOffset = 0x10;

    // 自分の移動を扱う静的な構造(FFXIVClientStructs の MoveControllerSubMemberForMine)。この命令の先頭の lea が指す。
    // +0x3E は、経路に沿った移動を始める処理が 1 にし、終える処理が 0 に戻す。2026.11.25 の実行ファイルの逆アセンブルによる。
    private const string OwnMoveSignature = "48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? EB ?? 0F 2E FE 7A";
    private const int OwnMoveForcedOffset = 0x3E;

    // スクリプト用の関数 IsKnockBacking が返す値。MoveController + 0x202 にあたる。
    private const int CharacterKnockbackOffset = 0x3F2;

    /// <summary>自分を動かす効果の種類。ノックバック(32)と引き寄せ(33〜36)。</summary>
    private const int FirstKnockbackEffect = 32;
    private const int LastKnockbackEffect = 36;

    /// <summary>構造の位置を逆アセンブルで確かめたゲームのバージョン。違えば、内部の印を読まない。</summary>
    private const string VerifiedGameVersion = "2026.11.25.0000.0000";

    /// <summary>入力の予約やアニメーションロックを変えることが知られているプラグイン。計測値に影響しうる。</summary>
    private static readonly string[] KnownTimingPlugins = ["BossMod", "BossModReborn", "NoClippy", "XivAlexander", "RotationSolver", "WrathCombo", "ReActionEx", "ReAction"];

    private delegate nint EffectResultDelegate(uint recipientId, byte* packet, byte isReplay);

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IGameInteropProvider interop;
    private readonly ISigScanner sigScanner;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly IObjectTable objectTable;
    private readonly IPlayerState playerState;
    private readonly IDataManager dataManager;
    private readonly PotencyRepository potencies;
    private readonly ICondition condition;
    private readonly IChatGui chatGui;
    private readonly IPluginLog log;

    private Hook<ActionManager.Delegates.UseAction>? useActionHook;
    private Hook<ActionManager.Delegates.UseActionLocation>? useActionLocationHook;
    private Hook<ActionManager.Delegates.OnCastCancelled>? castCancelledHook;
    private Hook<ActionEffectHandler.Delegates.Receive>? effectHook;
    private Hook<EffectResultDelegate>? resultHook;
    private Hook<EffectResultDelegate>? resultBasicHook;

    private ActionTimingTracker? tracker;
    private CountdownTracker? countdown;
    private TimingClock? clock;
    private uint selfEntityId;
    private DateTime startedAtUtc;
    private IReadOnlyList<HookState> hookStates = [];
    private bool loggedError;
    private byte* ownMove;
    private bool readMoveSignals;

    public ActionTimingRecorder(
        IDalamudPluginInterface pluginInterface, IGameInteropProvider interop, ISigScanner sigScanner, IFramework framework, IClientState clientState,
        IObjectTable objectTable, IPlayerState playerState, IDataManager dataManager, PotencyRepository potencies,
        ICondition condition, IChatGui chatGui, IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.interop = interop;
        this.sigScanner = sigScanner;
        this.framework = framework;
        this.clientState = clientState;
        this.objectTable = objectTable;
        this.playerState = playerState;
        this.dataManager = dataManager;
        this.potencies = potencies;
        this.condition = condition;
        this.chatGui = chatGui;
        this.log = log;
    }

    public string OutputDirectory => Path.Combine(pluginInterface.ConfigDirectory.FullName, "measurements");

    public bool IsRunning => tracker != null;

    /// <summary>計測中の記録。停止中は直前の計測の記録。</summary>
    public IReadOnlyList<ActionMeasurement> Measurements => tracker?.Completed ?? LastSession?.Measurements ?? [];

    public TimingCounters Counters => tracker?.Counters ?? LastSession?.Counters ?? new();

    public FrameSummary Frames => tracker?.Frames ?? LastSession?.Frames ?? new(0, 0, 0);

    /// <summary>カウントダウン中に使ったアクションの、0 秒を基準にした時刻。計測を止めてから求める。</summary>
    public IReadOnlyList<CountdownUse> CountdownUses { get; private set; } = [];

    public bool IsCounting => countdown?.IsCounting ?? false;

    public int CountdownCount => countdown?.Runs.Count ?? LastSession?.Countdown?.Runs.Count ?? 0;

    public int PendingCount => tracker?.PendingCount ?? 0;

    public TimingSession? LastSession { get; private set; }

    public string? LastFile { get; private set; }

    /// <summary>開始か保存に失敗した理由。</summary>
    public string? LastError { get; private set; }

    /// <summary>計測を始める。描画中(メインスレッド)から呼ぶ。</summary>
    public bool Start()
    {
        if (IsRunning)
        {
            return true;
        }

        LastError = null;
        if (objectTable.LocalPlayer is not { } player)
        {
            LastError = "LocalPlayer is not available.";
            return false;
        }

        try
        {
            CreateHooks();
            FindMoveSignals();
            selfEntityId = player.EntityId;
            startedAtUtc = DateTime.UtcNow;
            clock = new TimingClock(Stopwatch.GetTimestamp(), Stopwatch.Frequency);
            countdown = new CountdownTracker(clock);
            tracker = new ActionTimingTracker(clock, selfEntityId);
            loggedError = false;

            // 結果の側から有効にする。途中の要求を取りこぼしても、誤った組はできない。
            resultHook!.Enable();
            resultBasicHook!.Enable();
            effectHook!.Enable();
            castCancelledHook!.Enable();
            useActionLocationHook!.Enable();
            useActionHook!.Enable();
            hookStates = [State("EffectResult", resultHook), State("EffectResultBasic", resultBasicHook), State("ActionEffect", effectHook)];
            framework.Update += OnFrameworkUpdate;
            clientState.Logout += OnLogout;
            chatGui.LogMessage += OnLogMessage;
            return true;
        }
        catch (Exception ex)
        {
            log.Error(ex, "アクションの計測を開始できませんでした");
            LastError = ex.Message;
            tracker = null;
            countdown = null;
            Detach();
            DisposeHooks();
            return false;
        }
    }

    /// <summary>計測を止めて保存する。</summary>
    public void Stop(string reason = "manual")
    {
        if (tracker is not { } finished || clock is not { } usedClock)
        {
            return;
        }

        Detach();
        var stamp = Now();
        finished.Stop(stamp);
        countdown?.Stop(stamp);
        var countdownLog = countdown?.ToLog();
        tracker = null;
        countdown = null;

        LastSession = new TimingSession(
            TimingSession.CurrentSchemaVersion,
            GameVersion,
            pluginInterface.Manifest.AssemblyVersion.ToString(),
            startedAtUtc, usedClock.ToMs(Stopwatch.GetTimestamp()), reason, finished.Frames,
            pluginInterface.InstalledPlugins.Where(p => p.IsLoaded && KnownTimingPlugins.Contains(p.InternalName)).Select(p => p.InternalName).Order().ToList(),
            finished.Counters, finished.Completed.OrderBy(m => m.Index).ToList(),
            hookStates, finished.ResultTraces, countdownLog);
        CountdownUses = CountdownAnalyzer.Analyze(LastSession);
        Save(LastSession);
    }

    public void Dispose()
    {
        Stop("unload");
        DisposeHooks();
    }

    private string GameVersion => dataManager.GameData.Repositories.TryGetValue("ffxiv", out var repository) ? repository.Version : "unknown";

    /// <summary>移動の内部の印を読む準備。使えなくても、座標による計測は続ける。</summary>
    private void FindMoveSignals()
    {
        readMoveSignals = GameVersion == VerifiedGameVersion;
        ownMove = readMoveSignals && sigScanner.TryGetStaticAddressFromSig(OwnMoveSignature, out var address) ? (byte*)address : null;
        if (ownMove == null)
        {
            log.Warning("移動の内部の印を読めません。座標だけで計測します");
        }
    }

    private void Save(TimingSession session)
    {
        LastFile = null;
        if (session.Measurements.Count == 0 && session.Countdown == null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(OutputDirectory);
            var path = Path.Combine(OutputDirectory, $"timing-{session.StartedAtUtc.ToLocalTime():yyyyMMdd-HHmmss}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(session, ActionDiagnostics.JsonOptions));
            LastFile = path;
        }
        catch (Exception ex)
        {
            log.Error(ex, "アクションの計測結果を保存できませんでした");
            LastError = ex.Message;
        }
    }

    private static HookState State<T>(string name, Hook<T> hook)
        where T : Delegate => new(name, $"0x{hook.Address - Process.GetCurrentProcess().MainModule!.BaseAddress:X}", hook.IsEnabled);

    private void CreateHooks()
    {
        useActionHook ??= interop.HookFromAddress<ActionManager.Delegates.UseAction>((nint)ActionManager.MemberFunctionPointers.UseAction, UseActionDetour);
        useActionLocationHook ??= interop.HookFromAddress<ActionManager.Delegates.UseActionLocation>(
            (nint)ActionManager.MemberFunctionPointers.UseActionLocation, UseActionLocationDetour);
        castCancelledHook ??= interop.HookFromAddress<ActionManager.Delegates.OnCastCancelled>(
            (nint)ActionManager.MemberFunctionPointers.OnCastCancelled, OnCastCancelledDetour);
        effectHook ??= interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>((nint)ActionEffectHandler.MemberFunctionPointers.Receive, EffectDetour);
        resultHook ??= interop.HookFromSignature<EffectResultDelegate>(EffectResultSignature, ResultDetour);
        resultBasicHook ??= interop.HookFromSignature<EffectResultDelegate>(EffectResultBasicSignature, ResultBasicDetour);
    }

    private void Detach()
    {
        chatGui.LogMessage -= OnLogMessage;
        clientState.Logout -= OnLogout;
        framework.Update -= OnFrameworkUpdate;
        useActionHook?.Disable();
        useActionLocationHook?.Disable();
        castCancelledHook?.Disable();
        effectHook?.Disable();
        resultHook?.Disable();
        resultBasicHook?.Disable();
    }

    private void DisposeHooks()
    {
        useActionHook?.Dispose();
        useActionLocationHook?.Dispose();
        castCancelledHook?.Dispose();
        effectHook?.Dispose();
        resultHook?.Dispose();
        resultBasicHook?.Dispose();
        useActionHook = null;
        useActionLocationHook = null;
        castCancelledHook = null;
        effectHook = null;
        resultHook = null;
        resultBasicHook = null;
    }

    private void OnLogMessage(ILogMessage message)
    {
        // 本文にはカウントダウンを始めた人の名前が入るので、番号だけを使う。
        if (ActiveTracker() != null && countdown is { } active)
        {
            var stamp = Now();
            Guard(() => active.OnMessage(stamp, message.LogMessageId));
        }
    }

    /// <summary>残り秒数を読む。値は変えない。</summary>
    private static CountdownReading? ReadCountdown()
    {
        var agent = AgentCountDownSettingDialog.Instance();
        if (agent == null)
        {
            return null;
        }

        return new(agent->Active, agent->TimeRemaining, agent->Active ? ReadCountdownDisplay(agent->CountdownAddonId) : null);
    }

    /// <summary>画面に渡された小さい整数だけを読む。ID とみられる大きな値は残さない。</summary>
    private static List<int> ReadCountdownDisplay(uint addonId)
    {
        const int maximumValues = 8;
        const int maximumNumber = 60;
        var values = new List<int>();
        var stage = RaptureAtkUnitManager.Instance();
        var addon = stage == null || addonId is 0 or > ushort.MaxValue ? null : stage->GetAddonById((ushort)addonId);
        for (var i = 0; addon != null && addon->AtkValues != null && i < Math.Min((int)addon->AtkValuesCount, maximumValues); i++)
        {
            var value = addon->AtkValues[i];
            if (value.Type is AtkValueType.Int or AtkValueType.UInt && value.Int is >= 0 and <= maximumNumber)
            {
                values.Add(value.Int);
            }
        }

        return values;
    }

    private void OnLogout(int type, int code) => Stop("logout");

    private void OnFrameworkUpdate(IFramework _)
    {
        if (tracker is not { } active || clock is not { } usedClock)
        {
            return;
        }

        var stamp = Now();
        Guard(() =>
        {
            var self = Character(selfEntityId);
            if (self != null)
            {
                active.OnPosition(
                    new(stamp, self->Position, self->Rotation, ownMove == null ? null : ownMove[OwnMoveForcedOffset] != 0,
                        readMoveSignals ? ((byte*)self)[CharacterKnockbackOffset] != 0 : null),
                    PositionOf);
            }
        });
        Guard(() => active.OnFrame(stamp, objectTable.LocalPlayer?.IsCasting ?? false, HpOf));
        Guard(() => countdown?.OnFrame(stamp, ReadCountdown()));
        Guard(() =>
        {
            var system = TargetSystem.Instance();
            var target = system == null || system->Target == null ? null : Character(system->Target->EntityId);
            var isEnemy = KindOf(target) == TimingTargetKind.Enemy;
            countdown?.OnCombat(stamp, condition[ConditionFlag.InCombat], isEnemy ? target->EntityId : 0, isEnemy && target->InCombat);
        });
        if (active.Completed.Count >= MaximumMeasurements || usedClock.ToMs(stamp.Ticks) >= MaximumDurationMs)
        {
            Stop("limit");
        }
    }

    private bool UseActionDetour(
        ActionManager* self, ActionType type, uint actionId, ulong targetId, uint extraParam, ActionManager.UseActionMode mode, uint comboRouteId, bool* areaTargeted)
    {
        var active = ActiveTracker();
        var stamp = Now();
        var fromQueue = mode == ActionManager.UseActionMode.Queue;
        var before = self->ActionQueued ? self->QueuedActionId : 0;
        active?.BeginInput(stamp, fromQueue, mode == ActionManager.UseActionMode.Macro);

        var result = useActionHook!.Original(self, type, actionId, targetId, extraParam, mode, comboRouteId, areaTargeted);

        active?.EndInput(stamp, fromQueue, before, self->ActionQueued ? self->QueuedActionId : 0);
        return result;
    }

    private bool UseActionLocationDetour(ActionManager* self, ActionType type, uint actionId, ulong targetId, Vector3* location, uint extraParam, byte a7)
    {
        var active = ActiveTracker();
        var stamp = Now();
        var before = self->LastUsedActionSequence;
        var castMs = 0;
        DistanceSample? distance = null;
        MovementSkill? movement = null;
        if (active != null)
        {
            // 処理の後では、詠唱時間を変える状態が消えたり、向きが変わったりする。
            Guard(() =>
            {
                castMs = type == ActionType.Action ? ActionManager.GetAdjustedCastTime(type, actionId) : 0;
                distance = Distance(Character((uint)targetId));
                movement = type == ActionType.Action ? MovementOf(actionId, (uint)targetId, location) : null;
            });
        }

        var result = useActionLocationHook!.Original(self, type, actionId, targetId, location, extraParam, a7);

        // 番号が進んでいなければ、要求は送られていない(使用条件を満たさないなど)。
        var sequence = self->LastUsedActionSequence;
        if (active != null && sequence != before)
        {
            var animationLock = self->AnimationLock;
            Guard(() =>
            {
                if (type != ActionType.Action)
                {
                    active.IgnoreRequest();
                    return;
                }

                active.OnRequest(stamp, new(
                    actionId, dataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId)?.Name.ExtractText(), sequence, castMs, animationLock,
                    playerState.ClassJob.RowId, playerState.EffectiveLevel, distance, movement));
            });
        }

        return result;
    }

    private void OnCastCancelledDetour(ActionManager* self)
    {
        var stamp = Now();
        castCancelledHook!.Original(self);
        ActiveTracker()?.OnCastCancelled(stamp);
    }

    private void EffectDetour(
        uint casterId, Character* caster, Vector3* position, ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds)
    {
        if (ActiveTracker() is { } observer)
        {
            Guard(() =>
            {
                if (MovesSelf(header, effects, targetIds))
                {
                    observer.OnKnockback(Now());
                }
            });
        }

        if (casterId != selfEntityId || header->ActionType != (byte)ActionType.Action || ActiveTracker() is not { } active)
        {
            effectHook!.Original(casterId, caster, position, header, effects, targetIds);
            return;
        }

        // パケットの中身は処理の後に残る保証がないので、先に写す。
        var stamp = Now();
        var manager = ActionManager.Instance();
        var lockBefore = manager->AnimationLock;
        TimingEffect? effect = null;
        Guard(() =>
        {
            var targets = new List<TimingEffectTarget>();
            for (var i = 0; header->SourceSequence != 0 && i < header->NumTargets; i++)
            {
                var entityId = targetIds[i].ObjectId;
                var target = Character(entityId);
                var types = new List<int>();
                for (var j = 0; j < EffectsPerTarget; j++)
                {
                    if (effects[i].Effects[j].Type is not 0 and var type)
                    {
                        types.Add(type);
                    }
                }

                var kind = KindOf(target);
                targets.Add(new(entityId, kind, kind == TimingTargetKind.Enemy ? target->BaseId : 0, types, Distance(target), kind == TimingTargetKind.Enemy ? target->MaxHealth : null,
                    kind is TimingTargetKind.Enemy or TimingTargetKind.Self ? new HpSample(target->Health) : null));
            }

            effect = new(header->SourceSequence, header->GlobalSequence, header->ActionId, lockBefore, header->AnimationLock, 0, targets);
        });

        effectHook!.Original(casterId, caster, position, header, effects, targetIds);

        var lockAfter = manager->AnimationLock;
        if (effect != null)
        {
            Guard(() => active.OnEffect(stamp, effect with
            {
                LockAfter = lockAfter,
                Targets = effect.Targets.Select(t => t.Hp == null ? t : t with { Hp = t.Hp with { AfterEffect = HpOf(t.EntityId) } }).ToList(),
            }));
        }
    }

    private nint ResultDetour(uint recipientId, byte* packet, byte isReplay) =>
        HandleResult(resultHook!, recipientId, packet, isReplay, ResultStride, ResultTargetIndexOffset, isBasic: false);

    private nint ResultBasicDetour(uint recipientId, byte* packet, byte isReplay) =>
        HandleResult(resultBasicHook!, recipientId, packet, isReplay, BasicStride, BasicTargetIndexOffset, isBasic: true);

    private nint HandleResult(Hook<EffectResultDelegate> hook, uint recipientId, byte* packet, byte isReplay, int stride, int indexOffset, bool isBasic)
    {
        if (packet == null || ActiveTracker() is not { } active)
        {
            return hook.Original(recipientId, packet, isReplay);
        }

        // ほかのキャラクターの分も大量に通る。件数と捨てた理由だけを残し、待っている通し番号がなければ、すぐ元の処理に渡す。
        var stamp = Now();
        List<TimingResult>? results = null;
        Guard(() =>
        {
            active.OnResultPacket(isBasic);
            for (var i = 0; i < packet[0]; i++)
            {
                var entry = packet + (stride * i);
                var result = new TimingResult(*(uint*)(entry + 4), entry[indexOffset], *(uint*)(entry + 8), recipientId, isBasic, null, null, *(uint*)(entry + 0xC));
                if (active.ObserveResult(stamp, result.GlobalSequence, result.TargetIndex, result.TargetId, recipientId, isBasic, isReplay != 0))
                {
                    (results ??= []).Add(result);
                }
            }
        });

        if (results == null)
        {
            return hook.Original(recipientId, packet, isReplay);
        }

        var before = HpOf(recipientId);
        var returned = hook.Original(recipientId, packet, isReplay);
        var after = HpOf(recipientId);
        Guard(() => results.ForEach(r => active.OnResult(stamp, r with { HpBefore = before, HpAfter = after })));
        return returned;
    }

    private MovementSkill? MovementOf(uint actionId, uint targetId, Vector3* location)
    {
        // 使用者が動くかどうかは、Action シートの BehaviourType で分かる。
        if (dataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId) is not { } row || !MovementSkill.Matches(actionId, row.BehaviourType))
        {
            return null;
        }

        var target = targetId == selfEntityId ? 0 : targetId;
        var profile = potencies.Get(actionId, (int)playerState.ClassJob.RowId, playerState.EffectiveLevel);
        var character = Character(target);
        return new(
            row.BehaviourType, row.TargetArea, target, PositionOf(target), profile == null ? null : MovementDetector.Detect(profile, [])?.Kind,
            character == null ? null : KindOf(character), row.TargetArea && location != null ? *location : null);
    }

    private bool MovesSelf(ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targetIds)
    {
        for (var i = 0; i < header->NumTargets; i++)
        {
            for (var j = 0; targetIds[i].ObjectId == selfEntityId && j < EffectsPerTarget; j++)
            {
                if (effects[i].Effects[j].Type is >= FirstKnockbackEffect and <= LastKnockbackEffect)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Vector3? PositionOf(uint entityId)
    {
        var character = Character(entityId);
        return character == null ? null : (Vector3)character->Position;
    }

    private static uint? HpOf(uint entityId)
    {
        var character = Character(entityId);
        return character == null ? null : character->Health;
    }

    private static Character* Character(uint entityId) =>
        entityId is 0 or InvalidEntityId ? null : (Character*)CharacterManager.Instance()->LookupBattleCharaByEntityId(entityId);

    private TimingTargetKind KindOf(Character* target) => target == null ? TimingTargetKind.Unknown
        : target->EntityId == selfEntityId ? TimingTargetKind.Self
        : target->ObjectKind switch
        {
            ObjectKind.Pc => TimingTargetKind.Player,
            ObjectKind.BattleNpc => TimingTargetKind.Enemy,
            _ => TimingTargetKind.Other,
        };

    private DistanceSample? Distance(Character* target)
    {
        var self = Character(selfEntityId);
        if (self == null || target == null || self == target)
        {
            return null;
        }

        var delta = (Vector3)target->Position - (Vector3)self->Position;
        return new(
            Math.Round(Math.Sqrt((delta.X * delta.X) + (delta.Z * delta.Z)), 3), Math.Round(delta.Y, 3),
            Math.Round(self->HitboxRadius, 3), Math.Round(target->HitboxRadius, 3));
    }

    /// <summary>計測中なら記録先を返す。記録はメインスレッドだけで行い、それ以外は数だけ残す。</summary>
    private ActionTimingTracker? ActiveTracker()
    {
        if (tracker is { } active && !ThreadSafety.IsMainThread)
        {
            active.CountOffThread();
            return null;
        }

        return tracker;
    }

    private static TimingStamp Now()
    {
        var framework = GameFramework.Instance();
        return new(Stopwatch.GetTimestamp(), framework == null ? 0 : framework->FrameCounter);
    }

    /// <summary>記録側の例外を、ゲームの処理に伝えない。</summary>
    private void Guard(System.Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            if (!loggedError)
            {
                loggedError = true;
                LastError = ex.Message;
                log.Error(ex, "アクションの計測中に問題が起きました");
            }
        }
    }
}
