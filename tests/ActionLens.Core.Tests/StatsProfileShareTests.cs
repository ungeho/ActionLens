// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.Json;
using System.Text.Json.Nodes;
using ActionLens.Core.Healing;
using ActionLens.Core.Profiles;

namespace ActionLens.Core.Tests;

/// <summary>能力値プロファイルの共有(クリップボードの JSON)の書き出し・取り込み。</summary>
public class StatsProfileShareTests
{
    private const string Game = "2026.11.25.0000.0000";

    private static StatsProfile Profile(string id, string name, int mind = 4350, uint content = 939, DutyEntrySettings? entry = null, ItemLevelCapSource? source = ItemLevelCapSource.MinimumItemLevel,
        bool? uncertain = false, BonusCertainty certainty = BonusCertainty.Estimated, string game = Game) => new(
        id, name,
        new Dictionary<string, int>
        {
            [AttributeKeys.Mind] = mind, [AttributeKeys.Vitality] = 3972, [AttributeKeys.Determination] = 2504, [AttributeKeys.CriticalHit] = 2526,
            [AttributeKeys.Tenacity] = 420, [AttributeKeys.SpellSpeed] = 1052, [AttributeKeys.Piety] = 440, [AttributeKeys.MaximumHp] = 63972, [AttributeKeys.MaximumMp] = 10000,
        },
        new CapturedWeapon(126, true, 126, true, false, 795, 100, true),
        new CaptureConditions(24, 90, 1, true, 635, content, [48u, 49u, 3355u], true, 1, game, "1.2.3.4", new DateTimeOffset(2026, 12, 22, 3, 4, 5, TimeSpan.Zero),
            source, entry ?? new DutyEntrySettings(true, true, true, true), uncertain),
        new CapturedRoleBonus(certainty == BonusCertainty.Unknown ? [] : [PartyBonusRole.Healer], certainty, BonusBasis.Solo));

    private static readonly StatsProfile A = Profile("a1", "白魔道士 Lv90・IL635・天獄編2");
    private static readonly StatsProfile B = Profile("b2", "B", mind: 4567);
    private static readonly StatsProfile Old = Profile("o3", "旧", content: 0, source: null, uncertain: null) with
    {
        Conditions = Profile("o3", "旧", content: 0).Conditions with { ItemLevelCapSource = null, DutyEntry = null, ItemLevelCapUncertain = null, LevelSynced = false, ItemLevelCap = null },
    };

    private static IReadOnlyList<StatsProfile> RoundTrip(params StatsProfile[] profiles)
    {
        var result = StatsProfileShare.Import(StatsProfileShare.Export(profiles));
        Assert.True(result.Succeeded, $"{result.Error} {result.Path}");
        return result.Profiles!;
    }

    private static void AssertSameCapture(StatsProfile expected, StatsProfile actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Attributes.OrderBy(x => x.Key), actual.Attributes.OrderBy(x => x.Key));
        Assert.Equal(expected.Weapon, actual.Weapon);
        Assert.Equal(expected.Conditions with { StatusIds = [] }, actual.Conditions with { StatusIds = [] });
        Assert.Equal(expected.Conditions.StatusIds, actual.Conditions.StatusIds);
        Assert.Equal(expected.Bonus.Roles, actual.Bonus.Roles);
        Assert.Equal(expected.Bonus.Certainty, actual.Bonus.Certainty);
        Assert.Equal(expected.Bonus.Basis, actual.Bonus.Basis);
        Assert.Equal(StatsProfileShare.ContentKey(expected), StatsProfileShare.ContentKey(actual));
    }

    // ---- 往復 ----

    [Fact]
    public void RoundTrip_Single_Multiple_All_KeepCaptureAndConditions()
    {
        AssertSameCapture(A, Assert.Single(RoundTrip(A)));

        var all = RoundTrip(A, B, Old);
        Assert.Equal(3, all.Count);
        AssertSameCapture(A, all[0]);
        AssertSameCapture(B, all[1]);
        AssertSameCapture(Old, all[2]);

        // 共有の内容には、ローカルの ID と出どころがない。
        Assert.All(all, p => Assert.Equal(string.Empty, p.Id));
        Assert.All(all, p => Assert.Null(p.Origin));
    }

    /// <summary>古い版のキャプチャで記録していない条件は、記録なし(null)のまま往復する。確かさも変えない。</summary>
    [Fact]
    public void RoundTrip_KeepsUnrecordedAndCertainty()
    {
        var old = Assert.Single(RoundTrip(Old));
        Assert.Null(old.Conditions.ItemLevelCapSource);
        Assert.Null(old.Conditions.DutyEntry);
        Assert.Null(old.Conditions.ItemLevelCapUncertain);
        Assert.Null(old.Conditions.ItemLevelCap);

        var unknown = Assert.Single(RoundTrip(Profile("u", "u", certainty: BonusCertainty.Unknown)));
        Assert.Equal(BonusCertainty.Unknown, unknown.Bonus.Certainty);
        Assert.Null(unknown.Bonus.Percent);
        Assert.Equal(BonusCertainty.Confirmed, Assert.Single(RoundTrip(Profile("c", "c", certainty: BonusCertainty.Confirmed))).Bonus.Certainty);
        Assert.True(Assert.Single(RoundTrip(Profile("x", "x", uncertain: true))).Conditions.ItemLevelCapUncertain);
    }

    /// <summary>書き出しには、ID・出どころ・知らない項目・派生値を書かない。知らない項目は書き出す前に示す。</summary>
    [Fact]
    public void Export_ExcludesLocalAndUnknownFields_AndReportsThem()
    {
        var local = A with
        {
            Attributes = new Dictionary<string, int>(A.Attributes) { ["futureStat"] = 1 },
            Origin = new ProfileOrigin(ProfileOriginKind.Imported, DateTimeOffset.UnixEpoch, "1.0.0.0"),
            Extra = new() { ["futureField"] = JsonDocument.Parse("1").RootElement },
        };
        var preview = StatsProfileShare.Preview([local]);
        Assert.Single(preview.Shared);
        Assert.Contains((local.Name, "attributes.futureStat"), preview.ExcludedFields);
        Assert.Contains((local.Name, "futureField"), preview.ExcludedFields);

        var json = StatsProfileShare.Export([local]);
        Assert.DoesNotContain("futureStat", json, StringComparison.Ordinal);
        Assert.DoesNotContain("futureField", json, StringComparison.Ordinal);
        Assert.DoesNotContain("a1", json, StringComparison.Ordinal);
        Assert.DoesNotContain("origin", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"id\"", json, StringComparison.Ordinal);

        var root = JsonNode.Parse(json)!;
        Assert.Equal(StatsProfileShare.FormatId, (string?)root["format"]);
        Assert.Equal(StatsProfileShare.SchemaVersion, (int?)root["schemaVersion"]);
        Assert.Equal(["name", "attributes", "weapon", "conditions", "bonus"], root["profiles"]![0]!.AsObject().Select(x => x.Key));
    }

    /// <summary>受け取った側で拒否される内容(長すぎる名前など)は書き出さず、理由を返す。</summary>
    [Fact]
    public void Preview_RejectsWhatImportWouldReject()
    {
        var preview = StatsProfileShare.Preview([A, A with { Name = new string('x', StatsProfileShare.MaximumNameLength + 1) }]);
        Assert.Single(preview.Shared);
        var rejected = Assert.Single(preview.Rejected);
        Assert.Equal(ShareImportError.InvalidValue, rejected.Error);
        Assert.Equal("profile.name", rejected.Path);
    }

    // ---- 取り込みの計画 ----

    /// <summary>同じ内容の再取り込みは重複の候補。名前の重複とは別に示す。</summary>
    [Fact]
    public void Plan_DistinguishesContentAndNameDuplicates()
    {
        var existing = new[] { A, Profile("n1", "B", mind: 1) };
        var incoming = RoundTrip(A, B, B);
        var plan = StatsProfileShare.Plan(incoming, existing, Game);

        Assert.Equal(["a1"], plan[0].SameContentAs);
        Assert.True(plan[0].IsDuplicate);
        Assert.True(plan[0].NameTaken);

        // B: 名前だけ重なる(内容は違う)。
        Assert.Empty(plan[1].SameContentAs);
        Assert.Null(plan[1].SameContentInShare);
        Assert.False(plan[1].IsDuplicate);
        Assert.True(plan[1].NameTaken);

        // 共有の中の2件目の B は、1件目と同じ内容。
        Assert.Equal(1, plan[2].SameContentInShare);
        Assert.True(plan[2].IsDuplicate);
        Assert.All(plan, c => Assert.False(c.GameVersionDiffers));
    }

    [Fact]
    public void Plan_WarnsAboutDifferentGameVersion() =>
        Assert.True(Assert.Single(StatsProfileShare.Plan(RoundTrip(Profile("v", "v", game: "2026.01.01.0000.0000")), [], Game)).GameVersionDiffers);

    /// <summary>新しいローカルの ID と出どころ。名前は共有のまま(連番を付けない)。既存のプロファイルと共有の内容は変えない。</summary>
    [Fact]
    public void Resolve_IssuesNewIds_MarksImported_KeepsNames()
    {
        var existing = new[] { A, Profile("n1", "B", mind: 1) };
        var plan = StatsProfileShare.Plan(RoundTrip(A, B, B), existing, Game);
        var now = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

        // ID の衝突: 既存の ID と、空の ID は作り直す。
        var ids = new Queue<string>(["a1", "", "new1", "new1", "new2", "new3"]);
        var added = StatsProfileShare.Resolve(plan, existing, now, "9.9.9.9", ids.Dequeue);

        Assert.Equal(["new1", "new2", "new3"], added.Select(p => p.Id));
        Assert.Equal(["白魔道士 Lv90・IL635・天獄編2", "B", "B"], added.Select(p => p.Name));
        Assert.All(added, p => Assert.Equal(new ProfileOrigin(ProfileOriginKind.Imported, now, "9.9.9.9"), p.Origin));
        AssertSameCapture(A, added[0]);
        Assert.Equal("白魔道士 Lv90・IL635・天獄編2", existing[0].Name);
    }

    // ---- 取り込みの補助の表示 ----

    private static StatsProfile Imported(string id, string name, int minute) =>
        A with { Id = id, Name = name, Origin = new ProfileOrigin(ProfileOriginKind.Imported, new DateTimeOffset(2026, 12, 23, 0, minute, 0, TimeSpan.Zero), "1") };

    /// <summary>
    /// 同じ名前の取り込みは、取り込んだ順の番号で見分ける。名前だけのもの(重なりなし)は番号なし。この環境のキャプチャには付けない。
    /// 名前の末尾の数字(「(1)」「(2) (2)」)は名前の一部のまま。
    /// </summary>
    [Fact]
    public void Markers_NumberImportsWithSameName_AndKeepNames()
    {
        var local = A with { Id = "l", Name = "白魔道士 Lv100 (1)" };
        var profiles = new[]
        {
            local,
            Imported("i3", "白魔道士 Lv100 (1)", 3),
            Imported("i1", "白魔道士 Lv100 (1)", 1),
            Imported("i2", "白魔道士 Lv100 (1) (2) (2)", 2),
            Imported("i0", "白魔道士 Lv100 (1)", 1),
        };
        var markers = ProfileLabels.Markers(profiles);
        Assert.False(markers.ContainsKey("l"));
        Assert.Equal(new TextPart("ImportedMarkerNumber", 1).Args, markers["i0"].Args);
        Assert.Equal(new TextPart("ImportedMarkerNumber", 2).Args, markers["i1"].Args);
        Assert.Equal(new TextPart("ImportedMarkerNumber", 3).Args, markers["i3"].Args);
        Assert.Equal("ImportedMarkerNumber", markers["i3"].Key);
        Assert.Equal("ImportedMarker", markers["i2"].Key);
        Assert.Empty(markers["i2"].Args);
        Assert.Equal("白魔道士 Lv100 (1) (2) (2)", profiles[3].Name);
    }

    /// <summary>補助の表示は共有の JSON の名前に入らない(保存した名前だけを書く)。</summary>
    [Fact]
    public void Export_UsesStoredNameOnly()
    {
        var p = Imported("i1", "B", 1);
        var json = StatsProfileShare.Export([p, Imported("i2", "B", 2)]);
        Assert.Equal(["B", "B"], StatsProfileShare.Import(json).Profiles!.Select(x => x.Name));
        Assert.DoesNotContain("取り込み", json, StringComparison.Ordinal);
        Assert.DoesNotContain("imported", json, StringComparison.OrdinalIgnoreCase);
    }

    // ---- 保存 ----

    /// <summary>複数件は1回の保存。保存に失敗したら、メモリ上の一覧も変えない。保存できない状態なら書かない。</summary>
    [Fact]
    public void AddRange_IsAtomic()
    {
        var writes = new List<string>();
        var list = new StatsProfileList([A], true, writes.Add);
        var added = StatsProfileShare.Resolve(StatsProfileShare.Plan(RoundTrip(B, Old), list.Profiles, Game), list.Profiles, DateTimeOffset.UnixEpoch, "1");
        Assert.True(list.AddRange(added));
        Assert.Single(writes);
        Assert.Equal(3, list.Profiles.Count);

        var failing = new StatsProfileList([A], true, _ => throw new IOException("disk full"));
        Assert.False(failing.AddRange(added));
        Assert.Equal("disk full", failing.LastError);
        Assert.Equal([A], failing.Profiles);

        var locked = new StatsProfileList([A], false, _ => throw new InvalidOperationException("must not write"));
        Assert.False(locked.AddRange(added));
        Assert.Equal([A], locked.Profiles);

        // ID が重なる一覧は保存しない。
        var duplicate = new StatsProfileList([A], true, writes.Add);
        Assert.False(duplicate.AddRange([B with { Id = A.Id }]));
        Assert.Equal([A], duplicate.Profiles);
    }

    /// <summary>出どころはローカルの保存ファイルに残り、出どころのない古いファイルもそのまま読める。</summary>
    [Fact]
    public void LocalFile_KeepsOrigin_AndOldFilesStillLoad()
    {
        var imported = A with { Id = "i1", Origin = new ProfileOrigin(ProfileOriginKind.Imported, new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero), "1.2.3.4") };
        var load = StatsProfileStore.Parse(StatsProfileStore.Serialize([A, imported]));
        Assert.True(load.CanSave);
        Assert.Null(load.Profiles[0].Origin);
        Assert.Equal(imported.Origin, load.Profiles[1].Origin);

        var old = StatsProfileStore.Serialize([A]);
        Assert.DoesNotContain("origin", old, StringComparison.Ordinal);
        Assert.True(StatsProfileStore.Parse(old).CanSave);

        var bad = StatsProfileStore.Serialize([imported]).Replace("\"imported\"", "\"somewhere\"", StringComparison.Ordinal);
        Assert.False(StatsProfileStore.Parse(bad).CanSave);
    }

    // ---- 取り込んだプロファイルでの計算 ----

    /// <summary>取り込んだプロファイルは、元のプロファイルと同じ入力で単独の計算と A・B の比較に使える。</summary>
    [Fact]
    public void Imported_WorksInSimulationAndComparison()
    {
        var imported = StatsProfileShare.Resolve(StatsProfileShare.Plan(RoundTrip(A), [], Game), [], DateTimeOffset.UnixEpoch, "1")[0];
        var derivation = new ProfileDerivation(MainStatKind.Mind, 115, 30, 3, false);
        var original = ProfileSimulation.ToHealStats(A, ProfileSimulation.Simulate(A, null), derivation);
        var copy = ProfileSimulation.ToHealStats(imported, ProfileSimulation.Simulate(imported, null), derivation);
        Assert.Equal(original, copy);

        var summary = ProfileComparison.Compare(A, ProfileSimulation.Simulate(A, null), imported, ProfileSimulation.Simulate(imported, null), AttributeKeys.All);
        Assert.Equal(ComparisonCompatibility.Comparable, summary.Compatibility);
        Assert.True(summary.SameRecordedConditions);
        Assert.All(summary.Attributes, d => Assert.Equal(0, d.Difference));
    }

    // ---- 不正なデータ ----

    private static string Valid => StatsProfileShare.Export([A]);

    private static string Edit(Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(Valid)!.AsObject();
        edit(root);
        return root.ToJsonString();
    }

    private static JsonObject First(JsonObject root) => root["profiles"]![0]!.AsObject();

    public static TheoryData<string, ShareImportError, string?> InvalidCases()
    {
        var data = new TheoryData<string, ShareImportError, string?>
        {
            { "", ShareImportError.Empty, null },
            { "not json", ShareImportError.NotJson, null },
            { "[]", ShareImportError.WrongFormat, null },
            { "{\"format\":\"ActionLens\",\"schemaVersion\":1,\"profiles\":[]}", ShareImportError.WrongFormat, null },
            { "{\"plugin\":\"ActionLens\",\"format\":1,\"settings\":{}}", ShareImportError.WrongFormat, null },
            { Edit(r => r.Remove("schemaVersion")), ShareImportError.MissingSchemaVersion, null },
            { Edit(r => r["schemaVersion"] = "1"), ShareImportError.MissingSchemaVersion, null },
            { Edit(r => r["schemaVersion"] = 1.5), ShareImportError.MissingSchemaVersion, null },
            { Edit(r => r["schemaVersion"] = 2), ShareImportError.UnsupportedSchemaVersion, null },
            { Edit(r => r["schemaVersion"] = 0), ShareImportError.UnsupportedSchemaVersion, null },
            { Edit(r => r["profiles"] = new JsonObject()), ShareImportError.MissingProfiles, "profiles" },
            { Edit(r => r["profiles"] = new JsonArray()), ShareImportError.NoProfiles, "profiles" },
            { Edit(r => r["extra"] = 1), ShareImportError.UnknownProperty, "extra" },
            { Edit(r => First(r)["id"] = "abc"), ShareImportError.UnknownProperty, "profiles[0].id" },
            { Edit(r => First(r)["origin"] = "x"), ShareImportError.UnknownProperty, "profiles[0].origin" },
            { Edit(r => First(r)["attributes"]!["futureStat"] = 1), ShareImportError.UnknownProperty, "profiles[0].attributes.futureStat" },
            { Edit(r => First(r).Remove("weapon")), ShareImportError.MissingProperty, "profiles[0].weapon" },
            { Edit(r => First(r)["conditions"]!.AsObject().Remove("level")), ShareImportError.MissingProperty, "profiles[0].conditions.level" },
            { Edit(r => First(r)["name"] = 1), ShareImportError.InvalidType, "profiles[0].name" },
            { Edit(r => First(r)["name"] = "   "), ShareImportError.InvalidValue, "profiles[0].name" },
            { Edit(r => First(r)["name"] = "a\nb"), ShareImportError.InvalidValue, "profiles[0].name" },
            { Edit(r => First(r)["attributes"]!["mind"] = "4350"), ShareImportError.InvalidType, "profiles[0].attributes.mind" },
            { Edit(r => First(r)["attributes"]!["mind"] = -1), ShareImportError.InvalidValue, "profiles[0].attributes.mind" },
            { Edit(r => First(r)["attributes"]!["mind"] = 4350.5), ShareImportError.InvalidValue, "profiles[0].attributes.mind" },
            { Edit(r => First(r)["attributes"]!["maximumHp"] = StatsProfileShare.MaximumAttribute + 1), ShareImportError.InvalidValue, "profiles[0].attributes.maximumHp" },
            { Edit(r => First(r)["attributes"]!["mind"] = 3e10), ShareImportError.InvalidValue, "profiles[0].attributes.mind" },
            { Edit(r => First(r)["weapon"]!["magicDamage"] = 10000), ShareImportError.InvalidValue, "profiles[0].weapon.magicDamage" },
            { Edit(r => First(r)["weapon"]!["highQuality"] = 1), ShareImportError.InvalidType, "profiles[0].weapon.highQuality" },
            { Edit(r => First(r)["conditions"]!["level"] = 0), ShareImportError.InvalidValue, "profiles[0].conditions.level" },
            { Edit(r => First(r)["conditions"]!["classJobId"] = 256), ShareImportError.InvalidValue, "profiles[0].conditions.classJobId" },
            { Edit(r => First(r)["conditions"]!["itemLevelCap"] = 0), ShareImportError.InvalidValue, "profiles[0].conditions.itemLevelCap" },
            { Edit(r => First(r)["conditions"]!["partyListSize"] = 9), ShareImportError.InvalidValue, "profiles[0].conditions.partyListSize" },
            { Edit(r => First(r)["conditions"]!["statusIds"] = new JsonArray(48, 48)), ShareImportError.InvalidValue, "profiles[0].conditions.statusIds" },
            { Edit(r => First(r)["conditions"]!["statusIds"] = new JsonArray(0)), ShareImportError.InvalidValue, "profiles[0].conditions.statusIds[0]" },
            { Edit(r => First(r)["conditions"]!["gameVersion"] = "2026/11/25 <x>"), ShareImportError.InvalidValue, "profiles[0].conditions.gameVersion" },
            { Edit(r => First(r)["conditions"]!["capturedAtUtc"] = "yesterday"), ShareImportError.InvalidValue, "profiles[0].conditions.capturedAtUtc" },
            { Edit(r => First(r)["conditions"]!["capturedAtUtc"] = "2200-01-01T00:00:00Z"), ShareImportError.InvalidValue, "profiles[0].conditions.capturedAtUtc" },
            { Edit(r => First(r)["conditions"]!["itemLevelCapSource"] = "somewhere"), ShareImportError.InvalidValue, "profiles[0].conditions.itemLevelCapSource" },
            { Edit(r => First(r)["conditions"]!["itemLevelCapSource"] = 4), ShareImportError.InvalidType, "profiles[0].conditions.itemLevelCapSource" },
            { Edit(r => First(r)["conditions"]!["dutyEntry"]!.AsObject().Remove("silenceEcho")), ShareImportError.MissingProperty, "profiles[0].conditions.dutyEntry.silenceEcho" },
            { Edit(r => First(r)["bonus"]!["certainty"] = "Estimated"), ShareImportError.InvalidValue, "profiles[0].bonus.certainty" },
            { Edit(r => First(r)["bonus"]!["roles"] = new JsonArray("healer", "healer")), ShareImportError.InvalidValue, "profiles[0].bonus.roles" },
            { Edit(r => { First(r)["bonus"]!["certainty"] = "unknown"; }), ShareImportError.InvalidValue, "profiles[0].bonus.roles" },
            { Edit(r => First(r)["bonus"]!["roles"] = new JsonArray(2)), ShareImportError.InvalidType, "profiles[0].bonus.roles[0]" },
        };

        // 重複したキー(JsonNode では作れないので文字列で)。
        data.Add(Valid.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": 1, \"schemaVersion\": 1,", StringComparison.Ordinal), ShareImportError.DuplicateProperty, "schemaVersion");
        data.Add(Valid.Replace("\"mind\": 4350,", "\"mind\": 4350, \"mind\": 9999,", StringComparison.Ordinal), ShareImportError.DuplicateProperty, "profiles[0].attributes.mind");
        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public void Import_RejectsInvalidData(string text, ShareImportError error, string? path)
    {
        var result = StatsProfileShare.Import(text);
        Assert.False(result.Succeeded);
        Assert.Equal(error, result.Error);
        if (path != null)
        {
            Assert.Equal(path, result.Path);
        }
    }

    /// <summary>巨大な入力、多すぎる件数、深すぎる入れ子は、早く拒否する。</summary>
    [Fact]
    public void Import_RejectsOversizedInput()
    {
        Assert.Equal(ShareImportError.TooLarge, StatsProfileShare.Import(new string(' ', StatsProfileShare.MaximumLength) + "{}").Error);

        var many = Edit(r =>
        {
            var list = r["profiles"]!.AsArray();
            var one = list[0]!.ToJsonString();
            for (var i = 0; i < StatsProfileShare.MaximumProfiles; i++)
            {
                list.Add(JsonNode.Parse(one));
            }
        });
        Assert.Equal(ShareImportError.TooManyProfiles, StatsProfileShare.Import(many).Error);

        var deep = Edit(r => First(r)["conditions"]!["dutyEntry"]!["silenceEcho"] = JsonNode.Parse("[[[[[[[[1]]]]]]]]"));
        Assert.Equal(ShareImportError.NotJson, StatsProfileShare.Import(deep).Error);

        // 上限ちょうどの件数は読める。
        var limit = StatsProfileShare.Export(Enumerable.Range(0, StatsProfileShare.MaximumProfiles).Select(i => A with { Name = $"p{i}" }));
        Assert.Equal(StatsProfileShare.MaximumProfiles, StatsProfileShare.Import(limit).Profiles!.Count);
        Assert.True(limit.Length < StatsProfileShare.MaximumLength);
    }

    // ---- 不正な Unicode(レビューの指摘) ----

    /// <summary>
    /// 対になっていないサロゲートは、エスケープ(GetString で InvalidOperationException)でも生の文字(解析で ArgumentException)でも、
    /// 項目名と値の両方で、例外ではなく取り込みの失敗にする。
    /// </summary>
    [Theory]
    [InlineData("{\"format\":\"ActionLens.StatsProfiles\\ud800\",\"schemaVersion\":1,\"profiles\":[]}", "format")]
    [InlineData("{\"form\\udc00at\":\"x\",\"schemaVersion\":1,\"profiles\":[]}", "")]
    public void Import_RejectsInvalidUnicode(string text, string? path)
    {
        var result = StatsProfileShare.Import(text);
        Assert.Equal(ShareImportError.InvalidUnicode, result.Error);
        Assert.Equal(path, result.Path);
    }

    /// <summary>生の(エスケープしていない)対になっていないサロゲート。xUnit の InlineData では置き換わるので、コードで作る。</summary>
    [Fact]
    public void Import_RejectsRawInvalidUnicode()
    {
        var high = new string((char)0xD800, 1);
        var low = new string((char)0xDC00, 1);
        Assert.Equal(ShareImportError.InvalidUnicode, StatsProfileShare.Import($"{{\"format\":\"ActionLens.StatsProfiles{high}\",\"schemaVersion\":1}}").Error);
        Assert.Equal(ShareImportError.InvalidUnicode, StatsProfileShare.Import($"{{\"form{low}at\":1}}").Error);
        Assert.Equal(ShareImportError.InvalidUnicode, StatsProfileShare.Import(Valid.Replace("\"name\": \"", $"\"name\": \"{low}{high}", StringComparison.Ordinal)).Error);
        Assert.Equal(ShareImportError.InvalidUnicode, StatsProfileShare.Import(Valid + high).Error);
    }

    [Fact]
    public void Import_RejectsInvalidUnicodeInsideProfiles()
    {
        var name = StatsProfileShare.Import(Valid.Replace("\"name\": \"", "\"name\": \"\\ud83d", StringComparison.Ordinal));
        Assert.Equal((ShareImportError.InvalidUnicode, "profiles[0].name"), (name.Error, name.Path));
        var key = StatsProfileShare.Import(Valid.Replace("\"mind\":", "\"mi\\udfffnd\":", StringComparison.Ordinal));
        Assert.Equal((ShareImportError.InvalidUnicode, "profiles[0].attributes"), (key.Error, key.Path));
        var enumValue = StatsProfileShare.Import(Valid.Replace("\"certainty\": \"estimated\"", "\"certainty\": \"\\ud800\"", StringComparison.Ordinal));
        Assert.Equal((ShareImportError.InvalidUnicode, "profiles[0].bonus.certainty"), (enumValue.Error, enumValue.Path));
    }

    /// <summary>正しい日本語と絵文字(サロゲートペア、エスケープも)は受け付ける。</summary>
    [Fact]
    public void Import_AcceptsJapaneseAndEmoji()
    {
        var emoji = A with { Name = "白魔道士 🌸✨ テスト" };
        Assert.Equal(emoji.Name, Assert.Single(RoundTrip(emoji)).Name);
        var escaped = StatsProfileShare.Import(Valid.Replace("\"name\": \"", "\"name\": \"\\ud83c\\udf38", StringComparison.Ordinal));
        Assert.True(escaped.Succeeded);
        Assert.StartsWith("🌸", escaped.Profiles![0].Name, StringComparison.Ordinal);
    }

    /// <summary>ローカルの名前に不正なサロゲートがあっても、書き出しは例外にせず、書き出せないものとして示す。</summary>
    [Fact]
    public void Preview_RejectsInvalidLocalName()
    {
        var bad = A with { Name = "x\uD800" };
        var preview = StatsProfileShare.Preview([bad, B]);
        Assert.Equal([B], preview.Shared);
        Assert.Equal((ShareImportError.InvalidUnicode, "profile.name"), (preview.Rejected[0].Error, preview.Rejected[0].Path));
        Assert.True(StatsProfileShare.Import(StatsProfileShare.Export([bad, B])).Succeeded);
    }

    // ---- まとめた JSON の大きさ(レビューの指摘) ----

    /// <summary>
    /// 最大長の名前(エスケープされる絵文字)、100件の状態、500件の組み合わせでは、1件ずつは合格してもまとめると上限を超える。
    /// 収まる件数までを書き出し、残りは理由(大きすぎる)付きで示す。書き出した JSON は取り込みの検査に合格する。
    /// </summary>
    [Fact]
    public void Preview_KeepsWholeShareWithinLimit()
    {
        var statuses = Enumerable.Range(65536 - StatsProfileShare.MaximumStatuses, StatsProfileShare.MaximumStatuses).Select(i => (uint)i).ToList();
        var name = string.Concat(Enumerable.Repeat("🌸", StatsProfileShare.MaximumNameLength / 2));
        var version = new string('9', StatsProfileShare.MaximumVersionLength);
        var largest = A with
        {
            Name = name,
            Attributes = AttributeKeys.All.ToDictionary(k => k, _ => StatsProfileShare.MaximumAttribute),
            Conditions = A.Conditions with { StatusIds = statuses, GameVersion = version, PluginVersion = version, ItemLevelCap = 9999, ContentFinderConditionId = 65535 },
        };
        var big = Enumerable.Repeat(largest, StatsProfileShare.MaximumProfiles).ToList();
        Assert.True(StatsProfileShare.Import(StatsProfileShare.Export([big[0]])).Succeeded);

        var preview = StatsProfileShare.Preview(big);
        Assert.InRange(preview.Shared.Count, 1, StatsProfileShare.MaximumProfiles - 1);
        Assert.Equal(StatsProfileShare.MaximumProfiles - preview.Shared.Count, preview.Rejected.Count);
        Assert.All(preview.Rejected, r => Assert.Equal(ShareImportError.TooLarge, r.Error));

        var json = StatsProfileShare.Export(big);
        Assert.True(json.Length <= StatsProfileShare.MaximumLength);
        Assert.Equal(preview.Shared.Count, StatsProfileShare.Import(json).Profiles!.Count);

        // 1件多いと上限を超える(収まる最大の件数)。
        var oneMore = StatsProfileShare.Preview(big.Take(preview.Shared.Count + 1));
        Assert.Single(oneMore.Rejected);
    }

    /// <summary>設定の書き出しとは識別子で区別する(取り違えて読まない)。</summary>
    [Fact]
    public void SettingsExport_IsNotAProfileShare() =>
        Assert.Equal(ShareImportError.WrongFormat, StatsProfileShare.Import(ActionLens.Core.Settings.SettingsTransfer.Export(new ActionLens.Core.Settings.SettingsSnapshot())).Error);
}
