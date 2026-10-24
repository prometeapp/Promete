using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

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
    /// nonce の長さ (バイト)。
    /// </summary>
    private const int NonceLength = 12;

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
        if (logicalPath is null)
        {
            throw new ArgumentNullException(nameof(logicalPath));
        }

        if (stored is null)
        {
            throw new ArgumentNullException(nameof(stored));
        }

        var path = Encoding.UTF8.GetBytes(logicalPath);
        using var input = new MemoryStream();
        AppendDomain(input, "promete-asset-entry");
        AppendUInt32(input, (uint)path.Length);
        Append(input, path);
        AppendUInt32(input, flags);
        Append(input, stored);
        return HashPrefix(input);
    }

    /// <summary>
    /// 目次の nonce を求めます。
    /// </summary>
    /// <param name="toc">暗号化する直前の目次のバイト列。</param>
    /// <returns>nonce (12 バイト)。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="toc"/> が <see langword="null"/> の場合。</exception>
    public static byte[] ForToc(byte[] toc)
    {
        if (toc is null)
        {
            throw new ArgumentNullException(nameof(toc));
        }

        using var input = new MemoryStream();
        AppendDomain(input, "promete-asset-toc");
        Append(input, toc);
        return HashPrefix(input);
    }

    /// <summary>
    /// ドメインを分ける文字列 (ASCII) と 0x00 を書き込みます。
    /// </summary>
    /// <param name="input">書き込み先。</param>
    /// <param name="domain">ドメインを分ける文字列。</param>
    private static void AppendDomain(MemoryStream input, string domain)
    {
        Append(input, Encoding.ASCII.GetBytes(domain));
        input.WriteByte(0);
    }

    /// <summary>
    /// 32 ビットの符号なし整数をリトルエンディアンの 4 バイトで書き込みます。
    /// </summary>
    /// <param name="input">書き込み先。</param>
    /// <param name="value">書き込む値。</param>
    private static void AppendUInt32(MemoryStream input, uint value)
    {
        input.WriteByte((byte)value);
        input.WriteByte((byte)(value >> 8));
        input.WriteByte((byte)(value >> 16));
        input.WriteByte((byte)(value >> 24));
    }

    /// <summary>
    /// バイト列をそのまま書き込みます。
    /// </summary>
    /// <param name="input">書き込み先。</param>
    /// <param name="bytes">書き込むバイト列。</param>
    private static void Append(MemoryStream input, byte[] bytes)
    {
        input.Write(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// 入力の SHA-256 を計算し、先頭 12 バイトを新しい配列で返します。
    /// </summary>
    /// <param name="input">ハッシュする入力。</param>
    /// <returns>nonce (12 バイト)。</returns>
    private static byte[] HashPrefix(MemoryStream input)
    {
        using var sha = SHA256.Create();
        var digest = sha.ComputeHash(input.ToArray());
        var nonce = new byte[NonceLength];
        Array.Copy(digest, nonce, NonceLength);
        return nonce;
    }
}
