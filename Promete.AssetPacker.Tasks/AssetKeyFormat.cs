using System;
using System.Security.Cryptography;
using System.Text;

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
    /// 指紋の入力の先頭に置く、ドメインを分ける文字列 (ASCII)。
    /// </summary>
    private const string FingerprintDomain = "promete-asset-key";

    /// <summary>
    /// 16 進数の桁。小文字で書きます。
    /// </summary>
    private const string HexDigits = "0123456789abcdef";

    /// <summary>
    /// 鍵の文字列を読みます。前後の空白 (改行を含む) は無視し、64 文字の 16 進数 (大文字・小文字は問わない) だけを受け付けます。
    /// </summary>
    /// <param name="text">鍵の文字列。</param>
    /// <param name="key">読んだ鍵 (32 バイト)。失敗した場合は空の配列。</param>
    /// <returns>読めた場合は <see langword="true"/>。<paramref name="text"/> が <see langword="null"/> の場合は <see langword="false"/>。</returns>
    public static bool TryParse(string? text, out byte[] key)
    {
        key = new byte[0];
        if (text is null)
        {
            return false;
        }

        var trimmed = text.Trim();
        if (trimmed.Length != KeySize * 2)
        {
            return false;
        }

        var bytes = new byte[KeySize];
        for (var i = 0; i < KeySize; i++)
        {
            var high = HexValue(trimmed[i * 2]);
            var low = HexValue(trimmed[(i * 2) + 1]);
            if (high < 0 || low < 0)
            {
                return false;
            }

            bytes[i] = (byte)((high << 4) | low);
        }

        key = bytes;
        return true;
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
        CheckKey(key);
        return Encode(key);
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
        CheckKey(key);

        var domain = Encoding.ASCII.GetBytes(FingerprintDomain);
        var input = new byte[domain.Length + 1 + KeySize];
        Buffer.BlockCopy(domain, 0, input, 0, domain.Length);
        Buffer.BlockCopy(key, 0, input, domain.Length + 1, KeySize);

        byte[] hash;
        using (var sha = SHA256.Create())
        {
            hash = sha.ComputeHash(input);
        }

        var head = new byte[16];
        Buffer.BlockCopy(hash, 0, head, 0, head.Length);
        return Encode(head);
    }

    /// <summary>
    /// 暗号論的な乱数で、新しい鍵を作ります。
    /// </summary>
    /// <returns>鍵 (32 バイト)。</returns>
    public static byte[] Generate()
    {
        var key = new byte[KeySize];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(key);
        return key;
    }

    /// <summary>
    /// 鍵の長さを検査します。
    /// </summary>
    /// <param name="key">検査する鍵。</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> の長さが 32 でない場合。</exception>
    private static void CheckKey(byte[] key)
    {
        if (key is null)
        {
            throw new ArgumentNullException(nameof(key));
        }

        if (key.Length != KeySize)
        {
            throw new ArgumentException("鍵は 32 バイトでなければなりません。", nameof(key));
        }
    }

    /// <summary>
    /// バイト列を小文字の 16 進数にします。
    /// </summary>
    /// <param name="bytes">変換するバイト列。</param>
    /// <returns>16 進数の文字列 (バイト数の 2 倍の長さ)。</returns>
    private static string Encode(byte[] bytes)
    {
        var chars = new char[bytes.Length * 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            chars[i * 2] = HexDigits[bytes[i] >> 4];
            chars[(i * 2) + 1] = HexDigits[bytes[i] & 0xF];
        }

        return new string(chars);
    }

    /// <summary>
    /// 16 進数の 1 桁を値にします。
    /// </summary>
    /// <param name="c">桁の文字。</param>
    /// <returns>0〜15。16 進数の桁でなければ -1。</returns>
    private static int HexValue(char c) =>
        c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };
}
