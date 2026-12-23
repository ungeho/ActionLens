// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Numerics;
using ActionLens.Core.Comparison;
using ActionLens.Core.Healing;
using ActionLens.Core.Profiles;
using ActionLens.Core.Settings;
using ActionLens.Core.Tooltip;
using ActionLens.Localization;
using ActionLens.Simulation;
using ActionLens.Tooltip;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace ActionLens.Windows;

/// <summary>
/// 保存した能力値プロファイルで、回復量・バリア量を計算する画面(「/actionlens sim」)。
/// 現在のキャラクターの能力値・ジョブ・レベルは使わず、Tooltip の表示とも混ぜない。
/// </summary>
/// <remarks>
/// 配置(2026-12-22 のユーザーの方針): 上部に操作と条件の要約、その下にロールボーナス、残りをシミュレーション結果に充てる。
/// 結果は固定の高さの枠に入れず、ウィンドウ全体でスクロールする。文字の色・余白・表は設定画面の規則(表示ガイドライン 9.6)に従う。
/// 計算結果の解釈に要る注意(暫定値、条件の未適用、推定できない理由)は折りたたまない。
/// </remarks>
public sealed class SimulationWindow : Window
{
    private static readonly PartyBonusRole[] AllRoles = Enum.GetValues<PartyBonusRole>();

    /// <summary>
    /// 条件の詳細に並べる能力値(キャプチャした原本)と、名前を引く BaseParam の行。名前は独自に訳さず、表示の言語のシートから引く。
    /// </summary>
    private static readonly (string Key, uint BaseParam)[] ShownAttributes =
    [
        (AttributeKeys.Strength, 1), (AttributeKeys.Dexterity, 2), (AttributeKeys.Vitality, 3), (AttributeKeys.Intelligence, 4), (AttributeKeys.Mind, 5),
        (AttributeKeys.CriticalHit, 27), (AttributeKeys.Determination, 44), (AttributeKeys.DirectHitRate, 22), (AttributeKeys.Tenacity, 19),
        (AttributeKeys.SkillSpeed, 45), (AttributeKeys.SpellSpeed, 46), (AttributeKeys.Piety, 6), (AttributeKeys.Defense, 21), (AttributeKeys.MagicDefense, 24),
        (AttributeKeys.MaximumHp, 7), (AttributeKeys.MaximumMp, 8),
    ];

    private readonly StatsProfileRepository repository;
    private readonly CharacterStatsReader reader;
    private readonly SimulationActionList actions;
    private readonly PerformanceAnalyzer analyzer;
    private readonly Localizer localizer;
    private readonly IDataManager dataManager;
    private readonly ITextureProvider textures;
    private readonly string pluginVersion;

    private Vector4 helpColor = new(0.8f, 0.8f, 0.8f, 1);
    private string? selectedId;
    private bool bonusEnabled;

    // 利用者がシミュレーションの条件を変えたか。変えるまではキャプチャ時の条件(原本)で計算する。
    private bool selectionChanged;
    private HashSet<PartyBonusRole> roles = [];
    private HashSet<PartyBonusRole> capturedEdit = [];
    private readonly HashSet<uint> expanded = [];
    private string? status;
    private string? cacheKey;
    private Result? cache;

    // 比較(B)。A は選んでいるプロファイル。B のロールボーナスは A とは別に持つ(元のプロファイルは変えない)。
    private string? compareId;
    private bool bonusEnabledB;
    private bool selectionChangedB;
    private HashSet<PartyBonusRole> rolesB = [];
    private readonly HashSet<uint> compareExpanded = [];
    private string? compareCacheKey;
    private ComparisonResult? compareCache;

    public SimulationWindow(
        StatsProfileRepository repository, CharacterStatsReader reader, SimulationActionList actions, PerformanceAnalyzer analyzer,
        Localizer localizer, IDataManager dataManager, ITextureProvider textures, string pluginVersion)
        : base("Simulation###ActionLensSimulation")
    {
        this.repository = repository;
        this.reader = reader;
        this.actions = actions;
        this.analyzer = analyzer;
        this.localizer = localizer;
        this.dataManager = dataManager;
        this.textures = textures;
        this.pluginVersion = pluginVersion;

        // 大きさは設定画面と同じく、Dalamud の Window が UI 倍率を掛けるものとして扱う。
        Size = new Vector2(560, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 320), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
    }

    public override void PreDraw() => WindowName = $"{Get("Title")}###ActionLensSimulation";

    public override void Draw()
    {
        var style = ImGui.GetStyle();
        var background = style.Colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        helpColor = ReadableColors.Help(ReadableColors.Over(style.Colors[(int)ImGuiCol.Text], background), background);

        SyncWithProfiles();
        DrawTopBar();
        Help(Get("Notice"));
        DrawMessages();
        if (Selected is not { } profile)
        {
            ImGui.Spacing();
            Help(Get(repository.Profiles.Count == 0 ? "NoProfiles" : "NoSelection"));
            return;
        }

        DrawSummary(profile);
        Section();

        // 比較する(B)の選択は、ロールボーナスの上に置く(比較中も単独でも同じ位置)。
        DrawCompareSelector(profile);
        if (CompareProfile(profile) is { } b)
        {
            // 比較中は、A・B の計算条件を左右に並べ、結果は比較の一覧にする。単独の結果は比較をやめると戻る。
            var mainKey = reader.Derive(profile.Conditions.ClassJobId, profile.Conditions.Level, profile.Conditions.TribeId) is { } d ? MainKey(d.Kind) : null;
            var (simulatedA, simulatedB) = DrawBonusPair(profile, b, mainKey);
            Section();
            DrawComparison(profile, simulatedA, b, simulatedB);
            return;
        }

        ImGui.Spacing();
        var simulated = DrawBonus(profile);
        Section();
        DrawResults(profile, simulated);
    }

    /// <summary>シンク条件の再現ガイドを開く操作(Plugin が設定する)。</summary>
    public System.Action? OpenGuide { get; set; }

    /// <summary>プロファイルの共有(コピーと取り込み)の画面を開く操作(Plugin が設定する)。</summary>
    public System.Action? OpenShare { get; set; }

    /// <summary>プロファイルの管理(複数の名前の変更と削除)の画面を開く操作(Plugin が設定する)。</summary>
    public System.Action? OpenManage { get; set; }

    /// <summary>A(選択中)と B(比較対象)のプロファイルの ID。管理の画面の削除の確認で示す。</summary>
    internal (string? A, string? B) SelectionIds => (Selected?.Id, compareId is { } id && repository.Profiles.Any(p => p.Id == id) ? id : null);

    // 一覧が変わったか(管理の画面での削除・名前の変更、取り込み)を知るための、前のフレームの一覧。
    private IReadOnlyList<StatsProfile>? seenProfiles;

    /// <summary>
    /// 一覧が変わったら、なくなったプロファイルの選択(A・B)を解除し、計算の結果の控えを捨てる(名前や内容の古い控えを出さない)。
    /// </summary>
    private void SyncWithProfiles()
    {
        var profiles = repository.Profiles;
        if (ReferenceEquals(seenProfiles, profiles))
        {
            return;
        }

        seenProfiles = profiles;
        if (selectedId != null && profiles.All(p => p.Id != selectedId))
        {
            selectedId = null;
            selectionChanged = false;
        }

        if (compareId != null && profiles.All(p => p.Id != compareId))
        {
            compareId = null;
            selectionChangedB = false;
        }

        cacheKey = null;
        cache = null;
        compareCacheKey = null;
        compareCache = null;
    }

    /// <summary>選んでいるプロファイル(ガイドでキャプチャ元と攻略先を比べるため)。</summary>
    public StatsProfile? Selected => repository.Profiles.FirstOrDefault(p => p.Id == selectedId);

    // ---- 上部: プロファイルの選択と操作 ----

    private void DrawTopBar()
    {
        var style = ImGui.GetStyle();
        var manage = Get("Manage");
        var share = localizer.Get("Share.Open");
        var capture = Get("Capture");
        var guide = localizer.Get("Sync.Open");
        float ButtonWidth(string text) => ImGui.CalcTextSize(text).X + (style.FramePadding.X * 2);
        var buttons = ButtonWidth(manage) + style.ItemSpacing.X + ButtonWidth(capture)
            + (OpenShare != null ? style.ItemSpacing.X + ButtonWidth(share) : 0)
            + (OpenGuide != null ? style.ItemSpacing.X + ButtonWidth(guide) : 0);
        var avail = ImGui.GetContentRegionAvail().X;

        // 選択欄は名前の長さに合わせ、横に伸ばしすぎない。狭いときはボタンを次の行に送る。
        var longest = repository.Profiles.Select(p => ImGui.CalcTextSize(Label(p)).X).DefaultIfEmpty(ImGui.CalcTextSize(Get("Select")).X).Max();
        var wanted = longest + ImGui.GetFrameHeight() + (style.FramePadding.X * 2);
        var minimum = ImGui.GetFontSize() * 8;
        var sameLine = avail - buttons - style.ItemSpacing.X >= minimum;
        var comboWidth = Math.Min(wanted, sameLine ? avail - buttons - style.ItemSpacing.X : avail);

        ImGui.SetNextItemWidth(Math.Max(minimum, comboWidth));
        using (OpaquePopup())
        using (var combo = ImRaii.Combo("##profile", Selected is { } s ? Label(s) : Get("Select")))
        {
            if (combo)
            {
                foreach (var p in repository.Profiles)
                {
                    if (ImGui.Selectable($"{Label(p)}##{p.Id}", p.Id == selectedId))
                    {
                        Select(p);
                    }

                    // 長い名前は欄で切れるので、ホバーで全体を出す。
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetTooltip(Label(p));
                    }
                }
            }
        }

        if (Selected is { } shown && ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(Label(shown));
        }

        // 1行に入るときは選択欄の右に右揃えで並べる。入らないときは次の行から、入る分だけ横に並べて折り返す
        // (幅は文字と ImGui の余白から求めるので、日本語・英語と UI 倍率に追従する。2026-12-22、狭い幅でガイドのボタンが見切れていた)。
        Flow? flow = null;
        if (sameLine)
        {
            ImGui.SameLine(ImGui.GetCursorPosX() + avail - buttons);
        }
        else
        {
            flow = new Flow();
        }

        void Place(string label)
        {
            if (flow != null)
            {
                flow.Next(ButtonWidth(label));
            }
            else if (label != manage)
            {
                ImGui.SameLine();
            }
        }

        // 管理(複数の名前の変更と削除)は別のウィンドウで、シミュレーションの選択に依存しない。共有は独立したボタンで、プロファイルがなくても開ける。
        Place(manage);
        using (ImRaii.Disabled(OpenManage == null || repository.Profiles.Count == 0))
        {
            if (ImGui.Button(manage))
            {
                OpenManage?.Invoke();
            }
        }

        if (OpenShare != null)
        {
            Place(share);
            if (ImGui.Button(share))
            {
                OpenShare();
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(localizer.Get("Share.OpenHelp"));
            }
        }

        Place(capture);
        using (ImRaii.Disabled(!repository.CanSave))
        {
            if (ImGui.Button(capture))
            {
                Capture();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(Get("CaptureHelp"));
        }

        // キャプチャの横に、シンク条件の再現ガイドを開くボタン(どこでキャプチャすればよいかを調べる)。
        if (OpenGuide != null)
        {
            Place(guide);
            if (ImGui.Button(guide))
            {
                OpenGuide();
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(localizer.Get("Sync.OpenHelp"));
            }
        }

    }

    private void DrawMessages()
    {
        if (!repository.CanSave)
        {
            Warning(Get("CannotSave"), ImGuiColors.DalamudRed);
            foreach (var issue in repository.Issues)
            {
                Help($"・{issue}");
            }
        }

        if (repository.LastError is { } error)
        {
            Warning(Fill("SaveFailed", error), ImGuiColors.DalamudRed);
        }

        if (status != null)
        {
            Help(status);
        }
    }

    private void Capture()
    {
        if (reader.Capture(Fill("DefaultName", repository.Profiles.Count + 1), GameVersion(), pluginVersion) is not { } profile)
        {
            status = Get("CaptureFailed");
            return;
        }

        var c = profile.Conditions;
        profile = profile with
        {
            Name = ProfileNaming.DefaultName(
                JobName(c.ClassJobId), c.Level, c.ItemLevelCap, c.ItemLevelCapSource,
                c.ContentFinderConditionId != 0 ? ContentName(c.ContentFinderConditionId) : null,
                repository.Profiles.Select(p => p.Name), Get("NameLevel"), Get("NameItemLevel"), Get("NameSeparator"), Get("NameNumber")),
        };
        if (repository.Add(profile))
        {
            Select(profile);
            status = Fill("Captured", profile.Name);
        }
    }

    private void Select(StatsProfile profile)
    {
        selectedId = profile.Id;
        status = null;
        ResetBonus(profile);
    }

    private void ResetBonus(StatsProfile profile)
    {
        roles = [.. profile.Bonus.Roles];
        bonusEnabled = profile.Bonus.Percent is > 0;
        selectionChanged = false;
        capturedEdit = [.. profile.Bonus.Roles];
        cacheKey = null;
    }

    // ---- キャプチャ条件: 要約は常に、詳細は折りたたみ ----

    private void DrawSummary(StatsProfile profile)
    {
        var c = profile.Conditions;
        // コンテンツの実効の上限。不確かなら「未確定」を添える(詳細は折りたたみの条件の表)。
        var sync = Text(CaptureSyncDisplay.Summary(c, out var capUncertain));
        var parts = new List<string>
        {
            Fill("SummaryLevel", c.Level),
            capUncertain ? Fill("SummaryUncertain", sync) : sync,
            Get(c.HasFoodOrMedicine ? "SummaryFood" : "SummaryNoFood"),
            Fill("SummaryBonus", BonusShort(profile.Bonus)),
        };

        Help(string.Join(Get("SummarySeparator"), parts));

        // 共有から取り込んだもの: 中身は共有元のキャプチャで、この環境では確かめていない。
        if (profile.Origin is { Kind: ProfileOriginKind.Imported })
        {
            ImGui.TextColored(ImGuiColors.DalamudOrange, localizer.Get("Share.ImportedNote"));
        }

        if (MayHaveMissedMinimumItemLevel(profile))
        {
            Warning(Get("MinimumItemLevelNotChecked"), ImGuiColors.DalamudOrange);
        }
        else if (c.ItemLevelCapSource is ItemLevelCapSource.MinimumItemLevelUnknown or ItemLevelCapSource.MinimumItemLevelUnknownWithContentSync)
        {
            Warning(Get("MinimumItemLevelUnknown"), ImGuiColors.DalamudOrange);
        }
        var others = OtherStatuses(c);
        if (others.Count > 0)
        {
            ImGui.SameLine();
            ImGui.TextColored(ImGuiColors.DalamudOrange, Fill("SummaryStatuses", others.Count));
        }

        if (ImGui.TreeNode($"{Get("ConditionDetails")}###conditions"))
        {
            DrawConditionTable(profile);
            ImGui.Spacing();
            DrawAttributeTable(profile);
            ImGui.Spacing();
            DrawCapturedBonusEditor(profile);
            ImGui.TreePop();
        }
    }

    private void DrawConditionTable(StatsProfile profile)
    {
        var c = profile.Conditions;
        var rows = new List<(string Key, string Value)>
        {
            ("Job", Fill("JobLevel", JobName(c.ClassJobId), c.Level)),
            ("Name", profile.Name),
            ("Origin", profile.Origin is { } origin
                ? Fill("OriginImported", origin.ImportedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), origin.ImportedWithPluginVersion)
                : Get("OriginCaptured")),
            ("Sync", Get(c.LevelSynced ? "Yes" : "No")),
            ("ItemLevelCap", Text(CaptureSyncDisplay.ItemLevelCap(c))),
            ("CapSource", Get(c.ItemLevelCapSource is { } source ? $"CapSource.{source}" : "CapSource.NotRecorded")),
            ("CapCertainty", Text(CaptureSyncDisplay.CapCertaintyText(c))),
            ("DutyEntry", DutyEntryText(c.DutyEntry)),
            ("Content", c.ContentFinderConditionId == 0 ? Get("OutsideContent") : ContentName(c.ContentFinderConditionId)),
            ("Food", Get(c.HasFoodOrMedicine ? "FoodYes" : "FoodNo")),
        };
        var others = OtherStatuses(c);
        if (others.Count > 0)
        {
            rows.Add(("Statuses", string.Join(Get("ListSeparator"), others.Select(StatusName))));
        }

        // 武器そのものの IL、上限を当てはめた後の基本性能、補正の有無と確かさを分けて示す(上限そのものとは別)。
        rows.Add(("WeaponItemLevel", Text(CaptureSyncDisplay.WeaponItemLevel(profile.Weapon))));
        rows.Add(("Weapon", Fill("WeaponValue", profile.Weapon.MagicDamage, profile.Weapon.PhysicalDamage)));
        rows.Add(("WeaponSync", Text(CaptureSyncDisplay.WeaponSync(profile.Weapon))));
        rows.Add(("CapturedBonus", BonusText(profile.Bonus)));
        rows.Add(("Source", Fill("SourceValue", c.GameVersion, c.CapturedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))));

        using (var table = ImRaii.Table("##conditions", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.PadOuterX))
        {
            if (table)
            {
                ImGui.TableSetupColumn("##k", ImGuiTableColumnFlags.WidthFixed);
                ImGui.TableSetupColumn("##v", ImGuiTableColumnFlags.WidthStretch);
                foreach (var (key, value) in rows)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(Get($"Field.{key}"));
                    ImGui.TableNextColumn();
                    Help(value);
                }
            }
        }

        if (others.Count > 0)
        {
            Help(Get("StatusesWarning"));
        }
    }

    /// <summary>キャプチャした能力値(原本)。名前と値の組を、幅に合わせて2組か1組ずつ並べる。</summary>
    private void DrawAttributeTable(StatsProfile profile)
    {
        var items = ShownAttributes.Where(a => profile.Attributes.ContainsKey(a.Key)).ToList();
        var pairs = ImGui.GetContentRegionAvail().X >= ImGui.GetFontSize() * 22 ? 2 : 1;
        ImGui.TextUnformatted(Get("CapturedAttributes"));
        using var table = ImRaii.Table("##attributes", pairs * 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.SizingStretchSame);
        if (!table)
        {
            return;
        }

        foreach (var (key, _) in items)
        {
            ImGui.TableNextColumn();
            Help(AttributeName(key));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(profile.Attributes[key].ToString("N0", CultureInfo.CurrentCulture));
        }
    }

    private void DrawCapturedBonusEditor(StatsProfile profile)
    {
        ImGui.TextUnformatted(Get("EditCapturedBonus"));
        Help(Get("EditCapturedBonusHelp"));
        RoleCheckboxes("captured", capturedEdit);
        using (ImRaii.Disabled(!repository.CanSave))
        {
            if (ImGui.Button(Get("ApplyCapturedBonus")))
            {
                Store(profile with { Bonus = new CapturedRoleBonus([.. capturedEdit.Order()], BonusCertainty.UserSpecified, BonusBasis.UserSelected) });
            }

            ImGui.SameLine();
            if (ImGui.Button(Get("MarkCapturedBonusUnknown")))
            {
                Store(profile with { Bonus = new CapturedRoleBonus([], BonusCertainty.Unknown, BonusBasis.Undetermined) });
            }
        }
    }

    private void Store(StatsProfile updated)
    {
        if (repository.Replace(updated))
        {
            ResetBonus(updated);
        }
    }

    // ---- ロールボーナス ----

    private SimulatedAttributes DrawBonus(StatsProfile profile)
    {
        var selection = new RoleSelection(bonusEnabled, roles);
        var simulated = ProfileSimulation.Simulate(profile, selectionChanged ? selection : null);

        HeaderWithValue(Get("RoleBonus"), $"+{selection.Percent}%", ImGuiColors.HealerGreen);

        // 適用の切り替えと5つのロールを横に並べ、幅が足りなければ折り返す(キャプチャ時が不明でも選べる。反映しないことは下に示す)。
        var flow = new Flow();
        flow.Next(CheckboxWidth(Get("ApplyRoleBonus")));
        if (ImGui.Checkbox(Get("ApplyRoleBonus"), ref bonusEnabled))
        {
            selectionChanged = true;
            cacheKey = null;
        }

        using (ImRaii.Disabled(!bonusEnabled))
        {
            RoleCheckboxes("sim", roles, () => selectionChanged = true, flow);
        }

        var reset = Get("ResetToCaptured");
        flow.Next(ImGui.CalcTextSize(reset).X + (ImGui.GetStyle().FramePadding.X * 2));
        using (ImRaii.Disabled(!selectionChanged))
        {
            if (ImGui.Button(reset))
            {
                ResetBonus(profile);
            }
        }

        ImGui.Spacing();
        DrawMainStat(profile, simulated);
        DrawBonusNotes(profile, simulated);
        return simulated;
    }

    /// <summary>キャプチャ時の主能力値、計算に使う値、その差を3列で並べる。</summary>
    private void DrawMainStat(StatsProfile profile, SimulatedAttributes simulated)
    {
        if (reader.Derive(profile.Conditions.ClassJobId, profile.Conditions.Level, profile.Conditions.TribeId) is not { } d)
        {
            return;
        }

        var key = MainKey(d.Kind);
        var name = AttributeName(key);
        var original = profile.Attribute(key);
        var used = simulated.Values.TryGetValue(key, out var u) ? u : (int?)null;
        using var table = ImRaii.Table("##mainstat", 3, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.PadOuterX);
        if (!table)
        {
            return;
        }

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        Help(Fill("ColumnCaptured", name));
        ImGui.TableNextColumn();
        Help(Fill("ColumnUsed", name));
        ImGui.TableNextColumn();
        Help(Get("ColumnDifference"));

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(Number(original));
        ImGui.TableNextColumn();
        if (simulated.Status == SimulationBonusStatus.Provisional)
        {
            ImGui.TextColored(ImGuiColors.DalamudOrange, Fill("ProvisionalValue", Number(used)));
        }
        else
        {
            ImGui.TextUnformatted(Number(used));
        }

        ImGui.TableNextColumn();
        var diff = used - original;
        if (diff is { } v and not 0)
        {
            ImGui.TextColored(v > 0 ? ImGuiColors.HealerGreen : ImGuiColors.DalamudOrange, v.ToString("+#,0;-#,0", CultureInfo.CurrentCulture));
        }
        else
        {
            ImGui.TextUnformatted("±0");
        }

        if (simulated.Status == SimulationBonusStatus.Provisional && simulated.BaseValues.TryGetValue(key, out var b))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
            Help(Fill("BaseValue", Number(b)));
        }
    }

    /// <summary>解釈に要る注意は短く常に出し、規則の説明は折りたたみに置く。</summary>
    private void DrawBonusNotes(StatsProfile profile, SimulatedAttributes simulated, bool showDetails = true)
    {
        var unknown = profile.Bonus.Certainty == BonusCertainty.Unknown;
        switch (simulated.Status)
        {
            case SimulationBonusStatus.Provisional:
                Warning(Get("StatusProvisional"), ImGuiColors.DalamudOrange);
                break;
            case SimulationBonusStatus.CapturedBonusUnknown:
                Warning(Fill("NotApplied", simulated.RequestedPercent), ImGuiColors.DalamudRed);
                Warning(Get("StatusUnknown"), ImGuiColors.DalamudRed);
                break;
            case SimulationBonusStatus.ReverseFailed:
                Warning(Fill("NotApplied", simulated.RequestedPercent), ImGuiColors.DalamudRed);
                Warning(Get("StatusReverseFailed"), ImGuiColors.DalamudRed);
                break;
            default:
                if (unknown)
                {
                    Warning(Get("StatusUnknownUntouched"), ImGuiColors.DalamudOrange);
                }

                break;
        }

        if (!simulated.MaximumHpAvailable)
        {
            Warning(Get("MaximumHpNotSimulated"), ImGuiColors.DalamudOrange);
        }

        if (showDetails && ImGui.TreeNode($"{Get("BonusDetails")}###bonus-details"))
        {
            Help(Get("RoleNote"));
            ImGui.Spacing();
            Help(Get("BonusRuleDetails"));
            ImGui.TreePop();
        }
    }

    // ---- シミュレーション結果 ----

    private void DrawResults(StatsProfile profile, SimulatedAttributes simulated)
    {
        var result = Compute(profile, simulated);

        // 見出しの右に、すべて開く・閉じるを置く(各行はクリックで個別に開く)。
        var open = Get("ExpandAll");
        var close = Get("CollapseAll");
        var style = ImGui.GetStyle();
        var buttons = ImGui.CalcTextSize(open).X + ImGui.CalcTextSize(close).X + (style.FramePadding.X * 4) + style.ItemSpacing.X;
        var start = ImGui.GetCursorPosX();
        var avail = ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(Get("Results"));
        if (avail - ImGui.CalcTextSize(Get("Results")).X > buttons + style.ItemSpacing.X)
        {
            ImGui.SameLine(start + avail - buttons);
        }

        using (ImRaii.Disabled(result.Rows.Count == 0))
        {
            if (ImGui.SmallButton(open))
            {
                expanded.UnionWith(result.Rows.Select(r => r.Id));
            }

            ImGui.SameLine();
            if (ImGui.SmallButton(close))
            {
                expanded.Clear();
            }
        }

        DrawSharedNotes(profile, simulated, result);
        ImGui.Spacing();
        if (result.Error is { } error)
        {
            Warning(error, ImGuiColors.DalamudRed);
            return;
        }

        if (result.Rows.Count == 0)
        {
            Help(Get("NoActions"));
            return;
        }

        DrawRows(result.Rows);
    }

    /// <summary>
    /// 結果に共通の前提と注意を、一覧の上に1回だけ書く。計算に使った条件、ロールボーナスを変えたときの暫定値、推定の前提、
    /// 保存した条件による未検証の条件、習得の条件、置換で隠したアクション。各アクションには、そのアクション固有の条件だけを書く。
    /// </summary>
    private void DrawSharedNotes(StatsProfile profile, SimulatedAttributes simulated, Result result)
    {
        ImGui.TextColored(
            simulated.Status is SimulationBonusStatus.CapturedBonusUnknown or SimulationBonusStatus.ReverseFailed
                ? ImGuiColors.DalamudRed
                : simulated.Status == SimulationBonusStatus.Provisional ? ImGuiColors.DalamudOrange : helpColor,
            AppliedText(simulated));
        if (simulated.Status == SimulationBonusStatus.Provisional)
        {
            Warning(Get("SharedProvisional"), ImGuiColors.DalamudOrange);
        }

        foreach (var line in result.SharedNotes)
        {
            Help(line);
        }

        Help(Fill("UnlockNote", profile.Conditions.Level));
        Help(Get("RowLegend"));
        if (result.Hidden.Count > 0 && ImGui.TreeNode($"{Fill("HiddenUpgrades", result.Hidden.Count)}###hidden-upgrades"))
        {
            Help(Get("HiddenUpgradesHelp"));
            foreach (var (from, to, level) in result.Hidden)
            {
                Help(Fill("HiddenUpgradeRow", from, to, level));
            }

            ImGui.TreePop();
        }
    }

    /// <summary>
    /// 通常表示: 原則1アクション1行(アイコン、名前、回復量の列、バリア量の列。数値は右揃え)。複合効果は行を増やす。
    /// 行をクリックすると、その下に詳細を開く。推定できない理由は、閉じていても行の下に出す(結果の解釈に必須)。
    /// 独立したスクロール領域は使わず、ウィンドウ全体でスクロールする。
    /// </summary>
    private void DrawRows(IReadOnlyList<Row> rows)
    {
        var style = ImGui.GetStyle();
        var line = ImGui.GetTextLineHeight();
        var pad = Math.Max(1f, style.ItemSpacing.Y * 0.25f);
        var gap = ImGui.GetFontSize() * 0.6f;
        var avail = ImGui.GetContentRegionAvail().X;

        string Cell(HealSummaryItem i) => i.Value + (i.HasUnverified ? Get("UnverifiedMark") : string.Empty);
        // 継続回復は、合計か1回あたりか、着弾・設置時を含む合計かを短いラベルで示す。
        string Qualifier(HealSummaryItem i) => string.Join(
            Get("ListSeparator"),
            (i.Kind is HealSummaryKind.SustainedPerTick or HealSummaryKind.SustainedTotal or HealSummaryKind.DirectAndSustainedTotal or HealSummaryKind.PlacementAndSustainedTotal
                ? [Get($"Kind.{i.Kind}")] : Array.Empty<string>()).Concat(i.Qualifiers));

        // 回復力(総回復力など)は HP の量ではないので、数値の列に入れない(詳細表示には残る)。
        rows = [.. rows.Select(r => r with { Items = [.. r.Items.Where(i => i.Kind != HealSummaryKind.Potency)] })];
        float ColumnWidth(HealSummaryColumn column, string header)
        {
            var width = ImGui.CalcTextSize(header).X;
            foreach (var i in rows.SelectMany(r => r.Items).Where(i => i.Column == column && i.Value != null))
            {
                var q = Qualifier(i);
                width = Math.Max(width, ImGui.CalcTextSize(Cell(i)).X + (q.Length > 0 ? ImGui.CalcTextSize(q).X + gap : 0));
            }

            return width;
        }

        var hasBarrier = rows.Any(r => r.Items.Any(i => i.Column == HealSummaryColumn.Barrier && i.Value != null));
        var hasHeal = rows.Any(r => r.Items.Any(i => i.Column == HealSummaryColumn.Heal && i.Value != null));
        var healWidth = hasHeal ? ColumnWidth(HealSummaryColumn.Heal, Get("ColumnHeal")) : 0;
        var barrierWidth = hasBarrier ? ColumnWidth(HealSummaryColumn.Barrier, Get("ColumnBarrier")) : 0;
        var arrow = line * 0.7f;
        var nameStart = arrow + style.ItemInnerSpacing.X + line + style.ItemInnerSpacing.X;
        var nameWidth = avail - nameStart - healWidth - barrierWidth - (gap * ((hasHeal ? 1 : 0) + (hasBarrier ? 1 : 0)));

        // 狭いときは、値を名前の下に並べる(値は省かない)。
        var stacked = nameWidth < ImGui.GetFontSize() * 6;
        var healRight = avail - (hasBarrier ? barrierWidth + gap : 0);
        var barrierRight = avail;

        // 列の見出し。
        var origin = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var help = ImGui.ColorConvertFloat4ToU32(helpColor);
        var text = ImGui.GetColorU32(ImGuiCol.Text);
        if (!stacked)
        {
            draw.AddText(origin + new Vector2(nameStart, 0), help, Get("ColumnAction"));
            if (hasHeal)
            {
                draw.AddText(origin + new Vector2(healRight - ImGui.CalcTextSize(Get("ColumnHeal")).X, 0), help, Get("ColumnHeal"));
            }

            if (hasBarrier)
            {
                draw.AddText(origin + new Vector2(barrierRight - ImGui.CalcTextSize(Get("ColumnBarrier")).X, 0), help, Get("ColumnBarrier"));
            }

            ImGui.Dummy(new Vector2(avail, line));
        }

        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, 0));
        var index = 0;
        foreach (var row in rows)
        {
            var heals = row.Items.Where(i => i.Column == HealSummaryColumn.Heal && i.Value != null).ToList();
            var barriers = row.Items.Where(i => i.Column == HealSummaryColumn.Barrier && i.Value != null).ToList();
            var valueLines = stacked ? heals.Count + barriers.Count : Math.Max(heals.Count, barriers.Count);
            var lines = stacked ? 1 + valueLines : Math.Max(1, valueLines);
            var height = (lines * line) + (pad * 2);
            var isOpen = expanded.Contains(row.Id);
            var top = ImGui.GetCursorScreenPos();

            if (index++ % 2 == 1)
            {
                draw.AddRectFilled(top, top + new Vector2(avail, height), ImGui.GetColorU32(ImGuiCol.TableRowBgAlt));
            }

            if (ImGui.Selectable($"##row{row.Id}", isOpen, ImGuiSelectableFlags.None, new Vector2(avail, height)))
            {
                if (!expanded.Remove(row.Id))
                {
                    expanded.Add(row.Id);
                }
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"{row.Name}\n{Get(isOpen ? "RowClose" : "RowOpen")}");
            }

            // 開閉の印(三角)。
            var y = top.Y + pad;
            var mid = new Vector2(top.X + (arrow * 0.5f), y + (line * 0.5f));
            var r = arrow * 0.35f;
            if (isOpen)
            {
                draw.AddTriangleFilled(mid + new Vector2(-r, -r * 0.6f), mid + new Vector2(r, -r * 0.6f), mid + new Vector2(0, r * 0.8f), help);
            }
            else
            {
                draw.AddTriangleFilled(mid + new Vector2(-r * 0.6f, -r), mid + new Vector2(r * 0.8f, 0), mid + new Vector2(-r * 0.6f, r), help);
            }

            // アイコン(ゲームのアイコン。フォントの行の高さ)と名前。
            var iconMin = new Vector2(top.X + arrow + style.ItemInnerSpacing.X, y);
            if (row.Icon != 0)
            {
                draw.AddImage(textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty().Handle, iconMin, iconMin + new Vector2(line, line));
            }

            var nameMin = new Vector2(top.X + nameStart, y);
            var nameMax = stacked ? top.X + avail : top.X + nameStart + Math.Max(0, nameWidth);
            draw.PushClipRect(nameMin, new Vector2(nameMax, y + line), true);
            draw.AddText(nameMin, text, row.Name);
            draw.PopClipRect();

            void DrawItem(HealSummaryItem i, float right, float rowY, float left)
            {
                var value = Cell(i);
                var valueX = right - ImGui.CalcTextSize(value).X;
                draw.AddText(new Vector2(top.X + valueX, rowY), text, value);
                if (Qualifier(i) is { Length: > 0 } q)
                {
                    draw.AddText(new Vector2(top.X + Math.Min(left, valueX - gap - ImGui.CalcTextSize(q).X), rowY), help, q);
                }
            }

            if (stacked)
            {
                var k = 1;
                foreach (var i in heals.Concat(barriers))
                {
                    var label = i.Column == HealSummaryColumn.Heal ? Get("ColumnHeal") : Get("ColumnBarrier");
                    draw.AddText(new Vector2(nameMin.X, y + (k * line)), help, label);
                    DrawItem(i, avail, y + (k * line), avail);
                    k++;
                }
            }
            else
            {
                for (var k = 0; k < heals.Count; k++)
                {
                    DrawItem(heals[k], healRight, y + (k * line), healRight - healWidth);
                }

                for (var k = 0; k < barriers.Count; k++)
                {
                    DrawItem(barriers[k], barrierRight, y + (k * line), barrierRight - barrierWidth);
                }
            }

            // 推定できない理由は、閉じていても出す。
            var reasons = row.Items.Where(i => i.Value == null).Select(i => i.Reason).OfType<HpUnsupportedReason>().Distinct().ToList();
            if (reasons.Count > 0 || isOpen)
            {
                using var restore = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, style.ItemSpacing);
                using var indent = ImRaii.PushIndent(nameStart, false);
                foreach (var reason in reasons)
                {
                    Warning(row.Unsupported(reason), ImGuiColors.DalamudOrange);
                }

                if (isOpen)
                {
                    foreach (var detail in row.Detailed)
                    {
                        ImGui.TextWrapped(detail);
                    }

                    ImGui.Spacing();
                }
            }
        }
    }

    private Result Compute(StatsProfile profile, SimulatedAttributes simulated)
    {
        var key = string.Join('|', profile.Id, profile.Bonus.Certainty, string.Join(',', profile.Bonus.Roles), simulated.AppliedPercent, simulated.RequestedPercent, simulated.Status, localizer.DataLanguage, localizer.Get("Sim.Title"));
        if (key == cacheKey && cache != null)
        {
            return cache;
        }

        cacheKey = key;
        var c = profile.Conditions;
        if (reader.Derive(c.ClassJobId, c.Level, c.TribeId) is not { } derivation)
        {
            return cache = new([], [], [], Get("JobUnsupported"));
        }

        // 必要な能力値が欠けていれば、0 とみなした推定は出さず、欠けた項目を示す。
        if (MissingText(profile, derivation) is { } missing)
        {
            return cache = new([], [], [], missing);
        }

        var stats = ProfileSimulation.ToHealStats(profile, simulated, derivation);

        // 下限アイテムレベルの判定の前に保存したプロファイルで、武器の値が違うおそれがあるときは、IL のシンクを未検証として示す(保存値は変えない)。
        if (MayHaveMissedMinimumItemLevel(profile))
        {
            stats = stats with { WeaponSyncUncertain = true };
        }

        // 習得条件(ジョブクエストなど)は判定しない。現在のキャラクターの習得状況を使わないため。
        var context = ComparisonContext.ForLevel(c.ClassJobId, c.Level);
        var formatter = new HealTooltipFormatter(localizer);
        var found = actions.Find(c.ClassJobId, c.Level);
        var estimates = new List<(uint Id, HealEstimate Healing)>();
        foreach (var id in found.Visible)
        {
            if (analyzer.Analyze(id, context, stats)?.Healing is { } healing)
            {
                estimates.Add((id, healing));
            }
        }

        // 共通の条件は型の情報(UnverifiedCondition)から決め、生成した文章は加工しない。
        var view = new HealSimulationView(HealTooltipFormatter.SharedConditions(estimates.Select(e => e.Healing)));
        var rows = estimates.Select(e => new Row(
            e.Id,
            actions.Name(e.Id, localizer.DataLanguage),
            actions.Icon(e.Id),
            formatter.SummaryItems(e.Healing, view),
            TooltipRow.ToPlain(formatter.Format(TooltipDisplayMode.Detailed, e.Healing, view)),
            formatter.DescribeUnsupported)).ToList();
        var hidden = found.Hidden
            .Select(u => (actions.Name(u.FromId, localizer.DataLanguage), actions.Name(u.ToId, localizer.DataLanguage), u.Level))
            .ToList();
        return cache = new(rows, estimates.Count > 0 ? formatter.SimulationNotes(view.Shared) : [], hidden, null);
    }

    // ---- プロファイルの比較(A: 選んでいるプロファイル、B: 比較対象) ----

    /// <summary>
    /// 比較対象 B。A と同じジョブ・同じ実効レベルでなければ比較しない(選択を外す)。A と同じプロファイルも選べる(ロールボーナスだけを変えて比べる)。
    /// B のロールボーナス・展開の状態・計算のキャッシュは A と別に持つ。
    /// </summary>
    private StatsProfile? CompareProfile(StatsProfile a)
    {
        if (compareId == null)
        {
            return null;
        }

        var b = repository.Profiles.FirstOrDefault(p => p.Id == compareId);
        if (b == null || ProfileComparison.Compatibility(a, b) != ComparisonCompatibility.Comparable)
        {
            compareId = null;
            return null;
        }

        return b;
    }

    private void DrawCompareSelector(StatsProfile a)
    {
        var current = CompareProfile(a);
        var label = Get("CompareWith");
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        var longest = repository.Profiles.Select(p => ImGui.CalcTextSize(Label(p)).X).DefaultIfEmpty(0).Max();
        ImGui.SetNextItemWidth(Math.Min(ImGui.GetContentRegionAvail().X, Math.Max(ImGui.GetFontSize() * 8, longest + ImGui.GetFrameHeight() + (ImGui.GetStyle().FramePadding.X * 2))));
        using (OpaquePopup())
        using (var combo = ImRaii.Combo("##compare", current is { } c ? CompareLabel(a, c) : Get("CompareNone")))
        {
            if (combo)
            {
                if (ImGui.Selectable(Get("CompareNone"), current == null))
                {
                    compareId = null;
                }

                foreach (var p in repository.Profiles)
                {
                    var compatibility = ProfileComparison.Compatibility(a, p);
                    using (ImRaii.Disabled(compatibility != ComparisonCompatibility.Comparable))
                    {
                        if (ImGui.Selectable($"{CompareLabel(a, p)}##cmp{p.Id}", p.Id == compareId))
                        {
                            compareId = p.Id;
                            ResetBonusB(p);
                        }
                    }

                    if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    {
                        ImGui.SetTooltip(compatibility == ComparisonCompatibility.Comparable ? Label(p) : $"{Label(p)}\n{Get($"CompareIncompatible.{compatibility}")}");
                    }
                }
            }
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(Get("CompareHelp"));
        }
    }

    private string CompareLabel(StatsProfile a, StatsProfile p) => p.Id == a.Id ? Fill("CompareSameProfile", Label(p)) : Label(p);

    private void ResetBonusB(StatsProfile b)
    {
        rolesB = [.. b.Bonus.Roles];
        bonusEnabledB = b.Bonus.Percent is > 0;
        selectionChangedB = false;
        compareCacheKey = null;
    }

    /// <summary>
    /// A・B の計算条件(ロールボーナスと主能力値)を左右に並べる。幅が足りなければ A の下に B を置く。
    /// どちらの条件かは各欄の見出し(基準 A・比較 B とプロファイル名)で示す。ロールボーナスの計算方法の説明は共通なので1回だけ置く。
    /// </summary>
    private (SimulatedAttributes A, SimulatedAttributes B) DrawBonusPair(StatsProfile a, StatsProfile b, string? mainKey)
    {
        SimulatedAttributes simulatedA, simulatedB;
        var sideBySide = ImGui.GetContentRegionAvail().X >= ImGui.GetFontSize() * 26;
        var table = sideBySide && ImGui.BeginTable("##compare-bonus", 2, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV);
        try
        {
            if (table)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
            }

            simulatedA = DrawBonusSide("bonus-a", Get("CompareBaseA"), a, ref bonusEnabled, roles, ref selectionChanged, () => ResetBonus(a), mainKey, null);
            if (table)
            {
                ImGui.TableNextColumn();
            }
            else
            {
                ImGui.Spacing();
            }

            var mainA = mainKey != null && simulatedA.Values.TryGetValue(mainKey, out var v) ? v : (int?)null;
            simulatedB = DrawBonusSide("bonus-b", Get("CompareTargetB"), b, ref bonusEnabledB, rolesB, ref selectionChangedB, () => ResetBonusB(b), mainKey, mainA);
        }
        finally
        {
            if (table)
            {
                ImGui.EndTable();
            }
        }

        if (ImGui.TreeNode($"{Get("BonusDetails")}###bonus-details"))
        {
            Help(Get("RoleNote"));
            ImGui.Spacing();
            Help(Get("BonusRuleDetails"));
            ImGui.TreePop();
        }

        return (simulatedA, simulatedB);
    }

    /// <summary>A か B の欄。見出し、ロールボーナスの操作、主能力値(B は A との差も)、その側の注意。</summary>
    private SimulatedAttributes DrawBonusSide(
        string id, string heading, StatsProfile profile, ref bool enabled, HashSet<PartyBonusRole> set, ref bool changed, System.Action reset, string? mainKey, int? mainA)
    {
        using var scope = ImRaii.PushId(id);
        var selection = new RoleSelection(enabled, set);
        var simulated = ProfileSimulation.Simulate(profile, changed ? selection : null);

        ImGui.TextColored(helpColor, heading);
        ImGui.SameLine();
        ImGui.TextWrapped(DisplayName(profile));
        HeaderWithValue(Get("RoleBonus"), $"+{selection.Percent}%", ImGuiColors.HealerGreen);

        var flow = new Flow();
        flow.Next(CheckboxWidth(Get("ApplyRoleBonus")));
        if (ImGui.Checkbox(Get("ApplyRoleBonus"), ref enabled))
        {
            changed = true;
        }

        var roleChanged = false;
        using (ImRaii.Disabled(!enabled))
        {
            RoleCheckboxes(id, set, () => roleChanged = true, flow);
        }

        if (roleChanged)
        {
            changed = true;
        }

        var resetLabel = Get("ResetToCaptured");
        flow.Next(ImGui.CalcTextSize(resetLabel).X + (ImGui.GetStyle().FramePadding.X * 2));
        using (ImRaii.Disabled(!changed))
        {
            if (ImGui.Button(resetLabel))
            {
                reset();
            }
        }

        // 主能力値: 計算に使う値(暫定なら印)、B は A との差。暫定値のときはキャプチャ時の値と基準を添える。
        if (mainKey != null)
        {
            var used = simulated.Values.TryGetValue(mainKey, out var u) ? u : (int?)null;
            var provisional = simulated.Status == SimulationBonusStatus.Provisional;
            var value = $"{AttributeName(mainKey)} {Number(used)}";
            if (provisional)
            {
                ImGui.TextColored(ImGuiColors.DalamudOrange, Fill("ProvisionalValue", value));
            }
            else
            {
                ImGui.TextUnformatted(value);
            }

            if (mainA != null && used - mainA is { } d)
            {
                ImGui.SameLine();
                ImGui.TextColored(d > 0 ? ImGuiColors.HealerGreen : d < 0 ? ImGuiColors.DalamudOrange : helpColor, Fill("CompareMainDifference", d == 0 ? "±0" : d.ToString("+#,0;-#,0", CultureInfo.CurrentCulture)));
            }

            if (provisional)
            {
                var captured = Fill("ColumnCaptured", Number(profile.Attribute(mainKey)));
                Help(simulated.BaseValues.TryGetValue(mainKey, out var bv) ? $"{captured}{Get("ListSeparator")}{Fill("BaseValue", Number(bv))}" : captured);
            }
        }

        DrawBonusNotes(profile, simulated, false);
        return simulated;
    }

    private void DrawComparison(StatsProfile a, SimulatedAttributes simulatedA, StatsProfile b, SimulatedAttributes simulatedB)
    {
        var result = ComputeComparison(a, simulatedA, b, simulatedB);

        // 装備以外の条件の違い。1つでもあれば、差を装備だけによるものと断定しない。記録がない条件は一致したと扱わない。
        if (a.Id == b.Id)
        {
            Help(Get("CompareConditionsSameProfile"));
        }
        else if (result.Summary.SameRecordedConditions)
        {
            Help(Get("CompareConditionsSame"));
        }
        else
        {
            Warning(
                Fill("CompareConditionsDiffer", string.Join(Get("ListSeparator"), result.Summary.Differences.Select(d => Get($"CompareDiff.{d}")))),
                ImGuiColors.DalamudOrange);
        }

        if (result.Summary.Unrecorded.Count > 0)
        {
            Help(Fill("CompareConditionsUnrecorded", string.Join(Get("ListSeparator"), result.Summary.Unrecorded.Select(u => Get($"CompareUnrecorded.{u}")))));
        }

        if (ImGui.TreeNode($"{Get("CompareAttributes")}###compare-attributes"))
        {
            DrawAttributeComparison(result.Summary);
            ImGui.TreePop();
        }

        Section();

        // 見出しと、すべて開く・閉じる。
        var open = Get("ExpandAll");
        var close = Get("CollapseAll");
        var style = ImGui.GetStyle();
        var buttons = ImGui.CalcTextSize(open).X + ImGui.CalcTextSize(close).X + (style.FramePadding.X * 4) + style.ItemSpacing.X;
        var start = ImGui.GetCursorPosX();
        var avail = ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(Get("CompareResults"));
        if (avail - ImGui.CalcTextSize(Get("CompareResults")).X > buttons + style.ItemSpacing.X)
        {
            ImGui.SameLine(start + avail - buttons);
        }

        using (ImRaii.Disabled(result.Rows.Count == 0))
        {
            if (ImGui.SmallButton($"{open}##cmp"))
            {
                compareExpanded.UnionWith(result.Rows.Select(r => r.Id));
            }

            ImGui.SameLine();
            if (ImGui.SmallButton($"{close}##cmp"))
            {
                compareExpanded.Clear();
            }
        }

        // 差の基準と、計算条件の注意(どちらの条件かを示す。A・B が同じ状態なら1行にまとめる)。
        Help(Get("CompareBasis"));
        string Sides(Func<SimulatedAttributes, bool> test) =>
            string.Join(Get("ListSeparator"), new[] { ("A", simulatedA), ("B", simulatedB) }.Where(x => test(x.Item2)).Select(x => x.Item1));
        if (Sides(s => s.Status == SimulationBonusStatus.Provisional) is { Length: > 0 } provisional)
        {
            Warning(Fill("CompareProvisional", provisional), ImGuiColors.DalamudOrange);
        }

        if (Sides(s => s.Status is SimulationBonusStatus.CapturedBonusUnknown or SimulationBonusStatus.ReverseFailed) is { Length: > 0 } notApplied)
        {
            Warning(Fill("CompareBonusNotApplied", notApplied), ImGuiColors.DalamudRed);
        }

        Help(Get("CompareLegend"));
        ImGui.Spacing();
        if (result.Error is { } error)
        {
            Warning(error, ImGuiColors.DalamudRed);
            return;
        }

        if (result.Rows.Count == 0)
        {
            Help(Get("NoActions"));
            return;
        }

        DrawComparisonRows(result.Rows);
    }

    private void DrawAttributeComparison(ProfileComparisonSummary summary)
    {
        using var table = ImRaii.Table("##compare-attributes-table", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.SizingStretchProp);
        if (!table)
        {
            return;
        }

        ImGui.TableNextRow();
        foreach (var header in new[] { Get("CompareAttribute"), "A", "B", Get("CompareDifference") })
        {
            ImGui.TableNextColumn();
            Help(header);
        }

        foreach (var d in summary.Attributes)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(AttributeName(d.Key));
            ImGui.TableNextColumn();
            AttributeValue(d.A, d.StatusA);
            ImGui.TableNextColumn();
            AttributeValue(d.B, d.StatusB);
            ImGui.TableNextColumn();
            if (d.Difference is { } v and not 0)
            {
                ImGui.TextColored(v > 0 ? ImGuiColors.HealerGreen : ImGuiColors.DalamudOrange, v.ToString("+#,0;-#,0", CultureInfo.CurrentCulture));
            }
            else if (d.NotEstimable)
            {
                // 推定できないことと、差がない(±0)ことを分ける。
                ImGui.TextColored(ImGuiColors.DalamudOrange, Get("CompareNotEstimable"));
            }
            else
            {
                Help(d.Difference == null ? "—" : "±0");
            }
        }
    }

    private void AttributeValue(int? value, AttributeValueStatus status)
    {
        if (status == AttributeValueStatus.NotEstimable)
        {
            ImGui.TextColored(ImGuiColors.DalamudOrange, Get("CompareNotEstimable"));
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(Get("MaximumHpNotSimulated"));
            }
        }
        else
        {
            ImGui.TextUnformatted(Number(value));
        }
    }

    /// <summary>
    /// 比較の一覧。通常表示と同じ形(開閉の三角、アイコン、名前、右揃えの数値の列)で、列は A・B・差・変化率。
    /// 値が1つのアクション(単一の直接回復など)は1行にまとめ、直接回復以外は種類を名前の後ろに書く。
    /// 複数の効果・発動条件があるアクションは、名前の行の下に値ごとの行を並べる(意味を混ぜない)。
    /// 行をクリックすると、詳細(A・B の範囲、推定できない理由、未検証の条件)を、名前の列に限らず利用できる横幅で開く。
    /// 狭いときは、値を名前の下に「A 値」「B 値」のように見出し付きで折り返して並べる(値は省かない)。
    /// </summary>
    private void DrawComparisonRows(IReadOnlyList<ComparisonRow> rows)
    {
        var style = ImGui.GetStyle();
        var line = ImGui.GetTextLineHeight();
        var pad = Math.Max(1f, style.ItemSpacing.Y * 0.25f);
        var gap = ImGui.GetFontSize() * 0.6f;
        var avail = ImGui.GetContentRegionAvail().X;
        var draw = ImGui.GetWindowDrawList();
        var help = ImGui.ColorConvertFloat4ToU32(helpColor);
        var text = ImGui.GetColorU32(ImGuiCol.Text);

        // 列の内容(色付き)。
        (string Text, uint Color) DiffCell(HealDelta d) => d.Difference is { } diff
            ? (ProfileComparison.FormatDifference(diff), Color(diff > 0 ? ImGuiColors.HealerGreen : diff < 0 ? ImGuiColors.DalamudOrange : helpColor))
            : ("—", help);
        (string Text, uint Color) RatioCell(HealDelta d) => d.Ratio is { } ratio
            ? (ProfileComparison.FormatRatio(ratio), Color(ratio > 0 ? ImGuiColors.HealerGreen : ratio < 0 ? ImGuiColors.DalamudOrange : helpColor))
            : (Get($"CompareStatusShort.{d.Status}"), d.Status == HealDeltaStatus.Computed ? help : Color(ImGuiColors.DalamudOrange));
        (string Text, uint Color)[] Cells(HealDelta d) => [(Amount(d.A), text), (Amount(d.B), text), DiffCell(d), RatioCell(d)];
        string[] headers = ["A", "B", Get("CompareDifference"), Get("CompareRatio")];

        // 単一の直接回復(条件なし)は種類を書かない。それ以外は種類と条件を書く(凡例で説明)。
        string? Label(ComparisonRow row, HealDelta d) =>
            row.Deltas.Count == 1 && d.Shape is { Kind: HealSummaryKind.Direct, Condition: null, Activation: null or ActionLens.Core.Sustained.SustainedActivation.OnUse }
                && d.Shape.Actor != ActionLens.Core.Sustained.EffectActor.FaerieOrSeraph
                ? null
                : DeltaLabel(d);

        var widths = new float[4];
        for (var c = 0; c < 4; c++)
        {
            widths[c] = ImGui.CalcTextSize(headers[c]).X;
        }

        foreach (var d in rows.SelectMany(r => r.Deltas))
        {
            var cells = Cells(d);
            for (var c = 0; c < 4; c++)
            {
                widths[c] = Math.Max(widths[c], ImGui.CalcTextSize(cells[c].Text).X);
            }
        }

        var arrow = line * 0.7f;
        var nameStart = arrow + style.ItemInnerSpacing.X + line + style.ItemInnerSpacing.X;
        var columns = widths.Sum() + (gap * 4);
        var nameWidth = avail - nameStart - columns;
        var stacked = nameWidth < ImGui.GetFontSize() * 6;

        // 右端の位置(各列は右揃え)。
        var rights = new float[4];
        var x = avail;
        for (var c = 3; c >= 0; c--)
        {
            rights[c] = x;
            x -= widths[c] + gap;
        }

        // 列の見出し。
        var origin = ImGui.GetCursorScreenPos();
        if (!stacked)
        {
            draw.AddText(origin + new Vector2(nameStart, 0), help, Get("ColumnAction"));
            for (var c = 0; c < 4; c++)
            {
                draw.AddText(origin + new Vector2(rights[c] - ImGui.CalcTextSize(headers[c]).X, 0), help, headers[c]);
            }

            ImGui.Dummy(new Vector2(avail, line));
        }

        // 狭いときの値: 「A 値」などを、名前の位置から折り返して並べる。行数を先に求める。
        List<List<(string Head, string Value, uint Color)>> Flowed(HealDelta d)
        {
            var lines = new List<List<(string, string, uint)>> { new() };
            var cells = Cells(d);
            var used = 0f;
            var room = avail - nameStart;
            for (var c = 0; c < 4; c++)
            {
                var w = ImGui.CalcTextSize(headers[c]).X + (style.ItemInnerSpacing.X * 2) + ImGui.CalcTextSize(cells[c].Text).X;
                if (lines[^1].Count > 0 && used + gap + w > room)
                {
                    lines.Add([]);
                    used = 0;
                }

                used += (lines[^1].Count > 0 ? gap : 0) + w;
                lines[^1].Add((headers[c], cells[c].Text, cells[c].Color));
            }

            return lines;
        }

        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, 0));
        var index = 0;
        foreach (var row in rows)
        {
            // 行の配置: (種類のラベル, 値の行に置くか, 値)。
            var single = row.Deltas.Count == 1;
            var singleLabel = single ? Label(row, row.Deltas[0]) : null;
            var nameText = singleLabel == null ? row.Name : $"{row.Name}  {singleLabel}";
            var nameFits = ImGui.CalcTextSize(nameText).X <= nameWidth;
            var oneLine = !stacked && single && nameFits;
            var indent = ImGui.GetFontSize();

            // 値の行の数を数える。
            var plan = new List<(string? Label, HealDelta Delta, int LabelLines, int ValueLines)>();
            foreach (var d in row.Deltas)
            {
                var label = single ? null : Label(row, d);
                if (stacked)
                {
                    plan.Add((label, d, label == null ? 0 : 1, Flowed(d).Count));
                }
                else if (oneLine)
                {
                    plan.Add((null, d, 0, 0));
                }
                else
                {
                    // 名前の行の下の値の行。ラベルが値の列にかかるなら、ラベルを別の行にする。
                    var fits = label == null || ImGui.CalcTextSize(label).X <= nameWidth - indent;
                    plan.Add((label, d, fits ? 0 : 1, 1));
                }
            }

            var lines = 1 + plan.Sum(p => p.LabelLines + p.ValueLines);
            var height = (lines * line) + (pad * 2);
            var isOpen = compareExpanded.Contains(row.Id);
            var top = ImGui.GetCursorScreenPos();
            if (index++ % 2 == 1)
            {
                draw.AddRectFilled(top, top + new Vector2(avail, height), ImGui.GetColorU32(ImGuiCol.TableRowBgAlt));
            }

            if (ImGui.Selectable($"##cmprow{row.Id}", isOpen, ImGuiSelectableFlags.None, new Vector2(avail, height)))
            {
                if (!compareExpanded.Remove(row.Id))
                {
                    compareExpanded.Add(row.Id);
                }
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"{nameText}\n{Get(isOpen ? "RowClose" : "RowOpen")}");
            }

            // 開閉の印(三角。通常表示と同じ)。
            var y = top.Y + pad;
            DrawArrow(draw, new Vector2(top.X + (arrow * 0.5f), y + (line * 0.5f)), arrow, isOpen, help);

            var iconMin = new Vector2(top.X + arrow + style.ItemInnerSpacing.X, y);
            if (row.Icon != 0)
            {
                draw.AddImage(textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty().Handle, iconMin, iconMin + new Vector2(line, line));
            }

            // 名前(1行にまとめる行では、名前の列の幅で切る。それ以外は行の幅いっぱい。全体はホバーで確かめられる)。
            var nameMin = new Vector2(top.X + nameStart, y);
            var nameMax = oneLine ? nameMin.X + Math.Max(0, nameWidth) : top.X + avail;
            draw.PushClipRect(nameMin, new Vector2(nameMax, y + line), true);
            draw.AddText(nameMin, text, row.Name);
            if (singleLabel != null)
            {
                draw.AddText(nameMin + new Vector2(ImGui.CalcTextSize(row.Name + "  ").X, 0), help, singleLabel);
            }

            draw.PopClipRect();

            void Columns(HealDelta d, float rowY)
            {
                var cells = Cells(d);
                for (var c = 0; c < 4; c++)
                {
                    draw.AddText(new Vector2(top.X + rights[c] - ImGui.CalcTextSize(cells[c].Text).X, rowY), cells[c].Color, cells[c].Text);
                }
            }

            if (oneLine)
            {
                Columns(row.Deltas[0], y);
            }
            else
            {
                var k = 1;
                foreach (var (label, d, labelLines, valueLines) in plan)
                {
                    var labelX = top.X + nameStart + (single ? 0 : indent);
                    if (label != null)
                    {
                        var labelRight = stacked || labelLines > 0 ? top.X + avail : top.X + nameStart + Math.Max(0, nameWidth);
                        draw.PushClipRect(new Vector2(labelX, y + (k * line)), new Vector2(labelRight, y + ((k + 1) * line)), true);
                        draw.AddText(new Vector2(labelX, y + (k * line)), help, label);
                        draw.PopClipRect();
                        k += labelLines;
                    }

                    if (stacked)
                    {
                        foreach (var flowed in Flowed(d))
                        {
                            var cx = top.X + nameStart + (single ? 0 : indent);
                            foreach (var (head, value, color) in flowed)
                            {
                                draw.AddText(new Vector2(cx, y + (k * line)), help, head);
                                cx += ImGui.CalcTextSize(head).X + (style.ItemInnerSpacing.X * 2);
                                draw.AddText(new Vector2(cx, y + (k * line)), color, value);
                                cx += ImGui.CalcTextSize(value).X + gap;
                            }

                            k++;
                        }
                    }
                    else
                    {
                        Columns(d, y + (k * line));
                        k += valueLines;
                    }
                }
            }

            // 詳細は、三角の右から行の幅いっぱいに折り返す(名前の列に限らない)。
            if (isOpen)
            {
                using var restore = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, style.ItemSpacing);
                using var detailIndent = ImRaii.PushIndent(arrow + style.ItemInnerSpacing.X, false);
                foreach (var detail in row.Details)
                {
                    ImGui.TextWrapped(detail);
                }

                ImGui.Spacing();
            }
        }
    }

    /// <summary>
    /// ドロップダウンの背景を不透明にし、枠を付ける(半透明のウィンドウの上で、下の文字が透けて読みにくかった。2026-12-22 のユーザーの確認)。
    /// 色はテーマのポップアップの背景を、ウィンドウの背景に重ねた色。
    /// </summary>
    private static IDisposable OpaquePopup()
    {
        var colors = ImGui.GetStyle().Colors;
        var window = colors[(int)ImGuiCol.WindowBg] with { W = 1 };
        var popup = colors[(int)ImGuiCol.PopupBg];
        var opaque = ReadableColors.Over(popup, window) with { W = 1 };
        var border = colors[(int)ImGuiCol.Border] with { W = Math.Max(colors[(int)ImGuiCol.Border].W, 0.6f) };
        return new PopupStyle(ImRaii.PushColor(ImGuiCol.PopupBg, opaque).Push(ImGuiCol.Border, border), ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 1f));
    }

    private sealed class PopupStyle(IDisposable colors, IDisposable style) : IDisposable
    {
        public void Dispose()
        {
            style.Dispose();
            colors.Dispose();
        }
    }

    private static uint Color(Vector4 color) => ImGui.ColorConvertFloat4ToU32(color);

    /// <summary>開閉の印(通常表示の一覧と同じ形)。</summary>
    private static void DrawArrow(ImDrawListPtr draw, Vector2 mid, float arrow, bool open, uint color)
    {
        var r = arrow * 0.35f;
        if (open)
        {
            draw.AddTriangleFilled(mid + new Vector2(-r, -r * 0.6f), mid + new Vector2(r, -r * 0.6f), mid + new Vector2(0, r * 0.8f), color);
        }
        else
        {
            draw.AddTriangleFilled(mid + new Vector2(-r * 0.6f, -r), mid + new Vector2(r * 0.8f, 0), mid + new Vector2(-r * 0.6f, r), color);
        }
    }

    private string Amount(HealValue? v) =>
        v?.Normal is { } range ? ProfileComparison.FormatAmount(range.Mid) + (v.Unverified.Count > 0 ? Get("UnverifiedMark") : string.Empty)
        : v == null ? Get("CompareNoValue") : Get("CompareNotComputableShort");

    /// <summary>値の種類と発動条件の短い名前(「直接回復(状態)」など)。</summary>
    private string DeltaLabel(HealDelta d)
    {
        var v = d.Shape;
        var notes = new List<string>();
        if (v.Condition is { } condition)
        {
            notes.Add(localizer.Get($"Perf.ConditionKind.{condition}"));
        }

        if (v.Activation is { } activation and not ActionLens.Core.Sustained.SustainedActivation.OnUse)
        {
            notes.Add(localizer.Get($"Sustained.Activation.{activation}"));
        }

        if (v.Actor == ActionLens.Core.Sustained.EffectActor.FaerieOrSeraph)
        {
            notes.Add(localizer.Get($"Sustained.Actor.{ActionLens.Core.Sustained.EffectActor.Faerie}"));
        }

        if (v.HpOwner is MaximumHpOwner.Target or MaximumHpOwner.Unspecified)
        {
            notes.Add(localizer.Get("Hp.OnSelf"));
        }

        var kind = Get($"CompareKind.{v.Kind}");
        return notes.Count == 0 ? kind : Fill("CompareKindWithNotes", kind, string.Join(Get("ListSeparator"), notes));
    }

    /// <summary>プロファイルの能力値で、各アクションの推定を求める。ジョブが対象外なら null。</summary>
    private List<(uint Id, HealEstimate Healing)>? Estimates(StatsProfile profile, SimulatedAttributes simulated, out SimulationActions found)
    {
        var c = profile.Conditions;
        found = actions.Find(c.ClassJobId, c.Level);
        if (reader.Derive(c.ClassJobId, c.Level, c.TribeId) is not { } derivation)
        {
            return null;
        }

        var stats = ProfileSimulation.ToHealStats(profile, simulated, derivation);
        if (MayHaveMissedMinimumItemLevel(profile))
        {
            stats = stats with { WeaponSyncUncertain = true };
        }

        var context = ComparisonContext.ForLevel(c.ClassJobId, c.Level);
        var list = new List<(uint, HealEstimate)>();
        foreach (var id in found.Visible)
        {
            if (analyzer.Analyze(id, context, stats)?.Healing is { } healing)
            {
                list.Add((id, healing));
            }
        }

        return list;
    }

    private ComparisonResult ComputeComparison(StatsProfile a, SimulatedAttributes simulatedA, StatsProfile b, SimulatedAttributes simulatedB)
    {
        string Key(StatsProfile p, SimulatedAttributes s) => string.Join(',', p.Id, s.AppliedPercent, s.RequestedPercent, s.Status);
        var key = string.Join('|', Key(a, simulatedA), Key(b, simulatedB), localizer.DataLanguage, localizer.Get("Sim.Title"));
        if (key == compareCacheKey && compareCache != null)
        {
            return compareCache;
        }

        compareCacheKey = key;
        var main = reader.Derive(a.Conditions.ClassJobId, a.Conditions.Level, a.Conditions.TribeId) is { } d ? MainKey(d.Kind) : null;
        var summary = ProfileComparison.Compare(a, simulatedA, b, simulatedB, ShownAttributes.Select(x => x.Key));
        var ea = Estimates(a, simulatedA, out var found);
        var eb = Estimates(b, simulatedB, out _);
        if (ea == null || eb == null)
        {
            return compareCache = new(summary, main, [], Get("JobUnsupported"));
        }

        var missingA = reader.Derive(a.Conditions.ClassJobId, a.Conditions.Level, a.Conditions.TribeId) is { } da ? MissingText(a, da) : null;
        var missingB = reader.Derive(b.Conditions.ClassJobId, b.Conditions.Level, b.Conditions.TribeId) is { } db ? MissingText(b, db) : null;
        if (missingA != null || missingB != null)
        {
            return compareCache = new(summary, main, [], string.Join("\n", new[] { missingA is null ? null : $"A: {missingA}", missingB is null ? null : $"B: {missingB}" }.OfType<string>()));
        }

        var formatter = new HealTooltipFormatter(localizer);
        var byId = eb.ToDictionary(x => x.Id, x => x.Healing);
        var ids = ea.Select(x => x.Id).Concat(eb.Select(x => x.Id).Where(id => ea.All(x => x.Id != id))).ToList();
        var rows = new List<ComparisonRow>();
        foreach (var id in ids)
        {
            var ha = ea.FirstOrDefault(x => x.Id == id).Healing;
            var hb = byId.GetValueOrDefault(id);
            var deltas = ProfileComparison.Compare(ha, hb);
            if (deltas.Count == 0)
            {
                continue;
            }

            var details = new List<string>();
            foreach (var x in deltas)
            {
                details.Add(Fill("CompareDetailLine", DeltaLabel(x), Range(x.A, formatter), Range(x.B, formatter)));
                if (x.Status != HealDeltaStatus.Computed)
                {
                    details.Add(Get($"CompareStatus.{x.Status}"));
                }

                foreach (var (side, v) in new[] { ("A", x.A), ("B", x.B) })
                {
                    if (v?.Unsupported is { } reason)
                    {
                        details.Add(Fill("CompareSide", side, formatter.DescribeUnsupported(reason)));
                    }

                    if (v is { Unverified.Count: > 0 })
                    {
                        details.Add(Fill("CompareSide", side, Fill("CompareUnverified", string.Join(Get("ListSeparator"), v.Unverified.Select(u => localizer.Get($"Hp.Condition.{u}"))))));
                    }
                }
            }

            rows.Add(new(id, actions.Name(id, localizer.DataLanguage), actions.Icon(id), deltas, details));
        }

        return compareCache = new(summary, main, rows, null);
    }

    private string Range(HealValue? v, HealTooltipFormatter formatter) =>
        v?.Normal is { } range ? formatter.Describe(range) : v == null ? Get("CompareNoValue") : Get("CompareNotComputableShort");

    // ---- 部品 ----

    private void RoleCheckboxes(string id, HashSet<PartyBonusRole> set, System.Action? changed = null, Flow? flow = null)
    {
        flow ??= new Flow();
        foreach (var role in AllRoles)
        {
            var label = Get($"Role.{role}");
            flow.Next(CheckboxWidth(label));
            var on = set.Contains(role);
            if (ImGui.Checkbox($"{label}##{id}{role}", ref on))
            {
                if (on)
                {
                    set.Add(role);
                }
                else
                {
                    set.Remove(role);
                }

                cacheKey = null;
                changed?.Invoke();
            }
        }
    }

    private static float CheckboxWidth(string label) =>
        ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(label).X;

    /// <summary>項目を横に並べ、次の項目が入らなければ折り返す。幅は文字と ImGui の余白から求める(UI 倍率と言語に追従)。</summary>
    private sealed class Flow
    {
        private float right;
        private bool first = true;

        public void Next(float width)
        {
            if (first)
            {
                right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
                first = false;
                return;
            }

            var spacing = ImGui.GetStyle().ItemSpacing.X;
            if (ImGui.GetItemRectMax().X + spacing + width <= right)
            {
                ImGui.SameLine();
            }
        }
    }

    private void HeaderWithValue(string title, string value, Vector4 color)
    {
        var start = ImGui.GetCursorPosX();
        var avail = ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(title);
        ImGui.SameLine(start + Math.Max(ImGui.CalcTextSize(title).X + ImGui.GetStyle().ItemSpacing.X, avail - ImGui.CalcTextSize(value).X));
        ImGui.TextColored(color, value);
    }

    private static void Section()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
    }

    private void Help(string text)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, helpColor))
        {
            ImGui.TextWrapped(text);
        }
    }

    private static void Warning(string text, Vector4 color)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, color))
        {
            ImGui.TextWrapped(text);
        }
    }

    /// <summary>結果の見出しの下に出す、計算に実際に使った条件。</summary>
    private string AppliedText(SimulatedAttributes s) => s.Status switch
    {
        SimulationBonusStatus.Provisional => Fill("AppliedProvisional", s.AppliedPercent),
        SimulationBonusStatus.CapturedBonusUnknown or SimulationBonusStatus.ReverseFailed => Fill("AppliedOriginalNotRequested", s.RequestedPercent),
        _ => s.CapturedPercent is { } p ? Fill("AppliedOriginal", p) : Get("AppliedOriginalUnknown"),
    };

    private string BonusShort(CapturedRoleBonus bonus) =>
        bonus.Percent is { } p ? Fill("BonusShortValue", p, Get($"Certainty.{bonus.Certainty}")) : Get("Certainty.Unknown");

    internal string BonusText(CapturedRoleBonus bonus)
    {
        var certainty = Get($"Certainty.{bonus.Certainty}");
        var basis = Get($"Basis.{bonus.Basis}");
        if (bonus.Percent is not { } percent)
        {
            return Fill("CapturedBonusUnknown", certainty, basis);
        }

        var names = bonus.Roles.Count == 0 ? Get("NoRoles") : string.Join(Get("ListSeparator"), bonus.Roles.Select(r => Get($"Role.{r}")));
        return Fill("CapturedBonusValue", percent, certainty, basis, names);
    }

    /// <summary>能力値の名前(BaseParam シート)。最大HP・最大MP は「最大」を付ける。</summary>
    internal string AttributeName(string key)
    {
        var row = ShownAttributes.FirstOrDefault(a => a.Key == key).BaseParam;
        var name = row == 0 ? null : dataManager.GetExcelSheet<BaseParam>(localizer.DataLanguage).GetRowOrDefault(row)?.Name.ExtractText();
        if (string.IsNullOrEmpty(name))
        {
            return key;
        }

        return key is AttributeKeys.MaximumHp or AttributeKeys.MaximumMp ? Fill("MaximumOf", name) : name;
    }

    private static List<uint> OtherStatuses(CaptureConditions c) => [.. c.StatusIds.Where(id => id is not (48 or 49))];

    private static string Number(int? value) => value?.ToString("N0", CultureInfo.CurrentCulture) ?? "—";

    private string Label(StatsProfile p) => Fill("ProfileLabel", DisplayName(p), JobAbbreviation(p.Conditions.ClassJobId), p.Conditions.Level);

    /// <summary>
    /// 表示の名前: 保存した名前に、取り込んだものの補助の表示(「(取り込み)」、同じ名前があれば「(取り込み 2)」)を添える。保存した名前は変えない。
    /// </summary>
    internal string DisplayName(StatsProfile p) => ImportMarker(p) is { } marker ? $"{p.Name} {marker}" : p.Name;

    /// <summary>取り込んだプロファイルの補助の表示(「(取り込み)」「(取り込み 2)」)。取り込みでなければ null。</summary>
    internal string? ImportMarker(StatsProfile p)
    {
        // 一覧が変わったときだけ求め直す(変更のたびに一覧は新しく作られる)。
        if (!ReferenceEquals(markerSource, repository.Profiles))
        {
            markers = ProfileLabels.Markers(repository.Profiles);
            markerSource = repository.Profiles;
        }

        return markers.TryGetValue(p.Id, out var marker) ? Text(marker) : null;
    }

    private IReadOnlyList<StatsProfile>? markerSource;
    private IReadOnlyDictionary<string, TextPart> markers = new Dictionary<string, TextPart>();

    private string JobName(int id) => dataManager.GetExcelSheet<ClassJob>(localizer.DataLanguage).GetRowOrDefault((uint)id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);

    private string JobAbbreviation(int id) => dataManager.GetExcelSheet<ClassJob>(localizer.DataLanguage).GetRowOrDefault((uint)id)?.Abbreviation.ExtractText() ?? string.Empty;

    /// <summary>キャプチャ元のコンテンツのシンクの列(下限アイテムレベルの確かめに使う)。</summary>
    private DutySync? Duty(uint id) =>
        id != 0 && dataManager.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(id) is { } c
            ? new DutySync(c.RowId, c.ContentType.RowId, c.ContentMemberType.RowId, c.ClassJobLevelSync, c.ItemLevelSync, c.ItemLevelRequired, c.AllowUndersized, c.AllowMinimumIL, c.PvP)
            : null;

    private bool MayHaveMissedMinimumItemLevel(StatsProfile profile) =>
        ProfileNaming.MayHaveMissedMinimumItemLevel(profile, Duty(profile.Conditions.ContentFinderConditionId));

    /// <summary>入場の設定(名前は Addon シートから引く)。記録がなければ「記録なし」。</summary>
    private string DutyEntryText(DutyEntrySettings? entry)
    {
        if (entry == null)
        {
            return Get("DutyEntryNone");
        }

        bool[] values = [entry.UnrestrictedParty, entry.LevelSync, entry.MinimumItemLevel, entry.SilenceEcho];
        return string.Join(
            Get("ListSeparator"),
            SyncEntry.AddonRows.Select((row, i) => $"{dataManager.GetExcelSheet<Addon>(localizer.DataLanguage).GetRowOrDefault(row)?.Text.ExtractText()}: {(values[i] ? "ON" : "OFF")}"));
    }

    private string ContentName(uint id) => dataManager.GetExcelSheet<ContentFinderCondition>(localizer.DataLanguage).GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } n ? n : id.ToString(CultureInfo.InvariantCulture);

    private string StatusName(uint id) => dataManager.GetExcelSheet<Status>(localizer.DataLanguage).GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } n ? n : $"#{id}";

    private string GameVersion()
    {
        try
        {
            return dataManager.GameData.Repositories.TryGetValue("ffxiv", out var r) ? r.Version : string.Empty;
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string MainKey(MainStatKind kind) => kind switch
    {
        MainStatKind.Strength => AttributeKeys.Strength,
        MainStatKind.Dexterity => AttributeKeys.Dexterity,
        MainStatKind.Intelligence => AttributeKeys.Intelligence,
        _ => AttributeKeys.Mind,
    };

    private string Get(string key) => localizer.Get($"Sim.{key}");

    private string Fill(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>Core が決めた文言。文字列の引数は、それ自体が文言のキー(<see cref="CaptureSyncDisplay.WeaponSync"/>)。</summary>
    private string Text(TextPart part) =>
        part.Args.Length == 0 ? Get(part.Key) : Fill(part.Key, [.. part.Args.Select(a => a is string key ? Get(key) : a)]);

    private sealed record Row(
        uint Id, string Name, uint Icon, IReadOnlyList<HealSummaryItem> Items, IReadOnlyList<string> Detailed, Func<HpUnsupportedReason, string> Unsupported);

    /// <summary>推定に必要なのに欠けた能力値の説明。欠けていなければ null。</summary>
    private string? MissingText(StatsProfile profile, ProfileDerivation derivation) =>
        ProfileSimulation.MissingAttributes(profile, derivation.Kind) is { Count: > 0 } keys
            ? Fill("MissingAttributes", string.Join(Get("ListSeparator"), keys.Select(AttributeName)))
            : null;

    private sealed record Result(
        IReadOnlyList<Row> Rows, IReadOnlyList<string> SharedNotes, IReadOnlyList<(string From, string To, int Level)> Hidden, string? Error);

    private sealed record ComparisonRow(uint Id, string Name, uint Icon, IReadOnlyList<HealDelta> Deltas, IReadOnlyList<string> Details);

    private sealed record ComparisonResult(ProfileComparisonSummary Summary, string? MainStat, IReadOnlyList<ComparisonRow> Rows, string? Error);
}
