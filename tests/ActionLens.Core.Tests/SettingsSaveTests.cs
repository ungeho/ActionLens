// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;
using ActionLens.Core.Localization;
using ActionLens.Core.Settings;
using ActionLens.Core.Timing;
using ActionLens.Core.Tooltip;
using Newtonsoft.Json;

namespace ActionLens.Core.Tests;

/// <summary>
/// 設定画面での変更が保存され、再読み込みで戻ること。v0.2.0 までのチェックボックスは、値を入れる前に保存していた。
/// 設定クラスは実物、保存は Dalamud と同じ Json.NET。Dalamud の保存処理と ImGui の操作はゲーム内でしか確かめられない。
/// </summary>
public sealed class SettingsSaveTests
{
    private static readonly JsonSerializerSettings DalamudJson = new() { TypeNameHandling = TypeNameHandling.Objects, Formatting = Formatting.Indented };

    /// <summary>プラグインと同じ組み立て。保存は、呼ばれた時点の設定を書き出す。</summary>
    private sealed class Plugin
    {
        private readonly Configuration configuration;

        public Plugin(string? saved = null)
        {
            configuration = saved == null ? new Configuration() : JsonConvert.DeserializeObject<Configuration>(saved, DalamudJson)!;
            configuration.Migrate();
            Editor = new SettingsEditor(configuration.ToSnapshot, configuration.Apply, () =>
            {
                Saved.Add(JsonConvert.SerializeObject(configuration, DalamudJson));
                Refreshed.Add(configuration.ToSnapshot());
            });
        }

        public SettingsEditor Editor { get; }

        public List<string> Saved { get; } = [];

        /// <summary>再描画を求められた時点の設定。</summary>
        public List<SettingsSnapshot> Refreshed { get; } = [];

        public SettingsSnapshot Reload() => new Plugin(Saved[^1]).Editor.Current;
    }

    public static TheoryData<string> Keys() => [.. SettingField.All.Select(f => f.Key)];

    private static object Another(object value) => value switch
    {
        bool b => !b,
        TooltipDisplayMode => TooltipDisplayMode.Developer,
        DisplayLanguage => DisplayLanguage.English,
        DelayDisplayScope => DelayDisplayScope.Hidden,
        _ => throw new NotSupportedException(value.GetType().Name),
    };

    /// <summary>変えるたびに、変えた後の値を1回だけ保存・再描画し、再読み込みで戻る。元に戻す変更も同じ。</summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public void EachChange_IsSavedAfterTheNewValueIsSet_AndSurvivesAReload(string key)
    {
        var field = SettingField.All.Single(f => f.Key == key);
        var plugin = new Plugin();
        var initial = field.Get(SettingsSnapshot.Default);
        var changed = Another(initial);
        Assert.NotEqual(initial, changed);

        var count = 0;
        foreach (var value in new[] { changed, initial })
        {
            plugin.Editor.Set(field, value);
            count++;
            var expected = field.Set(SettingsSnapshot.Default, value);
            Assert.Equal(expected, plugin.Editor.Current);
            Assert.Equal(count, plugin.Saved.Count);
            Assert.Equal(expected, plugin.Refreshed[^1]);
            Assert.Equal(expected, plugin.Reload());
        }
    }

    /// <summary>続けて変えても、最後の変更まで残る(1つ前までしか保存されない不具合の再発を防ぐ)。</summary>
    [Fact]
    public void ConsecutiveChanges_AreAllSaved()
    {
        var plugin = new Plugin();
        var expected = SettingsSnapshot.Default;
        foreach (var field in SettingField.All)
        {
            var value = Another(field.Get(expected));
            expected = field.Set(expected, value);
            plugin.Editor.Set(field, value);
            Assert.Equal(expected, plugin.Reload());
        }

        Assert.Equal(SettingField.All.Count, SettingsSnapshot.Default.Differences(plugin.Reload()).Count);
    }

    /// <summary>読み込み・初期化のまとめての適用も、適用した後の値を1回だけ保存する。</summary>
    [Fact]
    public void ApplyingASnapshot_IsSavedOnce_AndSurvivesAReload()
    {
        var target = SettingField.All.Aggregate(SettingsSnapshot.Default, (s, f) => f.Set(s, Another(f.Get(s))));
        var plugin = new Plugin();
        plugin.Editor.Apply(target);
        Assert.Single(plugin.Saved);
        Assert.Equal(target, plugin.Reload());

        plugin.Editor.Apply(SettingsSnapshot.Default);
        Assert.Equal(2, plugin.Saved.Count);
        Assert.Equal(SettingsSnapshot.Default, plugin.Reload());
    }

    /// <summary>設定画面のチェックボックスは、真偽値の設定と過不足なく対応する(ラベルから設定を引くので、キーの誤りをここで見つける)。</summary>
    [Fact]
    public void ConfigWindow_HasOneCheckboxForEveryBooleanSetting()
    {
        var labels = Regex.Matches(ConfigWindowSource(), "[^.]Checkbox\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value).Order();
        var fields = SettingField.All.Where(f => f.ValueType == typeof(bool)).ToList();
        Assert.Equal(fields.Select(f => f.LabelKey).Order(), labels);
        Assert.All(fields, f => Assert.Same(f, SettingField.ByLabel(f.LabelKey)));
    }

    /// <summary>設定画面は、設定の本体を直接扱わない(代入と保存の順序を画面側で誤らないようにする)。</summary>
    [Fact]
    public void ConfigWindow_ChangesSettingsOnlyThroughTheEditor() =>
        Assert.DoesNotMatch(@"\bConfiguration\b|\bconfiguration\b", ConfigWindowSource());

    private static string ConfigWindowSource()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "ActionLens", "Windows", "ConfigWindow.cs");
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }
        }

        throw new FileNotFoundException("ConfigWindow.cs");
    }
}
