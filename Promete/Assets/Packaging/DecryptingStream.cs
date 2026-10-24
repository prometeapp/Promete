using System;
using System.IO;

namespace Promete.Assets.Packaging;

/// <summary>
/// ChaCha20 で暗号化されたバイト列を、seek できる内側のストリームから、位置に応じて復号しながら読む、読み取り専用で seek できるストリームです。
/// </summary>
/// <remarks>
/// <para>
/// 内側のストリームの位置 <c>p</c> から読んだバイトを、鍵ストリームの位置 <c>p</c> (カウンタは 0 から) で復号します。
/// そのため、任意の位置へ seek して部分的に読めます。アセットパッケージの、暗号化した無圧縮のエントリを読むときに
/// <see cref="PackageEntryStream"/> を包んで使います。圧縮したエントリでは、展開の前段に置きます (パッケージは圧縮してから暗号化しているため)。
/// </para>
/// <para>
/// <see cref="Length"/>、<see cref="Position"/>、<see cref="Seek"/> は内側のストリームに任せます (末尾より後ろへの seek と、そこでの読み出しが 0 を返すことも含む)。
/// 内側のストリームは、このストリームが閉じるときに閉じます (2 回目の Dispose は何もしない)。閉じた後は <see cref="CanRead"/> / <see cref="CanSeek"/> が
/// <see langword="false"/> になり、読み出し・seek・<see cref="Length"/>・<see cref="Position"/> は <see cref="ObjectDisposedException"/> をスローします。
/// </para>
/// <para>1 つのストリームはスレッド安全ではありません (鍵ストリームの作業用の配列をストリームごとに持ちます)。</para>
/// </remarks>
internal sealed class DecryptingStream : Stream
{
    /// <summary>
    /// 内側のストリームを、鍵と nonce で復号しながら読むストリームを作ります。
    /// </summary>
    /// <param name="inner">暗号化されたバイト列を読む、読み取りと seek ができるストリーム。所有権はこのストリームに移ります。</param>
    /// <param name="key">鍵 (32 バイト)。</param>
    /// <param name="nonce">nonce (12 バイト)。</param>
    /// <exception cref="ArgumentNullException">引数が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="inner"/> が読み取りか seek をできない場合。<paramref name="key"/> または <paramref name="nonce"/> の長さが違う場合。
    /// </exception>
    public DecryptingStream(Stream inner, byte[] key, byte[] nonce)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public override bool CanRead => throw new NotImplementedException();

    /// <inheritdoc />
    public override bool CanSeek => throw new NotImplementedException();

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotImplementedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public override void Flush() { }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("このストリームは読み取り専用です。");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("このストリームは読み取り専用です。");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        // TODO(Assets Phase 5): 内側のストリームを 1 回だけ閉じる
        base.Dispose(disposing);
    }
}
