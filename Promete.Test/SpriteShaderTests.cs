using FluentAssertions;
using Promete.Graphics;
using Promete.Graphics.Rendering;
using Promete.Nodes;

namespace Promete.Test;

/// <summary>
/// <see cref="SpriteShaderProgram"/> のテスト。
/// </summary>
public class SpriteShaderTests
{
    private const string Effect = "vec4 effect(vec2 uv)\n{\n    return source(uv);\n}";

    [Fact]
    public void effect関数を埋め込んだGLSLを組み立てる()
    {
        var shader = SpriteShaderProgram.Create().Effect(Effect);

        shader.EffectSource.Should().Be(Effect);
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
        var shader = SpriteShaderProgram.Create().Effect(Effect);

        shader
            .FragmentShaderSource!.ReplaceLineEndings("\n")
            .Should()
            .Contain("#line 1\n" + Effect.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void paddingの既定値は0()
    {
        var shader = SpriteShaderProgram.Create();

        shader.Padding.Should().Be(0);
        shader.VertexShaderSource.Should().Contain("float(0)");
    }

    [Fact]
    public void paddingはeffectより先でも後でも指定できる()
    {
        var before = SpriteShaderProgram.Create().WithPadding(3).Effect(Effect);
        var after = SpriteShaderProgram.Create().Effect(Effect).WithPadding(3);

        foreach (var shader in new[] { before, after })
        {
            shader.Padding.Should().Be(3);
            shader.VertexShaderSource.Should().Contain("float(3)");
            shader.FragmentShaderSource.Should().Contain(Effect);
        }
    }

    [Fact]
    public void 出力はpremultipliedとして扱う()
    {
        SpriteShaderProgram.Create().PremultipliedOutput.Should().BeTrue();
    }

    [Fact]
    public void 不正な引数は例外になる()
    {
        var shader = SpriteShaderProgram.Create();

        shader.Invoking(s => s.Effect(null!)).Should().Throw<ArgumentNullException>();
        shader.Invoking(s => s.WithPadding(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void effectを設定せずにコンパイルすると例外になる()
    {
        SpriteShaderProgram
            .Create()
            .Invoking(s => s.Compile())
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("*effect*");
    }

    [Fact]
    public void シェーダー全体を書くためのメソッドは基底の型から呼んでも例外になる()
    {
        ShaderProgram shader = SpriteShaderProgram.Create().Effect(Effect);

        shader.Invoking(s => s.Vertex("")).Should().Throw<NotSupportedException>();
        shader.Invoking(s => s.Fragment("")).Should().Throw<NotSupportedException>();
        shader
            .Invoking(s => s.WithPremultipliedOutput(false))
            .Should()
            .Throw<NotSupportedException>();
    }

    [Fact]
    public void 対応していない描画対象ではスプライト用のシェーダーだけが例外になる()
    {
        var sprite = () =>
            SpriteShaderProgram.ThrowIfUsedFor(SpriteShaderProgram.Create(), "PieSprite");
        var custom = () => SpriteShaderProgram.ThrowIfUsedFor(ShaderProgram.Create(), "PieSprite");
        var none = () => SpriteShaderProgram.ThrowIfUsedFor(null, "PieSprite");

        sprite.Should().Throw<NotSupportedException>().WithMessage("*PieSprite*");
        custom.Should().NotThrow();
        none.Should().NotThrow();
    }

    [Fact]
    public void NineSliceSpriteはpaddingのあるシェーダーを受け付けない()
    {
        var piece = new Texture2D(1, (4, 4), _ => { });
        var texture = new Texture9Sliced([.. Enumerable.Repeat(piece, 9)], (12, 12));
        var node = new NineSliceSprite(texture).Size(24, 24);
        var queue = new RenderCommandQueue();
        var context = new RenderContext { WindowSize = (640, 480) };

        node.Material = new Material(SpriteShaderProgram.Create().Effect(Effect));
        node.Invoking(n => n.Collect(queue, context)).Should().NotThrow();

        node.Material = new Material(SpriteShaderProgram.Create().Effect(Effect).WithPadding(1));
        node.Invoking(n => n.Collect(queue, context)).Should().Throw<NotSupportedException>();
    }
}
