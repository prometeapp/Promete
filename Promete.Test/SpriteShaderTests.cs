using FluentAssertions;
using Promete.Graphics;
using Promete.Graphics.Rendering;
using Promete.Nodes;

namespace Promete.Test;

/// <summary>
/// <see cref="ShaderProgram.CreateSprite"/> のテスト。
/// </summary>
public class SpriteShaderTests
{
    private const string Effect = "vec4 effect(vec2 uv)\n{\n    return source(uv);\n}";

    [Fact]
    public void effect関数を埋め込んだGLSLを組み立てる()
    {
        var shader = ShaderProgram.CreateSprite(Effect);

        shader.SpriteEffectSource.Should().Be(Effect);
        shader.VertexShaderSource.Should().StartWith("#version 330 core").And.NotContain("${");
        shader
            .FragmentShaderSource.Should()
            .StartWith("#version 330 core")
            .And.Contain(Effect)
            .And.NotContain("${");
    }

    [Fact]
    public void 利用者のコードの直前で行番号を1に戻す()
    {
        var shader = ShaderProgram.CreateSprite(Effect);

        shader
            .FragmentShaderSource!.ReplaceLineEndings("\n")
            .Should()
            .Contain("#line 1\n" + Effect.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData(0, "float(0)")]
    [InlineData(3, "float(3)")]
    public void paddingを頂点シェーダーに埋め込む(int padding, string expected)
    {
        var shader = ShaderProgram.CreateSprite(Effect, padding);

        shader.SpritePadding.Should().Be(padding);
        shader.VertexShaderSource.Should().Contain(expected);
    }

    [Fact]
    public void 出力はpremultipliedとして扱う()
    {
        ShaderProgram.CreateSprite(Effect).PremultipliedOutput.Should().BeTrue();
    }

    [Fact]
    public void 不正な引数は例外になる()
    {
        var nullSource = () => ShaderProgram.CreateSprite(null!);
        var negativePadding = () => ShaderProgram.CreateSprite(Effect, -1);

        nullSource.Should().Throw<ArgumentNullException>();
        negativePadding.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ほかのビルダーのメソッドとは組み合わせられない()
    {
        var shader = ShaderProgram.CreateSprite(Effect);

        shader.Invoking(s => s.Vertex("")).Should().Throw<InvalidOperationException>();
        shader.Invoking(s => s.Fragment("")).Should().Throw<InvalidOperationException>();
        shader
            .Invoking(s => s.WithPremultipliedOutput(false))
            .Should()
            .Throw<InvalidOperationException>();
    }

    [Fact]
    public void 対応していない描画対象ではスプライト用のシェーダーだけが例外になる()
    {
        var sprite = ShaderProgram.CreateSprite(Effect);
        var custom = ShaderProgram.Create().Vertex("v").Fragment("f");

        sprite
            .Invoking(s => s.ThrowIfSpriteShaderUsedFor("PieSprite"))
            .Should()
            .Throw<NotSupportedException>()
            .WithMessage("*PieSprite*");
        custom.Invoking(s => s.ThrowIfSpriteShaderUsedFor("PieSprite")).Should().NotThrow();
    }

    [Fact]
    public void NineSliceSpriteはpaddingのあるシェーダーを受け付けない()
    {
        var piece = new Texture2D(1, (4, 4), _ => { });
        var texture = new Texture9Sliced([.. Enumerable.Repeat(piece, 9)], (12, 12));
        var node = new NineSliceSprite(texture).Size(24, 24);
        var queue = new RenderCommandQueue();
        var context = new RenderContext { WindowSize = (640, 480) };

        node.Material = new Material(ShaderProgram.CreateSprite(Effect));
        node.Invoking(n => n.Collect(queue, context)).Should().NotThrow();

        node.Material = new Material(ShaderProgram.CreateSprite(Effect, padding: 1));
        node.Invoking(n => n.Collect(queue, context)).Should().Throw<NotSupportedException>();
    }
}
