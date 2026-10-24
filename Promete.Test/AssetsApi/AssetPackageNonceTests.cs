using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Promete.AssetPacker;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 難読化の nonce を入力のハッシュから決める処理 (<see cref="AssetPackageNonce"/>) のテスト。
/// 定義 (SHA-256 の先頭 12 バイト、ハッシュの入力) は PACKAGE_FORMAT.md に書く仕様そのもの。
/// </summary>
public sealed class AssetPackageNonceTests
{
    [Fact]
    public void ForEntry_ShouldFollowTheDefinition()
    {
        var stored = RawPackageLayout.RandomBytes(300, 1);

        var nonce = AssetPackageNonce.ForEntry("assets/日本語.txt", 3u, stored);

        nonce.Should().Equal(ExpectedEntryNonce("assets/日本語.txt", 3u, stored));
        nonce.Should().HaveCount(12);
    }

    [Fact]
    public void ForToc_ShouldFollowTheDefinition()
    {
        var toc = RawPackageLayout.RandomBytes(123, 2);

        var nonce = AssetPackageNonce.ForToc(toc);

        nonce.Should().Equal(ExpectedTocNonce(toc));
        nonce.Should().HaveCount(12);
    }

    [Fact]
    public void ForEntry_SameInput_ShouldBeDeterministic()
    {
        var stored = Encoding.UTF8.GetBytes("same");

        AssetPackageNonce
            .ForEntry("a.txt", 2u, stored)
            .Should()
            .Equal(AssetPackageNonce.ForEntry("a.txt", 2u, (byte[])stored.Clone()));
    }

    [Fact]
    public void ForEntry_DifferentPathFlagsOrContent_ShouldDiffer()
    {
        var stored = Encoding.UTF8.GetBytes("content");
        var baseline = AssetPackageNonce.ForEntry("a.txt", 2u, stored);

        AssetPackageNonce.ForEntry("b.txt", 2u, stored).Should().NotEqual(baseline, "パスが違う");
        AssetPackageNonce
            .ForEntry("A.txt", 2u, stored)
            .Should()
            .NotEqual(baseline, "大文字・小文字が違う");
        AssetPackageNonce.ForEntry("a.txt", 3u, stored).Should().NotEqual(baseline, "フラグが違う");
        AssetPackageNonce
            .ForEntry("a.txt", 2u, Encoding.UTF8.GetBytes("contenT"))
            .Should()
            .NotEqual(baseline, "内容が 1 バイト違う");
        AssetPackageNonce.ForEntry("a.txt", 2u, []).Should().NotEqual(baseline, "内容が空");
    }

    [Fact]
    public void ForEntry_PathAndContentBoundary_ShouldNotBeAmbiguous()
    {
        // パスの長さを入力に含めるので、パスと内容の区切りをずらしても同じにならない
        AssetPackageNonce
            .ForEntry("ab", 0u, Encoding.ASCII.GetBytes("c"))
            .Should()
            .NotEqual(AssetPackageNonce.ForEntry("a", 0u, Encoding.ASCII.GetBytes("bc")));
    }

    [Fact]
    public void ForToc_ShouldBeSeparatedFromEntries()
    {
        // 同じバイト列を目次として、またエントリの入力の一部として渡しても、nonce は重ならない
        var bytes = RawPackageLayout.RandomBytes(64, 3);

        AssetPackageNonce
            .ForToc(bytes)
            .Should()
            .NotEqual(AssetPackageNonce.ForEntry("", 0u, bytes));
        AssetPackageNonce.ForToc(bytes).Should().NotEqual(SHA256.HashData(bytes)[..12]);
    }

    [Fact]
    public void NullArguments_ShouldThrow()
    {
        var nullPath = () => AssetPackageNonce.ForEntry(null!, 0u, []);
        nullPath.Should().Throw<ArgumentNullException>();
        var nullStored = () => AssetPackageNonce.ForEntry("a", 0u, null!);
        nullStored.Should().Throw<ArgumentNullException>();
        var nullToc = () => AssetPackageNonce.ForToc(null!);
        nullToc.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// 仕様: SHA-256("promete-asset-entry" 0x00 u32(パスの UTF-8 のバイト数) パスの UTF-8 u32(フラグ) 格納するバイト列) の先頭 12 バイト。
    /// </summary>
    internal static byte[] ExpectedEntryNonce(string path, uint flags, byte[] stored)
    {
        var pathBytes = Encoding.UTF8.GetBytes(path);
        using var input = new MemoryStream();
        input.Write(Encoding.ASCII.GetBytes("promete-asset-entry"));
        input.WriteByte(0);
        input.Write(UInt32(pathBytes.Length));
        input.Write(pathBytes);
        input.Write(UInt32((int)flags));
        input.Write(stored);
        return SHA256.HashData(input.ToArray())[..12];
    }

    /// <summary>
    /// 仕様: SHA-256("promete-asset-toc" 0x00 目次の平文) の先頭 12 バイト。
    /// </summary>
    internal static byte[] ExpectedTocNonce(byte[] toc)
    {
        using var input = new MemoryStream();
        input.Write(Encoding.ASCII.GetBytes("promete-asset-toc"));
        input.WriteByte(0);
        input.Write(toc);
        return SHA256.HashData(input.ToArray())[..12];
    }

    private static byte[] UInt32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)value);
        return bytes;
    }
}
