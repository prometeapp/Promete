using FluentAssertions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Promete.AssetPacker.Tasks;
using Promete.Test.AssetsApi;

namespace Promete.Test.AssetsBuild;

/// <summary>
/// <see cref="ResolvePrometeAssets"/> の、難読化をパッケージ単位で決めることの検査 (<c>PROMETE1009</c>) と、
/// パッケージの一覧 (<see cref="ResolvePrometeAssets.ResolvedPackages"/>) のテスト。
/// </summary>
public sealed class ResolvePrometeAssetsObfuscateTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly string _project;

    public ResolvePrometeAssetsObfuscateTests()
    {
        _project = Path.Combine(_dir.Path, "Game");
        Directory.CreateDirectory(_project);
        foreach (var name in new[] { "a.txt", "b.txt", "c.txt", "d.txt" })
            File.WriteAllText(Path.Combine(_project, name), name);
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void ResolvedPackages_ShouldListPackagesWithObfuscateInOrdinalOrder()
    {
        var (task, engine) = Run(
            Item("a.txt", package: "main", obfuscate: "true"),
            Item("b.txt", package: "extra"),
            Item("c.txt", package: "main", obfuscate: "TRUE"),
            Item("d.txt", package: "Zeta", obfuscate: "false")
        );

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
        task.ResolvedPackages.Select(p => p.ItemSpec).Should().Equal("Zeta", "extra", "main");
        task.ResolvedPackages.Select(p => p.GetMetadata("Obfuscate"))
            .Should()
            .Equal("false", "false", "true");
    }

    [Fact]
    public void ResolvedPackages_DefaultPackage_ShouldBeMain()
    {
        var (task, _) = Run(Item("a.txt"));

        task.ResolvedPackages.Should().ContainSingle().Which.ItemSpec.Should().Be("main");
        task.ResolvedPackages[0].GetMetadata("Obfuscate").Should().Be("false");
    }

    [Fact]
    public void ResolvedPackages_Empty_ShouldBeEmpty()
    {
        var (task, _) = Run();

        task.Result.Should().BeTrue();
        task.ResolvedPackages.Should().BeEmpty();
    }

    [Fact]
    public void ObfuscateMismatchInOnePackage_ShouldReportPROMETE1009Once()
    {
        var (task, engine) = Run(
            Item("a.txt", package: "main", obfuscate: "true"),
            Item("b.txt", package: "main"),
            Item("c.txt", package: "main", obfuscate: "false"),
            Item("d.txt", package: "extra", obfuscate: "true")
        );

        task.Result.Should().BeFalse();
        engine.ErrorCodes.Should().Equal("PROMETE1009");
        var message = engine.Errors[0].Message;
        message.Should().Contain("'main'", "どのパッケージかが分かること");
        message
            .Should()
            .Contain("a.txt")
            .And.Contain("b.txt", "揃っていない item の例を挙げること");
        message.Should().Contain("Obfuscate");
    }

    [Fact]
    public void ObfuscateMismatchInTwoPackages_ShouldReportEachPackage()
    {
        var (_, engine) = Run(
            Item("a.txt", package: "main", obfuscate: "true"),
            Item("b.txt", package: "main"),
            Item("c.txt", package: "extra", obfuscate: "true"),
            Item("d.txt", package: "extra")
        );

        engine.ErrorCodes.Should().Equal("PROMETE1009", "PROMETE1009");
        engine.Errors.Select(e => e.Message).Should().Contain(m => m.Contains("'extra'"));
        engine.Errors.Select(e => e.Message).Should().Contain(m => m.Contains("'main'"));
    }

    [Fact]
    public void DifferentObfuscateAcrossPackages_ShouldBeAllowed()
    {
        var (task, engine) = Run(
            Item("a.txt", package: "main", obfuscate: "true"),
            Item("b.txt", package: "extra", obfuscate: "false")
        );

        task.Result.Should().BeTrue();
        engine.Errors.Should().BeEmpty();
    }

    [Fact]
    public void ObfuscateMismatch_ShouldNotHideOtherErrors()
    {
        var (_, engine) = Run(
            Item("a.txt", package: "main", obfuscate: "true"),
            Item("b.txt", package: "main"),
            Item("missing.txt", package: "main")
        );

        engine.ErrorCodes.Should().BeEquivalentTo("PROMETE1007", "PROMETE1009");
    }

    private (TaskResult Task, FakeBuildEngine Engine) Run(params ITaskItem[] items)
    {
        var engine = new FakeBuildEngine();
        var task = new ResolvePrometeAssets
        {
            BuildEngine = engine,
            Assets = items,
            ProjectDirectory = _project,
        };
        var result = task.Execute();
        return (new TaskResult(result, task.ResolvedPackages), engine);
    }

    private static TaskItem Item(string itemSpec, string? package = null, string? obfuscate = null)
    {
        var item = new TaskItem(itemSpec);
        if (package is not null)
            item.SetMetadata("Package", package);
        if (obfuscate is not null)
            item.SetMetadata("Obfuscate", obfuscate);
        return item;
    }

    private sealed record TaskResult(bool Result, ITaskItem[] ResolvedPackages);
}
