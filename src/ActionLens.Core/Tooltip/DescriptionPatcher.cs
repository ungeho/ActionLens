// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace ActionLens.Core.Tooltip;

/// <summary>
/// Tooltip の説明文(SeString のバイト列)に、ActionLens の補足ブロックを追記・除去する。
/// </summary>
/// <remarks>
/// <para>
/// ゲームは同じスキルに再びカーソルを合わせたとき、説明文を書き直さないことがある。
/// その場合、前回 ActionLens が書き込んだ文字列がそのまま残っている。
/// 毎回単純に追記すると、同じ情報が繰り返し付く。
/// </para>
/// <para>
/// そこで、前回書き込んだ値・元の値・追記したブロックを記憶しておき、
/// 現在の文字列から「元の説明文」を復元してから追記し直す。
/// 元の説明文のバイト列(色指定・特殊文字を含む)には手を加えない。
/// </para>
/// <para>スレッド安全ではない。ゲームのフレームワークスレッドからのみ呼ぶこと。</para>
/// </remarks>
public sealed class DescriptionPatcher
{
    private byte[]? lastWritten;
    private byte[]? lastOriginal;
    private byte[]? lastBlock;

    /// <summary>
    /// 現在の説明文から、書き込むべき新しい説明文を求める。
    /// </summary>
    /// <param name="current">StringArrayData に入っている現在の説明文(終端の NUL を含まない)。</param>
    /// <param name="block">追記するブロック。null は「補足を表示しない」を意味し、元の説明文に戻す。</param>
    /// <returns>書き込むべき値。書き込む必要がない場合は null。</returns>
    public byte[]? Apply(ReadOnlySpan<byte> current, byte[]? block)
    {
        var original = RecoverOriginal(current);

        if (block is null || block.Length == 0)
        {
            Reset();
            return current.SequenceEqual(original) ? null : original;
        }

        var desired = new byte[original.Length + block.Length];
        original.CopyTo(desired, 0);
        block.CopyTo(desired, original.Length);

        lastOriginal = original;
        lastBlock = block;
        lastWritten = desired;

        return current.SequenceEqual(desired) ? null : desired;
    }

    /// <summary>記憶している状態を破棄する。</summary>
    public void Reset()
    {
        lastWritten = null;
        lastOriginal = null;
        lastBlock = null;
    }

    /// <summary>
    /// 現在の文字列から、ActionLens が追記する前の説明文を求める。
    /// </summary>
    internal byte[] RecoverOriginal(ReadOnlySpan<byte> current)
    {
        // 1. 前回書き込んだ値がそのまま残っている(ゲームが説明文を書き直していない)。
        if (lastWritten is not null && lastOriginal is not null && current.SequenceEqual(lastWritten))
        {
            return lastOriginal;
        }

        // 2. 前回のブロックが含まれている(他のプラグインが、ActionLens の後ろにさらに追記した等)。
        //    ActionLens のブロックだけを取り除き、他の部分は保持する。
        if (lastBlock is not null)
        {
            var index = current.IndexOf(lastBlock);
            if (index >= 0)
            {
                var result = new byte[current.Length - lastBlock.Length];
                current[..index].CopyTo(result);
                current[(index + lastBlock.Length)..].CopyTo(result.AsSpan(index));
                return result;
            }
        }

        // 3. ゲームが新しい説明文を書き込んだ。
        return current.ToArray();
    }
}
