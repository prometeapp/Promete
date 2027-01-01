using System;
using Promete.Graphics.Rendering;

namespace Promete.Graphics;

/// <summary>
/// カスタムシェーダープログラムを表します。
/// <see cref="Create"/> でビルダーを生成し、<see cref="Vertex"/>・<see cref="Fragment"/> で
/// ソースコードを設定した後、<see cref="Compile"/> でコンパイルしてください。
/// スプライト用のシェーダーは、<see cref="SpriteShaderProgram"/> で作れます (v2.5~)。
/// </summary>
/// <remarks>
/// <see cref="Compile"/> はメインスレッド上かつ GL コンテキストが有効な状態
/// （<c>OnStart()</c> 以降）で呼び出してください。
/// </remarks>
public class ShaderProgram : IDisposable
{
    private Action<ShaderProgram>? _onDispose;

    private protected ShaderProgram() { }

    /// <summary>頂点シェーダーのソースコードを取得します。</summary>
    public string? VertexShaderSource { get; private protected set; }

    /// <summary>フラグメントシェーダーのソースコードを取得します。</summary>
    public string? FragmentShaderSource { get; private protected set; }

    /// <summary>コンパイル済みシェーダープログラムのバックエンドハンドルを取得します。</summary>
    public int Handle { get; private set; }

    /// <summary>
    /// このシェーダーが premultiplied alpha (RGB にアルファを掛け済みの色) を出力するかどうかを取得します (v2.4~)。
    /// 既定値は false (ストレートアルファ) です。
    /// </summary>
    public bool PremultipliedOutput { get; private protected set; }

    /// <summary>新しい <see cref="ShaderProgram"/> ビルダーを生成します。</summary>
    /// <returns></returns>
    public static ShaderProgram Create() => new();

    /// <summary>頂点シェーダーのソースコードを設定します。</summary>
    /// <returns></returns>
    public virtual ShaderProgram Vertex(string source)
    {
        VertexShaderSource = source;
        return this;
    }

    /// <summary>フラグメントシェーダーのソースコードを設定します。</summary>
    /// <returns></returns>
    public virtual ShaderProgram Fragment(string source)
    {
        FragmentShaderSource = source;
        return this;
    }

    /// <summary>
    /// このシェーダーが premultiplied alpha を出力するかどうかを設定します (v2.4~)。
    /// </summary>
    /// <param name="value">premultiplied alpha を出力する場合は true。</param>
    /// <returns></returns>
    public virtual ShaderProgram WithPremultipliedOutput(bool value = true)
    {
        PremultipliedOutput = value;
        return this;
    }

    /// <summary>
    /// シェーダーをコンパイルします。
    /// 内部で <see cref="IShaderFactory"/> を取得し、バックエンドに処理を委譲します。
    /// </summary>
    /// <returns></returns>
    public virtual ShaderProgram Compile()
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
}
