// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

using System.Text;
using ActionLens.Core.Tooltip;

namespace ActionLens.Core.Tests;

public class DescriptionPatcherTests
{
    // SeString のマクロ(0x02 ... 0x03)を含む説明文。色指定(ColorType 0x48)・改行(0x10)・日本語を含む。
    private static readonly byte[] NewLine = [0x02, 0x10, 0x01, 0x03];
    private static readonly byte[] ColorPush = [0x02, 0x48, 0x04, 0xF2, 0x01, 0xF8, 0x03];
    private static readonly byte[] ColorPop = [0x02, 0x48, 0x02, 0xEC, 0x03];

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    private static readonly byte[] GlareDescription =
        Concat(Utf8("対象に無属性魔法攻撃。　"), ColorPush, Utf8("威力："), ColorPop, Utf8("350"));

    private static readonly byte[] HolyDescription =
        Concat(Utf8("自身の周囲の敵に無属性範囲魔法攻撃。"), NewLine, ColorPush, Utf8("威力："), ColorPop, Utf8("150"));

    private static readonly byte[] BlockA = Concat(NewLine, NewLine, Utf8("ActionLens"), NewLine, Utf8("Action ID: 25859"));
    private static readonly byte[] BlockB = Concat(NewLine, NewLine, Utf8("ActionLens"), NewLine, Utf8("Action ID: 25860"));
    private static readonly byte[] BlockA_Lv80 = Concat(NewLine, NewLine, Utf8("ActionLens"), NewLine, Utf8("Level: 80"));

    [Fact]
    public void Apply_AppendsBlock_AndKeepsOriginalBytes()
    {
        var patcher = new DescriptionPatcher();

        var written = patcher.Apply(GlareDescription, BlockA);

        Assert.NotNull(written);
        Assert.Equal(Concat(GlareDescription, BlockA), written);
        Assert.True(written.AsSpan(0, GlareDescription.Length).SequenceEqual(GlareDescription));
    }

    [Fact]
    public void Apply_OnOwnOutput_DoesNotAppendTwice()
    {
        var patcher = new DescriptionPatcher();
        var written = patcher.Apply(GlareDescription, BlockA)!;

        // ゲームが説明文を書き直さず、前回の値のまま再び RequestedUpdate が来た場合。
        var second = patcher.Apply(written, BlockA);
        var third = patcher.Apply(written, BlockA);

        Assert.Null(second);
        Assert.Null(third);
    }

    [Fact]
    public void Apply_WhenGameWritesAnotherAction_DoesNotLeavePreviousBlock()
    {
        var patcher = new DescriptionPatcher();
        patcher.Apply(GlareDescription, BlockA);

        var written = patcher.Apply(HolyDescription, BlockB);

        Assert.Equal(Concat(HolyDescription, BlockB), written);
    }

    [Fact]
    public void Apply_WhenSameActionBlockChanges_ReplacesInsteadOfAccumulating()
    {
        // レベルシンク等で、同じアクションの補足内容だけが変わった場合。
        var patcher = new DescriptionPatcher();
        var first = patcher.Apply(GlareDescription, BlockA)!;

        var second = patcher.Apply(first, BlockA_Lv80);

        Assert.Equal(Concat(GlareDescription, BlockA_Lv80), second);
    }

    [Fact]
    public void Apply_WithNullBlock_RestoresOriginal()
    {
        // 設定 OFF やプラグインの無効化。
        var patcher = new DescriptionPatcher();
        var written = patcher.Apply(GlareDescription, BlockA)!;

        var restored = patcher.Apply(written, null);

        Assert.Equal(GlareDescription, restored);
    }

    [Fact]
    public void Apply_WithNullBlock_OnUntouchedText_DoesNotWrite()
    {
        var patcher = new DescriptionPatcher();

        Assert.Null(patcher.Apply(GlareDescription, null));
    }

    [Fact]
    public void Apply_AfterRestore_DoesNotTreatGameTextAsOwn()
    {
        var patcher = new DescriptionPatcher();
        var written = patcher.Apply(GlareDescription, BlockA)!;
        patcher.Apply(written, null);

        // 復元後に、偶然同じ内容の文字列が来ても、元の文として扱う。
        Assert.Null(patcher.Apply(written, null));
    }

    [Fact]
    public void Apply_WhenAnotherPluginAppendedAfterBlock_KeepsTheirText()
    {
        var patcher = new DescriptionPatcher();
        var written = patcher.Apply(GlareDescription, BlockA)!;
        var other = Concat(NewLine, Utf8("Other plugin"));

        var result = patcher.Apply(Concat(written, other), BlockA);

        // ActionLens のブロックだけを取り除いてから末尾に付け直す。他プラグインの文は残る。
        Assert.Equal(Concat(GlareDescription, other, BlockA), result);
    }

    [Fact]
    public void Apply_WhenAnotherPluginAppendedAfterBlock_AndDisabled_RemovesOnlyOwnBlock()
    {
        var patcher = new DescriptionPatcher();
        var written = patcher.Apply(GlareDescription, BlockA)!;
        var other = Concat(NewLine, Utf8("Other plugin"));

        var result = patcher.Apply(Concat(written, other), null);

        Assert.Equal(Concat(GlareDescription, other), result);
    }

    [Fact]
    public void Apply_WithEmptyDescription_AppendsBlock()
    {
        var patcher = new DescriptionPatcher();

        Assert.Equal(BlockA, patcher.Apply([], BlockA));
    }
}
