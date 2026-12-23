// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Globalization;
using System.Resources;
using ActionLens.Core.Localization;
using Dalamud.Game;

namespace ActionLens.Localization;

/// <summary>Resources/Strings.resx(英語)と Strings.ja.resx(日本語)から文言を取り出す。</summary>
public sealed class Localizer : ILocalizer
{
    private static readonly CultureInfo Japanese = CultureInfo.GetCultureInfo("ja");
    private static readonly CultureInfo English = CultureInfo.InvariantCulture;

    private readonly ResourceManager resources =
        new("ActionLens.Resources.Strings", typeof(Localizer).Assembly);

    private CultureInfo culture = English;

    /// <summary>表示に使う言語。アクションの正式名称も、この言語のゲームデータから引く。</summary>
    public ClientLanguage DataLanguage => ReferenceEquals(culture, Japanese) ? ClientLanguage.Japanese : ClientLanguage.English;

    /// <summary>設定とゲームのクライアント言語から、使う言語を決める。</summary>
    public void Update(DisplayLanguage setting, ClientLanguage clientLanguage)
    {
        culture = setting switch
        {
            DisplayLanguage.Japanese => Japanese,
            DisplayLanguage.English => English,
            _ => clientLanguage == ClientLanguage.Japanese ? Japanese : English,
        };
    }

    public string Get(string key) => resources.GetString(key, culture) ?? key;
}
