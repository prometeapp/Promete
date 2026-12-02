using System;
using System.Drawing;

namespace Promete.Graphics;

/// <summary>
/// 描画内容をテクスチャとして保持する低レイヤー描画ターゲットです。
/// バックエンドに依存しない抽象として設計されています。
/// </summary>
public sealed class RenderTexture : IDisposable
{
    private readonly IRenderTextureProvider _provider;
    private bool _disposed;
    private Texture2D _texture;

    /// <summary>
    /// <see cref="RenderTexture"/> を生成します。
    /// 通常は <see cref="IRenderTextureProvider.Create"/> を使用してください。バックエンドの実装向けです。
    /// </summary>
    /// <param name="size">サイズ。</param>
    /// <param name="texture">描画先のテクスチャ。</param>
    /// <param name="provider">このテクスチャを管理するプロバイダ。</param>
    public RenderTexture(VectorInt size, Texture2D texture, IRenderTextureProvider provider)
    {
        Size = size;
        Texture = texture;
        _provider = provider;
    }

    /// <summary>
    /// レンダリング結果のテクスチャを取得します。
    /// 設定は、<see cref="IRenderTextureProvider.Resize"/> でテクスチャを作り直したバックエンドが行います。
    /// </summary>
    /// <remarks>
    /// 透明でクリアした描画先にノードを合成すると、色は premultiplied alpha で格納されます。
    /// そのため、設定されたテクスチャは常に <see cref="Texture2D.IsPremultiplied"/> が true になります (v2.4~)。
    /// </remarks>
    public Texture2D Texture
    {
        get => _texture;
        set => _texture = value with { IsPremultiplied = true };
    }

    /// <summary>
    /// このテクスチャのサイズを取得します。
    /// </summary>
    public VectorInt Size { get; internal set; }

    /// <summary>
    /// このテクスチャへのキャプチャを開始します。
    /// </summary>
    /// <param name="clearColor">クリアする色。null の場合はクリアしない。</param>
    /// <returns>Dispose() でキャプチャを終了するスコープ。</returns>
    /// <remarks>
    /// 中身は premultiplied alpha で格納されるため、クリアする色も RGB にアルファを掛けてから渡します (v2.4~)。
    /// <see cref="Color.Transparent"/> (白・アルファ 0) は、黒・アルファ 0 としてクリアされます。
    /// </remarks>
    public IDisposable BeginCapture(Color? clearColor = null) =>
        _provider.BeginCapture(this, clearColor is { } c ? Premultiply(c) : null);

    /// <summary>
    /// サイズを変更します。
    /// </summary>
    public void Resize(VectorInt newSize)
    {
        Size = newSize;
        _provider.Resize(this, newSize);
    }

    /// <summary>
    /// このオブジェクトが保持する GL リソースを解放します。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _provider.Release(this);
    }

    /// <summary>
    /// クリアする色を premultiply せずにキャプチャを開始します。
    /// 画面用のテクスチャで <see cref="PrometeApp.BackgroundColor"/> の見た目を従来どおりに保つために使います。
    /// </summary>
    /// <remarks>
    /// 画面への転送ではアルファが捨てられ、RGB だけが表示されます。背景色をそのまま格納しておけば、
    /// premultiplied alpha で重ねたノードの結果も v2.4 より前と同じ色になります。
    /// </remarks>
    internal IDisposable BeginCaptureWithStraightClearColor(Color? clearColor) =>
        _provider.BeginCapture(this, clearColor);

    private static Color Premultiply(Color c) =>
        c.A == 255
            ? c
            : Color.FromArgb(
                c.A,
                ((c.R * c.A) + 127) / 255,
                ((c.G * c.A) + 127) / 255,
                ((c.B * c.A) + 127) / 255
            );
}
