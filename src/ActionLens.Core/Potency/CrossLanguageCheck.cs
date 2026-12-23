// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Text.RegularExpressions;
using ActionLens.Core.Text;

namespace ActionLens.Core.Potency;

/// <summary>
/// 英語の説明文から得た結果を、日本語の説明文の数値と照合する。
/// 日本語側は計算に使わないので、独立した確認材料になる。
/// </summary>
public static partial class CrossLanguageCheck
{
    /// <summary>食い違いの一覧。空なら、威力・回復力・減衰の数値がすべて一致している。</summary>
    public static IReadOnlyList<string> Compare(PotencyProfile profile, string japaneseMacroDescription)
    {
        var text = DescriptionMacroEvaluator.Evaluate(japaneseMacroDescription, profile.ClassJobId, profile.Level).Text
            .Replace('%', '％');
        var mismatches = new List<string>();

        Check("威力", Values(DamageRegex(), text), Parsed(c => c.Kind is PotencyKind.Damage or PotencyKind.DamageOverTime, c => c.Value));
        Check("回復力", Values(HealRegex(), text), Parsed(
            c => c.Kind is PotencyKind.Heal or PotencyKind.HealOverTime || c.BarrierBasis == BarrierBasis.EquivalentPotency, c => c.Value));
        Check(
            "残存割合(%)",
            FalloffRegex().Matches(text).Select(m => FalloffParser.Parse(m.Value)).OfType<FalloffExpression>().Select(f => (int)(f.RemainingRatio * 100)).ToHashSet(),
            Parsed(c => c.Falloff != null, c => (int)(c.Falloff!.RemainingRatio * 100)));
        return mismatches;

        // 別のアクションの効果で回数が変わる値(乱れ撃ちなど)は、その効果の説明文から加えたもので、この説明文の数値ではない。
        HashSet<int> Parsed(Func<PotencyComponent, bool> filter, Func<PotencyComponent, int> value) =>
            profile.Components.Where(c => c.GrantedByActionId == null).Where(filter).Select(value).ToHashSet();

        void Check(string name, HashSet<int> japanese, HashSet<int> english)
        {
            if (!japanese.SetEquals(english))
            {
                mismatches.Add($"{name}: ja=[{string.Join(",", japanese.Order())}] en=[{string.Join(",", english.Order())}]");
            }
        }
    }

    private static HashSet<int> Values(Regex regex, string text) => regex.Matches(text)
        .SelectMany(m => m.Groups["v"].Captures)
        .Select(c => int.Parse(c.Value.Replace(",", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture))
        .ToHashSet();

    [GeneratedRegex(@"威力(?:[:：]|が)?\s*(?:最大)?(?<v>\d[\d,]*)(?![\d,]*％)(?:[～~](?<v>\d[\d,]*))?")]
    private static partial Regex DamageRegex();

    [GeneratedRegex(@"回復力(?:[:：]|が)?\s*(?:最大)?(?<v>\d[\d,]*)(?![\d,]*％)(?:[～~](?<v>\d[\d,]*))?")]
    private static partial Regex HealRegex();

    [GeneratedRegex(@"2体目以降の対象への威力は[^。\n]*")]
    private static partial Regex FalloffRegex();
}
