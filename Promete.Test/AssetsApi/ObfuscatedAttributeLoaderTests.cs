using System.Text;
using FluentAssertions;
using Promete.AssetPacker;
using Promete.Assets;
using Promete.Assets.Infrastructure;
using Promete.Headless;

namespace Promete.Test.AssetsApi;

/// <summary>
/// 属性に書かれた鍵 (<see cref="PrometeAssetSourceAttribute.Key"/>) で、デスクトップの既定のローダー
/// (<see cref="DesktopAssetManifestLoader"/>) が難読化したパッケージを開くことのテスト。
/// </summary>
public sealed class ObfuscatedAttributeLoaderTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Package_WithKey_ShouldOpenEncryptedPackage()
    {
        File.WriteAllBytes(Path.Combine(_dir.Path, "Game.main.prmtpak"), Encrypted(1));
        var attribute = PackageAttribute("Game.main.prmtpak", ObfuscationTestData.KeyHex(1));
        var loader = new DesktopAssetManifestLoader(_dir.Path);

        using var source = (IDisposable)
            loader.CreateSource(new FakeAttributeAssembly("Game", attribute), attribute);

        ((IAssetSource)source).OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
    }

    [Fact]
    public void Package_WithUpperCaseKey_ShouldOpenEncryptedPackage()
    {
        File.WriteAllBytes(Path.Combine(_dir.Path, "Game.main.prmtpak"), Encrypted(1));
        var attribute = PackageAttribute(
            "Game.main.prmtpak",
            ObfuscationTestData.KeyHex(1).ToUpperInvariant()
        );

        var source = new DesktopAssetManifestLoader(_dir.Path).CreateSource(
            new FakeAttributeAssembly("Game", attribute),
            attribute
        );

        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        ((IDisposable)source).Dispose();
    }

    [Fact]
    public void EmbeddedPackage_WithKey_ShouldOpenEncryptedPackage()
    {
        var attribute = new PrometeAssetSourceAttribute(
            PrometeAssetSourceAttribute.KindEmbeddedPackage,
            "Game.main.prmtpak"
        )
        {
            Package = "main",
            Key = ObfuscationTestData.KeyHex(1),
        };
        var assembly = new FakeAttributeAssembly("Game", attribute).WithResource(
            "Game.main.prmtpak",
            Encrypted(1)
        );

        var source = new DesktopAssetManifestLoader(_dir.Path).CreateSource(assembly, attribute);

        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        ((IDisposable)source).Dispose();
    }

    [Fact]
    public void Package_WithoutKey_ForEncryptedPackage_ShouldThrowArgument()
    {
        File.WriteAllBytes(Path.Combine(_dir.Path, "Game.main.prmtpak"), Encrypted(1));
        var attribute = PackageAttribute("Game.main.prmtpak", key: null);

        var act = () =>
            new DesktopAssetManifestLoader(_dir.Path).CreateSource(
                new FakeAttributeAssembly("Game", attribute),
                attribute
            );

        act.Should().Throw<ArgumentException>().Where(e => e.ParamName == "key");
    }

    [Fact]
    public void Package_WithWrongKey_ShouldThrowInvalidData()
    {
        File.WriteAllBytes(Path.Combine(_dir.Path, "Game.main.prmtpak"), Encrypted(1));
        var attribute = PackageAttribute("Game.main.prmtpak", ObfuscationTestData.KeyHex(2));

        var act = () =>
            new DesktopAssetManifestLoader(_dir.Path).CreateSource(
                new FakeAttributeAssembly("Game", attribute),
                attribute
            );

        act.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("not-a-key")]
    [InlineData("000102030405060708090a0b0c0d0e0f")]
    public void Package_WithMalformedKey_ShouldThrowFormatWithAssemblyNameButNotTheKey(string key)
    {
        File.WriteAllBytes(Path.Combine(_dir.Path, "Game.main.prmtpak"), Encrypted(1));
        var attribute = PackageAttribute("Game.main.prmtpak", key);

        var act = () =>
            new DesktopAssetManifestLoader(_dir.Path).CreateSource(
                new FakeAttributeAssembly("Game", attribute),
                attribute
            );

        act.Should()
            .Throw<FormatException>()
            .Where(e => e.Message.Contains("'Game'"), "どのアセンブリの属性かが分かること")
            .Where(e => e.Message.Contains("Game.main.prmtpak"))
            .Where(e => !e.Message.Contains(key), "鍵の値をメッセージに出さない");
    }

    [Fact]
    public void Package_WithKey_ForUnencryptedPackage_ShouldStillOpen()
    {
        File.WriteAllBytes(
            Path.Combine(_dir.Path, "Game.main.prmtpak"),
            ObfuscationTestData.Write(
                null,
                ("assets/a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never)
            )
        );
        var attribute = PackageAttribute("Game.main.prmtpak", ObfuscationTestData.KeyHex(1));

        var source = new DesktopAssetManifestLoader(_dir.Path).CreateSource(
            new FakeAttributeAssembly("Game", attribute),
            attribute
        );

        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        ((IDisposable)source).Dispose();
    }

    [Fact]
    public void UseAssets_ShouldMountEncryptedPackageFromAttribute()
    {
        File.WriteAllBytes(Path.Combine(_dir.Path, "Game.main.prmtpak"), Encrypted(1));
        var attribute = PackageAttribute("Game.main.prmtpak", ObfuscationTestData.KeyHex(1));

        using var app = PrometeApp
            .Create()
            .UseAssets(new FakeAttributeAssembly("Game", attribute))
            .Use<IAssetManifestLoader>(new DesktopAssetManifestLoader(_dir.Path))
            .BuildWithHeadless();

        app.GetPlugin<AssetManager>()
            .FileSystem.OpenRead("assets/a.txt")
            .ReadAllText()
            .Should()
            .Be("alpha");
    }

    private static PrometeAssetSourceAttribute PackageAttribute(string location, string? key) =>
        new(PrometeAssetSourceAttribute.KindPackage, location) { Package = "main", Key = key };

    private static byte[] Encrypted(int keySeed) =>
        ObfuscationTestData.Write(
            ObfuscationTestData.KeyBytes(keySeed),
            ("assets/a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never)
        );
}
