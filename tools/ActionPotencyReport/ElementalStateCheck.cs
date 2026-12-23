// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using ActionLens.Core.Comparison;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;

/// <summary>属性状態の補正のデータを、ゲームの特性の説明文と、Action シートの属性の列に照合する。違いがあれば問題として返す。</summary>
internal static class ElementalStateCheck
{
    public static IEnumerable<string> Run(RelativeRuleSet rules, GameData game, Func<uint, ActionFacts> facts)
    {
        var traits = game.GetExcelSheet<Trait>(Language.English)!;
        var texts = game.GetExcelSheet<TraitTransient>(Language.English)!;
        foreach (var state in rules.States)
        {
            foreach (var level in state.Levels)
            {
                var label = $"属性状態 {state.Id} Lv{level.Level}";
                if (traits.GetRow(level.Trait).Level != level.Level)
                {
                    yield return $"{label}: 特性の習得レベルが違う";
                }

                // 「While under the effect of Astral Fire, ...」から、次の「While under」までが、この状態の補正。
                var text = texts.GetRow(level.Trait).Description.ExtractText().ReplaceLineEndings(" ");
                var section = text.Split("While under the effect of ").FirstOrDefault(s => s.StartsWith(state.Text, StringComparison.Ordinal)) ?? string.Empty;
                foreach (var (aspect, factor) in new[] { ("Fire", level.Fire), ("Ice", level.Ice) })
                {
                    var percent = ((factor - 1) * 100).ToString("0", CultureInfo.InvariantCulture).TrimStart('-');
                    var found = factor switch
                    {
                        1 => !section.Contains($"potency of {aspect} spells", StringComparison.Ordinal) && !section.Contains($"cast time of {aspect} spells is halved and potency", StringComparison.Ordinal),
                        > 1 => section.Contains($"potency of {aspect} spells is increased by {percent}%", StringComparison.Ordinal),
                        _ => section.Contains($"potency of {aspect} spells is reduced by {percent}%", StringComparison.Ordinal)
                            || section.Contains($"cast time of {aspect} spells is halved and potency lowered by {percent}%", StringComparison.Ordinal),
                    };
                    if (!found)
                    {
                        yield return $"{label}: {aspect} の補正 {factor} が、特性の説明文と一致しない";
                    }

                    if (section.Contains($"cast time of {aspect} spells is halved", StringComparison.Ordinal) != (level.HalvedCast?.ToString() == aspect))
                    {
                        yield return $"{label}: {aspect} の詠唱時間短縮が、特性の説明文と一致しない";
                    }
                }
            }

            if (traits.GetRow(state.SharedTrait).Level != state.SharedLevel)
            {
                yield return $"属性状態 {state.Id}: 相殺される特性の習得レベルが違う";
            }
        }

        var actions = game.GetExcelSheet<Lumina.Excel.Sheets.Action>()!;
        foreach (var rule in rules.Rules.Where(r => r.State != null))
        {
            foreach (var id in rule.Baseline.Series.Concat(rule.Actions.SelectMany(a => a.Series)).Distinct())
            {
                var expected = actions.GetRow(id).Aspect switch { 1 => SpellAspect.Fire, 2 => SpellAspect.Ice, 5 => SpellAspect.Lightning, 7 => SpellAspect.Unaspected, _ => (SpellAspect?)null };
                if (expected == null || SpellAspects.Of(facts(id).EnglishDescription) != expected)
                {
                    yield return $"{rule.Id}: 技 {id} の属性が、説明文と Action シートで一致しない";
                }
            }

            foreach (var instant in rule.Actions.Select(a => a.Instant).OfType<InstantCastTrait>())
            {
                if (traits.GetRow(instant.Trait).Level != instant.Level || !texts.GetRow(instant.Trait).Description.ExtractText().Contains("Allows for the immediate casting of", StringComparison.Ordinal))
                {
                    yield return $"{rule.Id}: 詠唱時間をなくす特性 {instant.Trait} が、特性のシートと一致しない";
                }
            }
        }
    }
}
