using FluentAssertions;
using Promete.Graphics;
using Promete.Graphics.Rendering.Vulkan;
using Silk.NET.Shaderc;

namespace Promete.Test;

/// <summary>
/// <see cref="BlendMode"/> の係数と、シェーダーの出力形式に合わせた変換のテスト。
/// </summary>
public class BlendModeTests
{
    [Fact]
    public void Normalをストレートアルファ向けに変換すると従来の係数になる()
    {
        var straight = BlendMode.Normal.ToStraightAlpha();

        // 合成モード導入前に全ランナーが使っていた設定
        straight
            .Should()
            .Be(
                new BlendMode(
                    BlendFactor.SrcAlpha,
                    BlendFactor.OneMinusSrcAlpha,
                    BlendOperation.Add,
                    BlendFactor.One,
                    BlendFactor.OneMinusSrcAlpha,
                    BlendOperation.Add
                )
            );
    }

    [Fact]
    public void AddとSubtractはソースの係数だけがSrcAlphaに置き換わる()
    {
        BlendMode.Add.ToStraightAlpha().ColorSrcFactor.Should().Be(BlendFactor.SrcAlpha);
        BlendMode.Add.ToStraightAlpha().ColorDstFactor.Should().Be(BlendFactor.One);

        var subtract = BlendMode.Subtract.ToStraightAlpha();
        subtract.ColorSrcFactor.Should().Be(BlendFactor.SrcAlpha);
        subtract.ColorOperation.Should().Be(BlendOperation.ReverseSubtract);
    }

    [Fact]
    public void ソースの係数がOne以外なら変換しない()
    {
        BlendMode.Multiply.ToStraightAlpha().Should().BeSameAs(BlendMode.Multiply);
    }

    [Fact]
    public void 変換結果は使い回される()
    {
        BlendMode.Normal.ToStraightAlpha().Should().BeSameAs(BlendMode.Normal.ToStraightAlpha());
    }

    [Fact]
    public void Resolveはpremultiplied出力なら自身を返す()
    {
        BlendMode.Screen.Resolve(premultipliedOutput: true).Should().BeSameAs(BlendMode.Screen);
        BlendMode
            .Screen.Resolve(premultipliedOutput: false)
            .Should()
            .Be(BlendMode.Screen.ToStraightAlpha());
    }

    [Fact]
    public void 同じ係数のBlendModeは等しい()
    {
        var custom = BlendMode.Normal with { ColorDstFactor = BlendFactor.OneMinusSrcAlpha };

        custom.Should().Be(BlendMode.Normal);
        custom.GetHashCode().Should().Be(BlendMode.Normal.GetHashCode());
    }

    [Fact]
    public void ShaderProgramの出力形式は既定でストレートアルファ()
    {
        var shader = ShaderProgram.Create();

        shader.PremultipliedOutput.Should().BeFalse();
        shader.WithPremultipliedOutput().PremultipliedOutput.Should().BeTrue();
    }

    [Theory]
    [InlineData("texture_instanced.frag", ShaderKind.FragmentShader)]
    [InlineData("primitive.frag", ShaderKind.FragmentShader)]
    [InlineData("pie.frag", ShaderKind.FragmentShader)]
    [InlineData("deformed.frag", ShaderKind.FragmentShader)]
    [InlineData("masked.frag", ShaderKind.FragmentShader)]
    public void Premultiplied出力に変えたVulkan用シェーダーがコンパイルできる(
        string name,
        ShaderKind kind
    )
    {
        using var compiler = new VulkanShaderCompiler();
        var source = EmbeddedResource.GetResourceAsString(
            $"Promete.Resources.shaders.vulkan.{name}"
        );

        var act = () => compiler.Compile(source, kind, name);

        act.Should().NotThrow();
    }
}
