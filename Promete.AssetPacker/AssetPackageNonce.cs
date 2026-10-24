using System;

namespace Promete.AssetPacker;

/// <summary>
/// 難読化したアセットパッケージの nonce (12 バイト) を決めます。nonce は SHA-256 の先頭 12 バイトです。
/// </summary>
/// <remarks>
/// <para>
/// nonce を入力のハッシュから決めるのは、同じ入力から同じパッケージを作る (再現可能なビルドとインクリメンタルビルド) ためです。
/// 同じ鍵と nonce で別の平文を暗号化すると平文の XOR が漏れますが、ハッシュの入力に暗号化する平文そのものを含めるので、
/// nonce が同じになるのは、平文 (と、パスやフラグ) が同じときだけです。
/// </para>
/// <para>ハッシュの入力 (数値はリトルエンディアン):</para>
/// <list type="bullet">
/// <item>エントリ: ASCII の <c>"promete-asset-entry"</c>、0x00、パスの UTF-8 のバイト数 (u32)、パスの UTF-8、エントリのフラグ (u32。暗号化のフラグを含む、目次に書く値)、
/// 暗号化する直前のバイト列 (圧縮したエントリは圧縮後のもの)。</item>
/// <item>目次: ASCII の <c>"promete-asset-toc"</c>、0x00、暗号化する直前の目次のバイト列 (各エントリの nonce を含む)。</item>
/// </list>
/// <para>
/// 先頭の文字列は、目次とエントリの入力が偶然同じバイト列になって nonce が重なるのを防ぐためのものです。
/// 元のファイルではなく圧縮後のバイト列を使うのは、Deflate の出力が実行環境で変わりうるためです (元のファイルから決めると、同じ nonce で別の平文を暗号化しうる)。
/// </para>
/// </remarks>
internal static class AssetPackageNonce
{
    /// <summary>
    /// エントリの nonce を求めます。
    /// </summary>
    /// <param name="logicalPath">正規化した論理パス。</param>
    /// <param name="flags">目次に書くエントリのフラグ (暗号化のフラグを含む)。</param>
    /// <param name="stored">暗号化する直前のバイト列 (圧縮したエントリは圧縮後のもの)。</param>
    /// <returns>nonce (12 バイト)。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="logicalPath"/> または <paramref name="stored"/> が <see langword="null"/> の場合。</exception>
    public static byte[] ForEntry(string logicalPath, uint flags, byte[] stored)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// 目次の nonce を求めます。
    /// </summary>
    /// <param name="toc">暗号化する直前の目次のバイト列。</param>
    /// <returns>nonce (12 バイト)。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="toc"/> が <see langword="null"/> の場合。</exception>
    public static byte[] ForToc(byte[] toc)
    {
        throw new NotImplementedException();
    }
}
