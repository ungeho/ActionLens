// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class GlossaryTests
{
    [Theory]
    [InlineData("Strings.ja.resx")]
    [InlineData("Strings.resx")]
    public void RequiredKeys_ArePresent_AndEveryTermIsExplained(string file)
    {
        var loc = new ResxLocalizer(file);
        Assert.All(GlossaryFormatter.RequiredKeys, key => Assert.NotEmpty(loc.Get(key)));
        var entries = GlossaryFormatter.Entries(loc);
        Assert.Equal(Enum.GetValues<GlossaryTerm>().Length, entries.Count);
        Assert.Equal(entries.Count, entries.Select(e => e.Term).Distinct().Count());

        // 技術的な名称は、どちらの言語でも省略・置換しない。
        Assert.Contains(entries, e => e.Term == "ActionEffect");
        Assert.Contains(entries, e => e.Term == "EffectResult");

        // 短い説明は、詳しい説明より短い。詳しい説明は設定画面に残す。
        Assert.All(Enum.GetValues<GlossaryTerm>(), t =>
            Assert.True(loc.Get($"Glossary.Short.{t}").Length < loc.Get($"Glossary.Text.{t}").Length, t.ToString()));
        Assert.All(Enum.GetValues<GlossaryTerm>(), t => Assert.True(loc.Get($"Glossary.Short.{t}").Length <= (file == "Strings.resx" ? 80 : 40), t.ToString()));
    }

    /// <summary>観測できる通知と、サーバー内部の処理を同じものだと書かない。</summary>
    [Fact]
    public void ObservedNotifications_AreNotEquatedWithInternalProcessing()
    {
        var ja = GlossaryFormatter.Entries(ResxLocalizer.Japanese).ToDictionary(e => e.Term, e => e.Text);
        Assert.Contains("サーバー内部でダメージなどを判定した時刻と同じとは限らない", ja["ActionEffect"]);
        Assert.Contains("ゲーム内部で効果を適用した時刻と同じとは限らない", ja["EffectResult"]);
        Assert.Contains("サーバー内部の処理時間そのものではない", ja["効果適用遅延"]);
        Assert.Contains("内部の仕組みは確認していない", ja["周期"]);
        Assert.Contains("サーバー内部の判定時刻とは限らない", ResxLocalizer.Japanese.Get("Glossary.Short.ActionEffect"));
        Assert.Contains("内部の適用時刻とは限らない", ResxLocalizer.Japanese.Get("Glossary.Short.EffectResult"));

        var en = GlossaryFormatter.Entries(ResxLocalizer.English).ToDictionary(e => e.Term, e => e.Text);
        Assert.Contains("Neither is necessarily when the server judged the damage internally", en["ActionEffect"]);
        Assert.Contains("not necessarily when the game applied the effect internally", en["EffectResult"]);
        Assert.Contains("not the server's internal processing time", en["Application delay"]);

        Assert.Contains("サーバー内部でダメージを判定した時刻や、効果を適用した時刻そのものではありません", ResxLocalizer.Japanese.Get("Glossary.Intro"));
        Assert.Contains("サーバー内部で判定・適用された時刻そのものでもありません", ResxLocalizer.Japanese.Get("Config.DelayDisplayHelp"));
        Assert.DoesNotContain("サーバーが使用を認めた時点", ResxLocalizer.Japanese.Get("Defense.OnUseNote"));
    }

    /// <summary>
    /// ACT ログの時刻(サーバーが通知に付けたとみられる時刻)と、ActionLens の計測(この PC の時計)を混同しない。
    /// 効果適用遅延と防御効果の時刻は ACT ログ、入力から ActionEffect までは ActionLens の計測。
    /// </summary>
    [Fact]
    public void TheTwoClocks_AreDistinguished()
    {
        var loc = ResxLocalizer.Japanese;
        Assert.Contains("時刻には2つの時計があります", loc.Get("Glossary.Intro"));
        Assert.Contains("このPCで受け取った時刻ではない", loc.Get("Glossary.Text.ActLog"));
        Assert.Contains("このPCの時計(Stopwatch)", loc.Get("Glossary.Text.ActionLensMeasurement"));
        Assert.StartsWith("ACTログ上の", loc.Get("Glossary.Text.ApplicationDelay"));
        Assert.StartsWith("ACTログ上の", loc.Get("Config.DelayDisplayHelp"));
        Assert.Contains("このPCで受け取った時刻でも", loc.Get("Config.DelayDisplayHelp"));
        Assert.StartsWith("ACTログ上の", loc.Get("Delay.Definition"));
        Assert.StartsWith("ACTログ上のActionEffectの時刻から", loc.Get("Defense.DelayedNote"));
        Assert.Contains("(ACTログ上の時刻の差)", loc.Get("Defense.DamageDelay"));
        Assert.Contains("(ActionLensの計測。", loc.Get("Defense.OnUseNote"));
        Assert.Contains("(ActionLensの計測。", loc.Get("Defense.DelayedNote"));
        Assert.Contains("目安はActionLensの計測による入力からの時間", loc.Get("CountdownAim.Difference"));
        Assert.Contains("このPCの時計で記録する", loc.Get("Timing.Notice"));

        // ACT ログ由来の値を「受信」「到着」と書かない。
        foreach (var key in new[] { "Config.DelayDisplayHelp", "Defense.DelayedNote", "Defense.DamageDelay", "Defense.ResultArrival", "Defense.ResultSame",
            "CountdownAim.Difference", "Glossary.Text.ApplicationDelay", "Glossary.Short.ApplicationDelay" })
        {
            Assert.DoesNotContain("受信", loc.Get(key));
            Assert.DoesNotContain("到着", loc.Get(key));
            Assert.DoesNotContain("receiving the", ResxLocalizer.English.Get(key));
            Assert.DoesNotContain("arrives", ResxLocalizer.English.Get(key));
        }
    }

    [Fact]
    public void Normal_AddsNothing()
    {
        string[] lines = ["効果適用遅延: 約1.07秒", "ActionEffect と EffectResult"];
        Assert.Empty(GlossaryFormatter.Format(TooltipDisplayMode.Normal, lines, ResxLocalizer.Japanese));
    }

    [Fact]
    public void Detailed_ShowsShortExplanations_OnlyForTheTermsThatAppear_InAFixedOrder()
    {
        string[] lines =
        [
            "EffectResultの時刻: 約0.62秒後(ACTログ上)",
            "使用成立時は、このアクションのActionEffect(アクションの結果の通知)の時点。押してから約0.03〜0.11秒後(ActionLensの計測。)",
        ];
        var added = GlossaryFormatter.Format(TooltipDisplayMode.Detailed, lines, ResxLocalizer.Japanese);
        Assert.Equal(
            [
                "用語",
                " ・ActionEffect: アクションの結果の通知(サーバー内部の判定時刻とは限らない)",
                " ・EffectResult: HP・状態の反映の通知(内部の適用時刻とは限らない)",
                " ・使用成立時: 自分のアクションのActionEffectの時点",
                " ・ACTログ: ACTが保存した通知の記録(時刻はサーバーが付けたとみられる)",
                " ・ActionLensの計測: このPCの時計で記録した時刻",
            ],
            TooltipRow.ToPlain(added));

        // 用語の行は1つのまとまりとして、用語と説明の位置をそろえる。
        Assert.All(added.Skip(1), l => Assert.True(TooltipRow.TryParse(l, out var group, out _, out _) && group == "glossary"));
        Assert.Equal(added, GlossaryFormatter.Format(TooltipDisplayMode.Developer, lines, ResxLocalizer.Japanese));
        Assert.Empty(GlossaryFormatter.Format(TooltipDisplayMode.Detailed, ["範囲: 円形・半径5m"], ResxLocalizer.Japanese));
    }

    [Fact]
    public void English_MatchesItsOwnWording()
    {
        string[] lines = ["Application delay: about 1.07s", "1 server cycles: 3 records (one cycle is about 44ms)", "Average potency per GCD"];
        var added = GlossaryFormatter.Find(lines, ResxLocalizer.English);
        Assert.Equal([GlossaryTerm.ApplicationDelay, GlossaryTerm.ServerCycle, GlossaryTerm.GlobalCooldown], added);
        var formatted = TooltipRow.ToPlain(GlossaryFormatter.Format(TooltipDisplayMode.Detailed, lines, ResxLocalizer.English));
        Assert.Equal("Terms", formatted[0]);
        Assert.Equal(" ・Application delay: ActionEffect to EffectResult time difference in ACT logs", formatted[1]);
    }
}
