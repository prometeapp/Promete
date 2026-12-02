using System.Text;
using FluentAssertions;
using Promete.AssetPacker;
using Promete.Assets;
using Promete.Headless;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 難読化した (暗号化した) パッケージを <see cref="PackageAssetSource"/> で読むテスト。
/// ライターで書いて読むラウンドトリップと、細工したパッケージ (<see cref="RawPackageBuilder"/>) の扱いを見る。
/// </summary>
public sealed class PackageAssetSourceObfuscationTests : IDisposable
{
    private static readonly byte[] KeyBytes = ObfuscationTestData.KeyBytes(1);
    private static readonly AssetPackageKey Key = ObfuscationTestData.Key(1);
    private static readonly byte[] Large = RawPackageLayout.RandomBytes(10_000, 42);
    private static readonly byte[] Text = RawPackageLayout.CompressibleText("obfuscated");

    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void RoundTrip_Stream_ShouldReadAllEntries()
    {
        using var source = new PackageAssetSource(new MemoryStream(Sample()), key: Key);

        source
            .Enumerate("", "*", true)
            .Should()
            .Equal("assets/a.txt", "assets/data/large.bin", "assets/text.txt");
        source.Exists("assets/a.txt").Should().BeTrue();
        source.Exists("assets/missing.txt").Should().BeFalse();
        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        source.OpenRead("assets/data/large.bin").ReadAllBytes().Should().Equal(Large);
        source.OpenRead("assets/text.txt").ReadAllBytes().Should().Equal(Text);
    }

    [Fact]
    public void RoundTrip_File_ShouldReadAllEntries()
    {
        var path = Path.Combine(_dir.Path, "Game.main.prmtpak");
        File.WriteAllBytes(path, Sample());

        using var source = new PackageAssetSource(path, key: Key);

        source.OpenRead("assets/data/large.bin").ReadAllBytes().Should().Equal(Large);
        source.OpenRead("assets/text.txt").ReadAllBytes().Should().Equal(Text);
    }

    [Fact]
    public void RoundTrip_EmbeddedResource_ShouldReadAllEntries()
    {
        var assembly = FakeResourceAssembly.WithBinary(("Game.main.prmtpak", Sample()));

        using var source = PackageAssetSource.FromEmbeddedResource(
            assembly,
            "Game.main.prmtpak",
            key: Key
        );

        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        source.OpenRead("assets/text.txt").ReadAllBytes().Should().Equal(Text);
    }

    [Fact]
    public void RoundTrip_WithMountPoint_ShouldPrefixPaths()
    {
        using var source = new PackageAssetSource(
            new MemoryStream(Sample()),
            mountPoint: "dlc",
            key: Key
        );

        source.OpenRead("dlc/assets/a.txt").ReadAllText().Should().Be("alpha");
    }

    [Fact]
    public void CaseMismatch_ShouldStillGiveHint()
    {
        using var source = new PackageAssetSource(new MemoryStream(Sample()), key: Key);

        var act = () => source.OpenRead("assets/A.txt");

        act.Should().Throw<AssetPathCaseMismatchException>();
    }

    [Fact]
    public void EncryptedUncompressedEntry_ShouldBeSeekableWithoutLoadingIntoMemory()
    {
        using var source = new PackageAssetSource(new MemoryStream(Sample()), key: Key);
        using var stream = source.OpenRead("assets/data/large.bin");

        stream.CanSeek.Should().BeTrue();
        stream.Length.Should().Be(Large.Length);
        stream
            .Should()
            .NotBeOfType<MemoryStream>("無圧縮のエントリは、展開せずに seek したまま復号する");

        // ブロックの境界 (64 の倍数) をまたぐ位置を含め、ばらばらの位置から読む
        int[] positions = [9000, 0, 63, 64, 4095, 4096, 127, 9999, 5000];
        foreach (var position in positions)
        {
            stream.Position = position;
            var count = Math.Min(130, Large.Length - position);
            var buffer = new byte[count];
            stream.ReadExactly(buffer);
            buffer.Should().Equal(Large.AsSpan(position, count).ToArray(), $"位置 {position}");
        }
    }

    [Fact]
    public void EncryptedCompressedEntry_ShouldBeInflatedAfterDecryption()
    {
        using var source = new PackageAssetSource(new MemoryStream(Sample()), key: Key);
        using var stream = source.OpenRead("assets/text.txt");

        stream.CanSeek.Should().BeTrue();
        stream.Length.Should().Be(Text.Length);
        stream.Position = 100;
        var buffer = new byte[50];
        stream.ReadExactly(buffer);
        buffer.Should().Equal(Text.AsSpan(100, 50).ToArray());
    }

    [Fact]
    public void ConcurrentStreams_ShouldDecryptIndependently()
    {
        var path = Path.Combine(_dir.Path, "Game.main.prmtpak");
        File.WriteAllBytes(path, Sample());
        using var source = new PackageAssetSource(path, key: Key);

        // それぞれのストリームが自分の位置で復号する (鍵ストリームの作業用の状態をストリーム間で共有しない)
        var results = new byte[8][];
        Parallel.For(
            0,
            8,
            i =>
            {
                using var stream = source.OpenRead("assets/data/large.bin");
                var random = new Random(i);
                var output = new byte[Large.Length];
                for (var n = 0; n < 200; n++)
                {
                    var position = random.Next(0, Large.Length);
                    var count = Math.Min(random.Next(1, 300), Large.Length - position);
                    stream.Position = position;
                    stream.ReadExactly(output, position, count);
                }

                stream.Position = 0;
                stream.ReadExactly(output);
                results[i] = output;
            }
        );

        foreach (var result in results)
            result.Should().Equal(Large);
    }

    [Fact]
    public void OpenStream_ShouldStayReadableAfterSourceIsDisposed()
    {
        var path = Path.Combine(_dir.Path, "Game.main.prmtpak");
        File.WriteAllBytes(path, Sample());
        var source = new PackageAssetSource(path, key: Key);
        var stream = source.OpenRead("assets/data/large.bin");

        source.Dispose();

        stream.ReadAllBytes().Should().Equal(Large);
        stream.Dispose();
    }

    [Fact]
    public void MissingKey_ShouldThrowArgumentAtOpenWithDescription()
    {
        var path = Path.Combine(_dir.Path, "Game.main.prmtpak");
        File.WriteAllBytes(path, Sample());

        var act = () => new PackageAssetSource(path);

        act.Should()
            .Throw<ArgumentException>()
            .Where(e => e.ParamName == "key")
            .Where(e => e.Message.Contains("Game.main.prmtpak"), "どのパッケージかが分かること")
            .Where(e => e.Message.Contains("鍵"));
    }

    [Fact]
    public void MissingKey_ShouldReleaseTheUnderlyingStream()
    {
        var stream = new ProbeStream(Sample());

        var act = () => new PackageAssetSource(stream);

        act.Should().Throw<ArgumentException>();
        stream.IsDisposed.Should().BeTrue("開けなかったら、引き受けたストリームを閉じる");
    }

    [Fact]
    public void WrongKey_ShouldThrowInvalidDataMentioningTheKey()
    {
        var act = () =>
            new PackageAssetSource(new MemoryStream(Sample()), key: ObfuscationTestData.Key(2));

        act.Should().Throw<InvalidDataException>().Where(e => e.Message.Contains("鍵"));
    }

    [Fact]
    public void KeyForUnencryptedPackage_ShouldBeIgnored()
    {
        var bytes = ObfuscationTestData.Write(
            null,
            ("a.txt", Encoding.UTF8.GetBytes("plain"), AssetCompression.Never)
        );

        using var source = new PackageAssetSource(new MemoryStream(bytes), key: Key);

        source.OpenRead("a.txt").ReadAllText().Should().Be("plain");
    }

    [Fact]
    public void EmptyEncryptedPackage_ShouldOpen()
    {
        using var source = new PackageAssetSource(
            new MemoryStream(ObfuscationTestData.Write(KeyBytes)),
            key: Key
        );

        source.Enumerate("", "*", true).Should().BeEmpty();
    }

    [Fact]
    public void PlainToc_WithEncryptedEntries_ShouldBeReadableWithKey()
    {
        // ライターはパッケージ単位で暗号化するが、形式としては目次とエントリのフラグは独立している
        var builder = new RawPackageBuilder()
            .Stored("plain.txt", "plain")
            .Encrypted(
                "secret.txt",
                Encoding.UTF8.GetBytes("secret"),
                KeyBytes,
                RawPackageLayout.RandomBytes(12, 5)
            )
            .Encrypted(
                "secret-deflated.txt",
                Text,
                KeyBytes,
                RawPackageLayout.RandomBytes(12, 6),
                deflate: true
            );

        using var source = new PackageAssetSource(new MemoryStream(builder.Build()), key: Key);

        source.OpenRead("plain.txt").ReadAllText().Should().Be("plain");
        source.OpenRead("secret.txt").ReadAllText().Should().Be("secret");
        source.OpenRead("secret-deflated.txt").ReadAllBytes().Should().Equal(Text);
    }

    [Fact]
    public void PlainToc_WithEncryptedEntries_WithoutKey_ShouldThrowAtOpen()
    {
        var builder = new RawPackageBuilder()
            .Stored("plain.txt", "plain")
            .Encrypted(
                "secret.txt",
                Encoding.UTF8.GetBytes("secret"),
                KeyBytes,
                RawPackageLayout.RandomBytes(12, 5)
            );

        var act = () => new PackageAssetSource(new MemoryStream(builder.Build()));

        act.Should().Throw<ArgumentException>().Where(e => e.ParamName == "key");
    }

    [Fact]
    public void EncryptedToc_WithPlainEntries_ShouldBeReadableWithKey()
    {
        var builder = new RawPackageBuilder
        {
            Flags = RawPackageLayout.HeaderFlagTocEncrypted,
            TocNonce = RawPackageLayout.RandomBytes(12, 7),
            EncryptTocWith = KeyBytes,
        }
            .Stored("plain.txt", "plain")
            .Deflated("deflated.txt", Text);

        using var source = new PackageAssetSource(new MemoryStream(builder.Build()), key: Key);

        source.OpenRead("plain.txt").ReadAllText().Should().Be("plain");
        source.OpenRead("deflated.txt").ReadAllBytes().Should().Equal(Text);
    }

    [Fact]
    public void EncryptedToc_WithoutTheFlag_ShouldBeTreatedAsCorrupt()
    {
        // フラグが無ければ目次は平文として読む。暗号化された目次は壊れたデータに見える
        var builder = new RawPackageBuilder
        {
            TocNonce = RawPackageLayout.RandomBytes(12, 7),
            EncryptTocWith = KeyBytes,
        }.Stored("plain.txt", "plain");

        var act = () => new PackageAssetSource(new MemoryStream(builder.Build()), key: Key);

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void EncryptedUncompressedEntry_WithStoredSizeMismatch_ShouldThrowInvalidData()
    {
        var builder = new RawPackageBuilder().Encrypted(
            "a.txt",
            Encoding.UTF8.GetBytes("abcdef"),
            KeyBytes,
            RawPackageLayout.RandomBytes(12, 8),
            tweak: e => e.OriginalSize = 3
        );

        var act = () => new PackageAssetSource(new MemoryStream(builder.Build()), key: Key);

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void EncryptedCompressedEntry_WithWrongNonce_ShouldThrowInvalidDataOnOpenRead()
    {
        // 目次の nonce が中身と合わないと、復号したデータは Deflate として壊れている
        var builder = new RawPackageBuilder().Encrypted(
            "a.txt",
            Text,
            KeyBytes,
            RawPackageLayout.RandomBytes(12, 9),
            deflate: true,
            tweak: e => e.Nonce = RawPackageLayout.RandomBytes(12, 10)
        );
        using var source = new PackageAssetSource(new MemoryStream(builder.Build()), key: Key);

        var act = () => source.OpenRead("a.txt");

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void MountPackage_WithKey_ShouldReadThroughAssetManager()
    {
        var path = Path.Combine(_dir.Path, "Game.main.prmtpak");
        File.WriteAllBytes(path, Sample());

        using var app = PrometeApp
            .Create()
            .UseAssets(
                typeof(PackageAssetSourceObfuscationTests).Assembly,
                o => o.MountPackage(path, key: Key)
            )
            .BuildWithHeadless();

        app.GetPlugin<AssetManager>()
            .FileSystem.OpenRead("assets/a.txt")
            .ReadAllText()
            .Should()
            .Be("alpha");
    }

    [Fact]
    public void MountEmbeddedPackage_WithKey_ShouldReadThroughAssetManager()
    {
        var assembly = FakeResourceAssembly.WithBinary(("Game.main.prmtpak", Sample()));

        using var app = PrometeApp
            .Create()
            .UseAssets(
                typeof(PackageAssetSourceObfuscationTests).Assembly,
                o => o.MountEmbeddedPackage(assembly, "Game.main.prmtpak", key: Key)
            )
            .BuildWithHeadless();

        app.GetPlugin<AssetManager>()
            .FileSystem.OpenRead("assets/a.txt")
            .ReadAllText()
            .Should()
            .Be("alpha");
    }

    [Fact]
    public void MountPackage_WithoutKey_ShouldFailAtStartup()
    {
        var path = Path.Combine(_dir.Path, "Game.main.prmtpak");
        File.WriteAllBytes(path, Sample());

        using var app = PrometeApp
            .Create()
            .UseAssets(
                typeof(PackageAssetSourceObfuscationTests).Assembly,
                o => o.MountPackage(path)
            )
            .BuildWithHeadless();

        var act = () => app.GetPlugin<AssetManager>();

        act.Should().Throw<ArgumentException>().Where(e => e.ParamName == "key");
    }

    [Fact]
    public void RuntimeAssembly_ShouldNotDependOnBclCryptography()
    {
        // NativeAOT とブラウザ (WASM) で同じ実装が動くように、復号は自前の ChaCha20 だけで行い、BCL の暗号 API (OS の暗号ライブラリ) に頼らない
        typeof(PackageAssetSource)
            .Assembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .Should()
            .NotContain(name => name != null && name.StartsWith("System.Security.Cryptography"));
    }

    /// <summary>
    /// 無圧縮の小さいもの、無圧縮の大きいもの (seek の確認用)、圧縮するものを入れた、難読化したパッケージ。
    /// </summary>
    private static byte[] Sample() =>
        ObfuscationTestData.Write(
            KeyBytes,
            ("assets/a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never),
            ("assets/data/large.bin", Large, AssetCompression.Never),
            ("assets/text.txt", Text, AssetCompression.Always)
        );
}
