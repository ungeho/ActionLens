// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Healing;
using ActionLens.Core.Profiles;

namespace ActionLens.Core.Tests;

/// <summary>複数のプロファイルの管理(名前の変更と削除)。保存は1回で、失敗・保存できない状態・キャンセルでは何も変えない。</summary>
public class ProfileManagementTests
{
    private static StatsProfile Profile(string id, string name, ProfileOrigin? origin = null) => new(
        id, name, new Dictionary<string, int> { [AttributeKeys.Mind] = 4350 },
        new CapturedWeapon(126, true, 126, true, false, 795, 100, true),
        new CaptureConditions(24, 90, 1, true, 635, 939, [], false, 1, "2026.11.25.0000.0000", "1.0.0.0", new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero)),
        new CapturedRoleBonus([], BonusCertainty.Estimated, BonusBasis.Solo), Origin: origin);

    private static readonly ProfileOrigin Imported = new(ProfileOriginKind.Imported, new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero), "1.0.0.0");

    private static readonly StatsProfile[] Three =
    [
        Profile("a", "白魔道士 Lv100 (1)"),
        Profile("b", "白魔道士 Lv100 (1) (2)", Imported),
        Profile("c", "白魔道士 Lv90 (2)"),
    ];

    // ---- 名前の規則 ----

    [Theory]
    [InlineData("名前", null)]
    [InlineData("  名前  ", null)]
    [InlineData("   ", ProfileNameError.Empty)]
    [InlineData("", ProfileNameError.Empty)]
    [InlineData("a\nb", ProfileNameError.InvalidCharacter)]
    [InlineData("a\tb", ProfileNameError.InvalidCharacter)]
    [InlineData("🌸✨", null)]
    public void Check_Name(string name, ProfileNameError? error) => Assert.Equal(error, ProfileManagement.Check(name));

    [Fact]
    public void Check_LengthAndUnicode()
    {
        Assert.Null(ProfileManagement.Check(new string('x', ProfileManagement.MaximumNameLength)));
        Assert.Equal(ProfileNameError.TooLong, ProfileManagement.Check(new string('x', ProfileManagement.MaximumNameLength + 1)));
        Assert.Equal(ProfileNameError.InvalidCharacter, ProfileManagement.Check("x" + (char)0xD800));
    }

    /// <summary>置換(すべて、大文字と小文字を区別)の後に接頭辞・接尾辞。末尾の数字は残す。前後の空白だけ除く。</summary>
    [Fact]
    public void Bulk_ReplacePrefixSuffix_KeepsNumbers()
    {
        Assert.Equal("白魔道士 Lv100 (1) (2)", ProfileManagement.Bulk("白魔道士 Lv100 (1) (2)", "", "x", "", ""));
        Assert.Equal("WHM Lv100 (1) (2)", ProfileManagement.Bulk("白魔道士 Lv100 (1) (2)", "白魔道士", "WHM", "", ""));
        Assert.Equal("[共有] 白魔道士 Lv100 (1) 旧", ProfileManagement.Bulk("白魔道士 Lv100 (1)", "", "", "[共有] ", " 旧"));
        Assert.Equal("ab-ab", ProfileManagement.Bulk("AB-AB", "AB", "ab", "", ""));
        Assert.Equal("Ab", ProfileManagement.Bulk("Ab", "ab", "x", "", ""));
        Assert.Equal("x", ProfileManagement.Bulk("  x  ", "", "", "", ""));
    }

    /// <summary>実際に変わるものだけ(前後の空白だけの違いは変更なし)。ないプロファイルの編集は含めない。</summary>
    [Fact]
    public void Changes_OnlyRealChanges()
    {
        var edits = new Dictionary<string, string> { ["a"] = " 白魔道士 Lv100 (1) ", ["b"] = "B", ["gone"] = "x" };
        Assert.Equal([new ProfileRename("b", "白魔道士 Lv100 (1) (2)", "B")], ProfileManagement.Changes(Three, edits));
    }

    // ---- 1回の保存 ----

    [Fact]
    public void RenameRange_SavesOnce_KeepsEverythingElse()
    {
        var writes = new List<string>();
        var list = new StatsProfileList(Three, true, writes.Add);
        var renames = new[] { new ProfileRename("a", Three[0].Name, "A"), new ProfileRename("c", Three[2].Name, "  C  ") };
        Assert.True(list.RenameRange(renames));
        Assert.Single(writes);
        Assert.Equal(["A", "白魔道士 Lv100 (1) (2)", "C"], list.Profiles.Select(p => p.Name));

        // 名前以外(ID、出どころ、能力値、条件)は変えない。
        Assert.Equal(Three.Select(p => p with { Name = "" }), list.Profiles.Select(p => p with { Name = "" }));
        Assert.Equal(Imported, list.Profiles[1].Origin);

        // 保存した内容も読み戻せる。
        Assert.Equal(["A", "白魔道士 Lv100 (1) (2)", "C"], StatsProfileStore.Parse(writes[0]).Profiles.Select(p => p.Name));
    }

    /// <summary>使えない名前が1つでも、変更前の名前が今と違っても、保存の失敗でも、保存できない状態でも、何も変えない。</summary>
    [Fact]
    public void RenameRange_AllOrNothing()
    {
        var writes = new List<string>();
        var list = new StatsProfileList(Three, true, writes.Add);
        Assert.False(list.RenameRange([new ProfileRename("a", Three[0].Name, "A"), new ProfileRename("b", Three[1].Name, " ")]));
        Assert.False(list.RenameRange([new ProfileRename("a", "古い名前", "A")]));
        Assert.False(list.RenameRange([new ProfileRename("missing", "x", "A")]));
        Assert.False(list.RenameRange([]));
        Assert.Empty(writes);
        Assert.Equal(Three, list.Profiles);

        var failing = new StatsProfileList(Three, true, _ => throw new IOException("disk full"));
        Assert.False(failing.RenameRange([new ProfileRename("a", Three[0].Name, "A")]));
        Assert.Equal("disk full", failing.LastError);
        Assert.Equal(Three, failing.Profiles);

        var locked = new StatsProfileList(Three, false, _ => throw new InvalidOperationException("must not write"));
        Assert.False(locked.RenameRange([new ProfileRename("a", Three[0].Name, "A")]));
        Assert.Equal(Three, locked.Profiles);
    }

    [Fact]
    public void RemoveRange_SavesOnce_AllOrNothing()
    {
        var writes = new List<string>();
        var list = new StatsProfileList(Three, true, writes.Add);
        Assert.True(list.RemoveRange(["a", "c", "missing"]));
        Assert.Single(writes);
        Assert.Equal(["b"], list.Profiles.Select(p => p.Id));
        Assert.False(list.RemoveRange(["missing"]));
        Assert.Single(writes);

        var failing = new StatsProfileList(Three, true, _ => throw new IOException("disk full"));
        Assert.False(failing.RemoveRange(["a", "b"]));
        Assert.Equal(Three, failing.Profiles);

        var locked = new StatsProfileList(Three, false, _ => throw new InvalidOperationException("must not write"));
        Assert.False(locked.RemoveRange(["a"]));
        Assert.Equal(Three, locked.Profiles);
    }

    /// <summary>取り込みの表示は保存名に入らない。名前を変えても、取り込みの番号は出どころから付く。</summary>
    [Fact]
    public void ImportMarker_NotInStoredName()
    {
        var list = new StatsProfileList([Three[0], Three[1], Profile("d", "白魔道士 Lv100 (1) (2)", Imported with { ImportedAtUtc = Imported.ImportedAtUtc.AddMinutes(1) })], true, _ => { });
        Assert.True(list.RenameRange([new ProfileRename("b", Three[1].Name, "共有")]));
        Assert.Equal("共有", list.Profiles[1].Name);
        var markers = ProfileLabels.Markers(list.Profiles);
        Assert.Equal("ImportedMarker", markers["b"].Key);
        Assert.Equal("ImportedMarker", markers["d"].Key);
        Assert.DoesNotContain(list.Profiles, p => p.Name.Contains("取り込み", StringComparison.Ordinal));
    }

    [Fact]
    public void ResourceKeys_IncludeManage() =>
        Assert.Contains("Manage.SaveNames", SimulationText.ResourceKeys);
}
