using System.Buffers.Binary;
using Promete.AssetPacker;
using Promete.Assets;
using ReaderChaCha20 = Promete.Assets.Packaging.ChaCha20;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 難読化 (Phase 5) のテストで使う鍵と、暗号化したパッケージを調べるための道具。
/// 復号には本体の ChaCha20 (RFC 8439 のテストベクタで別に検証している) を使う。
/// </summary>
internal static class ObfuscationTestData
{
    /// <summary>
    /// 決まった乱数から作った 32 バイトの鍵。
    /// </summary>
    public static byte[] KeyBytes(int seed = 1) => RawPackageLayout.RandomBytes(32, 1000 + seed);

    /// <summary>
    /// <see cref="KeyBytes"/> の <see cref="AssetPackageKey"/>。
    /// </summary>
    public static AssetPackageKey Key(int seed = 1) => new(KeyBytes(seed));

    /// <summary>
    /// <see cref="KeyBytes"/> の 16 進数 (小文字)。
    /// </summary>
    public static string KeyHex(int seed = 1) =>
        Convert.ToHexString(KeyBytes(seed)).ToLowerInvariant();

    /// <summary>
    /// ChaCha20 (カウンタ 0、位置 0 から) でバイト列を変換したコピーを返す。暗号化と復号は同じ操作。
    /// </summary>
    public static byte[] Transform(byte[] data, byte[] key, byte[] nonce)
    {
        var copy = (byte[])data.Clone();
        new ReaderChaCha20(key, nonce).Transform(0, copy, 0, copy.Length);
        return copy;
    }

    /// <summary>
    /// 鍵を設定したライターでエントリを書いたパッケージのバイト列。
    /// </summary>
    public static byte[] Write(
        byte[]? key,
        params (string Path, byte[] Content, AssetCompression Compression)[] entries
    )
    {
        var writer = new AssetPackageWriter { ObfuscationKey = key };
        foreach (var (path, content, compression) in entries)
            writer.Add(path, content, compression);
        using var output = new MemoryStream();
        writer.WriteTo(output);
        return output.ToArray();
    }

    /// <summary>
    /// ヘッダのフラグ (平文の範囲) を読む。
    /// </summary>
    public static uint HeaderFlags(byte[] package) =>
        BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(16));

    /// <summary>
    /// ヘッダの目次の nonce (平文の範囲) を読む。
    /// </summary>
    public static byte[] TocNonce(byte[] package) => package.AsSpan(40, 12).ToArray();

    /// <summary>
    /// ヘッダから目次の位置と大きさ (平文の範囲) を読む。
    /// </summary>
    public static (long Offset, int Size) TocRange(byte[] package) =>
        (
            (long)BinaryPrimitives.ReadUInt64LittleEndian(package.AsSpan(24)),
            (int)BinaryPrimitives.ReadUInt64LittleEndian(package.AsSpan(32))
        );

    /// <summary>
    /// 暗号化した目次を復号する。
    /// </summary>
    public static byte[] DecryptedToc(byte[] package, byte[] key)
    {
        var (offset, size) = TocRange(package);
        return Transform(package.AsSpan((int)offset, size).ToArray(), key, TocNonce(package));
    }

    /// <summary>
    /// 目次を復号し、ヘッダの目次の暗号化のフラグを外したコピーを返す。<see cref="RawPackage.Parse"/> で目次を読むために使う
    /// (エントリのデータは暗号化したまま。エントリのフラグもそのまま)。
    /// </summary>
    public static byte[] WithDecryptedToc(byte[] package, byte[] key)
    {
        var copy = (byte[])package.Clone();
        var (offset, _) = TocRange(package);
        DecryptedToc(package, key).CopyTo(copy, offset);
        BinaryPrimitives.WriteUInt32LittleEndian(
            copy.AsSpan(16),
            HeaderFlags(package) & ~RawPackageLayout.HeaderFlagTocEncrypted
        );
        return copy;
    }

    /// <summary>
    /// 暗号化したエントリの格納データを、目次の nonce で復号する (圧縮したエントリは、圧縮されたままのバイト列が返る)。
    /// </summary>
    public static byte[] DecryptStored(RawTocEntry entry, byte[] key) =>
        Transform(entry.StoredData, key, entry.Nonce);

    /// <summary>
    /// <paramref name="haystack"/> が <paramref name="needle"/> を部分列として含むか。
    /// </summary>
    public static bool Contains(byte[] haystack, byte[] needle) =>
        haystack.AsSpan().IndexOf(needle) >= 0;
}
