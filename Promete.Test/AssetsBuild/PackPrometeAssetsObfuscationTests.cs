using FluentAssertions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Promete.AssetPacker.Tasks;
using Promete.Assets;
using Promete.Test.AssetsApi;

namespace Promete.Test.AssetsBuild;

/// <summary>
/// <see cref="PackPrometeAssets"/> が、<c>Obfuscate</c> のパッケージを <see cref="PackPrometeAssets.ObfuscationKey"/> で暗号化することのテスト。
/// </summary>
public sealed class PackPrometeAssetsObfuscationTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly string _output;

    public PackPrometeAssetsObfuscationTests()
    {
        _output = Path.Combine(_dir.Path, "obj");
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void ObfuscatedPackage_ShouldBeEncryptedWithTheKey()
    {
        var a = _dir.CreateFile("src/a.txt", "alpha");

        var (task, engine) = Run(
            ObfuscationTestData.KeyHex(1),
            Resolved(a, "assets/a.txt", obfuscate: "true")
        );

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        task.Packages.Should().ContainSingle().Which.GetMetadata("Obfuscate").Should().Be("true");
        var bytes = File.ReadAllBytes(Path.Combine(_output, "Game.main.prmtpak"));
        ObfuscationTestData.HeaderFlags(bytes).Should().Be(RawPackageLayout.HeaderFlagTocEncrypted);
        ObfuscationTestData.Contains(bytes, "assets/a.txt"u8.ToArray()).Should().BeFalse();
        ObfuscationTestData.Contains(bytes, "alpha"u8.ToArray()).Should().BeFalse();
        using var source = new PackageAssetSource(
            Path.Combine(_output, "Game.main.prmtpak"),
            key: ObfuscationTestData.Key(1)
        );
        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
    }

    [Fact]
    public void UpperCaseKey_ShouldBeAccepted()
    {
        var a = _dir.CreateFile("src/a.txt", "alpha");

        var (task, _) = Run(
            ObfuscationTestData.KeyHex(1).ToUpperInvariant(),
            Resolved(a, "a.txt", obfuscate: "true")
        );

        task.Result.Should().BeTrue();
        using var source = new PackageAssetSource(
            Path.Combine(_output, "Game.main.prmtpak"),
            key: ObfuscationTestData.Key(1)
        );
        source.OpenRead("a.txt").ReadAllText().Should().Be("alpha");
    }

    [Fact]
    public void OnlyObfuscatedPackages_ShouldBeEncrypted()
    {
        var a = _dir.CreateFile("src/a.txt", "alpha");
        var b = _dir.CreateFile("src/b.txt", "bravo");

        var (task, engine) = Run(
            ObfuscationTestData.KeyHex(1),
            Resolved(a, "a.txt", package: "main", obfuscate: "true"),
            Resolved(b, "b.txt", package: "extra", obfuscate: "false")
        );

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        task.Packages.Select(p => (p.GetMetadata("PackageName"), p.GetMetadata("Obfuscate")))
            .Should()
            .Equal(("extra", "false"), ("main", "true"));
        using var extra = new PackageAssetSource(Path.Combine(_output, "Game.extra.prmtpak"));
        extra.OpenRead("b.txt").ReadAllText().Should().Be("bravo");
        RawPackage
            .Parse(File.ReadAllBytes(Path.Combine(_output, "Game.extra.prmtpak")))
            .Flags.Should()
            .Be(0u);
        ObfuscationTestData
            .HeaderFlags(File.ReadAllBytes(Path.Combine(_output, "Game.main.prmtpak")))
            .Should()
            .Be(RawPackageLayout.HeaderFlagTocEncrypted);
    }

    [Fact]
    public void KeyWithoutObfuscatedPackage_ShouldNotEncrypt()
    {
        var a = _dir.CreateFile("src/a.txt", "alpha");

        var (task, _) = Run(ObfuscationTestData.KeyHex(1), Resolved(a, "a.txt"));

        task.Result.Should().BeTrue();
        task.Packages.Single().GetMetadata("Obfuscate").Should().Be("false");
        RawPackage
            .Parse(File.ReadAllBytes(Path.Combine(_output, "Game.main.prmtpak")))
            .Flags.Should()
            .Be(0u);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-key")]
    public void ObfuscatedPackage_WithoutValidKey_ShouldReportPROMETE1020WithoutTheKey(string key)
    {
        var a = _dir.CreateFile("src/a.txt", "alpha");
        var b = _dir.CreateFile("src/b.txt", "bravo");

        var (task, engine) = Run(
            key,
            Resolved(a, "a.txt", package: "main", obfuscate: "true"),
            Resolved(b, "b.txt", package: "extra")
        );

        task.Result.Should().BeFalse();
        engine.ErrorCodes.Should().Equal("PROMETE1020");
        if (key.Length > 0)
            engine.Errors[0].Message.Should().NotContain(key);
        File.Exists(Path.Combine(_output, "Game.main.prmtpak"))
            .Should()
            .BeFalse("鍵が無ければ、そのパッケージは書き出さない");
        File.Exists(Path.Combine(_output, "Game.extra.prmtpak"))
            .Should()
            .BeTrue("他のパッケージは書き出す");
        task.Packages.Select(p => p.GetMetadata("PackageName")).Should().Equal("extra");
    }

    [Fact]
    public void SameInputsAndKey_ShouldWriteSameBytes()
    {
        var a = _dir.CreateFile("src/a.txt", new string('a', 5000));
        var b = _dir.CreateFile("src/b.png", "png");
        var items = new[]
        {
            Resolved(a, "a.txt", obfuscate: "true"),
            Resolved(b, "b.png", obfuscate: "true"),
        };

        Run(ObfuscationTestData.KeyHex(1), items);
        var first = File.ReadAllBytes(Path.Combine(_output, "Game.main.prmtpak"));
        Run(ObfuscationTestData.KeyHex(1), items.Reverse().ToArray());
        var second = File.ReadAllBytes(Path.Combine(_output, "Game.main.prmtpak"));
        Run(ObfuscationTestData.KeyHex(2), items);
        var otherKey = File.ReadAllBytes(Path.Combine(_output, "Game.main.prmtpak"));

        second.Should().Equal(first, "同じ入力と鍵からは同じパッケージ (再現可能なビルド)");
        otherKey.Should().NotEqual(first, "鍵を変えるとパッケージが変わる");
    }

    private (TaskResult Task, FakeBuildEngine Engine) Run(string key, params ITaskItem[] items)
    {
        var engine = new FakeBuildEngine();
        var task = new PackPrometeAssets
        {
            BuildEngine = engine,
            Assets = items,
            OutputDirectory = _output,
            FileNamePrefix = "Game.",
            FileExtension = ".prmtpak",
            ObfuscationKey = key,
        };
        var result = task.Execute();
        return (new TaskResult(result, task.Packages), engine);
    }

    private static TaskItem Resolved(
        string fullPath,
        string logicalPath,
        string package = "main",
        string obfuscate = "false"
    )
    {
        var item = new TaskItem(fullPath);
        item.SetMetadata("LogicalPath", logicalPath);
        item.SetMetadata("Package", package);
        item.SetMetadata("Compress", "auto");
        item.SetMetadata("Obfuscate", obfuscate);
        return item;
    }

    private sealed record TaskResult(bool Result, ITaskItem[] Packages);
}
