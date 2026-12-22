using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Promete.Graphics;
using Promete.Graphics.Rendering;
using Promete.Graphics.Rendering.Commands;
using Promete.Nodes;

namespace Promete.Test;

public class TypedContainerTests
{
    [Fact]
    public void Foreach_ShouldEnumerateChildrenAsTInInsertionOrder()
    {
        // Arrange
        var removed = new Enemy(99);
        var container = new TypedContainer<Enemy> { new Enemy(2), removed };
        container.AddRange(new Enemy(3), new Enemy(4));
        container.Insert(0, new Enemy(1));

        // Act
        container.Remove(removed);
        var hps = new List<int>();
        foreach (var enemy in container)
            hps.Add(enemy.Hp);

        // Assert
        hps.Should().Equal(1, 2, 3, 4);
        container.Where(e => e.Hp > 2).Should().HaveCount(2);
        container[0].Hp.Should().Be(1);
    }

    [Fact]
    public void AutoSizeAndTrim_ShouldClipOnlyOwnChildren()
    {
        // Arrange
        var texture = new Texture2D(1, (16, 16), _ => { });
        var container = new TypedContainer<Enemy>(isTrimmable: true)
        {
            new Enemy(1, texture) { Size = (10, 20), Location = (5, 5) },
        };
        container.AutoSize = true;
        container.Location = (100, 50);
        var root = new Container { container, new Sprite(texture) };

        var captured = new List<IRenderCommand>();
        var queue = new RenderCommandQueue();
        queue.RegisterRunner(new CapturingRunner<BeginTrimCommand>(captured));
        queue.RegisterRunner(new CapturingRunner<DrawTextureBatchedCommand>(captured));
        queue.RegisterRunner(new CapturingRunner<EndTrimCommand>(captured));

        // Act
        root.BeforeRender();
        root.Collect(queue, new RenderContext { WindowSize = (640, 480) });
        queue.ProcessAndFlush();

        // Assert
        captured
            .Select(c => c.GetType())
            .Should()
            .Equal(
                typeof(BeginTrimCommand),
                typeof(DrawTextureBatchedCommand),
                typeof(EndTrimCommand),
                typeof(DrawTextureBatchedCommand)
            );
        var begin = (BeginTrimCommand)captured[0];
        begin.X.Should().Be(100);
        begin.Y.Should().Be(50);
        begin.Width.Should().Be(15);
        begin.Height.Should().Be(25);
        ((EndTrimCommand)captured[2]).WasEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData("container.Add({0});", "sprite", "node")]
    [InlineData("container.Insert(0, {0});", "sprite", "node")]
    [InlineData("container.AddRange({0}, {0});", "sprite", "node")]
    [InlineData("container.AddRange({0});", "sprites", "nodes")]
    public void AddingNodeOtherThanT_ShouldNotCompile(
        string statement,
        string validArgument,
        string invalidArgument
    )
    {
        GetCompileErrors(statement.Replace("{0}", validArgument)).Should().BeEmpty();

        var errors = GetCompileErrors(statement.Replace("{0}", invalidArgument));
        errors.Should().NotBeEmpty();
        errors.Should().OnlyContain(e => e.Id == "CS1503", "引数の型の不一致で拒否されるはず");
        errors.Should().OnlyContain(e => GetSourceText(e) == invalidArgument);
    }

    [Fact]
    public void Children_ShouldAddNodesAndKeepChainableType()
    {
        // Arrange
        IEnumerable<Enemy> more = [new Enemy(3), new Enemy(4)];

        // Act
        TypedContainer<Enemy> container = new TypedContainer<Enemy>()
            .Children(new Enemy(1), new Enemy(2))
            .Children(more)
            .Name("enemies");

        // Assert
        container.Select(e => e.Hp).Should().Equal(1, 2, 3, 4);
        container.Name.Should().Be("enemies");
    }

    [Fact]
    public void Children_OnContainerTypes_ShouldKeepReceiverType()
    {
        // Arrange
        static IEnumerable<Node> CreateNodes() => [new Sprite(), new Container()];
        static IEnumerable<Sprite> CreateSprites() => [new Sprite()];

        // Act
        Container container = new Container()
            .Children(new Sprite(), new Container())
            .Children(CreateNodes())
            .Children(CreateSprites());
        StackContainer stack = new StackContainer()
            .Children(new Sprite(), new Container())
            .Children(CreateNodes())
            .Children(CreateSprites());

        // Assert
        container.Count.Should().Be(5);
        stack.Count.Should().Be(5);
    }

    [Theory]
    [InlineData("container.Children({0});", "sprite", "node")]
    [InlineData("container.Children(sprite, {0});", "sprite", "node")]
    [InlineData("container.Children({0});", "sprites", "nodes")]
    public void Children_WithNodeOtherThanT_ShouldNotCompile(
        string statement,
        string validArgument,
        string invalidArgument
    )
    {
        GetCompileErrors(statement.Replace("{0}", validArgument)).Should().BeEmpty();
        GetCompileErrors(statement.Replace("{0}", invalidArgument)).Should().NotBeEmpty();
    }

    private static string GetSourceText(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan);

    private static List<Diagnostic> GetCompileErrors(string statement)
    {
        var source = $$"""
            using System.Collections.Generic;
            using Promete.Nodes;

            public static class Target
            {
                public static void Run(
                    TypedContainer<Sprite> container,
                    Sprite sprite,
                    Node node,
                    IEnumerable<Sprite> sprites,
                    IEnumerable<Node> nodes
                )
                {
                    {{statement}}
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p));

        return CSharpCompilation
            .Create(
                "TypedContainerUsage",
                [CSharpSyntaxTree.ParseText(source)],
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            )
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
    }

    private sealed class Enemy(int hp, Texture2D? texture = null) : Sprite(texture)
    {
        public int Hp { get; } = hp;
    }

    private sealed class CapturingRunner<T>(List<IRenderCommand> sink) : CommandRunner<T>
        where T : IRenderCommand
    {
        public override void Execute(T command) => sink.Add(command);
    }
}
