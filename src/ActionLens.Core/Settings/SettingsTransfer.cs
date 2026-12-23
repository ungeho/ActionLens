// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;

namespace ActionLens.Core.Settings;

/// <summary>読み込めなかった理由。どの場合も、今の設定は変えない。</summary>
public enum SettingsImportError
{
    /// <summary>クリップボードが空。</summary>
    Empty,

    /// <summary>大きすぎる(設定の書き出しとしてありえない大きさ)。</summary>
    TooLarge,

    /// <summary>JSON として読めない。</summary>
    NotJson,

    /// <summary>ActionLens の設定の書き出しではない(識別子がない、または違う)。</summary>
    WrongPlugin,

    /// <summary>形式バージョンがない、または整数でない。</summary>
    MissingFormat,

    /// <summary>このバージョンでは読めない形式バージョン(より新しい版の書き出しなど)。</summary>
    UnsupportedFormat,

    /// <summary>設定の部分(settings)がない、またはオブジェクトでない。</summary>
    MissingSettings,

    /// <summary>知らない設定の名前。</summary>
    UnknownSetting,

    /// <summary>同じ設定が2回ある。</summary>
    DuplicateSetting,

    /// <summary>値の型か値そのものが不正。</summary>
    InvalidValue,
}

/// <summary>読み込みの結果。成功すれば <see cref="Settings"/> に、読み込んだ値を今の設定に重ねたものが入る。</summary>
/// <param name="Setting">失敗の原因になった設定の名前。特定できなければ null。</param>
public sealed record SettingsImportResult(SettingsSnapshot? Settings, SettingsImportError? Error, string? Setting = null)
{
    public bool Succeeded => Settings != null;
}

/// <summary>
/// 設定の書き出しと読み込み(クリップボード用の JSON)。読み込みは検証だけで、適用はしない(適用は確認の後にプラグインが行う)。
/// </summary>
/// <remarks>
/// <para>形式: <c>{"plugin":"ActionLens","format":1,"settings":{"showTooltipInfo":true,"displayMode":"Normal",...}}</c>。列挙型は名前で書く。</para>
/// <para>
/// 互換性: 形式バージョン 1 以下を読む。書き出しにない設定は今の値のまま(以前の版の書き出しも読める)。
/// 知らない設定の名前、型や値の不正、新しい形式バージョンは、全体を拒否する(一部だけを適用しない)。
/// </para>
/// </remarks>
public static class SettingsTransfer
{
    /// <summary>プラグインの識別子。</summary>
    public const string PluginId = "ActionLens";

    /// <summary>今の形式バージョン。設定の名前や値の意味を変えるときに上げる。</summary>
    public const int FormatVersion = 1;

    /// <summary>読み込む文字数の上限。</summary>
    public const int MaximumLength = 64 * 1024;

    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true };

    /// <summary>設定の管理の画面が使う翻訳キー。翻訳リソースの網羅性テストに使う。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. SettingField.All.Select(f => f.LabelKey),
        .. Enum.GetNames<SettingsImportError>().Select(e => $"Config.Manage.Error.{e}"),
        .. new[]
        {
            "Clipboard", "ClipboardShort", "ClipboardDetails", "Copy", "Import", "Copied", "ImportFailed", "ImportFailedAt", "Reset", "ResetShort", "ResetAll", "ResetTab",
            "ImportTitle", "ResetAllTitle", "ResetTabTitle", "ConfirmChanges", "Change", "ConfirmNote", "Apply", "Cancel", "Applied", "NoChanges", "On", "Off",
        }.Select(k => $"Config.Manage.{k}"),
        "Config.Tab.Manage",
    ];

    public static string Export(SettingsSnapshot settings)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("plugin", PluginId);
            writer.WriteNumber("format", FormatVersion);
            writer.WriteStartObject("settings");
            foreach (var field in SettingField.All)
            {
                var value = field.Get(settings);
                if (value is bool b)
                {
                    writer.WriteBoolean(field.Key, b);
                }
                else
                {
                    writer.WriteString(field.Key, value.ToString());
                }
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>文字列を検証し、今の設定に重ねた結果を返す。<paramref name="current"/> は変えない。</summary>
    public static SettingsImportResult Import(string? text, SettingsSnapshot current)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Fail(SettingsImportError.Empty);
        }

        if (text.Length > MaximumLength)
        {
            return Fail(SettingsImportError.TooLarge);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 8 });
        }
        catch (JsonException)
        {
            return Fail(SettingsImportError.NotJson);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("plugin", out var plugin)
                || plugin.ValueKind != JsonValueKind.String || plugin.GetString() != PluginId)
            {
                return Fail(SettingsImportError.WrongPlugin);
            }

            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out var version))
            {
                return Fail(SettingsImportError.MissingFormat);
            }

            if (version < 1 || version > FormatVersion)
            {
                return Fail(SettingsImportError.UnsupportedFormat);
            }

            if (!root.TryGetProperty("settings", out var values) || values.ValueKind != JsonValueKind.Object)
            {
                return Fail(SettingsImportError.MissingSettings);
            }

            var result = current;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in values.EnumerateObject())
            {
                if (SettingField.All.FirstOrDefault(f => f.Key == property.Name) is not { } field)
                {
                    return Fail(SettingsImportError.UnknownSetting, property.Name);
                }

                if (!seen.Add(property.Name))
                {
                    return Fail(SettingsImportError.DuplicateSetting, property.Name);
                }

                if (Parse(field, property.Value) is not { } value)
                {
                    return Fail(SettingsImportError.InvalidValue, property.Name);
                }

                result = field.Set(result, value);
            }

            return new(result, null);
        }
    }

    /// <summary>値を読む。型が違う、定義されていない名前、数値で書いた列挙型は null。</summary>
    private static object? Parse(SettingField field, JsonElement value)
    {
        if (field.ValueType == typeof(bool))
        {
            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            };
        }

        return value.ValueKind == JsonValueKind.String && value.GetString() is { } name
            && Enum.GetNames(field.ValueType).Contains(name, StringComparer.Ordinal)
            ? Enum.Parse(field.ValueType, name)
            : null;
    }

    private static SettingsImportResult Fail(SettingsImportError error, string? setting = null) => new(null, error, setting);
}
