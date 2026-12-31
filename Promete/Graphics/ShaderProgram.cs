using System;
using Promete.Graphics.Rendering;

namespace Promete.Graphics;

/// <summary>
/// カスタムシェーダープログラムを表します。
/// <see cref="Create"/> でビルダーを生成し、<see cref="Vertex"/>・<see cref="Fragment"/> で
/// ソースコードを設定した後、<see cref="Compile"/> でコンパイルしてください。
/// スプライト用のシェーダーは、<see cref="CreateSprite"/> で作れます (v2.5~)。
/// </summary>
/// <remarks>
/// <see cref="Compile"/> はメインスレッド上かつ GL コンテキストが有効な状態
/// （<c>OnStart()</c> 以降）で呼び出してください。
/// </remarks>
public sealed class ShaderProgram : IDisposable
{
    private Action<ShaderProgram>? _onDispose;

    private ShaderProgram() { }

    /// <summary>頂点シェーダーのソースコードを取得します。</summary>
    public string? VertexShaderSource { get; private set; }

    /// <summary>フラグメントシェーダーのソースコードを取得します。</summary>
    public string? FragmentShaderSource { get; private set; }

    /// <summary>コンパイル済みシェーダープログラムのバックエンドハンドルを取得します。</summary>
    public int Handle { get; private set; }

    /// <summary>
    /// このシェーダーが premultiplied alpha (RGB にアルファを掛け済みの色) を出力するかどうかを取得します (v2.4~)。
    /// 既定値は false (ストレートアルファ) です。
    /// </summary>
    public bool PremultipliedOutput { get; private set; }

    /// <summary>
    /// <see cref="CreateSprite"/> に渡した GLSL のソースコードを取得します (v2.5~)。
    /// スプライト用のシェーダーでない場合は null です。
    /// </summary>
    public string? SpriteEffectSource { get; private init; }

    /// <summary>
    /// スプライト用のシェーダーが、元の絵の上下左右に広げて描くテクセル数を取得します (v2.5~)。
    /// </summary>
    public int SpritePadding { get; private init; }

    /// <summary>新しい <see cref="ShaderProgram"/> ビルダーを生成します。</summary>
    /// <returns></returns>
    public static ShaderProgram Create() => new();

    /// <summary>
    /// スプライト用のシェーダーのビルダーを、フラグメント側の処理だけから生成します (v2.5~)。
    /// </summary>
    /// <param name="effectSource">
    /// <c>vec4 effect(vec2 uv)</c> 関数と、使用する uniform の宣言を含む GLSL のソースコード。
    /// </param>
    /// <param name="padding">元の絵の上下左右に広げて描くテクセル数。</param>
    /// <returns></returns>
    public static ShaderProgram CreateSprite(string effectSource, int padding = 0)
    {
        ArgumentNullException.ThrowIfNull(effectSource);
        ArgumentOutOfRangeException.ThrowIfNegative(padding);

        return new ShaderProgram
        {
            SpriteEffectSource = effectSource,
            SpritePadding = padding,
            VertexShaderSource = SpriteShaderSource.BuildVertex(padding),
            FragmentShaderSource = SpriteShaderSource.BuildFragment(effectSource),
            PremultipliedOutput = true,
        };
    }

    /// <summary>頂点シェーダーのソースコードを設定します。</summary>
    /// <returns></returns>
    public ShaderProgram Vertex(string source)
    {
        ThrowIfSpriteShader();
        VertexShaderSource = source;
        return this;
    }

    /// <summary>フラグメントシェーダーのソースコードを設定します。</summary>
    /// <returns></returns>
    public ShaderProgram Fragment(string source)
    {
        ThrowIfSpriteShader();
        FragmentShaderSource = source;
        return this;
    }

    /// <summary>
    /// このシェーダーが premultiplied alpha を出力するかどうかを設定します (v2.4~)。
    /// </summary>
    /// <param name="value">premultiplied alpha を出力する場合は true。</param>
    /// <returns></returns>
    public ShaderProgram WithPremultipliedOutput(bool value = true)
    {
        ThrowIfSpriteShader();
        PremultipliedOutput = value;
        return this;
    }

    /// <summary>
    /// シェーダーをコンパイルします。
    /// 内部で <see cref="IShaderFactory"/> を取得し、バックエンドに処理を委譲します。
    /// </summary>
    /// <returns></returns>
    public ShaderProgram Compile()
    {
        PrometeApp.Current.GetPlugin<IShaderFactory>().Compile(this);
        return this;
    }

    /// <summary>
    /// コンパイル済みデータを設定します。<see cref="IShaderFactory"/> の実装のみが呼び出します。
    /// </summary>
    public void SetCompiledData(int handle, Action<ShaderProgram> onDispose)
    {
        Handle = handle;
        _onDispose = onDispose;
    }

    /// <summary>GPU リソースを解放します。</summary>
    public void Dispose() => _onDispose?.Invoke(this);

    /// <summary>
    /// スプライト用のシェーダーである場合に、対応していない描画対象であることを示す例外をスローします。
    /// </summary>
    /// <param name="target">描画対象の名前。</param>
    internal void ThrowIfSpriteShaderUsedFor(string target)
    {
        if (SpriteEffectSource is not null)
            throw new NotSupportedException(
                $"ShaderProgram.CreateSprite で作ったシェーダーは {target} では使えません。"
            );
    }

    private void ThrowIfSpriteShader()
    {
        if (SpriteEffectSource is not null)
            throw new InvalidOperationException(
                "ShaderProgram.CreateSprite で作ったシェーダーには、Vertex・Fragment・WithPremultipliedOutput を使えません。"
            );
    }
}
