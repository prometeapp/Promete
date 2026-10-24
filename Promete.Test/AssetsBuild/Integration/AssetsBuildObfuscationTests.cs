// Promete.Web は browser 専用のアセンブリだが、ここではマニフェストの解析 (ブラウザに依存しない部分) だけを使う
#pragma warning disable CA1416

using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using Promete.Assets;
using Promete.Test.AssetsApi;
using Promete.Web.Assets;

namespace Promete.Test.AssetsBuild.Integration;

/// <summary>
/// <c>PrometeAsset</c> の <c>Obfuscate="true"</c> で、パッケージが難読化 (暗号化) され、鍵がアセンブリの属性に埋め込まれることの統合テスト。
/// 鍵の自動生成 (obj/ への保存と使い回し、<c>dotnet clean</c> での作り直し) と、固定の鍵 (<c>PrometeAssetKey</c>) を見る。
/// </summary>
[Collection(MSBuildCollection.Name)]
[Trait("Category", MSBuildCollection.Category)]
public sealed class AssetsBuildObfuscationTests : IDisposable
{
    private const string SecretContent = "bravo-unique-secret-content";

    private readonly MSBuildWorkspace _ws = new();

    public void Dispose() => _ws.Dispose();

    private string IntermediatePackage =>
        Path.Combine(_ws.IntermediateDirectory("Game"), "Game.main.prmtpak");

    private string OutputPackage => Path.Combine(_ws.OutputDirectory("Game"), "Game.main.prmtpak");

    private string KeyFile =>
        Path.Combine(_ws.IntermediateDirectory("Game"), "Game.promete-assets.key");

    private string Fingerprint =>
        Path.Combine(_ws.IntermediateDirectory("Game"), "Game.promete-assets.fingerprint");

    [Fact]
    public void Obfuscate_ShouldEncryptPackageAndEmbedKey()
    {
        var project = CreateGame(obfuscate: true);

        var build = _ws.Build(project).EnsureSucceeded();

        build.HasAnyAssetsDiagnostic().Should().BeFalse(build.ToString());
        var bytes = File.ReadAllBytes(OutputPackage);
        ObfuscationTestData.HeaderFlags(bytes).Should().Be(RawPackageLayout.HeaderFlagTocEncrypted);
        ObfuscationTestData
            .Contains(bytes, "assets/a.txt"u8.ToArray())
            .Should()
            .BeFalse("バイナリエディタで開いてもパスが見えない");
        ObfuscationTestData.Contains(bytes, "assets/sub/b.txt"u8.ToArray()).Should().BeFalse();
        ObfuscationTestData
            .Contains(bytes, Encoding.UTF8.GetBytes(SecretContent))
            .Should()
            .BeFalse();

        var key = File.ReadAllText(KeyFile);
        key.Should().MatchRegex("^[0-9a-f]{64}$");
        _ws.ReadAssemblyInfo("Game")
            .Should()
            .Contain(
                $"PrometeAssetSourceAttribute(\"Package\", \"Game.main.prmtpak\", Environment=\"Desktop\", Package=\"main\", Key=\"{key}\")"
            );
        using var source = new PackageAssetSource(OutputPackage, key: AssetPackageKey.Parse(key));
        source.OpenRead("assets/sub/b.txt").ReadAllText().Should().Be(SecretContent);
    }

    [Fact]
    public void Obfuscate_AppShouldReadWithEmbeddedKey()
    {
        var project = CreateGame(obfuscate: true);
        _ws.Build(project).EnsureSucceeded();
        var dll = Path.Combine(_ws.OutputDirectory("Game"), "Game.dll");

        var entry = MSBuildWorkspace.RunApp(
            dll,
            "entry",
            "assets/a.txt",
            "assets/sub/b.txt",
            "assets/missing.txt"
        );
        var byName = MSBuildWorkspace.RunApp(dll, "Game", "assets/a.txt");

        entry.Lines("STARTUP").Should().BeEmpty(entry.ToString());
        entry.Lines("SOURCES").Should().Equal("SOURCES PackageAssetSource");
        entry.Lines("READ").Should().Equal("READ 1 alpha", $"READ 2 {SecretContent}");
        entry.Lines("ERROR").Should().Equal("ERROR 3 FileNotFoundException");
        byName.Lines("READ").Should().Equal("READ 1 alpha");
    }

    [Fact]
    public void AutoKey_ShouldBeReusedAndPackageNotRewritten()
    {
        var project = CreateGame(obfuscate: true);
        _ws.Build(project).EnsureSucceeded();
        var key = File.ReadAllText(KeyFile);
        var packageWrittenAt = File.GetLastWriteTimeUtc(IntermediatePackage);
        var keyWrittenAt = File.GetLastWriteTimeUtc(KeyFile);
        var assemblyInfo = Path.Combine(_ws.IntermediateDirectory("Game"), "Game.AssemblyInfo.cs");
        var assemblyInfoWrittenAt = File.GetLastWriteTimeUtc(assemblyInfo);

        _ws.Build(project).EnsureSucceeded();

        File.ReadAllText(KeyFile).Should().Be(key, "obj/ の鍵を使い回す");
        File.GetLastWriteTimeUtc(KeyFile).Should().Be(keyWrittenAt);
        File.GetLastWriteTimeUtc(IntermediatePackage)
            .Should()
            .Be(packageWrittenAt, "鍵が変わらなければ作り直さない");
        File.GetLastWriteTimeUtc(assemblyInfo)
            .Should()
            .Be(assemblyInfoWrittenAt, "鍵が変わらなければ属性 (AssemblyInfo) も作り直さない");
    }

    [Fact]
    public void AutoKey_ShouldBeRegisteredForClean()
    {
        var project = CreateGame(obfuscate: true);
        _ws.Build(project).EnsureSucceeded();

        var fileList = File.ReadAllLines(
            Path.Combine(_ws.IntermediateDirectory("Game"), "Game.csproj.FileListAbsolute.txt")
        );

        fileList
            .Should()
            .Contain(line => line.EndsWith("Game.promete-assets.key", StringComparison.Ordinal));
    }

    [Fact]
    public void Clean_ShouldRegenerateKeyAndRebuildPackage()
    {
        var project = CreateGame(obfuscate: true);
        _ws.Build(project).EnsureSucceeded();
        var oldKey = File.ReadAllText(KeyFile);
        var oldPackage = File.ReadAllBytes(OutputPackage);

        _ws.Clean(project).EnsureSucceeded();
        File.Exists(KeyFile).Should().BeFalse("dotnet clean で消える");
        _ws.Build(project).EnsureSucceeded();

        var newKey = File.ReadAllText(KeyFile);
        newKey.Should().NotBe(oldKey);
        File.ReadAllBytes(OutputPackage).Should().NotEqual(oldPackage);
        _ws.ReadAssemblyInfo("Game").Should().Contain($"Key=\"{newKey}\"");
        MSBuildWorkspace
            .RunApp(Path.Combine(_ws.OutputDirectory("Game"), "Game.dll"), "entry", "assets/a.txt")
            .Lines("READ")
            .Should()
            .Equal("READ 1 alpha");
    }

    [Fact]
    public void DeletedKeyFile_ShouldRebuildPackageWithNewKey()
    {
        var project = CreateGame(obfuscate: true);
        _ws.Build(project).EnsureSucceeded();
        var oldKey = File.ReadAllText(KeyFile);
        var oldPackage = File.ReadAllBytes(OutputPackage);

        File.Delete(KeyFile);
        _ws.Build(project).EnsureSucceeded();

        var newKey = File.ReadAllText(KeyFile);
        newKey.Should().NotBe(oldKey);
        File.ReadAllBytes(OutputPackage)
            .Should()
            .NotEqual(oldPackage, "鍵を変えるとパッケージが作り直される");
        MSBuildWorkspace
            .RunApp(Path.Combine(_ws.OutputDirectory("Game"), "Game.dll"), "entry", "assets/a.txt")
            .Lines("READ")
            .Should()
            .Equal("READ 1 alpha");
    }

    [Fact]
    public void FixedKey_ShouldBeEmbeddedButNotSavedOrWrittenToFingerprint()
    {
        var hex = ObfuscationTestData.KeyHex(1);
        var project = CreateGame(
            obfuscate: true,
            $"<PrometeAssetKey>{hex.ToUpperInvariant()}</PrometeAssetKey>"
        );

        var build = _ws.Build(project).EnsureSucceeded();

        build.HasAnyAssetsDiagnostic().Should().BeFalse(build.ToString());
        File.Exists(KeyFile).Should().BeFalse("固定の鍵は obj/ に保存しない");
        _ws.ReadAssemblyInfo("Game").Should().Contain($"Key=\"{hex}\"", "小文字にそろえて埋め込む");
        var fingerprint = File.ReadAllText(Fingerprint);
        fingerprint.Should().NotContainEquivalentOf(hex, "指紋のファイルに鍵そのものを書かない");
        File.ReadAllLines(Fingerprint)
            .Should()
            .Contain(l => Regex.IsMatch(l, "^key=[0-9a-f]{32}$"));
        build.Output.Should().NotContainEquivalentOf(hex, "ビルドのログに鍵を出さない");
        using var source = new PackageAssetSource(OutputPackage, key: ObfuscationTestData.Key(1));
        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
    }

    [Fact]
    public void ChangingFixedKey_ShouldRebuildPackage()
    {
        var project = CreateGame(
            obfuscate: true,
            $"<PrometeAssetKey>{ObfuscationTestData.KeyHex(1)}</PrometeAssetKey>"
        );
        _ws.Build(project).EnsureSucceeded();
        var oldPackage = File.ReadAllBytes(OutputPackage);
        var oldFingerprint = File.ReadAllText(Fingerprint);

        // アセットのファイルには触れず、鍵だけを変える (日付では変更が分からない)
        CreateGame(
            obfuscate: true,
            $"<PrometeAssetKey>{ObfuscationTestData.KeyHex(2)}</PrometeAssetKey>",
            writeAssets: false
        );
        _ws.Build(project).EnsureSucceeded();

        File.ReadAllBytes(OutputPackage).Should().NotEqual(oldPackage);
        File.ReadAllText(Fingerprint).Should().NotBe(oldFingerprint, "鍵の指紋が変わる");
        _ws.ReadAssemblyInfo("Game").Should().Contain($"Key=\"{ObfuscationTestData.KeyHex(2)}\"");
        using var source = new PackageAssetSource(OutputPackage, key: ObfuscationTestData.Key(2));
        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
        MSBuildWorkspace
            .RunApp(Path.Combine(_ws.OutputDirectory("Game"), "Game.dll"), "entry", "assets/a.txt")
            .Lines("READ")
            .Should()
            .Equal("READ 1 alpha");
    }

    [Fact]
    public void FixedKey_FromEnvironmentVariable_ShouldBeUsed()
    {
        var hex = ObfuscationTestData.KeyHex(3);
        var project = CreateGame(obfuscate: true);

        _ws.Build(project, new Dictionary<string, string> { ["PrometeAssetKey"] = hex })
            .EnsureSucceeded();

        File.Exists(KeyFile).Should().BeFalse();
        _ws.ReadAssemblyInfo("Game").Should().Contain($"Key=\"{hex}\"");
        using var source = new PackageAssetSource(OutputPackage, key: ObfuscationTestData.Key(3));
        source.OpenRead("assets/a.txt").ReadAllText().Should().Be("alpha");
    }

    [Fact]
    public void InvalidFixedKey_ShouldFailWithPROMETE1030WithoutEchoingIt()
    {
        const string invalid = "my-secret-passphrase-that-is-not-hex";
        var project = CreateGame(obfuscate: true, $"<PrometeAssetKey>{invalid}</PrometeAssetKey>");

        var build = _ws.Build(project);

        build.Succeeded.Should().BeFalse();
        build.HasDiagnostic("PROMETE1030").Should().BeTrue(build.ToString());
        build.Output.Should().NotContain(invalid);
    }

    [Fact]
    public void ObfuscateMismatchInPackage_ShouldFailWithPROMETE1009()
    {
        _ws.Write("Game/assets/a.txt", "alpha");
        _ws.Write("Game/assets/b.txt", "bravo");
        var project = _ws.CreateDesktopProject(
            "Game",
            "<PrometeAssetMode>Package</PrometeAssetMode>",
            """
            <PrometeAsset Include="assets/a.txt" Obfuscate="true" />
            <PrometeAsset Include="assets/b.txt" />
            """
        );

        var build = _ws.Build(project);

        build.Succeeded.Should().BeFalse();
        build.HasDiagnostic("PROMETE1009").Should().BeTrue(build.ToString());
    }

    [Fact]
    public void OnlyObfuscatedPackage_ShouldCarryKey()
    {
        _ws.Write("Game/assets/a.txt", "alpha");
        _ws.Write("Game/extra/b.txt", "bravo");
        var project = _ws.CreateDesktopProject(
            "Game",
            "<PrometeAssetMode>Package</PrometeAssetMode>",
            """
            <PrometeAsset Include="assets/**" Obfuscate="true" />
            <PrometeAsset Include="extra/**" Package="extra" />
            """
        );

        _ws.Build(project).EnsureSucceeded();

        var info = _ws.ReadAssemblyInfo("Game");
        info.Should()
            .Contain(
                "PrometeAssetSourceAttribute(\"Package\", \"Game.extra.prmtpak\", Environment=\"Desktop\", Package=\"extra\")]"
            );
        info.Should().Contain($"Package=\"main\", Key=\"{File.ReadAllText(KeyFile)}\")");
        RawPackage
            .Parse(
                File.ReadAllBytes(Path.Combine(_ws.OutputDirectory("Game"), "Game.extra.prmtpak"))
            )
            .Flags.Should()
            .Be(0u);
        MSBuildWorkspace
            .RunApp(
                Path.Combine(_ws.OutputDirectory("Game"), "Game.dll"),
                "entry",
                "assets/a.txt",
                "extra/b.txt"
            )
            .Lines("READ")
            .Should()
            .Equal("READ 1 alpha", "READ 2 bravo");
    }

    [Fact]
    public void NoObfuscate_ShouldNotCreateKey()
    {
        var project = CreateGame(obfuscate: false);

        _ws.Build(project).EnsureSucceeded();

        File.Exists(KeyFile).Should().BeFalse("難読化するパッケージが無ければ鍵を作らない");
        _ws.ReadAssemblyInfo("Game").Should().NotContain("Key=");
        File.ReadAllLines(Fingerprint).Should().Contain("key=");
        RawPackage.Parse(File.ReadAllBytes(OutputPackage)).Flags.Should().Be(0u);
    }

    [Fact]
    public void FolderMode_ShouldIgnoreObfuscate()
    {
        var project = CreateGame(obfuscate: true, mode: "Folder");

        var build = _ws.Build(project).EnsureSucceeded();

        build.HasAnyAssetsDiagnostic().Should().BeFalse(build.ToString());
        File.Exists(KeyFile)
            .Should()
            .BeFalse("Folder モードはパッケージを作らないので鍵も要らない");
        _ws.ReadAssemblyInfo("Game").Should().NotContain("Key=");
        MSBuildWorkspace
            .RunApp(Path.Combine(_ws.OutputDirectory("Game"), "Game.dll"), "entry", "assets/a.txt")
            .Lines("READ")
            .Should()
            .Equal("READ 1 alpha");
    }

    [Fact]
    public void Embed_Obfuscate_ShouldEmbedEncryptedPackageAndKey()
    {
        var project = CreateGame(obfuscate: true, "<PrometeAssetEmbed>true</PrometeAssetEmbed>");

        _ws.Build(project).EnsureSucceeded();

        var key = File.ReadAllText(KeyFile);
        _ws.ReadAssemblyInfo("Game")
            .Should()
            .Contain(
                $"PrometeAssetSourceAttribute(\"EmbeddedPackage\", \"Game.main.prmtpak\", Environment=\"Desktop\", Package=\"main\", Key=\"{key}\")"
            );
        var dll = Path.Combine(_ws.OutputDirectory("Game"), "Game.dll");
        var dllBytes = File.ReadAllBytes(dll);
        ObfuscationTestData
            .Contains(dllBytes, Encoding.UTF8.GetBytes(SecretContent))
            .Should()
            .BeFalse();
        ObfuscationTestData.Contains(dllBytes, "assets/sub/b.txt"u8.ToArray()).Should().BeFalse();
        MSBuildWorkspace
            .RunApp(dll, "entry", "assets/sub/b.txt")
            .Lines("READ")
            .Should()
            .Equal($"READ 1 {SecretContent}");
    }

    [Fact]
    public void Web_PackageMode_Obfuscate_ShouldEmbedKeyAndListAssemblyInManifest()
    {
        _ws.Write("Web/assets/a.txt", "alpha");
        _ws.Write("Web/assets/fonts/ui.ttf", "ttf");
        var project = _ws.CreateWebProject(
            "Web",
            withPrometeWeb: true,
            "<PrometeAssetMode>Package</PrometeAssetMode>",
            """<PrometeAsset Include="assets/**" Obfuscate="true" />"""
        );

        var build = _ws.Build(project).EnsureSucceeded();

        build.HasAnyAssetsDiagnostic().Should().BeFalse(build.ToString());
        var key = File.ReadAllText(
            Path.Combine(_ws.IntermediateDirectory("Web"), "Web.promete-assets.key")
        );
        _ws.ReadAssemblyInfo("Web")
            .Should()
            .Contain(
                $"PrometeAssetSourceAttribute(\"Package\", \"Web.main.prmtpak\", Environment=\"Web\", Package=\"main\", Key=\"{key}\")"
            );
        var manifest = WebAssetManifest.Parse(
            File.ReadAllBytes(
                Path.Combine(_ws.IntermediateDirectory("Web"), "promete", "promete-assets.json")
            ),
            "'promete-assets.json'"
        );
        manifest
            .Should()
            .Equal(
                new WebAssetManifestEntry("package", "/Web.main.prmtpak", null, "main", "Web", null)
            );
        var package = File.ReadAllBytes(
            Path.Combine(_ws.IntermediateDirectory("Web"), "Web.main.prmtpak")
        );
        ObfuscationTestData
            .HeaderFlags(package)
            .Should()
            .Be(RawPackageLayout.HeaderFlagTocEncrypted);
        ObfuscationTestData.Contains(package, "assets/fonts/ui.ttf"u8.ToArray()).Should().BeFalse();
    }

    [Fact]
    public void Web_FolderMode_ShouldIgnoreObfuscate()
    {
        _ws.Write("Web/assets/a.txt", "alpha");
        var project = _ws.CreateWebProject(
            "Web",
            withPrometeWeb: true,
            items: """<PrometeAsset Include="assets/**" Obfuscate="true" />"""
        );

        var build = _ws.Build(project).EnsureSucceeded();

        build.HasAnyAssetsDiagnostic().Should().BeFalse(build.ToString());
        File.Exists(Path.Combine(_ws.IntermediateDirectory("Web"), "Web.promete-assets.key"))
            .Should()
            .BeFalse();
        _ws.ReadAssemblyInfo("Web").Should().NotContain("Key=");
    }

    /// <summary>
    /// assets/a.txt と assets/sub/b.txt (中身は <see cref="SecretContent"/>) を持つ Game を作る。
    /// <paramref name="writeAssets"/> が <see langword="false"/> なら、csproj (と Program.cs) だけを書き換える。
    /// </summary>
    private string CreateGame(
        bool obfuscate,
        string properties = "",
        string mode = "Package",
        bool writeAssets = true
    )
    {
        if (writeAssets)
        {
            _ws.Write("Game/assets/a.txt", "alpha");
            _ws.Write("Game/assets/sub/b.txt", SecretContent);
        }

        var obfuscateAttribute = obfuscate ? " Obfuscate=\"true\"" : string.Empty;
        return _ws.CreateDesktopProject(
            "Game",
            $"<PrometeAssetMode>{mode}</PrometeAssetMode>{properties}",
            $"""<PrometeAsset Include="assets/**"{obfuscateAttribute} />"""
        );
    }
}
