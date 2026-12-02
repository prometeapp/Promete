using System;

namespace Promete.Graphics;

/// <summary>
/// カスタムシェーダープログラムを表します。
/// <see cref="Create"/> でビルダーを生成し、<see cref="Vertex"/>・<see cref="Fragment"/> で
/// ソースコードを設定した後、<see cref="Compile"/> でコンパイルしてください。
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
    /// <remarks>
    /// ノードの描画では、この値に合わせて <see cref="BlendMode"/> の係数が調整されます。
    /// false のままだと <see cref="BlendMode.Multiply"/> や <see cref="BlendMode.Screen"/> は正しく合成されないため、
    /// これらを使う場合は true にしてください。
    /// ポストプロセス (<see cref="IScreenBlitter"/>) ではブレンディングを行わないため、この値は使われません。
    /// </remarks>
    public bool PremultipliedOutput { get; private set; }

    /// <summary>新しい <see cref="ShaderProgram"/> ビルダーを生成します。</summary>
    /// <returns></returns>
    public static ShaderProgram Create() => new();

    /// <summary>頂点シェーダーのソースコードを設定します。</summary>
    /// <returns></returns>
    public ShaderProgram Vertex(string source)
    {
        VertexShaderSource = source;
        return this;
    }

    /// <summary>フラグメントシェーダーのソースコードを設定します。</summary>
    /// <returns></returns>
    public ShaderProgram Fragment(string source)
    {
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
}
