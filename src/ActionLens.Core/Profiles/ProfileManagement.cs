// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Profiles;

/// <summary>名前として使えない理由。</summary>
public enum ProfileNameError
{
    /// <summary>空(前後の空白を除いて)。</summary>
    Empty,

    /// <summary>長すぎる(共有の形式と同じ上限)。</summary>
    TooLong,

    /// <summary>制御文字(改行を含む)、または不正な Unicode。</summary>
    InvalidCharacter,
}

/// <summary>名前の変更1件(変更前と変更後)。</summary>
public sealed record ProfileRename(string Id, string Before, string After);

/// <summary>
/// 複数のプロファイルの管理(名前の変更と削除)の規則。保存は <see cref="StatsProfileList"/> の1回の保存で行う。
/// </summary>
/// <remarks>
/// 名前は利用者のものなので、ここで連番を付けたり、末尾の数字を取り除いたりしない。取り込みの表示(<see cref="ProfileLabels"/>)は保存名に入れない
/// (編集は保存した名前から始める)。前後の空白だけを除く(従来の名前の変更と同じ)。
/// </remarks>
public static class ProfileManagement
{
    /// <summary>名前の最大の文字数。共有の形式の上限と同じ(長すぎて書き出せない名前を作らない)。</summary>
    public const int MaximumNameLength = StatsProfileShare.MaximumNameLength;

    /// <summary>名前として使えるか。使えなければ理由。前後の空白を除いてから調べる。</summary>
    public static ProfileNameError? Check(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return ProfileNameError.Empty;
        }

        if (trimmed.Length > MaximumNameLength)
        {
            return ProfileNameError.TooLong;
        }

        return trimmed.Any(char.IsControl) || !StatsProfileShare.IsValidUnicode(trimmed) ? ProfileNameError.InvalidCharacter : null;
    }

    /// <summary>
    /// 一括の名前の変更: 文字列の置換(検索する文字列が空なら置換しない。大文字と小文字を区別し、すべて置き換える)の後に、接頭辞と接尾辞を付ける。
    /// 前後の空白は除く。それ以外は加工しない(末尾の数字も残す)。
    /// </summary>
    public static string Bulk(string name, string find, string replacement, string prefix, string suffix)
    {
        var replaced = find.Length == 0 ? name : name.Replace(find, replacement, StringComparison.Ordinal);
        return (prefix + replaced + suffix).Trim();
    }

    /// <summary>
    /// 編集から、実際に変わる名前の一覧(一覧の順)。変わらないもの(前後の空白だけの違いを含む)と、もうないプロファイルは含めない。
    /// </summary>
    public static IReadOnlyList<ProfileRename> Changes(IReadOnlyList<StatsProfile> profiles, IReadOnlyDictionary<string, string> edits) =>
        [.. profiles
            .Where(p => edits.ContainsKey(p.Id))
            .Select(p => new ProfileRename(p.Id, p.Name, edits[p.Id].Trim()))
            .Where(r => r.After != r.Before)];
}
