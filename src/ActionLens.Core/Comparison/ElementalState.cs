// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text.RegularExpressions;

namespace ActionLens.Core.Comparison;

/// <summary>魔法の属性。英語の説明文の「Deals fire damage」から読む。</summary>
public enum SpellAspect
{
    Fire,
    Ice,
    Lightning,
    Unaspected,
}

/// <summary>特性1つが決める、スタック数1つ分の補正。上位の特性を習得しても、少ないスタック数のときの補正は下位の特性の値のまま。</summary>
public sealed record ElementalStateLevel
{
    /// <summary>特性の習得レベル。</summary>
    public required int Level { get; init; }

    /// <summary>出典の特性(Trait シートの ID)。</summary>
    public required uint Trait { get; init; }

    /// <summary>スタック数。この特性を習得したレベルでの最大。</summary>
    public required int Stacks { get; init; }

    /// <summary>火属性魔法の威力に掛ける値。</summary>
    public required decimal Fire { get; init; }

    /// <summary>氷属性魔法の威力に掛ける値。</summary>
    public required decimal Ice { get; init; }

    /// <summary>詠唱時間が半分になる属性。なければ null。</summary>
    public SpellAspect? HalvedCast { get; init; }

    /// <summary>雷属性と無属性は、特性の説明文に補正がないので 1。</summary>
    public decimal Factor(SpellAspect aspect) => aspect switch
    {
        SpellAspect.Fire => Fire,
        SpellAspect.Ice => Ice,
        _ => 1m,
    };
}

/// <summary>黒魔道士の属性状態(アストラルファイア、アンブラルブリザード)。威力と詠唱時間の補正を、レベルごとに持つ。</summary>
public sealed record ElementalState
{
    /// <summary>翻訳キー(Perf.Relative.State.{id})に使う。</summary>
    public required string Id { get; init; }

    /// <summary>英語の説明文での名前。発動条件との照合に使う。</summary>
    public required string Text { get; init; }

    public required int Job { get; init; }

    /// <summary>習得レベルの低い順。</summary>
    public required IReadOnlyList<ElementalStateLevel> Levels { get; init; }

    /// <summary>どちらの属性状態でも、すべてのダメージに同じ割合で掛かる特性(エノキアン)と、その習得レベル。比では相殺される。</summary>
    public required uint SharedTrait { get; init; }

    public required int SharedLevel { get; init; }

    /// <summary>補正の出典。</summary>
    public required string Evidence { get; init; }

    /// <summary>有効レベルで取り得るスタック数ごとの補正(少ない順。最後が最大)。習得していない特性のスタック数は含めない。</summary>
    public IReadOnlyList<ElementalStateLevel> Available(int level) => [.. Levels.Where(l => l.Level <= level)];

    /// <summary>有効レベルでの最大スタックの補正。</summary>
    public ElementalStateLevel? At(int level) => Available(level).LastOrDefault();
}

/// <summary>特性で詠唱時間がなくなる技(ファウル)。シートの詠唱時間は変わらないので、データで持つ。</summary>
public sealed record InstantCastTrait
{
    public required int Level { get; init; }

    public required uint Trait { get; init; }
}

/// <summary>属性状態の中での比較の、補正と行動時間の内訳。</summary>
/// <param name="ActionFactor">比べる技の威力に掛けた値。</param>
/// <param name="ActionCastSeconds">比べる技の詠唱時間(秒、シートの値に補正を掛けたもの)。</param>
/// <param name="ActionCastHalved">反対属性の詠唱時間短縮を受けたか。</param>
/// <param name="BaselineRaw">基準1回の、補正を掛ける前の合計。</param>
/// <param name="SharedTrait">このレベルで習得している、相殺される特性。なければ null。</param>
public sealed record RelativeStateInfo(
    string Id, int Stacks, uint Trait, SpellAspect ActionAspect, decimal ActionFactor, decimal ActionCastSeconds, bool ActionCastHalved,
    SpellAspect BaselineAspect, decimal BaselineFactor, decimal BaselineCastSeconds, LinearTotal BaselineRaw, uint? SharedTrait);

/// <summary>説明文から、属性と、発動に必要な属性状態を読む。</summary>
public static partial class SpellAspects
{
    public static SpellAspect? Of(string englishDescription) =>
        AspectText().Match(englishDescription) is { Success: true } m && Enum.TryParse<SpellAspect>(m.Groups["a"].Value, true, out var aspect) ? aspect : null;

    /// <summary>発動に必要な属性状態の名前。どちらでもよい技と、条件のない技では null。</summary>
    public static string? RequiredState(string englishDescription) =>
        RequiredText().Match(englishDescription) is { Success: true } m ? m.Groups["s"].Value : null;

    [GeneratedRegex(@"\bDeals (?<a>[a-z]+) damage\b")]
    private static partial Regex AspectText();

    [GeneratedRegex(@"Can only be executed while under the effect of (?<s>Astral Fire|Umbral Ice)(?! or )")]
    private static partial Regex RequiredText();
}
