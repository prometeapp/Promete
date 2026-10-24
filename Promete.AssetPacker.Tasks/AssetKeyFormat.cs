using System;

namespace Promete.AssetPacker.Tasks;

/// <summary>
/// 難読化の鍵 (32 バイト) の文字列表現 (64 文字の 16 進数)、指紋、生成を扱います。
/// </summary>
/// <remarks>
/// netstandard2.0 で動かすため、<c>Span</c> や <c>Convert.FromHexString</c> は使いません。乱数と SHA-256 は
/// <c>System.Security.Cryptography</c> の <c>RandomNumberGenerator</c> と <c>SHA256</c> を使います (どちらも netstandard2.0 にある。ビルド時にだけ動く)。
/// </remarks>
internal static class AssetKeyFormat
{
    /// <summary>
    /// 鍵の大きさ (バイト)。
    /// </summary>
    public const int KeySize = 32;

    /// <summary>
    /// 鍵の文字列を読みます。前後の空白 (改行を含む) は無視し、64 文字の 16 進数 (大文字・小文字は問わない) だけを受け付けます。
    /// </summary>
    /// <param name="text">鍵の文字列。</param>
    /// <param name="key">読んだ鍵 (32 バイト)。失敗した場合は空の配列。</param>
    /// <returns>読めた場合は <see langword="true"/>。<paramref name="text"/> が <see langword="null"/> の場合は <see langword="false"/>。</returns>
    public static bool TryParse(string? text, out byte[] key)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// 鍵を 64 文字の小文字の 16 進数にします。
    /// </summary>
    /// <param name="key">鍵 (32 バイト)。</param>
    /// <returns>16 進数の文字列。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> の長さが 32 でない場合。</exception>
    public static string ToHex(byte[] key)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// インクリメンタルビルドの指紋に書く、鍵の指紋を求めます。鍵そのものは指紋から分かりません。
    /// </summary>
    /// <remarks>
    /// SHA-256 (ASCII の <c>"promete-asset-key"</c>、0x00、鍵の 32 バイト) の先頭 16 バイトを、32 文字の小文字の 16 進数にしたものです。
    /// </remarks>
    /// <param name="key">鍵 (32 バイト)。</param>
    /// <returns>指紋 (32 文字の小文字の 16 進数)。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> の長さが 32 でない場合。</exception>
    public static string ComputeFingerprint(byte[] key)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// 暗号論的な乱数で、新しい鍵を作ります。
    /// </summary>
    /// <returns>鍵 (32 バイト)。</returns>
    public static byte[] Generate()
    {
        throw new NotImplementedException();
    }
}
