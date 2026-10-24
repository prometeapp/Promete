using System;
using System.Buffers;
using System.IO;
using System.Threading;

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
    private readonly Stream _inner;
    private readonly ChaCha20 _cipher;
    private int _disposed;

    /// <summary>
    /// 内側のストリームを、鍵と nonce で復号しながら読むストリームを作ります。
    /// </summary>
    /// <param name="inner">暗号化されたバイト列を読む、読み取りと seek ができるストリーム。所有権はこのストリームに移ります。</param>
    /// <param name="key">鍵 (32 バイト)。</param>
    /// <param name="nonce">nonce (12 バイト)。</param>
    /// <remarks>
    /// 所有権は、<paramref name="inner"/> の検証を通った時点でこのストリームに移ります。それより後で失敗したとき
    /// (鍵や nonce の長さが違う場合) は、<paramref name="inner"/> を閉じてから例外を投げます。
    /// 引数が <see langword="null"/> の場合と、<paramref name="inner"/> が読み取りか seek をできない場合は、所有権を受け取る前の失敗なので、
    /// <paramref name="inner"/> は閉じません (呼び出し側が閉じてください)。
    /// </remarks>
    /// <exception cref="ArgumentNullException">引数が <see langword="null"/> の場合 (<paramref name="inner"/> は閉じない)。</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="inner"/> が読み取りか seek をできない場合 (<paramref name="inner"/> は閉じない)。<paramref name="key"/> または <paramref name="nonce"/> の長さが違う場合 (<paramref name="inner"/> は閉じてから投げる)。
    /// </exception>
    public DecryptingStream(Stream inner, byte[] key, byte[] nonce)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(nonce);
        if (!inner.CanRead || !inner.CanSeek)
            throw new ArgumentException(
                "読み取りと seek ができるストリームが必要です。",
                nameof(inner)
            );

        // ここから所有権を受け取る。以降の失敗では inner を閉じてから投げる
        try
        {
            _cipher = new ChaCha20(key, nonce);
        }
        catch
        {
            inner.Dispose();
            throw;
        }

        _inner = inner;
    }

    /// <inheritdoc />
    public override bool CanRead => !IsDisposed;

    /// <inheritdoc />
    public override bool CanSeek => !IsDisposed;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length
    {
        get
        {
            ThrowIfDisposed();
            return _inner.Length;
        }
    }

    /// <inheritdoc />
    public override long Position
    {
        get
        {
            ThrowIfDisposed();
            return _inner.Position;
        }
        set
        {
            ThrowIfDisposed();
            _inner.Position = value;
        }
    }

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ThrowIfDisposed();

        // 内側の位置が、そのまま鍵ストリームの位置になる
        var position = _inner.Position;
        var read = _inner.Read(buffer, offset, count);
        _cipher.Transform(position, buffer, offset, read);
        return read;
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ThrowIfDisposed();

        // Transform は byte[] を取るので、一時配列で復号してから渡す
        var rented = ArrayPool<byte>.Shared.Rent(buffer.Length);
        try
        {
            var read = Read(rented, 0, buffer.Length);
            rented.AsSpan(0, read).CopyTo(buffer);
            return read;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();
        return _inner.Seek(offset, origin);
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
        // 内側のストリームを閉じるのは 1 回だけ
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            _inner.Dispose();

        base.Dispose(disposing);
    }

    /// <summary>
    /// 閉じられていたら <see cref="ObjectDisposedException"/> をスローします。
    /// </summary>
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(IsDisposed, this);
}
