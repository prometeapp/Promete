// Promete.Web は browser 専用のアセンブリだが、ここではブラウザに依存しない部分だけをデスクトップで試す
#pragma warning disable CA1416

using System.Text;
using FluentAssertions;
using Promete.AssetPacker;
using Promete.Assets;
using Promete.Assets.Infrastructure;
using Promete.Test.AssetsApi;
using Promete.Test.AssetsBuild.Integration;
using Promete.Web.Assets;

namespace Promete.Test.AssetsWeb;

/// <summary>
/// Web で難読化したパッケージを読むことのテスト。属性の鍵を、ローダー (<see cref="WebAssetManifestLoader"/>) と、
/// <c>Main</c> より前にフォントを取り出す処理 (<see cref="WebPackageFonts.PreparePackage"/> など。JSExport の本体) の両方に渡す。
/// ブラウザの仮想ファイルシステムのルートの代わりに一時ディレクトリを使う。
/// </summary>
public sealed class WebObfuscationTests : IDisposable
{
    private const string Location = "Web.main.prmtpak";

    private static readonly byte[] FontBytes = Encoding.UTF8.GetBytes("pretend this is a ttf");

    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public void Loader_Package_WithKey_ShouldReadEncryptedPackage()
    {
        File.WriteAllBytes(Path.Combine(_root.Path, Location), Encrypted());
        var attribute = WebPackage(ObfuscationTestData.KeyHex(1));

        var source = new WebAssetManifestLoader(_root.Path).CreateSource(
            new FakeAttributeAssembly("Web", attribute),
            attribute
        );

        source.Should().BeOfType<WebPackageAssetSource>();
        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        ((IDisposable)source).Dispose();
    }

    [Fact]
    public void Loader_EmbeddedPackage_WithKey_ShouldReadEncryptedPackage()
    {
        var attribute = WebEmbeddedPackage(ObfuscationTestData.KeyHex(1));
        var assembly = new FakeAttributeAssembly("Web", attribute).WithResource(
            Location,
            Encrypted()
        );

        var source = new WebAssetManifestLoader(_root.Path).CreateSource(assembly, attribute);

        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        ((IDisposable)source).Dispose();
    }

    [Fact]
    public void Loader_Package_WithoutKey_ShouldThrowArgument()
    {
        File.WriteAllBytes(Path.Combine(_root.Path, Location), Encrypted());
        var attribute = WebPackage(key: null);

        var act = () =>
            new WebAssetManifestLoader(_root.Path).CreateSource(
                new FakeAttributeAssembly("Web", attribute),
                attribute
            );

        act.Should().Throw<ArgumentException>().Where(e => e.ParamName == "key");
    }

    [Fact]
    public void Loader_Package_WithMalformedKey_ShouldThrowFormatWithoutTheKey()
    {
        File.WriteAllBytes(Path.Combine(_root.Path, Location), Encrypted());
        var attribute = WebPackage("zzzz-not-a-key");

        var act = () =>
            new WebAssetManifestLoader(_root.Path).CreateSource(
                new FakeAttributeAssembly("Web", attribute),
                attribute
            );

        act.Should()
            .Throw<FormatException>()
            .Where(e => e.Message.Contains("'Web'"))
            .Where(e => !e.Message.Contains("zzzz-not-a-key"));
    }

    [Fact]
    public void FindKey_ShouldMatchKindAndLocation()
    {
        var package = WebPackage(ObfuscationTestData.KeyHex(1));
        var other = new PrometeAssetSourceAttribute(
            PrometeAssetSourceAttribute.KindPackage,
            "Web.extra.prmtpak"
        )
        {
            Environment = PrometeAssetSourceAttribute.EnvironmentWeb,
            Package = "extra",
            Key = ObfuscationTestData.KeyHex(2),
        };
        var plain = new PrometeAssetSourceAttribute(
            PrometeAssetSourceAttribute.KindPackage,
            "Web.plain.prmtpak"
        )
        {
            Environment = PrometeAssetSourceAttribute.EnvironmentWeb,
            Package = "plain",
        };
        var assembly = new FakeAttributeAssembly("Web", other, package, plain);

        WebPackageFonts
            .FindKey(assembly, PrometeAssetSourceAttribute.KindPackage, Location)!
            .Bytes.Should()
            .Equal(ObfuscationTestData.KeyBytes(1));
        WebPackageFonts
            .FindKey(assembly, PrometeAssetSourceAttribute.KindPackage, "Web.extra.prmtpak")!
            .Bytes.Should()
            .Equal(ObfuscationTestData.KeyBytes(2));
        WebPackageFonts
            .FindKey(assembly, PrometeAssetSourceAttribute.KindPackage, "Web.plain.prmtpak")
            .Should()
            .BeNull();
        WebPackageFonts
            .FindKey(assembly, PrometeAssetSourceAttribute.KindPackage, "Web.MAIN.prmtpak")
            .Should()
            .BeNull("序数比較");
        WebPackageFonts
            .FindKey(assembly, PrometeAssetSourceAttribute.KindEmbeddedPackage, Location)
            .Should()
            .BeNull("種類が違う");
        WebPackageFonts
            .FindKey(
                new FakeAttributeAssembly("Web"),
                PrometeAssetSourceAttribute.KindPackage,
                Location
            )
            .Should()
            .BeNull();
    }

    [Fact]
    public void FindKey_MalformedKey_ShouldThrowFormat()
    {
        var assembly = new FakeAttributeAssembly("Web", WebPackage("bad"));

        var act = () =>
            WebPackageFonts.FindKey(assembly, PrometeAssetSourceAttribute.KindPackage, Location);

        act.Should().Throw<FormatException>().Where(e => e.Message.Contains("'Web'"));
    }

    [Fact]
    public void PreparePackage_ShouldExtractFontsUsingKeyFromAttribute()
    {
        File.WriteAllBytes(Path.Combine(_root.Path, Location), Encrypted());
        var assembly = new FakeAttributeAssembly("Web", WebPackage(ObfuscationTestData.KeyHex(1)));

        var extracted = WebPackageFonts.PreparePackage(assembly, _root.Path, Location);

        var expected = Path.GetFullPath(
            Path.Combine(
                WebPackageFonts.GetFontDirectory(_root.Path, Location),
                "assets",
                "fonts",
                "ui.ttf"
            )
        );
        extracted.Should().Equal(expected);
        File.ReadAllBytes(expected).Should().Equal(FontBytes);
    }

    [Fact]
    public void PreparePackage_UnencryptedWithoutAttribute_ShouldStillExtract()
    {
        File.WriteAllBytes(
            Path.Combine(_root.Path, Location),
            ObfuscationTestData.Write(
                null,
                ("assets/fonts/ui.ttf", FontBytes, AssetCompression.Never)
            )
        );

        var extracted = WebPackageFonts.PreparePackage(
            new FakeAttributeAssembly("Web"),
            _root.Path,
            Location
        );

        extracted.Should().ContainSingle();
    }

    [Fact]
    public void PreparePackage_EncryptedWithoutKeyAttribute_ShouldThrowArgument()
    {
        File.WriteAllBytes(Path.Combine(_root.Path, Location), Encrypted());

        var act = () =>
            WebPackageFonts.PreparePackage(new FakeAttributeAssembly("Web"), _root.Path, Location);

        act.Should().Throw<ArgumentException>().Where(e => e.ParamName == "key");
    }

    [Fact]
    public void PrepareEmbeddedPackage_ShouldExtractFontsUsingKeyFromAttribute()
    {
        var assembly = new FakeAttributeAssembly(
            "Web",
            WebEmbeddedPackage(ObfuscationTestData.KeyHex(1))
        ).WithResource(Location, Encrypted());

        var extracted = WebPackageFonts.PrepareEmbeddedPackage(assembly, _root.Path, Location);

        extracted.Should().ContainSingle();
        File.ReadAllBytes(extracted[0]).Should().Equal(FontBytes);
        extracted[0]
            .Should()
            .StartWith(Path.GetFullPath(WebPackageFonts.GetFontDirectory(_root.Path, Location)));
    }

    [Fact]
    public void PrepareEmbeddedPackage_ShouldNotUseKeyOfFilePackageWithSameName()
    {
        // 種類 (Package と EmbeddedPackage) が違う属性の鍵は使わない
        var assembly = new FakeAttributeAssembly(
            "Web",
            WebPackage(ObfuscationTestData.KeyHex(1))
        ).WithResource(Location, Encrypted());

        var act = () => WebPackageFonts.PrepareEmbeddedPackage(assembly, _root.Path, Location);

        act.Should().Throw<ArgumentException>().Where(e => e.ParamName == "key");
    }

    [Fact]
    public void ExtractedFonts_ShouldBeFoundThroughTryGetFilePath()
    {
        File.WriteAllBytes(Path.Combine(_root.Path, Location), Encrypted());
        var attribute = WebPackage(ObfuscationTestData.KeyHex(1));
        var assembly = new FakeAttributeAssembly("Web", attribute);
        var extracted = WebPackageFonts.PreparePackage(assembly, _root.Path, Location);

        var source = (IFileBackedAssetSource)
            new WebAssetManifestLoader(_root.Path).CreateSource(assembly, attribute);

        source.TryGetFilePath("assets/fonts/ui.ttf", out var fullPath).Should().BeTrue();
        fullPath.Should().Be(extracted[0]);
        ((IDisposable)source).Dispose();
    }

    [Fact]
    public void PrometeJs_ShouldPassAssemblyToPreparePackageFonts()
    {
        // promete.js は package エントリの assembly (Promete.Web.targets が書く) を JSExport に渡し、C# が属性から鍵を探す
        var script = File.ReadAllText(
            Path.Combine(MSBuildWorkspace.RepoRoot, "Promete.Web", "wwwroot", "promete.js")
        );

        script.Should().Contain("PreparePackageFonts(entry.assembly,");
        script.Should().Contain("PrepareEmbeddedPackageFonts(entry.assembly, entry.resource)");
    }

    [Fact]
    public void WebRuntimeAssembly_ShouldNotDependOnBclCryptography()
    {
        typeof(WebPackageAssetSource)
            .Assembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .Should()
            .NotContain(name => name != null && name.StartsWith("System.Security.Cryptography"));
    }

    private static PrometeAssetSourceAttribute WebPackage(string? key) =>
        new(PrometeAssetSourceAttribute.KindPackage, Location)
        {
            Environment = PrometeAssetSourceAttribute.EnvironmentWeb,
            Package = "main",
            Key = key,
        };

    private static PrometeAssetSourceAttribute WebEmbeddedPackage(string? key) =>
        new(PrometeAssetSourceAttribute.KindEmbeddedPackage, Location)
        {
            Environment = PrometeAssetSourceAttribute.EnvironmentWeb,
            Package = "main",
            Key = key,
        };

    private static byte[] Encrypted() =>
        ObfuscationTestData.Write(
            ObfuscationTestData.KeyBytes(1),
            ("assets/a.txt", Encoding.UTF8.GetBytes("alpha"), AssetCompression.Never),
            ("assets/fonts/ui.ttf", FontBytes, AssetCompression.Auto)
        );
}
