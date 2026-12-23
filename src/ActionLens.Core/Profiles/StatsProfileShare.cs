// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ActionLens.Core.Healing;

namespace ActionLens.Core.Profiles;

/// <summary>共有の JSON を読めなかった理由。どの場合も、何も取り込まない。</summary>
public enum ShareImportError
{
    /// <summary>クリップボードが空。</summary>
    Empty,

    /// <summary>大きすぎる(<see cref="StatsProfileShare.MaximumLength"/>)。</summary>
    TooLarge,

    /// <summary>JSON として読めない(入れ子が深すぎる場合を含む)。</summary>
    NotJson,

    /// <summary>能力値プロファイルの共有ではない(形式の識別子がない、または違う)。</summary>
    WrongFormat,

    /// <summary>schemaVersion がない、または整数でない。</summary>
    MissingSchemaVersion,

    /// <summary>この版では読めない schemaVersion(より新しい版の書き出しなど)。</summary>
    UnsupportedSchemaVersion,

    /// <summary>profiles がない、または配列でない。</summary>
    MissingProfiles,

    /// <summary>プロファイルが1件もない。</summary>
    NoProfiles,

    /// <summary>プロファイルが多すぎる(<see cref="StatsProfileShare.MaximumProfiles"/>)。</summary>
    TooManyProfiles,

    /// <summary>この版が知らない項目(未知の拡張は取り込まない)。</summary>
    UnknownProperty,

    /// <summary>同じ項目が2回ある。</summary>
    DuplicateProperty,

    /// <summary>必須の項目がない。</summary>
    MissingProperty,

    /// <summary>型が違う(数値の代わりに文字列など)。</summary>
    InvalidType,

    /// <summary>値が範囲外、定義にない列挙値、不正な文字など。</summary>
    InvalidValue,

    /// <summary>不正な Unicode(対になっていないサロゲート)。項目名と値の両方を調べる。</summary>
    InvalidUnicode,
}

/// <summary>読み込みの結果。成功すれば <see cref="Profiles"/> に共有の内容(ID は空、出どころはなし)が入る。</summary>
/// <param name="Path">失敗の原因の場所(「profiles[2].conditions.level」など)。特定できなければ null。</param>
public sealed record ShareImportResult(IReadOnlyList<StatsProfile>? Profiles, ShareImportError? Error, string? Path = null)
{
    public bool Succeeded => Profiles != null;
}

/// <summary>書き出す前に確かめる内容。自由入力の名前とキャプチャの日時は共有される。</summary>
/// <param name="Shared">共有するプロファイル(書き出す順)。</param>
/// <param name="ExcludedFields">共有しない項目(この版が知らない能力値のキーと、保存ファイルにだけある知らない項目)。プロファイル名と項目名。</param>
/// <param name="Rejected">共有の形式の制限に合わず、書き出さないプロファイルと理由。</param>
public sealed record ShareExportPreview(
    IReadOnlyList<StatsProfile> Shared,
    IReadOnlyList<(string Profile, string Field)> ExcludedFields,
    IReadOnlyList<(string Profile, ShareImportError Error, string? Path)> Rejected);

/// <summary>取り込みの候補1件。</summary>
/// <param name="Index">共有の中の順(0 から)。</param>
/// <param name="Incoming">共有の内容(ID は空)。</param>
/// <param name="SameContentAs">同じ内容(名前以外)の既存のプロファイルの ID。</param>
/// <param name="SameContentInShare">同じ内容が、この共有の前の候補にもあるときの、その候補の順。</param>
/// <param name="NameTaken">同じ名前の既存のプロファイルがある(内容の重複とは別。名前は変えず、表示の取り込みの番号で見分ける)。</param>
/// <param name="GameVersionDiffers">キャプチャしたゲームの版が、今のゲームの版と違う。</param>
public sealed record ImportCandidate(
    int Index, StatsProfile Incoming, IReadOnlyList<string> SameContentAs, int? SameContentInShare, bool NameTaken, bool GameVersionDiffers)
{
    /// <summary>内容の重複の候補(既存か、この共有の前の候補と同じ)。初期状態では取り込まない。</summary>
    public bool IsDuplicate => SameContentAs.Count > 0 || SameContentInShare != null;
}

/// <summary>
/// 能力値プロファイルの共有(クリップボード用の JSON)。保存ファイル(<see cref="StatsProfileStore"/>)とは別の、共有のための形式。
/// </summary>
/// <remarks>
/// <para>形式: <c>{"format":"ActionLens.StatsProfiles","schemaVersion":1,"profiles":[{"name":…,"attributes":{…},"weapon":{…},"conditions":{…},"bonus":{…}}]}</c>。</para>
/// <para>
/// 共有するのは、名前・能力値の原本・武器・キャプチャの条件・ロールボーナスとその根拠だけ。ローカルの ID、出どころ、派生値、シミュレーションの値、
/// プラグインの設定、キャラクターの識別情報は書かない。この版が知らない能力値のキーと、保存ファイルにだけある知らない項目は書かない(書き出す前に示す)。
/// </para>
/// <para>
/// 読み込みは厳密: 知らない項目、重複した項目、型の違い、範囲外の値、定義にない列挙値は、全体を拒否する(一部だけを取り込まない)。
/// 列挙値は名前(camelCase)だけを受け付ける。
/// </para>
/// </remarks>
public static class StatsProfileShare
{
    public const string FormatId = "ActionLens.StatsProfiles";

    public const int SchemaVersion = 1;

    /// <summary>1回の共有のプロファイルの上限。全件の書き出しで、手で管理できる数を十分に超える値。</summary>
    public const int MaximumProfiles = 500;

    /// <summary>
    /// 読み込む文字数の上限(2 MiB)。1件は書き出しで約 1.5 KB(名前と状態が多くても 4 KB 未満)。上限の件数でも収まり、巨大な入力を早く拒否する。
    /// </summary>
    public const int MaximumLength = 2 * 1024 * 1024;

    /// <summary>入れ子の深さの上限。形式の最も深い所(profiles → 1件 → conditions → dutyEntry の値)は 4。</summary>
    public const int MaximumDepth = 8;

    /// <summary>名前の文字数の上限。初期名(ジョブ・レベル・IL・コンテンツの正式名)は 80 文字未満。名前の変更の欄は 64 バイト。</summary>
    public const int MaximumNameLength = 128;

    /// <summary>
    /// 能力値の上限。実測の最大は最大HP の 745,940(制限解除のコンテンツで4倍。設計書 13.6)。10 倍以上の余裕を持ち、
    /// ロールボーナスの掛け直し(値 × 1.05)や回復量の計算で int を超えない(9,999,999 × 105 / 100 &lt; 2^31)。
    /// </summary>
    public const int MaximumAttribute = 9_999_999;

    /// <summary>武器の基本性能・IL の上限(実際は 200 未満と 1000 未満)。</summary>
    public const int MaximumWeaponValue = 9_999;

    /// <summary>レベルと装備レベルの上限(今の上限は 100)。</summary>
    public const int MaximumLevel = 200;

    /// <summary>状態の数の上限(ゲームの状態の一覧は 60 枠未満)。</summary>
    public const int MaximumStatuses = 100;

    /// <summary>版の文字列の文字数の上限(ゲームの版は「2026.11.25.0000.0000」の20文字)。</summary>
    public const int MaximumVersionLength = 64;

    private static readonly JavaScriptEncoder Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

    private static readonly DateTimeOffset EarliestCapture = new(2010, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset LatestCapture = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>共有の画面が使う翻訳キー(「Share.」を除く)。</summary>
    public static IReadOnlyList<string> RequiredKeys { get; } =
    [
        .. Enum.GetNames<ShareImportError>().Select(e => $"Error.{e}"),
        "Title", "Open", "OpenHelp", "Filter", "SelectAll", "SelectNone", "SelectShown", "Shown", "NoProfiles",
        "ExportSharedNote", "ExportExcluded", "ExportRejected", "ExportTooLarge", "CopyFailed", "CopySelected", "CopiedCount", "StateExcluded", "StateRejected",
        "Paste", "PasteHelp", "ImportFailed", "ImportFailedAt", "ImportList", "ImportNote", "DuplicateOfExisting", "DuplicateInShare",
        "NameTaken", "VersionDiffers", "ShortDuplicate", "ShortDuplicateInShare", "ShortNameTaken", "ShortVersionDiffers",
        "ImportSelected", "Imported", "ImportSaveFailed", "CannotSave", "Cancel", "Details",
        "Field.Name", "Field.Job", "Field.ItemLevelCap", "Field.Content", "Field.MainStat", "Field.Weapon", "Field.Conditions", "Field.Captured",
        "Field.GameVersion", "Field.Bonus", "Field.State", "ImportedNote", "ColumnName", "ColumnJob", "ColumnCaptured", "ColumnState", "ColumnCheck", "StateNew",
    ];

    // ---- 書き出し ----

    /// <summary>書き出す前の確かめ。形式の制限に合わないものは書き出さず、理由を返す。</summary>
    public static ShareExportPreview Preview(IEnumerable<StatsProfile> profiles)
    {
        var shared = new List<StatsProfile>();
        var excluded = new List<(string, string)>();
        var rejected = new List<(string, ShareImportError, string?)>();
        foreach (var p in profiles)
        {
            foreach (var key in p.Attributes.Keys.Where(k => !AttributeKeys.All.Contains(k)).Order(StringComparer.Ordinal))
            {
                excluded.Add((p.Name, $"attributes.{key}"));
            }

            foreach (var key in (p.Extra?.Keys ?? Enumerable.Empty<string>()).Order(StringComparer.Ordinal))
            {
                excluded.Add((p.Name, key));
            }

            // 書き出す内容を、取り込みと同じ検査に通す(受け取った側で拒否されるものは書き出さない)。
            // ローカルの保存ファイルの名前に不正なサロゲートがあると、書き出し(UTF-8 への変換)が例外になるので先に除く。
            if (!IsValidUnicode(p.Name))
            {
                rejected.Add((p.Name, ShareImportError.InvalidUnicode, "profile.name"));
                continue;
            }

            var check = Import(Export([p], validate: false));
            if (!check.Succeeded)
            {
                rejected.Add((p.Name, check.Error!.Value, check.Path?.Replace("profiles[0]", "profile", StringComparison.Ordinal)));
                continue;
            }

            shared.Add(p);
        }

        if (shared.Count > MaximumProfiles)
        {
            foreach (var p in shared.Skip(MaximumProfiles))
            {
                rejected.Add((p.Name, ShareImportError.TooManyProfiles, null));
            }

            shared = [.. shared.Take(MaximumProfiles)];
        }

        // 1件ずつ検査に合格しても、まとめた JSON が文字数の上限を超えることがある(長い名前、エスケープ、多数の状態)。
        // 完成した JSON を同じ取り込みの検査に通し、上限に収まらなければ、一覧の順で収まる件数までにして、残りは理由付きで示す(黙って省かない)。
        if (shared.Count > 0 && !Import(Export(shared, validate: false)).Succeeded)
        {
            var fits = LargestFittingCount(shared);
            foreach (var p in shared.Skip(fits))
            {
                rejected.Add((p.Name, ShareImportError.TooLarge, null));
            }

            shared = [.. shared.Take(fits)];
            if (shared.Count > 0 && Import(Export(shared, validate: false)) is { Succeeded: false } whole)
            {
                // 想定外(1件ずつは合格したのにまとめると拒否される): コピーできるとは扱わない。
                rejected.AddRange(shared.Select(p => (p.Name, whole.Error!.Value, whole.Path)));
                shared = [];
            }
        }

        return new(shared, excluded, rejected);
    }

    /// <summary>まとめた JSON が文字数の上限に収まる、先頭からの最大の件数(二分探索)。</summary>
    private static int LargestFittingCount(IReadOnlyList<StatsProfile> profiles)
    {
        var (low, high) = (0, profiles.Count);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Export(profiles.Take(middle), validate: false).Length <= MaximumLength)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>共有の JSON。<see cref="Preview"/> で確かめたプロファイルを渡す。</summary>
    public static string Export(IEnumerable<StatsProfile> profiles) => Export(profiles, validate: true);

    private static string Export(IEnumerable<StatsProfile> profiles, bool validate)
    {
        var list = validate ? Preview(profiles).Shared : [.. profiles];
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = Encoder }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", FormatId);
            writer.WriteNumber("schemaVersion", SchemaVersion);
            writer.WriteStartArray("profiles");
            foreach (var p in list)
            {
                WriteProfile(writer, p, includeName: true);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteProfile(Utf8JsonWriter writer, StatsProfile p, bool includeName)
    {
        writer.WriteStartObject();
        if (includeName)
        {
            writer.WriteString("name", p.Name);
        }

        writer.WriteStartObject("attributes");
        foreach (var key in AttributeKeys.All)
        {
            if (p.Attributes.TryGetValue(key, out var value))
            {
                writer.WriteNumber(key, value);
            }
        }

        writer.WriteEndObject();

        var w = p.Weapon;
        writer.WriteStartObject("weapon");
        writer.WriteNumber("physicalDamage", w.PhysicalDamage);
        writer.WriteBoolean("physicalSynced", w.PhysicalSynced);
        writer.WriteNumber("magicDamage", w.MagicDamage);
        writer.WriteBoolean("magicSynced", w.MagicSynced);
        writer.WriteBoolean("syncUncertain", w.SyncUncertain);
        writer.WriteNumber("itemLevel", w.ItemLevel);
        writer.WriteNumber("equipLevel", w.EquipLevel);
        writer.WriteBoolean("highQuality", w.HighQuality);
        writer.WriteEndObject();

        var c = p.Conditions;
        writer.WriteStartObject("conditions");
        writer.WriteNumber("classJobId", c.ClassJobId);
        writer.WriteNumber("level", c.Level);
        writer.WriteNumber("tribeId", c.TribeId);
        writer.WriteBoolean("levelSynced", c.LevelSynced);
        WriteNullable(writer, "itemLevelCap", c.ItemLevelCap);
        writer.WriteString("itemLevelCapSource", c.ItemLevelCapSource is { } source ? Name(source) : null);
        if (c.ItemLevelCapUncertain is { } uncertain)
        {
            writer.WriteBoolean("itemLevelCapUncertain", uncertain);
        }
        else
        {
            writer.WriteNull("itemLevelCapUncertain");
        }

        writer.WriteNumber("contentFinderConditionId", c.ContentFinderConditionId);
        if (c.DutyEntry is { } entry)
        {
            writer.WriteStartObject("dutyEntry");
            writer.WriteBoolean("unrestrictedParty", entry.UnrestrictedParty);
            writer.WriteBoolean("levelSync", entry.LevelSync);
            writer.WriteBoolean("minimumItemLevel", entry.MinimumItemLevel);
            writer.WriteBoolean("silenceEcho", entry.SilenceEcho);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("dutyEntry");
        }

        writer.WriteStartArray("statusIds");
        foreach (var id in c.StatusIds)
        {
            writer.WriteNumberValue(id);
        }

        writer.WriteEndArray();
        writer.WriteBoolean("hasFoodOrMedicine", c.HasFoodOrMedicine);
        writer.WriteNumber("partyListSize", c.PartyListSize);
        writer.WriteString("gameVersion", c.GameVersion);
        writer.WriteString("pluginVersion", c.PluginVersion);
        writer.WriteString("capturedAtUtc", c.CapturedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        writer.WriteEndObject();

        writer.WriteStartObject("bonus");
        writer.WriteStartArray("roles");
        foreach (var role in p.Bonus.Roles)
        {
            writer.WriteStringValue(Name(role));
        }

        writer.WriteEndArray();
        writer.WriteString("certainty", Name(p.Bonus.Certainty));
        writer.WriteString("basis", Name(p.Bonus.Basis));
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteNullable(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } v)
        {
            writer.WriteNumber(name, v);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static string Name<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>
    /// 名前・ID・出どころを除いた内容のキー。同じキーなら同じキャプチャの内容(内容の重複)。状態の順は問わない。
    /// </summary>
    public static string ContentKey(StatsProfile p)
    {
        var normalized = p with
        {
            Conditions = p.Conditions with { StatusIds = [.. p.Conditions.StatusIds.Distinct().Order()] },
            Bonus = p.Bonus with { Roles = [.. p.Bonus.Roles.Distinct().Order()] },
        };
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteProfile(writer, normalized, includeName: false);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // ---- 読み込み ----

    /// <summary>共有の JSON を検証して読む。既存のデータには触れない。</summary>
    public static ShareImportResult Import(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Fail(ShareImportError.Empty);
        }

        if (text.Length > MaximumLength)
        {
            return Fail(ShareImportError.TooLarge);
        }

        // 対になっていないサロゲートは、JSON の解析(UTF-8 への変換)で ArgumentException になる(.NET 10 で確認)。先に調べて、取り込みの失敗にする。
        if (!IsValidUnicode(text))
        {
            return Fail(ShareImportError.InvalidUnicode);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = MaximumDepth });
        }
        catch (JsonException)
        {
            return Fail(ShareImportError.NotJson);
        }
        catch (ArgumentException)
        {
            return Fail(ShareImportError.InvalidUnicode);
        }

        using (document)
        {
            try
            {
                return Read(document.RootElement);
            }
            catch (ShareFormatException ex)
            {
                return Fail(ex.Error, ex.Path);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException or OverflowException)
            {
                // 外部の入力による想定外の例外も、取り込みの失敗にする(描画の処理に伝えない)。既知の経路は上で場所付きで示す。
                return Fail(ShareImportError.InvalidValue);
            }
        }
    }

    /// <summary>対になっていないサロゲートがないか(正しい日本語や絵文字のサロゲートペアは通す)。</summary>
    internal static bool IsValidUnicode(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 文字列の値。エスケープ(\uD800 など)で書いた対になっていないサロゲートは、GetString で InvalidOperationException になる(.NET 10 で確認)ので、場所を付けて拒否する。
    /// </summary>
    private static string ReadString(JsonElement element, string path)
    {
        try
        {
            return element.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw new ShareFormatException(ShareImportError.InvalidUnicode, path);
        }
    }

    /// <summary>項目名(値と同じく、エスケープした不正なサロゲートを拒否する)。</summary>
    private static string PropertyName(JsonProperty property, string path)
    {
        try
        {
            return property.Name;
        }
        catch (InvalidOperationException)
        {
            throw new ShareFormatException(ShareImportError.InvalidUnicode, path);
        }
    }

    private static ShareImportResult Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Fail(ShareImportError.WrongFormat);
        }

        var properties = Properties(root, string.Empty, ["format", "schemaVersion", "profiles"], [], checkUnknown: false);
        if (!properties.TryGetValue("format", out var format) || format.ValueKind != JsonValueKind.String || ReadString(format, "format") != FormatId)
        {
            return Fail(ShareImportError.WrongFormat);
        }

        if (!properties.TryGetValue("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema))
        {
            return Fail(ShareImportError.MissingSchemaVersion);
        }

        if (schema != SchemaVersion)
        {
            return Fail(ShareImportError.UnsupportedSchemaVersion);
        }

        // 版を確かめてから、知らない最上位の項目を拒否する(新しい版の項目は、版の違いとして示す)。
        Properties(root, string.Empty, ["format", "schemaVersion", "profiles"], [], checkUnknown: true);
        if (!properties.TryGetValue("profiles", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return Fail(ShareImportError.MissingProfiles, "profiles");
        }

        var count = list.GetArrayLength();
        if (count == 0)
        {
            return Fail(ShareImportError.NoProfiles, "profiles");
        }

        if (count > MaximumProfiles)
        {
            return Fail(ShareImportError.TooManyProfiles, "profiles");
        }

        var profiles = new List<StatsProfile>(count);
        var index = 0;
        foreach (var element in list.EnumerateArray())
        {
            profiles.Add(ReadProfile(element, $"profiles[{index}]"));
            index++;
        }

        return new(profiles, null);
    }

    private static readonly string[] ProfileFields = ["name", "attributes", "weapon", "conditions", "bonus"];

    private static readonly string[] WeaponFields = ["physicalDamage", "physicalSynced", "magicDamage", "magicSynced", "syncUncertain", "itemLevel", "equipLevel", "highQuality"];

    private static readonly string[] ConditionFields =
    [
        "classJobId", "level", "tribeId", "levelSynced", "itemLevelCap", "contentFinderConditionId", "statusIds", "hasFoodOrMedicine", "partyListSize",
        "gameVersion", "pluginVersion", "capturedAtUtc",
    ];

    /// <summary>古い版のキャプチャで記録していない条件。なければ「記録なし」(null)。</summary>
    private static readonly string[] OptionalConditionFields = ["itemLevelCapSource", "dutyEntry", "itemLevelCapUncertain"];

    private static readonly string[] EntryFields = ["unrestrictedParty", "levelSync", "minimumItemLevel", "silenceEcho"];

    private static readonly string[] BonusFields = ["roles", "certainty", "basis"];

    private static StatsProfile ReadProfile(JsonElement element, string path)
    {
        var p = Properties(Object(element, path), path, ProfileFields, []);
        var name = String(p["name"], $"{path}.name", MaximumNameLength).Trim();
        if (name.Length == 0)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, $"{path}.name");
        }

        var attributesPath = $"{path}.attributes";
        var attributes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, value) in Properties(Object(p["attributes"], attributesPath), attributesPath, [], AttributeKeys.All))
        {
            attributes[key] = Int(value, $"{attributesPath}.{key}", 0, MaximumAttribute);
        }

        var weaponPath = $"{path}.weapon";
        var w = Properties(Object(p["weapon"], weaponPath), weaponPath, WeaponFields, []);
        var weapon = new CapturedWeapon(
            Int(w["physicalDamage"], $"{weaponPath}.physicalDamage", 0, MaximumWeaponValue),
            Bool(w["physicalSynced"], $"{weaponPath}.physicalSynced"),
            Int(w["magicDamage"], $"{weaponPath}.magicDamage", 0, MaximumWeaponValue),
            Bool(w["magicSynced"], $"{weaponPath}.magicSynced"),
            Bool(w["syncUncertain"], $"{weaponPath}.syncUncertain"),
            Int(w["itemLevel"], $"{weaponPath}.itemLevel", 0, MaximumWeaponValue),
            Int(w["equipLevel"], $"{weaponPath}.equipLevel", 0, MaximumLevel),
            Bool(w["highQuality"], $"{weaponPath}.highQuality"));

        var cp = $"{path}.conditions";
        var c = Properties(Object(p["conditions"], cp), cp, ConditionFields, OptionalConditionFields);
        var statusesPath = $"{cp}.statusIds";
        if (c["statusIds"].ValueKind != JsonValueKind.Array)
        {
            throw new ShareFormatException(ShareImportError.InvalidType, statusesPath);
        }

        if (c["statusIds"].GetArrayLength() > MaximumStatuses)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, statusesPath);
        }

        var statuses = c["statusIds"].EnumerateArray().Select((s, i) => (uint)Int(s, $"{statusesPath}[{i}]", 1, ushort.MaxValue)).ToList();
        if (statuses.Distinct().Count() != statuses.Count)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, statusesPath);
        }

        DutyEntrySettings? entry = null;
        if (c.TryGetValue("dutyEntry", out var entryElement) && entryElement.ValueKind != JsonValueKind.Null)
        {
            var ep = $"{cp}.dutyEntry";
            var e = Properties(Object(entryElement, ep), ep, EntryFields, []);
            entry = new(Bool(e["unrestrictedParty"], $"{ep}.unrestrictedParty"), Bool(e["levelSync"], $"{ep}.levelSync"),
                Bool(e["minimumItemLevel"], $"{ep}.minimumItemLevel"), Bool(e["silenceEcho"], $"{ep}.silenceEcho"));
        }

        var conditions = new CaptureConditions(
            Int(c["classJobId"], $"{cp}.classJobId", 1, byte.MaxValue),
            Int(c["level"], $"{cp}.level", 1, MaximumLevel),
            Int(c["tribeId"], $"{cp}.tribeId", 0, byte.MaxValue),
            Bool(c["levelSynced"], $"{cp}.levelSynced"),
            c["itemLevelCap"].ValueKind == JsonValueKind.Null ? null : Int(c["itemLevelCap"], $"{cp}.itemLevelCap", 1, MaximumWeaponValue),
            (uint)Int(c["contentFinderConditionId"], $"{cp}.contentFinderConditionId", 0, ushort.MaxValue),
            statuses,
            Bool(c["hasFoodOrMedicine"], $"{cp}.hasFoodOrMedicine"),

            // パーティリストは最大8人。
            Int(c["partyListSize"], $"{cp}.partyListSize", 0, 8),
            Version(c["gameVersion"], $"{cp}.gameVersion"),
            Version(c["pluginVersion"], $"{cp}.pluginVersion"),
            Date(c["capturedAtUtc"], $"{cp}.capturedAtUtc"),
            c.TryGetValue("itemLevelCapSource", out var source) && source.ValueKind != JsonValueKind.Null
                ? ReadEnum<ItemLevelCapSource>(source, $"{cp}.itemLevelCapSource") : null,
            entry,
            c.TryGetValue("itemLevelCapUncertain", out var uncertain) && uncertain.ValueKind != JsonValueKind.Null
                ? Bool(uncertain, $"{cp}.itemLevelCapUncertain") : null);

        var bp = $"{path}.bonus";
        var b = Properties(Object(p["bonus"], bp), bp, BonusFields, []);
        if (b["roles"].ValueKind != JsonValueKind.Array)
        {
            throw new ShareFormatException(ShareImportError.InvalidType, $"{bp}.roles");
        }

        var roles = b["roles"].EnumerateArray().Select((r, i) => ReadEnum<PartyBonusRole>(r, $"{bp}.roles[{i}]")).ToList();
        if (roles.Distinct().Count() != roles.Count)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, $"{bp}.roles");
        }

        var certainty = ReadEnum<BonusCertainty>(b["certainty"], $"{bp}.certainty");

        // 「不明」はロールを持たない(保存形式の約束)。
        if (certainty == BonusCertainty.Unknown && roles.Count > 0)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, $"{bp}.roles");
        }

        var bonus = new CapturedRoleBonus(roles, certainty, ReadEnum<BonusBasis>(b["basis"], $"{bp}.basis"));
        return new StatsProfile(string.Empty, name, attributes, weapon, conditions, bonus);
    }

    /// <summary>
    /// オブジェクトの項目を読む。重複は拒否する。<paramref name="required"/> は必須、<paramref name="optional"/> は任意。
    /// それ以外の項目は、<paramref name="checkUnknown"/> なら知らない項目として拒否する。
    /// </summary>
    private static Dictionary<string, JsonElement> Properties(
        JsonElement element, string path, IReadOnlyList<string> required, IReadOnlyList<string> optional, bool checkUnknown = true)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            var name = PropertyName(property, path);
            var at = path.Length == 0 ? name : $"{path}.{name}";
            if (!result.TryAdd(name, property.Value))
            {
                throw new ShareFormatException(ShareImportError.DuplicateProperty, at);
            }

            if (checkUnknown && !required.Contains(name) && !optional.Contains(name))
            {
                throw new ShareFormatException(ShareImportError.UnknownProperty, at);
            }
        }

        if (checkUnknown)
        {
            foreach (var name in required)
            {
                if (!result.ContainsKey(name))
                {
                    throw new ShareFormatException(ShareImportError.MissingProperty, path.Length == 0 ? name : $"{path}.{name}");
                }
            }
        }

        return result;
    }

    private static JsonElement Object(JsonElement element, string path) =>
        element.ValueKind == JsonValueKind.Object ? element : throw new ShareFormatException(ShareImportError.InvalidType, path);

    private static int Int(JsonElement element, string path, int minimum, int maximum)
    {
        if (element.ValueKind != JsonValueKind.Number)
        {
            throw new ShareFormatException(ShareImportError.InvalidType, path);
        }

        // 小数・指数・範囲外は拒否する。
        if (!element.TryGetInt32(out var value) || value < minimum || value > maximum)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, path);
        }

        return value;
    }

    private static bool Bool(JsonElement element, string path) => element.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new ShareFormatException(ShareImportError.InvalidType, path),
    };

    private static string String(JsonElement element, string path, int maximum)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new ShareFormatException(ShareImportError.InvalidType, path);
        }

        var value = ReadString(element, path);

        // 制御文字(改行を含む)は名前の表示を崩すので拒否する。
        if (value.Length > maximum || value.Any(char.IsControl))
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, path);
        }

        return value;
    }

    /// <summary>版の文字列: 英数字と「. _ + -」だけ。</summary>
    private static string Version(JsonElement element, string path)
    {
        var value = String(element, path, MaximumVersionLength);
        if (value.Length == 0 || !value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '+' or '-'))
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, path);
        }

        return value;
    }

    private static DateTimeOffset Date(JsonElement element, string path)
    {
        var value = String(element, path, 64);
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
            || date < EarliestCapture || date >= LatestCapture)
        {
            throw new ShareFormatException(ShareImportError.InvalidValue, path);
        }

        return date.ToUniversalTime();
    }

    /// <summary>列挙値は camelCase の名前だけ(数値は定義にない値も読めてしまうので拒否する)。</summary>
    private static T ReadEnum<T>(JsonElement element, string path)
        where T : struct, Enum
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new ShareFormatException(ShareImportError.InvalidType, path);
        }

        var name = ReadString(element, path);
        foreach (var value in System.Enum.GetValues<T>())
        {
            if (Name(value) == name)
            {
                return value;
            }
        }

        throw new ShareFormatException(ShareImportError.InvalidValue, path);
    }

    private static ShareImportResult Fail(ShareImportError error, string? path = null) => new(null, error, path);

    private sealed class ShareFormatException(ShareImportError error, string path) : Exception(path)
    {
        public ShareImportError Error { get; } = error;

        public string Path { get; } = path;
    }

    // ---- 取り込みの計画 ----

    /// <summary>
    /// 取り込みの候補。既存のプロファイルとの内容の重複、名前の重複、ゲームの版の違いを調べる。既存のデータは変えない。
    /// </summary>
    public static IReadOnlyList<ImportCandidate> Plan(IReadOnlyList<StatsProfile> incoming, IReadOnlyList<StatsProfile> existing, string? currentGameVersion)
    {
        var existingKeys = existing.GroupBy(ContentKey, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(p => p.Id).ToList(), StringComparer.Ordinal);
        var names = existing.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<ImportCandidate>(incoming.Count);
        for (var i = 0; i < incoming.Count; i++)
        {
            var p = incoming[i];
            var key = ContentKey(p);
            int? inShare = seen.TryGetValue(key, out var first) ? first : null;
            seen.TryAdd(key, i);
            result.Add(new(
                i, p, existingKeys.TryGetValue(key, out var ids) ? ids : [], inShare, names.Contains(p.Name),
                currentGameVersion != null && p.Conditions.GameVersion != currentGameVersion));
        }

        return result;
    }

    /// <summary>
    /// 選んだ候補から、追加するプロファイルを作る。新しいローカルの ID を発行し、出どころを「取り込み」にする。
    /// 名前は共有のまま(連番などの加工はしない)。同じ名前は、表示のときの取り込みの番号で見分ける(<see cref="ProfileLabels"/>)。
    /// 既存のプロファイルは変えない。共有の内容(確かさ、未記録の条件)は変えない。
    /// </summary>
    /// <param name="newId">新しい ID を作る処理(既定は GUID)。既存の ID と重なれば作り直す。</param>
    public static IReadOnlyList<StatsProfile> Resolve(
        IEnumerable<ImportCandidate> selected, IReadOnlyList<StatsProfile> existing, DateTimeOffset now, string pluginVersion, Func<string>? newId = null)
    {
        newId ??= () => Guid.NewGuid().ToString("N");
        var ids = existing.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var origin = new ProfileOrigin(ProfileOriginKind.Imported, now.ToUniversalTime(), pluginVersion);
        var result = new List<StatsProfile>();
        foreach (var candidate in selected.OrderBy(c => c.Index))
        {
            string id;
            var attempts = 0;
            do
            {
                id = newId();
                if (++attempts > 100)
                {
                    throw new InvalidOperationException("could not create a unique id");
                }
            }
            while (string.IsNullOrWhiteSpace(id) || !ids.Add(id));

            result.Add(candidate.Incoming with { Id = id, Origin = origin, Extra = null });
        }

        return result;
    }
}
