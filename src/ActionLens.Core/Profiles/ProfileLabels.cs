// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Profiles;

/// <summary>
/// 取り込んだプロファイルを見分ける補助の表示。保存した名前(利用者や共有元が付けた名前)は変えず、表示のときだけ名前の後ろに添える。
/// 共有の JSON の名前には入れない。
/// </summary>
/// <remarks>
/// 番号は、同じ名前の取り込みの中での、取り込んだ順(<see cref="ProfileOrigin.ImportedAtUtc"/>、同時ならローカルの ID の順)。
/// 同じ名前のプロファイルがほかにないときは、番号を付けず「取り込み」だけを示す。名前の末尾の数字は、名前の一部として扱う(取り除かない)。
/// </remarks>
public static class ProfileLabels
{
    /// <summary>補助の表示の文言のキー(「Sim.」を除く)。</summary>
    public static IReadOnlyList<string> Keys { get; } = ["ImportedMarker", "ImportedMarkerNumber"];

    /// <summary>プロファイルごとの補助の表示。取り込みでなければ含めない。</summary>
    public static IReadOnlyDictionary<string, TextPart> Markers(IReadOnlyList<StatsProfile> profiles)
    {
        var result = new Dictionary<string, TextPart>(StringComparer.Ordinal);
        foreach (var group in profiles.GroupBy(p => p.Name, StringComparer.Ordinal))
        {
            var ambiguous = group.Count() > 1;
            var number = 0;
            foreach (var p in group.Where(p => p.Origin != null).OrderBy(p => p.Origin!.ImportedAtUtc).ThenBy(p => p.Id, StringComparer.Ordinal))
            {
                number++;
                result[p.Id] = ambiguous ? new TextPart("ImportedMarkerNumber", number) : new TextPart("ImportedMarker");
            }
        }

        return result;
    }
}
