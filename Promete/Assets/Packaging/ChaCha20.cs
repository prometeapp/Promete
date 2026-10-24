using System;

#if PROMETE_ASSET_PACKER
namespace Promete.AssetPacker.Packaging;

#else
namespace Promete.Assets.Packaging;

#endif

/// <summary>
/// ChaCha20 (RFC 8439 の 2.4 節。認証タグの無い素のストリーム暗号) で、バイト列を任意の位置から暗号化・復号します。
/// </summary>
/// <remarks>
/// <para>
/// アセットパッケージの難読化に使います。リーダー (Promete、.NET 10) とライター (Promete.AssetPacker、netstandard2.0) の両方が、
/// このソースをリンクしてコンパイルします。両者がずれないようにするためです。
/// netstandard2.0 で追加のパッケージを要らないように、配列と <see cref="uint"/> の演算だけで書きます
/// (<c>Span</c>、<c>BinaryPrimitives</c>、<c>System.Security.Cryptography</c> は使いません)。
/// 名前空間は、ライターでは <c>Promete.AssetPacker.Packaging</c>、リーダーでは <c>Promete.Assets.Packaging</c> です
/// (テストから両方を区別して参照するため。シンボル <c>PROMETE_ASSET_PACKER</c> で切り替えます)。
/// </para>
/// <para>
/// 鍵ストリームは 64 バイトのブロック単位で作り、ブロック <c>i</c> のカウンタは <c>initialCounter + i</c> です。
/// そのため、ストリームの任意の位置から変換できます (seek したまま復号できる)。暗号化と復号は同じ操作 (鍵ストリームとの XOR) です。
/// カウンタは 32 ビットで、桁あふれする位置 (<see cref="MaxLength"/> 以降) は扱えません。
/// </para>
/// <para>
/// 改ざんは検知しません。暗号としての強さも問いません (鍵をアプリに埋め込む抑止策のため)。
/// インスタンスは作業用の配列を持つので、スレッド安全ではありません。スレッドやストリームごとに作ってください。
/// </para>
/// </remarks>
internal sealed class ChaCha20
{
    /// <summary>
    /// 鍵の大きさ (バイト)。
    /// </summary>
    public const int KeySize = 32;

    /// <summary>
    /// nonce の大きさ (バイト)。
    /// </summary>
    public const int NonceSize = 12;

    /// <summary>
    /// 鍵ストリームのブロックの大きさ (バイト)。
    /// </summary>
    public const int BlockSize = 64;

    /// <summary>
    /// 鍵と nonce から作った、カウンタを除く初期状態の 16 語。カウンタ (<c>[12]</c>) は鍵ストリームごとに書き換えます。
    /// </summary>
    private readonly uint[] _initialState = new uint[16];

    /// <summary>
    /// ブロック関数の作業用の 16 語。
    /// </summary>
    private readonly uint[] _workingState = new uint[16];

    /// <summary>
    /// 直前に計算した鍵ストリームのブロック (64 バイト)。
    /// </summary>
    private readonly byte[] _keyStream = new byte[BlockSize];

    /// <summary>
    /// ストリームの先頭のブロックのカウンタ。
    /// </summary>
    private readonly uint _initialCounter;

    /// <summary>
    /// <see cref="_keyStream"/> が保持しているブロックの番号。まだ計算していなければ -1。
    /// </summary>
    private long _cachedBlock = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChaCha20"/> class.
    /// </summary>
    /// <remarks>鍵と nonce はコピーして保持します。</remarks>
    /// <param name="key">鍵 (<see cref="KeySize"/> バイト)。</param>
    /// <param name="nonce">nonce (<see cref="NonceSize"/> バイト)。</param>
    /// <param name="initialCounter">ストリームの先頭のブロックのカウンタ。アセットパッケージでは常に 0 です (RFC 8439 のテストベクタは 1 を使います)。</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> または <paramref name="nonce"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> または <paramref name="nonce"/> の長さが違う場合。</exception>
    public ChaCha20(byte[] key, byte[] nonce, uint initialCounter = 0)
    {
        if (key is null)
            throw new ArgumentNullException(nameof(key));
        if (nonce is null)
            throw new ArgumentNullException(nameof(nonce));
        if (key.Length != KeySize)
            throw new ArgumentException(
                $"鍵の長さは {KeySize} バイトである必要があります。",
                nameof(key)
            );
        if (nonce.Length != NonceSize)
            throw new ArgumentException(
                $"nonce の長さは {NonceSize} バイトである必要があります。",
                nameof(nonce)
            );

        // "expand 32-byte k" の定数
        _initialState[0] = 0x61707865;
        _initialState[1] = 0x3320646e;
        _initialState[2] = 0x79622d32;
        _initialState[3] = 0x6b206574;

        for (var i = 0; i < 8; i++)
            _initialState[4 + i] = ReadUInt32LittleEndian(key, i * 4);

        _initialCounter = initialCounter;

        for (var i = 0; i < 3; i++)
            _initialState[13 + i] = ReadUInt32LittleEndian(nonce, i * 4);
    }

    /// <summary>
    /// 変換できるストリームの長さ (バイト) を取得します。<c>(2^32 - initialCounter) * 64</c> です。
    /// </summary>
    public long MaxLength => ((long)uint.MaxValue - _initialCounter + 1) * BlockSize;

    /// <summary>
    /// <paramref name="buffer"/> の範囲を、ストリームの位置 <paramref name="position"/> からの鍵ストリームと XOR します (その場で書き換えます)。
    /// </summary>
    /// <remarks>
    /// ブロックの途中から始まる範囲や、複数のブロックにまたがる範囲も扱えます。呼ぶ順序は問いません
    /// (同じ位置を 2 回変換すると元に戻ります)。<paramref name="count"/> が 0 のときは何もしません。
    /// </remarks>
    /// <param name="position">変換する範囲の先頭の、ストリームの中での位置 (バイト)。</param>
    /// <param name="buffer">変換するバイト列。</param>
    /// <param name="offset"><paramref name="buffer"/> の中の開始位置。</param>
    /// <param name="count">変換するバイト数。</param>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="position"/>、<paramref name="offset"/>、<paramref name="count"/> が負の場合。
    /// 範囲の末尾が <see cref="MaxLength"/> を超える (カウンタが桁あふれする) 場合。
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="offset"/> と <paramref name="count"/> が <paramref name="buffer"/> の範囲を超える場合。</exception>
    public void Transform(long position, byte[] buffer, int offset, int count)
    {
        if (buffer is null)
            throw new ArgumentNullException(nameof(buffer));
        if (position < 0)
            throw new ArgumentOutOfRangeException(
                nameof(position),
                "位置は 0 以上である必要があります。"
            );
        if (offset < 0)
            throw new ArgumentOutOfRangeException(
                nameof(offset),
                "開始位置は 0 以上である必要があります。"
            );
        if (count < 0)
            throw new ArgumentOutOfRangeException(
                nameof(count),
                "長さは 0 以上である必要があります。"
            );
        if (offset > buffer.Length - count)
            throw new ArgumentException("範囲がバッファの外にあります。", nameof(count));
        if (count == 0)
            return;
        if (count > MaxLength - position)
            throw new ArgumentOutOfRangeException(
                nameof(position),
                "カウンタが桁あふれする位置は扱えません。"
            );

        var done = 0;
        while (done < count)
        {
            var current = position + done;
            var block = current / BlockSize;
            var inBlock = (int)(current % BlockSize);

            if (_cachedBlock != block)
            {
                ComputeBlock((uint)((ulong)_initialCounter + (ulong)block));
                _cachedBlock = block;
            }

            var n = Math.Min(BlockSize - inBlock, count - done);
            for (var i = 0; i < n; i++)
                buffer[offset + done + i] ^= _keyStream[inBlock + i];

            done += n;
        }
    }

    /// <summary>
    /// 語の配列の 4 つの位置に、クォーターラウンドを適用します。
    /// </summary>
    /// <param name="x">作業用の 16 語。</param>
    /// <param name="a">位置 a。</param>
    /// <param name="b">位置 b。</param>
    /// <param name="c">位置 c。</param>
    /// <param name="d">位置 d。</param>
    private static void QuarterRound(uint[] x, int a, int b, int c, int d)
    {
        unchecked
        {
            x[a] += x[b];
            x[d] = RotateLeft(x[d] ^ x[a], 16);
            x[c] += x[d];
            x[b] = RotateLeft(x[b] ^ x[c], 12);
            x[a] += x[b];
            x[d] = RotateLeft(x[d] ^ x[a], 8);
            x[c] += x[d];
            x[b] = RotateLeft(x[b] ^ x[c], 7);
        }
    }

    /// <summary>
    /// 32 ビットの値を左に回転します。
    /// </summary>
    /// <param name="value">回転する値。</param>
    /// <param name="bits">回転するビット数 (1 から 31)。</param>
    /// <returns>回転した値。</returns>
    private static uint RotateLeft(uint value, int bits) =>
        (value << bits) | (value >> (32 - bits));

    /// <summary>
    /// バイト配列の指定位置から、リトルエンディアンの 32 ビット値を読みます。
    /// </summary>
    /// <param name="bytes">読むバイト列。</param>
    /// <param name="index">先頭のバイトの位置。</param>
    /// <returns>読んだ値。</returns>
    private static uint ReadUInt32LittleEndian(byte[] bytes, int index) =>
        bytes[index]
        | ((uint)bytes[index + 1] << 8)
        | ((uint)bytes[index + 2] << 16)
        | ((uint)bytes[index + 3] << 24);

    /// <summary>
    /// 32 ビット値を、バイト配列の指定位置にリトルエンディアンで書きます。
    /// </summary>
    /// <param name="bytes">書き込み先のバイト列。</param>
    /// <param name="index">先頭のバイトの位置。</param>
    /// <param name="value">書く値。</param>
    private static void WriteUInt32LittleEndian(byte[] bytes, int index, uint value)
    {
        bytes[index] = (byte)value;
        bytes[index + 1] = (byte)(value >> 8);
        bytes[index + 2] = (byte)(value >> 16);
        bytes[index + 3] = (byte)(value >> 24);
    }

    /// <summary>
    /// 指定したカウンタのブロックの鍵ストリーム (64 バイト) を <see cref="_keyStream"/> に計算します。
    /// </summary>
    /// <param name="counter">ブロックのカウンタ。</param>
    private void ComputeBlock(uint counter)
    {
        _initialState[12] = counter;
        Array.Copy(_initialState, _workingState, 16);

        var x = _workingState;
        for (var round = 0; round < 10; round++)
        {
            // 列ラウンド
            QuarterRound(x, 0, 4, 8, 12);
            QuarterRound(x, 1, 5, 9, 13);
            QuarterRound(x, 2, 6, 10, 14);
            QuarterRound(x, 3, 7, 11, 15);

            // 対角ラウンド
            QuarterRound(x, 0, 5, 10, 15);
            QuarterRound(x, 1, 6, 11, 12);
            QuarterRound(x, 2, 7, 8, 13);
            QuarterRound(x, 3, 4, 9, 14);
        }

        // 元の状態を足してから、リトルエンディアンで並べる
        for (var i = 0; i < 16; i++)
            WriteUInt32LittleEndian(_keyStream, i * 4, unchecked(x[i] + _initialState[i]));
    }
}
