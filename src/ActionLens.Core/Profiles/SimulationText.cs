// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Profiles;

/// <summary>シミュレーションの画面が使う翻訳キー。翻訳リソースの網羅性テストに使う。</summary>
public static class SimulationText
{

    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. new[]
        {
            "Title", "Notice", "CannotSave", "SaveFailed", "Select", "Capture", "CaptureHelp", "CaptureFailed", "Captured", "DefaultName",
            "NameLevel", "NameItemLevel", "NameSeparator", "NameNumber", "Field.Name", "Field.CapSource", "Field.DutyEntry", "DutyEntryNone", "CapSource.NotRecorded", "MinimumItemLevelNotChecked", "MinimumItemLevelUnknown", "Cancel", "NoProfiles", "NoSelection", "JobLevel",
            "NoSync", "OutsideContent", "FoodYes", "FoodNo", "StatusesWarning", "WeaponValue", "SourceValue", "Yes", "No",
            "EditCapturedBonus", "EditCapturedBonusHelp", "ApplyCapturedBonus", "MarkCapturedBonusUnknown", "RoleBonus", "ApplyRoleBonus",
            "ResetToCaptured", "RoleNote", "StatusProvisional", "StatusUnknown", "StatusReverseFailed", "StatusUnknownUntouched", "NotApplied", "AppliedProvisional", "AppliedOriginalNotRequested", "AppliedOriginal", "AppliedOriginalUnknown", 
            "Manage", "SummaryLevel", "SummaryLevelSync", "SummaryLevelSyncCap", "SummaryItemLevelCap", "SummaryNoSync", "SummaryFood",
            "SummaryNoFood", "SummaryBonus", "SummarySeparator", "SummaryStatuses", "ConditionDetails", "CapturedAttributes", "ColumnCaptured", "ColumnUsed",
            "ColumnDifference", "ProvisionalValue", "BaseValue", "BonusDetails", "BonusRuleDetails", "Results", "ExpandAll", "CollapseAll", "ColumnAction", "ColumnHeal", "ColumnBarrier", "UnverifiedMark", "RowOpen", "RowClose", "RowLegend", "Kind.SustainedPerTick", "Kind.SustainedTotal", "Kind.DirectAndSustainedTotal", "Kind.PlacementAndSustainedTotal", "BonusShortValue",
            "MaximumHpNotSimulated", "UnlockNote", "NoActions", "JobUnsupported", "CapturedBonusUnknown",
            "CapturedBonusValue", "NoRoles", "ProfileLabel", "ListSeparator",
            "Field.Job", "Field.Sync", "Field.Content", "Field.Food", "Field.Statuses", "Field.Weapon", "Field.CapturedBonus", "Field.Source",
            "MaximumOf", "SharedProvisional", "HiddenUpgrades", "HiddenUpgradesHelp", "HiddenUpgradeRow",
        },
        .. Enum.GetNames<PartyBonusRole>().Select(r => $"Role.{r}"),
        .. Enum.GetNames<BonusCertainty>().Select(c => $"Certainty.{c}"),
        .. Enum.GetNames<BonusBasis>().Select(b => $"Basis.{b}"),
        .. Enum.GetNames<ActionLens.Core.Healing.ItemLevelCapSource>().Select(s => $"CapSource.{s}"),
        .. CaptureSyncDisplay.Keys,
        .. CompareKeys,
        "Field.Origin", "OriginImported", "OriginCaptured", "MissingAttributes",
        .. ProfileLabels.Keys,
    ];

    /// <summary>プロファイルの比較の文言のキー(「Sim.」を除く)。</summary>
    public static IReadOnlyList<string> CompareKeys =>
    [
        "CompareWith", "CompareNone", "CompareHelp", "CompareConditionsSame", "CompareConditionsDiffer", "CompareAttributes",
        "CompareResults", "CompareBasis", "CompareProvisional", "CompareBonusNotApplied", "CompareLegend", "CompareMainDifference",
        "CompareBaseA", "CompareTargetB", "CompareAttribute", "CompareDifference", "CompareRatio", "CompareNoValue", "CompareNotComputableShort",
        "CompareKindWithNotes", "CompareDetailLine", "CompareSide", "CompareUnverified",
        "CompareSameProfile", "CompareConditionsSameProfile", "CompareConditionsUnrecorded", "CompareNotEstimable",
        .. Enum.GetNames<ProfileConditionUnrecorded>().Select(n => $"CompareUnrecorded.{n}"),
        .. Enum.GetNames<ComparisonCompatibility>().Select(n => $"CompareIncompatible.{n}"),
        .. Enum.GetNames<ProfileConditionDifference>().Select(n => $"CompareDiff.{n}"),
        .. Enum.GetNames<HealDeltaStatus>().Select(n => $"CompareStatusShort.{n}"),
        .. Enum.GetNames<HealDeltaStatus>().Select(n => $"CompareStatus.{n}"),
        .. Enum.GetNames<ActionLens.Core.Tooltip.HealSummaryKind>().Select(n => $"CompareKind.{n}"),
    ];

    /// <summary>リソースのキー(「Sim.」付き)。</summary>
    public static IReadOnlyList<string> ResourceKeys =>
        [.. RequiredKeys.Select(k => $"Sim.{k}"), .. SyncRequiredKeys.Select(k => $"Sync.{k}"), .. StatsProfileShare.RequiredKeys.Select(k => $"Share.{k}"), .. ManageRequiredKeys.Select(k => $"Manage.{k}"), "Config.OpenSimulation", "Config.OpenSimulationShort", "Config.Command.Sim"];

    /// <summary>同梱の記録の入場の人数(party)の値。表示の文言は「Sync.Party.{値}」。</summary>
    public static IReadOnlyList<string> SyncParties { get; } = ["solo"];

    /// <summary>同梱の記録の注記(note)の値。表示の文言は「Sync.Note.{値}」。</summary>
    public static IReadOnlyList<string> SyncNotes { get; } = ["VariantNotComparedWithTarget", "MinimumItemLevelNotComparedWithTarget"];

    /// <summary>シンク条件の再現ガイドの文言のキー(「Sync.」を除く)。</summary>
    /// <summary>プロファイルの管理の画面の文言のキー(「Manage.」を除く)。</summary>
    public static IReadOnlyList<string> ManageRequiredKeys { get; } =
    [
        "Title", "CannotSave", "NoProfiles", "Filter", "SelectShown", "SelectNone", "Selected", "SelectedHidden",
        "ColumnItemLevelCap", "ColumnContent", "ColumnOrigin", "NameChangedFrom", "NameError.Empty", "NameError.TooLong", "NameError.InvalidCharacter",
        "BulkTitle", "BulkFind", "BulkReplace", "BulkPrefix", "BulkSuffix", "BulkNoSelection", "BulkNoChange", "BulkPreview", "BulkApply", "BulkApplied",
        "Before", "After", "SaveNames", "InvalidNames", "DiscardEdits", "DeleteSelected", "RenameConfirm", "Save", "Renamed", "SaveFailed",
        "DeleteConfirm", "HiddenByFilter", "SelectedAsA", "SelectedAsB", "DeleteYes", "Deleted",
    ];

    public static IReadOnlyList<string> SyncRequiredKeys { get; } =
    [
        "Title", "Open", "OpenHelp", "Intro", "SelectTarget", "SelectTargetShort", "TargetLabel", "UnnamedContent", "Kind", "Level", "ItemLevelSync",
        "ItemLevelSyncMissingShort", "Missing", "Unknown", "NoContent", "ProfileSource", "Candidates", "NoCandidates", "Match", "CandidateSync",
        "CandidateSyncValue", "Entry", "Solo", "SoloCandidate", "SoloNo", "SyncRecord", "SyncNotObserved", "SyncObservedValue", "OutdatedShort",
        "HealingInputs", "MaxHpAndDefense", "ByAnalogy", "VariantWarning", "ObservationOutdated",
        "NoteSyncVsStats", "NoteSettings", "NoteEcho", "NoteSource", "NoteNoAutomation", "Status.SyncObserved", "Status.DataOnly",
        "EntrySettings", "EntryRecorded", "EntryDefault", "On", "Off", "NotRecordedShort", "AfterEntry", "AfterEntryValue",
        .. Enum.GetNames<SyncTargetKind>().Select(n => $"Kind.{n}"),
        .. Enum.GetNames<SyncMissing>().Select(n => $"Missing.{n}"),
        .. Enum.GetNames<CaptureSyncMatch>().Select(n => $"Compare.{n}"),
        .. Enum.GetNames<SyncMatchKind>().Select(n => $"Match.{n}"),
        .. Enum.GetNames<SyncMatchKind>().Select(n => $"Entry.{n}"),
        .. Enum.GetNames<SyncRecordStatus>().Select(n => $"Status.{n}"),
        .. Enum.GetNames<SyncReproduction>().Select(n => $"Repro.{n}"),
        .. SyncParties.Select(p => $"Party.{p}"),
        .. SyncNotes.Select(n => $"Note.{n}"),
    ];
}
