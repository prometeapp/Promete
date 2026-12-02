using System.Text;
using FluentAssertions;
using Promete.AssetPacker;

namespace Promete.Test.AssetsApi;

/// <summary>
/// ライター (<see cref="AssetPackageWriter"/>) の難読化 (<see cref="AssetPackageWriter.ObfuscationKey"/>) のテスト。
/// 出力は、テスト側の形式の実装 (<see cref="RawPackage"/>) と、目次・エントリの復号 (<see cref="ObfuscationTestData"/>) で調べる。
/// </summary>
public sealed class AssetPackageWriterObfuscationTests
{
    private static readonly byte[] Key = ObfuscationTestData.KeyBytes(1);

    [Fact]
    public void ObfuscationKey_ShouldBeNullByDefault()
    {
        new AssetPackageWriter().ObfuscationKey.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    public void ObfuscationKey_WrongLength_ShouldThrowArgument(int length)
    {
        var writer = new AssetPackageWriter();

        var act = () => writer.ObfuscationKey = new byte[length];

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ObfuscationKey_ShouldBeCopiedOnSetAndGet()
    {
        var key = (byte[])Key.Clone();
        var writer = new AssetPackageWriter { ObfuscationKey = key };
        writer.Add("a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never);

        key[0] ^= 0xFF;
        writer.ObfuscationKey![1] ^= 0xFF;

        writer.ObfuscationKey.Should().Equal(Key);
        Write(writer)
            .Should()
            .Equal(
                ObfuscationTestData.Write(
                    Key,
                    ("a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never)
                )
            );
    }

    [Fact]
    public void ObfuscationKey_SetToNull_ShouldDisableEncryption()
    {
        var writer = new AssetPackageWriter { ObfuscationKey = Key };
        writer.ObfuscationKey = null;
        writer.Add("a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never);

        var raw = RawPackage.Parse(Write(writer));

        raw.Flags.Should().Be(0u);
        raw.Entry("a.txt").Flags.Should().Be(0u);
    }

    [Fact]
    public void Header_ShouldStayPlainAndMarkTocEncrypted()
    {
        var bytes = ObfuscationTestData.Write(
            Key,
            ("a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never)
        );

        bytes.AsSpan(0, 8).ToArray().Should().Equal(RawPackageLayout.Magic);
        BitConverter.ToUInt16(bytes, 8).Should().Be(1, "メジャーバージョンは上げない");
        BitConverter.ToUInt16(bytes, 10).Should().Be(0);
        BitConverter.ToUInt32(bytes, 12).Should().Be(64u);
        ObfuscationTestData.HeaderFlags(bytes).Should().Be(RawPackageLayout.HeaderFlagTocEncrypted);
        BitConverter.ToUInt32(bytes, 20).Should().Be(0u, "予約");
        bytes.AsSpan(52, 12).ToArray().Should().Equal(new byte[12], "予約");

        var (tocOffset, tocSize) = ObfuscationTestData.TocRange(bytes);
        (tocOffset + tocSize)
            .Should()
            .Be(bytes.Length, "目次はファイルの末尾にあり、位置と大きさは平文で読める");
        ObfuscationTestData.TocNonce(bytes).Should().NotEqual(new byte[12]);
    }

    [Fact]
    public void TocNonce_ShouldBeHashOfPlainToc()
    {
        var bytes = ObfuscationTestData.Write(
            Key,
            ("a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never),
            ("b.txt", RawPackageLayout.CompressibleText(), AssetCompression.Always)
        );

        var plainToc = ObfuscationTestData.DecryptedToc(bytes, Key);

        ObfuscationTestData
            .TocNonce(bytes)
            .Should()
            .Equal(AssetPackageNonceTests.ExpectedTocNonce(plainToc));
        BitConverter.ToUInt32(plainToc, 0).Should().Be(2u, "復号した目次の先頭はエントリの数");
    }

    [Fact]
    public void Entries_ShouldBeEncryptedWithNonceFromPathFlagsAndStoredBytes()
    {
        var alpha = Encoding.UTF8.GetBytes("alpha");
        var text = RawPackageLayout.CompressibleText();
        var bytes = ObfuscationTestData.Write(
            Key,
            ("a.txt", alpha, AssetCompression.Never),
            ("dir/b.txt", text, AssetCompression.Always)
        );

        var raw = RawPackage.Parse(ObfuscationTestData.WithDecryptedToc(bytes, Key));

        var a = raw.Entry("a.txt");
        a.Flags.Should().Be(RawPackageLayout.EntryFlagEncrypted);
        a.StoredSize.Should().Be((ulong)alpha.Length);
        a.OriginalSize.Should().Be((ulong)alpha.Length);
        ObfuscationTestData.DecryptStored(a, Key).Should().Equal(alpha);
        a.Nonce.Should().Equal(AssetPackageNonceTests.ExpectedEntryNonce("a.txt", a.Flags, alpha));

        var b = raw.Entry("dir/b.txt");
        b.Flags.Should()
            .Be(RawPackageLayout.EntryFlagDeflate | RawPackageLayout.EntryFlagEncrypted);
        var deflated = ObfuscationTestData.DecryptStored(b, Key);
        b.Nonce.Should()
            .Equal(AssetPackageNonceTests.ExpectedEntryNonce("dir/b.txt", b.Flags, deflated));
        b.OriginalSize.Should().Be((ulong)text.Length);
        b.StoredSize.Should().Be((ulong)deflated.Length);
    }

    [Fact]
    public void Compression_ShouldHappenBeforeEncryption()
    {
        var text = RawPackageLayout.CompressibleText();
        var bytes = ObfuscationTestData.Write(Key, ("b.txt", text, AssetCompression.Always));

        var entry = RawPackage
            .Parse(ObfuscationTestData.WithDecryptedToc(bytes, Key))
            .Entry("b.txt");

        // 格納データを復号すると Deflate のデータになり、それを展開すると元に戻る (暗号化してから圧縮したのではない)
        var deflated = ObfuscationTestData.DecryptStored(entry, Key);
        RawPackageLayout.Inflate(deflated).Should().Equal(text);
        entry
            .StoredSize.Should()
            .BeLessThan(
                (ulong)text.Length,
                "暗号化したデータは圧縮できないので、圧縮が先なら小さくなる"
            );
    }

    [Fact]
    public void AutoCompression_ShouldNotDependOnObfuscation()
    {
        var text = RawPackageLayout.CompressibleText();
        var plain = RawPackage.Parse(
            ObfuscationTestData.Write(
                null,
                ("a.txt", text, AssetCompression.Auto),
                ("b.png", text, AssetCompression.Auto)
            )
        );
        var obfuscated = RawPackage.Parse(
            ObfuscationTestData.WithDecryptedToc(
                ObfuscationTestData.Write(
                    Key,
                    ("a.txt", text, AssetCompression.Auto),
                    ("b.png", text, AssetCompression.Auto)
                ),
                Key
            )
        );

        obfuscated
            .Entry("a.txt")
            .Flags.Should()
            .Be(plain.Entry("a.txt").Flags | RawPackageLayout.EntryFlagEncrypted);
        obfuscated
            .Entry("b.png")
            .Flags.Should()
            .Be(plain.Entry("b.png").Flags | RawPackageLayout.EntryFlagEncrypted);
        obfuscated.Entry("a.txt").StoredSize.Should().Be(plain.Entry("a.txt").StoredSize);
    }

    [Fact]
    public void PathsAndContents_ShouldNotBeVisibleInTheBytes()
    {
        var secretPath = "assets/secret/very-unique-file-name.txt";
        var japanesePath = "assets/ひみつ/画像.png";
        var secretContent = Encoding.UTF8.GetBytes("TOP SECRET CONTENT THAT MUST NOT APPEAR");
        (string, byte[], AssetCompression)[] entries =
        [
            (secretPath, secretContent, AssetCompression.Never),
            (japanesePath, secretContent, AssetCompression.Never),
        ];

        var plain = ObfuscationTestData.Write(null, entries);
        var obfuscated = ObfuscationTestData.Write(Key, entries);

        // 前提: 難読化しなければ見える
        ObfuscationTestData.Contains(plain, Encoding.UTF8.GetBytes(secretPath)).Should().BeTrue();
        ObfuscationTestData.Contains(plain, secretContent).Should().BeTrue();

        ObfuscationTestData
            .Contains(obfuscated, Encoding.UTF8.GetBytes(secretPath))
            .Should()
            .BeFalse();
        ObfuscationTestData
            .Contains(obfuscated, Encoding.UTF8.GetBytes(japanesePath))
            .Should()
            .BeFalse();
        ObfuscationTestData
            .Contains(obfuscated, Encoding.UTF8.GetBytes("very-unique-file-name"))
            .Should()
            .BeFalse();
        ObfuscationTestData
            .Contains(obfuscated, Encoding.UTF8.GetBytes("secret"))
            .Should()
            .BeFalse();
        ObfuscationTestData.Contains(obfuscated, Encoding.UTF8.GetBytes(".txt")).Should().BeFalse();
        ObfuscationTestData.Contains(obfuscated, secretContent).Should().BeFalse();
        ObfuscationTestData
            .Contains(obfuscated, Encoding.UTF8.GetBytes("TOP SECRET"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void SameInputsAndKey_ShouldProduceSameBytesRegardlessOfAddOrder()
    {
        var first = new AssetPackageWriter { ObfuscationKey = Key };
        first.Add("b.txt", RawPackageLayout.CompressibleText(), AssetCompression.Always);
        first.Add("a.bin", RawPackageLayout.RandomBytes(500, 2), AssetCompression.Never);
        var second = new AssetPackageWriter { ObfuscationKey = (byte[])Key.Clone() };
        second.Add("a.bin", RawPackageLayout.RandomBytes(500, 2), AssetCompression.Never);
        second.Add("b.txt", RawPackageLayout.CompressibleText(), AssetCompression.Always);

        Write(first)
            .Should()
            .Equal(Write(second), "再現可能なビルドのため、nonce は乱数ではなく入力から決める");
    }

    [Fact]
    public void DifferentKey_ShouldProduceDifferentBytesButSameNonces()
    {
        (string, byte[], AssetCompression)[] entries =
        [
            ("a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never),
        ];
        var key2 = ObfuscationTestData.KeyBytes(2);

        var withKey1 = ObfuscationTestData.Write(Key, entries);
        var withKey2 = ObfuscationTestData.Write(key2, entries);

        withKey1.Should().NotEqual(withKey2);
        withKey1.Length.Should().Be(withKey2.Length);
        ObfuscationTestData
            .TocNonce(withKey1)
            .Should()
            .Equal(ObfuscationTestData.TocNonce(withKey2), "nonce は鍵に依存しない");
        RawPackage
            .Parse(ObfuscationTestData.WithDecryptedToc(withKey2, key2))
            .Entry("a.txt")
            .Nonce.Should()
            .Equal(
                RawPackage
                    .Parse(ObfuscationTestData.WithDecryptedToc(withKey1, Key))
                    .Entry("a.txt")
                    .Nonce
            );
    }

    [Fact]
    public void Nonces_ShouldBeUniqueAcrossEntriesWithSameContentAndTheToc()
    {
        // 同じ内容を別のパスに入れても、同じ鍵と nonce の組で別の平文を暗号化しない (平文が同じでも nonce が違う)
        var content = Encoding.UTF8.GetBytes("same content");
        var bytes = ObfuscationTestData.Write(
            Key,
            ("a.txt", content, AssetCompression.Never),
            ("b.txt", content, AssetCompression.Never),
            ("c.txt", content, AssetCompression.Always),
            ("d.txt", Encoding.UTF8.GetBytes("other"), AssetCompression.Never)
        );

        var raw = RawPackage.Parse(ObfuscationTestData.WithDecryptedToc(bytes, Key));
        var nonces = raw.Entries.Select(e => Convert.ToHexString(e.Nonce)).ToList();
        nonces.Add(Convert.ToHexString(ObfuscationTestData.TocNonce(bytes)));

        nonces.Should().OnlyHaveUniqueItems();
        raw.Entry("a.txt")
            .StoredData.Should()
            .NotEqual(raw.Entry("b.txt").StoredData, "同じ平文でも暗号文は違う");
    }

    [Fact]
    public void SamePathWithDifferentContentInAnotherPackage_ShouldUseDifferentNonce()
    {
        var first = ObfuscationTestData.Write(
            Key,
            ("a.txt", Encoding.UTF8.GetBytes("version 1"), AssetCompression.Never)
        );
        var second = ObfuscationTestData.Write(
            Key,
            ("a.txt", Encoding.UTF8.GetBytes("version 2"), AssetCompression.Never)
        );

        RawPackage
            .Parse(ObfuscationTestData.WithDecryptedToc(first, Key))
            .Entry("a.txt")
            .Nonce.Should()
            .NotEqual(
                RawPackage
                    .Parse(ObfuscationTestData.WithDecryptedToc(second, Key))
                    .Entry("a.txt")
                    .Nonce
            );
    }

    [Fact]
    public void Write_ShouldNotModifyAddedArray()
    {
        var content = Encoding.UTF8.GetBytes("do not touch");
        var copy = (byte[])content.Clone();
        var writer = new AssetPackageWriter { ObfuscationKey = Key };
        writer.Add("a.txt", content, AssetCompression.Never);

        Write(writer);
        Write(writer);

        content.Should().Equal(copy);
    }

    [Fact]
    public void AddFile_ShouldBeEncryptedToo()
    {
        using var dir = new TempDirectory();
        var file = dir.CreateFile("src/a.txt", "from file");
        var writer = new AssetPackageWriter { ObfuscationKey = Key };
        writer.AddFile("assets/a.txt", file, AssetCompression.Never);

        var bytes = Write(writer);

        ObfuscationTestData.Contains(bytes, Encoding.UTF8.GetBytes("from file")).Should().BeFalse();
        ObfuscationTestData
            .Contains(bytes, Encoding.UTF8.GetBytes("assets/a.txt"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void EmptyPackage_ShouldStillEncryptToc()
    {
        var bytes = ObfuscationTestData.Write(Key);

        ObfuscationTestData.HeaderFlags(bytes).Should().Be(RawPackageLayout.HeaderFlagTocEncrypted);
        ObfuscationTestData.DecryptedToc(bytes, Key).Should().Equal(new byte[4]);
    }

    private static byte[] Write(AssetPackageWriter writer)
    {
        using var output = new MemoryStream();
        writer.WriteTo(output);
        return output.ToArray();
    }
}
