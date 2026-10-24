using System;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Promete.AssetPacker.Tasks;

/// <summary>
/// アセットパッケージの難読化に使う鍵を決めます。固定の鍵 (<c>PrometeAssetKey</c>) があればそれを、無ければ <c>obj/</c> に保存した自動生成の鍵を使います。
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Key"/> が空 (空白だけを含む) でなければ固定の鍵として検証し、<see cref="KeyFile"/> には触れません。
/// 64 文字の 16 進数でなければ <c>PROMETE1030</c> を報告します (メッセージに値そのものは含めません)。
/// </para>
/// <para>
/// <see cref="Key"/> が空なら、<see cref="KeyFile"/> の鍵を使い回します。ファイルが無いか、中身が鍵として読めなければ、新しい鍵を生成して書き込みます
/// (ディレクトリが無ければ作ります)。ビルドのたびに生成すると、中身が変わらなくてもパッケージが毎回変わるため、使い回します。
/// <c>dotnet clean</c> でファイルが消えると、次のビルドで作り直されます。読み書きに失敗したら <c>PROMETE1031</c> を報告します。
/// </para>
/// <para>鍵とその指紋は、ログに出しません。</para>
/// </remarks>
public sealed class ResolvePrometeAssetKey : Task
{
    /// <summary>
    /// 固定の鍵 (<c>$(PrometeAssetKey)</c>)。空なら自動生成の鍵を使います。
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// 自動生成の鍵を保存するファイル (<c>obj/</c> の下。例: <c>$(IntermediateOutputPath)$(AssemblyName).promete-assets.key</c>)。
    /// 中身は 64 文字の小文字の 16 進数 (改行なし) です。
    /// </summary>
    [Required]
    public string KeyFile { get; set; } = string.Empty;

    /// <summary>
    /// 決めた鍵 (64 文字の小文字の 16 進数)。属性とパッケージの書き出しに使います。
    /// </summary>
    [Output]
    public string ResolvedKey { get; private set; } = string.Empty;

    /// <summary>
    /// 鍵の指紋 (<see cref="AssetKeyFormat.ComputeFingerprint"/>)。インクリメンタルビルドの指紋に書きます。
    /// </summary>
    [Output]
    public string KeyFingerprint { get; private set; } = string.Empty;

    /// <summary>
    /// 固定の鍵 (<see cref="Key"/>) を使ったかどうか。<see langword="false"/> なら自動生成の鍵 (<see cref="KeyFile"/>) です。
    /// </summary>
    [Output]
    public bool IsFixed { get; private set; }

    /// <summary>
    /// この実行で新しい鍵を生成して <see cref="KeyFile"/> に書いたかどうか。
    /// </summary>
    [Output]
    public bool Generated { get; private set; }

    /// <inheritdoc />
    public override bool Execute()
    {
        throw new NotImplementedException();
    }
}
