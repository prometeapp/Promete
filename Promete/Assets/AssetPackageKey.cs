using System;
using System.Diagnostics.CodeAnalysis;

namespace Promete.Assets;

/// <summary>
/// 難読化した (暗号化した) アセットパッケージを読むための鍵です。32 バイトで、文字列では 64 文字の 16 進数で表します。
/// </summary>
/// <remarks>
/// <para>
/// MSBuild 統合 (<c>PrometeAsset</c> の <c>Obfuscate="true"</c>) でビルドしたアプリは、鍵をアセンブリの属性に埋め込むので、
/// <c>UseAssets()</c> を使う限りこの型を直接扱う必要はありません。自分で <see cref="PackageAssetSource"/> を開く
/// (<c>AssetsOptions.MountPackage</c> など) ときに使います。
/// </para>
/// <para>
/// 難読化は、中身を取り出すのに明確な操作が要る状態にするための抑止策で、保護ではありません。鍵はアプリに埋め込まれるので、取り出せます。
/// </para>
/// <para>インスタンスは不変です。<see cref="object.ToString"/> は鍵の値を含みません。</para>
/// </remarks>
public sealed class AssetPackageKey
{
    /// <summary>
    /// 鍵の大きさ (バイト)。
    /// </summary>
    public const int Size = 32;

    private readonly byte[] _bytes;

    /// <summary>
    /// バイト列から <see cref="AssetPackageKey"/> の新しいインスタンスを初期化します。バイト列はコピーして保持します。
    /// </summary>
    /// <param name="bytes">鍵のバイト列 (<see cref="Size"/> バイト)。</param>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> の長さが <see cref="Size"/> でない場合。</exception>
    public AssetPackageKey(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Size)
            throw new ArgumentException($"鍵は {Size} バイトにしてください。", nameof(bytes));

        _bytes = bytes.ToArray();
    }

    /// <summary>
    /// 鍵のバイト列のコピーを取得します (<see cref="Size"/> バイト)。
    /// </summary>
    internal byte[] Bytes => (byte[])_bytes.Clone();

    /// <summary>
    /// 64 文字の 16 進数 (大文字・小文字は問わない) から鍵を作ります。
    /// </summary>
    /// <param name="hex">鍵の 16 進数の文字列。前後の空白、<c>0x</c> などの接頭辞、区切り文字は許しません。</param>
    /// <returns>作った鍵。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hex"/> が <see langword="null"/> の場合。</exception>
    /// <exception cref="FormatException">64 文字の 16 進数でない場合。メッセージに文字列そのものは含めません。</exception>
    public static AssetPackageKey Parse(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);

        if (!TryParse(hex, out var key))
            throw new FormatException(
                $"鍵は {Size * 2} 文字の 16 進数 ({Size} バイト) にしてください。"
            );

        return key;
    }

    /// <summary>
    /// 64 文字の 16 進数 (大文字・小文字は問わない) から鍵を作ります。
    /// </summary>
    /// <param name="hex">鍵の 16 進数の文字列。</param>
    /// <param name="key">作った鍵。失敗した場合は <see langword="null"/>。</param>
    /// <returns>作れた場合は <see langword="true"/>。<paramref name="hex"/> が <see langword="null"/> の場合は <see langword="false"/>。</returns>
    public static bool TryParse(string? hex, [NotNullWhen(true)] out AssetPackageKey? key)
    {
        key = null;

        if (hex is null || hex.Length != Size * 2)
            return false;

        foreach (var c in hex)
        {
            if (!char.IsAsciiHexDigit(c))
                return false;
        }

        key = new AssetPackageKey(Convert.FromHexString(hex));
        return true;
    }
}
