// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

/// <summary>
/// Tooltip の整列(B 方式: 測った文字幅に合わせて空白を入れる)。
/// ゲームのフォントの代わりに、文字ごとに幅の違う仮の字幅で測る。実際の描画はゲーム内で確かめる。
/// </summary>
public class TooltipAlignerTests
{
    /// <summary>
    /// 仮の字幅。全角12、数字8、空白3、「.」「:」「i」など4、ほかの半角7。
    /// 空白で作れない幅(数字8)があり、英字は文字ごとに幅が違う、という性質だけを持たせる。
    /// </summary>
    private sealed class FakeMeasurer(double scale = 1) : ITextMeasurer
    {
        public int Calls { get; private set; }

        public int Measure(string text)
        {
            Calls++;
            return (int)Math.Round(text.Sum(Width) * scale);
        }

        public static double Width(char c) => c switch
        {
            ' ' => 3,
            >= '0' and <= '9' => 8,
            '.' or ':' or 'i' or 'l' or '(' or ')' => 4,
            >= '\u2E80' => 12,
            _ => 7,
        };
    }

    private static TooltipAlignmentResult Layout(IReadOnlyList<string> lines, ITextMeasurer? measurer = null, int maxWidth = 340, string bullet = "・") =>
        TooltipAligner.Layout(lines, measurer ?? new FakeMeasurer(), new TooltipAlignmentOptions(bullet, maxWidth));

    private static int Width(string text, double scale = 1) => new FakeMeasurer(scale).Measure(text);

    /// <summary>値の開始位置(コロンと空白の直後)。</summary>
    private static int ValueStart(string line, double scale = 1) => Width(line[..(line.IndexOf(": ", StringComparison.Ordinal) + 2)], scale);

    [Fact]
    public void Colons_AreAligned_WithinEachGroup_NotAcrossGroups()
    {
        var result = Layout(
        [
            "直接回復量",
            TooltipRow.Item("a", "通常", "31.17k ± 0.94k"),
            TooltipRow.Item("a", "クリティカル", "50.02k ± 1.51k"),
            "移動(使用から)",
            TooltipRow.Item("b", "開始", "約0.72秒"),
            TooltipRow.Item("b", "完了", "約1.09秒"),
            TooltipRow.Item("b", "移動先", "対象のタゲサ外縁から約0.5m手前"),
        ]);

        Assert.Equal(7, result.Lines.Count);
        Assert.Equal((2, 5, 0), (result.Groups, result.Rows, result.WrappedRows));
        Assert.Equal("直接回復量", result.Lines[0]);
        Assert.StartsWith(" ・通常 ", result.Lines[1], StringComparison.Ordinal);
        Assert.StartsWith(" ・クリティカル: ", result.Lines[2], StringComparison.Ordinal);

        // 空白は3刻みなので、ずれは空白1つの幅の半分まで。
        var hp = new[] { result.Lines[1], result.Lines[2] }.Select(l => ValueStart(l)).ToList();
        var move = result.Lines.Skip(4).Select(l => ValueStart(l)).ToList();
        Assert.True(hp.Max() - hp.Min() <= 3, string.Join(",", hp));
        Assert.True(move.Max() - move.Min() <= 3, string.Join(",", move));

        // 移動のまとまりは、HP換算の長い項目名「クリティカル」に合わせない。
        Assert.True(move.Max() < hp.Min() - 20, $"{move.Max()} / {hp.Min()}");
        Assert.True(result.MaxSpread <= 3);
        Assert.Equal(3, result.SpaceWidth);
    }

    [Fact]
    public void AdjacentGroups_WithDifferentNames_AreAlignedSeparately()
    {
        var result = Layout(
        [
            TooltipRow.Item("rows", "1体", "150"),
            TooltipRow.Item("rows", "2体", "300"),
            TooltipRow.Item("info", "同威力になる対象数", "なし(16体まで)"),
            TooltipRow.Item("info", "計算", "150×対象数 対 350"),
        ]);

        Assert.Equal(2, result.Groups);
        Assert.Equal(" ・1体: 150", result.Lines[0]);
        Assert.Equal(" ・2体: 300", result.Lines[1]);
        Assert.True(Math.Abs(ValueStart(result.Lines[2]) - ValueStart(result.Lines[3])) <= 3);
    }

    [Fact]
    public void Cells_StartAtTheSamePosition_AndRightAlignedCellsEndTogether()
    {
        var result = Layout(
        [
            TooltipRow.Item("t", "回復発動0回、残り5スタック", TooltipRow.Right("1000"), TooltipRow.Right("77.92k ± 2.34k")),
            TooltipRow.Item("t", "回復発動2回、残り3スタック", TooltipRow.Right("1400"), TooltipRow.Right("109.08k ± 3.28k")),
            TooltipRow.Item("t", "単体", TooltipRow.Right("340"), "÷ 2GCD", "= 170/体"),
            TooltipRow.Item("t", "範囲", TooltipRow.Right("1010"), "÷ 3GCD", "= 336.67"),
        ]);

        // 右揃えの値は、終わりの位置がそろう(数字8に対して空白3なので、1行あたり最大1.5のずれ)。
        int End(string line, string cell) => Width(line[..(line.IndexOf(cell, StringComparison.Ordinal) + cell.Length)]);
        Assert.True(Math.Abs(End(result.Lines[0], "77.92k ± 2.34k") - End(result.Lines[1], "109.08k ± 3.28k")) <= 3);
        Assert.True(Math.Abs(End(result.Lines[2], "340") - End(result.Lines[3], "1010")) <= 3);

        // 右揃えでない値は、開始位置がそろう。
        int Start(string line, string cell) => Width(line[..line.IndexOf(cell, StringComparison.Ordinal)]);
        Assert.True(Math.Abs(Start(result.Lines[2], "÷") - Start(result.Lines[3], "÷")) <= 3);
        Assert.True(Math.Abs(Start(result.Lines[2], "=") - Start(result.Lines[3], "=")) <= 3);
        Assert.True(result.MaxSpread <= 3, $"{result.MaxSpread}");
    }

    /// <summary>フォントの大きさ(UI 倍率)が変わると空白の幅の比も変わるが、測り直すので、ずれは空白1つの幅の半分のまま。</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    [InlineData(0.86)]
    public void Spread_StaysWithinHalfASpace_AtOtherFontSizes(double scale)
    {
        var measurer = new FakeMeasurer(scale);
        string[] labels = ["Normal", "Critical", "Application delay", "When the use is accepted", "移動先", "クリティカル(バリア合計)"];
        var result = Layout([.. labels.Select(l => TooltipRow.Item("g", l, "123.45"))], measurer, maxWidth: (int)(340 * scale));

        var starts = result.Lines.Select(l => ValueStart(l, scale)).ToList();
        var space = Width("x" + new string(' ', 8) + "x", scale) - Width("xx", scale);
        Assert.True(starts.Max() - starts.Min() <= Math.Ceiling(space / 8.0) + 1, $"{string.Join(",", starts)} space={space / 8.0}");
        Assert.Equal(result.MaxSpread, starts.Max() - starts.Min());
    }

    [Fact]
    public void LongRows_WrapAtTheValueStart_AndKeepNumbersTogether()
    {
        var value = "1回あたり8.86k ± 0.27k、8回合計70.89k ± 2.14k、さらに長い説明が続いて1行に収まらない";
        var result = Layout([TooltipRow.Item("g", "通常", value), TooltipRow.Item("g", "クリティカル", "1回あたり14.22k ± 0.43k")], maxWidth: 260);

        Assert.Equal(1, result.WrappedRows);
        var wrapped = result.Lines.Take(result.Lines.Count - 1).ToList();
        Assert.True(wrapped.Count >= 2);
        Assert.All(wrapped, l => Assert.True(Width(l) <= 260, l));

        // 折り返した行は、値の開始位置に字下げする(空白の刻みの半分まで)。
        var start = ValueStart(wrapped[0]);
        Assert.All(wrapped.Skip(1), l =>
        {
            var indent = l.Length - l.TrimStart(' ').Length;
            Assert.True(Math.Abs((indent * 3) - start) <= 2, $"{indent * 3} / {start}");
        });
        Assert.True(result.MaxWrapError <= 2);

        // 文字は失わない。「±」の前後、数値と単位は分けない。
        Assert.Equal(value, string.Concat(wrapped.Select((l, i) => i == 0 ? l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..] : l.TrimStart(' '))).Replace(" ±", " ±"));
        Assert.DoesNotContain(wrapped, l => l.EndsWith('±') || l.TrimStart(' ').StartsWith('±') || l.TrimStart(' ').StartsWith('k') || l.TrimStart(' ').StartsWith('秒'));
    }

    [Fact]
    public void LongLabels_LeaveTooLittleRoom_SoWrappedLinesIndentAfterTheBullet()
    {
        var result = Layout(
        [
            TooltipRow.Item("g", "When the use is accepted by the server", "the moment of your action's ActionEffect, which is a notification"),
            TooltipRow.Item("g", "ACT log", "x"),
        ]);

        var lines = result.Lines.TakeWhile(l => !l.StartsWith(" ・ACT", StringComparison.Ordinal)).ToList();
        Assert.True(lines.Count >= 2);
        Assert.True(ValueStart(lines[0]) > 170);
        // 中点の後(字下げ3+中点12 = 空白5つ)で字下げする。値の開始位置(170超)までは下げない。
        Assert.All(lines.Skip(1), l => Assert.Equal(5, l.Length - l.TrimStart(' ').Length));
    }

    [Theory]
    [InlineData("31.17k ± 0.94k", new[] { "31.17k ± 0.94k" })]
    [InlineData("約0.72秒、対象", new[] { "約", "0.72秒、", "対", "象" })]
    [InlineData("回復力1000(内訳)", new[] { "回", "復", "力", "1000(内", "訳)" })]
    [InlineData("about 0.5m short", new[] { "about", "0.5m", "short" })]
    public void Tokenize_BreaksOnlyWhereAllowed(string text, string[] words) =>
        Assert.Equal(words, TooltipAligner.Tokenize(text).Select(t => t.Word.Trim()));

    [Fact]
    public void LinesWithoutItems_AreReturnedUnchanged_WithoutMeasuring()
    {
        var measurer = new FakeMeasurer();
        string[] lines = ["範囲: 円形・半径5m", "効果適用遅延: 約1.07秒", string.Empty];
        var result = Layout(lines, measurer);

        Assert.Equal(lines, result.Lines);
        Assert.Equal(0, measurer.Calls);
    }

    [Fact]
    public void SameText_IsMeasuredOnce()
    {
        var measurer = new FakeMeasurer();
        var rows = Enumerable.Range(0, 50).Select(i => TooltipRow.Item("g", "通常", "31.17k ± 0.94k")).ToList();
        var result = Layout(rows, measurer);

        Assert.Equal(50, result.Lines.Count);
        Assert.True(measurer.Calls < 10, $"{measurer.Calls}");
    }

    [Fact]
    public void ZeroWidthSpace_FallsBackToPlainRows()
    {
        var zero = new ZeroMeasurer();
        var result = Layout([TooltipRow.Item("g", "通常", "1"), TooltipRow.Item("g", "クリティカル", "2")], zero);
        Assert.Equal([" ・通常: 1", " ・クリティカル: 2"], result.Lines);
    }

    [Fact]
    public void Plain_UsesTheBulletOfTheLanguage()
    {
        string[] lines = ["Terms", TooltipRow.Item("g", "ActionEffect", "the result notification", TooltipRow.Right("1"))];
        Assert.Equal(["Terms", " •ActionEffect: the result notification  1"], TooltipAligner.Plain(lines, "•"));
        Assert.Equal(" •ActionEffect", Layout(lines, bullet: "•").Lines[1][..14]);
    }

    [Fact]
    public void Group_KeepsASingleItemAsAPlainLine_WhenAskedTo()
    {
        Assert.Equal(["効果適用遅延: 約1.07秒"], TooltipRow.Group("時刻", [TooltipRow.Split("g", "効果適用遅延: 約1.07秒")], minimum: 2));
        Assert.Equal("時刻", TooltipRow.Group("時刻", [TooltipRow.Item("g", "a", "1"), TooltipRow.Item("g", "b", "2")], minimum: 2)[0]);
        Assert.Empty(TooltipRow.Group("時刻", []));
        Assert.Equal("区切りのない文", TooltipRow.Split("g", "区切りのない文"));
    }

    [Fact]
    public void Keys_ArePresent_InBothLanguages()
    {
        Assert.All(TooltipAligner.RequiredKeys, key => Assert.NotEmpty(ResxLocalizer.Japanese.Get(key)));
        Assert.All(TooltipAligner.RequiredKeys, key => Assert.NotEmpty(ResxLocalizer.English.Get(key)));
        Assert.Equal("・", ResxLocalizer.Japanese.Get(TooltipAligner.KeyBullet));
        Assert.Equal("•", ResxLocalizer.English.Get(TooltipAligner.KeyBullet));
    }

    /// <summary>
    /// 離さない印の付いた空白では折り返さず、表示では普通の空白に戻す。折り返さない行の幅と位置は、普通の空白と同じ。
    /// </summary>
    [Fact]
    public void NoBreakSpace_KeepsPairsTogether()
    {
        var pairs = Enumerable.Range(1, 8).Select(n => $"{n}体 {n}.00").ToList();
        string Row(Func<string, string> cell) => TooltipRow.Item("g", "倍率", string.Join("、", pairs.Select(cell)));
        for (var width = 120; width <= 400; width += 7)
        {
            var kept = Layout([Row(TooltipRow.Unbroken)], maxWidth: width).Lines;
            Assert.All(pairs, p => Assert.Contains(kept, l => l.Contains(p, StringComparison.Ordinal)));
            Assert.DoesNotContain(kept, l => l.Contains(TooltipRow.NoBreakSpace));
        }

        Assert.Equal(Layout([Row(p => p)], maxWidth: 5000).Lines, Layout([Row(TooltipRow.Unbroken)], maxWidth: 5000).Lines);
        Assert.Equal(TooltipRow.ToPlain(Row(p => p)), TooltipRow.ToPlain(Row(TooltipRow.Unbroken)));
        Assert.Equal(TooltipRow.ToMarkdown(Row(p => p)), TooltipRow.ToMarkdown(Row(TooltipRow.Unbroken)));
        Assert.Equal(TooltipRow.Unbullet(Row(p => p)), TooltipRow.Unbullet(Row(TooltipRow.Unbroken)));
    }

    private sealed class ZeroMeasurer : ITextMeasurer
    {
        public int Measure(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal).Length * 10;
    }
}
