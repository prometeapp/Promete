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
    /// <see cref="ChaCha20"/> の新しいインスタンスを初期化します。鍵と nonce はコピーして保持します。
    /// </summary>
    /// <param name="key">鍵 (<see cref="KeySize"/> バイト)。</param>
    /// <param name="nonce">nonce (<see cref="NonceSize"/> バイト)。</param>
    /// <param name="initialCounter">ストリームの先頭のブロックのカウンタ。アセットパッケージでは常に 0 です (RFC 8439 のテストベクタは 1 を使います)。</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> または <paramref name="nonce"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="ArgumentException"><paramref name="key"/> または <paramref name="nonce"/> の長さが違う場合。</exception>
    public ChaCha20(byte[] key, byte[] nonce, uint initialCounter = 0)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// 変換できるストリームの長さ (バイト) を取得します。<c>(2^32 - initialCounter) * 64</c> です。
    /// </summary>
    public long MaxLength => throw new NotImplementedException();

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
        throw new NotImplementedException();
    }
}
