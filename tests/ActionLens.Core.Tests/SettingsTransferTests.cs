// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using ActionLens.Core.Localization;
using ActionLens.Core.Settings;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;
using Newtonsoft.Json;

namespace ActionLens.Core.Tests;

/// <summary>設定のコピー・読み込み・初期化。</summary>
public class SettingsTransferTests
{
    private static readonly SettingsSnapshot Changed = SettingsSnapshot.Default with
    {
        ShowTooltipInfo = false, DisplayMode = TooltipDisplayMode.Detailed, Language = DisplayLanguage.English, ShowAreaFigure = false,
        ApplicationDelayDisplay = DelayDisplayScope.Hidden, ShowCountdownAim = false, ShowSpeedAdjusted = false, AlignTooltipRows = false, ShowInfoEvidence = false, ShowInfoGlossary = false,
    };

    private static string Wrap(string settings, string plugin = "\"ActionLens\"", string format = "1") =>
        $"{{\"plugin\":{plugin},\"format\":{format},\"settings\":{settings}}}";

    // ---- 書き出し ----

    [Fact]
    public void Export_HasThePluginIdAndFormatVersion()
    {
        using var json = JsonDocument.Parse(SettingsTransfer.Export(Changed));
        Assert.Equal("ActionLens", json.RootElement.GetProperty("plugin").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("format").GetInt32());
        Assert.Equal("Detailed", json.RootElement.GetProperty("settings").GetProperty("displayMode").GetString());
        Assert.False(json.RootElement.GetProperty("settings").GetProperty("showTooltipInfo").GetBoolean());
        Assert.Equal(SettingField.All.Count, json.RootElement.GetProperty("settings").EnumerateObject().Count());
    }

    [Fact]
    public void ExportThenImport_RestoresEverySetting()
    {
        var result = SettingsTransfer.Import(SettingsTransfer.Export(Changed), SettingsSnapshot.Default);
        Assert.True(result.Succeeded);
        Assert.Equal(Changed, result.Settings);
        Assert.Empty(Changed.Differences(result.Settings!));
    }

    /// <summary>計測データ、ログ、個人情報の項目はない(表示の設定だけ)。</summary>
    [Fact]
    public void Export_HoldsOnlyDisplaySettings()
    {
        using var json = JsonDocument.Parse(SettingsTransfer.Export(Changed));
        Assert.Equal(["plugin", "format", "settings"], json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(SettingField.All.Select(f => f.Key), json.RootElement.GetProperty("settings").EnumerateObject().Select(p => p.Name));
        Assert.All(json.RootElement.GetProperty("settings").EnumerateObject(), p => Assert.True(p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False or JsonValueKind.String));
    }

    // ---- 読み込みの検証 ----

    public static TheoryData<string?, SettingsImportError, string?> Invalid() => new()
    {
        { null, SettingsImportError.Empty, null },
        { "   ", SettingsImportError.Empty, null },
        { new string('x', SettingsTransfer.MaximumLength + 1), SettingsImportError.TooLarge, null },
        { "{\"plugin\":", SettingsImportError.NotJson, null },
        { "not json", SettingsImportError.NotJson, null },
        { "[1,2]", SettingsImportError.WrongPlugin, null },
        { Wrap("{}", plugin: "\"OtherPlugin\""), SettingsImportError.WrongPlugin, null },
        { "{\"format\":1,\"settings\":{}}", SettingsImportError.WrongPlugin, null },
        { "{\"plugin\":\"ActionLens\",\"settings\":{}}", SettingsImportError.MissingFormat, null },
        { Wrap("{}", format: "\"1\""), SettingsImportError.MissingFormat, null },
        { Wrap("{}", format: "1.5"), SettingsImportError.MissingFormat, null },
        { Wrap("{}", format: "2"), SettingsImportError.UnsupportedFormat, null },
        { Wrap("{}", format: "0"), SettingsImportError.UnsupportedFormat, null },
        { "{\"plugin\":\"ActionLens\",\"format\":1}", SettingsImportError.MissingSettings, null },
        { Wrap("[]"), SettingsImportError.MissingSettings, null },
        { Wrap("{\"showSomething\":true}"), SettingsImportError.UnknownSetting, "showSomething" },
        { Wrap("{\"ShowTooltipInfo\":true}"), SettingsImportError.UnknownSetting, "ShowTooltipInfo" },
        { Wrap("{\"showTooltipInfo\":true,\"showTooltipInfo\":false}"), SettingsImportError.DuplicateSetting, "showTooltipInfo" },
        { Wrap("{\"showTooltipInfo\":\"true\"}"), SettingsImportError.InvalidValue, "showTooltipInfo" },
        { Wrap("{\"showTooltipInfo\":1}"), SettingsImportError.InvalidValue, "showTooltipInfo" },
        { Wrap("{\"displayMode\":1}"), SettingsImportError.InvalidValue, "displayMode" },
        { Wrap("{\"displayMode\":\"detailed\"}"), SettingsImportError.InvalidValue, "displayMode" },
        { Wrap("{\"displayMode\":\"Verbose\"}"), SettingsImportError.InvalidValue, "displayMode" },
        { Wrap("{\"language\":null}"), SettingsImportError.InvalidValue, "language" },
        // 正しい値の後に不正な値があっても、一部だけを適用しない。
        { Wrap("{\"showTooltipInfo\":false,\"applicationDelayDisplay\":\"Sometimes\"}"), SettingsImportError.InvalidValue, "applicationDelayDisplay" },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Import_RejectsInvalidData_AndChangesNothing(string? text, SettingsImportError error, string? setting)
    {
        var current = Changed;
        var result = SettingsTransfer.Import(text, current);
        Assert.False(result.Succeeded);
        Assert.Null(result.Settings);
        Assert.Equal(error, result.Error);
        Assert.Equal(setting, result.Setting);
        Assert.Equal(Changed, current);
    }

    /// <summary>書き出しにない設定は今の値のまま(以前の版の書き出しも読める)。</summary>
    [Fact]
    public void Import_KeepsCurrentValues_ForMissingSettings()
    {
        var result = SettingsTransfer.Import(Wrap("{\"displayMode\":\"Developer\"}"), Changed);
        Assert.Equal(Changed with { DisplayMode = TooltipDisplayMode.Developer }, result.Settings);
        Assert.Equal(["displayMode"], Changed.Differences(result.Settings!).Select(f => f.Key));
    }

    [Fact]
    public void Import_AcceptsAnEmptySettingsSection_WithNoChanges()
    {
        var result = SettingsTransfer.Import(Wrap("{}"), Changed);
        Assert.Equal(Changed, result.Settings);
        Assert.Empty(Changed.Differences(result.Settings!));
    }

    // ---- 初期化 ----

    [Fact]
    public void Default_IsTheConventionalDisplay()
    {
        var d = SettingsSnapshot.Default;
        Assert.True(d is { ShowTooltipInfo: true, DisplayMode: TooltipDisplayMode.Normal, Language: DisplayLanguage.Auto, ShowAreaFigure: true, ShowHpEstimate: true, ShowSpeedAdjusted: true });
        Assert.True(d is { ApplicationDelayDisplay: DelayDisplayScope.Important, ShowCountdownAim: true, ShowMovementTiming: true, AlignTooltipRows: true });
        Assert.True(d is { ShowInfoEvidence: true, ShowInfoConditions: true, ShowInfoSupplements: true, ShowInfoGlossary: true });
    }

    [Theory]
    [InlineData(SettingsSection.General)]
    [InlineData(SettingsSection.Content)]
    [InlineData(SettingsSection.Detailed)]
    public void Reset_ChangesOnlyItsSection(SettingsSection section)
    {
        var reset = Changed.Reset(section);
        var changed = Changed.Differences(reset);
        Assert.NotEmpty(changed);
        Assert.All(changed, f => Assert.Equal(section, f.Section));
        Assert.All(SettingField.All.Where(f => f.Section == section), f => Assert.Equal(f.Get(SettingsSnapshot.Default), f.Get(reset)));
        Assert.All(SettingField.All.Where(f => f.Section != section), f => Assert.Equal(f.Get(Changed), f.Get(reset)));
    }

    [Fact]
    public void ResetEverySection_IsTheDefault() =>
        Assert.Equal(SettingsSnapshot.Default, Enum.GetValues<SettingsSection>().Aggregate(Changed, (s, section) => s.Reset(section)));

    // ---- 設定の一覧 ----

    /// <summary>すべての設定に、名前・場所・ラベルがある。名前は重ならない。</summary>
    [Fact]
    public void Fields_CoverEverySetting()
    {
        var properties = typeof(SettingsSnapshot).GetProperties().Where(p => p.CanWrite).Select(p => p.Name).Order();
        Assert.Equal(properties, SettingField.All.Select(f => char.ToUpperInvariant(f.Key[0]) + f.Key[1..]).Order());
        Assert.Equal(SettingField.All.Count, SettingField.All.Select(f => f.Key).Distinct().Count());
        Assert.All(SettingField.All, f => Assert.Equal(f.ValueType, f.Get(SettingsSnapshot.Default).GetType()));
    }

    // ---- 保存と再読み込み(Dalamud と同じ Json.NET) ----

    private sealed class SavedConfiguration
    {
        public int Version { get; set; } = 3;

        public DisplayLanguage Language { get; set; } = SettingsSnapshot.Default.Language;

        public TooltipDisplayMode DisplayMode { get; set; } = SettingsSnapshot.Default.DisplayMode;
    }

    private static readonly JsonSerializerSettings DalamudJson = new() { TypeNameHandling = TypeNameHandling.Objects, Formatting = Formatting.Indented };

    /// <summary>
    /// 表示言語の列挙型を Core に移しても、保存する値(数値)は変わらない。列挙型には型名が付かないので、以前の設定もそのまま読める。
    /// </summary>
    [Fact]
    public void Language_IsSavedAsANumber_AndOldFilesStillLoad()
    {
        var json = JsonConvert.SerializeObject(new SavedConfiguration { Language = DisplayLanguage.English }, DalamudJson);
        Assert.Contains("\"Language\": 2", json, StringComparison.Ordinal);
        Assert.DoesNotContain("DisplayLanguage", json, StringComparison.Ordinal);

        var old = JsonConvert.DeserializeObject<SavedConfiguration>("{\"Version\":3,\"Language\":1,\"DisplayMode\":1}", DalamudJson)!;
        Assert.Equal(DisplayLanguage.Japanese, old.Language);
        Assert.Equal(TooltipDisplayMode.Detailed, old.DisplayMode);
    }

    [Fact]
    public void Language_KeepsItsValues() =>
        Assert.Equal((0, 1, 2), ((int)DisplayLanguage.Auto, (int)DisplayLanguage.Japanese, (int)DisplayLanguage.English));
}
