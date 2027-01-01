using System;
using System.ComponentModel;
using Promete.Graphics.Rendering;

namespace Promete.Graphics;

/// <summary>
/// フラグメント側の処理だけで書ける、スプライト用のシェーダープログラムを表します (v2.5~)。
/// <see cref="Create"/> でビルダーを生成し、<see cref="Effect"/> でソースコードを設定した後、
/// <see cref="Compile"/> でコンパイルしてください。
/// </summary>
public sealed class SpriteShaderProgram : ShaderProgram
{
    private SpriteShaderProgram()
    {
        VertexShaderSource = SpriteShaderSource.BuildVertex(0);
        PremultipliedOutput = true;
    }

    /// <summary><see cref="Effect"/> で設定した GLSL のソースコードを取得します。</summary>
    public string? EffectSource { get; private set; }

    /// <summary>元の絵の上下左右に広げて描くテクセル数を取得します。既定値は 0 です。</summary>
    public int Padding { get; private set; }

    /// <summary>新しい <see cref="SpriteShaderProgram"/> ビルダーを生成します。</summary>
    /// <returns></returns>
    public static new SpriteShaderProgram Create() => new();

    /// <summary>描画する位置ごとの色を決める GLSL のソースコードを設定します。</summary>
    /// <param name="source">
    /// <c>vec4 effect(vec2 uv)</c> 関数と、使用する uniform の宣言を含む GLSL のソースコード。
    /// </param>
    /// <returns></returns>
    public SpriteShaderProgram Effect(string source)
    {
        ArgumentNullException.ThrowIfNull(source);

        EffectSource = source;
        FragmentShaderSource = SpriteShaderSource.BuildFragment(source);
        return this;
    }

    /// <summary>元の絵の上下左右に広げて描くテクセル数を設定します。</summary>
    /// <param name="texels">広げるテクセル数。</param>
    /// <returns></returns>
    public SpriteShaderProgram WithPadding(int texels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(texels);

        Padding = texels;
        VertexShaderSource = SpriteShaderSource.BuildVertex(texels);
        return this;
    }

    /// <inheritdoc/>
    public override SpriteShaderProgram Compile()
    {
        if (EffectSource is null)
            throw new InvalidOperationException("effect 関数のソースコードが設定されていません。");

        base.Compile();
        return this;
    }

    /// <summary>スプライト用のシェーダーでは使えません。</summary>
    /// <returns></returns>
    /// <exception cref="NotSupportedException">常にスローされます。</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ShaderProgram Vertex(string source) => throw CreateBuilderException();

    /// <summary>スプライト用のシェーダーでは使えません。<see cref="Effect"/> を使ってください。</summary>
    /// <returns></returns>
    /// <exception cref="NotSupportedException">常にスローされます。</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ShaderProgram Fragment(string source) => throw CreateBuilderException();

    /// <summary>スプライト用のシェーダーでは使えません。</summary>
    /// <returns></returns>
    /// <exception cref="NotSupportedException">常にスローされます。</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ShaderProgram WithPremultipliedOutput(bool value = true) =>
        throw CreateBuilderException();

    /// <summary>
    /// <paramref name="shader"/> がスプライト用のシェーダーである場合に、対応していない描画対象であることを示す例外をスローします。
    /// </summary>
    /// <param name="shader">調べるシェーダー。</param>
    /// <param name="target">描画対象の名前。</param>
    internal static void ThrowIfUsedFor(ShaderProgram? shader, string target)
    {
        if (shader is SpriteShaderProgram)
            throw new NotSupportedException(
                $"{nameof(SpriteShaderProgram)} は {target} では使えません。"
            );
    }

    private static NotSupportedException CreateBuilderException() =>
        new(
            $"{nameof(SpriteShaderProgram)} では、Vertex・Fragment・WithPremultipliedOutput を使えません。"
        );
}
